using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class TaskInstance
{
    public TaskRawData RawData { get; }
    public TaskStatus Status { get; private set; }
    public IReadOnlyList<ITaskCondition> Conditions { get; }
    public int AwardedPoints { get; private set; }
    public int TargetCount { get; }
    private readonly string _conditionSignature;

    public int CurrentCount
    {
        get
        {
            int current = 0;
            for (int i = 0; i < Conditions.Count; i++)
                current += Math.Min(Math.Max(0, Conditions[i].CurrentCount), Math.Max(1, RawData.conditions[i].requiredCount));
            return current;
        }
    }
    public float TotalProgress => Conditions.Count == 0 ? 1f : Conditions.Average(c => c.Progress);
    public bool IsAllMet => Conditions.All(c => c.IsCompleted);

    public TaskInstance(TaskRawData raw, List<ITaskCondition> conditions)
    {
        RawData = raw ?? throw new ArgumentNullException(nameof(raw));
        Conditions = conditions ?? throw new ArgumentNullException(nameof(conditions));
        TargetCount = raw.conditions.Sum(condition => condition.requiredCount);
        _conditionSignature = string.Join("|", raw.conditions.Select(condition => JsonUtility.ToJson(condition)));
        Status = (raw.prerequisiteIds?.Length > 0) ? TaskStatus.Locked : TaskStatus.Available;
    }

    public void Unlock()
    {
        if (Status == TaskStatus.Locked)
            Status = TaskStatus.Available;
    }

    public bool Start()
    {
        if (Status != TaskStatus.Available) return false;

        Status = TaskStatus.InProgress;
        if (TotalProgress <= 0f)
        {
            foreach (var c in Conditions)
                c.Reset();
        }

        if (IsAllMet)
            Status = TaskStatus.Completed;

        return true;
    }

    public bool HandleEvent(string eventId, object data)
    {
        if (Status != TaskStatus.InProgress) return false;
        int previousCount = CurrentCount;

        foreach (var c in Conditions)
            c.OnEventReceived(eventId, data);

        if (IsAllMet)
            Status = TaskStatus.Completed;
        return previousCount != CurrentCount || Status == TaskStatus.Completed;
    }

    /// <summary>只生成积分结算记录，实际入账由宿主与任务快照一起提交。</summary>
    internal bool SettlePoints()
    {
        if (Status != TaskStatus.Completed) return false;
        AwardedPoints = RawData.rewardPoints;
        Status = TaskStatus.Claimed;
        return true;
    }

    /// <summary>重置到初始状态（用于每日任务刷新）</summary>
    public void ResetToInitial()
    {
        foreach (var c in Conditions)
            c.Reset();
        AwardedPoints = 0;
        Status = (RawData.prerequisiteIds?.Length > 0) ? TaskStatus.Locked : TaskStatus.Available;
    }

    public TaskSaveRecord ToSaveRecord() => new TaskSaveRecord
    {
        taskId = RawData.taskId,
        status = (int)Status,
        conditionProgress = Conditions.Select(c => c.CurrentCount).ToArray(),
        awardedPoints = AwardedPoints,
        conditionSignature = _conditionSignature
    };

    public void RestoreFromSave(TaskSaveRecord record)
    {
        if (record == null) return;

        if (record.status == (int)TaskStatus.Claimed)
        {
            for (int i = 0; i < Conditions.Count; i++) Conditions[i].RestoreCount(RawData.conditions[i].requiredCount);
            Status = TaskStatus.Claimed;
            AwardedPoints = Math.Max(0, record.awardedPoints);
            return;
        }
        if (!string.IsNullOrEmpty(record.conditionSignature) && record.conditionSignature != _conditionSignature) return;
        if (!Enum.IsDefined(typeof(TaskStatus), record.status)) return;

        Status = (TaskStatus)record.status;
        AwardedPoints = Math.Max(0, record.awardedPoints);
        if (record.conditionProgress == null) return;

        for (int i = 0; i < Conditions.Count && i < record.conditionProgress.Length; i++)
            Conditions[i].RestoreCount(record.conditionProgress[i]);

        if (Status == TaskStatus.Completed && !IsAllMet) Status = TaskStatus.InProgress;
        if (Status == TaskStatus.InProgress && IsAllMet) Status = TaskStatus.Completed;
    }

    public bool IsPrerequisiteSatisfied(IReadOnlyDictionary<string, TaskInstance> allTasks)
    {
        if (RawData.prerequisiteIds == null || RawData.prerequisiteIds.Length == 0) return true;

        for (int i = 0; i < RawData.prerequisiteIds.Length; i++)
        {
            var prerequisiteId = RawData.prerequisiteIds[i];
            if (!allTasks.TryGetValue(prerequisiteId, out var prerequisiteTask)) return false;
            if (prerequisiteTask.Status != TaskStatus.Claimed && prerequisiteTask.Status != TaskStatus.Completed) return false;
        }

        return true;
    }
}
