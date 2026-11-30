using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using UnityEngine;
using UnityGameFramework.Runtime;

namespace Lokas
{
    // Legacy request shape. Ordinary reward motion comes from the shared presets.
    public struct ItemInfo
    {
        public int count;
        public Sprite sprite;
        public Vector2 startPos, endPos;
        public Action onComplete;
        public bool useOneByOne;
        public float oneByOneDelay, speedMultiplier;
        public bool useSingleFly;
        public float appearDuration, holdDuration, moveDuration;
        public bool positionsAreScreen;
        internal RectTransform sizeReference;
        internal bool playGoldArrivalEffect;
    }

    internal enum RewardFlightKind { Gold, Prop, Power, Collector }

    internal sealed class RewardFlightRequest
    {
        internal UGuiForm Source;
        internal Sprite Sprite;
        internal string Text;
        internal FlyItemStyle Style;
        internal long Amount = 1;
        internal int BatchIndex;
        internal Vector2 Start;
        internal Vector2? End;
        internal float IconScale = 1f;
        internal RectTransform SizeReference;
        internal Action<float> OnFirstArrived;
    }

    internal sealed class RewardFlightFeedback
    {
        internal readonly HashSet<RewardFlightKind> Started = new();
        internal readonly HashSet<(RewardFlightKind, Vector2)> Arrived = new();
    }

    public class RewardFlightUIPanel : UGuiForm
    {
        private const int MaxGoldIcons = 10;
        private const float RewardStagger = .045f;
        private const float GoldStagger = .06f;
        private const float GoldBatchRevealHold = .10f;
        private const float ArrivalEffectScale = .65f;
        private static readonly FlyItemAnimationSettings s_RewardAnimation = new()
        {
            appear = new FlyItemAppearSettings { duration = .14f },
            move = new RewardArcMoveSettings()
        };
        private static readonly FlyItemAnimationSettings s_CollectorAnimation = new()
        {
            appear = new FlyItemAppearSettings { duration = .16f },
            holdDuration = .06f,
            move = new CurveMoveSettings { duration = .54f, height = 140f, ease = Ease.InOutSine }
        };

        [SerializeField] private RectTransform m_FlightRoot;
        [SerializeField, Min(.01f), InspectorName("奖励道具图标倍率")]
        [Tooltip("普通道具飞行图标的尺寸倍率，在预制体或目标参考尺寸上叠加。金币、体力和收集物不受影响。")]
        private float m_PropIconScale = 1.4f;
        private readonly HashSet<FlyItemFlight> m_Flights = new();
        private readonly HashSet<int> m_ArrivalEffects = new();
        private static int? s_LoadingSerial;
        private static int s_Waiters;
        private float m_IdleSince;
        public int ActiveFlightCount => m_Flights.Count;
        internal bool IsPresentingReward => m_Flights.Count > 0 || m_ArrivalEffects.Count > 0 || s_Waiters > 0;
        public RectTransform FlightRoot => m_FlightRoot;

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            s_LoadingSerial = null;
            SetBlocksRaycasts(false);
            GetComponent<CanvasGroup>().interactable = false;
            m_IdleSince = Time.unscaledTime;
        }
        protected override Tween OnOpenUIAnimation()
        {
            GetComponent<CanvasGroup>().alpha = 1;
            return null;
        }
        protected override void OnUpdate(float elapsed, float realElapsed)
        {
            base.OnUpdate(elapsed, realElapsed);
            if (m_ArrivalEffects.Count > 0) m_ArrivalEffects.RemoveWhere(id => !IsArrivalEffectActive(id));
            if (IsPresentingReward) m_IdleSince = Time.unscaledTime;
            else if (Time.unscaledTime - m_IdleSince > 0.2f) Close(false);
        }
        protected override void OnClose(bool isShutdown, object userData)
        {
            foreach (var flight in m_Flights) flight.Dispose();
            m_Flights.Clear();
            foreach (int id in m_ArrivalEffects) HideArrivalEffect(id);
            m_ArrivalEffects.Clear();
            base.OnClose(isShutdown, userData);
        }

        private static int? PlayRewardEffect(Vector2 screenPosition, int typeId, float lifetime, float scale)
        {
            var entity = GameEntry.Entity;
            if (entity == null || GameEntry.UI.GetUIForm(UIFormId.RewardFlightUIPanel) is not RewardFlightUIPanel panel)
                return null;

            int id = entity.GenerateSerialId();
            panel.m_ArrivalEffects.Add(id);
            entity.ShowUIEffect(new UIEffectData(id, typeId)
            {
                Parent = panel.m_FlightRoot,
                CanvasRect = panel.m_FlightRoot,
                SpawnScreenPos = screenPosition,
                KeepTime = lifetime,
                Scale = Vector3.one * scale
            });
            return id;
        }

        internal static void HideArrivalEffect(int id)
        {
            if (IsArrivalEffectActive(id)) GameEntry.Entity.HideEntity(id);
        }

        private static bool IsArrivalEffectActive(int id)
        {
            var entity = GameEntry.Entity;
            return entity != null && (entity.HasEntity(id) || entity.IsLoadingEntity(id));
        }

