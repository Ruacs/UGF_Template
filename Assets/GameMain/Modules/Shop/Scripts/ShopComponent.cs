using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Ads;
using UnityEngine;
using UnityGameFramework.Runtime;
using ProductInfo = YzAdComponent.ProductInfo;

namespace Lokas
{
    public partial class ShopComponent : GameFrameworkComponent
    {

        [Tooltip("客户端商店开关。服务器 EnableShop 为 false 时关闭。")]
        [SerializeField] private bool m_enableShop = true;
        [Tooltip("商店目录的公共 SO 逻辑资源名，由 ProcedurePreload 加载。场景不直接绑定 Catalog。")]
        [SerializeField] private string m_CatalogAssetName = "Shop/ShopCatalog";
        [SerializeField] private ShopCatalogSO m_Catalog;
        [Tooltip("可选：实现 IShopCurrencyPayment 的项目组件。未绑定时仅支持 common/currency.money。")]
        [SerializeField] private MonoBehaviour m_CurrencyPayment;
        public string CatalogAssetName => m_CatalogAssetName;

        public event Action<ShopItemConfigSO, ShopBuyResult, string> OnBuyFinished;
        public event Action OnProductInfoUpdated;
        public event Action<string> OnProductInfoUpdateFailed;
        public event Action<bool> OnEnableShopChanged;

        private readonly Dictionary<string, ProductInfo> m_ProductInfoById = new();
        private readonly HashSet<string> m_PendingIapProductIds = new();
        private bool m_IsRewardedAdPending;
        private bool m_IsQueryingProductInfo;
        private bool m_HasRequestedProductInfo;
        private bool m_HasFinishedPreload;
        private bool m_LastShopEnabled = true;
        private DateTime? m_NextClaimRedDotRefreshUtc;
        private Coroutine m_ClaimRedDotInitialization;
        private SubGameManagerComponent m_ClaimProgressSource;
        private readonly HashSet<string> m_ClaimRedDotPaths = new();
        public static string GetClaimRedDotPath(ShopItemConfigSO item) => $"Main/Shop/Claims/{item.id}";

        private void OnEnable()
        {
            if (m_HasFinishedPreload) StartShopSession();
        }

        internal void StartAfterPreload()
        {
            if (m_HasFinishedPreload) return;
            m_HasFinishedPreload = true;
            if (isActiveAndEnabled) StartShopSession();
        }

        private void StartShopSession()
        {
            AdsServerConfig.Changed += OnServerConfigChanged;
            ResumeGiftPackSession();
            OnServerConfigChanged();
            m_ClaimRedDotInitialization = StartCoroutine(InitializeClaimRedDots());
        }

        private void OnServerConfigChanged()
        {
            RefreshShopState();
            if (m_Catalog != null && EnableShop && AdsManager.IsProductQueryReady)
                RefreshProductInfo();
        }

        private IEnumerator InitializeClaimRedDots()
        {
            // Preload supplies the catalog and registers the primary game's save data asynchronously.
            while (GameEntry.SaveData == null || !GameEntry.SaveData.IsInitialized ||
                GameEntry.RedDot == null || GameEntry.CustomConfig?.RewardCatalog == null ||
                m_Catalog == null || GameEntry.GameManager == null ||
                GameEntry.SubGames?.Get(GameEntry.GameManager.PrimaryGameMode) == null)
                yield return null;
            m_ClaimProgressSource = GameEntry.SubGames.Get(GameEntry.GameManager.PrimaryGameMode);
            m_ClaimProgressSource.ProgressChanged += OnClaimProgressChanged;
            RefreshClaimRedDots();
        }

        private void OnDisable()
        {
            AdsServerConfig.Changed -= OnServerConfigChanged;
            if (m_ClaimProgressSource != null) m_ClaimProgressSource.ProgressChanged -= OnClaimProgressChanged;
            m_ClaimProgressSource = null;
            if (m_ClaimRedDotInitialization != null) StopCoroutine(m_ClaimRedDotInitialization);
            m_ClaimRedDotInitialization = null;
            m_NextClaimRedDotRefreshUtc = null;
        }

        private void OnClaimProgressChanged(int level) => RefreshClaimRedDots();

        private void OnApplicationFocus(bool focused)
        {
            if (!m_HasFinishedPreload) return;
            if (focused) { ResumeGiftPackSession(); RefreshClaimRedDots(); }
            else SaveGiftPackHeartbeat();
        }
        private void OnApplicationPause(bool paused)
        {
            if (!m_HasFinishedPreload) return;
            if (!paused) { ResumeGiftPackSession(); RefreshClaimRedDots(); }
            else SaveGiftPackHeartbeat();
        }

