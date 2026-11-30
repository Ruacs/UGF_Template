using UnityEngine;
using UnityEngine.UI;
using Cysharp.Threading.Tasks;

namespace Lokas.Activities.GridSearch.UI
{
    /// <summary>GridSearch 活动结束页；Next 返回被覆盖页面。</summary>
    public sealed class GridSearchEndUIPanel : UGuiForm
    {
        [SerializeField] private Button m_NextButton;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_NextButton != null) m_NextButton.AddSafeClickWithSound(() => Close());
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            var arguments = (userData as ActivityPageUserData)?.Request.Arguments as ActivityEndPageArguments;
            if (arguments != null) arguments.ConfirmShownAsync().Forget(Debug.LogException);
        }

#if UNITY_EDITOR
        public void BindSerializedReferences(Button nextButton)
        {
            m_NextButton = nextButton;
        }
#endif
    }
}