        private static async UniTask<RewardFlightUIPanel> AcquireAsync(CancellationToken token)
        {
            if (GameEntry.UI == null) throw new InvalidOperationException("UI is unavailable.");
            s_Waiters++;
            try
            {
                float deadline = Time.realtimeSinceStartup + 15;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var panel = GameEntry.UI.GetUIForm(UIFormId.RewardFlightUIPanel) as RewardFlightUIPanel;
                    if (panel != null) return panel;
                    if (!s_LoadingSerial.HasValue)
                    {
                        s_LoadingSerial = GameEntry.UI.OpenUIForm(UIFormId.RewardFlightUIPanel);
                        if (!s_LoadingSerial.HasValue) throw new InvalidOperationException("Could not open flight UI.");
                    }
                    await UniTask.Yield(PlayerLoopTiming.Update, token);
                    if (Time.realtimeSinceStartup >= deadline ||
                        (s_LoadingSerial.HasValue && !GameEntry.UI.IsLoadingUIForm(s_LoadingSerial.Value) &&
                         !GameEntry.UI.HasUIForm(s_LoadingSerial.Value)))
                        throw new InvalidOperationException("Flight UI loading failed or timed out.");
                }
            }
            finally
            {
                s_Waiters--;
                if (s_Waiters == 0 && s_LoadingSerial.HasValue)
                {
                    int serial = s_LoadingSerial.Value;
                    s_LoadingSerial = null;
                    if (GameEntry.UI.IsLoadingUIForm(serial)) GameEntry.UI.CloseUIForm(serial);
                }
            }
        }

        internal static bool TryGetPublicRewardTarget(RewardFlightKind kind, Canvas canvas, out Vector2 position)
        {
            position = default;
            if (canvas == null) return false;
            var home = GameEntry.UI?.GetUIForm(UIFormId.MainUIPanel) as MainUIPanel;
            RectTransform target = kind switch
            {
                RewardFlightKind.Gold => home?.GetComponentInChildren<GoldCurrency>()?.IconRect,
                RewardFlightKind.Prop => home?.RewardStartTarget,
                _ => null
            };
            if (target == null || !target.gameObject.activeInHierarchy) return false;
            Canvas root = canvas.rootCanvas;
            Camera camera = root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
            position = RectTransformUtility.WorldToScreenPoint(camera, target.TransformPoint(target.rect.center));
            return canvas.pixelRect.Contains(position);
        }

        internal static async UniTask<bool> PlayRewardAsync(RewardFlightKind kind, RewardFlightRequest request,
            CancellationToken token = default, RewardFlightFeedback feedback = null)
        {
            token.ThrowIfCancellationRequested();
            if (request.Sprite == null && (request.Style == FlyItemStyle.IconOnly || string.IsNullOrEmpty(request.Text)))
                return false;

            Vector2 end;
            if (request.End.HasValue)
            {
                end = request.End.Value;
            }
            else
            {
                Canvas canvas = request.Source != null ? request.Source.GetComponent<Canvas>()?.rootCanvas : null;
                if (!TryGetPublicRewardTarget(kind, canvas, out end)) return false;
            }

            bool gold = kind == RewardFlightKind.Gold;
            bool completed = false;
            int? effect = null;
            var appearanceEffects = new List<int>();
            try
            {
                bool arrived = await PlayAsync(new FlyItemUIData
                {
                    sprite = request.Sprite,
                    text = request.Text,
                    style = request.Style,
                    count = gold && request.Style == FlyItemStyle.IconOnly
                        ? (int)Math.Min(MaxGoldIcons, Math.Max(1, request.Amount))
                        : 1,
                    startPos = request.Start,
                    endPos = end,
                    iconScale = request.IconScale,
                    sizeReference = request.SizeReference,
                    isGold = gold,
                    cornerQuantity = kind == RewardFlightKind.Collector,
                    animation = kind == RewardFlightKind.Collector ? s_CollectorAnimation : s_RewardAnimation,
                    delay = request.BatchIndex * RewardStagger,
                    stagger = gold ? GoldStagger : RewardStagger,
                    batchRevealHold = gold ? GoldBatchRevealHold : 0f,
                    onItemAppeared = position =>
                    {
                        if (token.IsCancellationRequested) return;
                        int? star = PlayRewardEffect(position, EntityId.RewardAppearanceStar, .45f, 1f);
                        if (star.HasValue) appearanceEffects.Add(star.Value);
                        if (kind == RewardFlightKind.Power) return;
                        if (gold) VibrateGold(12);
                        GameEntry.Sound?.PlayUISound(gold ? SoundId.SFX_Coin_Reveal : SoundId.SFX_Reward_ItemReveal);
                    },
                    onItemArrived = gold ? () => { if (!token.IsCancellationRequested) VibrateGold(26); } : null,
                    onFirstFlightStarted = () =>
                    {
                        if (token.IsCancellationRequested ||
                            (feedback != null && !feedback.Started.Add(kind))) return;
                        int soundId = kind == RewardFlightKind.Power ? SoundId.SFX_Power_Fly :
                            gold ? SoundId.SFX_Coin_Spawn : SoundId.SFX_Reward_Flight;
                        GameEntry.Sound?.PlayUISound(soundId);
                    },
                    onFirstArrived = span =>
                    {
                        if (token.IsCancellationRequested) return;
                        if (feedback == null || feedback.Arrived.Add((kind, end)))
                        {
                            switch (kind)
                            {
                                case RewardFlightKind.Gold:
                                    effect = PlayRewardEffect(end, EntityId.GoldArrivalEffect, .72f, ArrivalEffectScale);
                                    GameEntry.Sound?.PlayUISound(SoundId.UI_Coins);
                                    break;
                                case RewardFlightKind.Prop:
                                case RewardFlightKind.Collector:
                                    effect = PlayRewardEffect(end, EntityId.PropArrivalEffect, .57f, ArrivalEffectScale);
                                    GameEntry.Sound?.PlayUISound(SoundId.SFX_Reward_Arrival);
                                    break;
                                case RewardFlightKind.Power:
                                    GameEntry.Sound?.PlayUISound(SoundId.SFX_Power_Arrival);
                                    break;
                            }
                        }

                        request.OnFirstArrived?.Invoke(span);
                    }
                }, token, request.Source, kind == RewardFlightKind.Prop);
                completed = arrived;
                return arrived;
            }
            catch (Exception exception) when (!(exception is OperationCanceledException))
            {
                Debug.LogWarning("[RewardFlight] " + exception.Message);
                return false;
            }
            finally
            {
                if (!completed)
                {
                    if (effect.HasValue) HideArrivalEffect(effect.Value);
                    foreach (int star in appearanceEffects) HideArrivalEffect(star);
                }
            }
        }

        private static void VibrateGold(int milliseconds)
        {
            if (GameEntry.SaveData == null) return;
            try { GameEntry.Vibrate(milliseconds); }
            catch (Exception exception) { Debug.LogWarning("[RewardFlight] " + exception.Message); }
        }

        public static UniTask<bool> PlayAsync(FlyItemUIData data, CancellationToken token = default)
            => PlayAsync(data, token, null);

        private static async UniTask<bool> PlayAsync(FlyItemUIData data, CancellationToken token, UGuiForm source,
            bool applyPropIconScale = false)
        {
            RewardFlightUIPanel panel = null;
            FlyItemFlight flight = null;
            try
            {
                panel = await AcquireAsync(token);
                token.ThrowIfCancellationRequested();
                if (applyPropIconScale) data.iconScale *= Mathf.Max(.01f, panel.m_PropIconScale);
                // A new source dialog may have opened above a reusable flight layer.
                var group = panel.UIForm.UIGroup;
                var sourceForm = source != null ? source.UIForm : null;
                if (sourceForm != null && sourceForm.UIGroup == group && group.CurrentUIForm == sourceForm)
                    GameEntry.UI.RefocusUIForm(panel.UIForm);
                if (GameEntry.FlyItem == null) throw new InvalidOperationException("FlyItem component is unavailable.");
                var canvas = panel.GetComponent<Canvas>();
                Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                flight = GameEntry.FlyItem.Play(data, panel.m_FlightRoot, camera);
                panel.m_Flights.Add(flight);
                await UniTask.WaitUntil(() => flight.IsDone, cancellationToken: token);
                return flight.Succeeded;
            }
            finally
            {
                flight?.Dispose();
                if (panel != null && flight != null) panel.m_Flights.Remove(flight);
            }
        }

        public static void ShowItemTween(ItemInfo itemInfo) => PlayLegacyAsync(itemInfo).Forget();
        private static async UniTaskVoid PlayLegacyAsync(ItemInfo info)
        {
            try
            {
                Vector2 start = info.startPos, end = info.endPos;
                if (!info.positionsAreScreen)
                {
                    var canvas = UnityEngine.Object.FindObjectOfType<Canvas>()?.rootCanvas;
                    if (canvas != null)
                    {
                        Camera camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
                        start = RectTransformUtility.WorldToScreenPoint(camera, canvas.transform.TransformPoint(start));
                        end = RectTransformUtility.WorldToScreenPoint(camera, canvas.transform.TransformPoint(end));
                    }
                }
                var kind = info.playGoldArrivalEffect ? RewardFlightKind.Gold :
                    info.useSingleFly ? RewardFlightKind.Power : RewardFlightKind.Prop;
                await PlayRewardAsync(kind, new RewardFlightRequest
                {
                    Sprite = info.sprite,
                    Start = start,
                    End = end,
                    SizeReference = info.sizeReference,
                    Source = info.sizeReference != null ? info.sizeReference.GetComponentInParent<UGuiForm>() : null,
                    Amount = info.count > 0 ? info.count : MaxGoldIcons
                });
            }
            catch (Exception exception) { Debug.LogWarning("[ItemsTween] " + exception.Message); }
            // Legacy callers own settlement here; a presentation failure must not discard their reward.
            info.onComplete?.Invoke();
        }
    }
}
