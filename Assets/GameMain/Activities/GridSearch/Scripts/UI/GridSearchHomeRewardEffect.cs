using System;
using Coffee.UIExtensions;
using DG.Tweening;
using UnityEngine;
using UnityGameFramework.Runtime;

namespace Lokas.Activities.GridSearch.UI
{
    [RequireComponent(typeof(UIParticle))]
    public sealed class GridSearchHomeRewardEffect : MonoBehaviour
    {
        internal const float BurstLifetime = .44f;
        private static readonly Color32 TrailColor = new Color32(255, 209, 97, 250);
        private static readonly Color32 BurstColor = new Color32(255, 213, 97, 255);

        [SerializeField] private ParticleSystem m_Stars;
        private RectTransform m_Rect;
        private Camera m_Camera;

        internal void Initialize(Camera camera)
        {
            m_Rect = (RectTransform)transform;
            m_Camera = camera;
            GetComponent<UIParticle>().Play();
        }

        internal FlyItemMoveSettings WithTrail(CurveMoveSettings curve) => new TrailMove(this, curve);

        internal static Tween CreateHammerAppearance(FlyItemUI view, float duration, Action onReveal)
        {
            RectTransform rect = view.Rect;
            rect.localScale = new Vector3(.32f, .2f, 1f);
            rect.localRotation = Quaternion.Euler(0f, 0f, -24f);
            float rise = duration * .6f;
            float settle = duration - rise;
            var sequence = DOTween.Sequence()
                .Append(rect.DOScale(1.22f, rise).SetEase(Ease.OutCubic))
                .Join(rect.DOLocalRotate(new Vector3(0f, 0f, 8f), rise).SetEase(Ease.OutQuad))
                .Append(rect.DOScale(1f, settle).SetEase(Ease.OutQuad))
                .Join(rect.DOLocalRotate(Vector3.zero, settle).SetEase(Ease.OutQuad));

            if (view.Fade != null)
            {
                view.Fade.alpha = 0f;
                sequence.Insert(0f, view.Fade.DOFade(1f, duration * .45f).SetEase(Ease.OutQuad));
            }
            sequence.InsertCallback(duration * .1f, () => onReveal());
            return sequence;
        }

        internal void PlayBurst(Vector2 screenPosition, bool finalImpact)
        {
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(m_Rect, screenPosition, m_Camera,
                    out Vector2 center)) return;

            Emit(center, Vector2.zero, finalImpact ? 122f : 96f, .21f,
                new Color32(255, 243, 174, 255), 0f);
            int count = finalImpact ? 12 : 8;
            float radius = finalImpact ? 61f : 55f;
            float lifetime = finalImpact ? BurstLifetime : .34f;
            for (int i = 0; i < count; i++)
            {
                float angle = (i + .35f) * (2f * Mathf.PI / count);
                var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                float size = i % 2 == 0 ? 48f : 34f;
                Emit(center + direction * radius, direction * (150f + 25f * (i % 3)), size,
                    lifetime, BurstColor, i * 17f);
            }
        }

        private void EmitTrail(Vector2 screenPosition)
        {
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(m_Rect, screenPosition, m_Camera,
                    out Vector2 position))
                Emit(position, Vector2.zero, 36f, .22f, TrailColor, 0f);
        }

        private void Emit(Vector2 position, Vector2 velocity, float size, float lifetime, Color32 color, float rotation)
        {
            m_Stars.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startSize = size,
                startLifetime = lifetime,
                startColor = color,
                rotation = rotation
            }, 1);
        }

        // Uses the same path as the hammer and deposits particles in the stationary home canvas.
        private sealed class TrailMove : FlyItemMoveSettings
        {
            private readonly GridSearchHomeRewardEffect m_Effect;
            private readonly CurveMoveSettings m_Curve;

            public TrailMove(GridSearchHomeRewardEffect effect, CurveMoveSettings curve)
            {
                m_Effect = effect;
                m_Curve = curve;
                duration = curve.duration;
            }

            public override Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float seconds)
            {
                var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
                Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                Transform parent = rect.parent;
                Vector2 last = departure;
                return m_Curve.CreateFlight(rect, departure, end, seconds).OnUpdate(() =>
                {
                    if (m_Effect == null || !m_Effect.isActiveAndEnabled) return;
                    Vector2 current = rect.anchoredPosition;
                    int steps = Mathf.Min(6, Mathf.FloorToInt(Vector2.Distance(last, current) / 16f));
                    if (steps == 0) return;
                    for (int i = 0; i < steps; i++)
                    {
                        Vector2 point = Vector2.Lerp(last, current, (float)i / steps);
                        Vector3 world = rect.position + parent.TransformVector(point - current);
                        m_Effect.EmitTrail(RectTransformUtility.WorldToScreenPoint(camera, world));
                    }
                    last = current;
                });
            }
        }
    }
}
