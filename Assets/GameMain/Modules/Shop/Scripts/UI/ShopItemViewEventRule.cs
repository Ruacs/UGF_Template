using System;
using UnityEngine.Events;

namespace Lokas
{
    /// <summary>商品展示事件的匹配条件。旧 Style 的值 4 保留为空位，其他值不重编号。</summary>
    public enum ShopItemViewEventMatchMode
    {
        Always = 0,
        ViewTag = 1,
        PriceType = 2,
        RewardTarget = 3,
        ProductId = 5,
        ShowBonus = 6,
        Visible = 7,
    }

    /// <summary>预制体上的展示事件；刷新时同时处理命中和未命中的状态。</summary>
    [Serializable]
    public class ShopItemViewEventRule
    {
        public string name;
        public ShopItemViewEventMatchMode matchMode = ShopItemViewEventMatchMode.ViewTag;
        public string viewTag;
        public ShopPriceType priceType;
        public ShopRewardTarget rewardTarget = ShopRewardTarget.Quantity;
        public string productId;
        public bool expectedBool = true;
        public UnityEvent onMatched = new();
        public UnityEvent onUnmatched = new();

        public bool IsMatch(ShopItemConfigSO config)
        {
            if (config == null) return false;
            switch (matchMode)
            {
                case ShopItemViewEventMatchMode.Always: return true;
                case ShopItemViewEventMatchMode.ViewTag: return config.HasViewTag(viewTag);
                case ShopItemViewEventMatchMode.PriceType: return config.priceType == priceType;
                case ShopItemViewEventMatchMode.RewardTarget: return config.HasReward(rewardTarget);
                case ShopItemViewEventMatchMode.ProductId:
                    return string.Equals(config.GetProductId(), productId, StringComparison.OrdinalIgnoreCase);
                case ShopItemViewEventMatchMode.ShowBonus: return config.showBonus == expectedBool;
                case ShopItemViewEventMatchMode.Visible: return config.visible == expectedBool;
                default: return false;
            }
        }
    }
}
