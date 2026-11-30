using System;
using System.Collections.Generic;

namespace Lokas
{
    /// <summary>支持原子批次与持久化回执的接收器允许恢复 Pending 请求。</summary>
    public interface IActivityBatchRewardReceiver : IActivityRewardReceiver
    {
        bool TryReceiveBatch(ActivityRewardRequest request, string scopedGrantId, out string reason);
    }

    /// <summary>通过项目奖励目录解析身份，接入公共存档和已注册子游戏的真实奖励接收器。</summary>
    public sealed class GameActivityRewardReceiver : IActivityBatchRewardReceiver
    {
        private static bool Resolve(string resourceKey, out RewardDefinitionSO definition, out RewardGrantMode mode)
        {
            definition = null;
            mode = RewardGrantMode.AddQuantity;
            var catalog = GameEntry.CustomConfig?.RewardCatalog;
            if (catalog == null) return false;
            foreach (var candidate in catalog.Definitions)
            {
                if (candidate == null) continue;
                RewardGrantMode candidateMode;
                if (candidate.ResourceKey == resourceKey)
                    candidateMode = candidate.Kind == RewardResourceKind.TimedEffect ? RewardGrantMode.ExtendDuration : RewardGrantMode.AddQuantity;
                else if (candidate.AllowUnlimitedUse && candidate.GetGrantKey(RewardGrantMode.UnlimitedUse) == resourceKey)
                    candidateMode = RewardGrantMode.UnlimitedUse;
                else continue;
                // 活动契约只有 Key，多个作用域重名时不能猜测。
                if (definition != null) return false;
                definition = candidate;
                mode = candidateMode;
            }
            return definition != null;
        }

        public bool CanReceive(string resourceKey, string target) => target == "profile" && Resolve(resourceKey, out _, out _);

        public bool TryReceive(ActivityRewardItem item, string target, out string reason)
        {
            reason = "Use a batch request with a stable grant ID for activity rewards.";
            return false;
        }

        public bool TryReceiveBatch(ActivityRewardRequest request, string scopedGrantId, out string reason)
        {
            var rewards = new List<QuantityReward>();
            if (request.Target != "profile" || request.Items.Count == 0)
            { reason = "Invalid reward target or empty batch."; return false; }
            foreach (var item in request.Items)
            {
                if (!Resolve(item.ResourceKey, out var definition, out var mode))
                { reason = "Unknown or ambiguous reward: " + item.ResourceKey; return false; }
                bool quantity = mode == RewardGrantMode.AddQuantity;
                if ((quantity && item.Unit != "count") || (!quantity && item.Unit != "second" && item.Unit != "minute"))
                { reason = "Invalid unit for reward: " + item.ResourceKey; return false; }
                long amount;
                try { amount = checked(item.Amount * (item.Unit == "minute" ? 60L : 1L)); }
                catch (OverflowException) { reason = "Reward duration overflow."; return false; }
                if (!RewardQuantityUtility.TryResolve(new RewardEntry(definition, mode, amount), 1, out var reward, out reason)) return false;
                rewards.Add(reward);
            }
            return RewardQuantityUtility.TryGrantBatch(rewards, scopedGrantId, out reason);
        }
    }
}