        private void Update()
        {
            if (!m_HasFinishedPreload) return;
            UpdateGiftPackSession();
            // Only check the next expiry; do not scan products or evaluate purchase eligibility every second.
            if (m_NextClaimRedDotRefreshUtc.HasValue && DateTime.UtcNow >= m_NextClaimRedDotRefreshUtc.Value)
                RefreshClaimRedDots();
        }

        /// <summary>状态变化时刷新；运行中直接修改商品 SO 后也需调用此方法。</summary>
        public void RefreshClaimRedDots()
        {
            m_NextClaimRedDotRefreshUtc = null;
            var redDot = GameEntry.RedDot;
            if (redDot == null || GameEntry.SaveData == null || !GameEntry.SaveData.IsInitialized) return;
            var current = new HashSet<string>();
            if (m_Catalog != null)
                foreach (var item in m_Catalog.AllItems.Where(i => i != null).Distinct())
                {
                    string path = GetClaimRedDotPath(item);
                    if (item.priceType != ShopPriceType.Free)
                    {
                        // Clear legacy counts without creating nodes for paid/ad products.
                        if (redDot.GetCount(path) > 0) redDot.SetCount(path, 0);
                        continue;
                    }
                    current.Add(path);
                    redDot.SetCount(path, ValidateBeforeBuy(item) == ShopBuyResult.Success ? 1 : 0);
                    if (IsAvailable && IsItemVisible(item) && item.ValidateConfiguration(out _))
                    {
                        var claim = GetClaimState(item);
                        if (!claim.Available && claim.RemainingSeconds > 0)
                        {
                            DateTime next = DateTime.UtcNow.AddSeconds(claim.RemainingSeconds);
                            if (!m_NextClaimRedDotRefreshUtc.HasValue || next < m_NextClaimRedDotRefreshUtc.Value)
                                m_NextClaimRedDotRefreshUtc = next;
                        }
                    }
                }
            foreach (string path in m_ClaimRedDotPaths)
                if (!current.Contains(path)) redDot.SetCount(path, 0);
            m_ClaimRedDotPaths.Clear();
            m_ClaimRedDotPaths.UnionWith(current);
        }
        public ShopCatalogSO Catalog
        {
            get => m_Catalog;
            set
            {
                m_Catalog = value;
                if (m_HasFinishedPreload) OnServerConfigChanged();
            }
        }
        public bool EnableShop
        {
            get => m_enableShop && AdsServerConfig.Common.EnableShop;
            set
            {
                if (m_enableShop == value)
                    return;

                m_enableShop = value;
                RefreshShopState();
            }
        }

        private void RefreshShopState()
        {
            RefreshClaimRedDots();
            bool enabled = EnableShop;
            if (enabled == m_LastShopEnabled) return;

            m_LastShopEnabled = enabled;
            OnEnableShopChanged?.Invoke(enabled);
        }

        // Preserve HexaAway's level-based unlock rule.
        public bool IsUnlocked => GameEntry.SubGames?.Get(AdsServerConfig.PrimaryGameMode)?.DisplayLevel is int level &&
            level >= AdsServerConfig.Common.ShopUnlockLevel;
        public bool IsAvailable => EnableShop && IsUnlocked;


        public IReadOnlyList<ShopItemConfigSO> GetVisibleItems() => GetVisible(m_Catalog?.AllItems);
        public IReadOnlyList<ShopItemConfigSO> GetVisibleBundleItems() => GetVisible(m_Catalog?.bundles);
        public IReadOnlyList<ShopItemConfigSO> GetVisibleSingleItems() => GetVisible(m_Catalog?.singles);
        private IReadOnlyList<ShopItemConfigSO> GetVisible(IEnumerable<ShopItemConfigSO> items) =>
            !IsAvailable || items == null ? Array.Empty<ShopItemConfigSO>() :
            items.Where(IsItemVisible).Distinct().OrderBy(i => i.sortOrder).ThenBy(i => i.id).ToList();
        public ShopItemConfigSO GetItem(int id) => m_Catalog?.AllItems.FirstOrDefault(i => i != null && i.id == id);
        public ShopBuyResult TryBuy(int itemId) => TryBuy(GetItem(itemId));

        private sealed class Delivery
        {
            public ShopItemConfigSO item;
            public string grantId;
            public string productId;
            public string recordKey;
            public bool noAds;
            public bool once;
            public bool rewardedAd;
            public RewardDefinitionSO currency;
            public IShopCurrencyPayment currencyPayment;
            public int cost;
            public int claimSequence;
            public IReadOnlyList<QuantityReward> rewards;
        }
        private readonly Dictionary<string, Delivery> m_Undelivered = new();
        private readonly Dictionary<int, Delivery> m_UndeliveredAds = new();

