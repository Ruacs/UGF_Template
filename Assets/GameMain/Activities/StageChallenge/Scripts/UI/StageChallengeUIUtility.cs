using System;

namespace Lokas.Activities.StageChallenge.UI
{
    internal static class StageChallengeUIUtility
    {
        public static StageChallengeActivityModule ResolveModule(object userData)
        {
            StageChallengeActivityModule module =
                (userData as ActivityPageUserData)?.Request.Arguments as StageChallengeActivityModule;
            if (module == null)
                GameEntry.Activities?.TryGetModule(StageChallengeActivityModule.Id, out module);
            return module;
        }

        public static string FormatCountdown(TimeSpan remaining)
        {
            if (NumberFormatUtil.UsesUnifiedTimeUnits) return NumberFormatUtil.FormatTimeUnits((long)remaining.TotalSeconds, showZeroHours: true);
            if (remaining <= TimeSpan.Zero) return "00:00:00";
            return remaining.TotalDays >= 1
                ? string.Format("{0}d {1:00}:{2:00}:{3:00}", remaining.Days, remaining.Hours,
                    remaining.Minutes, remaining.Seconds)
                : string.Format("{0:00}:{1:00}:{2:00}", remaining.Hours, remaining.Minutes,
                    remaining.Seconds);
        }
    }
}
