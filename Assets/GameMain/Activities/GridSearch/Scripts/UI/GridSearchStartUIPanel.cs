using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
    /// <summary>GridSearch 活动开始说明页；视觉内容由 Prefab 素材维护。</summary>
    public sealed class GridSearchStartUIPanel : UGuiForm
    {
        [SerializeField] private Button m_StartButton;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private CountdownView m_CountdownView;

        private GridSearchActivityModule m_Module;
        private bool m_IsOpeningMain;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_StartButton != null) m_StartButton.AddSafeClickWithSound(OnStartClicked);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            var arguments = ActivityStartPageArguments.FromUserData(userData);
            m_Module = arguments?.Module as GridSearchActivityModule ?? ExtractModule(userData);
            if (m_Module == null)
                GameEntry.Activities?.TryGetModule(GridSearchActivityModule.Id, out m_Module);
            m_IsOpeningMain = false;
            base.OnOpen(userData);
            var remainingSeconds = m_Module?.CreateStartCountdownSource();
            if (remainingSeconds != null)
                m_CountdownView?.Bind(remainingSeconds);
            else
                m_CountdownView?.Clear();
            arguments?.ConfirmShownAsync(this).Forget(Debug.LogException);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_CountdownView?.Clear();
            m_Module = null;
            m_IsOpeningMain = false;
            base.OnClose(isShutdown, userData);
        }

        private void OnStartClicked()
        {
            OpenMainAsync().Forget(Debug.LogException);
        }

        private async UniTask OpenMainAsync()
        {
            if (m_Module == null || m_IsOpeningMain) return;
            m_IsOpeningMain = true;
            if (m_StartButton != null) m_StartButton.interactable = false;
            try
            {
                await m_Module.OpenMainAsync();
                Close();
            }
            finally
            {
                m_IsOpeningMain = false;
                if (m_StartButton != null) m_StartButton.interactable = true;
            }
        }

#if UNITY_EDITOR
        public void BindSerializedReferences(Button startButton, Button closeButton)
        {
            m_StartButton = startButton;
            m_CloseButton = closeButton;
        }
#endif

        private static GridSearchActivityModule ExtractModule(object userData) =>
            (userData as ActivityPageUserData)?.Request.Arguments as GridSearchActivityModule;
    }
}
