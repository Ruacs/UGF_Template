using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Scripting.APIUpdating;

namespace Lokas
{
    [MovedFrom(true, sourceNamespace: "", sourceAssembly: null, sourceClassName: "UI_RewardTipsBox")]
    public class RewardTooltipView : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        [Header("View")]
        [SerializeField] private RectTransform m_VisualRoot;
        [SerializeField] private Image m_Background;
        [SerializeField] private RectTransform m_Pointer;
        [SerializeField] private RewardItemView m_ItemPropPrefab;
        [SerializeField] private RectTransform m_ItemPropRoot;
        [SerializeField] private List<RewardItemView> m_ItemPropList;
        [Header("Size")]
        [SerializeField, Min(0f)] private float m_BaseWidth = 280f;
        [SerializeField, Min(1)] private int m_BaseItemCount = 2;
        [SerializeField, Min(0f)] private float m_MinHeight = 200f;
        [Header("Layout")]
        [SerializeField] private RectOffset m_ContentPadding = new RectOffset();
        [SerializeField, Min(0f)] private float m_ColumnSpacing = 24f;
        [SerializeField, Min(1)] private int m_MaxItemsPerRow = 4;
        [SerializeField, Min(0f)] private float m_RowSpacing = 12f;
        [SerializeField, Min(0f)] private float m_ScreenPadding = 16f;
        [Tooltip("箭头外沿到提示框左右边缘的最小距离。")]
        [SerializeField, Min(0f)] private float m_PointerPadding = 24f;

        [Header("Dismissal")]
        [SerializeField] private bool m_CloseOnClick = true;
        [Tooltip("显示后自动隐藏的秒数，使用不受暂停影响的时间；0 表示不自动隐藏。")]
        [SerializeField, Min(0f)] private float m_AutoHideDelay;

        private bool m_LayoutInitialized;
        private bool m_LayoutDirty = true;
        private int m_VisibleCount;
        private float m_AvailableWidth = -1f;
        private Vector2 m_LayoutSize;
        private Vector2 m_OriginPosition;
        private Vector2 m_FittedPosition;
        private Vector2 m_PointerPosition;

        private bool m_isShow;
        private bool m_HideOnOutsideInput;
        private int m_ShowFrame = -1;
        private RectTransform m_Anchor;
        private bool m_HasAnchor;
        private Tween m_ScaleTween;
        private float m_AutoHideAt = -1f;

        public bool IsVisible => m_isShow;
        public bool CanDismissByInput => m_HideOnOutsideInput && m_CloseOnClick;

        /// <summary>配置下次显示的关闭方式；0 秒表示不自动隐藏。</summary>
        public void ConfigureDismissal(bool closeOnClick, float autoHideDelay)
        {
            m_CloseOnClick = closeOnClick;
            m_AutoHideDelay = Mathf.Max(0f, autoHideDelay);
        }

        private void Awake()
        {
            HideImmediate();
        }

        private void OnDisable()
        {
            HideImmediate();
        }

        private void Update()
        {
            if (!m_isShow) return;

            if (m_HasAnchor && (m_Anchor == null || !m_Anchor.gameObject.activeInHierarchy))
            {
                HideImmediate();
                return;
            }

            if (m_AutoHideAt >= 0f && Time.unscaledTime >= m_AutoHideAt)
            {
                Hide();
                return;
            }

            if (!CanDismissByInput || Time.frameCount <= m_ShowFrame) return;

            if (Input.touchCount > 0)
            {
                Touch touch = Input.GetTouch(0);
                if (touch.phase == TouchPhase.Began)
                    HideIfOutside(touch.position);
            }
            else if (Input.GetMouseButtonDown(0))
            {
                HideIfOutside(Input.mousePosition);
            }
        }

        private void LateUpdate()
        {
            if (m_isShow)
                RefreshLayoutAndPosition();
        }

        public void Show(IReadOnlyList<RewardEntry> rewards)
        {
            Show(rewards, null);
        }

        public void Show(IReadOnlyList<RewardEntry> rewards, RectTransform anchor)
        {
            ShowPresentation(RewardPresentation.Build(rewards), anchor);
        }

        /// <summary>填充并持续显示嵌入页面内的奖励提示，不播放弹出音效，也不因点击外部区域关闭。</summary>
        public void ShowPersistent(IReadOnlyList<RewardEntry> rewards)
        {
            ShowPersistentPresentation(RewardPresentation.Build(rewards));
        }

