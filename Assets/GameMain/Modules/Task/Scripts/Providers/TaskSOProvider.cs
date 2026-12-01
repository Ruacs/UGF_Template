using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Cysharp.Threading.Tasks;
using Lokas;
using UnityEngine;

[CreateAssetMenu(menuName = "GF/Common/Tasks/Pool")]
public class TaskSOProvider : ScriptableObject, ITaskDailyDataProvider
{
    [Tooltip("每日从组池选择一组；两组及以上时排除上一组。")]
    [SerializeField] private TaskGroupSO[] taskGroups = Array.Empty<TaskGroupSO>();

    public TaskDailySelection SelectForDay(DateTime date, string previousGroupId, string previousDate)
    {
        if (taskGroups.Length == 0) throw new InvalidOperationException($"Daily task pool '{name}' has no groups.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var group in taskGroups)
            if (group == null || string.IsNullOrWhiteSpace(group.GroupId) || !ids.Add(group.GroupId))
                throw new InvalidOperationException($"Daily task pool '{name}' has a missing group or duplicate group ID.");

        if (DateTime.TryParseExact(previousDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var savedDate)
            && savedDate >= date.Date)
        {
            var previous = taskGroups.FirstOrDefault(group => group.GroupId == previousGroupId);
            if (previous != null)
                return new TaskDailySelection(previous.GroupId, savedDate, previous.LoadTasks());
        }

        var candidates = taskGroups.Where(group => taskGroups.Length == 1 || group.GroupId != previousGroupId).ToArray();
        var selected = candidates[UnityEngine.Random.Range(0, candidates.Length)];
        return new TaskDailySelection(selected.GroupId, date, selected.LoadTasks());
    }

    public UniTask<IReadOnlyList<TaskRawData>> LoadAllTasksAsync() =>
        UniTask.FromResult(SelectForDay(DateTime.Today, null, null).Tasks);
}
