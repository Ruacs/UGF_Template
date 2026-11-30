using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Serialization;
using UnityGameFramework.Runtime;

namespace Lokas
{
    public class ShopItemView : MonoBehaviour
    {
        [Header("基础引用")]
        [Tooltip("可选的商品主图。不需要主图的礼包布局可留空。")]
        [SerializeField] private Image m_Icon;
        [Tooltip("商品名称 / 文案，或单数量商品的奖励数量。")]
        [SerializeField] private TMP_Text m_TmpContent;
        [Tooltip("购买按钮；绑定商品购买回调并根据可购买状态更新交互。")]
        [SerializeField] private TMP_Text m_TmpDescription;
        [SerializeField] private Button m_BtnBuy;
        [Tooltip("购买按钮文字；显示平台价格、配置的回退价格或支付方式文案。")]
        [SerializeField] private TMP_Text m_TmpPrice;
        [Tooltip("可选的支付货币图标；Currency 商品使用支付货币定义的图标。")]
        [SerializeField] private Image m_PaymentIcon;

        [Header("领取状态（可选）")]
        [Tooltip("可领取时的按钮内容，例如 Claim 或广告图标 + Get；静态文案使用 UIStringKey。")]
        [SerializeField] private GameObject m_AvailableRoot;
        [Tooltip("领取次数用尽或冷却期间显示的按钮内容。")]
        [SerializeField] private GameObject m_CountdownRoot;
        [SerializeField] private TMP_Text m_CountdownText;
        [Tooltip("可选红点订阅组件；运行时自动绑定 Shop/Claims/{商品ID}，由商店服务更新状态。")]
        [SerializeField] private RedDotBinder m_ClaimRedDot;

        [Header("奖励展示")]
        [Tooltip("奖励区根节点。独立商品不需要奖励区时可不绑定。")]
        [SerializeField] private GameObject m_RewardBox;
        [Tooltip("动态奖励槽的父节点；排列、间距等直接在预制体的 LayoutGroup 中制作。")]
        [SerializeField, FormerlySerializedAs("m_PropBox")] private RectTransform m_RewardContent;
        [Tooltip("奖励槽预制体。尺寸由它自己的 RectTransform / LayoutElement 定义，脚本不覆盖尺寸。")]
        [SerializeField, FormerlySerializedAs("m_PropItemPrefab")] private GameObject m_RewardItemPrefab;
        [Tooltip("可选分隔图像模板；尺寸和外观直接在预制体中制作。")]
        [SerializeField, FormerlySerializedAs("m_AddTemplate")] private Image m_RewardSeparatorPrefab;
        [Tooltip("可选奖励分组，按顺序匹配。剩余奖励组放最后；为空时沿用旧单容器模式。")]
        [SerializeField] private List<ShopRewardGroupView> m_RewardGroups = new();

        [Header("显示事件")]
        [Tooltip("可选的商品显示规则：按配置匹配条件调用事件；不用于设置卡片布局。")]
        [SerializeField] private List<ShopItemViewEventRule> m_ViewEventRules = new();

        [Header("商品内容")]
        [Tooltip("单数量商品：标题显示该奖励的数量；关闭时显示商品名称或配置文案。布局由预制体制作。")]
        [SerializeField] private bool m_SingleQuantity;
        [Tooltip("可选的数量单位图标，使用单数量奖励定义的图标；不需要时留空。")]
        [SerializeField] private Image m_UnitIcon;
        [Tooltip("可选的限购说明。仅一次购买的商品显示此节点。")]
        [SerializeField] private TMP_Text m_LimitText;
        [Header("促销标签（独立背景根节点＋文本）")]
        [Tooltip("热门 / 超值推荐标签，由商品 badge 控制。")]
        [SerializeField] private ShopLabelBinding m_RecommendationLabel = new();
        [Tooltip("折扣标签，由商品 discountPercent 控制。")]
        [SerializeField] private ShopLabelBinding m_DiscountLabel = new();
        [Tooltip("额外赠送标签，由商品 showBonus / bonusPercent 控制。")]
        [SerializeField] private ShopLabelBinding m_BonusLabel = new();
        private ShopItemConfigSO m_Config;
        private Action<ShopItemConfigSO> m_OnBuy;
        private readonly List<GameObject> m_GeneratedRewardObjects = new();
        private bool m_IsBuyClickBound;
        private string m_RewardGroupWarning;

