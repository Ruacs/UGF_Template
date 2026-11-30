using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    public enum ShopRewardGroupMatch { Definitions = 0, Target = 1, Remaining = 2 }

    /// <summary>一块背景内的奖励列表。组间按卡片配置顺序分配，每条奖励只显示一次。</summary>
    [DisallowMultipleComponent]
    public sealed class ShopRewardGroupView : MonoBehaviour
    {
        [SerializeField] private ShopRewardGroupMatch m_Match;
        [SerializeField] private List<RewardDefinitionSO> m_Definitions = new();
        [SerializeField] private ShopRewardTarget m_Target = ShopRewardTarget.NoAds;
        [Tooltip("本组奖励的父节点；组内排列由 LayoutGroup 决定。")]
        [SerializeField] private RectTransform m_Content;
        [Tooltip("单项奖励模板；图标和文本位置在模板中制作。")]
        [SerializeField] private RewardItemView m_ItemPrefab;
        [SerializeField] private ShopRewardTextFormat m_TextFormat;
        [Tooltip("可选的本组图标覆盖，适合只有权益图标的去广告组。")]
        [SerializeField] private Sprite m_IconOverride;
        private readonly List<RewardItemView> m_Items = new();

        public bool IsFallback => m_Match == ShopRewardGroupMatch.Remaining;
        public bool IsConfigured => m_Content != null && m_ItemPrefab != null;

        public bool Matches(ShopRewardData reward)
        {
            if (reward == null) return false;
            if (IsFallback) return true;
            if (m_Match == ShopRewardGroupMatch.Target) return reward.target == m_Target;
            var definition = reward.ResolveDefinition();
            if (definition == null || m_Definitions == null) return false;
            foreach (var candidate in m_Definitions)
                if (candidate != null && (candidate == definition ||
                    (!string.IsNullOrEmpty(candidate.ResourceKey) && candidate.Scope == definition.Scope &&
                     candidate.ResourceKey == definition.ResourceKey))) return true;
            return false;
        }

        public void Bind(IReadOnlyList<ShopRewardData> rewards)
        {
            int count = rewards?.Count ?? 0;
            if (!IsConfigured && count > 0)
            {
                Debug.LogError($"[Shop] 奖励组 {name} 缺少 Content 或 Item Prefab。", this);
                count = 0;
            }
            gameObject.SetActive(count > 0);
            for (int i = 0; i < count; i++)
            {
                if (i == m_Items.Count)
                {
                    var item = Instantiate(m_ItemPrefab, m_Content);
                    item.name = $"RewardItem_{i + 1}";
                    m_Items.Add(item);
                }
                m_Items[i].gameObject.SetActive(true);
                ShopRewardPresentation.Bind(m_Items[i], rewards[i], m_TextFormat, m_IconOverride);
            }
            for (int i = count; i < m_Items.Count; i++) m_Items[i].gameObject.SetActive(false);
        }
    }
}