        public ShopBuyResult TryBuy(ShopItemConfigSO item)
        {
            // A completed video has already paid for this snapshot; retry delivery without another ad.
            if (item != null && m_UndeliveredAds.TryGetValue(item.id, out var paidAd))
                return FinishDelivery(paidAd);
            var result = ValidateBeforeBuy(item);
            if (result != ShopBuyResult.Success)
            {
                OnBuyFinished?.Invoke(item, result, string.Empty);
                return result;
            }
            TryPrepareRewards(item, out var rewards, out _);
            var claim = GetClaimState(item);
            var delivery = new Delivery {
                item = item, grantId = item.purchaseLimit == ShopPurchaseLimit.Once
                    ? "Shop.Once." + item.GetPurchaseRecordKey() : claim.GrantId ?? Guid.NewGuid().ToString("N"), productId = item.GetProductId(),
                recordKey = item.GetPurchaseRecordKey(), once = item.purchaseLimit == ShopPurchaseLimit.Once,
                noAds = item.HasReward(ShopRewardTarget.NoAds), rewards = rewards,
                rewardedAd = item.priceType == ShopPriceType.AD,
                currency = item.priceType == ShopPriceType.Currency ? item.paymentCurrency : null,
                currencyPayment = item.priceType == ShopPriceType.Currency ? GetCurrencyPayment(item.paymentCurrency) : null,
                cost = item.priceType == ShopPriceType.Currency ? (int)item.price : 0,
                claimSequence = claim.Sequence
            };
            if (item.priceType == ShopPriceType.IAP) return StartIapPurchase(delivery);
            if (item.priceType == ShopPriceType.AD)
                return StartAdPurchase(delivery, (success, failure) => AdsManager.ShowRewardedAd(success, failure));
            return FinishDelivery(delivery);
        }

        public ShopBuyResult ValidateBeforeBuy(ShopItemConfigSO item)
        {
            if (item == null || !item.ValidateConfiguration(out _)) return ShopBuyResult.InvalidItem;
            if (item.rewards.Any(reward => reward.target != ShopRewardTarget.NoAds &&
                (GameEntry.CustomConfig?.RewardCatalog == null || !GameEntry.CustomConfig.RewardCatalog.Contains(reward.ResolveDefinition()))))
                return ShopBuyResult.InvalidItem;
            if (!CanShowGiftPack(item)) return ShopBuyResult.NotVisible;
            if (m_Catalog == null || !m_Catalog.AllItems.Contains(item) ||
                m_Catalog.AllItems.Count(i => i != null && i.id == item.id) != 1 ||
                (item.claimPolicy != ShopClaimPolicy.None && m_Catalog.AllItems.Count(i => i != null && i.claimPolicy != ShopClaimPolicy.None && i.GetClaimRecordKey() == item.GetClaimRecordKey()) != 1) ||
                (item.priceType == ShopPriceType.IAP && m_Catalog.AllItems.Count(i => i != null && i.priceType == ShopPriceType.IAP && i.GetProductId() == item.GetProductId()) != 1))
                return ShopBuyResult.InvalidItem;
            if (item.priceType == ShopPriceType.AD && m_IsRewardedAdPending) return ShopBuyResult.Pending;
            if (item.priceType == ShopPriceType.IAP && m_PendingIapProductIds.Contains(item.GetProductId())) return ShopBuyResult.Pending;
            if (item.priceType == ShopPriceType.IAP && m_Undelivered.ContainsKey(item.GetProductId())) return ShopBuyResult.RewardDeliveryFailed;
            if (!GetClaimState(item).Available && !m_UndeliveredAds.ContainsKey(item.id)) return ShopBuyResult.ClaimUnavailable;
            if (!TryPrepareRewards(item, out var quantities, out _)) return ShopBuyResult.InvalidItem;
            if (item.priceType != ShopPriceType.Currency)
                return RewardQuantityUtility.ValidateBatch(quantities, out _) ? ShopBuyResult.Success : ShopBuyResult.InvalidItem;
            if (GameEntry.CustomConfig?.RewardCatalog == null || !GameEntry.CustomConfig.RewardCatalog.Contains(item.paymentCurrency))
                return ShopBuyResult.InvalidItem;
            var payment = GetCurrencyPayment(item.paymentCurrency);
            if (payment != null) return payment.Validate(item.paymentCurrency, (int)item.price, quantities);
            if (!IsCommonMoney(item.paymentCurrency)) return ShopBuyResult.PaymentUnavailable;
            if (GameEntry.SaveData.Money < item.price) return ShopBuyResult.NotEnoughCurrency;
            return RewardQuantityUtility.ValidateBatch(quantities, out _, (int)item.price) ? ShopBuyResult.Success : ShopBuyResult.InvalidItem;
        }

