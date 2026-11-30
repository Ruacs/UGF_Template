using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
    /// <summary>维护 Gate/Back/GemSlots 中的收集结果，并拥有飞行 Tween 的完整生命周期。</summary>
    public sealed class GridSearchGateView : MonoBehaviour
    {
        [SerializeField] private GridSearchFoodPlateView m_PlatePrefab;

        private static readonly int GateEnterState = Animator.StringToHash("Base Layer.Gate_Enter");
        private static readonly int GateExitState = Animator.StringToHash("Base Layer.Gate_Exit");

        [SerializeField] private Animator m_Animator;
        [SerializeField] private CanvasGroup m_CanvasGroup;
        [SerializeField] private Image m_BackImage;
        [SerializeField] private Image m_SceneImage;
        [SerializeField] private RectTransform m_GemSlots;
        [SerializeField, Min(0.1f)] private float m_DefaultFlightDuration = 0.55f;
        [SerializeField, Min(0.01f)] private float m_EntryDuration = 0.4166667f;
        [SerializeField, Min(0.01f)] private float m_ExitDuration = 0.8333333f;

        private readonly Dictionary<int, GridSearchFoodPlateView> m_Plates = new Dictionary<int, GridSearchFoodPlateView>();
        private readonly HashSet<int> m_CollectedIds = new HashSet<int>();
        private Sequence m_FlightTween;
        private Tween m_TransitionTween;

        public RectTransform GemSlots => m_GemSlots;
        public Image BackImage => m_BackImage;
        public Image SceneImage => m_SceneImage;
        public int ThemeStepId { get; private set; }
        public bool IsTransitioning => m_TransitionTween != null && m_TransitionTween.IsActive();

        private void Awake()
        {
            ResolveBindings();
        }

        private void OnDisable()
        {
            KillFlight();
            KillTransition();
        }

        public void ConfigureTheme(GridSearchGateThemeDefinition theme)
        {
            if (theme == null) throw new ArgumentNullException(nameof(theme));
            gameObject.SetActive(true);
            ResolveBindings();
            if (m_BackImage == null || m_SceneImage == null || m_GemSlots == null)
                throw new InvalidOperationException("GridSearch Gate bindings are incomplete.");
            KillTransition();
            ClearRuntimeGems();
            ResetVisualState();

            m_BackImage.sprite = theme.BackSprite;
            m_SceneImage.sprite = theme.SceneSprite;
            ThemeStepId = theme.StepId;
        }

        public void HideImmediately()
        {
            KillTransition();
            ClearRuntimeGems();
            ThemeStepId = 0;
            gameObject.SetActive(false);
        }

        public void PlayEntry(Action completed = null)
        {
            gameObject.SetActive(true);
            ResolveBindings();
            m_GemSlots.gameObject.SetActive(true);
            PlayState(GateEnterState);
            RestoreExitDrivenVisuals();
            StartTransitionDelay(m_EntryDuration, false, completed);
        }

        public void PlayExit(Action completed = null)
        {
            ResolveBindings();
            PlayState(GateExitState);
            StartTransitionDelay(m_ExitDuration, true, completed);
        }

        public void CancelAnimations()
        {
            KillFlight();
            KillTransition();
        }

        public void ClearRuntimeGems()
        {
            KillFlight();
            foreach (GridSearchFoodPlateView plate in m_Plates.Values)
            {
                plate.gameObject.SetActive(false);
                DestroyObject(plate.gameObject);
            }
            m_Plates.Clear();
            m_CollectedIds.Clear();
        }

        public void BuildPlates(GridSearchStageDefinition stage, GridSearchActivityConfig config, bool visible)
        {
            var totals = new Dictionary<int, int>();
            foreach (GridSearchGemPlacement gem in stage.Gems)
            {
                totals.TryGetValue(gem.GemType, out int count);
                totals[gem.GemType] = count + 1;
            }

            m_GemSlots.gameObject.SetActive(visible);
            foreach (GridSearchGemPlacement gem in stage.Gems)
            {
                if (m_Plates.ContainsKey(gem.GemType)) continue;
                int index = m_Plates.Count;
                var plate = Instantiate(m_PlatePrefab, m_GemSlots, false);
                plate.name = $"FoodPlate_{gem.GemType}";
                var rect = (RectTransform)plate.transform;
                rect.anchorMin = new Vector2((float)index / totals.Count, 0f);
                rect.anchorMax = new Vector2((float)(index + 1) / totals.Count, 1f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                plate.Bind(config.GetGemVisual(gem.GemType), totals[gem.GemType]);
                m_Plates.Add(gem.GemType, plate);
            }
        }

        public void ShowCollectedImmediately(GridSearchGemPlacement placement, GridSearchGemVisualDefinition visual)
        {
            if (m_CollectedIds.Add(placement.GemId)) m_Plates[placement.GemType].Collect();
        }

        public void FlyToSlot(Image sourceGem, RectTransform flightLayer, GridSearchGemPlacement placement,
            GridSearchGemVisualDefinition visual, float duration, Action completed)
        {
            ResolveBindings();
            GridSearchFoodPlateView plate = m_Plates[placement.GemType];
            if (sourceGem == null || flightLayer == null)
            {
                if (sourceGem != null) sourceGem.enabled = false;
                ShowCollectedImmediately(placement, visual);
                completed?.Invoke();
                return;
            }

            KillFlight();

            sourceGem.enabled = false;

            Image flyingGem = CreateImage("FlyingGem", flightLayer, visual.GemSprite);
            RectTransform flyingRect = flyingGem.rectTransform;
            flyingRect.SetAsLastSibling();
            flyingRect.position = sourceGem.rectTransform.TransformPoint(sourceGem.rectTransform.rect.center);
            flyingRect.eulerAngles = sourceGem.rectTransform.eulerAngles;
            flyingRect.localScale = CalculateSpriteScale(sourceGem.rectTransform, visual.GemSprite, flightLayer);

            Vector3 targetPosition = plate.Food.rectTransform.TransformPoint(plate.Food.rectTransform.rect.center);
            Vector3 targetScale = CalculateSpriteScale(plate.Food.rectTransform, visual.GemSprite, flightLayer);
            Vector3 targetRotation = plate.Food.rectTransform.eulerAngles;
            float flightDuration = duration > 0f ? duration : m_DefaultFlightDuration;
            flyingGem.raycastTarget = false;

            Sequence sequence = DOTween.Sequence();
            m_FlightTween = sequence;
            sequence.Append(flyingRect.DOMove(targetPosition, flightDuration).SetEase(Ease.InOutCubic))
                .Join(flyingRect.DOScale(targetScale, flightDuration).SetEase(Ease.InOutCubic))
                .Join(flyingRect.DORotate(targetRotation, flightDuration, RotateMode.Fast).SetEase(Ease.InOutCubic))
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(() =>
                {
                    ShowCollectedImmediately(placement, visual);
                    completed?.Invoke();
                })
                .OnKill(() =>
                {
                    if (m_FlightTween == sequence) m_FlightTween = null;
                    if (flyingGem != null) DestroyObject(flyingGem.gameObject);
                });
        }

        private void ResolveBindings()
        {
            if (m_Animator == null) m_Animator = GetComponent<Animator>();
            if (m_CanvasGroup == null) m_CanvasGroup = GetComponent<CanvasGroup>();
            if (m_BackImage == null) m_BackImage = transform.Find("Back")?.GetComponent<Image>();
            if (m_SceneImage == null) m_SceneImage = transform.Find("scene_BG")?.GetComponent<Image>();
            if (m_GemSlots == null) m_GemSlots = transform.Find("Back/GemSlots") as RectTransform;
        }

        private void ResetVisualState()
        {
            // Gate_Exit animates these values to an invisible/off-screen pose. Restore them
            // before Rebind so Animator's default-value snapshot cannot retain alpha = 0,
            // then restore once more after evaluation in case the previous state wrote them.
            transform.localScale = Vector3.one;
            RestoreExitDrivenVisuals();
            if (m_Animator != null)
            {
                m_Animator.speed = 1f;
                m_Animator.Rebind();
                m_Animator.Update(0f);
                m_Animator.speed = 0f;
            }

            transform.localScale = Vector3.one;
            RestoreExitDrivenVisuals();
        }

        private void RestoreExitDrivenVisuals()
        {
            if (m_CanvasGroup != null) m_CanvasGroup.alpha = 1f;
            if (m_BackImage == null) return;
            m_BackImage.color = Color.white;
            m_BackImage.rectTransform.anchoredPosition = Vector2.zero;
            m_BackImage.rectTransform.localScale = Vector3.one;
        }

        private void PlayState(int stateHash)
        {
            KillTransition();
            if (m_Animator == null) return;
            m_Animator.speed = 1f;
            m_Animator.Play(stateHash, 0, 0f);
            m_Animator.Update(0f);
        }

        private void StartTransitionDelay(float duration, bool hideOnComplete, Action completed)
        {
            Tween delay = null;
            delay = DOVirtual.DelayedCall(duration, () =>
                {
                    if (m_TransitionTween == delay) m_TransitionTween = null;
                    if (m_Animator != null) m_Animator.speed = 0f;
                    if (hideOnComplete) gameObject.SetActive(false);
                    else
                    {
                        transform.localScale = Vector3.one;
                        RestoreExitDrivenVisuals();
                    }
                    completed?.Invoke();
                }, true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable);
            m_TransitionTween = delay;
        }

        private void KillFlight()
        {
            if (m_FlightTween != null && m_FlightTween.IsActive()) m_FlightTween.Kill();
            m_FlightTween = null;
        }

        private void KillTransition()
        {
            if (m_TransitionTween != null && m_TransitionTween.IsActive()) m_TransitionTween.Kill();
            m_TransitionTween = null;
        }

        private static Image CreateImage(string objectName, Transform parent, Sprite sprite)
        {
            var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            imageObject.layer = parent.gameObject.layer;
            var rect = (RectTransform)imageObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            var image = imageObject.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            if (sprite != null) image.SetNativeSize();
            return image;
        }

        private static Vector3 CalculateSpriteScale(RectTransform source, Sprite sprite, RectTransform targetParent)
        {
            if (source == null || sprite == null || targetParent == null) return Vector3.one;
            var corners = new Vector3[4];
            source.GetWorldCorners(corners);
            float worldWidth = Vector3.Distance(corners[0], corners[3]);
            float worldHeight = Vector3.Distance(corners[0], corners[1]);
            Vector3 parentScale = targetParent.lossyScale;
            float scaleX = worldWidth / Mathf.Max(0.001f, sprite.rect.width * Mathf.Abs(parentScale.x));
            float scaleY = worldHeight / Mathf.Max(0.001f, sprite.rect.height * Mathf.Abs(parentScale.y));
            return new Vector3(scaleX, scaleY, 1f);
        }

        private static void DestroyObject(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
