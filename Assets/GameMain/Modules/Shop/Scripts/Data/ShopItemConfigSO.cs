using System;
using System.Collections.Generic;
using UnityEngine;
namespace Lokas
{
    /// <summary>id 是本地配置标识，SKU 单独在 productConfig 中填写。</summary>
    [CreateAssetMenu(fileName = "ShopItemConfig", menuName = "Shop/Item Config")]
    public class ShopItemConfigSO : DisplayConfigSO
    {
        /// <summary>显示排序，数值越小越靠前；礼包和独立商品分别排序。</summary>
        [Header("商品展示")]
        [Tooltip("显示排序，数值越小越靠前；礼包和独立商品分别排序。")]
        public int sortOrder;
        /// <summary>是否允许在商店展示；关闭后也不能购买。开启仍受商店解锁、限购等条件影响。</summary>
        [Tooltip("是否允许在商店展示；关闭后也不能购买。开启仍受商店解锁、限购等条件影响。")]
        public bool visible = true;
        /// <summary>商品卡片类型；商店面板和轮播各自配置对应预制体，商品不直接引用 UI 资源。</summary>
        [Tooltip("商品卡片类型；在 ShopUIPanel / ShopBottomPagedView 中绑定对应预制体。None 不展示卡片。")]
        public ShopItemViewType viewType;
        /// <summary>商品标题的直接文案。contentLocalizationKey 为空时使用；单品数量卡片优先显示奖励数量。</summary>
        [Tooltip("商品标题的直接文案。contentLocalizationKey 为空时使用；单品数量卡片优先显示奖励数量。")]
        public string contentText;
        /// <summary>商品标题的本地化键，填写后优先于 contentText；单品数量卡片通常不使用标题。</summary>
        [Tooltip("商品标题的本地化键，填写后优先于 contentText；单品数量卡片通常不使用标题。")]
        public string contentLocalizationKey;