        private IShopCurrencyPayment GetCurrencyPayment(RewardDefinitionSO currency) =>
            m_CurrencyPayment is IShopCurrencyPayment payment && currency != null && payment.Supports(currency) ? payment : null;
        private static bool IsCommonMoney(RewardDefinitionSO currency) =>
            currency != null && currency.Scope == "common" && currency.ResourceKey == "currency.money";

        public ShopClaimState GetClaimState(ShopItemConfigSO item)
        {
            if (item == null || GameEntry.SaveData == null) return new ShopClaimState(false, 0, null);
            var store = GameEntry.SaveData.Store;
            var now = DateTimeOffset.Now;
            int legacyCount = 0;
            // Retain the shipped daily counts when the two claim cards move into Catalog.
            string key = item.GetClaimRecordKey();
            if ((key == "ShopFreeClaimCount" || key == "ShopVideoClaimCount") &&
                store.GetEventData("ShopDailyClaimDate", 0) == now.Year * 10000 + now.Month * 100 + now.Day)
                legacyCount = store.GetEventData(key, 0);
            return ShopClaimSchedule.Evaluate(item, now, store.GetQuantityReceiptTime,
                store.GetEventData(ShopClaimSchedule.CursorKey(item), 0), legacyCount);
        }

        private static bool TryPrepareRewards(ShopItemConfigSO item, out IReadOnlyList<QuantityReward> rewards, out string reason)
        {
            var result = new List<QuantityReward>();
            foreach (var reward in item.rewards)
            {
                if (reward.target == ShopRewardTarget.NoAds) continue;
                if (!RewardQuantityUtility.TryResolve(reward.ToEntry(), 1, out var quantity, out reason))
                { rewards = null; return false; }
                result.Add(quantity);
            }
            rewards = result.AsReadOnly();
            reason = null;
            if (GameEntry.SaveData == null) { reason = "Save data is unavailable."; return false; }
            return true;
        }

        public void RefreshProductInfo(bool force = false)
        {
            if (m_IsQueryingProductInfo || (!force && m_HasRequestedProductInfo))
                return;

            m_HasRequestedProductInfo = true;
            m_IsQueryingProductInfo = true;

            AdsManager.GetAllProducedInfo(productInfos =>
            {
                m_ProductInfoById.Clear();
                if (productInfos != null)
                {
                    for (int i = 0; i < productInfos.Count; i++)
                    {
                        ProductInfo productInfo = productInfos[i];
                        if (productInfo == null || string.IsNullOrWhiteSpace(productInfo.pid))
                            continue;

                        m_ProductInfoById[productInfo.pid] = productInfo;
                    }
                }

                m_IsQueryingProductInfo = false;
                OnProductInfoUpdated?.Invoke();
            }, msg =>
            {
                m_HasRequestedProductInfo = false;
                m_IsQueryingProductInfo = false;
               // Log.Warning("[ShopComponent] Query product info failed: {0}", msg);
                OnProductInfoUpdateFailed?.Invoke(msg);
                OnProductInfoUpdated?.Invoke();
            });
        }

        public string GetPriceText(ShopItemConfigSO item)
        {
            if (item == null)
                return string.Empty;

            switch (item.priceType)
            {
                case ShopPriceType.Free:
                    return "Free";
                case ShopPriceType.Currency:
                    return item.price.ToString();
                case ShopPriceType.AD:
                    return "Ad";
                case ShopPriceType.IAP:
                    if (string.IsNullOrWhiteSpace(item.GetProductId()))
                        return GameEntry.Localization != null ? GameEntry.Localization.GetString("Shop.Buy") : "BUY";
                    return GetStorePriceText(item.GetProductId()) ?? item.GetFallbackPriceText();
                default:
                    return item.price.ToString();
            }
        }

        internal string GetProductPriceText(ShopProductConfigSO product)
        {
            return product == null ? string.Empty : GetStorePriceText(product.productId) ?? product.GetFallbackPriceText();
        }

        private string GetStorePriceText(string productId)
        {
            return !string.IsNullOrWhiteSpace(productId) &&
                m_ProductInfoById.TryGetValue(productId, out ProductInfo productInfo) &&
                !string.IsNullOrWhiteSpace(productInfo.formattedPrice) ? productInfo.formattedPrice : null;
        }

