using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    /// <summary>当前项目的奖励资源目录。只收录资源定义，不保存发放数量或玩家余额。</summary>
    [CreateAssetMenu(fileName = "RewardCatalog", menuName = "GF/Common/Reward/Catalog")]
    public sealed class RewardCatalogSO : ScriptableObject
    {
        public const string DefaultAssetName = "Reward/RewardCatalog";

        [Tooltip("收录当前项目使用的所有奖励定义。金币、洗牌、体力等均为配置项，不需要逐项增加枚举。")]
        [SerializeField] private List<RewardDefinitionSO> m_Definitions = new();

        public IReadOnlyList<RewardDefinitionSO> Definitions => m_Definitions;

        public bool TryGetDefinition(string scope, string resourceKey, out RewardDefinitionSO definition)
        {
            definition = null;
            if (m_Definitions == null) return false;
            foreach (var candidate in m_Definitions)
                if (candidate != null && candidate.Scope == scope && candidate.ResourceKey == resourceKey)
                { definition = candidate; return true; }
            return false;
        }

        /// <summary>要求引用目录中的原始定义，避免创建身份相同、图标不同的重复定义。</summary>
        public bool Contains(RewardDefinitionSO definition) => definition != null &&
            TryGetDefinition(definition.Scope, definition.ResourceKey, out var registered) && registered == definition;

        public void ValidateDefinitions()
        {
            if (m_Definitions == null) throw new InvalidOperationException("奖励目录的定义列表不能为空。");
            var identities = new HashSet<(string, string)>();
            foreach (var definition in m_Definitions)
            {
                if (definition == null) throw new InvalidOperationException("奖励目录包含空引用。");
                definition.Validate(definition.Kind == RewardResourceKind.TimedEffect ? RewardGrantMode.ExtendDuration : RewardGrantMode.AddQuantity);
                if (!identities.Add((definition.Scope, definition.ResourceKey)))
                    throw new InvalidOperationException($"奖励身份重复：{definition.Scope} / {definition.ResourceKey}。");
            }
        }

#if UNITY_EDITOR
        public void ConfigureDefinitions(IEnumerable<RewardDefinitionSO> definitions) =>
            m_Definitions = definitions == null ? new List<RewardDefinitionSO>() : new List<RewardDefinitionSO>(definitions);
#endif
    }
}
