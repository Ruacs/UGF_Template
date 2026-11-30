using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
namespace Lokas
{
    public partial class ShopUIPanel
    {
        [SerializeField] private CurrencyBase[] m_Currencies;
        [SerializeField] private RectTransform m_BundleContainer;
        [Tooltip("礼包卡片类型到预制体的映射；独立商品使用下面的分区展示配置。")]
        [SerializeField] private List<ShopItemPrefabEntry> m_ItemPrefabs = new();
        [Tooltip("按 Catalog 的 Section Id 配置分区布局及共用商品卡片；不依赖 Grid 布局。")]
        [SerializeField] private List<ShopSectionPrefabEntry> m_SectionPrefabs = new();
        [Tooltip("动态分区的父节点；布局和卡片使用本面板的分区展示配置。")]
        [SerializeField] private RectTransform m_SingleContainer;
        private readonly Dictionary<ShopSectionConfig, ShopSectionView> m_Sections = new();
        private ShopCatalogSO m_RenderedCatalog;
        private readonly Dictionary<ShopItemConfigSO, ShopItemView> m_Views = new();
        private readonly Dictionary<ShopItemConfigSO, ShopItemView> m_ViewPrefabs = new();

        private ShopComponent m_Shop;
        private float m_ContentWidth = -1f;
        private readonly HashSet<int> m_PendingItems = new();


        private void OnValidate()
        {
            ShopItemPrefabEntry.Validate(m_ItemPrefabs, this);
            ShopSectionPrefabEntry.Validate(m_SectionPrefabs, this);
        }
        private void OpenShopOffers()
        {
            m_ContentWidth = -1f;
            m_Shop = GameEntry.Shop;
            if (m_Shop != null)
            {
                m_Shop.OnBuyFinished += OnBuyFinished;
                m_Shop.OnProductInfoUpdated += RefreshOffers;
                m_Shop.OnEnableShopChanged += OnEnableShopChanged;
            }
            RefreshOffers();
            m_Shop?.RefreshProductInfo();
        }
        private void CloseShopOffers()
        {
            if (m_Shop != null)
            {
                m_Shop.OnBuyFinished -= OnBuyFinished;
                m_Shop.OnProductInfoUpdated -= RefreshOffers;
                m_Shop.OnEnableShopChanged -= OnEnableShopChanged;
            }
            m_Shop = null;
            m_PendingItems.Clear();
        }
        private void RefreshOffers()
        {
            if (m_RenderedCatalog != m_Shop?.Catalog)
            {
                foreach (var view in m_Views.Values) { view.gameObject.SetActive(false); Destroy(view.gameObject); }
                foreach (var section in m_Sections.Values) { section.gameObject.SetActive(false); Destroy(section.gameObject); }
                m_Views.Clear(); m_ViewPrefabs.Clear(); m_Sections.Clear();
                m_RenderedCatalog = m_Shop?.Catalog;
            }
            var shown = new HashSet<ShopItemConfigSO>();
            bool unconfirmed = false;
            var bundles = m_Shop?.GetVisibleBundleItems();
            int bundleCount = 0;
            if (bundles != null) foreach (var item in bundles)
            {
                if (!ShowOffer(item, m_BundleContainer, shown)) continue;
                bundleCount++;
                unconfirmed |= item.priceType == ShopPriceType.IAP && string.IsNullOrWhiteSpace(item.GetProductId());
            }
            if (m_BundleContainer != null) m_BundleContainer.gameObject.SetActive(bundleCount > 0);
            var singles = m_Shop?.GetVisibleSingleItems();
            foreach (var section in m_Sections.Values) section.gameObject.SetActive(false);
            if (m_Shop?.Catalog?.singleSections != null) foreach (var config in m_Shop.Catalog.singleSections)
            {
                if (config == null || config.items == null || config.items.Count == 0) continue;
                if (!ShopSectionPrefabEntry.TryResolve(m_SectionPrefabs, config.sectionId, out var presentation, out var reason))
                {
                    Debug.LogError($"[ShopUIPanel] {reason}", this);
                    continue;
                }
                if (!m_Sections.TryGetValue(config, out var section))
                {
                    section = Instantiate(presentation.sectionPrefab, m_SingleContainer);
                    // Authored sample cards are for layout preview; live cards come from Catalog.
                    foreach (var preview in section.CellRoot.GetComponentsInChildren<ShopItemView>(true))
                        preview.gameObject.SetActive(false);
                    m_Sections.Add(config, section);
                }
                section.transform.SetAsLastSibling();
                section.SetTitle(config);
                int count = 0;
                if (singles != null) foreach (var item in singles)
                {
                    if (!config.items.Contains(item)) continue;
                    if (!ShowOffer(item, section.CellRoot, shown, presentation.cellPrefab)) continue;
                    unconfirmed |= item.priceType == ShopPriceType.IAP && string.IsNullOrWhiteSpace(item.GetProductId());
                    count++;
                }
                section.gameObject.SetActive(count > 0);
            }
            foreach (var pair in m_Views) if (!shown.Contains(pair.Key)) pair.Value.gameObject.SetActive(false);
            if (m_Currencies != null) foreach (var currency in m_Currencies) currency?.Refresh();
        }

