using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.WinStreak.UI
{
    /// <summary>
    /// 塔段内部的装饰绘制层。保留预制体父子关系，排序跟随所属 GF 页面；
    /// 独立排序 Canvas 不继承外层 Mask，因此显式合并视口与内部海面裁剪。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinStreakArtLayer : MonoBehaviour
    {
        private Canvas m_Canvas;
        private RectTransform m_Viewport;
        private MaskableGraphic[] m_Graphics;
        private RectMask2D[][] m_LocalMasks;
        private readonly Vector3[] m_Corners = new Vector3[4];

        public void Configure(Canvas owner, RectTransform viewport, int depthOffset)
        {
            if (owner == null || viewport == null) return;
            if (m_Canvas == null)
            {
                m_Canvas = gameObject.GetComponent<Canvas>();
                if (m_Canvas == null) m_Canvas = gameObject.AddComponent<Canvas>();
                m_Canvas.overrideSorting = true;
                RefreshGraphics();
            }
            m_Viewport = viewport;
            m_Canvas.sortingLayerID = owner.sortingLayerID;
            m_Canvas.sortingOrder = owner.sortingOrder + depthOffset;
            Subscribe();
            RefreshClip();
        }

        private void OnEnable() => Subscribe();

        public void RefreshGraphics()
        {
            m_Graphics = GetComponentsInChildren<MaskableGraphic>(true);
            m_LocalMasks = new RectMask2D[m_Graphics.Length][];
            for (int i = 0; i < m_Graphics.Length; i++)
            {
                m_LocalMasks[i] = m_Graphics[i].GetComponentsInParent<RectMask2D>(true);
                m_Graphics[i].RecalculateMasking();
            }
        }
        private void OnDisable() => Canvas.willRenderCanvases -= RefreshClip;
        private void OnDestroy() => Canvas.willRenderCanvases -= RefreshClip;

        private void Subscribe()
        {
            // Run after UGUI layout and native RectMask2D clipping, including during resize.
            CanvasUpdateRegistry.IsRebuildingLayout();
            Canvas.willRenderCanvases -= RefreshClip;
            Canvas.willRenderCanvases += RefreshClip;
        }

        public void RefreshClip()
        {
            if (m_Canvas == null || m_Viewport == null || m_Graphics == null) return;
            Transform canvasSpace = m_Canvas.rootCanvas.transform;
            m_Viewport.GetWorldCorners(m_Corners);
            Vector2 min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            Vector2 max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            for (int i = 0; i < 4; i++)
            {
                Vector2 point = canvasSpace.InverseTransformPoint(m_Corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            Rect viewportClip = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            for (int i = 0; i < m_Graphics.Length; i++)
            {
                MaskableGraphic graphic = m_Graphics[i];
                if (graphic == null || !graphic.isActiveAndEnabled) continue;
                Rect clip = viewportClip;
                Vector2 softness = Vector2.zero;
                foreach (RectMask2D mask in m_LocalMasks[i])
                {
                    if (mask == null || !mask.isActiveAndEnabled || !mask.transform.IsChildOf(transform)) continue;
                    Rect localClip = mask.canvasRect;
                    Vector4 padding = mask.padding;
                    clip = Rect.MinMaxRect(Mathf.Max(clip.xMin, localClip.xMin + padding.x),
                        Mathf.Max(clip.yMin, localClip.yMin + padding.y),
                        Mathf.Min(clip.xMax, localClip.xMax - padding.z),
                        Mathf.Min(clip.yMax, localClip.yMax - padding.w));
                    softness = Vector2.Max(softness, mask.softness);
                }
                bool valid = clip.width > 0f && clip.height > 0f;
                graphic.SetClipRect(clip, valid);
                graphic.SetClipSoftness(softness);
                graphic.Cull(clip, valid);
            }
        }
    }
}
