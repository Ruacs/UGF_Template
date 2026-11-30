using UnityEngine;

namespace Lokas
{
    /// <summary>平台 SKU 和查询失败时的展示价格；空 SKU 的商品禁止购买。</summary>
    [CreateAssetMenu(fileName = "ShopProductConfig", menuName = "Shop/Product Config")]
    public class ShopProductConfigSO : ScriptableObject
    {
        /// <summary>平台真实 SKU，不等于 ShopItemConfigSO.id。SKU 未确认时留空，对应 IAP 商品会被禁止购买。</summary>
        [Header("Product")]
        [Tooltip("平台真实 SKU，不等于 ShopItemConfigSO.id。SKU 未确认时留空，对应 IAP 商品会被禁止购买。")]
        public string productId;
        /// <summary>传给支付 SDK 的产品名称；为空时使用 SKU。不是商店卡片的显示标题。</summary>
        [Tooltip("传给支付 SDK 的产品名称；为空时使用 SKU。不是商店卡片的显示标题。")]
        public string productName;
        /// <summary>平台未返回格式化价格且 fallbackPriceText 为空时显示的数值；不用于扣费，也不会创建平台价格。</summary>

        [Header("Fallback Price")]
        [Tooltip("平台未返回格式化价格且 fallbackPriceText 为空时显示的数值；不用于扣费，也不会创建平台价格。")]
        public float fallbackPrice;
        /// <summary>平台未返回格式化价格时优先显示的文字，例如 $3.99。填写后不使用 fallbackPrice；实际扣费由平台商品决定。</summary>
        [Tooltip("平台未返回格式化价格时优先显示的文字，例如 $3.99。填写后不使用 fallbackPrice；实际扣费由平台商品决定。")]
        public string fallbackPriceText;

        public string GetFallbackPriceText()
        {
            if (!string.IsNullOrWhiteSpace(fallbackPriceText))
                return fallbackPriceText;

            return fallbackPrice.ToString();
        }
    }
}


