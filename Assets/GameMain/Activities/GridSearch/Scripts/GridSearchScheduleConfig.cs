using System;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    /// <summary>GridSearch 当前活动期次与开放时间；关卡和奖励数据继续由各自配置维护。</summary>
    [CreateAssetMenu(fileName = "GridSearchScheduleConfig", menuName = "GF/Activity/GridSearch/Schedule Config")]
    public sealed class GridSearchScheduleConfig : ScriptableObject
    {
        [SerializeField, Range(1, 2)] private int m_EventId = 1;
        [SerializeField] private long m_StartUtcUnixSeconds = 1788393600;
        [SerializeField] private long m_EndUtcUnixSeconds = 1790812800;

        public int EventId => m_EventId;
        [SerializeField] private ActivityWeeklySchedule m_WeeklySchedule = new ActivityWeeklySchedule();
        [SerializeField] private ActivityContentSelection m_ContentSelection = new ActivityContentSelection();
        public ActivityContentSelection ContentSelection => m_ContentSelection;
        public ActivityWeeklySchedule WeeklySchedule => m_WeeklySchedule;
        public ActivityPeriod GetPeriod(DateTimeOffset now) => m_WeeklySchedule.Resolve(now, StartUtc, EndUtc);

        public DateTimeOffset StartUtc => DateTimeOffset.FromUnixTimeSeconds(m_StartUtcUnixSeconds);
        public DateTimeOffset EndUtc => DateTimeOffset.FromUnixTimeSeconds(m_EndUtcUnixSeconds);

        public bool IsActiveAt(DateTimeOffset utcNow)
        {
            DateTimeOffset now = utcNow.ToUniversalTime();
            return GetPeriod(now).Contains(now);
        }

        public void ValidateConfiguration()
        {
            m_WeeklySchedule.Validate();
            m_ContentSelection.Validate(id => id == 1 || id == 2);
            if (m_EventId < 1 || m_EventId > 2)
                throw new InvalidOperationException($"GridSearch schedule EventId={m_EventId} is invalid.");
            if (m_EndUtcUnixSeconds <= m_StartUtcUnixSeconds)
                throw new InvalidOperationException("GridSearch schedule end time must be after start time.");
        }
    }
}