        public void ShowPersistentPresentation(IReadOnlyList<RewardItemViewData> rewardDatas)
        {
            // Embedded previews belong to the page's sorting, fade and viewport masking.
            Canvas tooltipCanvas = GetComponent<Canvas>();
            if (tooltipCanvas != null) tooltipCanvas.overrideSorting = false;
            if (!isActiveAndEnabled || !RefreshItems(rewardDatas))
            {
                HideImmediate();
                return;
            }

            m_Anchor = null;
            m_HasAnchor = false;
            m_isShow = true;
            m_AutoHideAt = m_AutoHideDelay > 0f ? Time.unscaledTime + m_AutoHideDelay : -1f;
            m_HideOnOutsideInput = false;
            m_ShowFrame = -1;
            m_ScaleTween?.Kill();
            m_ScaleTween = null;
            m_VisualRoot.localScale = Vector3.one;
            RefreshLayoutAndPosition();
        }

        public void ShowPresentation(IReadOnlyList<RewardItemViewData> rewardDatas, RectTransform anchor = null)
        {
            if (!isActiveAndEnabled || !RefreshItems(rewardDatas))
            {
                HideImmediate();
                return;
            }

            if (!m_isShow && Application.isPlaying && GameEntry.Sound != null)
                GameEntry.Sound.PlayUISound(SoundId.SFX_chest_tips);

            m_Anchor = anchor;
            m_HasAnchor = anchor != null;
            Canvas tooltipCanvas = GetComponent<Canvas>();
            Canvas ownerCanvas = anchor != null ? anchor.GetComponentInParent<Canvas>() : null;
            if (tooltipCanvas != null && ownerCanvas != null && tooltipCanvas != ownerCanvas)
            {
                tooltipCanvas.overrideSorting = true;
                tooltipCanvas.sortingLayerID = ownerCanvas.sortingLayerID;
                tooltipCanvas.sortingOrder = ownerCanvas.sortingOrder + 1;
            }
            m_isShow = true;
            m_AutoHideAt = m_AutoHideDelay > 0f ? Time.unscaledTime + m_AutoHideDelay : -1f;
            m_HideOnOutsideInput = true;
            m_ShowFrame = Time.frameCount;
            RefreshLayoutAndPosition();
            SetVisibleScale(true);
        }

        internal void RefreshPresentation(IReadOnlyList<RewardItemViewData> rewardDatas)
        {
            if (m_isShow && RefreshItems(rewardDatas)) RefreshLayoutAndPosition();
        }

        public void Hide()
        {
            if (!m_isShow)
                return;

            m_isShow = false;
            m_AutoHideAt = -1f;
            m_HideOnOutsideInput = false;
            m_Anchor = null;
            m_HasAnchor = false;
            SetVisibleScale(false);
        }

        public void HideImmediate()
        {
            m_isShow = false;
            m_AutoHideAt = -1f;
            m_HideOnOutsideInput = false;
            m_ShowFrame = -1;
            m_Anchor = null;
            m_HasAnchor = false;
            m_ScaleTween?.Kill();
            m_ScaleTween = null;
            if (m_VisualRoot != null)
                m_VisualRoot.localScale = new Vector3(0f, 1f, 1f);
        }

        // 提示框内的点击由自身接收，避免继续触发父级宝箱按钮。
        public void OnPointerDown(PointerEventData eventData) { }
        public void OnPointerClick(PointerEventData eventData) { }

        private bool RefreshItems(IReadOnlyList<RewardItemViewData> rewardDatas)
        {
            if (m_VisualRoot == null || m_Background == null || m_ItemPropPrefab == null || m_ItemPropRoot == null)
                return false;

            if (m_ItemPropList == null)
                m_ItemPropList = new List<RewardItemView>();

            int visibleCount = 0;
            if (rewardDatas != null)
            {
                foreach (RewardItemViewData reward in rewardDatas)
                {
                    if (reward == null)
                        continue;

                    if (visibleCount == m_ItemPropList.Count)
                        m_ItemPropList.Add(Instantiate(m_ItemPropPrefab, m_ItemPropRoot));
                    else if (m_ItemPropList[visibleCount] == null)
                        m_ItemPropList[visibleCount] = Instantiate(m_ItemPropPrefab, m_ItemPropRoot);

                    RewardItemView item = m_ItemPropList[visibleCount++];
                    item.gameObject.SetActive(true);
                    item.Bind(reward);
                }
            }

            for (int i = visibleCount; i < m_ItemPropList.Count; i++)
            {
                if (m_ItemPropList[i] != null)
                    m_ItemPropList[i].gameObject.SetActive(false);
            }

            m_VisibleCount = visibleCount;
            m_LayoutDirty = true;
            return visibleCount > 0;
        }

