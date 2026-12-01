using System;
using System.Collections.Generic;

namespace Lokas
{
    public sealed class TaskDailySelection
    {
        public string GroupId { get; }
        public DateTime Date { get; }
        public IReadOnlyList<TaskRawData> Tasks { get; }

        public TaskDailySelection(string groupId, DateTime date, IReadOnlyList<TaskRawData> tasks)
        {
            GroupId = groupId;
            Date = date.Date;
            Tasks = tasks;
        }
    }

    public interface ITaskDailyDataProvider : ITaskDataProvider
    {
        TaskDailySelection SelectForDay(DateTime date, string previousGroupId, string previousDate);
    }
}