        public ShopItemConfigSO Config => m_Config;

        private void Awake()
        {
            BindReferences();
        }

        private void OnDestroy()
        {
            ClearGeneratedRewardObjects();
        }

        public void SetData(ShopItemConfigSO config, Action<ShopItemConfigSO> onBuy)
        {
            BindReferences();

            m_Config = config;
            m_OnBuy = onBuy;

            ApplyContent(config);
            if (m_ClaimRedDot != null)
                m_ClaimRedDot.Path = config != null && config.priceType == ShopPriceType.Free
                    ? ShopComponent.GetClaimRedDotPath(config) : string.Empty;
            if (m_PaymentIcon != null)
            {
                m_PaymentIcon.sprite = config?.priceType == ShopPriceType.Currency ? config.paymentCurrency?.GetIcon(RewardGrantMode.AddQuantity) : null;
                m_PaymentIcon.enabled = m_PaymentIcon.sprite != null;
            }
            RefreshState();

            if (m_BtnBuy != null)
            {
                if (!m_IsBuyClickBound)
                {
                    m_BtnBuy.onClick.AddListener(HandleBuyClick);
                    m_IsBuyClickBound = true;
                }
            }
        }


        public void DOScaleX(float from, float to, float delay = 0f)
        {
            transform.DOKill();
            transform.DOScaleX(to, 0.5f).From(from).SetDelay(delay).SetEase(Ease.OutBack);
        }

        public void RefreshState()
        {
            if (m_Config == null || GameEntry.Shop == null)
                return;

            var result = GameEntry.Shop.ValidateBeforeBuy(m_Config);
            var claim = GameEntry.Shop.GetClaimState(m_Config);
            ApplyPurchaseState(result, claim);
        }

        private void ApplyPurchaseState(ShopBuyResult result, ShopClaimState claim)
        {
            if (m_AvailableRoot != null) m_AvailableRoot.SetActive(claim.Available);
            if (m_CountdownRoot != null) m_CountdownRoot.SetActive(!claim.Available);
            if (m_CountdownText != null)
                m_CountdownText.text = claim.Available ? string.Empty : ShopClaimSchedule.FormatCountdown(claim.RemainingSeconds);
            // 保留领取卡片冷却时点击显示“时间未到”的行为；支付过程中禁用按钮。
            if (m_BtnBuy != null)
                m_BtnBuy.interactable = result == ShopBuyResult.Success ||
                    (result == ShopBuyResult.ClaimUnavailable && m_CountdownRoot != null);
        }

        public void RefreshView()
        {
            ApplyContent(m_Config);
        }

        public void InitLocalization()
        {
            UnityGameFramework.Runtime.UIStringKey[] texts = GetComponentsInChildren<UnityGameFramework.Runtime.UIStringKey>(true);
            for (int i = 0; i < texts.Length; i++)
            {
                UnityGameFramework.Runtime.UIStringKey textKey = texts[i];
                if (textKey.TryGetComponent(out Text textCom))
                {
                    textCom.text = GameEntry.Localization.GetString(textKey.Key);
                }
                else if (textKey.TryGetComponent(out TMP_Text tmpTextCom))
                {
                    tmpTextCom.text = GameEntry.Localization.GetString(textKey.Key);
                }
            }

            UILocalizedImageKey[] images = GetComponentsInChildren<UILocalizedImageKey>(true);
            for (int i = 0; i < images.Length; i++)
            {
                images[i].ApplyLocalization();
            }

            RefreshView();
            // Catalog cards are created after the parent form's initial font pass.
            if (UGuiForm.TMP_MainFont != null)
                foreach (var text in GetComponentsInChildren<TMP_Text>(true)) text.font = UGuiForm.TMP_MainFont;
        }

