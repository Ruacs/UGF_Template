using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>礼包展示和交互；资格、支付、实际发奖均由 ShopComponent 负责。</summary>
    public sealed class GiftPackUIPanel : UGuiForm
    {
        [SerializeField] private int m_ItemId;
        [SerializeField] private bool m_HeroIsNoAds;
        [SerializeField] private Button m_Close;
        [SerializeField] private Button m_Buy;
        [SerializeField] private TMP_Text m_Title;
        [SerializeField] private TMP_Text m_Price;
        [SerializeField] private TMP_Text m_HeroCount;
        [SerializeField] private TMP_Text m_Description;
        [SerializeField] private CountdownView m_CountdownView;
        [SerializeField] private GameObject m_CountdownRoot;
        [SerializeField] private GameObject m_Unconfigured;
        [SerializeField] private RectTransform m_RewardRoot;
        [SerializeField] private RectTransform m_FitRoot;
        [SerializeField] private RewardItemView m_RewardPrefab;
        [SerializeField] private ShopLabelBinding m_Discount = new();
        [SerializeField] private ShopLabelBinding m_Recommendation = new();
        [SerializeField] private RectTransform[] m_Decorations;
        private readonly List<RewardItemView> m_Rewards = new();
        private readonly List<Tween> m_DecorTweens = new();
        private ShopComponent m_Shop;
        private ShopItemConfigSO m_Item;
        private bool m_RequestPending;
        private float m_RefreshAt;

        public static string GetTitle(ShopItemConfigSO item) => item == null ? string.Empty :
            !string.IsNullOrWhiteSpace(item.contentLocalizationKey) && GameEntry.Localization != null &&
            GameEntry.Localization.HasRawString(item.contentLocalizationKey)
                ? GameEntry.Localization.GetString(item.contentLocalizationKey)
                : !string.IsNullOrWhiteSpace(item.contentText) ? item.contentText : item.displayName;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_Close.AddSafeClickWithSound(() => Close(), SoundId.UI_Close);
            m_Buy.AddSafeClickWithSound(Buy);
        }

        protected override Tween OnOpenUIAnimation()
        {
            // The default close fades the form root; the authored open sequence fades ContentRoot.
            // Pooled forms retain the root's closing alpha until explicitly restored.
            GetComponent<CanvasGroup>().alpha = 1f;
            return base.OnOpenUIAnimation();
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            m_RequestPending = false;
            m_Shop = GameEntry.Shop;
            m_Item = m_Shop?.GetItem(m_ItemId);
            if (m_Item == null) { Debug.LogError($"Gift pack item {m_ItemId} is not registered.", this); Close(false); return; }
            m_Shop.OnBuyFinished += BuyFinished;
            m_Shop.OnProductInfoUpdated += RefreshContent;
            if (m_Shop.Catalog.welcomePack?.item == m_Item)
                m_CountdownView.Bind(() => m_Shop.WelcomePackRemainingSeconds);
            // Restore the current locale's fonts and text when a pooled detail page is reopened.
            InitLocalization();
            FitToScreen();
            StartDecorations();
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_Item != null) RefreshContent();
        }

        private void RefreshContent()
        {
            m_Title.text = GetTitle(m_Item);
            m_Price.text = string.IsNullOrWhiteSpace(m_Item.GetProductId()) ? m_Item.GetFallbackPriceText() : m_Shop.GetPriceText(m_Item);
            m_Description.text = !string.IsNullOrWhiteSpace(m_Item.descriptionLocalizationKey)
                ? GameEntry.Localization.GetString(m_Item.descriptionLocalizationKey) : string.Empty;
            m_Unconfigured.SetActive(!m_Item.ValidateConfiguration(out _));
            m_Discount.Refresh(m_Item.discountPercent > 0, m_Item.discountPercent > 0
                ? GameEntry.Localization.GetString("Shop.Discount", m_Item.discountPercent) : string.Empty);
            m_Recommendation.Refresh(m_Item.badge != ShopBadge.None, m_Item.badge == ShopBadge.None ? string.Empty :
                GameEntry.Localization.GetString(m_Item.badge == ShopBadge.MostPopular ? "Shop.MostPopular" : "Shop.BestValue"));
            int index = 0;
            m_HeroCount.text = string.Empty;
            foreach (var reward in m_Item.rewards)
            {
                if (reward == null || reward.target == ShopRewardTarget.NoAds) continue;
                var definition = reward.ResolveDefinition();
                if (!m_HeroIsNoAds && definition?.Scope == "common" && definition.ResourceKey == "currency.money")
                { m_HeroCount.text = $"x{reward.count:N0}"; continue; }
                if (index == m_Rewards.Count) m_Rewards.Add(Instantiate(m_RewardPrefab, m_RewardRoot));
                m_Rewards[index].gameObject.SetActive(true);
                ShopRewardPresentation.Bind(m_Rewards[index++], reward);
            }
            for (int i = index; i < m_Rewards.Count; i++) m_Rewards[i].gameObject.SetActive(false);
            RefreshState();
        }

        private void Update()
        {
            FitToScreen();
            if (m_Shop == null || Time.unscaledTime < m_RefreshAt) return;
            m_RefreshAt = Time.unscaledTime + 0.25f;
            RefreshState();
        }
        private void FitToScreen()
        {
            if (m_FitRoot == null) return;
            var size = ((RectTransform)transform).rect.size;
            float scale = Mathf.Min(1f, size.x / 1080f, size.y / 1700f);
            m_FitRoot.localScale = Vector3.one * Mathf.Max(.1f, scale);
        }
        private void RefreshState()
        {
            m_Buy.interactable = !m_RequestPending && m_Shop.ValidateBeforeBuy(m_Item) == ShopBuyResult.Success;
            bool welcome = m_Shop.Catalog.welcomePack?.item == m_Item;
            m_CountdownRoot.SetActive(welcome);
        }

        private void Buy()
        {
            if (m_RequestPending || m_Shop.ValidateBeforeBuy(m_Item) != ShopBuyResult.Success) return;
            m_RequestPending = true;
            ShopAnalytics.ReportBuyRequest(gameObject.name, m_Item);
            var result = m_Shop.TryBuy(m_Item);
            if (result == ShopBuyResult.Pending) ShopAnalytics.ReportBuyPending(gameObject.name, m_Item, result);
            RefreshState();
        }
        private void BuyFinished(ShopItemConfigSO item, ShopBuyResult result, string message)
        {
            if (item != m_Item || !m_RequestPending || result == ShopBuyResult.Pending) return;
            m_RequestPending = false;
            if (result == ShopBuyResult.Success)
            {
                ShopAnalytics.ReportBuySuccess(gameObject.name, item, result, message);
                Close();
                ShopRewardPresentation.ShowClaimRewards(item, GameEntry.UI.GetMainPanel()?.GoldCurrency?.rt_icon);
            }
            else ShopAnalytics.ReportBuyFail(gameObject.name, item, result, message);
            ShopBuyResultToast.Show(result, message);
            RefreshState();
        }
        private void StartDecorations()
        {
            StopDecorations();
            for (int i = 0; i < m_Decorations.Length; i++)
            {
                var target = m_Decorations[i];
                float angle = i % 2 == 0 ? 4f : -4f;
                m_DecorTweens.Add(target.DOLocalRotate(new Vector3(0, 0, angle), 1.6f + i * .15f)
                    .From(new Vector3(0, 0, -angle)).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo).SetUpdate(true));
            }
        }
        private void StopDecorations()
        {
            foreach (var tween in m_DecorTweens) tween.Kill();
            m_DecorTweens.Clear();
            if (m_Decorations != null) foreach (var target in m_Decorations) target.localRotation = Quaternion.identity;
        }
        protected override void OnClose(bool isShutdown, object userData)
        {
            if (m_Shop != null) { m_Shop.OnBuyFinished -= BuyFinished; m_Shop.OnProductInfoUpdated -= RefreshContent; }
            m_CountdownView?.Clear();
            StopDecorations();
            m_Shop = null;
            m_Item = null;
            m_RequestPending = false;
            base.OnClose(isShutdown, userData);
        }
        private void OnDisable() => StopDecorations();
    }
}
