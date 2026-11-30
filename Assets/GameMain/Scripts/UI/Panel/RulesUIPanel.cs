using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>规则页的公共交互；图文、布局和业务行为由各页面持有。</summary>
    public class RulesUIPanel : UGuiForm
    {
        [FormerlySerializedAs("m_CloseBtn")]
        [SerializeField] private Button m_CloseButton;

        [FormerlySerializedAs("m_GoBtn")]
        [SerializeField] private Button m_ContinueButton;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            m_CloseButton.AddSafeClickWithSound(OnClickClose, SoundId.SFX_UI_Close);
            if (m_ContinueButton != m_CloseButton)
                m_ContinueButton.AddSafeClickWithSound(OnClickContinue);
        }

        protected virtual void OnClickClose()
        {
            Close();
        }

        protected override DG.Tweening.Tween OnOpenUIAnimation()
        {
            PlayUISound(SoundId.SFX_UI_Popup);
            return base.OnOpenUIAnimation();
        }

        protected virtual void OnClickContinue()
        {
            Close();
        }

#if UNITY_EDITOR
        protected void BindRuleButtons(Button closeButton, Button continueButton)
        {
            m_CloseButton = closeButton;
            m_ContinueButton = continueButton;
        }
#endif
    }
}
