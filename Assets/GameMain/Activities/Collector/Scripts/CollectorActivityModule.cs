using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas.Activities.Collector
{
    public static class CollectorPageKeys
    {
        public const string Main = "main";
        public const string Rules = "rules";
        public const string Start = "start";
    }

    public sealed class CollectorTaskSnapshot
    {
        public int Tier { get; }
        public int RequiredCount { get; }
        public CollectorRewardDefinition Reward { get; }
        public IReadOnlyList<RewardEntry> Rewards { get; }
        public bool IsReached { get; }
        public bool IsClaimed { get; }
        public bool CanClaim { get; }

        internal CollectorTaskSnapshot(CollectorTaskDefinition definition, bool reached, bool claimed,
            bool canClaim)
        {
            Tier = definition.Tier;
            RequiredCount = definition.RequiredCount;
            Reward = definition.Reward;
            Rewards = definition.Rewards;
            IsReached = reached;
            IsClaimed = claimed;
            CanClaim = canClaim;
        }
    }

    /// <summary>Collector 页面和首页使用的只读摘要；不暴露活动存档对象。</summary>
    public sealed class CollectorSnapshot
    {
        public string CollectorId { get; }
        public string DisplayName { get; }
        public bool IsActive { get; }
        public bool IsUnlocked { get; }
        /// <summary>当前档已收集数量；完成一档后会回到 0。</summary>
        public int CollectedCount { get; }
        /// <summary>当前档目标数量。</summary>
        public int TargetCount { get; }
        public int CurrentTaskProgress => CollectedCount;
        public float Progress01 { get; }
        public DateTimeOffset EndUtc { get; }
        public IReadOnlyList<CollectorTaskSnapshot> Tasks { get; }
        public CollectorTaskSnapshot CurrentTask { get; }
        public CollectorTaskSnapshot NextTask { get; }

        internal CollectorSnapshot(CollectorActivityConfig config, bool active, bool unlocked, int collectedCount,
            IReadOnlyList<CollectorTaskSnapshot> tasks, CollectorTaskSnapshot currentTask,
            CollectorTaskSnapshot nextTask, float progress01, DateTimeOffset endUtc)
        {
            CollectorId = config.CollectorId;
            DisplayName = config.DisplayName;
            IsActive = active;
            IsUnlocked = unlocked;
            CollectedCount = collectedCount;
            TargetCount = currentTask != null ? currentTask.RequiredCount : config.TargetCount;
            Progress01 = Mathf.Clamp01(progress01);
            EndUtc = endUtc;
            Tasks = tasks ?? Array.Empty<CollectorTaskSnapshot>();
            CurrentTask = currentTask;
            NextTask = nextTask;
        }
    }

    [Serializable]
    internal sealed class CollectorPersistedState
    {
        public string periodKey;
        public string rewardPeriodKey;
        public string collectorId;
        public int currentTaskIndex;
        public int collectedCount;
        public long pendingHomeTiles;
        public List<int> claimedTiers = new List<int>();
        public List<string> processedFactIds = new List<string>();
    }

    /// <summary>
    /// Collector 活动模块：从目标游戏的通关事实收集当前档数量，提供首页摘要和主页面数据。
    /// 规则状态、去重记录和领取状态均由本模块存储，公共宿主只管理生命周期。
    /// </summary>
    public sealed class CollectorActivityModule : IActivityModule, IActivityEntryProvider, IActivityEntrySchedule
    {
        public const string Id = "collector";
        private const string StateKey = "state";
        private const int StateSchemaVersion = 2;

        private readonly CollectorActivityConfig m_Config;
        private readonly IReadOnlyList<string> m_GameIds;
        private readonly HashSet<int> m_ClaimedTiers = new HashSet<int>();
        private readonly HashSet<string> m_ProcessedFactIds = new HashSet<string>(StringComparer.Ordinal);
        private IActivityContext m_Context;
        private IDisposable m_TilesClearedSubscription;
        private CollectorPersistedState m_State;
        private bool m_IsInitialized;
        private int m_PendingClaims;
        private long m_HomeCollectionRevision;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private CollectorTestModeModule m_TestModeModule;
#endif

        public string ModuleId => Id;
        public CollectorActivityConfig Config => m_Config;
        internal Func<int> ServerUnlockLevel { private get; set; }
        private int UnlockLevel => ServerUnlockLevel?.Invoke() ?? m_Config.UnlockLevel;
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

        public CollectorActivityModule(CollectorActivityConfig config, IReadOnlyList<string> gameIds = null)
        {
            m_Config = config ?? throw new ArgumentNullException(nameof(config));
            m_GameIds = gameIds == null ? Array.Empty<string>() : new List<string>(gameIds).AsReadOnly();
        }

        public async UniTask InitializeAsync(IActivityContext context, CancellationToken cancellationToken)
        {
            if (m_IsInitialized) throw new InvalidOperationException("Collector is already initialized.");
            m_Config.ValidateConfiguration();
            m_Context = context ?? throw new ArgumentNullException(nameof(context));
            cancellationToken.ThrowIfCancellationRequested();

            await LoadStateAsync(cancellationToken);
            EnsurePeriod();
            m_HomeCollectionRevision++;
            m_TilesClearedSubscription = m_Context.GameFacts.Subscribe<ActivityTilesClearedFact>(RecordClearedTiles);
            m_IsInitialized = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            RegisterTestModeModule();
#endif
            NotifyChanged();
        }

        public async UniTask ShutdownAsync()
        {
            m_TilesClearedSubscription?.Dispose();
            m_TilesClearedSubscription = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            UnregisterTestModeModule();
#endif
            if (m_Context != null && m_State != null)
                await SaveStateAsync(CancellationToken.None);
            m_IsInitialized = false;
            m_Context = null;
        }

        public IReadOnlyList<ActivityEntryInfo> GetEntries()
        {
            if (!m_IsInitialized || !IsOpen) return Array.Empty<ActivityEntryInfo>();

            CollectorSnapshot snapshot = GetSnapshot();
            string unavailableReason = !snapshot.IsActive
                ? LocalizationKeys.Activity_Unavailable
                : !snapshot.IsUnlocked
                    ? $"达到第 {UnlockLevel} 关后开启"
                    : null;
            return new[]
            {
                new ActivityEntryInfo(
                    "main",
                    m_Config.EntryLabel,
                    "collector",
                    visible: true,
                    interactable: snapshot.IsActive && snapshot.IsUnlocked,
                    unavailableReasonKey: unavailableReason,
                    badgeCount: GetAvailableClaimCount(snapshot),
                    order: 80,
                    countdownEndUtc: snapshot.EndUtc)
                { LockedUntilLevel = snapshot.IsUnlocked ? (int?)null : UnlockLevel }
            };
        }

        public async UniTask OpenEntryAsync(string entryId, CancellationToken cancellationToken)
        {
            if (!string.Equals(entryId, CollectorPageKeys.Main, StringComparison.Ordinal))
                throw new ArgumentException("Unknown collector entry.", nameof(entryId));
            EnsureCanOpen();
            ActivityUiOpenResult result = await TryOpenStartAsync(cancellationToken);
            if (result.Status == ActivityUiOpenStatus.Unavailable)
                await OpenMainAsync(cancellationToken);
            else if (result.Status == ActivityUiOpenStatus.Failed)
                throw new InvalidOperationException(result.Reason ?? "The collector start page could not be opened.");
        }

        internal UniTask<ActivityUiOpenResult> TryOpenStartAsync(CancellationToken cancellationToken) =>
            ActivityStartPage.OpenAsync(m_Context, CollectorPageKeys.Start, this, GetOpenStartPeriod, cancellationToken);

        private ActivityPeriod? GetOpenStartPeriod() =>
            m_IsInitialized && IsOpen && IsUnlocked() ? m_Config.GetPeriod(m_Context.Clock.UtcNow) : (ActivityPeriod?)null;

        internal UniTask OpenMainAsync(CancellationToken cancellationToken)
        {
            EnsureCanOpen();
            return OpenPageAsync(CollectorPageKeys.Main, cancellationToken);
        }

        public UniTask OpenRulesAsync(CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            return OpenPageAsync(CollectorPageKeys.Rules, cancellationToken);
        }

        public CollectorSnapshot GetSnapshot()
        {
            EnsurePeriod();
            DateTimeOffset now = m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
            bool active = m_Config.IsActiveAt(now);
            bool unlocked = IsUnlocked();
            int taskCount = m_Config.Tasks.Count;
            int activeTaskIndex = Mathf.Clamp(m_State?.currentTaskIndex ?? 0, 0, taskCount);
            bool allTasksCompleted = activeTaskIndex >= taskCount;
            int collected = GetCurrentCollectedCount(activeTaskIndex);

            var tasks = new List<CollectorTaskSnapshot>(taskCount);
            CollectorTaskSnapshot current = null;
            CollectorTaskSnapshot next = null;
            for (int index = 0; index < taskCount; index++)
            {
                CollectorTaskDefinition definition = m_Config.Tasks[index];
                bool claimed = m_ClaimedTiers.Contains(definition.Tier);
                bool reached = index < activeTaskIndex;
                bool canClaim = active && unlocked && reached && !claimed && CanGrantAll(definition.Rewards);
                var task = new CollectorTaskSnapshot(definition, reached, claimed, canClaim);
                tasks.Add(task);

                if (index == activeTaskIndex && !allTasksCompleted)
                    current = task;
                else if (index == activeTaskIndex + 1 && !allTasksCompleted)
                    next = task;
            }

            // 全部档位完成后仍展示最后一档奖励，便于首页保持稳定的完成态。
            if (current == null && tasks.Count > 0)
                current = tasks[tasks.Count - 1];

            int required = current != null ? current.RequiredCount : m_Config.TargetCount;
            int displayedCollected = allTasksCompleted && current != null ? required : collected;
            float progress = allTasksCompleted ? 1f : required > 0
                ? Mathf.Clamp01(collected / (float)required)
                : 0f;
            return new CollectorSnapshot(m_Config, active, unlocked, displayedCollected, tasks.AsReadOnly(), current, next,
                progress, m_Config.GetPeriod(now).EndUtc);
        }

        /// <summary>领取一个已达成的里程碑；具体经济入账由活动奖励网关负责。</summary>
        public async UniTask<ActivityRewardReceipt> ClaimAsync(int tier,
            CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            CollectorTaskDefinition definition = m_Config.GetTask(tier);
            if (definition == null) throw new ArgumentOutOfRangeException(nameof(tier));
            string grantId = BuildGrantId(tier);
            if (m_ClaimedTiers.Contains(tier))
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.AlreadyGranted);

            CollectorSnapshot snapshot = GetSnapshot();
            CollectorTaskSnapshot taskSnapshot = null;
            foreach (CollectorTaskSnapshot task in snapshot.Tasks)
            {
                if (task.Tier == tier)
                {
                    taskSnapshot = task;
                    break;
                }
            }
            if (taskSnapshot == null || !taskSnapshot.IsReached)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed,
                    reason: "Insufficient collector progress.");
            if (!CanGrantAll(definition.Rewards))
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Unsupported,
                    reason: "One or more reward types are not mapped by this game.");

            var items = new List<ActivityRewardItem>(definition.Rewards.Count);
            foreach (RewardEntry reward in definition.Rewards)
                items.Add(new ActivityRewardItem(reward.ResourceKey, reward.Unit, reward.RequestAmount));

            m_PendingClaims++;
            try
            {
                ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(
                    new ActivityRewardRequest(grantId, m_Config.CollectorId, "profile", items), cancellationToken);
                if (receipt.Status == ActivityRewardStatus.Granted || receipt.Status == ActivityRewardStatus.AlreadyGranted)
                {
                    m_ClaimedTiers.Add(tier);
                    await SaveStateAsync(cancellationToken);
                    NotifyChanged();
                }
                return receipt;
            }
            finally
            {
                m_PendingClaims--;
                EnsurePeriod();
                NotifyChanged();
            }
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal string GetTestModeGameId()
        {
            foreach (string gameId in m_GameIds)
                if (!string.IsNullOrWhiteSpace(gameId)) return gameId;
            return null;
        }

        internal async UniTask ResetTestStateAsync()
        {
            if (!m_IsInitialized) return;
            ResetState();
            await SaveStateAsync(CancellationToken.None);
            NotifyChanged();
        }

