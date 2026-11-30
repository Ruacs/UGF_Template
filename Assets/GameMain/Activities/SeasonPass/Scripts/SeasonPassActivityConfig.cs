using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Lokas.Activities.SeasonPass
{
    [Serializable]
    public sealed class SeasonPassTierDefinition
    {
        [SerializeField] private int m_Tier;
        [SerializeField] private int m_RequiredCharge;
        [SerializeField] private SeasonPassRewardDefinition m_FreeReward;
        [SerializeField] private SeasonPassRewardDefinition m_PremiumReward;
        public int Tier => m_Tier;
        public int RequiredCharge => m_RequiredCharge;
        public SeasonPassRewardDefinition FreeReward => m_FreeReward;
        public SeasonPassRewardDefinition PremiumReward => m_PremiumReward;
        public IReadOnlyList<RewardEntry> FreeRewards => m_FreeReward != null ? m_FreeReward.Entries : Array.Empty<RewardEntry>();
        public IReadOnlyList<RewardEntry> PremiumRewards => m_PremiumReward != null ? m_PremiumReward.Entries : Array.Empty<RewardEntry>();

        public SeasonPassTierDefinition(int tier, int requiredCharge, SeasonPassRewardDefinition freeReward,
            SeasonPassRewardDefinition premiumReward = null)
        {
            m_Tier = tier;
            m_RequiredCharge = requiredCharge;
            m_FreeReward = freeReward;
            m_PremiumReward = premiumReward;
        }

        internal void Validate(int expectedTier)
        {
            if (m_Tier != expectedTier)
                throw new InvalidOperationException($"Season pass tiers must be sequential. Expected {expectedTier}, got {m_Tier}.");
            if (m_RequiredCharge < 0)
                throw new InvalidOperationException($"Season pass tier {m_Tier} required charge cannot be negative.");
            if (m_FreeReward != null) m_FreeReward.ValidateEntries();
            if (m_PremiumReward != null) m_PremiumReward.ValidateEntries();
        }

#if UNITY_EDITOR
        public void SetRewardAssets(SeasonPassRewardDefinition free, SeasonPassRewardDefinition premium)
        {
            m_FreeReward = free;
            m_PremiumReward = premium;
        }
#endif
    }

    [CreateAssetMenu(fileName = "SeasonPassActivityConfig", menuName = "GF/Activity/Season Pass/Config")]
    public sealed class SeasonPassActivityConfig : ScriptableObject
    {
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss zzz";

        [Tooltip("期次存档 ID。调整当前档期的日期时请保留原值。")]
        [SerializeField] private string m_PassId = "season_pass_default";
        [SerializeField] private string m_DisplayName = "Season Pass";
        [SerializeField] private string m_EntryLabel = "PASS";
        [Tooltip("开始时间（含）。格式：" + DateFormat + "，例如 2026-11-01 00:00:00 +08:00。")]
        [SerializeField] private string m_StartDate;
        [Tooltip("结束时间（不含）。格式：" + DateFormat + "，例如 2026-12-01 00:00:00 +08:00。")]
        [SerializeField] private string m_EndDate;
        [SerializeField] private int m_UnlockLevel = 50;
        [SerializeField] private int m_ChargePerCompletedLevel = 1;
        [SerializeField] private bool m_EditorAlwaysUnlocked = true;
        [SerializeField] private SeasonPassTierDefinition[] m_Tiers = Array.Empty<SeasonPassTierDefinition>();

        public string PassId => m_PassId;
        public string DisplayName => m_DisplayName;
        /// <summary>首页通用入口使用的短标签，不承担活动正文的本地化职责。</summary>
        public string EntryLabel => m_EntryLabel;
        public int UnlockLevel => m_UnlockLevel;
        public int ChargePerCompletedLevel => m_ChargePerCompletedLevel;
        public bool EditorAlwaysUnlocked => m_EditorAlwaysUnlocked;
        public IReadOnlyList<SeasonPassTierDefinition> Tiers => m_Tiers;
        public DateTimeOffset StartUtc => ReadUtc(m_StartDate, "Start Date");
        public DateTimeOffset EndUtc => ReadUtc(m_EndDate, "End Date");

        private static DateTimeOffset ReadUtc(string date, string fieldName)
        {
            if (DateTimeOffset.TryParseExact(date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
                return parsed.ToUniversalTime();

            throw new InvalidOperationException($"Season pass {fieldName} must use '{DateFormat}'. Received '{date}'.");
        }

        public bool IsActiveAt(DateTimeOffset utcNow)
        {
            DateTimeOffset now = utcNow.ToUniversalTime();
            return now >= StartUtc && now < EndUtc;
        }

        public SeasonPassTierDefinition GetTier(int tier)
        {
            if (tier <= 0 || tier > m_Tiers.Length) return null;
            SeasonPassTierDefinition result = m_Tiers[tier - 1];
            return result != null && result.Tier == tier ? result : null;
        }

        public void ValidateConfiguration()
        {
            ActivityContract.RequireId(m_PassId, nameof(m_PassId));
            if (string.IsNullOrWhiteSpace(m_DisplayName)) throw new InvalidOperationException("Season pass display name is required.");
            if (string.IsNullOrWhiteSpace(m_EntryLabel)) throw new InvalidOperationException("Season pass entry label is required.");
            if (EndUtc <= StartUtc) throw new InvalidOperationException("Season pass end time must be after start time.");
            if (m_UnlockLevel < 0) throw new InvalidOperationException("Season pass unlock level cannot be negative.");
            if (m_ChargePerCompletedLevel <= 0 || m_ChargePerCompletedLevel > int.MaxValue / SeasonPassSnapshot.BonusBankRequiredProgress)
                throw new InvalidOperationException("Season pass charge per completed level is outside the supported range.");
            if (m_Tiers == null || m_Tiers.Length == 0) throw new InvalidOperationException("Season pass needs at least one tier.");

            long totalRequiredCharge = 0;
            for (int i = 0; i < m_Tiers.Length; i++)
            {
                if (m_Tiers[i] == null) throw new InvalidOperationException($"Season pass tier {i + 1} is null.");
                m_Tiers[i].Validate(i + 1);
                totalRequiredCharge += m_Tiers[i].RequiredCharge;
                if (totalRequiredCharge > int.MaxValue)
                    throw new InvalidOperationException("Season pass total required charge exceeds the supported range.");
            }
        }

#if UNITY_EDITOR
        public void SetInstallationData(string passId, string displayName, string startDate, string endDate,
            int unlockLevel, int chargePerCompletedLevel, bool editorAlwaysUnlocked, SeasonPassTierDefinition[] tiers,
            string entryLabel = "PASS")
        {
            m_PassId = passId;
            m_DisplayName = displayName;
            m_EntryLabel = entryLabel;
            m_StartDate = startDate;
            m_EndDate = endDate;
            m_UnlockLevel = unlockLevel;
            m_ChargePerCompletedLevel = chargePerCompletedLevel;
            m_EditorAlwaysUnlocked = editorAlwaysUnlocked;
            m_Tiers = tiers ?? Array.Empty<SeasonPassTierDefinition>();
        }
#endif
    }
}
