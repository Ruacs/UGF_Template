using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>礼包双列奖励布局；末行不足两项时居中，配合 ScrollRect 容纳更多配置奖励。</summary>
    public sealed class GiftPackRewardLayout : LayoutGroup
    {
        [SerializeField] private Vector2 m_CellSize = new Vector2(176, 180);
        [SerializeField] private Vector2 m_Spacing = new Vector2(20, 20);
        private int Rows => Mathf.CeilToInt(rectChildren.Count / 2f);
        private float ContentHeight => Rows * m_CellSize.y + Mathf.Max(0, Rows - 1) * m_Spacing.y;
        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            SetLayoutInputForAxis(padding.horizontal + 2 * m_CellSize.x + m_Spacing.x, padding.horizontal + 2 * m_CellSize.x + m_Spacing.x, -1, 0);
        }
        public override void CalculateLayoutInputVertical() => SetLayoutInputForAxis(padding.vertical + ContentHeight, padding.vertical + ContentHeight, -1, 1);
        public override void SetLayoutHorizontal()
        {
            for (int i = 0; i < rectChildren.Count; i++)
            {
                int columns = Mathf.Min(2, rectChildren.Count - i / 2 * 2);
                float width = columns * m_CellSize.x + (columns - 1) * m_Spacing.x;
                SetChildAlongAxis(rectChildren[i], 0, GetStartOffset(0, width) + i % 2 * (m_CellSize.x + m_Spacing.x), m_CellSize.x);
            }
        }
        public override void SetLayoutVertical()
        {
            for (int i = 0; i < rectChildren.Count; i++)
                SetChildAlongAxis(rectChildren[i], 1, GetStartOffset(1, ContentHeight) + i / 2 * (m_CellSize.y + m_Spacing.y), m_CellSize.y);
        }
    }
}
