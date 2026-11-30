using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas.Activities.Race
{
    public static class RacePageKeys
    {
        public const string Start = "start";
        public const string Main = "main";
        public const string Details = "details";
        public const string Result = "result";
    }

    internal sealed class RaceTrackPageArguments
    {
        public RaceActivityModule Module { get; }
        public CancellationToken OwnerLifetime { get; }
        public RaceTrackPageArguments(RaceActivityModule module, CancellationToken ownerLifetime)
        { Module = module; OwnerLifetime = ownerLifetime; }
    }

    internal sealed class RaceResultPageArguments
    {
        public RaceActivityModule Module { get; }
        public CancellationToken TrackLifetime { get; }
        public string ResultId { get; }
        public bool CloseTrack { get; }

        public RaceResultPageArguments(RaceActivityModule module, CancellationToken trackLifetime, bool closeTrack = true)
        {
            Module = module;
            TrackLifetime = trackLifetime;
            ResultId = module.GetSnapshot().ResultId;
            CloseTrack = closeTrack;
        }
    }

    [Serializable]
    internal sealed class RaceResultRewardItem
    {
        public string scope, definitionKey, resourceKey, unit;
        public int grantMode;
        public long amount, requestAmount;
    }

    [Serializable]
    internal sealed class RacePendingResult
    {
        public string grantId;
        public bool hasReward;
        public int playerRank, eventId, targetStages;
        public long deadlineUnixSeconds;
        public string presentationKey;
        public int presentationVariant, chestStyleId;
        public List<RaceResultRewardItem> items;
    }

    public enum RaceActivityState
    {
        Inactive,
        Locked,
        ReadyToJoin,
        Racing,
        Finished,
        RewardClaimed
    }

    /// <summary>赛道上一辆车的只读展示数据。进度显示被限制在 0–1，内部排名仍可识别先于玩家冲线的 NPC。</summary>
    public sealed class RaceRacerSnapshot
    {
        public string RacerId { get; }
        public string DisplayName { get; }
        public bool IsPlayer { get; }
        public int Rank { get; internal set; }
        public int CompletedStages { get; }
        public int TargetStages { get; }
        public float Progress01 { get; }
        internal float SortProgress { get; }

        internal RaceRacerSnapshot(string racerId, string displayName, bool isPlayer, int completedStages,
            int targetStages, float progress01, float sortProgress)
        {
            RacerId = racerId;
            DisplayName = displayName;
            IsPlayer = isPlayer;
            CompletedStages = Mathf.Clamp(completedStages, 0, targetStages);
            TargetStages = targetStages;
            SortProgress = Math.Max(0f, sortProgress);
            Progress01 = Mathf.Clamp01(progress01);
        }
    }

    public sealed class RaceRankRewardSnapshot
    {
        public string Label { get; }
        public int MinRank { get; }
        public int MaxRank { get; }
        public IReadOnlyList<RewardEntry> Rewards { get; }

        internal RaceRankRewardSnapshot(int rank, IReadOnlyList<RewardEntry> rewards)
        {
            Label = "Race result"; MinRank = MaxRank = rank; Rewards = rewards;
        }

        internal RaceRankRewardSnapshot(RaceRankRewardDefinition definition)
        {
            Label = definition.Label;
            MinRank = definition.MinRank;
            MaxRank = definition.MaxRank;
            Rewards = definition.Reward != null ? definition.Reward.Entries : Array.Empty<RewardEntry>();
        }
    }

    /// <summary>页面只使用此快照，不读取 Race 存档或直接推断 NPC 结果。</summary>
    public sealed class RaceSnapshot
    {
        public string RaceId { get; }
        public string DisplayName { get; }
        public RaceActivityState State { get; }
        public bool IsActive { get; }
        public bool IsUnlocked { get; }
        public bool IsJoined { get; }
        public bool IsFinished { get; }
        public bool IsRewardClaimed { get; }
        public bool CanJoin { get; }
        public bool CanClaim { get; }
        public string ResultId { get; }
        public bool HasEarnedReward { get; }
        public int StartLevel { get; }
        public int TargetLevel { get; }
        public int CompletedStages { get; }
        public int TargetStages { get; }
        public int PlayerRank { get; }
        public int FinishedRacerCount { get; }
        public DateTimeOffset EndUtc { get; }
        public IReadOnlyList<RaceRacerSnapshot> Racers { get; }
        public IReadOnlyList<RaceRankRewardSnapshot> RankRewards { get; }
        public RaceRankRewardSnapshot EarnedReward { get; }

        internal RaceSnapshot(RaceActivityConfig config, int eventId, RaceActivityState state, bool isActive, bool isUnlocked,
            RacePersistedState persisted, int playerRank, IReadOnlyList<RaceRacerSnapshot> racers,
            IReadOnlyList<RaceRankRewardSnapshot> rankRewards, RaceRankRewardSnapshot earnedReward, bool canClaim,
            DateTimeOffset endUtc)
        {
            RaceId = config.RaceId;
            DisplayName = config.DisplayName;
            State = state;
            IsActive = isActive;
            IsUnlocked = isUnlocked;
            IsJoined = persisted != null && persisted.joined;
            IsFinished = persisted != null && persisted.finished;
            IsRewardClaimed = persisted != null && persisted.rewardClaimed;
            CanJoin = state == RaceActivityState.ReadyToJoin;
            CanClaim = canClaim;
            ResultId = persisted?.pendingResult?.grantId;
            HasEarnedReward = persisted?.pendingResult?.hasReward ?? earnedReward != null;
            StartLevel = persisted?.startLevel ?? 0;
            TargetLevel = persisted?.targetLevel ?? 0;
            CompletedStages = persisted?.playerCompletedStages ?? 0;
            TargetStages = persisted?.pendingResult?.targetStages ?? config.GetTargetStageDifference(eventId);
            PlayerRank = playerRank;
            FinishedRacerCount = persisted?.finishedRacerIds?.Count ?? 0;
            EndUtc = endUtc;
            Racers = racers;
            RankRewards = rankRewards;
            EarnedReward = earnedReward;
        }
    }

    [Serializable]
    internal sealed class RacePersistedState
    {
        public RacePendingResult pendingResult;
        public string contentPeriodKey;
        public string periodKey;
        public string rewardPeriodKey;
        public int eventId = 1;
        public string raceId;
        public bool joined;
        public bool finished;
        public bool rewardClaimed;
        public int roundIndex;
        public string pendingStartGrantId;
        public int pendingStartRewardSeconds;
        public int startLevel;
        public int targetLevel;
        public int playerCompletedStages;
        public int finalPlayerRank;
        public int startType;
        public float playerGoalRate;
        public long joinedUtcUnixSeconds;
        public long finishedUtcUnixSeconds;
        public List<string> finishedRacerIds = new List<string>();
        public List<long> finishedRacerUtcMilliseconds = new List<long>();
        public float[] finalRacerProgress;
        public float[] npcGoalRates;
        public List<string> npcNames = new List<string>();
        public List<string> processedFactIds = new List<string>();
    }

    /// <summary>
    /// 本地 Race MVP。规则、存档、NPC 模拟和奖励均属于本模块；公共宿主只提供生命周期、事实、存储和页面路由。
    /// </summary>
    public sealed class RaceActivityModule : IActivityModule, IActivityEntryProvider, IActivityEntrySchedule
    {
        public const string Id = "race";
        private const string StateKey = "state";
        private const int StateSchemaVersion = 1;

        private readonly RaceActivityConfig m_Config;
        private readonly IReadOnlyList<string> m_GameIds;
        private readonly HashSet<string> m_ProcessedFactIds = new HashSet<string>(StringComparer.Ordinal);
        private IActivityContext m_Context;
        private IDisposable m_LevelCompletedSubscription;
        private RacePersistedState m_State;
        private bool m_IsInitialized;
        private bool m_AdoptExistingContent;
        private readonly Func<int> m_StageLevelProvider;
        private UniTaskCompletionSource m_StartOperation;
        private bool m_IsClaiming;
        private readonly Dictionary<string, float> m_PresentedProgress = new Dictionary<string, float>(StringComparer.Ordinal);
        public int PresentationRevision { get; private set; }
        private NameProvider m_NameProvider;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private RaceTestModeModule m_TestModeModule;
#endif

        public string ModuleId => Id;
        public RaceActivityConfig Config => m_Config;
        internal Func<int> ServerUnlockLevel { private get; set; }
        private int UnlockLevel => ServerUnlockLevel?.Invoke() ?? m_Config.UnlockLevel;
        public int CurrentEventId => m_State?.eventId ?? 1;
        public IReadOnlyList<RaceRankRewardDefinition> CurrentRankRewards => m_Config.GetRankRewards(CurrentEventId);
        private int CurrentTargetStages => m_Config.GetTargetStageDifference(CurrentEventId);
        public bool IsOpen
        {
            get
            {
                EnsurePeriod();
                return m_Config.IsActiveAt(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow);
            }
        }
        public DateTimeOffset? NextEntryRefreshUtc
        {
            get
            {
                DateTimeOffset now = m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
                DateTimeOffset? boundary = m_Config.GetPeriod(now).NextBoundaryUtc;
                if (m_State == null || !m_State.joined || m_State.finished) return boundary;
                DateTimeOffset deadline = m_Config.GetRaceEndUtc(FromUnixTime(m_State.joinedUtcUnixSeconds), CurrentEventId);
                DateTimeOffset next = now.AddSeconds(1);
                if (deadline < next) next = deadline;
                return !boundary.HasValue || next < boundary.Value ? next : boundary;
            }
        }
        public event Action EntriesChanged;
        public event Action StateChanged;

        public float GetPresentedProgress(string racerId) => m_PresentedProgress.TryGetValue(racerId, out float value) ? value : 0f;
        public void SetPresentedProgress(string racerId, float progress) => m_PresentedProgress[racerId] = Mathf.Clamp01(progress);

        public RaceActivityModule(RaceActivityConfig config, IReadOnlyList<string> gameIds = null, Func<int> stageLevelProvider = null)
        {
            m_Config = config ?? throw new ArgumentNullException(nameof(config));
            m_StageLevelProvider = stageLevelProvider ?? ActivityContentSelection.GetPlayerStageLevel;
            m_GameIds = gameIds == null ? Array.Empty<string>() : gameIds.ToArray();
        }

        public async UniTask InitializeAsync(IActivityContext context, CancellationToken cancellationToken)
        {
            if (m_IsInitialized) throw new InvalidOperationException("Race is already initialized.");
            m_Config.ValidateConfiguration();
            m_Context = context ?? throw new ArgumentNullException(nameof(context));
            cancellationToken.ThrowIfCancellationRequested();
            await LoadStateAsync(cancellationToken);
            EnsurePeriod();
            if (m_State != null && m_State.joined)
            {
                EnsureNpcNames();
                await SaveStateAsync(cancellationToken);
            }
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
            if (m_StartOperation != null) await m_StartOperation.Task;
            if (m_Context != null && m_State != null) await SaveStateAsync(CancellationToken.None);
            m_IsClaiming = false;
            m_IsInitialized = false;
        }

        public IReadOnlyList<ActivityEntryInfo> GetEntries()
        {
            if (!m_IsInitialized || !IsOpen) return Array.Empty<ActivityEntryInfo>();
            RaceSnapshot snapshot = GetSnapshot();
            bool visible = snapshot.IsActive || (snapshot.IsJoined && !snapshot.IsRewardClaimed);
            if (!visible) return Array.Empty<ActivityEntryInfo>();

            string unavailableReason = snapshot.State switch
            {
                RaceActivityState.Locked => $"达到第 {UnlockLevel} 关后开启",
                RaceActivityState.Inactive => LocalizationKeys.Activity_Ended,
                RaceActivityState.RewardClaimed => LocalizationKeys.Activity_RewardClaimed,
                _ => null
            };
            bool interactable = snapshot.State == RaceActivityState.ReadyToJoin ||
                snapshot.State == RaceActivityState.Racing || snapshot.State == RaceActivityState.Finished;
            string title = snapshot.State switch
            {
                RaceActivityState.ReadyToJoin => LocalizationKeys.Challenge_Start,
                RaceActivityState.Finished => m_Config.EntryLabel,
                _ => m_Config.EntryLabel
            };
            return new[]
            {
                new ActivityEntryInfo("main", title, "race", visible: true, interactable: interactable,
                    unavailableReasonKey: unavailableReason, badgeCount: snapshot.CanJoin ? 1 : 0,
                    order: 90, countdownEndUtc: snapshot.State == RaceActivityState.Racing ? snapshot.EndUtc : (DateTimeOffset?)null)
                {
                    LockedUntilLevel = snapshot.State == RaceActivityState.Locked ? UnlockLevel : (int?)null,
                    HomeBadgeValue = snapshot.State == RaceActivityState.Racing && snapshot.PlayerRank > 0
                        ? snapshot.PlayerRank : (int?)null
                }
            };
        }

        public async UniTask OpenEntryAsync(string entryId, CancellationToken cancellationToken)
        {
            if (!string.Equals(entryId, "main", StringComparison.Ordinal))
                throw new ArgumentException("Unknown race entry.", nameof(entryId));
            EnsureInitialized();
            RaceSnapshot snapshot = GetSnapshot();
            if (snapshot.CanJoin && !string.IsNullOrEmpty(m_State.pendingStartGrantId))
            {
                if (m_StartOperation != null) await m_StartOperation.Task;
                else await StartRaceAsync(cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                snapshot = GetSnapshot();
            }
            if (snapshot.State == RaceActivityState.ReadyToJoin)
            {
                await OpenPageAsync(RacePageKeys.Start, cancellationToken);
                return;
            }
            if (snapshot.State == RaceActivityState.Finished)
            {
                await OpenMainAsync(cancellationToken);
                return;
            }
            if (snapshot.State == RaceActivityState.Racing)
            {
                await OpenMainAsync(cancellationToken);
                return;
            }
            throw new InvalidOperationException(snapshot.State == RaceActivityState.Locked
                ? $"Race unlocks at level {UnlockLevel}."
                : "Race is not available.");
        }

        internal UniTask<ActivityUiOpenResult> TryOpenStartAsync(CancellationToken cancellationToken) =>
            ActivityStartPage.OpenAsync(m_Context, RacePageKeys.Start, this, GetOpenStartPeriod, cancellationToken);

        private ActivityPeriod? GetOpenStartPeriod() =>
            m_IsInitialized && IsOpen && IsUnlocked() ? m_Config.GetPeriod(m_Context.Clock.UtcNow) : (ActivityPeriod?)null;

        public RaceSnapshot GetSnapshot()
        {
            EnsurePeriod();
            DateTimeOffset now = m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
            if (m_IsInitialized && FinalizeIfDue(now))
            {
                SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
                NotifyChanged();
            }

            bool active = m_Config.IsActiveAt(now);
            bool unlocked = IsUnlocked();
            IReadOnlyList<RaceRacerSnapshot> racers = m_State != null && m_State.joined
                ? BuildRacers(now).AsReadOnly()
                : Array.Empty<RaceRacerSnapshot>();
            int playerRank = m_State != null && m_State.finished
                ? m_State.finalPlayerRank
                : FindPlayerRank(racers);
            CapturePendingResult();
            RacePendingResult pending = m_State?.pendingResult;
            IReadOnlyList<RewardEntry> frozenEntries = pending?.hasReward == true ? ResolveResultEntries(pending) : null;
            RaceRankRewardSnapshot earnedReward = pending?.hasReward == true
                ? new RaceRankRewardSnapshot(playerRank, frozenEntries ?? Array.Empty<RewardEntry>()) : null;
            bool canClaim = unlocked && m_State != null && m_State.finished && !m_State.rewardClaimed &&
                pending?.hasReward == true && pending.items != null && pending.items.Count > 0 &&
                pending.items.All(item => item != null && item.requestAmount > 0 && m_Context.Rewards.CanGrant(item.resourceKey, "profile"));
            var rewards = new List<RaceRankRewardSnapshot>(CurrentRankRewards.Count);
            foreach (RaceRankRewardDefinition reward in CurrentRankRewards)
                if (reward != null) rewards.Add(new RaceRankRewardSnapshot(reward));
            DateTimeOffset endUtc = pending != null && !m_State.rewardClaimed ? FromUnixTime(pending.deadlineUnixSeconds) :
                m_State != null && m_State.joined && !m_State.rewardClaimed
                ? m_Config.GetRaceEndUtc(FromUnixTime(m_State.joinedUtcUnixSeconds), CurrentEventId)
                : m_Config.GetPeriod(now).EndUtc;
            return new RaceSnapshot(m_Config, CurrentEventId, ResolveState(active, unlocked), active, unlocked, m_State, playerRank,
                racers, rewards.AsReadOnly(), earnedReward, canClaim, endUtc);
        }

        /// <summary>使用配置的报名方式，并在每场开赛时发放公共无限体力。</summary>
        public async UniTask<bool> StartRaceAsync(RaceStartType startType, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            EnsurePeriod();
            if (m_StartOperation != null || m_IsClaiming || (m_State.joined && !m_State.rewardClaimed)) return false;
            if (startType != m_Config.DefaultStartType)
                throw new NotSupportedException($"Race start type '{startType}' is not enabled by this local configuration.");
            RaceSnapshot snapshot = GetSnapshot();
            if (!snapshot.CanJoin) throw new InvalidOperationException("Race cannot be joined in its current state.");

            var startOperation = new UniTaskCompletionSource();
            m_StartOperation = startOperation;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                int nextRound = m_State.joined ? checked(Math.Max(1, m_State.roundIndex) + 1) : 1;
                if (string.IsNullOrEmpty(m_State.pendingStartGrantId))
                {
                    m_State.pendingStartRewardSeconds = m_Config.GetStartRewardSeconds(CurrentEventId);
                    m_State.pendingStartGrantId = $"{Id}/{m_Config.RaceId}/start/round/{nextRound}/{Guid.NewGuid():N}" +
                        ActivityWeeklySchedule.GrantSuffix(m_State.periodKey);
                }
                // Persist the ID and duration before granting so a retry uses the same reward receipt.
                await SaveStateAsync(cancellationToken);
                var request = new ActivityRewardRequest(m_State.pendingStartGrantId, m_Config.RaceId, "profile", new[]
                {
                    new ActivityRewardItem(TimedRewardSaveData.UnlimitedLifeKey, "second", m_State.pendingStartRewardSeconds)
                });
                ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(request, cancellationToken);
                if (receipt.Status != ActivityRewardStatus.Granted && receipt.Status != ActivityRewardStatus.AlreadyGranted)
                {
                    Debug.LogWarning($"Race start reward {receipt.Status}: {receipt.Reason}");
                    return false;
                }

                DateTimeOffset now = m_Context.Clock.UtcNow;
                int startLevel = GetCurrentLevel();
                var nextState = new RacePersistedState
                {
                    roundIndex = nextRound,
                    eventId = CurrentEventId,
                    contentPeriodKey = m_State.contentPeriodKey,
                    periodKey = m_State.periodKey,
                    rewardPeriodKey = m_State.rewardPeriodKey,
                    raceId = m_Config.RaceId,
                    joined = true,
                    startLevel = startLevel,
                    targetLevel = checked(startLevel + CurrentTargetStages),
                    playerCompletedStages = 0,
                    startType = (int)startType,
                    playerGoalRate = CreatePlayerGoalRate(now),
                    joinedUtcUnixSeconds = now.ToUnixTimeSeconds(),
                    npcGoalRates = CreateNpcGoalRates(now),
                    npcNames = CreateNpcNames()
                };
                // Keep the pending state in memory until the confirmed race is saved.
                // Keep this period's consumed facts so retries from a previous race cannot advance the next one.
                await SaveStateAsync(nextState, CancellationToken.None);
                m_State = nextState;
                m_PresentedProgress.Clear();
                PresentationRevision++;
                NotifyChanged();
                return true;
            }
            finally
            {
                m_StartOperation = null;
                startOperation.TrySetResult();
            }
        }

        public UniTask<bool> StartRaceAsync(CancellationToken cancellationToken = default) =>
            StartRaceAsync(m_Config.DefaultStartType, cancellationToken);

        public UniTask OpenMainAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            RaceSnapshot snapshot = GetSnapshot();
            if (!snapshot.IsJoined) throw new InvalidOperationException("Join the race before opening its track.");
            if (snapshot.State != RaceActivityState.Racing && snapshot.State != RaceActivityState.Finished)
                throw new InvalidOperationException("This race is no longer available.");
            return OpenPageAsync(RacePageKeys.Main, cancellationToken, new RaceTrackPageArguments(this, cancellationToken));
        }

        public UniTask OpenRulesAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            return OpenPageAsync(RacePageKeys.Details, cancellationToken);
        }

        public UniTask OpenResultAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            RaceSnapshot snapshot = GetSnapshot();
            if (snapshot.State != RaceActivityState.Finished)
                throw new InvalidOperationException("Only a finished, unclaimed race can open its result.");
            cancellationToken.ThrowIfCancellationRequested();
            return OpenMainAsync(cancellationToken);
        }

        public bool HasPendingResult => GetSnapshot().State == RaceActivityState.Finished;

        public UniTask<ActivityUiOpenResult> OpenPendingResultAsync(CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            cancellationToken.ThrowIfCancellationRequested();
            if (!HasPendingResult) return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable));
            // The home queue owns the track; only its completed progress animation may open the result.
            return m_Context.UI.OpenAsync(new ActivityPageRequest(RacePageKeys.Main,
                arguments: new RaceTrackPageArguments(this, cancellationToken)), cancellationToken);
        }

        internal UniTask<ActivityUiOpenResult> OpenTrackResultAsync(CancellationToken token)
        {
            EnsureInitialized();
            token.ThrowIfCancellationRequested();
            if (!HasPendingResult) throw new InvalidOperationException("Only an unclaimed finished race has a result.");
            return m_Context.UI.OpenAsync(new ActivityPageRequest(RacePageKeys.Result,
                arguments: new RaceResultPageArguments(this, token)), token);
        }

        public async UniTask<ActivityRewardReceipt> ClaimRewardAsync(CancellationToken cancellationToken = default) =>
            await ClaimResultAsync(null, cancellationToken);

        internal async UniTask<ActivityRewardReceipt> ClaimResultAsync(string resultId, CancellationToken cancellationToken = default)
        {
            EnsureInitialized();
            RaceSnapshot snapshot = GetSnapshot();
            string grantId = m_State.pendingResult?.grantId ?? BuildGrantId();
            if (!string.IsNullOrEmpty(resultId) && resultId != grantId)
                return new ActivityRewardReceipt(resultId, ActivityRewardStatus.Failed, reason: "Race result changed.");
            if (!snapshot.IsFinished)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed, reason: "Race has not finished.");
            if (m_State.rewardClaimed) return new ActivityRewardReceipt(grantId, ActivityRewardStatus.AlreadyGranted);
            if (!snapshot.IsUnlocked) return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Failed, reason: "Race is locked.");
            if (m_IsClaiming) return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Pending, reason: "Race reward is already being claimed.");
            if (!snapshot.HasEarnedReward || !snapshot.CanClaim)
                return new ActivityRewardReceipt(grantId, ActivityRewardStatus.Unsupported, reason: "No grantable Race reward is available.");
            RacePersistedState state = m_State;
            RacePendingResult result = state.pendingResult;
            m_IsClaiming = true;
            try
            {
                // Use the original ordered request, including legacy units; the receipt fingerprint cannot change.
                var request = new ActivityRewardRequest(result.grantId, state.raceId, "profile",
                    result.items.Select(item => new ActivityRewardItem(item.resourceKey, item.unit, item.requestAmount)));
                ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(request, cancellationToken);
                if (receipt.Status == ActivityRewardStatus.Granted || receipt.Status == ActivityRewardStatus.AlreadyGranted)
                {
                    state.rewardClaimed = true;
                    try { await SaveStateAsync(state, CancellationToken.None); }
                    catch { state.rewardClaimed = false; throw; }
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

        public UniTask AcknowledgeResultAsync(CancellationToken cancellationToken = default) =>
            AcknowledgeResultAsync(null, cancellationToken);

        internal async UniTask AcknowledgeResultAsync(string resultId, CancellationToken cancellationToken)
        {
            EnsureInitialized();
            RaceSnapshot snapshot = GetSnapshot();
            if (!string.IsNullOrEmpty(resultId) && snapshot.ResultId != resultId) throw new InvalidOperationException("Race result changed.");
            if (!snapshot.IsFinished) throw new InvalidOperationException("Race has not finished.");
            if (snapshot.IsRewardClaimed) return;
            if (snapshot.HasEarnedReward) throw new InvalidOperationException("Claim the earned Race reward before completing its result.");
            if (m_IsClaiming) return;
            cancellationToken.ThrowIfCancellationRequested();
            RacePersistedState state = m_State;
            m_IsClaiming = true;
            try
            {
                state.rewardClaimed = true;
                try { await SaveStateAsync(state, CancellationToken.None); }
                catch { state.rewardClaimed = false; throw; }
            }
            finally { m_IsClaiming = false; }
            EnsurePeriod();
            NotifyChanged();
        }

        private void OnLevelCompleted(ActivityLevelCompletedFact fact)
        {
            EnsurePeriod();
            if (m_Config.WeeklySchedule.Enabled && fact != null &&
                (!m_Config.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Contains(fact.OccurredAtUtc) ||
                 (m_State != null && m_State.periodKey != m_Config.GetPeriod(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow).Key))) return;
            if (!m_IsInitialized || fact == null || !fact.Won || !m_State.joined || m_State.finished ||
                fact.OccurredAtUtc < FromUnixTime(m_State.joinedUtcUnixSeconds) ||
                !IsOpen || !IsUnlocked()) return;
            if (m_GameIds.Count == 0 || !m_GameIds.Contains(fact.GameId)) return;
            DateTimeOffset now = m_Context.Clock.UtcNow;
            bool changed = FinalizeIfDue(now);
            if (changed) SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
            if (m_State.finished)
            {
                if (changed) NotifyChanged();
                return;
            }
            if (!m_ProcessedFactIds.Add(fact.FactId)) return;
            if (!int.TryParse(fact.LevelId, out int completedLevel) || completedLevel < m_State.startLevel) return;

            int inferredProgress = checked(completedLevel - m_State.startLevel + 1);
            m_State.playerCompletedStages = Mathf.Clamp(Math.Max(m_State.playerCompletedStages, inferredProgress),
                0, CurrentTargetStages);
            FinalizeIfDue(now);
            SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
            NotifyChanged();
        }

        private RaceActivityState ResolveState(bool active, bool unlocked)
        {
            if (m_State == null || !m_State.joined || m_State.rewardClaimed)
            {
                if (!active) return RaceActivityState.Inactive;
                return unlocked ? RaceActivityState.ReadyToJoin : RaceActivityState.Locked;
            }
            if (!unlocked) return RaceActivityState.Locked;
            if (m_State.finished) return RaceActivityState.Finished;
            return RaceActivityState.Racing;
        }

        private bool FinalizeIfDue(DateTimeOffset now)
        {
            if (m_State == null || !m_State.joined || m_State.finished) return false;
            DateTimeOffset raceEnd = m_Config.GetRaceEndUtc(FromUnixTime(m_State.joinedUtcUnixSeconds), CurrentEventId);
            DateTimeOffset observedAt = now < raceEnd ? now : raceEnd;
            List<RaceRacerSnapshot> racers = BuildRacers(observedAt);
            var candidates = racers.Where(r => r.Progress01 >= 1f && !m_State.finishedRacerIds.Contains(r.RacerId))
                .OrderBy(r => GetCrossingUtc(r, observedAt)).ThenByDescending(r => r.SortProgress).ThenBy(r => r.RacerId, StringComparer.Ordinal);
            bool changed = false;
            foreach (var racer in candidates)
            {
                if (m_State.finishedRacerIds.Count >= 3) break;
                m_State.finishedRacerIds.Add(racer.RacerId);
                m_State.finishedRacerUtcMilliseconds.Add(GetCrossingUtc(racer, observedAt).ToUnixTimeMilliseconds());
                changed = true;
            }
            if (m_State.finishedRacerIds.Count < 3 && now < raceEnd) return changed;
            DateTimeOffset finishedAt = m_State.finishedRacerIds.Count >= 3
                ? DateTimeOffset.FromUnixTimeMilliseconds(m_State.finishedRacerUtcMilliseconds[2]) : raceEnd;
            racers = BuildRacers(finishedAt);
            m_State.finalRacerProgress = new float[m_Config.RacerCount];
            foreach (var racer in racers)
            {
                int index = RacerIndex(racer.RacerId);
                bool crossed = m_State.finishedRacerIds.Contains(racer.RacerId);
                m_State.finalRacerProgress[index] = crossed ? 1f : Mathf.Min(racer.Progress01, .999f);
            }
            m_State.finished = true;
            m_State.finishedUtcUnixSeconds = finishedAt.ToUnixTimeSeconds();
            m_State.finalPlayerRank = FindPlayerRank(BuildRacers(finishedAt));
            if (m_State.finalPlayerRank <= 0) m_State.finalPlayerRank = m_Config.RacerCount;
            CapturePendingResult();
            return true;
        }

        private DateTimeOffset GetCrossingUtc(RaceRacerSnapshot racer, DateTimeOffset observedAt)
        {
            if (racer.IsPlayer) return observedAt;
            int index = RacerIndex(racer.RacerId) - 1;
            DateTimeOffset joined = FromUnixTime(m_State.joinedUtcUnixSeconds);
            double duration = (m_Config.GetRaceEndUtc(joined, CurrentEventId) - joined).TotalSeconds;
            DateTimeOffset timedCrossing = joined.AddSeconds(duration / EnsureNpcGoalRates()[index]);
            return timedCrossing < observedAt ? timedCrossing : observedAt;
        }

        private static int RacerIndex(string racerId) => racerId == "player" ? 0 : int.Parse(racerId.Substring(4));

        private List<RaceRacerSnapshot> BuildRacers(DateTimeOffset now)
        {
            var racers = new List<RaceRacerSnapshot>(m_Config.RacerCount);
            int targetStages = CurrentTargetStages;
            float playerProgress = m_State == null ? 0f : m_State.playerCompletedStages / (float)targetStages;
            if (m_State?.finished == true && m_State.finalRacerProgress?.Length == m_Config.RacerCount)
                playerProgress = m_State.finalRacerProgress[0];
            float playerGoalRate = m_State == null || !m_State.joined ? 1f : EnsurePlayerGoalRate();
            racers.Add(new RaceRacerSnapshot("player", "You", true, m_State?.playerCompletedStages ?? 0,
                targetStages, playerProgress, playerProgress * playerGoalRate));
            if (m_State == null || !m_State.joined) return racers;

            float elapsed01 = GetElapsed01(now);
            float[] rates = EnsureNpcGoalRates();
            for (int index = 0; index < m_Config.NpcCount; index++)
            {
                float rate = rates[index];
                float initialProgress = m_Config.NpcInitialProgress * (1f + index * 0.35f);
                float progress = Mathf.Max(initialProgress, elapsed01 * rate, playerProgress * rate);
                if (m_State.finished && m_State.finalRacerProgress?.Length == m_Config.RacerCount)
                    progress = m_State.finalRacerProgress[index + 1];
                int completedStages = Mathf.FloorToInt(Mathf.Clamp01(progress) * targetStages);
                racers.Add(new RaceRacerSnapshot($"npc-{index + 1}", GetNpcName(index), false,
                    completedStages, targetStages, progress, progress));
            }

            racers.Sort((left, right) =>
            {
                int leftFinish = m_State?.finishedRacerIds?.IndexOf(left.RacerId) ?? -1;
                int rightFinish = m_State?.finishedRacerIds?.IndexOf(right.RacerId) ?? -1;
                if (leftFinish >= 0 || rightFinish >= 0)
                {
                    if (leftFinish < 0) return 1;
                    if (rightFinish < 0) return -1;
                    return leftFinish.CompareTo(rightFinish);
                }
                int result = right.Progress01.CompareTo(left.Progress01);
                if (result == 0) result = right.SortProgress.CompareTo(left.SortProgress);
                if (result != 0) return result;
                if (left.IsPlayer != right.IsPlayer)
                {
                    bool bothAtStart = left.SortProgress <= Mathf.Epsilon && right.SortProgress <= Mathf.Epsilon;
                    if (bothAtStart) return left.IsPlayer ? 1 : -1;
                    return left.IsPlayer ? -1 : 1;
                }
                return string.CompareOrdinal(left.RacerId, right.RacerId);
            });
            for (int index = 0; index < racers.Count; index++) racers[index].Rank = index + 1;
            return racers;
        }

        private float GetElapsed01(DateTimeOffset now)
        {
            if (m_State == null || !m_State.joined || m_State.joinedUtcUnixSeconds <= 0) return 0f;
            DateTimeOffset joined = FromUnixTime(m_State.joinedUtcUnixSeconds);
            DateTimeOffset end = m_Config.GetRaceEndUtc(joined, CurrentEventId);
            double durationSeconds = Math.Max(1d, (end - joined).TotalSeconds);
            return Mathf.Clamp01((float)((now.ToUniversalTime() - joined).TotalSeconds / durationSeconds));
        }

        private float[] EnsureNpcGoalRates()
        {
            if (m_State.npcGoalRates == null || m_State.npcGoalRates.Length != m_Config.NpcCount)
                m_State.npcGoalRates = CreateNpcGoalRates(FromUnixTime(m_State.joinedUtcUnixSeconds));
            return m_State.npcGoalRates;
        }

        private float EnsurePlayerGoalRate()
        {
            if (m_State.playerGoalRate <= 0f)
                m_State.playerGoalRate = CreatePlayerGoalRate(FromUnixTime(m_State.joinedUtcUnixSeconds));
            return m_State.playerGoalRate;
        }

        private string GetNpcName(int index)
        {
            EnsureNpcNames();
            return m_State.npcNames[index];
        }

        private void EnsureNpcNames()
        {
            if (m_State == null) return;
            if (m_State.npcNames == null) m_State.npcNames = new List<string>();
            if (m_State.npcNames.Count == m_Config.NpcCount) return;
            m_State.npcNames = CreateNpcNames();
        }

        private List<string> CreateNpcNames()
        {
            m_NameProvider ??= new NameProvider();
            var names = new List<string>(m_Config.NpcCount);
            for (int index = 0; index < m_Config.NpcCount; index++)
                names.Add(m_NameProvider.GetRandomName());
            return names;
        }

        private float[] CreateNpcGoalRates(DateTimeOffset seedTime)
        {
            var values = new float[m_Config.NpcCount];
            uint state = StableHash($"{m_Config.RaceId}|{m_Context?.ProfileId}|{seedTime.ToUnixTimeSeconds()}");
            for (int index = 0; index < values.Length; index++)
            {
                state = unchecked(state * 1664525u + 1013904223u);
                float unit = (state & 0x00ffffffu) / 16777215f;
                values[index] = Mathf.Lerp(m_Config.NpcMinGoalRate, m_Config.NpcMaxGoalRate, unit);
            }
            return values;
        }

        private float CreatePlayerGoalRate(DateTimeOffset seedTime)
        {
            uint state = StableHash($"{m_Config.RaceId}|{m_Context?.ProfileId}|{seedTime.ToUnixTimeSeconds()}|player");
            state = unchecked(state * 1664525u + 1013904223u);
            float unit = (state & 0x00ffffffu) / 16777215f;
            return Mathf.Lerp(m_Config.PlayerMinGoalRate, m_Config.PlayerMaxGoalRate, unit);
        }

        private async UniTask LoadStateAsync(CancellationToken cancellationToken)
        {
            ActivityStorageReadResult read = await m_Context.Storage.ReadAsync(StateKey, cancellationToken);
            if (read.Status == ActivityStorageReadStatus.Corrupt)
                throw new InvalidOperationException("Race save data is corrupt: " + read.Error);
            if (read.Status == ActivityStorageReadStatus.Missing)
            {
                ResetState();
                return;
            }

            m_State = JsonUtility.FromJson<RacePersistedState>(read.Payload);
            m_AdoptExistingContent = m_State != null && string.IsNullOrEmpty(m_State.contentPeriodKey);
            if (m_State == null) throw new InvalidOperationException("Race save data is invalid.");
            // JsonUtility may deserialize a null nested record as an empty object in older payloads.
            if (m_State.pendingResult != null && string.IsNullOrEmpty(m_State.pendingResult.grantId)) m_State.pendingResult = null;
            if (!string.Equals(m_State.raceId, m_Config.RaceId, StringComparison.Ordinal))
            {
                ResetState();
                await SaveStateAsync(cancellationToken);
                return;
            }

            if (m_State.eventId <= 0) m_State.eventId = 1;
            if (!m_Config.SupportsContent(m_State.eventId)) throw new InvalidOperationException("Saved Race content is missing.");
            m_State.processedFactIds ??= new List<string>();
            m_State.finishedRacerIds ??= new List<string>();
            m_State.finishedRacerUtcMilliseconds ??= new List<long>();
            m_State.playerCompletedStages = Mathf.Clamp(m_State.playerCompletedStages, 0, CurrentTargetStages);
            if (m_State.joined)
            {
                if (m_State.joinedUtcUnixSeconds <= 0) throw new InvalidOperationException("Race save is missing its join time.");
                EnsureNpcGoalRates();
                EnsurePlayerGoalRate();
                if (m_State.finished && m_State.finalRacerProgress == null)
                {
                    DateTimeOffset finishedAt = m_State.finishedUtcUnixSeconds > 0 ? FromUnixTime(m_State.finishedUtcUnixSeconds) : m_Context.Clock.UtcNow;
                    var racers = BuildRacers(finishedAt);
                    var crossed = racers.Where(r => r.Progress01 >= 1f).ToList();
                    var player = crossed.FirstOrDefault(r => r.IsPlayer);
                    if (player != null && m_State.finalPlayerRank <= 3)
                    {
                        crossed.Remove(player);
                        crossed.Insert(Mathf.Clamp(m_State.finalPlayerRank - 1, 0, crossed.Count), player);
                    }
                    m_State.finishedRacerIds = crossed.Take(3).Select(r => r.RacerId).ToList();
                    m_State.finishedRacerUtcMilliseconds = m_State.finishedRacerIds.Select(_ => finishedAt.ToUnixTimeMilliseconds()).ToList();
                    DateTimeOffset deadline = m_Config.GetRaceEndUtc(FromUnixTime(m_State.joinedUtcUnixSeconds), CurrentEventId);
                    if (!m_State.rewardClaimed && m_State.finishedRacerIds.Count < 3 && m_Context.Clock.UtcNow < deadline)
                    {
                        m_State.finished = false;
                        m_State.finishedUtcUnixSeconds = 0;
                        m_State.finalPlayerRank = 0;
                    }
                    else
                    {
                        m_State.finalRacerProgress = new float[m_Config.RacerCount];
                        foreach (var racer in racers) m_State.finalRacerProgress[RacerIndex(racer.RacerId)] = racer.Progress01;
                    }
                }
            }
            foreach (string factId in m_State.processedFactIds)
                if (!string.IsNullOrWhiteSpace(factId)) m_ProcessedFactIds.Add(factId);
        }

        // Old saves adopt this period without losing progress or changing existing reward receipts.
        // Later periods reset through the module's existing reset path and get distinct grant IDs.
        private void EnsurePeriod()
        {
            if (m_Context == null || m_State == null || m_IsClaiming || m_StartOperation != null) return;
            // Finalize the old race before selecting/resetting a new period, even after a long offline gap.
            bool resultChanged = m_State.joined && !m_State.rewardClaimed && FinalizeIfDue(m_Context.Clock.UtcNow);
            resultChanged |= CapturePendingResult();
            if (m_State.joined && m_State.finished && !m_State.rewardClaimed)
            {
                if (resultChanged) SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
                return;
            }
            ActivityPeriod period = m_Config.GetPeriod(m_Context.Clock.UtcNow);
            string contentPeriod = period.Key ?? ("fixed/" + period.StartUtc.ToUnixTimeSeconds());
            bool changed = !string.Equals(m_State.periodKey, period.Key, StringComparison.Ordinal);
            int previousEvent = m_State.eventId;
            string previousContentPeriod = m_State.contentPeriodKey;
            bool adopt = m_AdoptExistingContent;
            if (changed && !string.IsNullOrEmpty(m_State.periodKey))
            {
                ResetState();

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
                    m_State.eventId = m_Config.ContentSelection.Select(m_StageLevelProvider(), lastEvent, 1);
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
            if (!changed) return;
            m_State.periodKey = period.Key;
            SaveStateAsync(CancellationToken.None).Forget(Debug.LogException);
        }
        private bool CapturePendingResult()
        {
            if (m_State == null || !m_State.joined || !m_State.finished || m_State.rewardClaimed) return false;
            bool changed = false;
            if (m_State.pendingResult == null || string.IsNullOrEmpty(m_State.pendingResult.grantId))
            {
                m_State.pendingResult = new RacePendingResult
                {
                    grantId = BuildGrantId(), eventId = CurrentEventId, playerRank = m_State.finalPlayerRank,
                    targetStages = CurrentTargetStages,
                    deadlineUnixSeconds = m_Config.GetRaceEndUtc(FromUnixTime(m_State.joinedUtcUnixSeconds), CurrentEventId).ToUnixTimeSeconds(),
                    hasReward = m_State.finalPlayerRank >= 1 && m_State.finalPlayerRank <= 3 && m_State.finishedRacerIds.Contains("player")
                };
                changed = true;
            }
            RacePendingResult result = m_State.pendingResult;
            // A missing reward definition is retryable, not a losing result.
            if (result.hasReward && (result.items == null || result.items.Count == 0))
            {
                RaceRewardDefinition reward = m_Config.GetRewardForRank(result.playerRank, result.eventId)?.Reward;
                if (reward != null && reward.Entries.Count > 0 && reward.Entries.All(entry => entry != null && entry.Definition != null && entry.RequestAmount > 0))
                {
                    result.items = reward.Entries.Select(entry => new RaceResultRewardItem
                    {
                        scope = entry.Definition.Scope, definitionKey = entry.Definition.ResourceKey,
                        resourceKey = entry.ResourceKey, unit = entry.Unit, requestAmount = entry.RequestAmount,
                        amount = entry.Amount, grantMode = (int)entry.GrantMode
                    }).ToList();
                    result.chestStyleId = reward.ChestStyle != null ? reward.ChestStyle.id : 0;
                    result.presentationKey = reward.ChestStyle?.PresentationKey;
                    result.presentationVariant = reward.ChestStyle?.PresentationVariant ?? 0;
                    changed = true;
                }
            }
            return changed;
        }

        private IReadOnlyList<RewardEntry> ResolveResultEntries(RacePendingResult result)
        {
            if (result?.items == null) return null;
            var entries = new List<RewardEntry>();
            var catalog = GameEntry.CustomConfig?.RewardCatalog;
            var original = m_Config.GetRewardForRank(result.playerRank, result.eventId)?.Reward;
            foreach (var item in result.items)
            {
                RewardDefinitionSO definition = null;
                catalog?.TryGetDefinition(item.scope, item.definitionKey, out definition);
                definition ??= original?.Entries.Select(entry => entry.Definition).FirstOrDefault(candidate =>
                    candidate != null && candidate.Scope == item.scope && candidate.ResourceKey == item.definitionKey);
                if (definition == null) return null;
                var entry = new RewardEntry(definition, (RewardGrantMode)item.grantMode, item.amount, item.unit == "minute");
                // Definition changes must not silently alter the original request identity.
                if (entry.ResourceKey != item.resourceKey || entry.Unit != item.unit || entry.RequestAmount != item.requestAmount) return null;
                entries.Add(entry);
            }
            return entries.AsReadOnly();
        }

        internal RewardClaimData BuildResultClaimData(string resultId)
        {
            var result = m_State?.pendingResult;
            if (result == null || result.grantId != resultId || !result.hasReward)
                throw new InvalidOperationException("Race result is no longer available.");
            var entries = ResolveResultEntries(result);
            if (entries == null || entries.Count == 0) throw new InvalidOperationException("The saved Race reward cannot be displayed yet.");
            var data = new RewardClaimData { SourcePage = nameof(UI.RaceResultUIPanel),
                PresentationKey = result.presentationKey, PresentationVariant = result.presentationVariant };
            var style = m_Config.GetRewardForRank(result.playerRank, result.eventId)?.Reward?.ChestStyle;
            if (style != null && style.id == result.chestStyleId) data.ChestStyle = style;
            foreach (var entry in entries) data.Add(entry);
            return data;
        }

        private void ResetState()
        {
            m_PresentedProgress.Clear();
            PresentationRevision++;
            m_AdoptExistingContent = false;
            m_ProcessedFactIds.Clear();
            m_State = new RacePersistedState { raceId = m_Config.RaceId };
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
            if (!m_IsInitialized || m_StartOperation != null) return;
            ResetState();
            await SaveStateAsync(CancellationToken.None);
            NotifyChanged();
        }

        private void RegisterTestModeModule()
        {
            if (GameEntry.TestMode == null || m_TestModeModule != null) return;
            var module = new RaceTestModeModule(this);
            if (GameEntry.TestMode.RegisterModule(module)) m_TestModeModule = module;
        }

        private void UnregisterTestModeModule()
        {
            if (m_TestModeModule == null) return;
            GameEntry.TestMode?.UnregisterModule(m_TestModeModule);
            m_TestModeModule = null;
        }

#endif
        private UniTask SaveStateAsync(CancellationToken cancellationToken) => SaveStateAsync(m_State, cancellationToken);

        private async UniTask SaveStateAsync(RacePersistedState state, CancellationToken cancellationToken)
        {
            if (m_Context == null || state == null) return;
            state.raceId = m_Config.RaceId;
            state.processedFactIds = m_ProcessedFactIds.OrderBy(id => id, StringComparer.Ordinal).ToList();
            await m_Context.Storage.WriteAsync(StateKey, JsonUtility.ToJson(state), StateSchemaVersion, cancellationToken);
            await m_Context.Storage.FlushAsync(cancellationToken);
        }

        private bool IsUnlocked()
        {
#if UNITY_EDITOR
            if (m_Config.EditorAlwaysUnlocked && (ServerUnlockLevel == null || !Application.isPlaying)) return true;
#endif
            return Ads.AdsServerConfig.IsPrimaryStageUnlocked(UnlockLevel);
        }

        private int GetCurrentLevel()
        {
            GameMode primaryMode = GameEntry.GameManager?.PrimaryGameMode ?? GameMode.None;
            int? current = GameEntry.SubGames?.Get(primaryMode)?.CurrentLevel;
            return Math.Max(1, current ?? 1);
        }

        private async UniTask OpenPageAsync(string pageKey, CancellationToken cancellationToken, object arguments = null)
        {
            ActivityUiOpenResult result = await m_Context.UI.OpenAsync(new ActivityPageRequest(pageKey, arguments: arguments ?? this), cancellationToken);
            if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                throw new InvalidOperationException(result.Reason ?? "The Race page could not be opened.");
        }

        private string BuildGrantId()
        {
            long joinedAt = m_State?.joinedUtcUnixSeconds ?? 0;
            int rank = m_State?.finalPlayerRank ?? 0;
            // Keep the first/legacy race's receipt key; later rounds can start within the same second.
            string roundSuffix = m_State != null && m_State.roundIndex > 1 ? $"/round/{m_State.roundIndex}" : string.Empty;
            return $"{Id}/{m_Config.RaceId}/{joinedAt}/rank-{rank}" + ActivityWeeklySchedule.GrantSuffix(m_State?.rewardPeriodKey) + roundSuffix;
        }

        private static int FindPlayerRank(IReadOnlyList<RaceRacerSnapshot> racers)
        {
            if (racers == null) return 0;
            foreach (RaceRacerSnapshot racer in racers)
                if (racer.IsPlayer) return racer.Rank;
            return 0;
        }

        private static DateTimeOffset FromUnixTime(long seconds) => DateTimeOffset.FromUnixTimeSeconds(Math.Max(0, seconds));

        private static uint StableHash(string value)
        {
            unchecked
            {
                uint hash = 2166136261u;
                foreach (char character in value ?? string.Empty)
                {
                    hash ^= character;
                    hash *= 16777619u;
                }
                return hash;
            }
        }

        private void EnsureInitialized()
        {
            EnsurePeriod();
            if (!m_IsInitialized) throw new InvalidOperationException("Race is not initialized.");
        }

        private void NotifyChanged()
        {
            StateChanged?.Invoke();
            EntriesChanged?.Invoke();
        }
    }
}
