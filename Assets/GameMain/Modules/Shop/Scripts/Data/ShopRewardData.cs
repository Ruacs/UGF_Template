using System;
using UnityEngine;
namespace Lokas
{
    /// <summary>资源奖励引用定义；去广告权益不需要数量或资源定义。</summary>
    [Serializable]
    public class ShopRewardData
    {
        /// <summary>Quantity 按 grantMode 发放数量或持续时长，NoAds 发放永久去广告权益。</summary>
        [Tooltip("Quantity 按 grantMode 发放数量或持续时长，NoAds 发放永久去广告权益。")]
        public ShopRewardTarget target = ShopRewardTarget.Quantity;
        /// <summary>Quantity 必填：资源的作用域、发奖键、名称和图标。NoAds 发放权益不需要资源定义。</summary>
        [Tooltip("Quantity 必填：资源的作用域、发奖键、名称和图标。NoAds 发放权益不需要资源定义。")]
        public RewardDefinitionSO definition;
        [Tooltip("AddQuantity 发数量；UnlimitedUse / ExtendDuration 发持续秒数。NoAds 忽略此项。")]
        public RewardGrantMode grantMode = RewardGrantMode.AddQuantity;
        /// <summary>可选的商店奖励展示图标；不改变奖励资源身份和发奖数据。</summary>
        [Tooltip("仅覆盖本条商店奖励的展示图标；留空时使用分组图标覆盖，再回退到奖励定义图标。")]
        public Sprite iconOverride;
        /// <summary>最终数量（AddQuantity）或持续秒数（限时模式），必须大于 0。NoAds 忽略此值。</summary>
        [Tooltip("最终数量（AddQuantity）或持续秒数（限时模式），必须大于 0。NoAds 忽略此值。")]
        [Min(1)] public int count = 1;
        /// <summary>NoAds 权益奖励槽的直接展示文案；为空时使用默认去广告本地化文案。Quantity 不使用。</summary>
        [Tooltip("NoAds 权益奖励槽的直接展示文案；为空时使用默认去广告本地化文案。Quantity 不使用。")]
        public string descriptionText;
        public RewardDefinitionSO ResolveDefinition() => target == ShopRewardTarget.Quantity ? definition : null;
        public Sprite ResolveIcon(Sprite groupIconOverride = null) => iconOverride != null ? iconOverride :
            groupIconOverride != null ? groupIconOverride : ResolveDefinition()?.GetIcon(grantMode);
        public RewardEntry ToEntry() => new RewardEntry(ResolveDefinition(), grantMode, count);
    }
}
