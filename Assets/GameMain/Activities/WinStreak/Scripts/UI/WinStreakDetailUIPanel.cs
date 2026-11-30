using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.WinStreak.UI
{
    /// <summary>连胜规则说明弹窗；图文内容由 Prefab 素材维护。</summary>
    public sealed class WinStreakDetailUIPanel : RulesUIPanel
    {
        private WinStreakActivityModule m_Module;

        protected override void OnOpen(object userData)
        {
            m_Module = (userData as ActivityPageUserData)?.Request.Arguments as WinStreakActivityModule;
            if (m_Module == null) GameEntry.Activities?.TryGetModule(WinStreakActivityModule.Id, out m_Module);
            base.OnOpen(userData);
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            WinStreakActivityModule module = m_Module;
            m_Module = null;
            base.OnClose(isShutdown, userData);
            module?.NotifyRulesPageClosed();
        }

        protected override void OnClickContinue()
        {
            // The main page owns the reward tour and resumes after this page finishes closing.
            Close();
        }

#if UNITY_EDITOR
        public void BindSerializedReferences(Button closeButton, Button continueButton)
        {
            BindRuleButtons(closeButton, continueButton);
        }
#endif
    }
}
