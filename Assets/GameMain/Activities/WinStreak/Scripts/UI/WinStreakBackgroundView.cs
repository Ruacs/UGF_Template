using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.WinStreak.UI
{
    /// <summary>按塔的实际滚动距离铺设中景，底景始终位于视差行程的终点。</summary>
    public sealed class WinStreakBackgroundView : MonoBehaviour
    {
        [SerializeField] private Image m_Middle;
        [SerializeField] private RectTransform m_Bottom;
        private readonly List<RectTransform> m_Tiles = new List<RectTransform>();
        private float m_TileHeight;
        private float m_BottomHeight;
        private float m_Start;
        private float m_Height = -1f;

        public void SetHeight(float height)
        {
            if (m_Middle == null || m_Bottom == null) return;
            if (m_Tiles.Count == 0)
            {
                var layout = GetComponent<VerticalLayoutGroup>();
                m_Start = layout != null ? layout.padding.top : 0f;
                if (layout != null) layout.enabled = false;
                m_TileHeight = Mathf.Max(1f, m_Middle.rectTransform.rect.height);
                m_BottomHeight = Mathf.Max(1f, m_Bottom.rect.height);
                m_Tiles.Add(m_Middle.rectTransform);
            }
            height = Mathf.Max(height, m_Start + m_BottomHeight);
            if (Mathf.Abs(height - m_Height) < 0.01f) return;
            m_Height = height;
            float middleHeight = height - m_Start - m_BottomHeight;
            int count = Mathf.CeilToInt(middleHeight / m_TileHeight);
            bool added = false;
            while (m_Tiles.Count < count)
            {
                // Only repeat the image, not the authored particle systems beneath it.
                var tile = new GameObject("Middle_" + (m_Tiles.Count + 1), typeof(RectTransform), typeof(Image));
                tile.layer = gameObject.layer;
                tile.transform.SetParent(transform, false);
                var image = tile.GetComponent<Image>();
                image.sprite = m_Middle.sprite;
                image.color = m_Middle.color;
                image.material = m_Middle.material;
                image.raycastTarget = false;
                m_Tiles.Add(image.rectTransform);
                added = true;
            }
            for (int i = 0; i < m_Tiles.Count; i++)
            {
                RectTransform tile = m_Tiles[i];
                tile.gameObject.SetActive(i < count);
                if (i >= count) continue;
                float top = m_Start + i * m_TileHeight;
                // The bottom image covers the last tile's excess; do not stretch the entire ocean.
                Place(tile, top, Mathf.Min(m_TileHeight, height - top));
                tile.SetSiblingIndex(i);
            }
            Place(m_Bottom, height - m_BottomHeight, m_BottomHeight);
            m_Bottom.SetSiblingIndex(count);
            if (added) GetComponent<WinStreakArtLayer>()?.RefreshGraphics();
        }

        private static void Place(RectTransform rect, float top, float height)
        {
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -top);
            rect.sizeDelta = new Vector2(0f, height);
        }
    }
}
