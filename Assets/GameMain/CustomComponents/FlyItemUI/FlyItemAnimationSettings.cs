using System;
using DG.Tweening;
using UnityEngine;

namespace Lokas
{
    /// <summary>可复用的动画参数；播放时只读，不保存 Tween 或实例状态。</summary>
    [Serializable]
    public sealed class FlyItemAnimationSettings
    {
        public FlyItemAppearSettings appear = new FlyItemAppearSettings();
        public float holdDuration;
        [SerializeReference] public FlyItemMoveSettings move = new CurveMoveSettings();
    }

    [Serializable]
    public sealed class FlyItemAppearSettings
    {
        public UnityGameFramework.Runtime.FlyItemAppear preset = UnityGameFramework.Runtime.FlyItemAppear.PopFade;
        public float duration = 0.2f;
    }

    /// <summary>运动类型由派生配置决定。新增运动只需派生此类，无需扩展播放数据。</summary>
    [Serializable]
    public abstract class FlyItemMoveSettings
    {
        public float duration = 0.7f;
        public Ease ease = Ease.InOutQuad;
        public virtual Vector2 GetDeparture(Vector2 start) => start;
        public virtual float GetPreparationDuration(float appearDuration) => 0;
        public virtual Tween CreatePreparation(RectTransform rect, Vector2 departure, float duration) => null;
        public abstract Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float duration);
    }

    [Serializable]
    public sealed class DirectMoveSettings : FlyItemMoveSettings
    {
        public override Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float duration)
            => rect.DOAnchorPos(end, duration).SetEase(ease);
    }

    [Serializable]
    public sealed class CurveMoveSettings : FlyItemMoveSettings
    {
        [Tooltip("控制点沿起终点连线法向的偏移，负数向另一侧弯曲，单位为 UI 单位。")]
        public float height = 200f;

        public override Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float duration)
        {
            Vector2 direction = end - departure;
            Vector2 normal = direction.sqrMagnitude > 0.001f
                ? new Vector2(-direction.y, direction.x).normalized : Vector2.up;
            Vector2 control = (departure + end) * 0.5f + normal * height;
            float progress = 0;
            return DOTween.To(() => progress, value =>
            {
                progress = value;
                float u = 1 - value;
                rect.anchoredPosition = u * u * departure + 2 * u * value * control + value * value * end;
            }, 1f, duration).SetEase(ease);
        }
    }

    internal sealed class RewardArcMoveSettings : FlyItemMoveSettings
    {
        internal const float RetreatSeconds = .14f;
        internal const float TravelSeconds = .68f;
        private const float MaxRetreat = 32f;
        private const float MaxBend = 280f;
        private const float CoinSpawnSide = 100f;
        private const float PreferredCoinSpacing = 42f;
        private const int CoinSampleAttempts = 16;
        private static readonly System.Random s_CoinVisualRandom = new System.Random();

        internal RewardArcMoveSettings()
        {
            duration = RetreatSeconds + TravelSeconds;
            ease = Ease.InOutSine;
        }

        public override Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float duration)
            => CreateFlight(rect, departure, end, duration, GetBendSide(departure, end, ((RectTransform)rect.parent).rect));

        internal Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float duration, Vector2 bendSide)
        {
            Vector2 delta = end - departure;
            Vector2 direction = delta.normalized;
            Vector2 retreatDirection = -direction;
            var viewport = ((RectTransform)rect.parent).rect;
            float retreat = Mathf.Min(MaxRetreat, delta.magnitude * .12f);
            retreat = Mathf.Min(retreat, AvailableDistance(departure, retreatDirection, viewport));
            Vector2 turn = departure + retreatDirection * retreat;

            Vector2 middle = (turn + end) * .5f;
            Vector2 normal = NormalToward(direction, bendSide);
            float bend = Mathf.Min(Vector2.Distance(turn, end) * .36f, MaxBend);
            bend = Mathf.Min(bend, AvailableDistance(middle, normal, viewport));
            Vector2 control = middle + normal * bend;
            float retreatDuration = duration * (RetreatSeconds / (RetreatSeconds + TravelSeconds));

            return DOTween.Sequence()
                .Append(rect.DOAnchorPos(turn, retreatDuration).SetEase(Ease.OutSine))
                .Append(DOVirtual.Float(0f, 1f, duration - retreatDuration, progress =>
                {
                    Vector2 from = Vector2.LerpUnclamped(turn, control, progress);
                    Vector2 to = Vector2.LerpUnclamped(control, end, progress);
                    rect.anchoredPosition = Vector2.LerpUnclamped(from, to, progress);
                }).SetEase(ease));
        }

        internal static Vector2 GetBendSide(Vector2 start, Vector2 end, Rect viewport)
        {
            Vector2 delta = end - start;
            Vector2 side = Mathf.Abs(delta.y) >= Mathf.Abs(delta.x) ? Vector2.right : Vector2.up;
            Vector2 normal = NormalToward(delta.normalized, side);
            Vector2 middle = (start + end) * .5f;
            float space = AvailableDistance(middle, normal, viewport);
            float bend = Mathf.Min(delta.magnitude * .36f, MaxBend);
            // Choose the alternative once for the batch when the preferred side is crowded by an edge.
            return space < bend * .55f && AvailableDistance(middle, -normal, viewport) > space ? -side : side;
        }

        internal static Rect GetCoinSpawnArea(Vector2 start, Rect viewport)
        {
            Vector2 extent = Vector2.Min(Vector2.one * (CoinSpawnSide * .5f), viewport.size * .5f);
            Vector2 center = new Vector2(
                Mathf.Clamp(start.x, viewport.xMin + extent.x, viewport.xMax - extent.x),
                Mathf.Clamp(start.y, viewport.yMin + extent.y, viewport.yMax - extent.y));
            return new Rect(center - extent, extent * 2f);
        }

        internal static Vector2[] SampleCoinOrigins(Rect area, int count, System.Random random = null)
        {
            random ??= s_CoinVisualRandom;
            var origins = new Vector2[count];
            float preferredSpacingSquared = PreferredCoinSpacing * PreferredCoinSpacing;
            for (int i = 0; i < count; i++)
            {
                float bestSpacingSquared = -1f;
                for (int attempt = 0; attempt < CoinSampleAttempts; attempt++)
                {
                    var candidate = new Vector2(
                        Mathf.Lerp(area.xMin, area.xMax, (float)random.NextDouble()),
                        Mathf.Lerp(area.yMin, area.yMax, (float)random.NextDouble()));
                    float closestSquared = float.PositiveInfinity;
                    for (int j = 0; j < i; j++)
                        closestSquared = Mathf.Min(closestSquared, (candidate - origins[j]).sqrMagnitude);
                    if (closestSquared > bestSpacingSquared)
                    {
                        bestSpacingSquared = closestSquared;
                        origins[i] = candidate;
                    }
                    if (closestSquared >= preferredSpacingSquared) break;
                }
            }
            return origins;
        }

        private static Vector2 NormalToward(Vector2 direction, Vector2 side)
        {
            Vector2 normal = Vector2.Perpendicular(direction);
            return Vector2.Dot(normal, side) < 0 ? -normal : normal;
        }

        private static float AvailableDistance(Vector2 start, Vector2 direction, Rect viewport)
            => Mathf.Min(AvailableDistance(start.x, direction.x, viewport.xMin, viewport.xMax),
                AvailableDistance(start.y, direction.y, viewport.yMin, viewport.yMax));

        private static float AvailableDistance(float start, float direction, float min, float max)
        {
            const float edgePadding = 18f;
            if (Mathf.Abs(direction) < .001f) return float.PositiveInfinity;
            float edge = direction < 0 ? min + edgePadding : max - edgePadding;
            return Mathf.Max(0, (edge - start) / direction);
        }
    }

    [Serializable]
    public sealed class SpreadMoveSettings : FlyItemMoveSettings
    {
        public float radius = 90f;
        [Tooltip("散开时长；不大于 0 时跟随出现时长。两者均结束后进入停留阶段。")]
        public float spreadDuration;
        public override Vector2 GetDeparture(Vector2 start)
            => start + UnityEngine.Random.insideUnitCircle * radius;
        public override float GetPreparationDuration(float appearDuration)
            => spreadDuration > 0 ? Mathf.Max(0.01f, spreadDuration) : appearDuration;
        public override Tween CreatePreparation(RectTransform rect, Vector2 departure, float duration)
            => rect.DOAnchorPos(departure, duration).SetEase(Ease.OutBack);
        public override Tween CreateFlight(RectTransform rect, Vector2 departure, Vector2 end, float duration)
            => rect.DOAnchorPos(end, duration).SetEase(ease);
    }
}
