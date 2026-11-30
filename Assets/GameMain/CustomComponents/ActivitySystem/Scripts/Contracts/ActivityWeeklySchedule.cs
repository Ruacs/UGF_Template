using System;
using System.Globalization;
using UnityEngine;

namespace Lokas
{
    [Serializable]
    public sealed class ActivityWeeklyWindow
    {
        [Tooltip("周一为 0，周日为 6。")]
        [Range(0, 6)] public int StartDay;
        [Range(0, 86399)] public int StartSecond;
        [Tooltip("7 表示下周一；是否包含结束整秒由 IncludeEndSecond 决定。")]
        [Range(0, 7)] public int EndDay;
        [Range(0, 86399)] public int EndSecond;
        [Tooltip("开启时包含结束时刻这一整秒；内部关闭边界为结束时间加 1 秒。")]
        public bool IncludeEndSecond;

        public ActivityWeeklyWindow(int startDay, int startSecond, int endDay, int endSecond)
        {
            StartDay = startDay;
            StartSecond = startSecond;
            EndDay = endDay;
            EndSecond = endSecond;
        }
    }

    public readonly struct ActivityPeriod
    {
        public readonly string Key;
        public readonly DateTimeOffset StartUtc;
        public readonly DateTimeOffset EndUtc;
        public readonly DateTimeOffset? NextBoundaryUtc;
        public bool Contains(DateTimeOffset now) => now >= StartUtc && now < EndUtc;

        public ActivityPeriod(string key, DateTimeOffset start, DateTimeOffset end, DateTimeOffset? next)
        {
            Key = key;
            StartUtc = start;
            EndUtc = end;
            NextBoundaryUtc = next;
        }
    }

    /// <summary>按设备本地日历计算每期，存档仍使用 UTC 时刻。结束时间为排他边界。</summary>
    [Serializable]
    public sealed class ActivityWeeklySchedule
    {
        public bool Enabled;
        public ActivityWeeklyWindow[] Windows = Array.Empty<ActivityWeeklyWindow>();

        public ActivityPeriod Resolve(DateTimeOffset now, DateTimeOffset fixedStart, DateTimeOffset fixedEnd,
            TimeZoneInfo timeZone = null)
        {
            if (!Enabled)
                return new ActivityPeriod(null, fixedStart, fixedEnd,
                    ActivityEntrySchedule.NextBoundary(now, fixedStart, fixedEnd));

            Validate();
            TimeZoneInfo zone = timeZone ?? TimeZoneInfo.Local;
            DateTime localNow = TimeZoneInfo.ConvertTime(now, zone).DateTime;
            DateTime monday = localNow.Date.AddDays(-(((int)localNow.DayOfWeek + 6) % 7));
            DateTimeOffset start = DateTimeOffset.MinValue;
            DateTimeOffset end = DateTimeOffset.MinValue;
            DateTimeOffset next = DateTimeOffset.MaxValue;
            string key = null;
            // Include the previous week so closed gaps retain the just-finished period.
            for (int week = -1; week <= 1; week++)
            {
                foreach (ActivityWeeklyWindow window in Windows)
                {
                    DateTime localStart = monday.AddDays(week * 7 + window.StartDay).AddSeconds(window.StartSecond);
                    DateTime localEnd = monday.AddDays(week * 7 + window.EndDay).AddSeconds(window.EndSecond);
                    DateTimeOffset candidateStart = ToUtc(localStart, zone);
                    DateTimeOffset candidateEnd = ToUtc(localEnd, zone).AddSeconds(window.IncludeEndSecond ? 1 : 0);
                    if (candidateStart <= now && candidateStart > start)
                    {
                        start = candidateStart;
                        end = candidateEnd;
                        // Calendar identity is stable across a daylight-saving offset change.
                        key = localStart.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture);
                    }
                    if (candidateStart > now && candidateStart < next) next = candidateStart;
                    if (candidateEnd > now && candidateEnd < next) next = candidateEnd;
                }
            }
            return new ActivityPeriod(key, start, end, next);
        }

        private static DateTimeOffset ToUtc(DateTime local, TimeZoneInfo zone)
        {
            local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
            // Some zones move their clocks at midnight; open at the first valid local minute.
            while (zone.IsInvalidTime(local)) local = local.AddMinutes(1);
            return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone));
        }

        public void Validate()
        {
            if (!Enabled) return;
            if (Windows == null || Windows.Length == 0)
                throw new InvalidOperationException("Weekly activity needs at least one window.");
            for (int i = 0; i < Windows.Length; i++)
            {
                ActivityWeeklyWindow window = Windows[i];
                if (window == null || window.StartDay < 0 || window.StartDay > 6 || window.EndDay < 0 ||
                    window.EndDay > 7 || window.StartSecond < 0 || window.StartSecond >= 86400 ||
                    window.EndSecond < 0 || window.EndSecond >= 86400 ||
                    window.EndDay == 7 && window.EndSecond != 0)
                    throw new InvalidOperationException("Invalid weekly activity window.");
                int start = window.StartDay * 86400 + window.StartSecond;
                int end = window.EndDay * 86400 + window.EndSecond + (window.IncludeEndSecond ? 1 : 0);
                if (end > 7 * 86400) throw new InvalidOperationException("Weekly window cannot extend past next Monday.");
                if (end <= start) throw new InvalidOperationException("Weekly activity end must follow its start.");
                for (int j = 0; j < i; j++)
                {
                    ActivityWeeklyWindow other = Windows[j];
                    if (start < other.EndDay * 86400 + other.EndSecond + (other.IncludeEndSecond ? 1 : 0) && end > other.StartDay * 86400 + other.StartSecond)
                        throw new InvalidOperationException("Weekly activity windows cannot overlap.");
                }
            }
        }

        public static string GrantSuffix(string periodKey) =>
            string.IsNullOrEmpty(periodKey) ? string.Empty : "/period/" + periodKey;
    }
}
