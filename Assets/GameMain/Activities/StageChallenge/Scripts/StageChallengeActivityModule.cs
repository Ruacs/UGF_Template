using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas.Activities.StageChallenge
{
    public static class StageChallengePageKeys
    {
        public const string Start = "start";
        public const string Main = "main";
        public const string Details = "details";
        public const string End = "end";
        public const string Interval = "interval";
    }

    public enum StageChallengeState
    {
        Inactive,
        Locked,
        Ready,
        Running,
        Interval,
        Finished
    }

    public sealed class StageChallengeSnapshot
    {
        public string DisplayName { get; }
        public StageChallengeState State { get; }
        public bool IsActive { get; }
        public bool IsUnlocked { get; }
        public bool IsJoined { get; }
        public bool IsFailed { get; }
        public bool CanReceiveReward => !IsFailed && CurrentProgress >= StepCount && !HasPendingProgress;
        public int EventId { get; }
        public int CurrentProgress { get; }
        public int BestProgress { get; }
        public int StepCount { get; }
        public int JoinedUserCount { get; }
        public int CurrentUserCount { get; }
        public int LastPresentedProgress { get; }
        public int CrowdSeed { get; }
        public bool HasPendingProgress => LastPresentedProgress < CurrentProgress;
        public bool NeedsPreparation { get; }
        internal string PeriodKey { get; }
        internal int PreparationRoundIndex { get; }
        public int RewardCoinPool { get; }
        public int RewardCoinShare => Mathf.Max(1, CurrentUserCount > 0 ? RewardCoinPool / CurrentUserCount : RewardCoinPool);
        public int IntervalSeconds { get; }
        public DateTimeOffset EndUtc { get; }
        public DateTimeOffset? IntervalEndUtc { get; }
        public IReadOnlyList<int> UserCountsInStep { get; }

        internal StageChallengeSnapshot(StageChallengeActivityConfig config,
            StageChallengeEventDefinition definition, StageChallengeState state, bool active, bool unlocked,
            StageChallengePersistedState persisted, DateTimeOffset endUtc, DateTimeOffset? intervalEndUtc)
        {
            DisplayName = config.DisplayName;
            State = state;
            IsActive = active;
            IsUnlocked = unlocked;
            IsJoined = persisted.joined;
            IsFailed = persisted.isFailed;
            EventId = definition.EventId;
            CurrentProgress = Mathf.Clamp(persisted.currentProgress, 0, definition.StepCount);
            BestProgress = Mathf.Clamp(persisted.bestProgress, 0, definition.StepCount);
            StepCount = definition.StepCount;
            JoinedUserCount = definition.JoinedUserCount;
            int[] counts = definition.IsValidUserCounts(persisted.userCountsInStep)
                ? persisted.userCountsInStep.ToArray()
                : definition.CreateUserCounts(persisted.crowdSeed);
            UserCountsInStep = Array.AsReadOnly(counts);
            CurrentUserCount = counts[CurrentProgress];
            LastPresentedProgress = Mathf.Clamp(persisted.lastPresentedProgress, 0, CurrentProgress);
            CrowdSeed = persisted.crowdSeed;
            PeriodKey = persisted.periodKey;
            PreparationRoundIndex = persisted.preparationRoundIndex;
            NeedsPreparation = state == StageChallengeState.Running && CurrentProgress == 0 &&
                !HasPendingProgress && !persisted.preparationComplete;
            RewardCoinPool = definition.RewardCoinPool;
            IntervalSeconds = definition.IntervalSeconds;
            EndUtc = endUtc;
            IntervalEndUtc = intervalEndUtc;
        }
    }

    [Serializable]
    internal sealed class StageChallengeEndSummary
    {
        public int bestProgress;
        public int stepCount;
        public int rewardCoinPool;
    }

    [Serializable]
    internal sealed class StageChallengePersistedState
    {
        public ActivityEndPageState endPage;
        public string contentPeriodKey;
        public string periodKey;
        public string rewardPeriodKey;
        public int eventId;
        public int currentProgress;
        public int bestProgress;
        public bool joined;
        public bool isFailed;
        public long intervalEndUtcUnixSeconds;
        public int crowdSeed;
        public int lastPresentedProgress;
        public bool preparationComplete;
        public int preparationRoundIndex;
        public List<int> userCountsInStep = new List<int>();
        public List<string> processedFactIds = new List<string>();
    }

    /// <summary>
    /// Stage Challenge 本地活动模块。页面只读取快照；所有可见对象、布局和适配均由 Prefab 持有。
    /// </summary>
    public sealed class StageChallengeActivityModule : IActivityModule, IActivityEntryProvider, IActivityEntrySchedule
    {
        public const string Id = "stage_challenge";
        public const string EntryId = "stage-challenge";
        private const string StateKey = "state";
        private const int StateSchemaVersion = 3;
        private bool m_IsClaiming;

        private readonly StageChallengeActivityConfig m_Config;
        private readonly IReadOnlyList<string> m_GameIds;
        private readonly HashSet<string> m_ProcessedFactIds = new HashSet<string>(StringComparer.Ordinal);
        private IActivityContext m_Context;
        private IDisposable m_LevelCompletedSubscription;
        private StageChallengePersistedState m_State;
        private bool m_IsInitialized;
        private bool m_AdoptExistingContent;
        private readonly Func<int> m_StageLevelProvider;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private StageChallengeTestModeModule m_TestModeModule;
#endif

        public string ModuleId => Id;
        public StageChallengeActivityConfig Config => m_Config;
        internal Func<int> ServerUnlockLevel { private get; set; }
        private int UnlockLevel => ServerUnlockLevel?.Invoke() ?? m_Config.UnlockLevel;
        public string LastLossFactId { get; private set; }
        public bool HasLossWarning
        {
            get
            {
                if (!m_IsInitialized || !IsOpen || UnlockLevel < 0 || !IsUnlocked() || m_State == null ||
                    !m_State.joined || m_State.isFailed) return false;
                StageChallengeEventDefinition definition = m_Config.GetEvent(m_State.eventId);
                return definition != null && m_State.currentProgress < definition.StepCount;
            }
        }
        public bool IsOpen
        {
            get
            {
                EnsurePeriod();
                return m_Config.IsOpenAt(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow);
            }
        }
        public DateTimeOffset? NextEntryRefreshUtc => m_Config.GetPeriod(
            m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).NextBoundaryUtc;
        public event Action EntriesChanged;
        public event Action StateChanged;

        public StageChallengeActivityModule(StageChallengeActivityConfig config,
            IReadOnlyList<string> gameIds = null, Func<int> stageLevelProvider = null)
        {
            m_Config = config ?? throw new ArgumentNullException(nameof(config));
            m_StageLevelProvider = stageLevelProvider ?? ActivityContentSelection.GetPlayerStageLevel;
            m_GameIds = gameIds == null ? Array.Empty<string>() : gameIds.ToArray();
        }

        public async UniTask InitializeAsync(IActivityContext context, CancellationToken cancellationToken)
        {
            if (m_IsInitialized) throw new InvalidOperationException("Stage Challenge is already initialized.");
            m_Config.ValidateConfiguration();
            m_Context = context ?? throw new ArgumentNullException(nameof(context));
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
            if (m_Context != null && m_State != null) await SaveStateAsync(CancellationToken.None);
            m_IsInitialized = false;
            m_Context = null;
        }

        public IReadOnlyList<ActivityEntryInfo> GetEntries()
        {
            if (!m_IsInitialized || !IsOpen) return Array.Empty<ActivityEntryInfo>();
            StageChallengeSnapshot snapshot = GetSnapshot();
            return new[]
            {
                new ActivityEntryInfo(EntryId, m_Config.EntryLabel, "chase_icon_all",
                    m_Config.ChallengeId, snapshot.IsActive, snapshot.IsUnlocked,
                    snapshot.IsUnlocked ? null : $"达到第 {UnlockLevel} 关后开启",
                    snapshot.State == StageChallengeState.Finished ? 1 : 0, 330, snapshot.EndUtc)
                { LockedUntilLevel = snapshot.IsUnlocked ? (int?)null : UnlockLevel }
            };
        }

        public async UniTask OpenEntryAsync(string entryId, CancellationToken cancellationToken)
        {
            if (!string.Equals(entryId, EntryId, StringComparison.Ordinal))
                throw new InvalidOperationException($"Unknown Stage Challenge entry '{entryId}'.");
            StageChallengeSnapshot snapshot = GetSnapshot();
            if (!snapshot.IsActive) throw new InvalidOperationException("Stage Challenge is not active.");
            if (!snapshot.IsUnlocked)
                throw new InvalidOperationException($"Stage Challenge unlocks at level {UnlockLevel}.");

            string pageKey = snapshot.HasPendingProgress
                ? StageChallengePageKeys.Main
                : snapshot.State switch
            {
                StageChallengeState.Interval => StageChallengePageKeys.Interval,
                StageChallengeState.Ready => StageChallengePageKeys.Start,
                StageChallengeState.Finished => StageChallengePageKeys.Main,
                _ => StageChallengePageKeys.Main
            };
            await OpenPageAsync(pageKey, cancellationToken);
        }

        internal UniTask<ActivityUiOpenResult> TryOpenStartAsync(CancellationToken cancellationToken) =>
            ActivityStartPage.OpenAsync(m_Context, StageChallengePageKeys.Start, this, GetOpenStartPeriod, cancellationToken);

        private ActivityPeriod? GetOpenStartPeriod() =>
            m_IsInitialized && IsOpen && IsUnlocked() ? m_Config.GetPeriod(m_Context.Clock.UtcNow) : (ActivityPeriod?)null;

        public StageChallengeSnapshot GetSnapshot()
        {
            EnsurePeriod();
            EnsureInitialized();
            DateTimeOffset now = m_Context.Clock.UtcNow;
            StageChallengeEventDefinition definition = ResolveEvent();
            EnsureCrowdState(definition, false);
            DateTimeOffset? intervalEnd = m_State.intervalEndUtcUnixSeconds > 0
                ? DateTimeOffset.FromUnixTimeSeconds(m_State.intervalEndUtcUnixSeconds)
                : null;
            bool active = m_Config.IsOpenAt(now);
            bool unlocked = IsUnlocked();
            StageChallengeState state;
            if (!active) state = StageChallengeState.Inactive;
            else if (!unlocked) state = StageChallengeState.Locked;
            else if (intervalEnd.HasValue && intervalEnd.Value > now) state = StageChallengeState.Interval;
            else if (m_State.currentProgress >= definition.StepCount && !m_State.isFailed)
                state = StageChallengeState.Finished;
            else state = m_State.joined ? StageChallengeState.Running : StageChallengeState.Ready;

            return new StageChallengeSnapshot(m_Config, definition, state, active, unlocked, m_State,
                m_Config.GetWindowEndUtc(now), intervalEnd);
        }

        public async UniTask JoinAsync(CancellationToken cancellationToken = default)
        {
            StageChallengeSnapshot snapshot = GetSnapshot();
            if (!snapshot.IsActive || !snapshot.IsUnlocked)
                throw new InvalidOperationException("Stage Challenge cannot be joined right now.");
            if (snapshot.IntervalEndUtc.HasValue && snapshot.IntervalEndUtc.Value > m_Context.Clock.UtcNow)
                throw new InvalidOperationException("Stage Challenge is in its retry interval.");
            StageChallengeEventDefinition definition = ResolveEvent();
            if (!m_State.joined)
            {
                m_State.preparationComplete = false;
                m_State.preparationRoundIndex++;
                m_State.currentProgress = 0;
                m_State.lastPresentedProgress = 0;
                m_State.isFailed = false;
                GenerateCrowdState(definition);
            }
            m_State.joined = true;
            m_State.isFailed = false;
            m_State.intervalEndUtcUnixSeconds = 0;
            await SaveStateAsync(cancellationToken);
            NotifyChanged();
        }

        public UniTask OpenMainAsync(CancellationToken cancellationToken = default) =>
            OpenPageAsync(StageChallengePageKeys.Main, cancellationToken);

        /// <summary>只确认实际看完并继续的本轮准备，不让旧页面消费新轮次的准备。</summary>
        public async UniTask<bool> ConfirmPreparationAsync(StageChallengeSnapshot presented,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StageChallengeSnapshot current = GetSnapshot();
            if (presented == null || !current.NeedsPreparation ||
                presented.PeriodKey != current.PeriodKey ||
                presented.PreparationRoundIndex != current.PreparationRoundIndex ||
                presented.EventId != current.EventId || presented.CrowdSeed != current.CrowdSeed) return false;

            StageChallengePersistedState state = m_State;
            state.preparationComplete = true;
            try { await SaveStateAsync(cancellationToken); }
            catch
            {
                state.preparationComplete = false;
                throw;
            }
            return ReferenceEquals(state, m_State);
        }

        /// <summary>首页队列只展示尚未确认的结果；开窗本身不消费待播放进度。</summary>
        public UniTask<ActivityUiOpenResult> OpenPendingProgressAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            StageChallengeSnapshot snapshot = GetSnapshot();
            if (!snapshot.IsActive || !snapshot.IsUnlocked || !snapshot.HasPendingProgress)
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable));
            return m_Context.UI.OpenAsync(new ActivityPageRequest(StageChallengePageKeys.Main, arguments: this),
                cancellationToken);
        }

        public UniTask OpenRulesAsync(CancellationToken cancellationToken = default) =>
            OpenPageAsync(StageChallengePageKeys.Details, cancellationToken);

        public UniTask OpenEndAsync(CancellationToken cancellationToken = default) =>
            OpenPageAsync(StageChallengePageKeys.End, cancellationToken);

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

        /// <summary>显式关闭当前轮次后进入 30 分钟间隔。</summary>
        public async UniTask EndRoundAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            StageChallengeEventDefinition definition = ResolveEvent();
            if (!m_State.joined || m_State.currentProgress >= definition.StepCount) return;
            BeginInterval(definition, resetProgress: false);
            await SaveStateAsync(cancellationToken);
            NotifyChanged();
        }

        /// <summary>领取通关者平分的金币，并为下一轮建立 30 分钟等待。</summary>
        public async UniTask<ActivityRewardReceipt> ClaimRewardAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            StageChallengeSnapshot snapshot = GetSnapshot();
            string grantId = BuildRewardGrantId(snapshot);
            if (!snapshot.IsActive || !snapshot.IsUnlocked || snapshot.IsFailed || snapshot.CurrentProgress < snapshot.StepCount)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed,
                    reason: "Stage Challenge has not been completed.");
            if (m_IsClaiming)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Pending,
                    reason: "Stage Challenge reward is already being claimed.");
            if (!m_Context.Rewards.CanGrant("currency.money", "profile"))
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Unsupported,
                    reason: "Currency rewards are not mapped by this game.");

            m_IsClaiming = true;
            try
            {
                ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(
                    new ActivityRewardRequest(grantId, m_Config.ChallengeId, "profile",
                        new[] { new ActivityRewardItem("currency.money", "count", snapshot.RewardCoinShare) }),
                    cancellationToken);
                if (receipt.Status == ActivityRewardStatus.Granted ||
                    receipt.Status == ActivityRewardStatus.AlreadyGranted)
                {
                    BeginInterval(ResolveEvent(), resetProgress: true);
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

        /// <summary>主页面完成跳跃与淘汰演出后确认进度，避免再次打开时重复播放。</summary>
        public void MarkProgressPresented(int progress)
        {
            EnsureInitialized();
            int presented = Mathf.Clamp(progress, 0, m_State.currentProgress);
            if (m_State.lastPresentedProgress == presented) return;
            m_State.lastPresentedProgress = presented;
            SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal string GetTestModeGameId()
        {
            foreach (string gameId in m_GameIds)
                if (!string.IsNullOrWhiteSpace(gameId)) return gameId;
            return null;
        }

        internal async UniTask SetTestEventAsync(int eventId)
        {
            if (!m_IsInitialized) return;
            StageChallengeEventDefinition definition = m_Config.GetEvent(eventId);
            if (definition == null)
                throw new ArgumentOutOfRangeException(nameof(eventId), eventId,
                    "Stage Challenge test event is not configured.");
            ResetTestState(definition);
            await SaveStateAsync(CancellationToken.None);
            NotifyChanged();
        }

        internal async UniTask JoinTestAsync()
        {
            if (!m_IsInitialized) return;
            StageChallengeEventDefinition definition = ResolveEvent();
            if (m_State.currentProgress >= definition.StepCount) ResetTestState(definition);
            if (!m_State.joined)
            {
                m_State.preparationComplete = false;
                m_State.preparationRoundIndex++;
                GenerateCrowdState(definition);
            }
            m_State.joined = true;
            m_State.isFailed = false;
            m_State.intervalEndUtcUnixSeconds = 0;
            await SaveStateAsync(CancellationToken.None);
            NotifyChanged();
        }

        internal async UniTask ResetTestStateAsync()
        {
            if (!m_IsInitialized) return;
            ResetTestState(ResolveEvent());
            await SaveStateAsync(CancellationToken.None);
            NotifyChanged();
        }

        internal void ProcessTestFacts(IReadOnlyList<ActivityLevelCompletedFact> facts)
        {
            if (!m_IsInitialized || facts == null || facts.Count == 0) return;
            bool changed = false;
            foreach (ActivityLevelCompletedFact fact in facts)
                changed |= ApplyLevelCompletedFact(fact, ignoreSchedule: true);
            if (changed) PersistStateAndNotify();
        }

        private void ResetTestState(StageChallengeEventDefinition definition)
        {
            m_ProcessedFactIds.Clear();
            m_State = new StageChallengePersistedState { eventId = definition.EventId };
            EnsureCrowdState(definition, true);
        }

#endif
        private void OnLevelCompleted(ActivityLevelCompletedFact fact)
        {
            if (ApplyLevelCompletedFact(fact, ignoreSchedule: false)) PersistStateAndNotify();
        }

        private bool ApplyLevelCompletedFact(ActivityLevelCompletedFact fact, bool ignoreSchedule)
        {
            EnsurePeriod();
            if (!ignoreSchedule && m_Config.WeeklySchedule.Enabled && fact != null &&
                (!m_Config.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Contains(fact.OccurredAtUtc) ||
                 (m_State != null && m_State.periodKey != m_Config.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Key))) return false;
            if (!m_IsInitialized || fact == null || !m_State.joined ||
                (!ignoreSchedule && (!IsOpen || !IsUnlocked())) ||
                !IsGameSource(fact.GameId) || !m_ProcessedFactIds.Add(fact.FactId)) return false;

            StageChallengeEventDefinition definition = ResolveEvent();
            if (fact.Won)
            {
                m_State.currentProgress = Mathf.Min(definition.StepCount, m_State.currentProgress + 1);
                m_State.bestProgress = Mathf.Max(m_State.bestProgress, m_State.currentProgress);
                m_State.isFailed = false;
                if (m_State.currentProgress >= definition.StepCount) m_State.joined = false;
            }
            else
            {
                // 失败也先推进到下一格，再在同一段演出中淘汰玩家头像。
                LastLossFactId = fact.FactId;
                m_State.currentProgress = Mathf.Min(definition.StepCount, m_State.currentProgress + 1);
                m_State.joined = false;
                m_State.isFailed = true;
                BeginInterval(definition, resetProgress: false);
            }
            return true;
        }

        private StageChallengeEventDefinition ResolveEvent()
        {
            StageChallengeEventDefinition definition = m_Config.GetEvent(m_State.eventId) ?? m_Config.GetCurrentEvent();
            if (definition == null) throw new InvalidOperationException("Stage Challenge has no active event definition.");
            if (m_State.eventId != definition.EventId)
            {
                m_State.eventId = definition.EventId;
                m_State.currentProgress = 0;
                m_State.bestProgress = 0;
                m_State.joined = false;
                m_State.isFailed = false;
                m_State.intervalEndUtcUnixSeconds = 0;
                m_State.crowdSeed = 0;
                m_State.lastPresentedProgress = 0;
                m_State.userCountsInStep = new List<int>();
            }
            return definition;
        }

        private bool IsUnlocked()
        {
#if UNITY_EDITOR
            if (m_Config.EditorAlwaysOpen && (ServerUnlockLevel == null || !Application.isPlaying)) return true;
#endif
            return Ads.AdsServerConfig.IsPrimaryStageUnlocked(UnlockLevel);
        }

        private bool IsGameSource(string gameId)
        {
            foreach (string registered in m_GameIds)
                if (string.Equals(registered, gameId, StringComparison.Ordinal)) return true;
            return false;
        }

        private async UniTask LoadStateAsync(CancellationToken cancellationToken)
        {
            m_ProcessedFactIds.Clear();
            ActivityStorageReadResult read = await m_Context.Storage.ReadAsync(StateKey, cancellationToken);
            if (read.Status == ActivityStorageReadStatus.Corrupt)
                throw new InvalidOperationException("Stage Challenge save data is corrupt: " + read.Error);
            if (read.Status == ActivityStorageReadStatus.Missing)
            {
                ResetState();
                return;
            }

            m_State = JsonUtility.FromJson<StageChallengePersistedState>(read.Payload);
            m_AdoptExistingContent = m_State != null && string.IsNullOrEmpty(m_State.contentPeriodKey);
            if (m_State == null || read.SchemaVersion > StateSchemaVersion)
            {
                ResetState();
                return;
            }
            bool migrated = read.SchemaVersion < StateSchemaVersion;
            m_State.processedFactIds ??= new List<string>();
            foreach (string factId in m_State.processedFactIds)
                if (!string.IsNullOrWhiteSpace(factId)) m_ProcessedFactIds.Add(factId);
            StageChallengeEventDefinition definition = ResolveEvent();
            EnsureCrowdState(definition, migrated);
            if (migrated) await SaveStateAsync(cancellationToken);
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
                    m_State.eventId = m_Config.ContentSelection.Select(m_StageLevelProvider(), lastEvent, m_Config.GetCurrentEvent().EventId);
                    m_State.contentPeriodKey = contentPeriod;
                    EnsureCrowdState(ResolveEvent(), true);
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
            m_ProcessedFactIds.Clear();
            StageChallengeEventDefinition definition = m_Config.GetCurrentEvent();
            m_State = new StageChallengePersistedState { eventId = definition?.EventId ?? 0, endPage = m_State?.endPage };
            if (definition != null) EnsureCrowdState(definition, true);
        }

        private void GenerateCrowdState(StageChallengeEventDefinition definition)
        {
            long timestamp = m_Context?.Clock.UtcNow.ToUnixTimeSeconds() ?? 0L;
            m_State.crowdSeed = unchecked((int)(timestamp ^ ((long)definition.EventId << 24) ^
                ((long)m_State.bestProgress << 8)));
            m_State.userCountsInStep = definition.CreateUserCounts(m_State.crowdSeed).ToList();
            m_State.lastPresentedProgress = Mathf.Clamp(m_State.currentProgress, 0, definition.StepCount);
        }

        private void EnsureCrowdState(StageChallengeEventDefinition definition, bool alignPresentedProgress)
        {
            m_State.userCountsInStep ??= new List<int>();
            if (!definition.IsValidUserCounts(m_State.userCountsInStep))
                m_State.userCountsInStep = definition.CreateUserCounts(m_State.crowdSeed).ToList();
            m_State.currentProgress = Mathf.Clamp(m_State.currentProgress, 0, definition.StepCount);
            m_State.bestProgress = Mathf.Clamp(Mathf.Max(m_State.bestProgress, m_State.currentProgress), 0,
                definition.StepCount);
            if (alignPresentedProgress) m_State.lastPresentedProgress = m_State.currentProgress;
            m_State.lastPresentedProgress = Mathf.Clamp(m_State.lastPresentedProgress, 0,
                m_State.currentProgress);
        }

        private async UniTask SaveStateAsync(CancellationToken cancellationToken)
        {
            if (m_Context == null || m_State == null) return;
            ObserveEndPage(m_Config.GetPeriod(m_Context.Clock.UtcNow));
            m_State.processedFactIds = m_ProcessedFactIds.OrderBy(id => id, StringComparer.Ordinal).ToList();
            await m_Context.Storage.WriteAsync(StateKey, JsonUtility.ToJson(m_State), StateSchemaVersion,
                cancellationToken);
            await m_Context.Storage.FlushAsync(cancellationToken);
        }

        private bool ObserveEndPage(ActivityPeriod period)
        {
            string legacyPeriodKey = m_State.endPage == null || !m_State.endPage.initialized ? m_State.periodKey : null;
            m_State.endPage ??= new ActivityEndPageState();
            StageChallengeEventDefinition definition = ResolveEvent();
            string summary = JsonUtility.ToJson(new StageChallengeEndSummary
            {
                bestProgress = m_State.bestProgress, stepCount = definition.StepCount, rewardCoinPool = definition.RewardCoinPool
            });
            return m_State.endPage.Observe(period, m_Context.Clock.UtcNow, IsUnlocked(), summary,
                legacyPeriodKey, m_Config.GetPeriod);
        }

        private void BeginInterval(StageChallengeEventDefinition definition, bool resetProgress)
        {
            m_State.joined = false;
            m_State.intervalEndUtcUnixSeconds = m_Context.Clock.UtcNow
                .AddSeconds(definition.IntervalSeconds).ToUnixTimeSeconds();
            if (!resetProgress) return;
            m_State.currentProgress = 0;
            m_State.lastPresentedProgress = 0;
            m_State.bestProgress = 0;
            m_State.isFailed = false;
            GenerateCrowdState(definition);
        }

        private string BuildRewardGrantId(StageChallengeSnapshot snapshot) =>
            $"{m_Config.ChallengeId}:{snapshot.EventId}:{snapshot.CrowdSeed}" + ActivityWeeklySchedule.GrantSuffix(m_State?.rewardPeriodKey);

        private async UniTask OpenPageAsync(string pageKey, CancellationToken cancellationToken)
        {
            EnsureInitialized();
            ActivityUiOpenResult result = await m_Context.UI.OpenAsync(
                new ActivityPageRequest(pageKey, arguments: this), cancellationToken);
            if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                throw new InvalidOperationException(result.Reason ?? "The Stage Challenge page could not be opened.");
        }

        private void PersistStateAndNotify()
        {
            SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
            NotifyChanged();
        }

        private void EnsureInitialized()
        {
            EnsurePeriod();
            if (!m_IsInitialized || m_Context == null || m_State == null)
                throw new InvalidOperationException("Stage Challenge is not initialized.");
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private void RegisterTestModeModule()
        {
            if (GameEntry.TestMode == null || m_TestModeModule != null) return;
            var module = new StageChallengeTestModeModule(this);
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
