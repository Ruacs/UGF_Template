using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "RewardDataBase", menuName = "RewardData/DataBase")]
public class RewardDataBaseSO : ScriptableObject
{
    public List<RewardDataSO> TaskRewardDataList;

    [Tooltip("每日任务礼盒累计积分门槛，与 Task Reward Data List 一一对应，严格递增。")]
    public List<int> TaskRewardPoints = new List<int>();

    public void ValidateTaskRewards()
    {
        if (TaskRewardDataList == null || TaskRewardPoints == null || TaskRewardDataList.Count != TaskRewardPoints.Count)
            throw new System.InvalidOperationException("Task reward bundles and point thresholds must have matching counts.");
        int previous = 0;
        for (int i = 0; i < TaskRewardDataList.Count; i++)
        {
            if (TaskRewardPoints[i] <= previous || TaskRewardDataList[i] == null || TaskRewardDataList[i].Entries.Count == 0)
                throw new System.InvalidOperationException("Task rewards need increasing positive thresholds and nonempty bundles.");
            TaskRewardDataList[i].ValidateEntries();
            previous = TaskRewardPoints[i];
        }
    }

    public List<RewardDataSO> ChestRewardList;

    /// <summary>
    /// 每日首胜奖励
    /// </summary>
    public List<RewardDataSO> FirstWinRewardList;

    [Header("排行榜奖励")]
    public List<RewardDataSO> RankRewardList;

    [Header("每日签到奖励")]
    public List<RewardDataSO> DailyCheckInRewardList;



}
