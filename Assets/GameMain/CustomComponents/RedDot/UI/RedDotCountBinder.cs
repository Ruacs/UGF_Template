using GameEntry = Lokas.GameEntry;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    public class RedDotCountBinder : MonoBehaviour
    {
        [SerializeField] private string m_Path;
        [SerializeField] private Text m_Text;
        [SerializeField] private TextMeshProUGUI m_TMPText;
        [SerializeField] private int m_MaxDisplayCount = 99;
        [SerializeField] private string m_OverflowSuffix = "+";

        public string Path
        {
            get => m_Path;
            set
            {
                if (m_Path == value)
                    return;

                Unsubscribe();
                m_Path = value;
                Subscribe();
                Refresh();
            }
        }

        private void Awake()
        {
            if (m_Text == null)
                m_Text = GetComponent<Text>();
            if (m_TMPText == null)
                m_TMPText = GetComponent<TextMeshProUGUI>();
        }

        private RedDotComponent m_Source;

        private void Update()
        {
            if (m_Source == GameEntry.RedDot) return;
            Subscribe();
            Refresh();
        }

        private void OnEnable()
        {
            Subscribe();
            Refresh();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        public void Refresh()
        {
            if (GameEntry.RedDot == null || string.IsNullOrWhiteSpace(m_Path))
                return;

            string text = FormatCount(GameEntry.RedDot.GetCount(m_Path));
            if (m_Text != null)
                m_Text.text = text;
            if (m_TMPText != null)
                m_TMPText.text = text;
        }

        private void Subscribe()
        {
            Unsubscribe();
            if (!isActiveAndEnabled) return;
            m_Source = GameEntry.RedDot;
            if (m_Source != null) m_Source.Changed += OnRedDotChanged;
        }

        private void Unsubscribe()
        {
            if (m_Source != null) m_Source.Changed -= OnRedDotChanged;
            m_Source = null;
        }

        private void OnRedDotChanged(RedDotChange change)
        {
            string path = m_Path;
            if (!string.IsNullOrWhiteSpace(path) && change.Path == RedDotTree.NormalizePath(path))
                Refresh();
        }

        private string FormatCount(int count)
        {
            if (count > m_MaxDisplayCount)
                return $"{m_MaxDisplayCount}{m_OverflowSuffix}";

            return count.ToString();
        }
    }
}

