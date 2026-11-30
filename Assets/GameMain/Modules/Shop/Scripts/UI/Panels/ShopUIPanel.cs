using Ads;
using DG.Tweening;
using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>
    /// 商店页面（全屏商店弹窗）：商品模块列表（内购 / 金币包 / 每日金币 / 看视频），
    /// 对齐参考游戏——金币不足时自动弹出，可关闭并返回之前的界面。
    /// 首页上下文打开（userData 传 ProcedureMenu）：隐藏返回按钮（由首页底部栏页签导航），
    /// 首次播入场，之后不播并恢复上次列表位置（对齐排行榜）；
    /// 其它上下文打开（如金币不足弹窗）：显示返回按钮，每次都播入场并回到顶部。
    /// 首次打开（存档一次性标记）：入场落位后停 1s 自动把每日金币整栏居中（3s OutCubic）；
    /// 玩家一旦操控列表（按下 / 拖动 / 滚轮）立即取消该动画并记为已展示。
    /// 免费 / 广告领取与其它商品统一来自 Catalog，时间规则与发奖由 ShopComponent 处理。
    /// 数据与服务走 GameEntry.Shop（ShopComponent）。
    /// </summary>
    public partial class ShopUIPanel : UGuiForm
    {
        internal static bool IsEnabled => GameEntry.Shop?.EnableShop == true;

        internal static void ShowDisabledToast() =>
            PromptUIPanel.ShowToast(GameEntry.Localization.GetString(LocalizationKeys.Shop_FeatureUnavailable));

        /// <summary>商店是否已解锁：统一服务器配置 ShopUnlockLevel（默认第 1 关解锁）；
        /// 存档关卡是 0 基索引，加 1 对齐配置的 1 基关卡号。</summary>
        public static bool IsUnlocked => GameEntry.Shop?.IsUnlocked == true;

        [Header("引用（面板拖拽）")]
        [Tooltip("关闭按钮（关闭并返回之前的界面）")]
        [SerializeField] private RectTransform m_closeBtnRT;

        [Tooltip("商品列表 ScrollView（用于记忆/恢复浏览位置）")]
        [SerializeField] private ScrollRect m_ScrollRect;

        private ProcedureMenu m_procedureMenu;
        internal ProcedureMenu HomeProcedure => m_procedureMenu;
        internal RectTransform PropRewardTarget => m_procedureMenu != null
            ? GameEntry.UI.GetMainPanel()?.HomeRewardTarget : m_closeBtnRT;
        private bool m_PlayEntrance;
        private float m_DailyClaimRefreshTimer;

        // —— 首次打开自动展示每日金币 ——
        /// <summary>一次性标记的存档事件 key（经 SaveData 持久化为 PlayerPrefs：EventKey_FirstShopAutoScrollShown）。</summary>
        private const string FirstOpenAutoScrollEventKey = "FirstShopAutoScrollShown";

        /// <summary>入场落位后停多久再开始拉（秒）。</summary>
        private const float FirstOpenAutoScrollDelay = 1f;

        /// <summary>滚动到每日金币整栏时长（秒）；OutCubic（先快后慢）。</summary>
        private const float FirstOpenAutoScrollDuration = 3f;

        private Tween m_AutoScrollTween;
        private ScrollInputHook m_ScrollHook;

        /// <summary>挂在 ScrollView 上的输入钩子：玩家碰列表（按下 / 拖动 / 滚轮）即回调。
        /// 滚动补间自己写滚动位置只触发 onValueChanged，不会走这些指针事件，不会自我误杀。</summary>
        private class ScrollInputHook : MonoBehaviour, IPointerDownHandler, IBeginDragHandler, IScrollHandler
        {
            public Action OnPlayerManipulate;

            public void OnPointerDown(PointerEventData eventData) => OnPlayerManipulate?.Invoke();

            public void OnBeginDrag(PointerEventData eventData) => OnPlayerManipulate?.Invoke();

            public void OnScroll(PointerEventData eventData) => OnPlayerManipulate?.Invoke();
        }

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);

            m_closeBtnRT?.GetComponent<Button>()?.AddSafeClick(OnClickClose);

            // 玩家操控列表的检测钩子（挂在 ScrollView 上：按下 / 拖动 / 滚轮都触发）。
            if (m_ScrollRect != null)
            {
                m_ScrollHook = m_ScrollRect.GetComponent<ScrollInputHook>();
                if (m_ScrollHook == null)
                {
                    m_ScrollHook = m_ScrollRect.gameObject.AddComponent<ScrollInputHook>();
                }
                m_ScrollHook.OnPlayerManipulate = CancelFirstOpenAutoScroll;
            }
        }

        protected override void OnOpen(object userData)
        {
            m_procedureMenu = userData as ProcedureMenu;
            // 首页上下文：首次播入场，之后不播并恢复列表位置；非首页上下文每次都播（对齐 RankingUIPanel）。
            m_PlayEntrance = m_procedureMenu == null || m_procedureMenu.TryConsumeShopEntrance();

            base.OnOpen(userData);
            OpenShopOffers();

            Canvas.ForceUpdateCanvases();
            if (m_PlayEntrance)
            {
                ResetScrollPosition();
                // ⭐ 首次打开（存档一次性）：入场落位后自动展示每日金币整栏。
                TryStartFirstOpenAutoScroll();
            }
            else
            {
                RestoreScrollPosition();
            }

            RefreshShopItemStates();
        }

        /// <summary>倒计时秒级刷新（跨过当日 0 点时顺带恢复可领取态）。</summary>
        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);
            UpdateShopLayout();

            m_DailyClaimRefreshTimer += realElapseSeconds;
            if (m_DailyClaimRefreshTimer < 1f) return;
            m_DailyClaimRefreshTimer = 0f;
            RefreshShopItemStates();
        }

        /// <summary>非入场打开时直接显示（不播入场动画），对齐 RankingUIPanel。</summary>
        protected override Tween OnOpenUIAnimation()
        {
            if (m_PlayEntrance) return base.OnOpenUIAnimation();
            GetComponent<CanvasGroup>().alpha = 1f;
            return null;
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            // 首次自动滚动若还在播，先停掉再记忆位置（存玩家实际看到的位置）。
            m_AutoScrollTween?.Kill(false);
            m_AutoScrollTween = null;


            // 只在首页上下文记忆浏览位置；其它上下文（如金币不足弹窗）不覆盖首页存的位置。
            if (m_procedureMenu != null && m_ScrollRect != null)
            {
                m_procedureMenu.ShopScrollPosition = m_ScrollRect.verticalNormalizedPosition;
            }

            CloseShopOffers();
            base.OnClose(isShutdown, userData);
        }

        /// <summary>列表回到顶部（入场打开时）。</summary>
        private void ResetScrollPosition()
        {
            if (m_ScrollRect == null)
            {
                return;
            }

            m_ScrollRect.StopMovement();
            m_ScrollRect.verticalNormalizedPosition = 1f;
        }

        /// <summary>恢复上次浏览位置（首页二次打开时；没存过则保持顶部）。</summary>
        private void RestoreScrollPosition()
        {
            if (m_ScrollRect == null)
            {
                return;
            }

            float remembered = m_procedureMenu != null ? m_procedureMenu.ShopScrollPosition : -1f;
            if (remembered < 0f)
            {
                return;
            }

            // A reopened panel may be a new pooled instance whose section layout has not run yet.
            if (m_ScrollRect.content != null)
                LayoutRebuilder.ForceRebuildLayoutImmediate(m_ScrollRect.content);
            Canvas.ForceUpdateCanvases();
            m_ScrollRect.verticalNormalizedPosition = Mathf.Clamp01(remembered);
        }

        /// <summary>
        /// 首次打开商店自动展示每日金币：一次性行为（存档标记 FirstShopAutoScrollShown），
        /// 停 1s 后用 3s OutCubic 将每日金币整栏中心对齐 Viewport 中心（unscaled）。
        /// 关键对齐点：以「是否真的产生位移」判定并写标记 —— 可滚距离随屏幕宽高比变化，
        /// 个别比例下列表本无可滚空间、动画跑了也不动，此时不写标记，机会留给下次，避免被白吃掉。
        /// </summary>
        private void TryStartFirstOpenAutoScroll()
        {
            if (m_ScrollRect == null || GameEntry.SaveData == null ||
                GameEntry.SaveData.GetEventData(FirstOpenAutoScrollEventKey))
            {
                return;
            }

            RectTransform dailyCoins = null;
            foreach (var section in m_Sections)
                if (string.Equals(section.Key.sectionId, "Claims", StringComparison.Ordinal) &&
                    section.Value != null && section.Value.gameObject.activeInHierarchy)
                {
                    dailyCoins = section.Value.transform as RectTransform;
                    break;
                }
            if (dailyCoins == null || m_ScrollRect.content == null) return;
            LayoutRebuilder.ForceRebuildLayoutImmediate(m_ScrollRect.content);
            Canvas.ForceUpdateCanvases();
            if (!TryGetCenteredScrollPosition(m_ScrollRect, dailyCoins, out float targetPos)) return;

            float startPos = m_ScrollRect.verticalNormalizedPosition;
            m_AutoScrollTween?.Kill(false);
            m_AutoScrollTween = m_ScrollRect
                .DOVerticalNormalizedPos(targetPos, FirstOpenAutoScrollDuration)
                .SetDelay(FirstOpenAutoScrollDelay)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .OnComplete(() =>
                {
                    m_AutoScrollTween = null;
                    float endPos = m_ScrollRect != null ? m_ScrollRect.verticalNormalizedPosition : startPos;
                    if (Mathf.Abs(endPos - startPos) > 0.01f)
                    {
                        GameEntry.SaveData?.SetEventData(FirstOpenAutoScrollEventKey);
                    }
                });
        }

        // Use Viewport coordinates so anchors, pivots and Canvas scaling do not change the destination.
        private static bool TryGetCenteredScrollPosition(ScrollRect scrollRect, RectTransform target, out float position)
        {
            position = 1f;
            if (scrollRect == null || scrollRect.content == null || target == null) return false;
            RectTransform viewport = scrollRect.viewport != null
                ? scrollRect.viewport : scrollRect.transform as RectTransform;
            if (viewport == null) return false;

            var corners = new Vector3[4];
            scrollRect.content.GetWorldCorners(corners);
            float contentMin = float.PositiveInfinity, contentMax = float.NegativeInfinity;
            foreach (Vector3 corner in corners)
            {
                float y = viewport.InverseTransformPoint(corner).y;
                contentMin = Mathf.Min(contentMin, y);
                contentMax = Mathf.Max(contentMax, y);
            }
            float hiddenHeight = contentMax - contentMin - viewport.rect.height;
            if (hiddenHeight <= 0.01f) return false;

            float targetCenter = viewport.InverseTransformPoint(target.TransformPoint(target.rect.center)).y;
            position = Mathf.Clamp01((targetCenter - contentMin - viewport.rect.height * 0.5f) / hiddenHeight);
            return true;
        }

        /// <summary>玩家操控列表（按下/拖动/滚轮）：立即取消首次自动滚动，并记为已展示（首次机会已交给玩家自己）。</summary>
        private void CancelFirstOpenAutoScroll()
        {
            if (m_AutoScrollTween == null || !m_AutoScrollTween.IsActive())
            {
                return;
            }

            m_AutoScrollTween.Kill(false);
            m_AutoScrollTween = null;
            GameEntry.SaveData?.SetEventData(FirstOpenAutoScrollEventKey);
        }

        private void OnClickClose()
        {
            PlayUISound(SoundId.UI_Close);
            Close();
        }
    }
}
