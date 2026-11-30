using System;
using System.Globalization;

namespace Lokas
{
    public readonly struct ShopClaimState
    {
        public readonly bool Available;
        public readonly int RemainingSeconds;
        public readonly string GrantId;
        public readonly int Sequence;
        public ShopClaimState(bool available, int seconds, string grantId, int sequence = 0)
        { Available = available; RemainingSeconds = seconds; GrantId = grantId; Sequence = sequence; }
    }

    /// <summary>领取资格来自已提交的奖励回执。冷却游标只是加速索引，丢失时可从回执恢复。</summary>
    public static class ShopClaimSchedule
    {
        public static string CursorKey(ShopItemConfigSO item) => "Shop.ClaimCursor." + item.GetClaimRecordKey();

        public static ShopClaimState Evaluate(ShopItemConfigSO item, DateTimeOffset now,
            Func<string, long?> receiptTime, int cursor = 0, int legacyDailyCount = 0)
        {
            string prefix = "Shop.Claim." + item.GetClaimRecordKey() + ".";
            if (item.claimPolicy == ShopClaimPolicy.Daily)
            {
                string day = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
                int used = Math.Max(0, legacyDailyCount);
                while (used < item.dailyClaimLimit && receiptTime(prefix + "Daily." + day + "." + (used + 1)).HasValue) used++;
                bool available = used < item.dailyClaimLimit;
                int seconds = available ? 0 : (int)Math.Ceiling((now.Date.AddDays(1) - now.DateTime).TotalSeconds);
                return new ShopClaimState(available, seconds, prefix + "Daily." + day + "." + (used + 1));
            }
            if (item.claimPolicy == ShopClaimPolicy.Cooldown)
            {
                int sequence = Math.Max(0, cursor);
                while (sequence < int.MaxValue && receiptTime(prefix + "Cooldown." + (sequence + 1)).HasValue) sequence++;
                long? last = sequence > 0 ? receiptTime(prefix + "Cooldown." + sequence) : null;
                double remaining = last.HasValue
                    ? item.claimCooldownSeconds - (now.UtcDateTime.Ticks - last.Value) / (double)TimeSpan.TicksPerSecond : 0;
                int seconds = (int)Math.Min(int.MaxValue, Math.Max(0, Math.Ceiling(remaining)));
                return new ShopClaimState(seconds == 0 && sequence < int.MaxValue, seconds,
                    prefix + "Cooldown." + ((long)sequence + 1), sequence + (sequence < int.MaxValue ? 1 : 0));
            }
            return new ShopClaimState(true, 0, null);
        }

        public static string FormatCountdown(int seconds)
        {
            if (NumberFormatUtil.UsesUnifiedTimeUnits)
                return NumberFormatUtil.FormatTimeUnits(seconds, includeSeconds: seconds < 3600);
            return seconds >= 3600 ? $"{seconds / 3600}h {(seconds % 3600) / 60:00}m"
                : $"{seconds / 60}m {seconds % 60:00}s";
        }
    }
}
