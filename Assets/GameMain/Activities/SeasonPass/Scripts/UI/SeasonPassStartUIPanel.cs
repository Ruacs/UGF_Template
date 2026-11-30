using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    public sealed class SeasonPassStartUIPanel : UGuiForm
    {
        [SerializeField] private Button m_NextButton;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private CountdownView m_Countdown;

        private SeasonPassActivityModule m_Module;
        private int m_OpenVersion;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_NextButton.AddSafeClickWithSound(OnNextClicked);
            m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            m_OpenVersion++;
            var arguments = ActivityStartPageArguments.FromUserData(userData);
            m_Module = arguments?.Module as SeasonPassActivityModule
                ?? (userData as ActivityPageUserData)?.Request.Arguments as SeasonPassActivityModule;
            if (m_Module == null)
                GameEntry.Activities?.TryGetModule(SeasonPassActivityModule.Id, out m_Module);

            m_NextButton.interactable = m_Module != null;
            if (m_Module != null)
                m_Countdown.SetEndTime(m_Module.GetSnapshot().EndUtc);
            arguments?.ConfirmShownAsync(this).Forget(Debug.LogException);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_OpenVersion++;
            m_Module = null;
            m_Countdown.Clear();
            base.OnClose(isShutdown, userData);
        }

        private void OnNextClicked() => OpenMainAsync().Forget(Debug.LogException);

        private async UniTask OpenMainAsync()
        {
            if (m_Module == null || !m_NextButton.interactable) return;
            int version = m_OpenVersion;
            m_NextButton.interactable = false;
            try
            {
                await m_Module.OpenMainAsync();
                if (version == m_OpenVersion) Close();
            }
            catch (Exception)
            {
                if (version == m_OpenVersion) m_NextButton.interactable = true;
                throw;
            }
        }
    }
}