#endif

        private ActivityPeriod GetCurrentPeriod() => m_Config.GetPeriod(m_Context.Clock.UtcNow);

        internal (long Count, long Revision) GetPendingHomeCollection()
        {
            EnsurePeriod();
            return CanCollectNow() ? (m_State.pendingHomeTiles, m_HomeCollectionRevision) : default;
        }

        private bool CanCollectNow()
        {
            if (!m_IsInitialized || m_State == null || !IsUnlocked()) return false;
            DateTimeOffset now = m_Context.Clock.UtcNow;
            ActivityPeriod period = m_Config.GetPeriod(now);
            return period.Contains(now) && (!m_Config.WeeklySchedule.Enabled || m_State.periodKey == period.Key);
        }

        internal async UniTask<bool> CompleteHomeCollectionAsync(long amount, long revision)
        {
            EnsurePeriod();
            if (!CanCollectNow() || revision != m_HomeCollectionRevision ||
                amount <= 0 || amount > m_State.pendingHomeTiles) return false;

            m_HomeCollectionRevision++;
            m_State.pendingHomeTiles -= amount;
            while (amount > 0 && m_State.currentTaskIndex < m_Config.Tasks.Count)
            {
                int required = GetRequiredCount(m_State.currentTaskIndex);
                int credited = (int)Math.Min(required - m_State.collectedCount, amount);
                m_State.collectedCount += credited;
                amount -= credited;
                if (m_State.collectedCount < required) break;
                m_State.currentTaskIndex++;
                m_State.collectedCount = 0;
            }
            if (m_State.currentTaskIndex >= m_Config.Tasks.Count) m_State.pendingHomeTiles = 0;

            try { await SaveStateAsync(m_Context.LifetimeToken); }
            finally { NotifyChanged(); }
            return true;
        }

        internal bool HasClaimableRewards()
        {
            EnsurePeriod();
            return CanCollectNow() && m_State.currentTaskIndex > m_ClaimedTiers.Count &&
                GetAvailableClaimCount(GetSnapshot()) > 0;
        }

        internal async UniTask<bool> ClaimReachedRewardsAsync(CancellationToken cancellationToken,
            Func<CollectorTaskSnapshot, UniTask<ActivityRewardReceipt>> claim = null)
        {
            if (!HasClaimableRewards()) return false;
            var state = m_State;
            bool granted = false;
            foreach (CollectorTaskSnapshot task in GetSnapshot().Tasks)
            {
                if (!task.CanClaim) continue;
                EnsurePeriod();
                if (cancellationToken.IsCancellationRequested || !ReferenceEquals(state, m_State) || !CanCollectNow())
                    break;

                ActivityRewardReceipt receipt = await (claim != null ? claim(task) : ClaimAsync(task.Tier));
                granted |= receipt.Status == ActivityRewardStatus.Granted;
            }
            return granted;
        }

        internal void RecordClearedTiles(ActivityTilesClearedFact fact)
        {
            EnsurePeriod();
            if (fact == null || !CanCollectNow() || !IsGameSource(fact.GameId) ||
                !GetCurrentPeriod().Contains(fact.OccurredAtUtc) ||
                m_State.currentTaskIndex >= m_Config.Tasks.Count ||
                !m_ProcessedFactIds.Add(fact.FactId)) return;

            long room = long.MaxValue - m_State.pendingHomeTiles;
            m_State.pendingHomeTiles += Math.Min(room, fact.Count);
            SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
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
            // A module instance can be initialized again after a clean shutdown in tests or
            // an editor session; never carry the previous in-memory sets into the new load.
            m_ClaimedTiers.Clear();
            m_ProcessedFactIds.Clear();
            ActivityStorageReadResult read = await m_Context.Storage.ReadAsync(StateKey, cancellationToken);
            if (read.Status == ActivityStorageReadStatus.Corrupt)
                throw new InvalidOperationException("Collector save data is corrupt: " + read.Error);
            if (read.Status == ActivityStorageReadStatus.Missing)
            {
                ResetState();
                return;
            }

            // Schema 1 stored one cumulative counter. It cannot be losslessly interpreted
            // after switching to per-task progress, so start the activity with a clean state.
            if (read.SchemaVersion < StateSchemaVersion)
            {
                ResetState();
                await SaveStateAsync(cancellationToken);
                return;
            }

            m_State = JsonUtility.FromJson<CollectorPersistedState>(read.Payload);
            if (m_State == null) throw new InvalidOperationException("Collector save data is invalid.");
            if (!string.Equals(m_State.collectorId, m_Config.CollectorId, StringComparison.Ordinal))
            {
                ResetState();
                await SaveStateAsync(cancellationToken);
                return;
            }

            int taskCount = m_Config.Tasks.Count;
            m_State.currentTaskIndex = Mathf.Clamp(m_State.currentTaskIndex, 0, taskCount);
            int required = GetRequiredCount(m_State.currentTaskIndex);
            m_State.collectedCount = required > 0
                ? Mathf.Clamp(m_State.collectedCount, 0, required)
                : 0;
            m_State.pendingHomeTiles = required > 0 ? Math.Max(0, m_State.pendingHomeTiles) : 0;
            m_State.claimedTiers ??= new List<int>();
            m_State.processedFactIds ??= new List<string>();
            foreach (int tier in m_State.claimedTiers)
                if (m_Config.GetTask(tier) != null) m_ClaimedTiers.Add(tier);
            foreach (string factId in m_State.processedFactIds)
                if (!string.IsNullOrWhiteSpace(factId)) m_ProcessedFactIds.Add(factId);
        }

        // Old saves adopt this period without losing progress or changing existing reward receipts.
        // Later periods reset through the module's existing reset path and get distinct grant IDs.
        private void EnsurePeriod()
        {
            if (m_Context == null || m_State == null || !m_Config.WeeklySchedule.Enabled || m_PendingClaims > 0) return;
            ActivityPeriod period = m_Config.GetPeriod(m_Context.Clock.UtcNow);
            if (string.Equals(m_State.periodKey, period.Key, StringComparison.Ordinal)) return;
            if (!string.IsNullOrEmpty(m_State.periodKey))
            {
                ResetState();
                m_State.rewardPeriodKey = period.Key;
            }
            m_State.periodKey = period.Key;
            SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
        }

        private void ResetState()
        {
            m_HomeCollectionRevision++;
            m_ClaimedTiers.Clear();
            m_ProcessedFactIds.Clear();
            m_State = new CollectorPersistedState
            {
                collectorId = m_Config.CollectorId,
                currentTaskIndex = 0,
                collectedCount = 0
            };
        }

        private async UniTask SaveStateAsync(CancellationToken cancellationToken)
        {
            if (m_Context == null || m_State == null) return;
            m_State.collectorId = m_Config.CollectorId;
            m_State.claimedTiers = new List<int>(m_ClaimedTiers);
            m_State.claimedTiers.Sort();
            m_State.processedFactIds = new List<string>(m_ProcessedFactIds);
            m_State.processedFactIds.Sort(StringComparer.Ordinal);
            await m_Context.Storage.WriteAsync(StateKey, JsonUtility.ToJson(m_State), StateSchemaVersion,
                cancellationToken);
            await m_Context.Storage.FlushAsync(cancellationToken);
        }

        internal bool IsUnlocked()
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

        private int GetAvailableClaimCount(CollectorSnapshot snapshot)
        {
            if (!snapshot.IsActive || !snapshot.IsUnlocked) return 0;
            int count = 0;
            foreach (CollectorTaskSnapshot task in snapshot.Tasks)
                if (task.CanClaim) count++;
            return count;
        }

        private int GetCurrentCollectedCount(int activeTaskIndex)
        {
            int required = GetRequiredCount(activeTaskIndex);
            if (required <= 0 || m_State == null) return 0;
            return Mathf.Clamp(m_State.collectedCount, 0, required);
        }

        private int GetRequiredCount(int taskIndex)
        {
            return taskIndex == m_Config.Tasks.Count ? 0 : m_Config.Tasks[taskIndex].RequiredCount;
        }

        private async UniTask OpenPageAsync(string pageKey, CancellationToken cancellationToken)
        {
            ActivityUiOpenResult result = await m_Context.UI.OpenAsync(
                new ActivityPageRequest(pageKey, arguments: this), cancellationToken);
            if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                throw new InvalidOperationException(result.Reason ?? "The collector page could not be opened.");
        }

        private void EnsureCanOpen()
        {
            if (!m_IsInitialized) throw new InvalidOperationException("Collector is not initialized.");
            if (!IsOpen) throw new InvalidOperationException("Collector is not active.");
            if (!IsUnlocked()) throw new InvalidOperationException($"Collector unlocks at level {UnlockLevel}.");
        }

        private string BuildGrantId(int tier) =>
            string.Concat(Id, "/", m_Config.CollectorId, "/tier/", tier.ToString(CultureInfo.InvariantCulture), ActivityWeeklySchedule.GrantSuffix(m_State?.rewardPeriodKey));

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private void RegisterTestModeModule()
        {
            if (GameEntry.TestMode == null || m_TestModeModule != null) return;
            var module = new CollectorTestModeModule(this);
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
