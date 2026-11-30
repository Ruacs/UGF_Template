#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using System;
using TMPro;
using UnityEngine;

namespace Lokas
{
    public sealed class TestModeInputItem : TestModeItemBase
    {
        [SerializeField] private TMP_Text m_Label;
        [SerializeField] private TMP_InputField m_InputField;

        private Action<string> m_OnEndEdit;

        private void Awake()
        {
            m_InputField.onEndEdit.AddListener(OnInputEndEdit);
        }

        private void OnDestroy()
        {
            if (m_InputField != null) m_InputField.onEndEdit.RemoveListener(OnInputEndEdit);
        }

        public TestModeInputItem SetLabel(string text)
        {
            m_Label.text = text;
            return this;
        }

        public TestModeInputItem SetValue(string value)
        {
            m_InputField.SetTextWithoutNotify(value ?? string.Empty);
            return this;
        }

        public TestModeInputItem SetInteractable(bool interactable)
        {
            m_InputField.interactable = interactable;
            return this;
        }

        public TestModeInputItem OnEndEdit(Action<string> action)
        {
            m_OnEndEdit = action;
            return this;
        }

        private void OnInputEndEdit(string value) => m_OnEndEdit?.Invoke(value);
    }
}
#endif
