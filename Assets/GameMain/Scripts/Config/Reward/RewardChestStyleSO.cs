using UnityEngine;

namespace Lokas
{
    public enum RewardChestTier { Common, Rare, Epic, Legendary }

    /// <summary>宝箱品质及其外观。主题可以提供同品质的另一份样式资产。</summary>
    [CreateAssetMenu(fileName = "RewardChestStyle", menuName = "GF/Common/Reward/Chest Style")]
    public sealed class RewardChestStyleSO : DisplayConfigSO
    {
        [SerializeField] private RewardChestTier m_Tier;
        [Tooltip("卡片已领取时的打开图片；留空时保留关闭图片。")]
        [SerializeField] private Sprite m_OpenedSprite;
        [Tooltip("领奖页的动画注册 Key；留空时使用关闭/打开图片的简单开箱动画。")]
        [SerializeField] private string m_PresentationKey;
        [Tooltip("动画 Prefab 内的皮肤或片段索引，与宝箱品质独立。")]
        [SerializeField, Min(0)] private int m_PresentationVariant;

        public RewardChestTier Tier => m_Tier;
        public Sprite ClosedSprite => sprite;
        public Sprite OpenedSprite => m_OpenedSprite;
        public string PresentationKey => m_PresentationKey;
        public int PresentationVariant => m_PresentationVariant;
#if UNITY_EDITOR
        public void Configure(RewardChestTier tier, string label, Sprite icon)
        {
            m_Tier = tier;
            displayName = label;
            sprite = icon;
        }
#endif
    }
}
