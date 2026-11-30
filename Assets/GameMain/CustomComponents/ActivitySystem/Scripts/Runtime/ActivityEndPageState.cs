using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Cysharp.Threading.Tasks;

namespace Lokas
{
    [Serializable]
    internal sealed class ActivityEndPageNotice
    {
        public string periodKey;
        public long endUtcUnixSeconds;
        public string summary;
    }

    /// <summary>随所属活动存档保存；只补弹玩家实际经历过的开放期。</summary>
    [Serializable]
    internal sealed class ActivityEndPageState
    {
        public bool initialized;
        public ActivityEndPageNotice observed;
        public bool observedEnded;
        public List<ActivityEndPageNotice> pending = new List<ActivityEndPageNotice>();

        public bool Observe(ActivityPeriod period, DateTimeOffset now, bool unlocked, string summary,
            string legacyPeriodKey, Func<DateTimeOffset, ActivityPeriod> resolvePeriod)
        {
            pending ??= new List<ActivityEndPageNotice>();
            bool changed = false;
            // Unity 会把空的内联可序列化对象读回为默认实例，不能只用 null 判断。
            if (observed != null && string.IsNullOrEmpty(observed.periodKey)) observed = null;
            // 旧周活动存档已记录经历过的期次；在业务重置前保留其结束提示。
            if (!initialized && observed == null && unlocked && !string.IsNullOrEmpty(legacyPeriodKey))
            {
                ActivityPeriod previous = period;
                if (legacyPeriodKey != period.Key && DateTime.TryParseExact(legacyPeriodKey,
                    "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime localStart))
                {
                    localStart = DateTime.SpecifyKind(localStart, DateTimeKind.Unspecified);
                    while (TimeZoneInfo.Local.IsInvalidTime(localStart)) localStart = localStart.AddMinutes(1);
                    previous = resolvePeriod(new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(localStart)).AddSeconds(1));
                }
                if (previous.Key == legacyPeriodKey)
                {
                    observed = CreateNotice(previous, summary);
                    changed = true;
                }
            }
            if (!initialized) { initialized = true; changed = true; }

            if (observed != null && !observedEnded && now.ToUnixTimeSeconds() >= observed.endUtcUnixSeconds)
            {
                observedEnded = true;
                pending.Add(observed);
                changed = true;
            }

            if (unlocked && period.Contains(now))
            {
                string key = PeriodKey(period);
                if (observed == null || observed.periodKey != key)
                {
                    observed = CreateNotice(period, summary);
                    observedEnded = false;
                    changed = true;
                }
                else if (!observedEnded && observed.summary != summary)
                {
                    observed.summary = summary;
                    changed = true;
                }
            }
            return changed;
        }

        public UniTask<ActivityUiOpenResult> OpenAsync(IActivityContext context, object module,
            Func<UniTask> save, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pending == null || pending.Count == 0)
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Unavailable));
            ActivityEndPageNotice notice = pending[0];
            return context.UI.OpenAsync(new ActivityPageRequest("end", arguments:
                new ActivityEndPageArguments(module, notice, () =>
                    cancellationToken.IsCancellationRequested || context.LifetimeToken.IsCancellationRequested
                        ? UniTask.CompletedTask : ConfirmShownAsync(notice, save))), cancellationToken);
        }

        private async UniTask ConfirmShownAsync(ActivityEndPageNotice notice, Func<UniTask> save)
        {
            int index = pending.IndexOf(notice);
            if (index < 0) return;
            pending.RemoveAt(index);
            try { await save(); }
            catch
            {
                pending.Insert(Math.Min(index, pending.Count), notice);
                throw;
            }
        }

        private static string PeriodKey(ActivityPeriod period) => period.Key ??
            "fixed/" + period.StartUtc.ToUnixTimeSeconds() + "/" + period.EndUtc.ToUnixTimeSeconds();

        private static ActivityEndPageNotice CreateNotice(ActivityPeriod period, string summary) =>
            new ActivityEndPageNotice
            {
                periodKey = PeriodKey(period), endUtcUnixSeconds = period.EndUtc.ToUnixTimeSeconds(), summary = summary
            };
    }

    /// <summary>只有页面实际 OnOpen 后才确认；加载失败、取消和仅发出加载请求均不消费提示。</summary>
    internal sealed class ActivityEndPageArguments
    {
        public object Module { get; }
        public ActivityEndPageNotice Notice { get; }
        private readonly Func<UniTask> m_ConfirmShown;

        public ActivityEndPageArguments(object module, ActivityEndPageNotice notice, Func<UniTask> confirmShown)
        {
            Module = module;
            Notice = notice;
            m_ConfirmShown = confirmShown;
        }

        public UniTask ConfirmShownAsync() => m_ConfirmShown();
    }
}
