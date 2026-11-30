using System;
using System.Globalization;

namespace Lokas
{
    /// <summary>通用体力存档。按 UTC 时间结算恢复，不依赖 UI 是否打开。</summary>
    public sealed class PowerSaveData : IGameSaveData
    {
        /// <summary>恢复上限：倒计时恢复到该值就停止，UI 的"已满"也按它判断。</summary>
        public const int DefaultMaxAmount = 5;
        public const int DefaultRecoveryIntervalSeconds = 30 * 60;

        /// <summary>
        /// 持有上限的"不限制"值。持有量与恢复量是两个概念：
        /// 持有量可以不设上限（工具 / 活动发放到 999 也不被压回），
        /// 但倒计时恢复仍然只恢复到 <see cref="DefaultMaxAmount"/>。
        /// </summary>
        public const int UnlimitedHoldingMaxAmount = 0;

        private const string AmountKey = "CommonPowerAmount";
        private const string NextRecoveryKey = "CommonPowerNextRecoveryUtc";

        private readonly Func<long> m_UtcNow;
        private readonly TimedRewardSaveData m_TimedRewards;
        private int m_Amount;
        private long m_NextRecoveryUtc;

        public PowerSaveData(int maxAmount = DefaultMaxAmount,
            int recoveryIntervalSeconds = DefaultRecoveryIntervalSeconds, Func<long> utcNow = null,
            int holdingMaxAmount = UnlimitedHoldingMaxAmount, TimedRewardSaveData timedRewards = null)
        {
            if (maxAmount <= 0) throw new ArgumentOutOfRangeException(nameof(maxAmount));
            if (recoveryIntervalSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(recoveryIntervalSeconds));

            m_TimedRewards = timedRewards;
            MaxAmount = maxAmount;
            HoldingMaxAmount = holdingMaxAmount;
            RecoveryIntervalSeconds = recoveryIntervalSeconds;
            m_UtcNow = utcNow ?? (() => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            m_Amount = maxAmount;
        }

        /// <summary>恢复上限（倒计时恢复到此为止；UI"已满"判定也用它）。</summary>
        public int MaxAmount { get; }

        /// <summary>持有上限；<see cref="UnlimitedHoldingMaxAmount"/>(0) 表示不限制持有量。</summary>
        public int HoldingMaxAmount { get; }
        public int RecoveryIntervalSeconds { get; }
        public event Action<int> OnAmountChanged;

        public int Amount
        {
            get
            {
                Refresh();
                return m_Amount;
            }
        }

        public bool IsUnlimited => m_TimedRewards?.IsActive(TimedRewardSaveData.UnlimitedLifeKey) ?? false;
        public long UnlimitedRemainingSeconds => m_TimedRewards?.GetRemainingSeconds(TimedRewardSaveData.UnlimitedLifeKey) ?? 0;
        public bool CanSpend(int value) => value > 0 && (IsUnlimited || Amount >= value);
        public bool IsFull => IsUnlimited || Amount >= MaxAmount;

        internal (int amount, long nextRecovery) CaptureRewardState() => (m_Amount, m_NextRecoveryUtc);
        internal void StageRewardState(int amount, long nextRecovery)
        {
            m_Amount = amount;
            m_NextRecoveryUtc = amount >= MaxAmount ? 0 : nextRecovery;
            Save();
        }
        internal void NotifyRewardChanged()
        {
            if (OnAmountChanged == null) return;
            foreach (Action<int> callback in OnAmountChanged.GetInvocationList())
                try { callback(m_Amount); }
                catch (Exception error) { UnityEngine.Debug.LogException(error); }
        }

        /// <summary>距离下一点恢复的秒数；满体力返回 0。</summary>
        public int RemainingSeconds
        {
            get
            {
                long now = m_UtcNow();
                RefreshRecovery(now);
                return m_Amount >= MaxAmount ? 0 : (int)(m_NextRecoveryUtc - now);
            }
        }

        public void Load()
        {
            // ⚠️ 这里按【持有上限】钳制，不是恢复上限 —— 否则工具 / 活动发放到 999 会被压回 5。
            int storedAmount = PlayerPrefsManager.GetInt(AmountKey, MaxAmount);
            m_Amount = Math.Max(0, HoldingMaxAmount > 0 ? Math.Min(HoldingMaxAmount, storedAmount) : storedAmount);
            m_NextRecoveryUtc = long.TryParse(PlayerPrefsManager.GetString(NextRecoveryKey, "0"),
                NumberStyles.Integer, CultureInfo.InvariantCulture, out long nextRecovery) ? nextRecovery : 0;
            Refresh();
        }

        public void Save()
        {
            PlayerPrefsManager.SetInt(AmountKey, m_Amount);
            PlayerPrefsManager.SetString(NextRecoveryKey, m_NextRecoveryUtc.ToString(CultureInfo.InvariantCulture));
        }

        public void Refresh()
        {
            RefreshRecovery(m_UtcNow());
        }

        /// <summary>
        /// 增加体力：按【持有上限】封顶（默认不限）；达到【恢复上限】时清空恢复计时。
        /// </summary>
        public void Add(int value)
        {
            if (value <= 0) return;

            long now = m_UtcNow();
            RefreshRecovery(now);
            int previousAmount = m_Amount;
            int room = HoldingMaxAmount > 0 ? HoldingMaxAmount - m_Amount : int.MaxValue - m_Amount;
            m_Amount += Math.Min(value, Math.Max(0, room));
            if (m_Amount == previousAmount) return;

            if (m_Amount >= MaxAmount) m_NextRecoveryUtc = 0;
            Persist(previousAmount);
        }

        /// <summary>先结算恢复再消费。未满时继续消费不重置已有恢复进度。</summary>
        public bool Spend(int value)
        {
            if (value <= 0) return false;

            long now = m_UtcNow();
            RefreshRecovery(now);
            if (IsUnlimited) return true;
            if (m_Amount < value) return false;

            int previousAmount = m_Amount;
            m_Amount -= value;
            if (previousAmount >= MaxAmount) m_NextRecoveryUtc = now + RecoveryIntervalSeconds;
            Persist(previousAmount);
            return true;
        }

        internal (int amount, long nextRecovery) PreviewRewardState() => CalculateRecovery(m_UtcNow());

        private (int amount, long nextRecovery) CalculateRecovery(long now)
        {
            int amount = m_Amount;
            long next = m_NextRecoveryUtc;
            if (amount >= MaxAmount) next = 0;
            else if (next <= 0 || next > now + RecoveryIntervalSeconds)
                next = now + RecoveryIntervalSeconds;
            else if (now >= next)
            {
                long recovered = 1 + (now - next) / RecoveryIntervalSeconds;
                int gained = (int)Math.Min(recovered, MaxAmount - amount);
                amount += gained;
                next = amount >= MaxAmount ? 0 : next + gained * (long)RecoveryIntervalSeconds;
            }
            return (amount, next);
        }

        private void RefreshRecovery(long now)
        {
            int previousAmount = m_Amount;
            long previousRecovery = m_NextRecoveryUtc;
            (m_Amount, m_NextRecoveryUtc) = CalculateRecovery(now);
            if (m_Amount != previousAmount || m_NextRecoveryUtc != previousRecovery)
                Persist(previousAmount);
        }

        private void Persist(int previousAmount)
        {
            Save();
            PlayerPrefsManager.Save();
            if (m_Amount != previousAmount) OnAmountChanged?.Invoke(m_Amount);
        }
    }
}
