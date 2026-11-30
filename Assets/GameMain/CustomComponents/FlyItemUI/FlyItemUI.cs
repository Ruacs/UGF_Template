using System;
using DG.Tweening;
using GameFramework.ObjectPool;
using Spine.Unity;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Lokas;

namespace UnityGameFramework.Runtime
{
    /// <summary>Prefab owns layout. Code binds content, optionally sizes the icon, and animates the root.</summary>
    public class FlyItemUI : MonoBehaviour, IPoolable
    {
        public Image icon;
        [SerializeField] private RectTransform rect;
        [SerializeField] private TMP_Text m_Text;
        [SerializeField] private CanvasGroup m_Fade;
        [SerializeField] private SkeletonGraphic m_CoinSpine;
        private Sequence m_Sequence;
        private Spine.Bone m_CoinShadow;
        private Vector2 m_CoinShadowOffset;
        private float m_CoinShadowLift;
        private Vector2 m_DefaultIconSizeDelta;
        private Vector2 m_DefaultIconPosition;
        private Vector2 m_DefaultTextPosition;
        private bool m_HasDefaultIconSize;
        public RectTransform Rect => rect;
        public TMP_Text Text => m_Text;
        public CanvasGroup Fade => m_Fade;

        public void OnSpawn()
        {
            // 首次取出时缓存，兼容实例在非激活池节点下创建、Awake 尚未执行的情况。
            if (!m_HasDefaultIconSize)
            {
                m_DefaultIconSizeDelta = icon.rectTransform.sizeDelta;
                m_DefaultIconPosition = icon.rectTransform.anchoredPosition;
                if (m_Text != null) m_DefaultTextPosition = m_Text.rectTransform.anchoredPosition;
                m_HasDefaultIconSize = true;
            }
            icon.rectTransform.sizeDelta = m_DefaultIconSizeDelta;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            if (m_Fade != null) { m_Fade.alpha = 1; m_Fade.blocksRaycasts = false; m_Fade.interactable = false; }
        }
        public void OnRecycle()
        {
            m_Sequence?.Kill(false);
            m_Sequence = null;
            ResetCoinShadow();
            if (m_CoinSpine != null) m_CoinSpine.gameObject.SetActive(false);
            icon.sprite = null;
            if (m_HasDefaultIconSize) icon.rectTransform.sizeDelta = m_DefaultIconSizeDelta;
            icon.rectTransform.anchoredPosition = m_DefaultIconPosition;
            if (m_Text != null)
            {
                m_Text.text = string.Empty;
                m_Text.rectTransform.anchoredPosition = m_DefaultTextPosition;
            }
            rect.anchoredPosition = Vector2.zero;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            gameObject.SetActive(false);
        }

