using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas.Activities.GridSearch.UI;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    public static class GridSearchPageKeys
    {
        public const string Start = "start";
        public const string Main = "main";
        public const string Details = "details";
        public const string End = "end";
    }

    [Serializable]
    internal sealed class GridSearchPersistedState
    {
        public ActivityEndPageState endPage;
        public string contentPeriodKey;
        public string periodKey;
        public string rewardPeriodKey;
        public int eventId;
        public int stepId;
        public int pickaxeCount;
        public List<int> openCellIds = new List<int>();
        public List<int> collectedGemIds = new List<int>();
        public List<int> claimedRewardStepIds = new List<int>();
        public List<string> processedFactIds = new List<string>();
        public List<GridSearchStageLayout> layouts;
    }

    /// <summary>
    /// GridSearch 当前开发阶段的首页测试入口。模块持有并保存最近一次棋盘快照，
    /// 页面只负责展示和持续回传 GridSearchBoardModel 的状态。
    /// </summary>
    public sealed class GridSearchActivityModule : IActivityModule, IActivityEntryProvider, IActivityEntrySchedule
    {
        public const string Id = "grid_search";
        public const string PickaxeResourceKey = "grid_search.pickaxe";
        internal const string MainEntryId = "main";
        private const string StateKey = "state";
        private const int StateSchemaVersion = 3;
        private const int DefaultStepId = 1;

        private readonly GridSearchActivityConfig m_Config;
        private readonly HashSet<int> m_ClaimedRewardStepIds = new HashSet<int>();
        private readonly HashSet<string> m_ProcessedFactIds = new HashSet<string>(StringComparer.Ordinal);
        private IDisposable m_LevelCompletedSubscription;
        private GridSearchBoardOpenArgs m_OpenArgs;
        private IActivityContext m_Context;
        private GridSearchPersistedState m_State;
        private bool m_IsInitialized;
        private bool m_AdoptExistingContent;
        private readonly Func<int> m_StageLevelProvider;
        private bool m_IsClaimingReward;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private GridSearchTestModeModule m_TestModeModule;
        private readonly GridSearchBoardTestControls m_TestControls = new GridSearchBoardTestControls();
        private bool m_IgnoreBoardStateChanges;
#endif
        private int m_PendingHomePickaxes;
        private long m_HomePickaxeRevision;

        public string ModuleId => Id;
        public GridSearchActivityConfig Config => m_Config;
        internal Func<int> ServerUnlockLevel { private get; set; }
        private int UnlockLevel => ServerUnlockLevel?.Invoke() ?? 0;
        private bool IsUnlocked() => Ads.AdsServerConfig.IsPrimaryStageUnlocked(UnlockLevel);
        public bool IsOpen
        {
            get
            {
                EnsurePeriod();
                return m_Config.ScheduleConfig.IsActiveAt(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow);
            }
        }
        public DateTimeOffset? NextEntryRefreshUtc => m_Config.ScheduleConfig.GetPeriod(
            m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).NextBoundaryUtc;

        public event Action EntriesChanged;

        public GridSearchActivityModule(GridSearchActivityConfig config, Func<int> stageLevelProvider = null)
        {
            m_Config = config ?? throw new ArgumentNullException(nameof(config));
            m_StageLevelProvider = stageLevelProvider ?? ActivityContentSelection.GetPlayerStageLevel;
        }

        public async UniTask InitializeAsync(IActivityContext context, CancellationToken cancellationToken)
        {
            if (m_IsInitialized) throw new InvalidOperationException("GridSearch is already initialized.");
            cancellationToken.ThrowIfCancellationRequested();
            m_Config.ValidateConfiguration();
            m_Context = context ?? throw new ArgumentNullException(nameof(context));
            await LoadStateAsync(cancellationToken);
            EnsurePeriod();
            m_IsInitialized = true;
            m_LevelCompletedSubscription = m_Context.GameFacts?.Subscribe<ActivityLevelCompletedFact>(OnLevelCompleted);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            RegisterTestModeModule();
#endif
        }

        public async UniTask ShutdownAsync()
        {
            m_LevelCompletedSubscription?.Dispose();
            m_LevelCompletedSubscription = null;
            m_OpenArgs = null;
            ResetHomePickaxePresentation();
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            UnregisterTestModeModule();
            m_TestControls.ClearListeners();
#endif
            if (m_Context != null && m_State != null)
                await SaveStateAsync(CancellationToken.None);
            m_IsInitialized = false;
            m_Context = null;
        }

        public IReadOnlyList<ActivityEntryInfo> GetEntries()
        {
            if (!m_IsInitialized || !IsOpen) return Array.Empty<ActivityEntryInfo>();
            bool unlocked = IsUnlocked();
            return new[]
            {
                new ActivityEntryInfo(MainEntryId, LocalizationKeys.Activity_Entry_GridSearch, "grid_search", interactable: unlocked, order: 70,
                    badgeCount: unlocked && HasUnclaimedStageReward() ? 1 : 0,
                    countdownEndUtc: m_Config.ScheduleConfig.GetPeriod(GetUtcNow()).EndUtc)
                { LockedUntilLevel = unlocked ? (int?)null : UnlockLevel }
            };
        }

        private bool HasUnclaimedStageReward()
        {
            int completedStepCount = GetCompletedStepCount();
            for (int stepId = 1; stepId <= completedStepCount; stepId++)
                if (!m_ClaimedRewardStepIds.Contains(stepId)) return true;
            return false;
        }

        public async UniTask OpenEntryAsync(string entryId, CancellationToken cancellationToken)
        {
            if (!string.Equals(entryId, MainEntryId, StringComparison.Ordinal))
                throw new ArgumentException("Unknown GridSearch entry.", nameof(entryId));
            if (!m_IsInitialized || m_Context == null)
                throw new InvalidOperationException("GridSearch is not initialized.");

            await OpenMainAsync(cancellationToken);
        }

        public UniTask OpenStartAsync(CancellationToken cancellationToken = default)
        {
            return OpenModulePageAsync(GridSearchPageKeys.Start, this, cancellationToken);
        }

        internal UniTask<ActivityUiOpenResult> TryOpenStartAsync(CancellationToken cancellationToken) =>
            ActivityStartPage.OpenAsync(m_Context, GridSearchPageKeys.Start, this, GetOpenStartPeriod, cancellationToken);

        private ActivityPeriod? GetOpenStartPeriod() =>
            m_IsInitialized && IsOpen && IsUnlocked() ? m_Config.ScheduleConfig.GetPeriod(m_Context.Clock.UtcNow) : (ActivityPeriod?)null;

        internal Func<long> CreateStartCountdownSource()
        {
            DateTimeOffset now = GetUtcNow();
            ActivityPeriod period = m_Config.ScheduleConfig.GetPeriod(now);
            if (!period.Contains(now)) return null;

            return () => Math.Max(0L, (long)Math.Ceiling((period.EndUtc - GetUtcNow()).TotalSeconds));
        }

        public async UniTask OpenMainAsync(CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            GridSearchBoardOpenArgs args = CreateOpenArgs();
            // Commit the layout before the player can dig or close the page.
            await SaveStateAsync(cancellationToken);
            await OpenModulePageAsync(GridSearchPageKeys.Main, args, cancellationToken);
        }

        public UniTask OpenDetailsAsync(CancellationToken cancellationToken = default)
        {
            return OpenModulePageAsync(GridSearchPageKeys.Details, this, cancellationToken);
        }

        public UniTask OpenEndAsync(CancellationToken cancellationToken = default)
        {
            return OpenModulePageAsync(GridSearchPageKeys.End, this, cancellationToken);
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
            if (!HasPendingEnd) return new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable);
            await SaveStateAsync(cancellationToken);
            return await m_State.endPage.OpenAsync(m_Context, this, () => SaveStateAsync(CancellationToken.None), cancellationToken);
        }

        private GridSearchBoardOpenArgs CreateOpenArgs()
        {
            EnsurePeriod();
            string boardPeriod = m_State?.periodKey;
            if (m_State == null) ResetState();
            EnsureLayouts(m_State);
            var stages = new Dictionary<int, GridSearchStageDefinition>();
            foreach (GridSearchStageLayout layout in m_State.layouts)
                stages.Add(layout.stepId, layout.Restore(m_Config, m_Config.GetStage(m_State.eventId, layout.stepId)));
            var openArgs = new GridSearchBoardOpenArgs(m_State.eventId, m_State.stepId, m_State.pickaxeCount,
                new List<int>(m_State.openCellIds), new List<int>(m_State.collectedGemIds),
                snapshot => { if (IsOpen && IsUnlocked() && m_State.periodKey == boardPeriod) HandleBoardStateChanged(snapshot); },
                m_Config.ScheduleConfig.GetPeriod(GetUtcNow()).EndUtc, GetUtcNow,
                new List<int>(m_ClaimedRewardStepIds), stepId => ClaimBoardRewardAsync(stepId, boardPeriod),
                () => m_State?.pickaxeCount ?? 0, stepId => stages[stepId]);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            m_TestControls.SynchronizePickaxeCount(m_State.pickaxeCount);
            openArgs.AttachTestControls(m_TestControls);
#endif
            m_OpenArgs = openArgs;
            return openArgs;
        }

        private void OnLevelCompleted(ActivityLevelCompletedFact fact)
        {
            EnsurePeriod();
            if (m_Config.ScheduleConfig.WeeklySchedule.Enabled && fact != null &&
                (!m_Config.ScheduleConfig.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Contains(fact.OccurredAtUtc) ||
                 (m_State != null && m_State.periodKey != m_Config.ScheduleConfig.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Key))) return;
            // 游戏来源由宿主 ActivityContext 按安装配置过滤。
            if (!m_IsInitialized || m_State == null || fact == null || !fact.Won ||
                !IsOpen || !IsUnlocked() || m_Config.PickaxesPerWin == 0) return;
            if (m_ProcessedFactIds.Add(fact.FactId))
            {
                int previousCount = m_State.pickaxeCount;
                m_State.pickaxeCount = (int)Math.Min(int.MaxValue,
                    (long)previousCount + m_Config.PickaxesPerWin);
                int granted = m_State.pickaxeCount - previousCount;
                m_PendingHomePickaxes = (int)Math.Min(int.MaxValue, (long)m_PendingHomePickaxes + granted);
                m_OpenArgs?.NotifyPickaxeCountChanged(m_State.pickaxeCount);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
                m_TestControls.SynchronizePickaxeCount(m_State.pickaxeCount);
#endif
            }
            // 余额与去重标记同存；写入失败后收到重复事实只重试保存，不重复加镐子。
            SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
        }

        internal (int Count, long Revision) GetPendingHomePickaxes()
        {
            if (!m_IsInitialized || m_PendingHomePickaxes == 0 || !IsOpen || !IsUnlocked()) return default;
            if (m_State?.stepId == GridSearchRewardConfig.RewardCount &&
                GetCompletedStepCount() == GridSearchRewardConfig.RewardCount)
            {
                ResetHomePickaxePresentation();
                return default;
            }
            return (m_PendingHomePickaxes, m_HomePickaxeRevision);
        }

        internal void CompleteHomePickaxeFlight(int count, long revision)
        {
            if (!m_IsInitialized || !IsOpen || !IsUnlocked() || revision != m_HomePickaxeRevision ||
                count <= 0 || count > m_PendingHomePickaxes) return;

            m_PendingHomePickaxes -= count;
            m_HomePickaxeRevision++;
        }

        private void ResetHomePickaxePresentation()
        {
            m_PendingHomePickaxes = 0;
            m_HomePickaxeRevision++;
        }

        private void EnsureCanOpen()
        {
            if (!m_IsInitialized || m_Context == null)
                throw new InvalidOperationException("GridSearch is not initialized.");
            if (!IsOpen) throw new InvalidOperationException("GridSearch is not active.");
            if (!IsUnlocked()) throw new InvalidOperationException($"GridSearch unlocks at level {UnlockLevel}.");
        }

        private async UniTask OpenModulePageAsync(string pageKey, object arguments,
            CancellationToken cancellationToken)
        {
            EnsureCanOpen();
            cancellationToken.ThrowIfCancellationRequested();
            ActivityUiOpenResult result = await m_Context.UI.OpenAsync(
                new ActivityPageRequest(pageKey, arguments: arguments), cancellationToken);
            if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                throw new InvalidOperationException(result.Reason ?? $"GridSearch page '{pageKey}' could not be opened.");
        }

        public async UniTask<ActivityRewardReceipt> ClaimRewardAsync(int stepId,
            CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            if (stepId < 1 || stepId > GridSearchRewardConfig.RewardCount)
                throw new ArgumentOutOfRangeException(nameof(stepId));

            string grantId = BuildRewardGrantId(stepId);
            if (m_ClaimedRewardStepIds.Contains(stepId))
            {
                // 上一次写入可能失败；重复请求先重试同一份数量+领取标记，不再发奖。
                await SaveStateAsync(CancellationToken.None);
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.AlreadyGranted);
            }
            if (stepId > GetCompletedStepCount())
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed,
                    reason: "The GridSearch stage has not been completed.");
            if (m_IsClaimingReward)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Pending,
                    reason: "Another GridSearch reward claim is in progress.");

            GridSearchRewardDefinition reward = m_Config.GetStageReward(m_State.eventId, stepId);
            if (!CanGrantAll(reward.Entries))
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Unsupported,
                    reason: "One or more GridSearch reward types are not mapped by this game.");

            var items = new List<ActivityRewardItem>(reward.Entries.Count);
            long pickaxes = 0;
            foreach (RewardEntry entry in reward.Entries)
            {
                if (IsPickaxe(entry)) pickaxes += entry.Amount;
                else items.Add(new ActivityRewardItem(entry.ResourceKey, entry.Unit, entry.RequestAmount));
                if (pickaxes > int.MaxValue - m_State.pickaxeCount)
                    return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed, reason: "GridSearch pickaxe balance overflow.");
            }

            bool claimed = false;
            m_IsClaimingReward = true;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ActivityRewardReceipt receipt = items.Count == 0
                    ? new ActivityRewardReceipt(grantId, ActivityRewardStatus.Granted, "mining:" + grantId)
                    : await m_Context.Rewards.GrantAsync(
                    new ActivityRewardRequest(grantId, $"event-{m_State.eventId}", "profile", items),
                    cancellationToken);
                if (receipt.Status == ActivityRewardStatus.Granted ||
                    receipt.Status == ActivityRewardStatus.AlreadyGranted)
                {
                    m_State.pickaxeCount = checked(m_State.pickaxeCount + (int)pickaxes);
                    claimed = m_ClaimedRewardStepIds.Add(stepId);
                    // 镐子余额和领取标记共用 GridSearch state；已接收后不被页面关闭取消。
                    await SaveStateAsync(CancellationToken.None);
                }
                return receipt;
            }
            finally
            {
                m_IsClaimingReward = false;
                EnsurePeriod();
                if (claimed) EntriesChanged?.Invoke();
            }
        }

        private UniTask<ActivityRewardReceipt> ClaimBoardRewardAsync(int stepId, string boardPeriod)
        {
            if (!IsOpen || !IsUnlocked() || m_State.periodKey != boardPeriod)
                return UniTask.FromResult(new ActivityRewardReceipt(BuildRewardGrantId(stepId),
                    ActivityRewardStatus.Failed, reason: "GridSearch board belongs to an expired period."));
            return ClaimRewardAsync(stepId);
        }

        private void HandleBoardStateChanged(GridSearchBoardSnapshot snapshot)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            if (m_IgnoreBoardStateChanges) return;