        [Tooltip("商品描述的本地化键")]
        public string descriptionLocalizationKey;
        /// <summary>供 ShopItemView 的视图事件规则匹配的标签，例如 no_ads_card；仅控制 UI 表现。</summary>
        [Tooltip("供 ShopItemView 的视图事件规则匹配的标签，例如 no_ads_card；仅控制 UI 表现。")]
        public List<string> viewTags = new();
        /// <summary>实际购买奖励。count 必须填写最终发放总数，Bonus 或折扣标记不会自动改变这里的数量。</summary>
        [Header("实际奖励")]
        [Tooltip("实际购买奖励。count 必须填写最终发放总数，Bonus 或折扣标记不会自动改变这里的数量。")]
        public List<ShopRewardData> rewards = new();
        /// <summary>支付方式。Currency 消耗指定货币；AD 成功观看后发奖。</summary>
        [Header("支付与限购")]
        [Tooltip("Free 免费；Currency 消耗指定货币；AD 观看激励视频；IAP 平台内购。")]
        public ShopPriceType priceType = ShopPriceType.IAP;
        [Tooltip("Currency 支付的货币定义，必须登记在奖励目录中且 Kind 为 Currency。")]
        public RewardDefinitionSO paymentCurrency;
        /// <summary>Currency 消耗数量，必须为非负整数。</summary>
        [Tooltip("Currency 消耗数量，必须为非负整数。")]
        [Min(0)] public float price;
        /// <summary>IAP 的平台 SKU、产品名称及回退显示价格。实际显示优先使用平台返回的 formattedPrice。</summary>
        [Tooltip("IAP 的平台 SKU、产品名称及回退显示价格。实际显示优先使用平台返回的 formattedPrice。")]
        public ShopProductConfigSO productConfig;
        /// <summary>Unlimited 可重复购买；Once 成功购买一次后隐藏，并禁止再次购买。</summary>
        [Tooltip("Unlimited 可重复购买；Once 成功购买一次后隐藏，并禁止再次购买。")]
        public ShopPurchaseLimit purchaseLimit;
        /// <summary>一次性购买的存档键；为空时按商品 id 生成。已上线商品不能随意改键，否则可能失去限购关联。</summary>
        [Tooltip("一次性购买的存档键；为空时按商品 id 生成。已上线商品不能随意改键，否则可能失去限购关联。")]
        public string purchaseRecordKey;
        [Tooltip("None 不限时；Daily 每日本地零点恢复次数；Cooldown 成功领取后等待固定时长。仅 Free / AD 使用。")]
        public ShopClaimPolicy claimPolicy;
        [Min(1)] public int dailyClaimLimit = 1;
        [Min(1)] public int claimCooldownSeconds = 21600;
        [Tooltip("领取状态的稳定存档键。为空按商品 ID 生成；上线后不要修改。")]
        public string claimRecordKey;
        public string GetClaimRecordKey() => string.IsNullOrWhiteSpace(claimRecordKey) ? "Item." + id : claimRecordKey;
        /// <summary>仅用于含 NoAds 权益的商品：玩家已去广告时隐藏。数量型商品不使用此开关。</summary>
        [Tooltip("仅用于含 NoAds 权益的商品：玩家已去广告时隐藏。数量型商品不使用此开关。")]
        public bool hideWhenOwned;
        /// <summary>是否显示整块额外赠送标签，包含背景和文本。</summary>
        [Header("额外赠送标签（仅展示）")]
        [Tooltip("控制 Bonus 标签的背景和文本；不会改变奖励数量，也不影响推荐或折扣标签。")]
        public bool showBonus;
        /// <summary>额外赠送比例（仅文案）。showBonus 开启时，统一作为 Shop.Bonus 模板的 {0} 参数，例如 50 显示“额外赠送 50%”；不自动增加实际奖励数量。</summary>
        [Tooltip("额外赠送比例（仅文案）。showBonus 开启时，统一作为 Shop.Bonus 模板的 {0} 参数，例如 50 显示“额外赠送 50%”；不自动增加实际奖励数量。")]
        [Range(0, 100)] public int bonusPercent;
        /// <summary>推荐角标：None 不显示、MostPopular 热门、BestValue 超值。仅用于展示，不计算热度、优惠或奖励。</summary>
        [Header("推荐标签（仅展示）")]
        [Tooltip("推荐角标：None 不显示、MostPopular 热门、BestValue 超值。仅用于展示，不计算热度、优惠或奖励。")]
        public ShopBadge badge;
        /// <summary>折扣标签：0 不显示，70 表示减免 70%（三折）；不自动修改平台价格。</summary>
        [Header("折扣标签（仅展示）")]
        [Tooltip("独立控制折扣标签，0 不显示，70 表示减免 70%（三折）；不自动修改平台价格。")]
        [Range(0, 100)] public int discountPercent;
        public Sprite GetIcon() => sprite;
        public string GetProductId() => productConfig != null ? productConfig.productId : string.Empty;
        public string GetProductName() => productConfig != null && !string.IsNullOrWhiteSpace(productConfig.productName)
            ? productConfig.productName : GetProductId();
        public string GetFallbackPriceText() => productConfig != null ? productConfig.GetFallbackPriceText() : string.Empty;
        public string GetPurchaseRecordKey() => !string.IsNullOrWhiteSpace(purchaseRecordKey)
            ? purchaseRecordKey : "Shop_ItemPurchased_" + id;
        public bool HasReward(ShopRewardTarget target) => rewards != null && rewards.Exists(r => r != null && r.target == target);
        public bool HasViewTag(string tag) => !string.IsNullOrWhiteSpace(tag) && viewTags != null &&
            viewTags.Exists(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
        /// <summary>未配置 SKU 的 IAP 商品可以展示，但不能购买。</summary>
        public bool ValidateConfiguration(out string reason)
        {
            if (priceType == ShopPriceType.IAP && string.IsNullOrWhiteSpace(GetProductId()))
            { reason = "Product SKU is not configured."; return false; }
            if (priceType == ShopPriceType.Currency)
            {
                if (float.IsNaN(price) || float.IsInfinity(price) || price < 0 || (double)price > int.MaxValue || price != Math.Truncate(price))
                { reason = "Currency cost must be a non-negative integer."; return false; }
                if (paymentCurrency == null || paymentCurrency.Kind != RewardResourceKind.Currency)
                { reason = "Payment currency is not configured."; return false; }
                try { paymentCurrency.Validate(RewardGrantMode.AddQuantity); }
                catch (InvalidOperationException error) { reason = error.Message; return false; }
            }
            if (!Enum.IsDefined(typeof(ShopClaimPolicy), claimPolicy) ||
                (claimPolicy != ShopClaimPolicy.None &&
                    ((priceType != ShopPriceType.Free && priceType != ShopPriceType.AD) || purchaseLimit != ShopPurchaseLimit.Unlimited)) ||
                (claimPolicy == ShopClaimPolicy.Daily && (dailyClaimLimit < 1 || dailyClaimLimit > 1000)) ||
                (claimPolicy == ShopClaimPolicy.Cooldown && claimCooldownSeconds < 1))
            { reason = "Invalid claim schedule; use Free/AD with Unlimited purchase limit."; return false; }
            if (!Enum.IsDefined(typeof(ShopPriceType), priceType) || rewards == null || rewards.Count == 0)
            { reason = "Missing payment type or rewards."; return false; }
            foreach (var reward in rewards)
            {
                if (reward == null) { reason = "Missing reward."; return false; }
                if (reward.target == ShopRewardTarget.NoAds) continue;
                if (reward.target != ShopRewardTarget.Quantity) { reason = "Unsupported shop reward target."; return false; }
                try { reward.ToEntry().Validate(); }
                catch (InvalidOperationException error) { reason = error.Message; return false; }
            }
            reason = null;
            return true;
        }
    }
}
