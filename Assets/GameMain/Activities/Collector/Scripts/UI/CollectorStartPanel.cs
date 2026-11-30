using System;
using System.Threading;
using Cysharp.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Collector.UI
{
    public sealed class CollectorStartPanel : UGuiForm
    {
        [SerializeField] private TMP_Text m_Countdown;
        [SerializeField] private Button m_StartButton;
        [SerializeField] private Button m_CloseButton;

        private CollectorActivityModule m_Module;
        private CancellationTokenSource m_OpenLifetime;
        private DateTimeOffset m_EndUtc;
        private float m_NextCountdownRefresh;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_StartButton.AddSafeClickWithSound(OnClickStart);
            m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            var arguments = ActivityStartPageArguments.FromUserData(userData);
            m_Module = arguments?.Module as CollectorActivityModule;
            m_OpenLifetime = CancellationTokenSource.CreateLinkedTokenSource(this.GetCancellationTokenOnDestroy());
            m_EndUtc = m_Module?.GetSnapshot().EndUtc ?? DateTimeOffset.MinValue;
            m_NextCountdownRefresh = Time.unscaledTime + 1f;
            base.OnOpen(userData);
            m_StartButton.interactable = m_Module != null;
            RefreshCountdown();
            arguments?.ConfirmShownAsync(this).Forget(Debug.LogException);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_OpenLifetime?.Cancel();
            m_OpenLifetime?.Dispose();
            m_OpenLifetime = null;
            m_Module = null;
            base.OnClose(isShutdown, userData);
        }

        private void Update()
        {
            if (m_Module == null || Time.unscaledTime < m_NextCountdownRefresh) return;
            m_NextCountdownRefresh = Time.unscaledTime + 1f;
            if (DateTimeOffset.UtcNow >= m_EndUtc)
            {
                if (Available) Close();
                return;
            }
            RefreshCountdown();
        }

        private void RefreshCountdown()
        {
            if (m_Module != null)
                m_Countdown.SetText(ActivityEntryLauncher.FormatCountdown(m_EndUtc - DateTimeOffset.UtcNow));
        }

        private void OnClickStart()
        {
            if (m_Module == null || m_OpenLifetime == null || DateTimeOffset.UtcNow >= m_EndUtc) return;
            m_StartButton.interactable = false;
            OpenMainAsync(m_Module, m_OpenLifetime.Token).Forget(Debug.LogException);
        }

        private async UniTask OpenMainAsync(CollectorActivityModule module, CancellationToken token)
        {
            bool opened = false;
            try
            {
                await module.OpenMainAsync(token);
                opened = true;
                if (!token.IsCancellationRequested && Available) Close();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            finally
            {
                if (!opened && !token.IsCancellationRequested)
                    m_StartButton.interactable = true;
            }
        }
    }
}
