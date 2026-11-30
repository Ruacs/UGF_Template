using UnityEngine;

namespace Lokas.Activities.GridSearch.UI
{
    /// <summary>Fit the square board below the fixed kitchen header and keep the end chests inside the safe area.</summary>
    [ExecuteAlways]
    public sealed class GridSearchKitchenLayout : MonoBehaviour
    {
        [SerializeField] private RectTransform m_GameArea;
        [SerializeField] private RectTransform m_RewardSlider;
        [SerializeField] private RectTransform m_ChestArea;
        [SerializeField] private float m_HeaderHeight = 1100f;

        private void OnEnable() => Fit();
        private void OnRectTransformDimensionsChange() => Fit();

        private void Fit()
        {
            if (!m_GameArea || !m_RewardSlider || !m_ChestArea) return;
            Rect safe = ((RectTransform)transform).rect;
            if (safe.width <= 0f || safe.height <= 0f) return;
            float scale = Mathf.Min(1f, (safe.width - 32f) / m_GameArea.sizeDelta.x,
                (safe.height - m_HeaderHeight - 24f) / m_GameArea.sizeDelta.y);
            m_GameArea.localScale = Vector3.one * Mathf.Max(.01f, scale);
            m_GameArea.anchoredPosition = Vector2.down * (m_HeaderHeight - 24f) * .5f;
            // Both rows stretch between 30% and 70%. Leave room for the two outer icons.
            float extra = Mathf.Min(373f, safe.width * .6f - 184f);
            m_RewardSlider.sizeDelta = new Vector2(extra, m_RewardSlider.sizeDelta.y);
            m_ChestArea.sizeDelta = new Vector2(extra, m_ChestArea.sizeDelta.y);
        }
    }
}
