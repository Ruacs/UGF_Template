using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Race.UI
{
    /// <summary>偏移独立 Repeat 纹理的平铺 UV；由赛道页面推进，保留 Image 的布局和遮罩。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Image))]
    public sealed class RaceTrackUvScroll : BaseMeshEffect
    {
        [SerializeField] private Vector2 m_ScrollSpeed = new Vector2(100f, 0f);
        private Vector2 m_Offset;

        public void Advance(float unscaledDeltaTime)
        {
            var image = graphic as Image;
            Sprite sprite = image != null ? image.overrideSprite : null;
            if (!IsActive() || sprite == null || image.type != Image.Type.Tiled || unscaledDeltaTime <= 0f) return;
            // These track sprites use the whole repeating texture, rather than an atlas region.
            float pixelsPerUnit = image.pixelsPerUnit * image.pixelsPerUnitMultiplier;
            m_Offset.x = Mathf.Repeat(m_Offset.x + m_ScrollSpeed.x * unscaledDeltaTime * pixelsPerUnit / sprite.rect.width, 1f);
            m_Offset.y = Mathf.Repeat(m_Offset.y + m_ScrollSpeed.y * unscaledDeltaTime * pixelsPerUnit / sprite.rect.height, 1f);
            image.SetVerticesDirty();
        }

        public void ResetScroll()
        {
            m_Offset = Vector2.zero;
            if (graphic != null) graphic.SetVerticesDirty();
        }

        protected override void OnDisable()
        {
            ResetScroll();
            base.OnDisable();
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive() || m_Offset == Vector2.zero) return;
            UIVertex vertex = default;
            for (int index = 0; index < vertices.currentVertCount; index++)
            {
                vertices.PopulateUIVertex(ref vertex, index);
                vertex.uv0.x += m_Offset.x;
                vertex.uv0.y += m_Offset.y;
                vertices.SetUIVertex(vertex, index);
            }
        }
    }
}