        private void InitializeLayout(RectTransform tooltipRect)
        {
            if (m_LayoutInitialized)
                return;

            m_LayoutInitialized = true;
            m_OriginPosition = m_FittedPosition = tooltipRect.anchoredPosition;
            if (m_Pointer != null)
                m_PointerPosition = m_Pointer.anchoredPosition;
        }

        private void RefreshLayoutAndPosition()
        {
            RectTransform rect = transform as RectTransform;
            if (rect == null || m_VisibleCount == 0 || m_ItemPropRoot == null)
                return;

            InitializeLayout(rect);
            if (rect.anchoredPosition != m_FittedPosition)
                m_OriginPosition = rect.anchoredPosition;
            rect.anchoredPosition = m_OriginPosition;
            Canvas canvas = GetComponentInParent<Canvas>();
            Canvas rootCanvas = canvas != null ? canvas.rootCanvas : null;
            Camera camera = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? rootCanvas.worldCamera : null;
            bool hasBounds = TryGetScreenBounds(rect, rootCanvas, camera, out Rect bounds);
            float availableWidth = hasBounds ? bounds.width : float.MaxValue;
            // 根节点只参与定位和尺寸计算，VisualRoot 的动画不改变布局坐标。
            if (m_LayoutDirty || !Mathf.Approximately(availableWidth, m_AvailableWidth) || rect.rect.size != m_LayoutSize)
            {
                LayoutItems(rect, availableWidth);
                m_AvailableWidth = availableWidth;
                m_LayoutSize = rect.rect.size;
                m_LayoutDirty = false;
            }
            if (m_Pointer != null)
                m_Pointer.anchoredPosition = m_PointerPosition;
            if (m_HideOnOutsideInput && hasBounds)
                FitToBounds(rect, bounds);
            UpdateScalePivot();
            m_FittedPosition = rect.anchoredPosition;
        }

        private void UpdateScalePivot()
        {
            if (m_Pointer == null || m_Pointer.parent != m_VisualRoot)
                return;

            Rect visualRect = m_VisualRoot.rect;
            if (visualRect.width <= 0f)
                return;

            Vector2 pivot = m_VisualRoot.pivot;
            float pivotX = (m_Pointer.localPosition.x - visualRect.xMin) / visualRect.width;
            if (Mathf.Approximately(pivot.x, pivotX))
                return;

            // sizeDelta compensates for the pivot change while preserving the stretched rect's offsets.
            Vector2 position = m_VisualRoot.anchoredPosition;
            position.x += m_VisualRoot.sizeDelta.x * (pivotX - pivot.x);
            m_VisualRoot.pivot = new Vector2(pivotX, pivot.y);
            m_VisualRoot.anchoredPosition = position;
        }

        private void LayoutItems(RectTransform rect, float availableWidth)
        {
            RectTransform template = (RectTransform)m_ItemPropPrefab.transform;
            float itemWidth = Mathf.Max(1f, Mathf.Max(template.rect.width, LayoutUtility.GetPreferredWidth(template)));
            float itemHeight = Mathf.Max(1f, Mathf.Max(template.rect.height, LayoutUtility.GetPreferredHeight(template)));
            float insets = m_ContentPadding.horizontal;
            float singleWidth = Mathf.Max(m_BaseWidth + Mathf.Max(0, m_VisibleCount - m_BaseItemCount) * itemWidth,
                insets + m_VisibleCount * itemWidth + (m_VisibleCount - 1) * m_ColumnSpacing);
            int rows = m_VisibleCount > Mathf.Max(1, m_MaxItemsPerRow) || singleWidth > availableWidth ? 2 : 1;
            rows = Mathf.Min(rows, m_VisibleCount);
            int columns = Mathf.CeilToInt((float)m_VisibleCount / rows);
            float width = Mathf.Min(availableWidth, Mathf.Max(
                m_BaseWidth + Mathf.Max(0, columns - m_BaseItemCount) * itemWidth,
                insets + columns * itemWidth + (columns - 1) * m_ColumnSpacing));
            // 极窄屏幕仍保留两行，必要时等比缩小条目，避免奖励被裁掉。
            float scale = Mathf.Clamp01((width - insets - (columns - 1) * m_ColumnSpacing) / (columns * itemWidth));
            float rowHeight = itemHeight * scale;
            float height = Mathf.Max(m_MinHeight + (rows - 1) * (rowHeight + m_RowSpacing),
                m_ContentPadding.vertical + rows * rowHeight + (rows - 1) * m_RowSpacing);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);

