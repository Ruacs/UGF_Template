using UnityEngine;

namespace Lokas
{
    /// <summary>Keeps a product cell's authored proportions when its grid resizes it.</summary>
    [DisallowMultipleComponent]
    public sealed class ShopProductCellLayout : MonoBehaviour
    {
        [SerializeField] private RectTransform m_Visual;
        [SerializeField] private Vector2 m_ReferenceSize = new(266f, 334f);

        private void Awake() => Resize();
        private void OnRectTransformDimensionsChange() => Resize();

        private void Resize()
        {
            if (m_Visual == null || m_ReferenceSize.x <= 0f || m_ReferenceSize.y <= 0f) return;
            Rect rect = ((RectTransform)transform).rect;
            float scale = Mathf.Min(rect.width / m_ReferenceSize.x, rect.height / m_ReferenceSize.y);
            m_Visual.localScale = Vector3.one * Mathf.Max(0f, scale);
        }
    }
}
