using System.Collections.Generic;
using UnityEngine;
namespace Lokas
{
    /// <summary>礼包和独立商品各自排序；含去广告权益的商品也通过对应列表登记。</summary>
    [CreateAssetMenu(fileName = "ShopCatalog", menuName = "Shop/Catalog")]
    public class ShopCatalogSO : ScriptableObject
    {
        /// <summary>礼包商品列表，可以组合多项奖励；商店礼包区和底部礼包轮播从这里读取。</summary>
        [Tooltip("礼包商品列表，可以组合多项奖励；商店礼包区和底部礼包轮播从这里读取。")]
        public List<ShopItemConfigSO> bundles = new();
        [Tooltip("回归礼包独立于常驻商店分区，仍使用统一购买和发奖流程。")]
        public WelcomePackConfigSO welcomePack;
        [Tooltip("独立商品分区：标识、标题和商品清单；展示预制体在 ShopUIPanel 上配置，空分区自动隐藏。")]
        public List<ShopSectionConfig> singleSections = new();
        /// <summary>聚合独立商品分区中的商品。</summary>
        public IEnumerable<ShopItemConfigSO> singles
        {
            get
            {
                if (singleSections != null) foreach (var section in singleSections)
                    if (section?.items != null) foreach (var item in section.items)
                        yield return item;
            }
        }
        public IEnumerable<ShopItemConfigSO> AllItems
        {
            get
            {
                if (bundles != null) foreach (var item in bundles) yield return item;
                foreach (var item in singles) yield return item;
                if (welcomePack != null && welcomePack.item != null) yield return welcomePack.item;
            }
        }
        public void ValidateCatalog(RewardCatalogSO rewards)
        {
            if (rewards == null) throw new System.InvalidOperationException("商店需要已加载的奖励目录。");
            rewards.ValidateDefinitions();
            var ids = new HashSet<int>();
            var claimKeys = new HashSet<string>();
            var sectionIds = new HashSet<string>(System.StringComparer.Ordinal);
            if (singleSections == null) throw new System.InvalidOperationException("商店分区列表不能为空。");
            foreach (var section in singleSections)
                if (section == null || string.IsNullOrWhiteSpace(section.sectionId) ||
                    !sectionIds.Add(section.sectionId) || section.items == null)
                    throw new System.InvalidOperationException("商店分区标识为空、重复，或缺少商品清单。");
            foreach (var item in AllItems)
            {
                if (item == null || !ids.Add(item.id)) throw new System.InvalidOperationException("商店商品为空或 ID 重复；一个商品只能配置在一个分区。");
                if (item.rewards == null) throw new System.InvalidOperationException($"商品 {item.name} 缺少奖励清单。");
                if (item.claimPolicy != ShopClaimPolicy.None && !claimKeys.Add(item.GetClaimRecordKey()))
                    throw new System.InvalidOperationException($"商品 {item.name} 的领取存档键重复。");
                if (item.priceType == ShopPriceType.Currency &&
                    (item.paymentCurrency == null || item.paymentCurrency.Kind != RewardResourceKind.Currency || !rewards.Contains(item.paymentCurrency)))
                    throw new System.InvalidOperationException($"商品 {item.name} 的支付货币未配置或未登记。");
                foreach (var reward in item.rewards)
                    if (reward?.target == ShopRewardTarget.Quantity && !rewards.Contains(reward.definition))
                        throw new System.InvalidOperationException($"商品 {item.name} 的数量奖励未登记到奖励目录。");
            }
        }
    }
}
