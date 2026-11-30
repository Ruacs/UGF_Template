using System;
using System.Collections.Generic;

namespace Lokas
{
    /// <summary>为一次奖励批次预计算公共余额/权益；由 SaveDataStore 与游戏道具、回执一起提交。</summary>
    internal sealed class CommonRewardTransaction
    {
        internal const string LifeKey = "currency.life";
        private readonly PowerSaveData m_Power;
        private readonly TimedRewardSaveData m_Timed;
        private readonly (int amount, long nextRecovery) m_PreviousPower;
        private readonly long m_PreviousLifeEnd, m_PreviousTrophyEnd;
        private int m_NextPower;
        private readonly long m_NextRecovery;
        private long m_NextLifeEnd, m_NextTrophyEnd;
        private bool m_PowerChanged, m_TimedChanged;

        private CommonRewardTransaction(SaveDataStore store)
        {
            if (store == null) throw new InvalidOperationException("Save data is unavailable.");
            m_Power = store.Get<PowerSaveData>();
            m_Timed = store.Get<TimedRewardSaveData>();
            m_PreviousPower = m_Power.CaptureRewardState();
            var recovered = m_Power.PreviewRewardState();
            m_NextPower = recovered.amount;
            m_NextRecovery = recovered.nextRecovery;
            m_NextLifeEnd = m_PreviousLifeEnd = m_Timed.UnlimitedLifeEnd;
            m_NextTrophyEnd = m_PreviousTrophyEnd = m_Timed.TrophyDoubleEnd;
        }

        internal static bool IsCommon(string key) => key == "currency.money" || key == LifeKey || TimedRewardSaveData.IsSupported(key);

        internal static CommonRewardTransaction Prepare(SaveDataStore store, IReadOnlyList<QuantityReward> rewards)
        {
            var plan = new CommonRewardTransaction(store);
            if (rewards == null) return plan;
            foreach (var reward in rewards)
            {
                if (reward.GameMode != GameMode.None) continue;
                if (reward.Amount <= 0 || !IsCommon(reward.ResourceKey))
                    throw new InvalidOperationException("Unsupported common reward: " + reward.ResourceKey);
                switch (reward.ResourceKey)
                {
                    case LifeKey:
                        plan.m_NextPower = checked(plan.m_NextPower + reward.Amount);
                        if (plan.m_Power.HoldingMaxAmount > 0)
                            plan.m_NextPower = Math.Min(plan.m_NextPower, plan.m_Power.HoldingMaxAmount);
                        plan.m_PowerChanged = true;
                        break;
                    case TimedRewardSaveData.UnlimitedLifeKey:
                        plan.m_NextLifeEnd = plan.m_Timed.Extend(plan.m_NextLifeEnd, reward.Amount);
                        plan.m_TimedChanged = true;
                        break;
                    case TimedRewardSaveData.TrophyDoubleKey:
                        plan.m_NextTrophyEnd = plan.m_Timed.ExtendTrophyDouble(plan.m_NextTrophyEnd, reward.Amount);
                        plan.m_TimedChanged = true;
                        break;
                }
            }
            return plan;
        }

        internal void Stage()
        {
            if (m_PowerChanged) m_Power.StageRewardState(m_NextPower, m_NextRecovery);
            if (!m_TimedChanged) return;
            m_Timed.UnlimitedLifeEnd = m_NextLifeEnd;
            m_Timed.TrophyDoubleEnd = m_NextTrophyEnd;
            m_Timed.Save();
        }
        internal void Rollback()
        {
            if (m_PowerChanged) m_Power.StageRewardState(m_PreviousPower.amount, m_PreviousPower.nextRecovery);
            if (!m_TimedChanged) return;
            m_Timed.UnlimitedLifeEnd = m_PreviousLifeEnd;
            m_Timed.TrophyDoubleEnd = m_PreviousTrophyEnd;
            m_Timed.Save();
        }
        internal void Notify()
        {
            if (m_PowerChanged || m_NextLifeEnd != m_PreviousLifeEnd) m_Power.NotifyRewardChanged();
        }
    }
}
