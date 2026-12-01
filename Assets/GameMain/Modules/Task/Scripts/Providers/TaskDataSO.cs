using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[CreateAssetMenu(menuName = "Tasks/TaskDataSO")]
public class TaskDataSO : ScriptableObject
{
    [Tooltip("任务唯一标识符")]
    public string taskId;

    [Tooltip("任务标题，显示在UI上")]
    public string title;

    [TextArea]
    [Tooltip("任务描述文本")]
    public string description;

    [Tooltip("任务类型：主线 / 支线 / 每日")]
    public TaskType taskType;

    [Tooltip("前置任务ID列表，全部完成后本任务才可解锁")]
    public string[] prerequisiteIds;

    [SerializeReference]
    [Tooltip("任务完成条件列表（需全部满足）")]
    public List<ITaskCondition> conditions = new();

    [Min(0), Tooltip("任务完成后一次性发放的每日积分。") ]
    public int rewardPoints;

    public TaskRawData ToRawData()
    {
        var rawConditions = (conditions ?? new List<ITaskCondition>())
            .Select(condition => condition ?? throw new InvalidOperationException($"Task '{taskId}' has a missing condition."))
            .Select(ToConditionRawData)
            .ToArray();

        return new TaskRawData
        {
            taskId = taskId,
            title = title,
            description = description,
            taskType = taskType.ToString().ToLowerInvariant(),
            prerequisiteIds = prerequisiteIds,
            conditions = rawConditions,
            rewardPoints = rewardPoints
        };
    }

    private static ConditionRawData ToConditionRawData(ITaskCondition condition)
    {
        if (condition is KillCondition kill)
        {
            return new ConditionRawData
            {
                type = "kill",
                targetId = kill.targetId,
                requiredCount = kill.requiredCount
            };
        }

        if (condition is CollectCondition collect)
        {
            return new ConditionRawData
            {
                type = "collect",
                targetId = collect.itemId,
                requiredCount = collect.requiredCount
            };
        }

        if (condition is ReachCondition reach)
        {
            return new ConditionRawData
            {
                type = "reach",
                targetId = reach.areaId,
                requiredCount = 1
            };
        }

        if (condition is EliminateTileCondition eliminate)
        {
            return new ConditionRawData
            {
                type = "eliminate_tile",
                targetId = eliminate.tileId.ToString(),
                requiredCount = eliminate.requiredCount
            };
        }

        if (condition is PassLevelCondition passLevel)
        {
            return new ConditionRawData
            {
                type = "pass_level",
                targetId = passLevel.levelId,
                requiredCount = passLevel.requiredCount
            };
        }

        if (condition is UseItemCondition useItem)
        {
            return new ConditionRawData
            {
                type = "use_item",
                targetId = useItem.itemId,
                requiredCount = useItem.requiredCount
            };
        }

        throw new NotSupportedException($"Unsupported condition type in TaskDataSO: {condition.GetType().Name}");
    }

}
