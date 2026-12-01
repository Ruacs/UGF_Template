using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    public sealed class TaskUIPanel : UGuiForm
    {
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private TMP_Text m_Points;
        [SerializeField] private TMP_Text m_Countdown;
        [SerializeField] private Image m_PointsFill;
        [SerializeField] private ScrollRect m_Scroll;
        [SerializeField] private RectTransform m_TaskRows;
        [SerializeField] private RectTransform m_ChestRows;
        [SerializeField] private DailyTaskRow m_TaskTemplate;
        [SerializeField] private List<DailyTaskChestRow> m_Chests = new();
        [SerializeField] private GameObject m_NoRewards;

        private readonly List<DailyTaskRow> m_Tasks = new();
        private DailyTaskService m_Daily;
        private DateTime m_ResetTime;
        private int m_CountdownSeconds = -1;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_CloseButton.AddSafeClick(ClosePage);
        }

        protected override void OnOpen(object userData)
        {
            if (GameEntry.Task is not { IsUnlocked: true } tasks)
                throw new InvalidOperationException("Daily tasks must be unlocked before opening TaskUIPanel.");

            base.OnOpen(userData);
            tasks.CheckDailyRefresh();
            m_Daily = tasks.Daily;
            m_Daily.Changed += Refresh;
            Refresh();
            Canvas.ForceUpdateCanvases();
            m_Scroll.StopMovement();
            m_Scroll.verticalNormalizedPosition = 1;
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);
            if (m_Daily != null) RefreshCountdown();
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_Daily != null) Refresh();
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            if (m_Daily != null)
            {
                m_Daily.Changed -= Refresh;
                m_Daily = null;
            }
            base.OnClose(isShutdown, userData);
        }

        private void Refresh()
        {
            int maximum = 0;
            foreach (var task in m_Daily.Tasks.AllTasks.Values) maximum += task.RawData.rewardPoints;
            if (m_Daily.ChestCount > 0) maximum = m_Daily.GetThreshold(m_Daily.ChestCount - 1);
            m_Points.text = $"<color=#5bc100>{m_Daily.Points}</color>/{maximum}";
            m_PointsFill.fillAmount = maximum == 0 ? 0 : Mathf.Clamp01((float)m_Daily.Points / maximum);
            m_ResetTime = DateTime.ParseExact(m_Daily.Tasks.DailyGroupDate, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(1);
            m_CountdownSeconds = -1;
            RefreshCountdown();

            int index = 0;
            foreach (var task in m_Daily.Tasks.AllTasks.Values)
            {
                var row = GetRow(m_Tasks, index, m_TaskTemplate, m_TaskRows);
                row.Bind(task);
                row.gameObject.SetActive(true);
                index++;
            }
            for (int i = index; i < m_Tasks.Count; i++) m_Tasks[i].gameObject.SetActive(false);

            for (int i = 0; i < m_Daily.ChestCount; i++)
            {
                var row = GetRow(m_Chests, i, m_Chests[m_Chests.Count - 1], m_ChestRows);
                row.Bind(m_Daily, i, ClaimChest);
                row.gameObject.SetActive(true);
                var bar = m_PointsFill.rectTransform;
                float x = Mathf.Lerp(bar.rect.xMin, bar.rect.xMax, (float)m_Daily.GetThreshold(i) / maximum);
                var position = row.transform.localPosition;
                position.x = m_ChestRows.InverseTransformPoint(bar.TransformPoint(new Vector3(x, 0, 0))).x;
                row.transform.localPosition = position;
            }
            for (int i = m_Daily.ChestCount; i < m_Chests.Count; i++) m_Chests[i].gameObject.SetActive(false);
            m_NoRewards.SetActive(m_Daily.ChestCount == 0);
        }

        private void RefreshCountdown()
        {
            int seconds = Mathf.Max(0, (int)(m_ResetTime - DateTime.Now).TotalSeconds);
            if (seconds == m_CountdownSeconds) return;
            m_CountdownSeconds = seconds;
            m_Countdown.text = $"{seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00}";
        }

        private static T GetRow<T>(List<T> rows, int index, T template, Transform parent) where T : MonoBehaviour
        {
            if (index == rows.Count) rows.Add(Instantiate(template, parent));
            return rows[index];
        }

        private void ClaimChest(int index)
        {
            PlayUISound(SoundId.UI_Click);
            if (!m_Daily.ClaimChest(index, out string reason))
            {
                Debug.LogWarning($"Daily task reward {index} could not be claimed: {reason}");
                PromptUIPanel.ShowToast(GameEntry.Localization.GetString(LocalizationKeys.Activity_Unavailable));
                return;
            }

            PromptUIPanel.ShowToast(GameEntry.Localization.GetString(LocalizationKeys.Activity_RewardClaimed));
        }

        private void ClosePage()
        {
            PlayUISound(SoundId.UI_Close);
            Close();
        }
    }
}
