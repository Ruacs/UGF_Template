using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
    public sealed class GridSearchFoodPlateView : MonoBehaviour
    {
        [SerializeField] private RectTransform m_Content;
        [SerializeField] private Image m_Frame;
        [SerializeField] private Image m_Food;
        [SerializeField] private TMP_Text m_Count;
        [SerializeField] private GameObject m_Check;
        private int m_Required;
        private int m_Collected;

        public Image Food => m_Food;

        public void Bind(GridSearchGemVisualDefinition visual, int required)
        {
            m_Required = required;
            m_Collected = 0;
            m_Frame.sprite = visual.FrameSprite;
            m_Food.sprite = visual.GemSprite;
            // Keep both exports on the same scale and seat their bottom edge on the plate.
            Vector2 frame = visual.FrameSprite.rect.size;
            Vector2 food = visual.GemSprite.rect.size;
            float scale = Mathf.Min(160f / Mathf.Max(frame.x, food.x), 142f / Mathf.Max(frame.y, food.y));
            m_Frame.rectTransform.sizeDelta = frame * scale;
            m_Food.rectTransform.sizeDelta = food * scale;
            Refresh();
            OnRectTransformDimensionsChange();
        }

        public void Collect()
        {
            m_Collected++;
            Refresh();
        }

        private void Refresh()
        {
            bool complete = m_Collected == m_Required;
            m_Frame.enabled = m_Collected == 0;
            m_Food.enabled = m_Collected > 0;
            m_Count.SetText("{0}/{1}", m_Collected, m_Required);
            m_Count.gameObject.SetActive(!complete);
            m_Check.SetActive(complete);
        }

        private void OnRectTransformDimensionsChange()
        {
            if (m_Content == null) return;
            var slot = (RectTransform)transform;
            m_Content.localScale = Vector3.one * Mathf.Clamp((slot.rect.width - 4f) / 214f, 0f, 1f);
        }
    }
}
