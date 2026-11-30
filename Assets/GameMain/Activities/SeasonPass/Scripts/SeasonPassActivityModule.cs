using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas.Activities.SeasonPass
{
    public static class SeasonPassPageKeys
    {
        public const string Main = "main";
        public const string Rules = "rules";
        public const string Start = "start";
        public const string End = "end";
        public const string GoldPassPurchase = "gold_pass_purchase";
    }

    public enum SeasonPassTrack { Free, Premium }

    public sealed class SeasonPassTierSnapshot
    {
        public int Tier { get; }
        public int RequiredCharge { get; }
        public SeasonPassRewardDefinition FreeReward { get; }
        public SeasonPassRewardDefinition PremiumReward { get; }
        public IReadOnlyList<RewardEntry> FreeRewards { get; }
        public IReadOnlyList<RewardEntry> PremiumRewards { get; }
        public bool FreeClaimed { get; }
        public bool PremiumClaimed { get; }
        public bool CanClaimFree { get; }
        public bool CanClaimPremium { get; }

        internal SeasonPassTierSnapshot(SeasonPassTierDefinition definition, bool freeClaimed, bool premiumClaimed,
            bool canClaimFree, bool canClaimPremium = false)
        {
            Tier = definition.Tier;
            RequiredCharge = definition.RequiredCharge;
            FreeReward = definition.FreeReward;
            PremiumReward = definition.PremiumReward;
            FreeRewards = definition.FreeRewards;
            PremiumRewards = definition.PremiumRewards;
            FreeClaimed = freeClaimed;
            PremiumClaimed = premiumClaimed;
            CanClaimFree = canClaimFree;
            CanClaimPremium = canClaimPremium;
        }
    }

    /// <summary>通行证顶部当前档位的局部充能进度。</summary>
    public sealed class SeasonPassTierProgress
    {
        public int TargetTier { get; }
        public int CurrentCharge { get; }
        public int RequiredCharge { get; }
        public float FillAmount { get; }

        private SeasonPassTierProgress(int targetTier, int currentCharge, int requiredCharge, float fillAmount)
        {
            TargetTier = targetTier;
            CurrentCharge = currentCharge;
            RequiredCharge = requiredCharge;
            FillAmount = fillAmount;
        }

        internal static SeasonPassTierProgress Create(int totalCharge, IReadOnlyList<SeasonPassTierSnapshot> tiers)
        {
            if (tiers == null || tiers.Count == 0)
                return new SeasonPassTierProgress(0, 0, 0, 0f);

            int charge = Math.Max(0, totalCharge);
            int chargeBeforeTier = 0;
            for (int i = 0; i < tiers.Count; i++)
            {
                int requiredCharge = Math.Max(0, tiers[i].RequiredCharge);
                int completionCharge = checked(chargeBeforeTier + requiredCharge);
                if (charge < completionCharge)
                {
                    int currentCharge = Mathf.Clamp(charge - chargeBeforeTier, 0, requiredCharge);
                    float fillAmount = requiredCharge > 0 ? currentCharge / (float)requiredCharge : 1f;
                    return new SeasonPassTierProgress(tiers[i].Tier, currentCharge, requiredCharge, fillAmount);
                }
                chargeBeforeTier = completionCharge;
            }

            SeasonPassTierSnapshot lastTier = tiers[tiers.Count - 1];
            int lastRequiredCharge = Math.Max(0, lastTier.RequiredCharge);
            return new SeasonPassTierProgress(lastTier.Tier, lastRequiredCharge, lastRequiredCharge, 1f);
        }
    }

    public sealed class SeasonPassSnapshot
    {
        public const int BonusBankRequiredProgress = 10;
        internal const int CoinsPerBonusBankTier = 1000;

        public string PassId { get; }
        public string DisplayName { get; }
        public int Charge { get; }
        public int ChargePerCompletedLevel { get; }
        public int UnlockLevel { get; }
        public bool IsActive { get; }
        public bool IsUnlocked { get; }
        public bool IsPremiumActivated { get; }
        public DateTimeOffset EndUtc { get; }
        public IReadOnlyList<SeasonPassTierSnapshot> Tiers { get; }
        public bool IsBasePassCompleted { get; }
        public int BonusBankTier { get; }
        public int BonusBankProgress { get; }
        public int BonusBankTokens => BonusBankProgress * ChargePerCompletedLevel;
        public int BonusBankRequiredTokens => BonusBankRequiredProgress * ChargePerCompletedLevel;
        public bool IsBonusBankUnlocked => IsPremiumActivated;
        /// <summary>供顶部进度条显示的当前目标档位局部充能。</summary>
        public SeasonPassTierProgress CurrentTierProgress { get; }
        public int CurrentTier => CurrentTierProgress.TargetTier;

        internal SeasonPassSnapshot(SeasonPassActivityConfig config, int charge, int bonusBankTier,
            int bonusBankProgress, int unlockLevel, bool isActive, bool isUnlocked, bool isPremiumActivated,
            IReadOnlyList<SeasonPassTierSnapshot> tiers)
        {
            PassId = config.PassId;
            DisplayName = config.DisplayName;
            Charge = charge;
            ChargePerCompletedLevel = config.ChargePerCompletedLevel;
            UnlockLevel = unlockLevel;
            IsActive = isActive;
            IsUnlocked = isUnlocked;
            IsPremiumActivated = isPremiumActivated;
            EndUtc = config.EndUtc;
            Tiers = tiers;
            int totalRequiredCharge = 0;
            foreach (SeasonPassTierSnapshot tier in tiers)
                totalRequiredCharge = checked(totalRequiredCharge + Math.Max(0, tier.RequiredCharge));
            IsBasePassCompleted = charge >= totalRequiredCharge;
            BonusBankTier = IsBasePassCompleted ? Math.Max(0, bonusBankTier) : 0;
            BonusBankProgress = IsBasePassCompleted
                ? Mathf.Clamp(bonusBankProgress, 0, BonusBankRequiredProgress - 1)
                : 0;
            CurrentTierProgress = SeasonPassTierProgress.Create(charge, tiers);
        }

        /// <summary>单个里程碑只显示自身的状态：已达成满格、当前目标显示局部进度、后续档位为空。</summary>
        public float GetTierFillAmount(SeasonPassTierSnapshot tier)
        {
            if (tier == null) throw new ArgumentNullException(nameof(tier));
            int chargeBeforeTier = 0;
            foreach (SeasonPassTierSnapshot candidate in Tiers)
            {
                int requiredCharge = Math.Max(0, candidate.RequiredCharge);
                int completionCharge = checked(chargeBeforeTier + requiredCharge);
                if (candidate.Tier == tier.Tier)
                {
                    if (Charge >= completionCharge) return 1f;
                    return requiredCharge > 0
                        ? Mathf.Clamp01((Charge - chargeBeforeTier) / (float)requiredCharge)
                        : 1f;
                }
                chargeBeforeTier = completionCharge;
            }
            throw new ArgumentException("The tier does not belong to this snapshot.", nameof(tier));
        }
    }

    public sealed class SeasonPassClaimPresentation
    {
        public SeasonPassTrack Track { get; }
        public int Tier { get; }
        public IReadOnlyList<RewardEntry> Rewards { get; }
        public ActivityRewardReceipt Receipt { get; }

        public SeasonPassClaimPresentation(SeasonPassTrack track, int tier, IReadOnlyList<RewardEntry> rewards,
            ActivityRewardReceipt receipt)
        {
            Track = track;
            Tier = tier;
            Rewards = rewards ?? Array.Empty<RewardEntry>();
            Receipt = receipt;
        }
    }

    [Serializable]
    internal sealed class SeasonPassPersistedState
    {
        public string passId;
        public int charge;
        public int bonusBankTier;
        public int bonusBankProgress;
        public bool premiumActivated;
        public ActivityEndPageState endPage;
        public List<int> claimedFreeTiers = new List<int>();
        public List<int> claimedPremiumTiers = new List<int>();
        public List<string> processedFactIds = new List<string>();
    }

    /// <summary>通行证进度、奖励和当期 Gold Pass 权益。</summary>
    public sealed class SeasonPassActivityModule : IActivityModule, IActivityEntryProvider, IActivityEntrySchedule
    {
        public const string Id = "season_pass";
        private const string StateKey = "state";
        private const int StateSchemaVersion = 4;

        private readonly SeasonPassActivityConfig m_Config;
        private readonly Action<string, string, Action, Action<string>> m_PurchaseProduct;
        private readonly HashSet<int> m_ClaimedFreeTiers = new HashSet<int>();
        private readonly HashSet<int> m_ClaimedPremiumTiers = new HashSet<int>();
        private readonly HashSet<string> m_ProcessedFactIds = new HashSet<string>(StringComparer.Ordinal);
        private IActivityContext m_Context;
        private IDisposable m_LevelCompletedSubscription;
        private SeasonPassPersistedState m_State;
        private bool m_IsInitialized;
        private bool m_IsPurchasingGoldPass;
        private bool m_IsSettlingBonusBank;
        private int m_HomeDisplayedCharge;
        private int m_PendingHomeKeys;
        private long m_HomeKeyRevision;
        internal bool HasPaidGoldPassPendingSave { get; private set; }
        internal bool CanPurchaseGoldPass => m_IsInitialized && !m_Context.LifetimeToken.IsCancellationRequested &&
            !m_IsPurchasingGoldPass && !IsGoldPassActivated &&
            (HasPaidGoldPassPendingSave || (IsOpen && IsUnlocked()));
        private bool IsGoldPassActivated
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
                if (TestGoldPassActivated) return true;
#endif
                return m_State?.premiumActivated == true;
            }
        }
        // Presentation survives pooled/recreated pages, without changing the save schema.
        internal float DisplayedCharge { get; set; }
        internal float DisplayedBonusProgress { get; set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private SeasonPassTestModeModule m_TestModeModule;
        internal bool TestGoldPassActivated { get; private set; }
        internal bool TestIgnoreUnlockLevel { get; private set; }
#endif

        public string ModuleId => Id;
        public SeasonPassActivityConfig Config => m_Config;
        internal Func<int> ServerUnlockLevel { private get; set; }
        private int UnlockLevel => ServerUnlockLevel?.Invoke() ?? m_Config.UnlockLevel;
        public bool IsOpen => m_Config.IsActiveAt(m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow);
        public DateTimeOffset? NextEntryRefreshUtc => ActivityEntrySchedule.NextBoundary(
            m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow, m_Config.StartUtc, m_Config.EndUtc);
        public event Action EntriesChanged;
        public event Action StateChanged;
        internal event Action GoldPassPurchaseChanged;

        public SeasonPassActivityModule(SeasonPassActivityConfig config, IReadOnlyList<string> gameIds = null)
            : this(config, gameIds, Ads.AdsManager.PurchaseProduct)
        {
        }

        internal SeasonPassActivityModule(SeasonPassActivityConfig config, IReadOnlyList<string> gameIds,
            Action<string, string, Action, Action<string>> purchaseProduct)
        {
            m_Config = config ?? throw new ArgumentNullException(nameof(config));
            m_PurchaseProduct = purchaseProduct ?? throw new ArgumentNullException(nameof(purchaseProduct));
        }

        public async UniTask InitializeAsync(IActivityContext context, CancellationToken cancellationToken)
        {
            if (m_IsInitialized) throw new InvalidOperationException("Season pass has already been initialized.");
            m_Config.ValidateConfiguration();
            m_Context = context ?? throw new ArgumentNullException(nameof(context));
            cancellationToken.ThrowIfCancellationRequested();

            await LoadStateAsync(cancellationToken);
            if (ObserveEndPage()) await SaveStateAsync(cancellationToken);
            ResetHomeKeyPresentation(m_State.charge);
            DisplayedCharge = m_State.charge;
            DisplayedBonusProgress = ((float)m_State.bonusBankTier * SeasonPassSnapshot.BonusBankRequiredProgress
                + m_State.bonusBankProgress) * m_Config.ChargePerCompletedLevel;
            m_LevelCompletedSubscription = m_Context.GameFacts.Subscribe<ActivityLevelCompletedFact>(OnLevelCompleted);
            m_IsInitialized = true;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            RegisterTestModeModule();
#endif
            NotifyChanged();
        }

        public async UniTask ShutdownAsync()
        {
            m_IsInitialized = false;
            m_LevelCompletedSubscription?.Dispose();
            m_LevelCompletedSubscription = null;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            UnregisterTestModeModule();
            TestGoldPassActivated = false;
            TestIgnoreUnlockLevel = false;
#endif
            if (m_Context != null && m_State != null)
                await SaveStateAsync(CancellationToken.None);
        }

        public IReadOnlyList<ActivityEntryInfo> GetEntries()
        {
            if (!m_IsInitialized || !IsOpen) return Array.Empty<ActivityEntryInfo>();
            SeasonPassSnapshot snapshot = GetSnapshot();
            SeasonPassTierProgress progress = SeasonPassTierProgress.Create(m_HomeDisplayedCharge, snapshot.Tiers);
            bool unlocked = snapshot.IsUnlocked;
            int claimableCount = 0;
            int chargeRequired = 0;
            foreach (SeasonPassTierSnapshot tier in snapshot.Tiers)
            {
                chargeRequired += tier.RequiredCharge;
                if (chargeRequired > m_HomeDisplayedCharge) break;
                if (tier.CanClaimFree) claimableCount++;
                if (tier.CanClaimPremium) claimableCount++;
            }
            return new[]
            {
                new ActivityEntryInfo("main", m_Config.EntryLabel, "season-pass", interactable: unlocked,
                    unavailableReasonKey: unlocked ? null : $"达到第 {UnlockLevel} 关后开启",
                    badgeCount: claimableCount, order: 100, countdownEndUtc: snapshot.EndUtc)
                {
                    LockedUntilLevel = unlocked ? (int?)null : UnlockLevel,
                    HomeProgress = unlocked && progress.TargetTier > 0
                        ? (progress.TargetTier, progress.FillAmount)
                        : ((int Tier, float Fill)?)null
                }
            };
        }

        internal (int Count, int Charge, long Revision) GetPendingHomeKeys() =>
            m_IsInitialized && IsOpen && IsUnlocked() && m_PendingHomeKeys > 0
                ? (m_PendingHomeKeys, m_State.charge, m_HomeKeyRevision)
                : default;

        internal void CompleteHomeKeyFlight(int count, int charge, long revision)
        {
            if (!m_IsInitialized || !IsOpen || !IsUnlocked() || revision != m_HomeKeyRevision ||
                count <= 0 || count > m_PendingHomeKeys ||
                charge < m_HomeDisplayedCharge || charge > m_State.charge) return;

            m_PendingHomeKeys -= count;
            m_HomeDisplayedCharge = charge;
            m_HomeKeyRevision++;
            EntriesChanged?.Invoke();
        }

        public async UniTask OpenEntryAsync(string entryId, CancellationToken cancellationToken)
        {
            if (!string.Equals(entryId, "main", StringComparison.Ordinal))
                throw new ArgumentException("Unknown season pass entry.", nameof(entryId));
            EnsureCanOpen();
            ActivityUiOpenResult result = await TryOpenStartAsync(cancellationToken);
            if (result.Status == ActivityUiOpenStatus.Unavailable)
                await OpenMainAsync(cancellationToken);
            else if (result.Status == ActivityUiOpenStatus.Failed)
                throw new InvalidOperationException(result.Reason ?? "The season pass start page could not be opened.");
        }

        internal UniTask<ActivityUiOpenResult> TryOpenStartAsync(CancellationToken cancellationToken) =>
            ActivityStartPage.OpenAsync(m_Context, SeasonPassPageKeys.Start, this, GetOpenStartPeriod, cancellationToken);

        private ActivityPeriod? GetOpenStartPeriod() =>
            m_IsInitialized && IsOpen && IsUnlocked()
                ? new ActivityPeriod(m_Config.PassId, m_Config.StartUtc, m_Config.EndUtc, m_Config.EndUtc)
                : (ActivityPeriod?)null;

        internal bool HasPendingEnd
        {
            get
            {
                if (!m_IsInitialized || m_IsPurchasingGoldPass) return false;
                ObserveEndPage();
                return m_State.endPage.pending.Count > 0;
            }
        }

        internal async UniTask<ActivityUiOpenResult> OpenPendingEndAsync(CancellationToken cancellationToken)
        {
            if (!HasPendingEnd) return new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable);
            await SaveStateAsync(cancellationToken);
            return await m_State.endPage.OpenAsync(m_Context, this,
                () => SaveStateAsync(CancellationToken.None), cancellationToken);
        }

        // Null leaves the notice pending. A completed notice reports only newly granted coins.
        internal async UniTask<long?> SettleBonusBankAsync(ActivityEndPageArguments arguments)
        {
            ActivityEndPageNotice notice = arguments.Notice;
            if (!m_IsInitialized || m_IsSettlingBonusBank || !ReferenceEquals(arguments.Module, this) ||
                !m_State.endPage.pending.Contains(notice)) return null;

            m_IsSettlingBonusBank = true;
            try
            {
                CancellationToken token = m_Context.LifetimeToken;
                token.ThrowIfCancellationRequested();
                long coins = long.Parse(notice.summary, CultureInfo.InvariantCulture);
                long grantedCoins = 0;
                if (coins > 0)
                {
                    var request = new ActivityRewardRequest($"{Id}/{notice.periodKey}/bonus_bank", notice.periodKey,
                        "profile", new[] { new ActivityRewardItem("currency.money", "count", coins) });
                    ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(request, token);
                    if (receipt.Status != ActivityRewardStatus.Granted && receipt.Status != ActivityRewardStatus.AlreadyGranted)
                    {
                        Debug.LogWarning($"[SeasonPass] Bonus Bank settlement failed: {receipt.Status} ({receipt.Reason}).");
                        return null;
                    }
                    if (receipt.Status == ActivityRewardStatus.Granted) grantedCoins = coins;
                }

                await arguments.ConfirmShownAsync();
                return m_State.endPage.pending.Contains(notice) ? (long?)null : grantedCoins;
            }
            finally
            {
                m_IsSettlingBonusBank = false;
            }
        }

        private bool ObserveEndPage()
        {
            DateTimeOffset now = m_Context.Clock.UtcNow;
            var period = new ActivityPeriod(m_Config.PassId, m_Config.StartUtc, m_Config.EndUtc, m_Config.EndUtc);
            m_State.endPage ??= new ActivityEndPageState();
            bool paid = m_State.premiumActivated || HasPaidGoldPassPendingSave;
            // A checkout started while open may finish just after the deadline.
            if (now >= period.EndUtc && m_IsPurchasingGoldPass && !paid) return false;

            long coins = paid ? (long)m_State.bonusBankTier * SeasonPassSnapshot.CoinsPerBonusBankTier : 0;
            string summary = coins.ToString(CultureInfo.InvariantCulture);
            ActivityEndPageNotice notice = m_State.endPage.observed;
            bool updated = false;
            if (!m_State.endPage.observedEnded && notice?.periodKey == period.Key)
            {
                long end = period.EndUtc.ToUnixTimeSeconds();
                updated = notice.endUtcUnixSeconds != end || notice.summary != summary;
                notice.endUtcUnixSeconds = end;
                notice.summary = summary;
            }

            string legacyPeriodKey = paid || m_State.charge > 0 ? period.Key : null;
            return m_State.endPage.Observe(period, now, IsUnlocked() || legacyPeriodKey != null, summary,
                legacyPeriodKey, _ => period) || updated;
        }

        public UniTask OpenMainAsync(CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            return OpenPageAsync(SeasonPassPageKeys.Main, this, cancellationToken);
        }

        public UniTask OpenStartAsync(CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            return OpenPageAsync(SeasonPassPageKeys.Start, this, cancellationToken);
        }

        public SeasonPassSnapshot GetSnapshot()
        {
            DateTimeOffset now = m_Context?.Clock.UtcNow ?? DateTimeOffset.UtcNow;
            bool active = m_Config.IsActiveAt(now);
            bool unlocked = IsUnlocked();
            bool premiumActivated = IsGoldPassActivated;
            var tiers = new List<SeasonPassTierSnapshot>(m_Config.Tiers.Count);
            foreach (SeasonPassTierDefinition tier in m_Config.Tiers)
            {
                bool freeClaimed = m_ClaimedFreeTiers.Contains(tier.Tier);
                bool premiumClaimed = m_ClaimedPremiumTiers.Contains(tier.Tier);
                bool reached = HasReachedTier(tier.Tier);
                bool canClaimFree = active && unlocked && !freeClaimed && reached && CanGrantAll(tier.FreeRewards);
                bool canClaimPremium = active && unlocked && premiumActivated
                    && !premiumClaimed && reached && CanGrantAll(tier.PremiumRewards);
                tiers.Add(new SeasonPassTierSnapshot(tier, freeClaimed, premiumClaimed, canClaimFree, canClaimPremium));
            }
            return new SeasonPassSnapshot(m_Config, m_State?.charge ?? 0, m_State?.bonusBankTier ?? 0,
                m_State?.bonusBankProgress ?? 0, UnlockLevel, active, unlocked,
                premiumActivated, tiers.AsReadOnly());
        }

        public async UniTask<ActivityRewardReceipt> ClaimFreeAsync(int tier, CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            SeasonPassTierDefinition definition = m_Config.GetTier(tier);
            if (definition == null) throw new ArgumentOutOfRangeException(nameof(tier));
            if (m_ClaimedFreeTiers.Contains(tier))
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Free, tier), ActivityRewardStatus.AlreadyGranted);
            if (!HasReachedTier(tier))
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Free, tier), ActivityRewardStatus.Failed, reason: "Insufficient pass charge.");
            if (definition.FreeRewards.Count == 0)
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Free, tier), ActivityRewardStatus.Unsupported, reason: "This tier has no free reward.");
            if (!CanGrantAll(definition.FreeRewards))
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Free, tier), ActivityRewardStatus.Unsupported,
                    reason: "One or more reward types are not mapped by this game.");

            var request = new ActivityRewardRequest(BuildGrantId(SeasonPassTrack.Free, tier), m_Config.PassId, "profile",
                definition.FreeRewards.Select(reward => new ActivityRewardItem(reward.ResourceKey, reward.Unit, reward.RequestAmount)));
            ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(request, cancellationToken);
            if (receipt.Status == ActivityRewardStatus.Granted || receipt.Status == ActivityRewardStatus.AlreadyGranted)
            {
                m_ClaimedFreeTiers.Add(tier);
                await SaveStateAsync(cancellationToken);
                NotifyChanged();
            }
            return receipt;
        }

        public async UniTask<ActivityRewardReceipt> ClaimPremiumAsync(int tier, CancellationToken cancellationToken = default)
        {
            EnsureCanOpen();
            SeasonPassTierDefinition definition = m_Config.GetTier(tier);
            if (definition == null) throw new ArgumentOutOfRangeException(nameof(tier));
            if (!IsGoldPassActivated)
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Premium, tier), ActivityRewardStatus.Failed,
                    reason: "Gold Pass is not activated.");
            if (m_ClaimedPremiumTiers.Contains(tier))
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Premium, tier), ActivityRewardStatus.AlreadyGranted);
            if (!HasReachedTier(tier))
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Premium, tier), ActivityRewardStatus.Failed,
                    reason: "Insufficient pass charge.");
            if (definition.PremiumRewards.Count == 0)
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Premium, tier), ActivityRewardStatus.Unsupported,
                    reason: "This tier has no Gold Pass reward.");
            if (!CanGrantAll(definition.PremiumRewards))
                return new ActivityRewardReceipt(BuildGrantId(SeasonPassTrack.Premium, tier), ActivityRewardStatus.Unsupported,
                    reason: "One or more reward types are not mapped by this game.");

            var request = new ActivityRewardRequest(BuildGrantId(SeasonPassTrack.Premium, tier), m_Config.PassId, "profile",
                definition.PremiumRewards.Select(reward => new ActivityRewardItem(reward.ResourceKey, reward.Unit, reward.RequestAmount)));
            ActivityRewardReceipt receipt = await m_Context.Rewards.GrantAsync(request, cancellationToken);
            if (receipt.Status == ActivityRewardStatus.Granted || receipt.Status == ActivityRewardStatus.AlreadyGranted)
            {
                m_ClaimedPremiumTiers.Add(tier);
                await SaveStateAsync(cancellationToken);
                NotifyChanged();
            }
            return receipt;
        }

        public UniTask OpenRulesAsync(CancellationToken cancellationToken = default)
        {
            return OpenPageAsync(SeasonPassPageKeys.Rules, this, cancellationToken);
        }

        public UniTask OpenGoldPassPurchaseAsync(CancellationToken cancellationToken = default)
        {
            if (!Ads.AdsManager.IsIapEnabled && !HasPaidGoldPassPendingSave) return UniTask.CompletedTask;
            EnsureCanOpen();
            return OpenPageAsync(SeasonPassPageKeys.GoldPassPurchase, this, cancellationToken);
        }

        internal async UniTask<(ShopBuyResult Result, string Message)> PurchaseGoldPassAsync(ShopProductConfigSO product)
        {
            if (m_IsPurchasingGoldPass) return (ShopBuyResult.Pending, null);
            if (!CanPurchaseGoldPass) return (ShopBuyResult.NotVisible, null);
            if (product == null || string.IsNullOrWhiteSpace(product.productId))
                return (ShopBuyResult.InvalidItem, "Gold Pass SKU is missing.");

            IActivityContext context = m_Context;
            m_IsPurchasingGoldPass = true;
            try
            {
                GoldPassPurchaseChanged?.Invoke();
                if (!HasPaidGoldPassPendingSave)
                {
                    var checkout = new UniTaskCompletionSource<(bool Success, string Message)>();
                    string productName = string.IsNullOrWhiteSpace(product.productName) ? product.productId : product.productName;
                    try
                    {
                        m_PurchaseProduct(product.productId, productName,
                            () => checkout.TrySetResult((true, null)),
                            message => checkout.TrySetResult((false, message)));
                    }
                    catch (Exception error)
                    {
                        checkout.TrySetResult((false, error.Message));
                    }

                    var result = await checkout.Task;
                    if (!result.Success) return (ShopBuyResult.PaymentUnavailable, result.Message);
                    if (!m_IsInitialized || !ReferenceEquals(context, m_Context))
                    {
                        Debug.LogError($"[SeasonPass] Gold Pass payment succeeded after the activity shut down ({m_Config.PassId}).");
                        return (ShopBuyResult.RewardDeliveryFailed, null);
                    }

                    HasPaidGoldPassPendingSave = true;
                }

                try
                {
                    await SaveStateAsync(CancellationToken.None);
                }
                catch (Exception error)
                {
                    return (ShopBuyResult.RewardDeliveryFailed, error.Message);
                }

                m_State.premiumActivated = true;
                HasPaidGoldPassPendingSave = false;
                NotifyChanged();
                return (ShopBuyResult.Success, null);
            }
            finally
            {
                m_IsPurchasingGoldPass = false;
                GoldPassPurchaseChanged?.Invoke();
            }
        }

        private void OnLevelCompleted(ActivityLevelCompletedFact fact)
        {
            if (!m_IsInitialized || fact == null || !fact.Won || !IsOpen || !IsUnlocked()) return;
            if (!m_ProcessedFactIds.Add(fact.FactId)) return;

            ApplyWinProgress(GetTotalRequiredCharge());
            SaveStateAsync(m_Context.LifetimeToken).Forget(Debug.LogException);
            NotifyChanged();
        }

        private void ApplyWinProgress(int totalRequiredCharge)
        {
            int earnedKeys = m_Config.ChargePerCompletedLevel;
            if (m_State.charge < totalRequiredCharge)
            {
                int previousCharge = m_State.charge;
                long updatedCharge = (long)m_State.charge + m_Config.ChargePerCompletedLevel;
                m_State.charge = (int)Math.Min(totalRequiredCharge, updatedCharge);
                earnedKeys = m_State.charge - previousCharge;
            }
            else
            {
                m_State.bonusBankProgress++;
                if (m_State.bonusBankProgress >= SeasonPassSnapshot.BonusBankRequiredProgress)
                {
                    m_State.bonusBankProgress = 0;
                    if (m_State.bonusBankTier < int.MaxValue) m_State.bonusBankTier++;
                }
            }
            // The home entry presents the earned progress when the keys land.
            m_PendingHomeKeys = (int)Math.Min(int.MaxValue, (long)m_PendingHomeKeys + earnedKeys);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal async UniTask CompleteTestTiersAsync(CancellationToken cancellationToken)
        {
            if (!m_IsInitialized) return;
            cancellationToken.ThrowIfCancellationRequested();
            int totalRequiredCharge = GetTotalRequiredCharge();
            if (m_State.charge < totalRequiredCharge)
            {
                m_State.charge = totalRequiredCharge;
                ResetHomeKeyPresentation(totalRequiredCharge);
                DisplayedCharge = totalRequiredCharge;
            }
            await SaveTestChangeAsync(cancellationToken);
        }

        internal async UniTask SimulateTestWinsAsync(int count, bool bankOnly, CancellationToken cancellationToken)
        {
            EnsureCanOpen();
            cancellationToken.ThrowIfCancellationRequested();
            int totalRequiredCharge = GetTotalRequiredCharge();
            if (bankOnly && m_State.charge < totalRequiredCharge)
            {
                Debug.LogWarning("[SeasonPassTestMode] 请先解锁全部档位，再增加金库进度。");
                return;
            }
            for (int i = 0; i < count; i++) ApplyWinProgress(totalRequiredCharge);
            await SaveTestChangeAsync(cancellationToken);
        }

        internal async UniTask ClearTestBankAsync(CancellationToken cancellationToken)
        {
            if (!m_IsInitialized) return;
            cancellationToken.ThrowIfCancellationRequested();
            SetBonusBankProgressFromWins(0);
            ResetHomeKeyPresentation(m_State.charge);
            DisplayedBonusProgress = 0f;
            await SaveTestChangeAsync(cancellationToken);
        }

        internal void SetTestGoldPassActivated(bool value)
        {
            if (!m_IsInitialized || m_IsPurchasingGoldPass || HasPaidGoldPassPendingSave) return;
            TestGoldPassActivated = value;
            NotifyChanged();
            GoldPassPurchaseChanged?.Invoke();
        }

        internal void SetTestIgnoreUnlockLevel(bool value)
        {
            if (!m_IsInitialized) return;
            TestIgnoreUnlockLevel = value;
            NotifyChanged();
            GoldPassPurchaseChanged?.Invoke();
        }

        internal async UniTask ResetTestStateAsync(CancellationToken cancellationToken)
        {
            if (!m_IsInitialized || m_IsPurchasingGoldPass || HasPaidGoldPassPendingSave) return;
            cancellationToken.ThrowIfCancellationRequested();
            TestGoldPassActivated = false;
            ResetState();
            await SaveTestChangeAsync(cancellationToken);
            if (m_IsInitialized) GoldPassPurchaseChanged?.Invoke();
        }

        private async UniTask SaveTestChangeAsync(CancellationToken cancellationToken)
        {
            await SaveStateAsync(cancellationToken);
            if (m_IsInitialized) NotifyChanged();
        }

        private void RegisterTestModeModule()
        {
            if (GameEntry.TestMode == null || m_TestModeModule != null) return;
            var module = new SeasonPassTestModeModule(this);
            if (GameEntry.TestMode.RegisterModule(module)) m_TestModeModule = module;
        }

        private void UnregisterTestModeModule()
        {
            if (m_TestModeModule == null) return;
            GameEntry.TestMode?.UnregisterModule(m_TestModeModule);
            m_TestModeModule = null;
        }
#endif

        private async UniTask LoadStateAsync(CancellationToken cancellationToken)
        {
            ActivityStorageReadResult read = await m_Context.Storage.ReadAsync(StateKey, cancellationToken);
            if (read.Status == ActivityStorageReadStatus.Corrupt)
                throw new InvalidOperationException("Season pass save data is corrupt: " + read.Error);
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
                throw new InvalidOperationException("Season pass save schema is newer than supported.");

            m_State = JsonUtility.FromJson<SeasonPassPersistedState>(read.Payload);
            if (m_State == null) throw new InvalidOperationException("Season pass save data is invalid.");
            if (!string.Equals(m_State.passId, m_Config.PassId, StringComparison.Ordinal))
            {
                ActivityEndPageState endPage = m_State.endPage;
                ResetState();
                m_State.endPage = endPage;
                await SaveStateAsync(cancellationToken);
                return;
            }

            int totalRequiredCharge = GetTotalRequiredCharge();
            m_State.charge = Mathf.Clamp(m_State.charge, 0, totalRequiredCharge);
            m_State.bonusBankTier = Math.Max(0, m_State.bonusBankTier);
            m_State.bonusBankProgress = Mathf.Clamp(m_State.bonusBankProgress, 0,
                SeasonPassSnapshot.BonusBankRequiredProgress - 1);
            if (m_State.charge < totalRequiredCharge)
            {
                m_State.bonusBankTier = 0;
                m_State.bonusBankProgress = 0;
            }
            m_State.claimedFreeTiers ??= new List<int>();
            m_State.claimedPremiumTiers ??= new List<int>();
            m_State.processedFactIds ??= new List<string>();
            foreach (int tier in m_State.claimedFreeTiers.Where(IsKnownTier)) m_ClaimedFreeTiers.Add(tier);
            foreach (int tier in m_State.claimedPremiumTiers.Where(IsKnownTier)) m_ClaimedPremiumTiers.Add(tier);
            foreach (string factId in m_State.processedFactIds.Where(id => !string.IsNullOrWhiteSpace(id))) m_ProcessedFactIds.Add(factId);
        }

        private void ResetState()
        {
            m_ClaimedFreeTiers.Clear();
            m_ClaimedPremiumTiers.Clear();
            m_ProcessedFactIds.Clear();
            m_State = new SeasonPassPersistedState { passId = m_Config.PassId, charge = 0 };
            ResetHomeKeyPresentation(0);
            DisplayedCharge = 0f;
            DisplayedBonusProgress = 0f;
        }

        private void ResetHomeKeyPresentation(int charge)
        {
            m_HomeDisplayedCharge = charge;
            m_PendingHomeKeys = 0;
            m_HomeKeyRevision++;
        }

        private async UniTask SaveStateAsync(CancellationToken cancellationToken)
        {
            if (m_Context == null || m_State == null) return;
            ObserveEndPage();
            m_State.passId = m_Config.PassId;
            m_State.claimedFreeTiers = m_ClaimedFreeTiers.OrderBy(tier => tier).ToList();
            m_State.claimedPremiumTiers = m_ClaimedPremiumTiers.OrderBy(tier => tier).ToList();
            m_State.processedFactIds = m_ProcessedFactIds.OrderBy(id => id, StringComparer.Ordinal).ToList();
            // Save a confirmed purchase even if another state update saves before delivery finishes.
            bool premiumActivated = m_State.premiumActivated;
            string payload;
            try
            {
                m_State.premiumActivated |= HasPaidGoldPassPendingSave;
                payload = JsonUtility.ToJson(m_State);
            }
            finally
            {
                m_State.premiumActivated = premiumActivated;
            }
            await m_Context.Storage.WriteAsync(StateKey, payload, StateSchemaVersion, cancellationToken);
            await m_Context.Storage.FlushAsync(cancellationToken);
        }

        private bool IsUnlocked()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            if (TestIgnoreUnlockLevel) return true;
#endif
#if UNITY_EDITOR
            if (m_Config.EditorAlwaysUnlocked && (ServerUnlockLevel == null || !Application.isPlaying)) return true;
#endif
            return Ads.AdsServerConfig.IsPrimaryStageUnlocked(UnlockLevel);
        }

        private bool CanGrantAll(IReadOnlyList<RewardEntry> rewards)
        {
            if (rewards.Count == 0) return false;
            foreach (RewardEntry reward in rewards)
            {
                if (!m_Context.Rewards.CanGrant(reward.ResourceKey, "profile")) return false;
            }
            return true;
        }

        private bool HasReachedTier(int tier)
        {
            int completionCharge = 0;
            foreach (SeasonPassTierDefinition definition in m_Config.Tiers)
            {
                completionCharge = checked(completionCharge + Math.Max(0, definition.RequiredCharge));
                if (definition.Tier == tier) return m_State.charge >= completionCharge;
            }
            return false;
        }

        private int GetTotalRequiredCharge()
        {
            int totalRequiredCharge = 0;
            foreach (SeasonPassTierDefinition definition in m_Config.Tiers)
                totalRequiredCharge = checked(totalRequiredCharge + Math.Max(0, definition.RequiredCharge));
            return totalRequiredCharge;
        }

        private void SetBonusBankProgressFromWins(long bonusBankWins)
        {
            long requiredProgress = SeasonPassSnapshot.BonusBankRequiredProgress;
            long tier = Math.Max(0L, bonusBankWins) / requiredProgress;
            m_State.bonusBankTier = (int)Math.Min(int.MaxValue, tier);
            m_State.bonusBankProgress = (int)(Math.Max(0L, bonusBankWins) % requiredProgress);
        }

        private async UniTask OpenPageAsync(string pageKey, object userData, CancellationToken cancellationToken)
        {
            ActivityUiOpenResult result = await m_Context.UI.OpenAsync(new ActivityPageRequest(pageKey, arguments: userData), cancellationToken);
            if (result.Status != ActivityUiOpenStatus.Opened && result.Status != ActivityUiOpenStatus.Reused)
                throw new InvalidOperationException(result.Reason ?? "The season pass page could not be opened.");
        }

        private void EnsureCanOpen()
        {
            if (!m_IsInitialized) throw new InvalidOperationException("Season pass is not initialized.");
            if (!m_Config.IsActiveAt(m_Context.Clock.UtcNow)) throw new InvalidOperationException("Season pass is not active.");
            if (!IsUnlocked()) throw new InvalidOperationException($"Season pass unlocks at level {UnlockLevel}.");
        }

        private bool IsKnownTier(int tier) => m_Config.GetTier(tier) != null;

        private string BuildGrantId(SeasonPassTrack track, int tier)
        {
            return $"{Id}/{m_Config.PassId}/{track.ToString().ToLowerInvariant()}/{tier}";
        }

        private void NotifyChanged()
        {
            StateChanged?.Invoke();
            EntriesChanged?.Invoke();
        }
    }
}