        internal void Play(FlyItemUIData data, Vector2 start, Vector2 end, float delay, Action arrived,
            Action flightStarted = null, Action appearanceStarted = null, float departureDelay = 0f, Vector2? bendSide = null)
        {
            m_Sequence?.Kill(false);
            icon.sprite = data.sprite;
            icon.enabled = data.sprite != null;
            icon.raycastTarget = false;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            bool matchesTarget = TryGetReferenceSize(data.sizeReference, out var referenceSize);
            Vector2 size = matchesTarget ? referenceSize : data.size;
            float iconScale = Mathf.Max(.01f, data.iconScale);
            if (iconScale != 1f && (size.x <= 0f || size.y <= 0f))
                size = icon.rectTransform.rect.size;
            size *= iconScale;
            if (size.x > 0f && size.y > 0f)
            {
                icon.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, size.x);
                icon.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, size.y);
            }
            if (m_Text != null)
            {
                m_Text.text = data.text ?? string.Empty;
                m_Text.raycastTarget = false;
                if (data.cornerQuantity)
                {
                    icon.rectTransform.anchoredPosition = Vector2.zero;
                    m_Text.rectTransform.anchoredPosition =
                        Vector2.Scale(icon.rectTransform.rect.size, new Vector2(.45f, -.40f));
                }
            }
            gameObject.SetActive(true);
            rect.anchoredPosition = start;
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            if (m_Fade != null) m_Fade.alpha = 1;
            bool playCoinSpine = PrepareCoinSpine(data.isGold);
            if (playCoinSpine) icon.enabled = false;
            var animation = data.animation ?? new FlyItemAnimationSettings();
            var appearance = animation.appear ?? new FlyItemAppearSettings();
            var move = animation.move ?? new CurveMoveSettings();
            float appear = Mathf.Max(0.01f, appearance.duration);
            float duration = Mathf.Max(0.01f, move.duration);
            Vector2 departure = move.GetDeparture(start);
            // 提前保存所有权，构建自定义动画失败时，调用方也能通过回收清理主序列。
            m_Sequence = DOTween.Sequence().SetUpdate(true);
            m_Sequence.AppendInterval(Mathf.Max(0, delay));
            float at = m_Sequence.Duration();
            AppendAppearance(m_Sequence, data, appearance.preset, appear);
            if (playCoinSpine) m_Sequence.InsertCallback(at, PlayCoinSpine);
            if (appearanceStarted != null) m_Sequence.InsertCallback(at, () => appearanceStarted());
            float preparationDuration = move.GetPreparationDuration(appear);
            if (preparationDuration > 0)
            {
                var preparation = move.CreatePreparation(rect, departure, preparationDuration);
                if (preparation != null) m_Sequence.Insert(at, preparation);
            }
            m_Sequence.AppendInterval(Mathf.Max(0, animation.holdDuration) + departureDelay);
            if (flightStarted != null) m_Sequence.AppendCallback(() => flightStarted());
            Tween flight = move is RewardArcMoveSettings rewardMotion && bendSide.HasValue
                ? rewardMotion.CreateFlight(rect, departure, end, duration, bendSide.Value)
                : move.CreateFlight(rect, departure, end, duration);
            m_Sequence.Append(flight);
            m_Sequence.Join(rect.DOScale(matchesTarget ? 1f : .65f, duration).SetEase(Ease.InQuad));
            if (playCoinSpine)
                m_Sequence.Join(DOVirtual.Float(0f, 1f, duration, progress =>
                {
                    float lift = Mathf.Min(progress * duration / .10f, (1f - progress) * duration / .12f);
                    m_CoinShadowLift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(lift));
                }).SetEase(Ease.Linear));
            m_Sequence.OnComplete(() => arrived?.Invoke());
        }

        private bool PrepareCoinSpine(bool useCoinSpine)
        {
            if (m_CoinSpine == null) return false;
            ResetCoinShadow();
            m_CoinSpine.gameObject.SetActive(false);
            if (!useCoinSpine || string.IsNullOrEmpty(m_CoinSpine.startingAnimation)) return false;

            var asset = m_CoinSpine.skeletonDataAsset;
            var skeleton = asset != null ? asset.GetSkeletonData(true) : null;
            if (skeleton == null || skeleton.Width <= 0f || skeleton.Height <= 0f ||
                skeleton.FindAnimation(m_CoinSpine.startingAnimation) == null) return false;

            var canvas = icon.canvas;
            float units = asset.scale * (canvas != null ? canvas.referencePixelsPerUnit : 1f);
            var nativeSize = new Vector2(skeleton.Width, skeleton.Height) * units;
            var iconSize = icon.rectTransform.rect.size;
            float scale = Mathf.Min(iconSize.x / nativeSize.x, iconSize.y / nativeSize.y);
            var spineRect = m_CoinSpine.rectTransform;
            spineRect.sizeDelta = nativeSize;
            spineRect.pivot = new Vector2(-skeleton.X / skeleton.Width, -skeleton.Y / skeleton.Height);
            spineRect.localScale = Vector3.one * scale;
            spineRect.anchoredPosition = Vector2.Scale(spineRect.pivot - Vector2.one * 0.5f, nativeSize) * scale;
            return true;
        }

        private void PlayCoinSpine()
        {
            m_CoinSpine.gameObject.SetActive(true);
            m_CoinSpine.AnimationState.ClearTracks();
            m_CoinSpine.Skeleton.SetToSetupPose();
            m_CoinShadow = m_CoinSpine.Skeleton.FindBone("coin_shadow");
            float width = m_CoinSpine.Skeleton.Data.Width * m_CoinSpine.skeletonDataAsset.scale;
            m_CoinShadowOffset = new Vector2(.084f, -.30f) * width;
            m_CoinSpine.UpdateLocal -= ApplyCoinShadow;
            m_CoinSpine.UpdateLocal += ApplyCoinShadow;
            m_CoinSpine.AnimationState.SetAnimation(0, m_CoinSpine.startingAnimation, m_CoinSpine.startingLoop);
            m_CoinSpine.Update(0f);
        }

        private void ApplyCoinShadow(ISkeletonAnimation animation)
        {
            if (m_CoinShadow == null) return;
            m_CoinShadow.X = m_CoinShadow.Data.X + m_CoinShadowOffset.x * m_CoinShadowLift;
            m_CoinShadow.Y = m_CoinShadow.Data.Y + m_CoinShadowOffset.y * m_CoinShadowLift;
        }

        private void ResetCoinShadow()
        {
            m_CoinShadowLift = 0;
            if (m_CoinShadow != null)
            {
                m_CoinShadow.X = m_CoinShadow.Data.X;
                m_CoinShadow.Y = m_CoinShadow.Data.Y;
                m_CoinShadow = null;
            }
            if (m_CoinSpine != null) m_CoinSpine.UpdateLocal -= ApplyCoinShadow;
        }

        private bool TryGetReferenceSize(RectTransform reference, out Vector2 size)
        {
            size = Vector2.zero;
            if (reference == null || !(icon.rectTransform.parent is RectTransform parent)) return false;
            var sourceCanvas = reference.GetComponentInParent<Canvas>()?.rootCanvas;
            var flightCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
            if (sourceCanvas == null || flightCanvas == null) return false;
            Camera sourceCamera = sourceCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : sourceCanvas.worldCamera;
            Camera flightCamera = flightCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : flightCanvas.worldCamera;
            var corners = new Vector3[4];
            reference.GetWorldCorners(corners);
            for (int i = 0; i < 4; i++)
            {
                var screen = RectTransformUtility.WorldToScreenPoint(sourceCamera, corners[i]);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screen, flightCamera, out var point))
                    return false;
                corners[i] = point;
            }
            Vector3 scale = icon.rectTransform.localScale;
            if (Mathf.Abs(scale.x) < 0.001f || Mathf.Abs(scale.y) < 0.001f) return false;
            size = new Vector2(Vector3.Distance(corners[0], corners[3]) / Mathf.Abs(scale.x),
                Vector3.Distance(corners[0], corners[1]) / Mathf.Abs(scale.y));
            return size.x > 0f && size.y > 0f;
        }

        private void AppendAppearance(Sequence sequence, FlyItemUIData data, FlyItemAppear preset, float duration)
        {
            float at = sequence.Duration();
            sequence.AppendInterval(duration);
            Tween appearance = data.customAppear != null
                ? data.customAppear(this, duration) : CreateAppearance(preset, duration);
            if (data.customAppear != null && appearance == null)
                throw new InvalidOperationException("FlyItem customAppear must return a new Tween or Sequence.");
            if (appearance != null)
            {
                float total = appearance.Duration(true) + appearance.Delay();
                if (!appearance.IsActive() || appearance.Loops() < 0 || float.IsNaN(total) || total > duration + 0.001f)
                {
                    appearance.Kill(false);
                    throw new InvalidOperationException("FlyItem appearance must be active, finite and fit within animation.appear.duration.");
                }
                sequence.Insert(at, appearance);
            }
            else
            {
                // None（或无 CanvasGroup 的 Fade）在错峰延迟结束后直接显示。
                rect.localScale = Vector3.zero;
                sequence.InsertCallback(at, () => rect.localScale = Vector3.one);
            }
        }

        private Tween CreateAppearance(FlyItemAppear appear, float duration)
        {
            switch (appear)
            {
                case FlyItemAppear.Fade:
                    if (m_Fade == null) return null;
                    m_Fade.alpha = 0;
                    return m_Fade.DOFade(1f, duration);
                case FlyItemAppear.Scale:
                    rect.localScale = Vector3.zero;
                    return rect.DOScale(1f, duration).SetEase(Ease.OutBack);
                case FlyItemAppear.None:
                    return null;
                default:
                    rect.localScale = Vector3.zero;
                    var pop = DOTween.Sequence().Append(rect.DOScale(1f, duration).SetEase(Ease.OutBack));
                    if (m_Fade != null)
                    {
                        m_Fade.alpha = 0;
                        pop.Join(m_Fade.DOFade(1f, duration));
                    }
                    return pop;
            }
        }

        private void OnDestroy()
        {
            m_Sequence?.Kill(false);
            ResetCoinShadow();
        }
    }
}
