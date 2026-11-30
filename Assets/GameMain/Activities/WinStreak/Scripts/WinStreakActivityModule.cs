using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas.Activities.WinStreak
{
    public static class WinStreakPageKeys
    {
        public const string Start = "start";
        public const string Main = "main";
        public const string Details = "details";
        public const string End = "end";
    }

    public enum WinStreakActivityState
    {
        Inactive,
        Locked,
        ReadyToJoin,
        Active,
        Completed
    }

    public sealed class WinStreakCheckpointSnapshot
    {
        public int Checkpoint { get; }
        public int RewardId { get; }
        public WinStreakChestTier ChestTier { get; }
        public WinStreakRewardDefinition Reward { get; }
        public IReadOnlyList<RewardEntry> Rewards { get; }
        public bool IsReached { get; }
        public bool IsClaimed { get; }
        public bool CanClaim { get; }

        internal WinStreakCheckpointSnapshot(WinStreakCheckpointDefinition definition, bool reached,
            bool claimed, bool canClaim)
        {
            Checkpoint = definition.Checkpoint;
            RewardId = definition.RewardId;
            ChestTier = definition.ChestTier;
            Reward = definition.Reward;
            Rewards = definition.Rewards;
            IsReached = reached;
            IsClaimed = claimed;
            CanClaim = canClaim;
        }
    }

    /// <summary>
    /// 连胜页使用的不可变摘要。CurrentProgress 按胜场累加，失败保留上一个已达成检查点的进度。
    /// BestProgress 是本活动期间达到过的最高进度；检查点本身不会把进度清零。
    /// </summary>
    public sealed class WinStreakSnapshot
    {
        public string StreakId { get; }
        public int EventId { get; }
        public string DisplayName { get; }
        public WinStreakActivityState State { get; }
        public bool IsActive { get; }
        public bool IsUnlocked { get; }
        public bool IsJoined { get; }
        public bool IsComplete { get; }
        public int CurrentProgress { get; }
        public int BestProgress { get; }
        public int MaxProgress { get; }
        public int MaxCheckpointIndex { get; }
        public int RewardReceiveProgress { get; }
        public int LastCheckedProgress { get; }
        public bool IsTutorialComplete { get; }
        public float Progress01 { get; }
        public DateTimeOffset EndUtc { get; }
        public IReadOnlyList<WinStreakCheckpointSnapshot> Checkpoints { get; }
        public WinStreakCheckpointSnapshot NextCheckpoint { get; }

        // Aliases make the DTO convenient for the test panel and designer scripts.
        public int Progress => CurrentProgress;
        public int CurrentStreak => CurrentProgress;
        public int HighestCheckpointIndex => MaxCheckpointIndex;

        internal WinStreakSnapshot(WinStreakActivityConfig config, int eventId, WinStreakActivityState state,
            bool active, bool unlocked, WinStreakPersistedState persisted,
            IReadOnlyList<WinStreakCheckpointSnapshot> checkpoints,
            WinStreakCheckpointSnapshot nextCheckpoint, float progress01, DateTimeOffset endUtc)
        {
            StreakId = config.StreakId;
            EventId = eventId;
            DisplayName = config.DisplayName;
            State = state;
            IsActive = active;
            IsUnlocked = unlocked;
            IsJoined = persisted != null && persisted.joined;
            IsComplete = persisted != null && config.GetCheckpoints(eventId).Length > 0 &&
                persisted.maxCheckPointIndex >= config.GetCheckpoints(eventId).Length - 1;
            CurrentProgress = Mathf.Clamp(persisted?.currentProgress ?? 0, 0, config.GetMaxProgress(eventId));
            BestProgress = Mathf.Clamp(persisted?.bestProgress ?? 0, 0, config.GetMaxProgress(eventId));
            MaxProgress = config.GetMaxProgress(eventId);
            MaxCheckpointIndex = persisted?.maxCheckPointIndex ?? -1;
            RewardReceiveProgress = persisted?.rewardReceiveProgress ?? -1;
            LastCheckedProgress = Mathf.Clamp(persisted?.lastCheckedProgress ?? 0, 0, config.GetMaxProgress(eventId));
            IsTutorialComplete = persisted != null && persisted.isCompleteTutorial;
            Progress01 = Mathf.Clamp01(progress01);
            EndUtc = endUtc;
            Checkpoints = checkpoints ?? Array.Empty<WinStreakCheckpointSnapshot>();
            NextCheckpoint = nextCheckpoint;
        }
    }

    [Serializable]
    internal sealed class WinStreakPersistedState
    {
        public ActivityEndPageState endPage;
        public string contentPeriodKey;
        public string periodKey;
        public string rewardPeriodKey;
        // Names mirror the upstream activity DTO so a later server/profile adapter can map
        // this local MVP without changing the page contract.
        public string streakId;
        public int eventId;
        public int currentProgress;
        public int maxCheckPointIndex = -1;
        public int bestProgress;
        public int rewardReceiveProgress = -1;
        public int joinCount;
        public int lastCheckedProgress;
        public bool isReserveReset;
        public bool isShowStart = true;
        public bool isCompleteTutorial;

        public bool joined;
        public long joinedUtcUnixSeconds;
        public bool hasPendingHomeCheckpoint;
        public List<int> claimedRewardIds = new List<int>();
        public List<string> processedFactIds = new List<string>();
    }

    /// <summary>
    /// Win Streak 活动模块。通关事实只在报名并处于活动时间内处理；胜利会把当前连续进度
    /// 增加配置的步长，失败只重置当前连续进度，已领取奖励和历史最高进度保持不变。
    /// </summary>
    public sealed class WinStreakActivityModule : IActivityModule, IActivityEntryProvider, IActivityEntrySchedule
    {
        public const string Id = "win_streak";
        private const string StateKey = "state";
        private const int StateSchemaVersion = 1;

        private readonly WinStreakActivityConfig m_Config;
        private readonly IReadOnlyList<string> m_GameIds;
        private readonly HashSet<int> m_ClaimedRewardIds = new HashSet<int>();
        private readonly HashSet<string> m_ProcessedFactIds = new HashSet<string>(StringComparer.Ordinal);
        private IActivityContext m_Context;
        private IDisposable m_LevelCompletedSubscription;
        private WinStreakPersistedState m_State;
        private bool m_IsInitialized;
        private bool m_AdoptExistingContent;
        private readonly Func<int> m_StageLevelProvider;
        private bool m_IsClaiming;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private WinStreakTestModeModule m_TestModeModule;
#endif

        public string ModuleId => Id;
        public WinStreakActivityConfig Config => m_Config;
        internal Func<int> ServerUnlockLevel { private get; set; }
        private int UnlockLevel => ServerUnlockLevel?.Invoke() ?? m_Config.UnlockLevel;
        private int CurrentEventId => m_State?.eventId ?? m_Config.EventId;
        private IReadOnlyList<WinStreakCheckpointDefinition> CurrentCheckpoints => m_Config.GetCheckpoints(CurrentEventId);
        private int CurrentMaxProgress => m_Config.GetMaxProgress(CurrentEventId);
        private int LossFloorProgress => m_State != null && m_State.maxCheckPointIndex >= 0 &&
            m_State.maxCheckPointIndex < CurrentCheckpoints.Count
            ? CurrentCheckpoints[m_State.maxCheckPointIndex].Checkpoint : 0;
        public string LastLossFactId { get; private set; }
        public bool HasLossWarning => m_IsInitialized && IsOpen && UnlockLevel >= 0 && IsUnlocked() && m_State != null &&
            m_State.joined && m_Config.ResetOnLoss && m_State.currentProgress < CurrentMaxProgress &&
            m_State.currentProgress > LossFloorProgress &&
            m_State.maxCheckPointIndex < CurrentCheckpoints.Count - 1;
        public bool IsOpen
        {
            get
            {
                EnsurePeriod();
                return m_Config.IsActiveAt(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow);
            }
        }
        public DateTimeOffset? NextEntryRefreshUtc => m_Config.GetPeriod(
            m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).NextBoundaryUtc;
        public event Action EntriesChanged;
        public event Action StateChanged;
        public event Action RulesPageClosed;

        public WinStreakActivityModule(WinStreakActivityConfig config, IReadOnlyList<string> gameIds = null, Func<int> stageLevelProvider = null)
        {
            m_Config = config ?? throw new ArgumentNullException(nameof(config));
            m_StageLevelProvider = stageLevelProvider ?? ActivityContentSelection.GetPlayerStageLevel;
            m_GameIds = gameIds == null ? Array.Empty<string>() : new List<string>(gameIds).AsReadOnly();
        }

        public async UniTask InitializeAsync(IActivityContext context, CancellationToken cancellationToken)
        {
            if (m_IsInitialized) throw new InvalidOperationException("Win Streak is already initialized.");
            m_Config.ValidateConfiguration();
            m_Context = context ?? throw new ArgumentNullException(nameof(context));
            cancellationToken.ThrowIfCancellationRequested();
            await LoadStateAsync(cancellationToken);
            EnsurePeriod();
            m_LevelCompletedSubscription = m_Context.GameFacts.Subscribe<ActivityLevelCompletedFact>(OnLevelCompleted);
            m_IsInitialized = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            RegisterTestModeModule();
#endif
            NotifyChanged();
        }

        public async UniTask ShutdownAsync()
        {
            m_LevelCompletedSubscription?.Dispose();
            m_LevelCompletedSubscription = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            UnregisterTestModeModule();
#endif
            if (m_Context != null && m_State != null)
                await SaveStateAsync(CancellationToken.None);
            m_IsClaiming = false;
            m_IsInitialized = false;
            m_Context = null;
        }

        public IReadOnlyList<ActivityEntryInfo> GetEntries()
        {
            if (!m_IsInitialized || !IsOpen) return Array.Empty<ActivityEntryInfo>();
            WinStreakSnapshot snapshot = GetSnapshot();
            bool visible = snapshot.IsActive || (snapshot.IsJoined && !snapshot.IsComplete);
            if (!visible) return Array.Empty<ActivityEntryInfo>();
            string reason = snapshot.State switch
            {
                WinStreakActivityState.Locked => $"达到第 {UnlockLevel} 关后开启",
                WinStreakActivityState.Inactive => LocalizationKeys.Activity_Ended,
                _ => null
            };
            bool interactable = snapshot.State == WinStreakActivityState.ReadyToJoin ||
                snapshot.State == WinStreakActivityState.Active || snapshot.State == WinStreakActivityState.Completed;
            return new[]
            {
                new ActivityEntryInfo("main", m_Config.EntryLabel, "win_streak", visible: true,
                    interactable: interactable, unavailableReasonKey: reason,
                    badgeCount: GetAvailableClaimCount(snapshot), order: 85, countdownEndUtc: snapshot.EndUtc)
                {
                    LockedUntilLevel = snapshot.State == WinStreakActivityState.Locked ? UnlockLevel : (int?)null,
                    HomeBadgeValue = snapshot.State == WinStreakActivityState.Active ? snapshot.CurrentProgress : (int?)null
                }
            };
        }

        public async UniTask OpenEntryAsync(string entryId, CancellationToken cancellationToken)
        {
            if (!string.Equals(entryId, "main", StringComparison.Ordinal))
                throw new ArgumentException("Unknown Win Streak entry.", nameof(entryId));
            EnsureInitialized();
            WinStreakSnapshot snapshot = GetSnapshot();
            if (snapshot.State == WinStreakActivityState.Locked)
                throw new InvalidOperationException($"Win Streak unlocks at level {UnlockLevel}.");
            if (!snapshot.IsActive)
            {
                await OpenPageAsync(WinStreakPageKeys.End, cancellationToken);
                return;
            }
            await OpenPageAsync(snapshot.IsJoined ? WinStreakPageKeys.Main : WinStreakPageKeys.Start,
                cancellationToken);
        }

        internal UniTask<ActivityUiOpenResult> TryOpenStartAsync(CancellationToken cancellationToken) =>
            ActivityStartPage.OpenAsync(m_Context, WinStreakPageKeys.Start, this, GetOpenStartPeriod, cancellationToken);

        private ActivityPeriod? GetOpenStartPeriod() =>
            m_IsInitialized && IsOpen && IsUnlocked() ? m_Config.GetPeriod(m_Context.Clock.UtcNow) : (ActivityPeriod?)null;

        public WinStreakSnapshot GetSnapshot()
        {
            EnsurePeriod();
            DateTimeOffset now = m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
            bool active = m_Config.IsActiveAt(now);
            bool unlocked = IsUnlocked();
            int current = Mathf.Clamp(m_State?.currentProgress ?? 0, 0, CurrentMaxProgress);
            var checkpoints = new List<WinStreakCheckpointSnapshot>(CurrentCheckpoints.Count);
            WinStreakCheckpointSnapshot next = null;
            for (int index = 0; index < CurrentCheckpoints.Count; index++)
            {
                WinStreakCheckpointDefinition definition = CurrentCheckpoints[index];
                if (definition == null) continue;
                bool reached = m_State != null && (index <= m_State.maxCheckPointIndex ||
                    m_State.bestProgress >= definition.Checkpoint);
                bool claimed = m_ClaimedRewardIds.Contains(definition.RewardId);
                bool canClaim = active && unlocked && m_State != null && m_State.joined && reached && !claimed &&
                    CanGrantAll(definition.Rewards);
                var checkpoint = new WinStreakCheckpointSnapshot(definition, reached, claimed, canClaim);
                checkpoints.Add(checkpoint);
                if (next == null && !reached) next = checkpoint;
            }
            int maxIndex = m_State?.maxCheckPointIndex ?? -1;
            if (CurrentCheckpoints.Count > 0)
                maxIndex = Mathf.Clamp(Mathf.Max(maxIndex, m_Config.GetHighestReachedIndex(current, CurrentEventId)), -1,
                    CurrentCheckpoints.Count - 1);
            WinStreakActivityState state = ResolveState(active, unlocked);
            float progress = CurrentMaxProgress > 0 ? current / (float)CurrentMaxProgress : 0f;
            return new WinStreakSnapshot(m_Config, CurrentEventId, state, active, unlocked, m_State, checkpoints.AsReadOnly(), next,
                progress, m_Config.GetPeriod(now).EndUtc);
        }

        /// <summary>报名并开始记录当前活动的连胜事实。</summary>
        public async UniTask<bool> JoinAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            WinStreakSnapshot snapshot = GetSnapshot();
            if (!snapshot.IsActive || !snapshot.IsUnlocked)
                throw new InvalidOperationException("Win Streak cannot be joined in its current state.");
            if (m_State != null && m_State.joined) return false;
            cancellationToken.ThrowIfCancellationRequested();
            m_State ??= CreateInitialState();
            m_State.joined = true;
            m_State.joinCount = Mathf.Max(0, m_State.joinCount) + 1;
            m_State.joinedUtcUnixSeconds = m_Context.Clock.UtcNow.ToUnixTimeSeconds();
            m_State.isShowStart = false;
            m_State.isReserveReset = false;
            await SaveStateAsync(cancellationToken);
            NotifyChanged();
            return true;
        }

        public UniTask<bool> StartAsync(CancellationToken cancellationToken = default) => JoinAsync(cancellationToken);

        public UniTask OpenMainAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            WinStreakSnapshot snapshot = GetSnapshot();
            if (!snapshot.IsJoined) throw new InvalidOperationException("Join Win Streak before opening its page.");
            return OpenPageAsync(WinStreakPageKeys.Main, cancellationToken);
        }

        internal bool HasPendingHomeCheckpoint => m_IsInitialized && IsOpen && IsUnlocked() &&
            m_State is { joined: true, hasPendingHomeCheckpoint: true };

        internal UniTask<ActivityUiOpenResult> OpenPendingHomeCheckpointAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!HasPendingHomeCheckpoint)
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable));

            WinStreakPersistedState state = m_State;
            var arguments = new HomeCheckpointPageArguments(this, () =>
            {
                if (cancellationToken.IsCancellationRequested || !HasPendingHomeCheckpoint ||
                    !ReferenceEquals(state, m_State) || m_Context.LifetimeToken.IsCancellationRequested)
                    return false;

                state.hasPendingHomeCheckpoint = false;
                SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
                return true;
            });
            return m_Context.UI.OpenAsync(new ActivityPageRequest(WinStreakPageKeys.Main, arguments: arguments),
                cancellationToken);
        }

        internal sealed class HomeCheckpointPageArguments
        {
            public WinStreakActivityModule Module { get; }
            private readonly Func<bool> m_ConfirmShown;

            public HomeCheckpointPageArguments(WinStreakActivityModule module, Func<bool> confirmShown)
            {
                Module = module;
                m_ConfirmShown = confirmShown;
            }

            public bool TryConfirmShown() => m_ConfirmShown();
        }

        public UniTask OpenRulesAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            return OpenPageAsync(WinStreakPageKeys.Details, cancellationToken);
        }

        public UniTask OpenEndAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            return OpenPageAsync(WinStreakPageKeys.End, cancellationToken);
        }

        public bool HasPendingEnd
        {
            get
            {
                EnsurePeriod();
                return m_IsInitialized && IsUnlocked() && m_State?.endPage?.pending?.Count > 0;
            }
        }

        public async UniTask<ActivityUiOpenResult> OpenPendingEndAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            if (!HasPendingEnd) return new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable);
            await SaveStateAsync(cancellationToken);
            return await m_State.endPage.OpenAsync(m_Context, this, () => SaveStateAsync(CancellationToken.None), cancellationToken);
        }

        /// <summary>领取一个已达成的累计检查点奖励。</summary>
        public async UniTask<ActivityRewardReceipt> ClaimAsync(int checkpoint,
            CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            WinStreakCheckpointDefinition definition = m_Config.GetCheckpoint(checkpoint, CurrentEventId);
            string grantId = BuildGrantId(checkpoint);
            if (definition == null)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.NotFound,
                    reason: "Unknown Win Streak checkpoint.");
            if (m_ClaimedRewardIds.Contains(definition.RewardId))
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.AlreadyGranted);
            if (m_State == null || !m_State.joined || m_State.bestProgress < checkpoint)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed,
                    reason: "Insufficient Win Streak progress.");
            if (!CanGrantAll(definition.Rewards))
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Unsupported,
                    reason: "One or more Win Streak rewards are not mapped by this game.");
            if (m_IsClaiming)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Pending,
                    reason: "Win Streak reward is already being claimed.");

            m_IsClaiming = true;
            try
            {
                var items = new List<ActivityRewardItem>(definition.Rewards.Count);
                foreach (RewardEntry reward in definition.Rewards)
                    items.Add(new ActivityRewardItem(reward.ResourceKey, reward.Unit, reward.RequestAmount));
                ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(
                    new ActivityRewardRequest(grantId, m_Config.StreakId, "profile", items), cancellationToken);
                if (receipt.Status == ActivityRewardStatus.Granted ||
                    receipt.Status == ActivityRewardStatus.AlreadyGranted)
                {
                    m_ClaimedRewardIds.Add(definition.RewardId);
                    m_State.rewardReceiveProgress = Mathf.Max(m_State.rewardReceiveProgress, checkpoint);
                    await SaveStateAsync(cancellationToken);
                    NotifyChanged();
                }
                return receipt;
            }
            finally
            {
                m_IsClaiming = false;
                EnsurePeriod();
                NotifyChanged();
            }
        }

        public UniTask<ActivityRewardReceipt> ClaimRewardAsync(int checkpoint,
            CancellationToken cancellationToken = default) => ClaimAsync(checkpoint, cancellationToken);

        public UniTask<ActivityRewardReceipt> TryReceiveReward(int checkpoint,
            CancellationToken cancellationToken = default) => ClaimAsync(checkpoint, cancellationToken);

        /// <summary>给测试面板和离线演示使用的直接增量入口；正常运行由通关事实驱动。</summary>
        public void AddProgress(int amount = 1)
        {
            EnsureInitialized();
            if (!IsOpen || m_State == null || !m_State.joined) return;
            if (amount <= 0) return;
            AdvanceProgress(amount);
            PersistStateAndNotify();
        }

        /// <summary>进度展示动画完成后由主页面确认，避免下次打开重复播放同一段动画。</summary>
        public void MarkProgressChecked(int progress)
        {
            EnsureInitialized();
            if (m_State == null) return;
            int checkedProgress = Mathf.Clamp(progress, 0, m_State.currentProgress);
            if (m_State.lastCheckedProgress == checkedProgress) return;
            m_State.lastCheckedProgress = checkedProgress;
            SaveStateAsync(m_Context?.LifetimeToken ?? CancellationToken.None).Forget(Debug.LogException);
        }

        /// <summary>首次规则及奖励浏览动画完整结束后记录，后续进入不再重复播放。</summary>
        public void MarkTutorialComplete()
        {
            EnsureInitialized();
            if (m_State == null || m_State.isCompleteTutorial) return;
            m_State.isCompleteTutorial = true;
            SaveStateAsync(m_Context?.LifetimeToken ?? CancellationToken.None).Forget(Debug.LogException);
        }

        /// <summary>由规则页在关闭时通知等待中的主页面。</summary>
        public void NotifyRulesPageClosed()
        {
            RulesPageClosed?.Invoke();
        }

        public void ResetProgress()
        {
            EnsureInitialized();
            if (m_State == null) return;
            ResetCurrentProgress();
            PersistStateAndNotify();
        }

        public void ReserveResetProgress()
        {
            EnsureInitialized();
            if (m_State == null) return;
            m_State.isReserveReset = true;
            PersistStateAndNotify();
        }

        public void ResetProgressIfReserve()
        {
            EnsureInitialized();
            if (m_State == null || !m_State.isReserveReset) return;
            ResetCurrentProgress();
            m_State.isReserveReset = false;
            PersistStateAndNotify();
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal string GetTestModeGameId()
        {
            foreach (string gameId in m_GameIds)
                if (!string.IsNullOrWhiteSpace(gameId)) return gameId;
            return null;
        }

        internal async UniTask JoinTestAsync()
        {
            if (!m_IsInitialized) return;
            await JoinAsync(CancellationToken.None);
        }

        internal async UniTask ResetTestStateAsync()
        {
            if (!m_IsInitialized) return;
            ResetState();
            await SaveStateAsync(CancellationToken.None);
            NotifyChanged();
        }

        internal void ProcessTestFacts(IReadOnlyList<ActivityLevelCompletedFact> facts)
        {
            if (!m_IsInitialized || facts == null || facts.Count == 0) return;
            bool changed = false;
            foreach (ActivityLevelCompletedFact fact in facts)
                changed |= ApplyLevelCompletedFact(fact);
            if (changed) PersistStateAndNotify();
        }

#endif
        private void OnLevelCompleted(ActivityLevelCompletedFact fact)
        {
            if (ApplyLevelCompletedFact(fact)) PersistStateAndNotify();
        }

        private bool ApplyLevelCompletedFact(ActivityLevelCompletedFact fact)
        {
            EnsurePeriod();
            if (m_Config.WeeklySchedule.Enabled && fact != null &&
                (!m_Config.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Contains(fact.OccurredAtUtc) ||
                 (m_State != null && m_State.periodKey != m_Config.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Key))) return false;
            if (!m_IsInitialized || m_State == null || fact == null || !m_State.joined ||
                !IsGameSource(fact.GameId) || !IsOpen || !IsUnlocked()) return false;
            if (!m_ProcessedFactIds.Add(fact.FactId)) return false;
            if (CurrentCheckpoints.Count > 0 &&
                m_State.maxCheckPointIndex >= CurrentCheckpoints.Count - 1) return true;
            if (!fact.Won)
            {
                if (!m_Config.ResetOnLoss) return true;
                LastLossFactId = fact.FactId;
                ResetCurrentProgress();
                return true;
            }
            if (m_State.currentProgress >= CurrentMaxProgress) return true;
            AdvanceProgress(Mathf.Max(1, m_Config.ProgressPerWin));
            return true;
        }

        private void AdvanceProgress(int amount)
        {
            m_State.currentProgress += Mathf.Min(amount, CurrentMaxProgress - m_State.currentProgress);
            m_State.bestProgress = Mathf.Max(m_State.bestProgress, m_State.currentProgress);
            int checkpointIndex = m_Config.GetHighestReachedIndex(m_State.currentProgress, CurrentEventId);
            if (checkpointIndex <= m_State.maxCheckPointIndex) return;
            m_State.maxCheckPointIndex = checkpointIndex;
            m_State.hasPendingHomeCheckpoint = true;
        }

        private void ResetCurrentProgress()
        {
            if (m_State == null) return;
            // A loss before returning home should still let the newly reached checkpoint animate.
            if (!m_State.hasPendingHomeCheckpoint) m_State.lastCheckedProgress = m_State.currentProgress;
            m_State.currentProgress = LossFloorProgress;
            m_State.isReserveReset = false;
        }

        private bool IsGameSource(string gameId)
        {
            if (string.IsNullOrWhiteSpace(gameId)) return false;
            foreach (string registered in m_GameIds)
                if (string.Equals(registered, gameId, StringComparison.Ordinal)) return true;
            return false;
        }

        private async UniTask LoadStateAsync(CancellationToken cancellationToken)
        {
            m_ClaimedRewardIds.Clear();
            m_ProcessedFactIds.Clear();
            ActivityStorageReadResult read = await m_Context.Storage.ReadAsync(StateKey, cancellationToken);
            if (read.Status == ActivityStorageReadStatus.Corrupt)
                throw new InvalidOperationException("Win Streak save data is corrupt: " + read.Error);
            if (read.Status == ActivityStorageReadStatus.Missing || read.SchemaVersion < StateSchemaVersion)
            {
                ResetState();
                if (read.Status == ActivityStorageReadStatus.Found)
                    await SaveStateAsync(cancellationToken);
                return;
            }
            m_State = JsonUtility.FromJson<WinStreakPersistedState>(read.Payload);
            m_AdoptExistingContent = m_State != null && string.IsNullOrEmpty(m_State.contentPeriodKey);
            if (m_State == null) throw new InvalidOperationException("Win Streak save data is invalid.");
            if (!string.Equals(m_State.streakId, m_Config.StreakId, StringComparison.Ordinal) ||
                !m_Config.SupportsContent(m_State.eventId))
            {
                ResetState();
                await SaveStateAsync(cancellationToken);
                return;
            }
            m_State.claimedRewardIds ??= new List<int>();
            m_State.processedFactIds ??= new List<string>();
            m_State.currentProgress = Mathf.Clamp(m_State.currentProgress, 0, CurrentMaxProgress);
            m_State.bestProgress = Mathf.Clamp(Mathf.Max(m_State.bestProgress, m_State.currentProgress), 0,
                CurrentMaxProgress);
            m_State.maxCheckPointIndex = Mathf.Clamp(Mathf.Max(m_State.maxCheckPointIndex,
                m_Config.GetHighestReachedIndex(m_State.bestProgress, CurrentEventId)), -1, CurrentCheckpoints.Count - 1);
            // 旧存档可能在到达检查点后失败清零，恢复到已获得的保底进度。
            m_State.currentProgress = Mathf.Max(m_State.currentProgress, LossFloorProgress);
            m_State.bestProgress = Mathf.Max(m_State.bestProgress, m_State.currentProgress);
            // Business checkpoints protect progress; they do not acknowledge an unseen UI animation.
            m_State.lastCheckedProgress = Mathf.Clamp(m_State.lastCheckedProgress, 0, m_State.currentProgress);
            foreach (int rewardId in m_State.claimedRewardIds)
                if (CurrentCheckpoints.Any(checkpoint => checkpoint != null && checkpoint.RewardId == rewardId))
                    m_ClaimedRewardIds.Add(rewardId);
            foreach (string factId in m_State.processedFactIds)
                if (!string.IsNullOrWhiteSpace(factId)) m_ProcessedFactIds.Add(factId);
        }

        // Old saves adopt this period without losing progress or changing existing reward receipts.
        // Later periods reset through the module's existing reset path and get distinct grant IDs.
        private void EnsurePeriod()
        {
            if (m_Context == null || m_State == null || m_IsClaiming) return;
            ActivityPeriod period = m_Config.GetPeriod(m_Context.Clock.UtcNow);
            bool endChanged = ObserveEndPage(period);
            string contentPeriod = period.Key ?? ("fixed/" + period.StartUtc.ToUnixTimeSeconds());
            bool changed = !string.Equals(m_State.periodKey, period.Key, StringComparison.Ordinal);
            int previousEvent = m_State.eventId;
            string previousContentPeriod = m_State.contentPeriodKey;
            bool adopt = m_AdoptExistingContent;
            if (changed && !string.IsNullOrEmpty(m_State.periodKey))
            {
                ResetState();
                LastLossFactId = null;
                m_State.eventId = previousEvent;
                m_State.contentPeriodKey = previousContentPeriod;
                m_State.rewardPeriodKey = period.Key;
                adopt = false;
            }
            if (m_Config.ContentSelection.Enabled && m_State.contentPeriodKey != contentPeriod)
            {
                if (adopt)
                {
                    // Migration keeps the current content and receipt identity, including in a closed gap.
                    m_State.contentPeriodKey = contentPeriod;
                    changed = true;
                }
                else if (period.Contains(m_Context.Clock.UtcNow))
                {
                    int lastEvent = string.IsNullOrEmpty(previousContentPeriod) || previousContentPeriod == "pending" ? 0 : previousEvent;
                    m_State.eventId = m_Config.ContentSelection.Select(m_StageLevelProvider(), lastEvent, m_Config.EventId);
                    m_State.contentPeriodKey = contentPeriod;

                    changed = true;
                }
                else if (string.IsNullOrEmpty(m_State.contentPeriodKey))
                {
                    // Distinguish a new save waiting for its first open period from a legacy save.
                    m_State.contentPeriodKey = "pending";
                    changed = true;
                }
            }
            m_AdoptExistingContent = false;
            if (!changed && !endChanged) return;
            m_State.periodKey = period.Key;
            SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
        }
        private void ResetState()
        {
            m_AdoptExistingContent = false;
            m_ClaimedRewardIds.Clear();
            m_ProcessedFactIds.Clear();
            m_State = new WinStreakPersistedState
            {
                endPage = m_State?.endPage,
                streakId = m_Config.StreakId,
                eventId = m_Config.EventId,
                maxCheckPointIndex = -1,
                rewardReceiveProgress = -1,
                isShowStart = true
            };
        }

        private WinStreakPersistedState CreateInitialState()
        {
            return new WinStreakPersistedState
            {
                endPage = m_State?.endPage,
                streakId = m_Config.StreakId,
                eventId = m_Config.EventId,
                maxCheckPointIndex = -1,
                rewardReceiveProgress = -1,
                isShowStart = true
            };
        }

        private async UniTask SaveStateAsync(CancellationToken cancellationToken)
        {
            if (m_Context == null || m_State == null) return;
            ObserveEndPage(m_Config.GetPeriod(m_Context.Clock.UtcNow));
            m_State.streakId = m_Config.StreakId;

            m_State.claimedRewardIds = m_ClaimedRewardIds.OrderBy(value => value).ToList();
            m_State.processedFactIds = m_ProcessedFactIds.OrderBy(value => value, StringComparer.Ordinal).ToList();
            await m_Context.Storage.WriteAsync(StateKey, JsonUtility.ToJson(m_State), StateSchemaVersion,
                cancellationToken);
            await m_Context.Storage.FlushAsync(cancellationToken);
        }

        private bool ObserveEndPage(ActivityPeriod period)
        {
            string legacyPeriodKey = m_State.endPage == null || !m_State.endPage.initialized ? m_State.periodKey : null;
            m_State.endPage ??= new ActivityEndPageState();
            return m_State.endPage.Observe(period, m_Context.Clock.UtcNow, IsUnlocked(), null,
                legacyPeriodKey, m_Config.GetPeriod);
        }

        private WinStreakActivityState ResolveState(bool active, bool unlocked)
        {
            if (!active) return WinStreakActivityState.Inactive;
            if (!unlocked) return WinStreakActivityState.Locked;
            if (m_State == null || !m_State.joined) return WinStreakActivityState.ReadyToJoin;
            return m_State != null && CurrentCheckpoints.Count > 0 &&
                m_State.maxCheckPointIndex >= CurrentCheckpoints.Count - 1
                ? WinStreakActivityState.Completed
                : WinStreakActivityState.Active;
        }

        private bool IsUnlocked()
        {
#if UNITY_EDITOR
            if (m_Config.EditorAlwaysUnlocked && (ServerUnlockLevel == null || !Application.isPlaying)) return true;
#endif
            return Ads.AdsServerConfig.IsPrimaryStageUnlocked(UnlockLevel);
        }

        private bool CanGrantAll(IReadOnlyList<RewardEntry> rewards)
        {
            if (m_Context == null || rewards.Count == 0) return false;
            foreach (RewardEntry reward in rewards)
            {
                if (!m_Context.Rewards.CanGrant(reward.ResourceKey, "profile")) return false;
            }
            return true;
        }

        private int GetAvailableClaimCount(WinStreakSnapshot snapshot)
        {
            if (snapshot == null || !snapshot.IsActive || !snapshot.IsUnlocked || !snapshot.IsJoined) return 0;
            int count = 0;
            foreach (WinStreakCheckpointSnapshot checkpoint in snapshot.Checkpoints)
                if (checkpoint != null && checkpoint.CanClaim) count++;
            return count;
        }

        private void PersistStateAndNotify()
        {
            SaveStateAsync(m_Context?.LifetimeToken ?? CancellationToken.None).Forget(Debug.LogException);
            NotifyChanged();
        }

        private async UniTask OpenPageAsync(string pageKey, CancellationToken cancellationToken)
        {
            ActivityUiOpenResult result = await m_Context.UI.OpenAsync(
                new ActivityPageRequest(pageKey, arguments: this), cancellationToken);
            if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                throw new InvalidOperationException(result.Reason ?? "The Win Streak page could not be opened.");
        }

        private void EnsureInitialized()
        {
            EnsurePeriod();
            if (!m_IsInitialized) throw new InvalidOperationException("Win Streak is not initialized.");
        }

        private string BuildGrantId(int checkpoint) => string.Concat(Id, "/", m_Config.StreakId, "/checkpoint/",
            checkpoint.ToString(CultureInfo.InvariantCulture), ActivityWeeklySchedule.GrantSuffix(m_State?.rewardPeriodKey));

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private void RegisterTestModeModule()
        {
            if (GameEntry.TestMode == null || m_TestModeModule != null) return;
            var module = new WinStreakTestModeModule(this);
            if (GameEntry.TestMode.RegisterModule(module)) m_TestModeModule = module;
        }

        private void UnregisterTestModeModule()
        {
            if (m_TestModeModule == null) return;
            GameEntry.TestMode?.UnregisterModule(m_TestModeModule);
            m_TestModeModule = null;
        }

#endif
        private void NotifyChanged()
        {
            StateChanged?.Invoke();
            EntriesChanged?.Invoke();
        }
    }
}
