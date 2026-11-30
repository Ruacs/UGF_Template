using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;

namespace Lokas.Activities.WinStreak.UI
{
    /// <summary>活动结束/完成弹窗。</summary>
    public sealed class WinStreakEndUIPanel : UGuiForm
    {
        [SerializeField] private TMP_Text m_Title;
        [SerializeField] private TMP_Text m_Summary;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private Button m_HeaderCloseButton;
        [SerializeField] private TMP_Text m_Countdown;
        private float m_NextRefreshAt;
        private WinStreakActivityModule m_Module;
        private ActivityEndPageNotice m_EndNotice;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
            if (m_HeaderCloseButton != null) m_HeaderCloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            var arguments = (userData as ActivityPageUserData)?.Request.Arguments as ActivityEndPageArguments;
            m_EndNotice = arguments?.Notice;
            m_Module = (userData as ActivityPageUserData)?.Request.Arguments as WinStreakActivityModule;
            if (arguments?.Module is WinStreakActivityModule module) m_Module = module;
            if (m_Module == null) GameEntry.Activities?.TryGetModule(WinStreakActivityModule.Id, out m_Module);
            base.OnOpen(userData);
            Refresh();
            if (arguments != null) arguments.ConfirmShownAsync().Forget(Debug.LogException);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_Module = null;
            m_EndNotice = null;
            base.OnClose(isShutdown, userData);
        }

        private void Update()
        {
            if (m_Module == null || Time.unscaledTime < m_NextRefreshAt) return;
            m_NextRefreshAt = Time.unscaledTime + 1f;
            RefreshCountdown();
        }

        private void RefreshCountdown()
        {
            if (m_Module == null || m_Countdown == null) return;
            DateTimeOffset endUtc = m_EndNotice != null
                ? DateTimeOffset.FromUnixTimeSeconds(m_EndNotice.endUtcUnixSeconds) : m_Module.GetSnapshot().EndUtc;
            TimeSpan remaining = endUtc - DateTimeOffset.UtcNow;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            m_Countdown.SetText(NumberFormatUtil.UsesUnifiedTimeUnits
                ? NumberFormatUtil.FormatTimeUnits((long)remaining.TotalSeconds, showZeroHours: true)
                : string.Format("{0:00}:{1:00}:{2:00}", (int)remaining.TotalHours, remaining.Minutes, remaining.Seconds));
        }

        private void Refresh()
        {
            if (m_Module == null) return;
            WinStreakSnapshot snapshot = m_Module.GetSnapshot();
            if (m_Title != null) m_Title.SetText(GameEntry.Localization != null
                ? GameEntry.Localization.GetString(LocalizationKeys.WinStreak_Rules_Title) : snapshot.DisplayName);
            RefreshCountdown();
        }

#if UNITY_EDITOR
        public void BindSerializedReferences(TMP_Text title, TMP_Text summary, Button closeButton,
            Button headerCloseButton, TMP_Text countdown)
        {
            m_Title = title;
            m_Summary = summary;
            m_CloseButton = closeButton;
            m_HeaderCloseButton = headerCloseButton;
            m_Countdown = countdown;
        }
#endif
    }
}