        private void ApplyContent(ShopItemConfigSO config)
        {
            if (config == null)
            {
                m_RecommendationLabel?.Refresh(false, string.Empty);
                m_DiscountLabel?.Refresh(false, string.Empty);
                m_BonusLabel?.Refresh(false, string.Empty);
                ClearGeneratedRewardObjects();
                if (m_RewardGroups != null)
                    foreach (var group in m_RewardGroups) if (group != null) group.Bind(null);
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(config.visible);

            if (m_Icon != null)
            {
                m_Icon.sprite = config.GetIcon();
                m_Icon.enabled = config.GetIcon() != null;
            }

            ShopRewardData single = m_SingleQuantity && config.rewards != null && config.rewards.Count == 1
                && config.rewards[0]?.target == ShopRewardTarget.Quantity ? config.rewards[0] : null;
            if (m_TmpContent != null)
                m_TmpContent.text = single != null ? single.count.ToString("N0") : GetLocalizedText(config.contentLocalizationKey,
                    !string.IsNullOrWhiteSpace(config.contentText) ? config.contentText :
                    !string.IsNullOrWhiteSpace(config.displayName) ? config.displayName : config.GetProductName());
            if (m_UnitIcon != null)
            {
                m_UnitIcon.sprite = single?.ResolveIcon();
                m_UnitIcon.enabled = m_UnitIcon.sprite != null;
            }

            if(m_TmpDescription != null)
            {
                m_TmpDescription.text = GetLocalizedText(config.descriptionLocalizationKey,  string.Empty);
            }

            if (m_LimitText != null)
            {
                m_LimitText.gameObject.SetActive(config.purchaseLimit == ShopPurchaseLimit.Once);
                m_LimitText.text = GetLocalizedText("Shop.LimitOnce", "Limit Once");
            }
            m_RecommendationLabel?.Refresh(config.badge != ShopBadge.None,
                GetLocalizedText(config.badge == ShopBadge.MostPopular ? "Shop.MostPopular" : "Shop.BestValue", config.badge.ToString()));
            m_DiscountLabel?.Refresh(config.discountPercent > 0, GameEntry.Localization != null
                ? GameEntry.Localization.GetString("Shop.Discount", config.discountPercent) : $"{config.discountPercent}% OFF");
            m_BonusLabel?.Refresh(config.showBonus, GameEntry.Localization != null
                ? GameEntry.Localization.GetString("Shop.Bonus", config.bonusPercent) : $"{config.bonusPercent}% Bonus");

            if (m_TmpPrice != null)
                m_TmpPrice.text = GetPriceText(config);

            ApplyRewards(config);
            ApplyViewEventRules(config);
            RefreshState();
        }

        private void ApplyViewEventRules(ShopItemConfigSO config)
        {
            if (m_ViewEventRules == null)
                return;

            for (int i = 0; i < m_ViewEventRules.Count; i++)
            {
                ShopItemViewEventRule rule = m_ViewEventRules[i];
                if (rule == null)
                    continue;

                if (rule.IsMatch(config))
                    rule.onMatched?.Invoke();
                else
                    rule.onUnmatched?.Invoke();
            }
        }

        private void ApplyRewards(ShopItemConfigSO config)
        {
            ClearGeneratedRewardObjects();
            if (m_RewardSeparatorPrefab != null) m_RewardSeparatorPrefab.gameObject.SetActive(false);
            if (m_RewardBox == null) return;
            var rewards = config.rewards != null
                ? config.rewards.FindAll(r => r != null)
                : new List<ShopRewardData>();
            if (m_RewardGroups != null && m_RewardGroups.Count > 0)
            {
                ApplyGroupedRewards(rewards);
                return;
            }
            bool visible = rewards.Count > 0 && m_RewardContent != null && m_RewardItemPrefab != null;
            m_RewardBox.SetActive(visible);
            if (!visible) return;
            for (int i = 0; i < rewards.Count; i++)
            {
                var slot = Instantiate(m_RewardItemPrefab, m_RewardContent);
                slot.name = $"RewardItem_{i + 1}";
                slot.SetActive(true);
                ShopRewardPresentation.Bind(slot.GetComponent<RewardItemView>(), rewards[i]);
                m_GeneratedRewardObjects.Add(slot);
                if (i < rewards.Count - 1 && m_RewardSeparatorPrefab != null)
                {
                    var separator = Instantiate(m_RewardSeparatorPrefab, m_RewardContent);
                    separator.name = $"RewardSeparator_{i + 1}";
                    separator.gameObject.SetActive(true);
                    m_GeneratedRewardObjects.Add(separator.gameObject);
                }
            }
            if (m_RewardBox.transform is RectTransform rect) LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        private void ApplyGroupedRewards(List<ShopRewardData> rewards)
        {
            var assigned = new bool[rewards.Count];
            var seen = new HashSet<ShopRewardGroupView>();
            var warnings = new List<string>();
            int shown = 0;
            for (int g = 0; g < m_RewardGroups.Count; g++)
            {
                var group = m_RewardGroups[g];
                if (group == null) { warnings.Add($"分组 {g} 引用为空"); continue; }
                if (!seen.Add(group)) { warnings.Add($"重复引用分组 {group.name}"); continue; }
                var items = new List<ShopRewardData>();
                if (!group.IsConfigured) warnings.Add($"分组 {group.name} 缺少容器或模板");
                else
                {
                    if (group.IsFallback && g != m_RewardGroups.Count - 1)
                        warnings.Add($"剩余奖励组 {group.name} 应放在最后");
                    for (int i = 0; i < rewards.Count; i++)
                    {
                        if (!group.Matches(rewards[i])) continue;
                        if (assigned[i])
                        {
                            if (!group.IsFallback) warnings.Add($"奖励 {i + 1} 重复匹配 {group.name}");
                            continue;
                        }
                        assigned[i] = true;
                        items.Add(rewards[i]);
                    }
                }
                group.Bind(items);
                shown += items.Count;
            }
            for (int i = 0; i < assigned.Length; i++)
                if (!assigned[i]) warnings.Add($"奖励 {i + 1} 未分配到任何组");
            string warning = string.Join("；", warnings);
            if (warning != m_RewardGroupWarning)
            {
                m_RewardGroupWarning = warning;
                if (warning.Length > 0) Debug.LogWarning($"[Shop] {name}: {warning}", this);
            }
            m_RewardBox.SetActive(shown > 0);
            if (m_RewardBox.transform is RectTransform rect) LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        }

        private void ClearGeneratedRewardObjects()
        {
            for (int i = 0; i < m_GeneratedRewardObjects.Count; i++)
            {
                if (m_GeneratedRewardObjects[i] != null)
                {
                    m_GeneratedRewardObjects[i].SetActive(false);
                    Destroy(m_GeneratedRewardObjects[i]);
                }
            }

            m_GeneratedRewardObjects.Clear();
        }

        private static string GetPriceText(ShopItemConfigSO config)
        {
            if (GameEntry.Shop != null)
                return GameEntry.Shop.GetPriceText(config);

            return config.GetFallbackPriceText();
        }

        private static string GetLocalizedText(string localizationKey, string fallback)
        {
            if (!string.IsNullOrWhiteSpace(localizationKey) && GameEntry.Localization != null && GameEntry.Localization.HasRawString(localizationKey))
                return GameEntry.Localization.GetString(localizationKey);

            return fallback;
        }

        private void HandleBuyClick()
        {
            if (m_Config == null || (m_BtnBuy != null && !m_BtnBuy.interactable)) return;
            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.UI_Click);
             Log.Info($"[ShopItemView] Buy button clicked: {m_Config.name}");
            m_OnBuy?.Invoke(m_Config);
            RefreshState();

        }


        public void OnRemoveAdsTipsClick()
        {
            GameEntry.Sound.PlayUISound(SoundId.UI_Click);
        }

        private void BindReferences()
        {
            m_TmpContent ??= transform.Find("tmp_Content")?.GetComponent<TMP_Text>() ?? transform.Find("Visual/tmp_Content")?.GetComponent<TMP_Text>();
            Transform buy = m_BtnBuy != null ? m_BtnBuy.transform : transform.Find("btn_Buy") ?? transform.Find("Visual/btn_Buy");
            if (buy != null)
            {
                m_BtnBuy ??= buy.GetComponent<Button>();
                m_TmpPrice ??= buy.Find("tmp_price")?.GetComponent<TMP_Text>();
            }
        }
    }
}
