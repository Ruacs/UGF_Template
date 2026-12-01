using System;
using System.Collections.Generic;

namespace Lokas
{
    public sealed class DailyTaskService
    {
        private readonly DailyTaskSaveData _save;
        private readonly RewardDataBaseSO _rewards;
        private bool _claiming;

        public DailyTaskService(DailyTaskSaveData save, RewardDataBaseSO rewards, Func<DateTime> today = null)
        {
            if (rewards == null) throw new ArgumentNullException(nameof(rewards));
            rewards.ValidateTaskRewards();
            _save = save;
            _rewards = rewards;
            Tasks = new TaskManager(save, today);
            Tasks.Changed += () => Changed?.Invoke();
        }

        public TaskManager Tasks { get; }
        public int Points => _save.Points;
        public int ChestCount => _rewards.TaskRewardDataList.Count;
        public event Action Changed;

        public int GetThreshold(int index) => _rewards.TaskRewardPoints[index];
        public RewardDataSO GetReward(int index) => _rewards.TaskRewardDataList[index];
        public bool IsClaimed(int index) => _save.IsChestClaimed(GetThreshold(index));
        public bool CanClaim(int index) => !_claiming && Points >= GetThreshold(index) && !IsClaimed(index);

        public bool ClaimChest(int index, out string reason)
        {
            if (_claiming)
            {
                reason = "A task chest claim is already in progress.";
                return false;
            }

            Tasks.CheckAndResetIfNewDay();
            if (!CanClaim(index))
            {
                reason = "The task chest is already claimed or requires more points.";
                return false;
            }

            var entries = GetReward(index).Entries;
            var batch = new List<QuantityReward>(entries.Count);
            foreach (var entry in entries)
            {
                if (!RewardQuantityUtility.TryResolve(entry, 1, out var reward, out reason)) return false;
                batch.Add(reward);
            }

            int threshold = GetThreshold(index);
            _claiming = true;
            try
            {
                if (!RewardQuantityUtility.TryGrantBatch(batch, _save.GetChestGrantId(threshold), out reason))
                    return false;
                _save.MarkChestClaimed(threshold);
            }
            finally
            {
                _claiming = false;
            }

            Changed?.Invoke();
            return true;
        }
    }
}