        private bool IsItemVisible(ShopItemConfigSO item)
        {
            if (item == null || !item.visible) return false;
            if (m_Catalog?.welcomePack?.item == item && WelcomePackRemainingSeconds <= 0) return false;
            if (item.purchaseLimit == ShopPurchaseLimit.Once && GameEntry.SaveData != null &&
                (GameEntry.SaveData.GetEventData(item.GetPurchaseRecordKey()) ||
                 GameEntry.SaveData.Store.TryGetQuantityReceipt("Shop.Once." + item.GetPurchaseRecordKey(), out _))) return false;
            return !(item.hideWhenOwned && item.HasReward(ShopRewardTarget.NoAds) && GameEntry.SaveData?.IsNoAds == true);
        }

        private ShopBuyResult StartIapPurchase(Delivery delivery)
        {
            m_PendingIapProductIds.Add(delivery.productId);
            bool completed = false;
            AdsManager.PurchaseProduct(delivery.productId, delivery.item.GetProductName(), () =>
            {
                if (completed) return;
                completed = true;
                m_PendingIapProductIds.Remove(delivery.productId);
                m_Undelivered[delivery.productId] = delivery;
                FinishDelivery(delivery);
            }, message =>
            {
                if (completed) return;
                completed = true;
                m_PendingIapProductIds.Remove(delivery.productId);
                OnBuyFinished?.Invoke(delivery.item, ShopBuyResult.PaymentUnavailable, message);
            });
            return ShopBuyResult.Pending;
        }

        private ShopBuyResult StartAdPurchase(Delivery delivery, Action<Action, Action<string>> playVideo)
        {
            m_IsRewardedAdPending = true;
            RefreshClaimRedDots();
            bool completed = false;
            ShopBuyResult result = ShopBuyResult.Pending;
            void Fail(string message)
            {
                if (this == null || completed) return;
                completed = true;
                m_IsRewardedAdPending = false;
                result = ShopBuyResult.PaymentUnavailable;
                RefreshClaimRedDots();
                OnBuyFinished?.Invoke(delivery.item, result, message);
            }
            try
            {
                playVideo(() =>
                {
                    if (this == null || completed) return;
                    completed = true;
                    m_IsRewardedAdPending = false;
                    // A video crossing midnight consumes a claim on its completion date.
                    if (delivery.item.claimPolicy == ShopClaimPolicy.Daily)
                        delivery.grantId = GetClaimState(delivery.item).GrantId;
                    m_UndeliveredAds[delivery.item.id] = delivery;
                    result = FinishDelivery(delivery);
                }, Fail);
            }
            catch (Exception error)
            {
                // SDK startup failures must release the pending state. Do not turn a completed
                // reward into a payment failure if a result subscriber throws afterwards.
                if (completed) throw;
                Fail(error.Message);
            }
            // Editor/GM callbacks may complete synchronously.
            return result;
        }

        /// <summary>本次会话支付成功但发奖失败时重试入账，不再次发起支付。</summary>
        public ShopBuyResult RetryRewardDelivery(string productId) =>
            productId != null && m_Undelivered.TryGetValue(productId, out var delivery)
                ? FinishDelivery(delivery) : ShopBuyResult.InvalidItem;

        private ShopBuyResult FinishDelivery(Delivery delivery)
        {
            string reason = null;
            bool success;
            try
            {
                success = delivery.currencyPayment != null
                    ? delivery.currencyPayment.TryPayAndGrant(delivery.currency, delivery.cost, delivery.rewards, delivery.grantId, out reason)
                    : RewardQuantityUtility.TryGrantBatch(delivery.rewards, delivery.grantId, out reason, delivery.cost);
            }
            catch (Exception error) { success = false; reason = error.Message; }
            if (success)
            {
                if (delivery.noAds) AdsManager.GrantRemoveAds();
                if (delivery.once) GameEntry.SaveData.SetEventData(delivery.recordKey);
                if (delivery.claimSequence > 0)
                    GameEntry.SaveData.SetEventData(ShopClaimSchedule.CursorKey(delivery.item), delivery.claimSequence);
                if (delivery.rewardedAd) m_UndeliveredAds.Remove(delivery.item.id);
                else if (delivery.productId != null) m_Undelivered.Remove(delivery.productId);
            }
            var result = success ? ShopBuyResult.Success : ShopBuyResult.RewardDeliveryFailed;
            RefreshClaimRedDots();
            OnBuyFinished?.Invoke(delivery.item, result, reason ?? string.Empty);
            return result;
        }

    }
}
