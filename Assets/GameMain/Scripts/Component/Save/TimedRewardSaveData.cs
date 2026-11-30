using System;
using System.Globalization;

namespace Lokas
{
    /// <summary>公共限时权益。UTC 到期时间包含离线时间；重复领取只叠加时长。</summary>
    public sealed class TimedRewardSaveData : IGameSaveData
    {
        public const string UnlimitedLifeKey = "effect.unlimited_life";
        public const string TrophyDoubleKey = "effect.win_trophy_x2";
        private const string SavePrefix = "CommonTimedReward.";
        private readonly Func<long> m_UtcNow;
        private long? m_TrophyCountdownHeldSince;
        internal long UnlimitedLifeEnd;
        internal long TrophyDoubleEnd;

        public TimedRewardSaveData(Func<long> utcNow = null) =>
            m_UtcNow = utcNow ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        public long GetEndUtc(string key) => key == UnlimitedLifeKey ? UnlimitedLifeEnd :
            key == TrophyDoubleKey ? TrophyDoubleEnd : 0;
        public long GetRemainingSeconds(string key) => key == TrophyDoubleKey && IsTrophyCountdownHeld
            ? 0 : Math.Max(0, GetEndUtc(key) - m_UtcNow());
        public bool IsActive(string key) => GetRemainingSeconds(key) > 0;
        public int VictoryTrophyMultiplier => IsActive(TrophyDoubleKey) ? 2 : 1;
        public int SnapshotVictoryTrophies(int baseAmount) => checked(baseAmount * VictoryTrophyMultiplier);
        public static bool IsSupported(string key) => key == UnlimitedLifeKey || key == TrophyDoubleKey;

        internal long Extend(long previousEnd, int seconds) => checked(Math.Max(m_UtcNow(), previousEnd) + seconds);

        internal bool IsTrophyCountdownHeld => m_TrophyCountdownHeldSince.HasValue;

        internal bool TryHoldTrophyCountdown()
        {
            long now = m_UtcNow();
            if (IsTrophyCountdownHeld || TrophyDoubleEnd > now) return false;
            m_TrophyCountdownHeldSince = now;
            return true;
        }

        internal long ExtendTrophyDouble(long previousEnd, int seconds) =>
            checked(Math.Max(m_TrophyCountdownHeldSince ?? m_UtcNow(), previousEnd) + seconds);

        internal void ReleaseTrophyCountdown()
        {
            if (!m_TrophyCountdownHeldSince.HasValue) return;
            long heldSince = m_TrophyCountdownHeldSince.Value;
            m_TrophyCountdownHeldSince = null;
            long elapsed = m_UtcNow() - heldSince;
            if (elapsed <= 0 || TrophyDoubleEnd <= heldSince) return;

            // The grant already persisted an expiry. Restarting before presentation completes still keeps the reward.
            TrophyDoubleEnd = checked(TrophyDoubleEnd + elapsed);
            Write(TrophyDoubleKey, TrophyDoubleEnd);
            PlayerPrefsManager.Save();
        }

        public void Load()
        {
            UnlimitedLifeEnd = Read(UnlimitedLifeKey);
            TrophyDoubleEnd = Read(TrophyDoubleKey);
        }
        public void Save()
        {
            Write(UnlimitedLifeKey, UnlimitedLifeEnd);
            Write(TrophyDoubleKey, TrophyDoubleEnd);
        }
        private static long Read(string key) => long.TryParse(PlayerPrefsManager.GetString(SavePrefix + key, "0"),
            NumberStyles.Integer, CultureInfo.InvariantCulture, out long value) ? Math.Max(0, value) : 0;
        private static void Write(string key, long value) => PlayerPrefsManager.SetString(SavePrefix + key,
            value.ToString(CultureInfo.InvariantCulture));
    }
}