#endif
            if (!m_IsInitialized || m_Context == null || snapshot == null || m_IsClaimingReward) return;
            if (!m_Config.TryGetStage(snapshot.EventId, snapshot.StepId, out _))
                throw new InvalidOperationException(
                    $"GridSearch snapshot references unknown Event={snapshot.EventId}, Step={snapshot.StepId}.");

            bool rewardProgressChanged = snapshot.EventId != m_State.eventId ||
                snapshot.StepId != m_State.stepId || snapshot.IsStageComplete;
            m_State = CreatePersistedState(snapshot);
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            m_TestControls.SynchronizePickaxeCount(m_State.pickaxeCount);
#endif
            // ActivityStorage currently commits synchronously, while the interface remains async for
            // future backends. Keep the in-memory snapshot authoritative and retry it during shutdown
            // if an individual write reports a failure.
            SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
            if (rewardProgressChanged) EntriesChanged?.Invoke();
        }

        private async UniTask LoadStateAsync(CancellationToken cancellationToken)
        {
            ActivityStorageReadResult read = await m_Context.Storage.ReadAsync(StateKey, cancellationToken);
            if (read.Status == ActivityStorageReadStatus.Corrupt)
                throw new InvalidOperationException("GridSearch save data is corrupt: " + read.Error);
            if (read.Status == ActivityStorageReadStatus.Missing)
            {
                ResetState();
                return;
            }

            if (read.SchemaVersion < StateSchemaVersion)
            {
                ResetState();
                await SaveStateAsync(cancellationToken);
                return;
            }

            if (read.SchemaVersion > StateSchemaVersion)
                throw new InvalidOperationException("GridSearch save schema is newer than supported.");

            GridSearchPersistedState loaded = JsonUtility.FromJson<GridSearchPersistedState>(read.Payload);
            if (loaded == null) throw new InvalidOperationException("GridSearch save data is invalid.");
            if (loaded.layouts == null || loaded.layouts.Count == 0)
                throw new InvalidOperationException("GridSearch save data is missing its persisted layouts.");

            string loadedJson = JsonUtility.ToJson(loaded);
            m_State = NormalizeState(loaded);
            m_AdoptExistingContent = string.IsNullOrEmpty(loaded.contentPeriodKey);
            m_ProcessedFactIds.Clear();
            if (m_State.processedFactIds != null)
                foreach (string factId in m_State.processedFactIds)
                    if (!string.IsNullOrWhiteSpace(factId)) m_ProcessedFactIds.Add(factId);
            m_ClaimedRewardStepIds.Clear();
            foreach (int stepId in m_State.claimedRewardStepIds)
                m_ClaimedRewardStepIds.Add(stepId);
            if (!string.Equals(loadedJson, JsonUtility.ToJson(m_State), StringComparison.Ordinal))
                await SaveStateAsync(cancellationToken);
        }

        private GridSearchPersistedState NormalizeState(GridSearchPersistedState state)
        {
            if (state == null ||
                !m_Config.TryGetStage(state.eventId, state.stepId,
                    out GridSearchStageDefinition stage))
                return CreateDefaultState();

            stage = GetRuntimeStage(state, state.stepId);
            var model = new GridSearchBoardModel(m_Config, stage, state.pickaxeCount,
                state.openCellIds, state.collectedGemIds);
            var normalized = CreatePersistedState(model.CreateSnapshot(), state.claimedRewardStepIds);
            normalized.endPage = state.endPage;
            normalized.contentPeriodKey = state.contentPeriodKey;
            normalized.periodKey = state.periodKey;
            normalized.rewardPeriodKey = state.rewardPeriodKey;
            normalized.processedFactIds = state.processedFactIds ?? new List<string>();
            normalized.layouts = state.layouts;
            return normalized;
        }

        private GridSearchPersistedState CreatePersistedState(GridSearchBoardSnapshot snapshot,
            IEnumerable<int> claimedRewardStepIds = null)
        {
            int completedStepCount = Mathf.Clamp(snapshot.StepId - 1 + (snapshot.IsStageComplete ? 1 : 0),
                0, GridSearchRewardConfig.RewardCount);
            var normalizedClaimedSteps = new List<int>();
            var seenClaimedSteps = new HashSet<int>();
            IEnumerable<int> claimedSteps = claimedRewardStepIds ?? m_ClaimedRewardStepIds;
            if (claimedSteps != null)
            {
                foreach (int claimedStepId in claimedSteps)
                {
                    if (claimedStepId < 1 || claimedStepId > completedStepCount ||
                        !seenClaimedSteps.Add(claimedStepId))
                        continue;
                    normalizedClaimedSteps.Add(claimedStepId);
                }
            }
            normalizedClaimedSteps.Sort();

            if (snapshot.IsStageComplete && snapshot.StepId < 5)
            {
                return new GridSearchPersistedState
                {
                    endPage = m_State?.endPage,
                    contentPeriodKey = m_State?.contentPeriodKey,
                periodKey = m_State?.periodKey,
                    rewardPeriodKey = m_State?.rewardPeriodKey,
                    eventId = snapshot.EventId,
                    stepId = snapshot.StepId + 1,
                    pickaxeCount = Math.Max(0, snapshot.PickaxeCount),
                    layouts = m_State?.eventId == snapshot.EventId ? m_State.layouts : null,
                    claimedRewardStepIds = normalizedClaimedSteps
                };
            }

            return new GridSearchPersistedState
            {
                endPage = m_State?.endPage,
                contentPeriodKey = m_State?.contentPeriodKey,
                periodKey = m_State?.periodKey,
                rewardPeriodKey = m_State?.rewardPeriodKey,
                eventId = snapshot.EventId,
                stepId = snapshot.StepId,
                pickaxeCount = Math.Max(0, snapshot.PickaxeCount),
                layouts = m_State?.eventId == snapshot.EventId ? m_State.layouts : null,
                openCellIds = snapshot.OpenCellIds != null
                    ? new List<int>(snapshot.OpenCellIds)
                    : new List<int>(),
                collectedGemIds = snapshot.CollectedGemIds != null
                    ? new List<int>(snapshot.CollectedGemIds)
                    : new List<int>(),
                claimedRewardStepIds = normalizedClaimedSteps
            };
        }

        // Old saves adopt this period without losing progress or changing existing reward receipts.
        // Later periods reset through the module's existing reset path and get distinct grant IDs.
        private void EnsurePeriod()
        {
            if (m_Context == null || m_State == null || m_IsClaimingReward) return;
            ActivityPeriod period = m_Config.ScheduleConfig.GetPeriod(m_Context.Clock.UtcNow);
            bool endChanged = ObserveEndPage(period);
            string contentPeriod = period.Key ?? ("fixed/" + period.StartUtc.ToUnixTimeSeconds());
            bool changed = !string.Equals(m_State.periodKey, period.Key, StringComparison.Ordinal);
            int previousEvent = m_State.eventId;
            string previousContentPeriod = m_State.contentPeriodKey;
            bool adopt = m_AdoptExistingContent;
            if (changed && !string.IsNullOrEmpty(m_State.periodKey))
            {
                ResetState();
                m_OpenArgs = null;
                m_State.eventId = previousEvent;
                m_State.contentPeriodKey = previousContentPeriod;
                m_State.rewardPeriodKey = period.Key;
                adopt = false;
            }
            if (m_Config.ScheduleConfig.ContentSelection.Enabled && m_State.contentPeriodKey != contentPeriod)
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
                    m_State.eventId = m_Config.ScheduleConfig.ContentSelection.Select(m_StageLevelProvider(), lastEvent, m_Config.ScheduleConfig.EventId);
                    m_State.layouts = null;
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
            m_ClaimedRewardStepIds.Clear();
            m_ProcessedFactIds.Clear();
            ResetHomePickaxePresentation();
            m_State = CreateDefaultState();
        }

        private GridSearchPersistedState CreateDefaultState()
        {
            return new GridSearchPersistedState
            {
                endPage = m_State?.endPage,
                contentPeriodKey = m_State?.contentPeriodKey,
                periodKey = m_State?.periodKey,
                rewardPeriodKey = m_State?.rewardPeriodKey,
                eventId = m_Config.ScheduleConfig.EventId,
                stepId = DefaultStepId,
                pickaxeCount = 0
            };
        }

        private DateTimeOffset GetUtcNow()
        {
            return m_Context?.Clock?.UtcNow ?? DateTimeOffset.UtcNow;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal GridSearchBoardSnapshot GetTestSnapshot()
        {
            if (!m_IsInitialized) return null;
            if (m_State == null) ResetState();
            GridSearchStageDefinition stage = GetRuntimeStage(m_State, m_State.stepId);
            var model = new GridSearchBoardModel(m_Config, stage, m_State.pickaxeCount,
                m_State.openCellIds, m_State.collectedGemIds);
            return model.CreateSnapshot();
        }

        internal async UniTask OpenTestStageAsync(int eventId, int stepId,
            CancellationToken cancellationToken)
        {
            if (!m_IsInitialized || m_Context == null)
                throw new InvalidOperationException("GridSearch is not initialized.");
            m_Config.GetStage(eventId, stepId);
            cancellationToken.ThrowIfCancellationRequested();

            await ClosePagesForTestAsync();
            cancellationToken.ThrowIfCancellationRequested();
            int pickaxeCount = m_State != null ? m_State.pickaxeCount : 0;
            m_ClaimedRewardStepIds.Clear();
            m_State = new GridSearchPersistedState
            {
                eventId = eventId,
                stepId = stepId,
                pickaxeCount = Math.Max(0, pickaxeCount)
            };
            await SaveStateAsync(cancellationToken);
            EntriesChanged?.Invoke();
            await OpenEntryAsync(MainEntryId, cancellationToken);
        }

        internal void SetTestPickaxeCount(int pickaxeCount)
        {
            if (!m_IsInitialized || m_Context == null) return;
            if (m_State == null) ResetState();
            int clampedCount = Math.Max(0, pickaxeCount);
            m_State.pickaxeCount = clampedCount;
            m_TestControls.SetPickaxeCount(clampedCount);
            SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
        }

        internal async UniTask ResetTestStateAsync(CancellationToken cancellationToken)
        {
            if (!m_IsInitialized || m_Context == null) return;
            cancellationToken.ThrowIfCancellationRequested();
            await ClosePagesForTestAsync();
            cancellationToken.ThrowIfCancellationRequested();
            ResetState();
            m_TestControls.SetPickaxeCount(m_State.pickaxeCount);
            await SaveStateAsync(cancellationToken);
            EntriesChanged?.Invoke();
        }

        private async UniTask ClosePagesForTestAsync()
        {
            m_IgnoreBoardStateChanges = true;
            try
            {
                await m_Context.UI.CloseAllAsync();
            }
            finally
            {
                m_IgnoreBoardStateChanges = false;
            }
        }

        private void RegisterTestModeModule()
        {
            if (GameEntry.TestMode == null || m_TestModeModule != null) return;
            var module = new GridSearchTestModeModule(this);
            if (GameEntry.TestMode.RegisterModule(module)) m_TestModeModule = module;
        }

        private void UnregisterTestModeModule()
        {
            if (m_TestModeModule == null) return;
            GameEntry.TestMode?.UnregisterModule(m_TestModeModule);
            m_TestModeModule = null;
        }
#endif

        private async UniTask SaveStateAsync(CancellationToken cancellationToken)
        {
            if (m_Context == null || m_State == null) return;
            ObserveEndPage(m_Config.ScheduleConfig.GetPeriod(m_Context.Clock.UtcNow));
            EnsureLayouts(m_State);
            m_State.claimedRewardStepIds = new List<int>(m_ClaimedRewardStepIds);
            m_State.claimedRewardStepIds.Sort();
            m_State.processedFactIds = new List<string>(m_ProcessedFactIds);
            m_State.processedFactIds.Sort(StringComparer.Ordinal);
            string payload = JsonUtility.ToJson(m_State);
            await m_Context.Storage.WriteAsync(StateKey, payload, StateSchemaVersion, cancellationToken);
            await m_Context.Storage.FlushAsync(cancellationToken);
        }

        private bool ObserveEndPage(ActivityPeriod period)
        {
            string legacyPeriodKey = m_State.endPage == null || !m_State.endPage.initialized ? m_State.periodKey : null;
            m_State.endPage ??= new ActivityEndPageState();
            return m_State.endPage.Observe(period, m_Context.Clock.UtcNow, IsUnlocked(), null,
                legacyPeriodKey, m_Config.ScheduleConfig.GetPeriod);
        }

        private int GetCompletedStepCount()
        {
            if (m_State == null) return 0;
            GridSearchStageDefinition stage = GetRuntimeStage(m_State, m_State.stepId);
            var model = new GridSearchBoardModel(m_Config, stage, m_State.pickaxeCount,
                m_State.openCellIds, m_State.collectedGemIds);
            return Mathf.Clamp(m_State.stepId - 1 + (model.IsStageComplete ? 1 : 0),
                0, GridSearchRewardConfig.RewardCount);
        }

        private void EnsureLayouts(GridSearchPersistedState state)
        {
            if (state.layouts != null)
            {
                var steps = new HashSet<int>();
                if (state.layouts.Count != 5)
                    throw new InvalidOperationException("GridSearch save is missing stage layouts.");
                foreach (GridSearchStageLayout layout in state.layouts)
                {
                    if (layout == null || !steps.Add(layout.stepId))
                        throw new InvalidOperationException("GridSearch save contains duplicate stage layouts.");
                    layout.Restore(m_Config, m_Config.GetStage(state.eventId, layout.stepId));
                }
                return;
            }
            var layouts = new List<GridSearchStageLayout>();
            var random = new System.Random(Guid.NewGuid().GetHashCode());
            for (int step = 1; step <= 5; step++)
            {
                GridSearchStageDefinition template = m_Config.GetStage(state.eventId, step);
                layouts.Add(GridSearchLayoutGenerator.Generate(m_Config, template, random.Next()));
            }
            state.layouts = layouts;
        }

        private GridSearchStageDefinition GetRuntimeStage(GridSearchPersistedState state, int stepId)
        {
            EnsureLayouts(state);
            GridSearchStageLayout layout = state.layouts.Find(item => item.stepId == stepId);
            return layout.Restore(m_Config, m_Config.GetStage(state.eventId, stepId));
        }

        private bool CanGrantAll(IReadOnlyList<RewardEntry> rewards)
        {
            if (rewards.Count == 0) return false;
            foreach (RewardEntry reward in rewards)
            {
                if (reward.ResourceKey == PickaxeResourceKey)
                {
                    if (!IsPickaxe(reward) || reward.Amount > int.MaxValue) return false;
                    continue;
                }
                if (!m_Context.Rewards.CanGrant(reward.ResourceKey, "profile")) return false;
            }
            return true;
        }

        private static bool IsPickaxe(RewardEntry reward) => reward.Definition != null &&
            reward.Definition.Scope == "GridSearch" && reward.ResourceKey == PickaxeResourceKey &&
            reward.GrantMode == RewardGrantMode.AddQuantity;

        private string BuildRewardGrantId(int stepId)
        {
            return $"{Id}/{m_State.eventId}/reward/{stepId}" + ActivityWeeklySchedule.GrantSuffix(m_State?.rewardPeriodKey);
        }
    }
}
