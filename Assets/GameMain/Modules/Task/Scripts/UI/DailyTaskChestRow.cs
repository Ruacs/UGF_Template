using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    public sealed class DailyTaskChestRow : MonoBehaviour
    {
        [SerializeField] private TMP_Text m_Threshold;
        [SerializeField] private GameObject m_Closed;
        [SerializeField] private GameObject m_Opened;
        [SerializeField] private GameObject m_Light;
        [SerializeField] private Button m_ClaimButton;
        [SerializeField] private RewardTooltipView m_Tooltip;

        private Action<int> m_Claim;
        private DailyTaskService m_Daily;
        private int m_Index;

        private void Awake() => m_ClaimButton.AddSafeClick(OnClick);

        public void Bind(DailyTaskService daily, int index, Action<int> claim)
        {
            m_Claim = claim;
            m_Daily = daily;
            m_Index = index;
            m_Threshold.text = daily.GetThreshold(index).ToString();
            bool claimed = daily.IsClaimed(index);
            m_Closed.SetActive(!claimed);
            m_Opened.SetActive(claimed);
            m_Light.SetActive(daily.CanClaim(index));
            m_Tooltip.HideImmediate();
        }

        private void OnClick()
        {
            if (m_Daily.CanClaim(m_Index)) m_Claim(m_Index);
            else m_Tooltip.Show(m_Daily.GetReward(m_Index).Entries, (RectTransform)transform);
        }
    }
}