        private bool ShowOffer(ShopItemConfigSO item, RectTransform parent, HashSet<ShopItemConfigSO> shown, ShopItemView prefab = null)
        {
            if (item == null || parent == null || shown.Contains(item)) return false;
            if (prefab == null && !ShopItemPrefabEntry.TryResolve(m_ItemPrefabs, item.viewType, out prefab, out var reason))
            {
                Debug.LogError($"[ShopUIPanel] Item {item.id}: {reason}", this);
                return false;
            }
            shown.Add(item);
            m_Views.TryGetValue(item, out var view);
            if (view != null && m_ViewPrefabs[item] != prefab)
            {
                view.gameObject.SetActive(false);
                Destroy(view.gameObject);
                view = null;
            }
            if (view == null)
            {
                view = Instantiate(prefab, parent);
                view.name = "ShopItem_" + item.id;
                m_Views[item] = view;
                m_ViewPrefabs[item] = prefab;
            }
            view.transform.SetParent(parent, false);
            view.transform.SetAsLastSibling();
            view.gameObject.SetActive(true);
            view.SetData(item, OnBuyRequested);
            view.InitLocalization();
            return true;
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_Shop != null) RefreshOffers();
        }

        private void OnEnableShopChanged(bool enabled)
        {
            if (m_Shop == null) return;
            if (enabled) RefreshOffers();
            else Close(false);
        }

        private void RefreshShopItemStates()
        {
            foreach (var view in m_Views.Values)
                if (view != null && view.gameObject.activeSelf) view.RefreshState();
        }


        // ContentSizeFitter can finish after the form's dimension callback.
        private void UpdateShopLayout()
        {
            if (m_ScrollRect == null || Mathf.Approximately(m_ContentWidth, m_ScrollRect.content.rect.width)) return;
            m_ContentWidth = m_ScrollRect.content.rect.width;
            LayoutRebuilder.ForceRebuildLayoutImmediate(m_ScrollRect.content);
        }


        private void OnBuyRequested(ShopItemConfigSO item)
        {
            if (m_Shop == null || item == null || m_Shop.ValidateBeforeBuy(item) == ShopBuyResult.Pending || !m_PendingItems.Add(item.id)) return;
            ShopAnalytics.ReportBuyRequest(ShopAnalytics.PageShop, item);
            ShopBuyResult result = m_Shop.TryBuy(item.id);
            if (result == ShopBuyResult.Pending)
                ShopAnalytics.ReportBuyPending(ShopAnalytics.PageShop, item, result);
            RefreshOffers();
        }

        private void OnBuyFinished(ShopItemConfigSO item, ShopBuyResult result, string message)
        {
            if (item == null || result == ShopBuyResult.Pending || !m_PendingItems.Remove(item.id)) return;
            bool isClaim = item.priceType == ShopPriceType.Free || item.priceType == ShopPriceType.AD;
            if (result == ShopBuyResult.Success)
            {
                ShopAnalytics.ReportBuySuccess(ShopAnalytics.PageShop, item, result, message);
                if (isClaim || m_Shop.Catalog?.bundles?.Contains(item) == true ||
                    item.rewards.Any(reward => reward?.ResolveDefinition() is { Scope: "common", ResourceKey: "currency.money" }))
                {
                    var gold = m_Currencies?.OfType<GoldCurrency>().FirstOrDefault();
                    ShopRewardPresentation.ShowClaimRewards(item, gold?.rt_icon, autoCollect: isClaim,
                        propTarget: PropRewardTarget);
                }
            }
            else
                ShopAnalytics.ReportBuyFail(ShopAnalytics.PageShop, item, result, message);
            ShopBuyResultToast.Show(result, message, isClaim);
            RefreshOffers();
        }

    }
}
