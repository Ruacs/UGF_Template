using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    /// <summary>RewardId 到独立奖励包的映射，供 Event01 与 Event02 共同引用。</summary>
    [CreateAssetMenu(fileName = "GridSearchRewardConfig", menuName = "GF/Activity/GridSearch/Reward Config")]
    public sealed class GridSearchRewardConfig : ScriptableObject
    {
        public const int FirstRewardId = 9001;
        public const int RewardCount = 5;

        [SerializeField] private GridSearchRewardDefinition[] m_Rewards = Array.Empty<GridSearchRewardDefinition>();

        public IReadOnlyList<GridSearchRewardDefinition> Rewards => m_Rewards;

        public bool TryGetReward(int rewardId, out GridSearchRewardDefinition reward)
        {
            if (m_Rewards != null)
            {
                for (int index = 0; index < m_Rewards.Length; index++)
                {
                    GridSearchRewardDefinition candidate = m_Rewards[index];
                    if (candidate != null && candidate.id == rewardId)
                    {
                        reward = candidate;
                        return true;
                    }
                }
            }

            reward = null;
            return false;
        }

        public GridSearchRewardDefinition GetReward(int rewardId)
        {
            if (TryGetReward(rewardId, out GridSearchRewardDefinition reward)) return reward;
            throw new InvalidOperationException($"GridSearch RewardId={rewardId} is not configured.");
        }

        public void ValidateConfiguration()
        {
            if (m_Rewards == null || m_Rewards.Length != RewardCount)
                throw new InvalidOperationException($"GridSearch needs {RewardCount} independent reward bundles.");

            var rewardIds = new HashSet<int>();
            for (int index = 0; index < m_Rewards.Length; index++)
            {
                GridSearchRewardDefinition reward = m_Rewards[index];
                if (reward == null)
                    throw new InvalidOperationException($"GridSearch reward bundle {index} is null.");
                if (!rewardIds.Add(reward.id))
                    throw new InvalidOperationException($"GridSearch RewardId={reward.id} is duplicated.");

                reward.ValidateEntries();
            }

            for (int rewardId = FirstRewardId; rewardId < FirstRewardId + RewardCount; rewardId++)
            {
                if (!rewardIds.Contains(rewardId))
                    throw new InvalidOperationException($"GridSearch RewardId={rewardId} is missing.");
            }
        }
    }
}