            m_ItemPropRoot.offsetMin = new Vector2(m_ContentPadding.left, m_ContentPadding.bottom);
            m_ItemPropRoot.offsetMax = new Vector2(-m_ContentPadding.right, -m_ContentPadding.top);
            for (int i = 0; i < m_VisibleCount; i++)
            {
                int row = i / columns;
                int rowCount = Mathf.Min(columns, m_VisibleCount - row * columns);
                RectTransform item = (RectTransform)m_ItemPropList[i].transform;
                item.anchorMin = item.anchorMax = new Vector2(0.5f, 0.5f);
                item.pivot = new Vector2(0.5f, 0.5f);
                item.sizeDelta = new Vector2(itemWidth, itemHeight);
                item.localScale = new Vector3(scale, scale, 1f);
                item.anchoredPosition = new Vector2(
                    (i % columns - (rowCount - 1) * 0.5f) * (itemWidth * scale + m_ColumnSpacing),
                    ((rows - 1) * 0.5f - row) * (rowHeight + m_RowSpacing));
            }
        }

        private bool TryGetScreenBounds(RectTransform rect, Canvas canvas, Camera camera, out Rect bounds)
        {
            bounds = default;
            if (canvas == null)
                return false;
            Rect pixels = canvas.pixelRect;
            Rect safe = Screen.safeArea;
            Vector2 min = Vector2.Max(pixels.min, safe.min) + Vector2.one * m_ScreenPadding;
            Vector2 max = Vector2.Min(pixels.max, safe.max) - Vector2.one * m_ScreenPadding;
            if (max.x <= min.x || max.y <= min.y ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, min, camera, out Vector2 localMin) ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(rect, max, camera, out Vector2 localMax))
                return false;
            bounds = Rect.MinMaxRect(localMin.x, localMin.y, localMax.x, localMax.y);
            return true;
        }

        private void FitToBounds(RectTransform rect, Rect bounds)
        {
            float pointerBottom = m_Pointer != null ? m_PointerPosition.y - m_Pointer.rect.height * m_Pointer.pivot.y : 0f;
            float minY = rect.rect.yMin + Mathf.Min(0f, pointerBottom);
            float x = Mathf.Clamp(0f, bounds.xMin - rect.rect.xMin, bounds.xMax - rect.rect.xMax);
            float y = rect.rect.height - Mathf.Min(0f, pointerBottom) > bounds.height
                ? bounds.yMax - rect.rect.yMax
                : Mathf.Clamp(0f, bounds.yMin - minY, bounds.yMax - rect.rect.yMax);
            rect.position += rect.TransformVector(new Vector3(x, y, 0f));
            if (m_Pointer == null)
                return;
            Vector2 position = m_PointerPosition;
            float targetX = m_Anchor != null ? rect.InverseTransformPoint(m_Anchor.TransformPoint(m_Anchor.rect.center)).x
                : rect.rect.center.x + m_PointerPosition.x - x;
            float halfWidth = Mathf.Min(rect.rect.width * 0.5f, m_Pointer.rect.width * 0.5f + m_PointerPadding);
            position.x = Mathf.Clamp(targetX, rect.rect.xMin + halfWidth, rect.rect.xMax - halfWidth) - rect.rect.center.x;
            m_Pointer.anchoredPosition = position;
        }

        private void SetVisibleScale(bool visible)
        {
            m_ScaleTween?.Kill();
            m_ScaleTween = null;
            if (m_VisualRoot == null)
                return;
            if (!Application.isPlaying)
            {
                m_VisualRoot.localScale = new Vector3(visible ? 1f : 0f, 1f, 1f);
                return;
            }

            m_ScaleTween = m_VisualRoot.DOScaleX(visible ? 1f : 0f, 0.3f)
                .SetEase(visible ? Ease.OutCubic : Ease.InCubic)
                .OnKill(() => m_ScaleTween = null);
        }

        private void HideIfOutside(Vector2 screenPosition)
        {
            if (ContainsScreenPoint((RectTransform)transform, screenPosition) ||
                (m_Pointer != null && ContainsScreenPoint(m_Pointer, screenPosition)) ||
                (m_Anchor != null && ContainsScreenPoint(m_Anchor, screenPosition)))
                return;

            Hide();
        }

        private static bool ContainsScreenPoint(RectTransform rect, Vector2 screenPosition)
        {
            Canvas canvas = rect.GetComponentInParent<Canvas>();
            Canvas rootCanvas = canvas != null ? canvas.rootCanvas : null;
            Camera camera = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? rootCanvas.worldCamera
                : null;
            return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, camera);
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            m_LayoutDirty = true;
        }
#endif
    }
}
