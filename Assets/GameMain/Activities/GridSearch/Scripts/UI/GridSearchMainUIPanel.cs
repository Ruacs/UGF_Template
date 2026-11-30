using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.GridSearch.UI
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
    internal sealed class GridSearchBoardTestControls
    {
        private int m_PickaxeCount;

        internal int PickaxeCount => m_PickaxeCount;
        internal event Action<int> PickaxeCountChanged;

        internal void SynchronizePickaxeCount(int pickaxeCount)
        {
            m_PickaxeCount = Math.Max(0, pickaxeCount);
        }

        internal void SetPickaxeCount(int pickaxeCount)
        {
            SynchronizePickaxeCount(pickaxeCount);
            PickaxeCountChanged?.Invoke(m_PickaxeCount);
        }

        internal void ClearListeners()
        {
            PickaxeCountChanged = null;
        }
    }
#endif

    public sealed class GridSearchBoardOpenArgs
    {
        public int EventId { get; }
        public int StepId { get; }
        public int PickaxeCount { get; }
        public IReadOnlyCollection<int> OpenCellIds { get; }
        public IReadOnlyCollection<int> CollectedGemIds { get; }
        public IReadOnlyCollection<int> ClaimedRewardStepIds { get; }
        public Action<GridSearchBoardSnapshot> StateChanged { get; }
        public Func<int, UniTask<ActivityRewardReceipt>> ClaimRewardAsync { get; }
        public Func<int> GetPickaxeCount { get; }
        public Func<int, GridSearchStageDefinition> GetStage { get; }
        public event Action<int> PickaxeCountChanged;
        internal void NotifyPickaxeCountChanged(int count) => PickaxeCountChanged?.Invoke(count);
        public DateTimeOffset? CountdownEndUtc { get; }
        public Func<DateTimeOffset> UtcNow { get; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal GridSearchBoardTestControls TestControls { get; private set; }
#endif

        public GridSearchBoardOpenArgs(int eventId, int stepId, int pickaxeCount,
            IReadOnlyCollection<int> openCellIds = null, IReadOnlyCollection<int> collectedGemIds = null,
            Action<GridSearchBoardSnapshot> stateChanged = null, DateTimeOffset? countdownEndUtc = null,
            Func<DateTimeOffset> utcNow = null, IReadOnlyCollection<int> claimedRewardStepIds = null,
            Func<int, UniTask<ActivityRewardReceipt>> claimRewardAsync = null, Func<int> getPickaxeCount = null,
            Func<int, GridSearchStageDefinition> getStage = null)
        {
            EventId = eventId;
            StepId = stepId;
            PickaxeCount = pickaxeCount;
            OpenCellIds = openCellIds;
            CollectedGemIds = collectedGemIds;
            ClaimedRewardStepIds = claimedRewardStepIds;
            StateChanged = stateChanged;
            ClaimRewardAsync = claimRewardAsync;
            GetPickaxeCount = getPickaxeCount;
            GetStage = getStage;
            CountdownEndUtc = countdownEndUtc?.ToUniversalTime();
            UtcNow = utcNow;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        internal void AttachTestControls(GridSearchBoardTestControls testControls)
        {
            TestControls = testControls;
        }
#endif
    }

    /// <summary>GridSearch 主页面的棋盘表现；活动模块后续通过 GridSearchBoardOpenArgs 注入并持久化状态。</summary>
    public sealed class GridSearchMainUIPanel : UGuiForm
    {
        private readonly ActivityRewardClaimPresentation m_ClaimPresentation = new ActivityRewardClaimPresentation();
        [Serializable]
        private sealed class RewardChestBinding
        {
            public RewardChestView ChestView;
            public Image ClosedImage;
            public GameObject ClaimedMark;
            public GameObject StepLabel;
            public TMP_Text StepText;
            public Button ClaimButton;
        }

        [Header("Config")]
        [SerializeField] private GridSearchActivityConfig m_Config;

        [Header("Bindings")]
        [SerializeField] private Transform m_GameArea;
        [SerializeField] private GridSearchGridAreaView m_InitialGridArea;
        [SerializeField] private GridSearchGridAreaView m_GridAreaPrefab;
        [SerializeField] private CanvasGroup m_HammerGuideTip;
        [SerializeField] private RectTransform m_HammerGuideTipBackground;
        [SerializeField] private CanvasGroup m_NoHammersTip;
        [SerializeField] private RectTransform m_NoHammersTipBackground;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private Button m_DetailButton;
        [SerializeField] private CanvasGroup m_CompletionCanvasGroup;
        [SerializeField] private Slider m_RewardSlider;
        [SerializeField] private RewardChestBinding[] m_RewardChestViews;
        [SerializeField] private TMP_Text m_CountdownText;
        [SerializeField] private RectTransform m_FoodPlateRow;
        [SerializeField] private GridSearchFoodPlateView m_FoodPlatePrefab;

        [Header("Animation")]
        [SerializeField] private Sprite[] m_HammerFrames;
        [SerializeField] private Sprite m_DigCrackSprite;
        [SerializeField] private Sprite[] m_DigShards;
        [SerializeField, Min(0.1f)] private float m_GridTransitionDuration = 0.55f;
        [SerializeField, Min(0f)] private float m_RewardProgressDuration = 0.35f;

        [Header("Standalone preview")]
        [SerializeField] private int m_PreviewEventId = 1;
        [SerializeField, Range(1, 5)] private int m_PreviewStepId = 1;
        [SerializeField, Min(0)] private int m_PreviewPickaxes = 99;
#if UNITY_EDITOR
        [SerializeField] private bool m_AutoStartPreview;
#endif

        private readonly List<GridSearchCellView> m_Cells = new List<GridSearchCellView>();
        private readonly Dictionary<int, Image> m_Gems = new Dictionary<int, Image>();
        private readonly Dictionary<int, GridSearchFoodPlateView> m_FoodPlates =
            new Dictionary<int, GridSearchFoodPlateView>();
        private readonly HashSet<int> m_ClaimedRewardStepIds = new HashSet<int>();
        private GridSearchGridAreaView m_GridView;
        private RectTransform m_OutgoingGridArea;
        private bool m_ClaimButtonsBound;
        private GridSearchBoardModel m_Model;
        private GridSearchBoardOpenArgs m_OpenArgs;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private GridSearchBoardTestControls m_TestControls;
#endif
        private Image m_HammerImage;
        private Tween m_HammerTween;
        private bool m_IsSwinging;
        private Tween m_GridTransitionTween;
        private Tween m_GemCollectionTween;
        private Tween m_CompletionTween;
        private Tween m_RewardProgressTween;
        private Tween m_HammerGuideTipTween;
        private Tween m_NoHammersTipTween;
        private float m_RewardProgressTargetValue;
        private bool m_IsAnimatingGem;
        private bool m_IsStageTransitioning;
        private bool m_IsClaimingReward;
        private bool m_HasNotifiedStageCompleted;
        private float m_NextCountdownRefreshTime;

        public GridSearchActivityConfig Config => m_Config;
        public GridSearchBoardModel Model => m_Model;
        public RectTransform CurrentGridArea => m_GridView != null ? m_GridView.RectTransform : null;
        public GameObject CompletionPage => m_CompletionCanvasGroup != null ? m_CompletionCanvasGroup.gameObject : null;
        public Slider RewardSlider => m_RewardSlider;
        public TMP_Text CountdownText => m_CountdownText;
        public event Action<GridSearchBoardSnapshot> StateChanged;
        public event Action<int> GemCollected;
        public event Action StageCompleted;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
            if (m_DetailButton != null) m_DetailButton.AddSafeClickWithSound(OpenDetails);
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_RewardChestViews == null || GameEntry.Localization == null) return;
            for (int index = 0; index < m_RewardChestViews.Length; index++)
            {
                TMP_Text stepText = m_RewardChestViews[index]?.StepText;
                if (stepText != null)
                    stepText.text = GameEntry.Localization.GetString(LocalizationKeys.GridSearch_Step, index + 1);
            }
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            GridSearchBoardOpenArgs args = ExtractOpenArgs(userData) ??
                new GridSearchBoardOpenArgs(m_PreviewEventId, m_PreviewStepId, m_PreviewPickaxes);
            InitializeBoard(args);
        }

        private void OnDestroy() => m_ClaimPresentation.Cancel();

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_ClaimPresentation.Cancel();
            // Capture a grid that may already have switched while its visual transition is still running.
            PublishState();
            ResetRuntimeBoard();
            base.OnClose(isShutdown, userData);
        }

#if UNITY_EDITOR
        private void Start()
        {
            if (!m_AutoStartPreview || m_Model != null) return;
            InitializeBoard(new GridSearchBoardOpenArgs(m_PreviewEventId, m_PreviewStepId, m_PreviewPickaxes));
        }
#endif

        private void Update()
        {
            if (m_Model == null || m_CountdownText == null || Time.unscaledTime < m_NextCountdownRefreshTime)
                return;
            if (m_OpenArgs?.CountdownEndUtc != null && m_OpenArgs.UtcNow != null &&
                m_OpenArgs.UtcNow() >= m_OpenArgs.CountdownEndUtc.Value)
            {
                m_NextCountdownRefreshTime = Time.unscaledTime + 1f;
                if (Available) Close();
                return;
            }
            RefreshCountdown();
        }

        public void InitializeBoard(GridSearchBoardOpenArgs args)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            if (m_Config == null) throw new InvalidOperationException("GridSearchMainUIPanel has no GridSearchActivityConfig.");
            if ((m_GridView == null && m_InitialGridArea == null) || m_GridAreaPrefab == null)
                throw new InvalidOperationException("GridSearchMainUIPanel grid area bindings are incomplete.");
            if (m_CompletionCanvasGroup == null)
                throw new InvalidOperationException("GridSearchMainUIPanel has no completion page CanvasGroup.");
            m_Config.ValidateConfiguration();
            GridSearchStageDefinition stage = args.GetStage != null
                ? args.GetStage(args.StepId) : m_Config.GetStage(args.EventId, args.StepId);

            if (m_GridView == null) BindGridArea(m_InitialGridArea);
            BindClaimButtons();
            ResetRuntimeBoard();
            m_OpenArgs = args;
            if (args.ClaimedRewardStepIds != null)
            {
                foreach (int stepId in args.ClaimedRewardStepIds)
                    if (stepId >= 1 && stepId <= GridSearchRewardConfig.RewardCount)
                        m_ClaimedRewardStepIds.Add(stepId);
            }
            m_Model = new GridSearchBoardModel(m_Config, stage, args.PickaxeCount, args.OpenCellIds,
                args.CollectedGemIds);
            args.PickaxeCountChanged += HandlePickaxeCountChanged;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            BindTestControls(args.TestControls);
#endif
            RefreshRewardProgress(stage, false);
            RefreshCountdown();
            ConfigureGrid(stage);
            BuildGemViews(stage);
            BuildFoodPlates();
            ApplyRestoredState();
            if (stage.StepId >= 5 && m_Model.IsStageComplete) ShowCompletionPage();
            RefreshPickaxeCount();
            RefreshCellInteractivity();
            PublishState();
        }

        private void BindClaimButtons()
        {
            if (m_ClaimButtonsBound) return;
            if (m_RewardSlider == null || m_RewardChestViews == null ||
                m_RewardChestViews.Length != GridSearchRewardConfig.RewardCount)
                throw new InvalidOperationException("GridSearch reward progress bindings are incomplete.");

            for (int index = 0; index < m_RewardChestViews.Length; index++)
            {
                RewardChestBinding view = m_RewardChestViews[index];
                if (view?.ChestView == null || view.ClosedImage == null || view.ClaimedMark == null ||
                    view.StepLabel == null || view.StepText == null || view.ClaimButton == null)
                    throw new InvalidOperationException($"GridSearch reward chest Step={index + 1} is not fully bound.");
            }
            for (int index = 0; index < m_RewardChestViews.Length; index++)
            {
                int stepId = index + 1;
                m_RewardChestViews[index].ClaimButton.onClick.AddListener(() =>
                    ClaimRewardAsync(stepId).Forget(Debug.LogException));
            }
            m_ClaimButtonsBound = true;
        }

        private void RefreshRewardProgress(GridSearchStageDefinition currentStage, bool animateProgress = true)
        {
            m_RewardSlider.interactable = false;
            int completedStepCount = GetCompletedRewardStepCount(currentStage);
            int progressStepId = GetRewardProgressStepId(currentStage);
            float progress = Mathf.InverseLerp(1f, GridSearchRewardConfig.RewardCount, progressStepId);
            float progressValue = Mathf.Lerp(m_RewardSlider.minValue, m_RewardSlider.maxValue, progress);
            SetRewardProgress(progressValue, animateProgress);

            for (int stepId = 1; stepId <= GridSearchRewardConfig.RewardCount; stepId++)
            {
                RewardChestBinding view = m_RewardChestViews[stepId - 1];

                GridSearchRewardDefinition reward = m_Config.GetStageReward(currentStage.EventId, stepId);
                Sprite chestSprite = reward.ChestStyle != null ? reward.ChestStyle.sprite : null;
                if (chestSprite == null)
                    throw new InvalidOperationException(
                        $"GridSearch RewardId={reward.id} has no configured chest sprite.");

                bool claimed = m_ClaimedRewardStepIds.Contains(stepId);
                Sprite opened = reward.ChestStyle.OpenedSprite;
                view.ChestView.Bind(claimed && opened != null ? opened : chestSprite, reward.Entries);
                view.ClosedImage.preserveAspect = true;
                view.StepText.text = GameEntry.Localization != null
                    ? GameEntry.Localization.GetString(LocalizationKeys.GridSearch_Step, stepId)
                    : string.Format("Step{0}", stepId);

                bool reached = stepId <= completedStepCount;
                view.ClaimedMark.SetActive(claimed && opened == null);
                view.StepLabel.SetActive(!reached);
                view.ClaimButton.gameObject.SetActive(reached && !claimed);
                view.ClaimButton.interactable = reached && !claimed && !m_IsClaimingReward &&
                    m_OpenArgs?.ClaimRewardAsync != null;
            }
        }

        private int GetCompletedRewardStepCount(GridSearchStageDefinition currentStage)
        {
            int completedStepCount = Mathf.Max(0, currentStage.StepId - 1);
            if (m_Model != null && m_Model.Stage.EventId == currentStage.EventId &&
                m_Model.Stage.StepId == currentStage.StepId && m_Model.IsStageComplete)
                completedStepCount++;
            return Mathf.Clamp(completedStepCount, 0, GridSearchRewardConfig.RewardCount);
        }

        private int GetRewardProgressStepId(GridSearchStageDefinition currentStage)
        {
            int progressStepId = currentStage.StepId;
            if (m_Model != null && m_Model.Stage.EventId == currentStage.EventId &&
                m_Model.Stage.StepId == currentStage.StepId && m_Model.IsStageComplete)
                progressStepId++;
            return Mathf.Clamp(progressStepId, 1, GridSearchRewardConfig.RewardCount);
        }

        private void SetRewardProgress(float targetValue, bool animate)
        {
            targetValue = Mathf.Clamp(targetValue, m_RewardSlider.minValue, m_RewardSlider.maxValue);
            if (!animate || m_RewardProgressDuration <= 0f || !gameObject.activeInHierarchy)
            {
                KillRewardProgressTween();
                m_RewardProgressTargetValue = targetValue;
                m_RewardSlider.SetValueWithoutNotify(targetValue);
                return;
            }

            if (m_RewardProgressTween != null && m_RewardProgressTween.IsActive() &&
                Mathf.Approximately(m_RewardProgressTargetValue, targetValue))
                return;

            KillRewardProgressTween();
            m_RewardProgressTargetValue = targetValue;
            if (Mathf.Approximately(m_RewardSlider.value, targetValue))
            {
                m_RewardSlider.SetValueWithoutNotify(targetValue);
                return;
            }

            Tween tween = null;
            tween = DOTween.To(() => m_RewardSlider.value,
                    value => m_RewardSlider.SetValueWithoutNotify(value), targetValue,
                    m_RewardProgressDuration)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnKill(() =>
                {
                    if (m_RewardProgressTween == tween) m_RewardProgressTween = null;
                });
            m_RewardProgressTween = tween;
        }

        private async UniTask ClaimRewardAsync(int stepId)
        {
            if (m_IsClaimingReward || m_IsSwinging || m_IsAnimatingGem || m_IsStageTransitioning || m_OpenArgs?.ClaimRewardAsync == null ||
                m_Model == null || m_ClaimedRewardStepIds.Contains(stepId) ||
                stepId > GetCompletedRewardStepCount(m_Model.Stage))
                return;

            m_IsClaimingReward = true;
            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.SFX_UI_Click);
            GridSearchBoardOpenArgs claimArgs = m_OpenArgs;
            int version = m_ClaimPresentation.Version;
            var data = ActivityRewardClaimPresentation.Build(m_Config.GetStageReward(m_Model.Stage.EventId, stepId),
                nameof(GridSearchMainUIPanel));
            RefreshCellInteractivity();
            RefreshRewardProgress(m_Model.Stage);
            try
            {
                ActivityRewardReceipt receipt = await m_ClaimPresentation.ClaimAsync(data,
                    () => claimArgs.ClaimRewardAsync(stepId), () => ReferenceEquals(m_OpenArgs, claimArgs) && m_Model != null);
                if (version != m_ClaimPresentation.Version || !ReferenceEquals(m_OpenArgs, claimArgs) || m_Model == null) return;
                if (receipt.Status == ActivityRewardStatus.Granted ||
                    receipt.Status == ActivityRewardStatus.AlreadyGranted)
                {
                    m_ClaimedRewardStepIds.Add(stepId);
                    m_RewardChestViews[stepId - 1].ChestView.HidePreview();
                }
                else
                {
                    Debug.LogWarning($"[GridSearchMainUIPanel] Claim Step{stepId} failed: {receipt.Reason}");
                }
            }
            finally
            {
                if (version == m_ClaimPresentation.Version && ReferenceEquals(m_OpenArgs, claimArgs) && m_Model != null)
                {
                    m_IsClaimingReward = false;
                    // 写入失败时模块保留同一份待保存奖励，界面也不能用旧余额覆盖它。
                    if (claimArgs.GetPickaxeCount != null) m_Model.SetPickaxeCount(claimArgs.GetPickaxeCount());
                    RefreshPickaxeCount();
                    RefreshCellInteractivity();
                    RefreshRewardProgress(m_Model.Stage);
                }
            }
        }

        private void RefreshCountdown()
        {
            m_NextCountdownRefreshTime = Time.unscaledTime + 1f;
            if (m_CountdownText == null) return;

            DateTimeOffset? endUtc = m_OpenArgs?.CountdownEndUtc ?? m_Config?.ScheduleConfig?.EndUtc;
            DateTimeOffset nowUtc = m_OpenArgs?.UtcNow?.Invoke() ?? DateTimeOffset.UtcNow;
            TimeSpan remaining = endUtc.HasValue
                ? endUtc.Value - nowUtc.ToUniversalTime()
                : TimeSpan.Zero;
            m_CountdownText.SetText(FormatCountdown(remaining));
        }

        private static string FormatCountdown(TimeSpan remaining)
        {
            if (NumberFormatUtil.UsesUnifiedTimeUnits)
                return remaining.TotalDays >= 1d ? NumberFormatUtil.FormatDayHourUnits((long)remaining.TotalSeconds)
                    : NumberFormatUtil.FormatTimeUnits((long)remaining.TotalSeconds, showZeroHours: true);
            if (remaining <= TimeSpan.Zero) return "00:00:00";
            return remaining.TotalDays >= 1d
                ? $"{remaining.Days}d {remaining.Hours:00}h"
                : $"{remaining.Hours:00}:{remaining.Minutes:00}:{remaining.Seconds:00}";
        }

        private void BindGridArea(GridSearchGridAreaView gridArea)
        {
            m_GridView = gridArea;
            m_Cells.Clear();
            m_Cells.AddRange(gridArea.Cells);
            m_Gems.Clear();
        }

        private void ConfigureGrid(GridSearchStageDefinition stage)
        {
            GridLayoutGroup layout = m_GridView.Layout;
            RectTransform gridPanel = (RectTransform)layout.transform;
            int cellTotal = stage.CellCount * stage.CellCount;
            float boardSize = Mathf.Min(gridPanel.rect.width, gridPanel.rect.height);
            float cellSize = boardSize / stage.CellCount;
            layout.startCorner = GridLayoutGroup.Corner.UpperLeft;
            layout.startAxis = GridLayoutGroup.Axis.Horizontal;
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.constraintCount = stage.CellCount;
            layout.spacing = Vector2.zero;
            layout.padding = new RectOffset();
            layout.cellSize = new Vector2(cellSize, cellSize);

            while (m_Cells.Count < cellTotal)
                m_Cells.Add(Instantiate(m_Cells[0], gridPanel));

            for (int index = 0; index < m_Cells.Count; index++)
            {
                bool visible = index < cellTotal;
                m_Cells[index].gameObject.SetActive(visible);
                if (!visible) continue;
                m_Cells[index].name = index == 0 ? "Cell" : $"Cell_{index}";
                m_Cells[index].Bind(index, m_Config.ClosedCellSprite,
                    m_DigCrackSprite != null ? m_DigCrackSprite : m_Config.CrackCellSprite, HandleCellClicked);
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(gridPanel);
        }

        private void BuildGemViews(GridSearchStageDefinition stage)
        {
            RectTransform gemRoot = m_GridView.GemRoot;
            ClearChildren(gemRoot);
            m_Gems.Clear();
            float cellSize = m_GridView.Layout.cellSize.x;

            for (int index = 0; index < stage.Gems.Count; index++)
            {
                GridSearchGemPlacement placement = stage.Gems[index];
                GridSearchGemVisualDefinition visual = m_Config.GetGemVisual(placement.GemType);
                Vector2Int baseSize = visual.GridSize;
                Vector2Int rotatedSize = visual.GetRotatedGridSize(placement.GridQuarterTurns);
                bool historicalStrip = Mathf.Min(baseSize.x, baseSize.y) == 1 && baseSize != Vector2Int.one;
                int artTurns = historicalStrip ? 0 : placement.GridQuarterTurns;
                if (historicalStrip) baseSize = rotatedSize;

                var containerObject = new GameObject($"PuzzleGem_{placement.GemId}", typeof(RectTransform));
                containerObject.layer = gemRoot.gameObject.layer;
                var container = (RectTransform)containerObject.transform;
                container.SetParent(gemRoot, false);
                container.anchorMin = container.anchorMax = new Vector2(0f, 1f);
                container.pivot = new Vector2(0f, 1f);
                container.anchoredPosition = new Vector2(placement.GridOrigin.x * cellSize,
                    -placement.GridOrigin.y * cellSize);
                container.sizeDelta = new Vector2(rotatedSize.x * cellSize, rotatedSize.y * cellSize);

                Image hole = CreatePuzzleImage("Hole", container, visual.HoleSprite, baseSize, cellSize,
                    artTurns);
                Image gem = CreatePuzzleImage("Gem", container, visual.GemSprite, baseSize, cellSize,
                    artTurns);
                // Match the hole to the complete footprint, including after rotation.
                // Share its per-axis scale with the body so the exported border stays aligned.
                if (visual.HoleSprite != null && visual.GemSprite != null)
                {
                    Vector2 holePixels = visual.HoleSprite.rect.size;
                    Vector2 footprint = new Vector2(baseSize.x * cellSize, baseSize.y * cellSize);
                    hole.preserveAspect = false;
                    hole.rectTransform.sizeDelta = footprint;
                    if (historicalStrip)
                    {
                        // Old digs keep their hit cells; keep replacement compact food undistorted.
                        float scale = Mathf.Min(footprint.x / holePixels.x, footprint.y / holePixels.y);
                        gem.rectTransform.sizeDelta = visual.GemSprite.rect.size * scale;
                    }
                    else
                    {
                        gem.preserveAspect = false;
                        gem.rectTransform.sizeDelta = Vector2.Scale(visual.GemSprite.rect.size,
                            new Vector2(footprint.x / holePixels.x, footprint.y / holePixels.y));
                    }
                }
                hole.raycastTarget = false;
                gem.raycastTarget = false;
                m_Gems.Add(placement.GemId, gem);
            }
        }

        private void BuildFoodPlates()
        {
            ClearFoodPlates();
            if (m_FoodPlateRow == null || m_FoodPlatePrefab == null) return;

            var groups = m_Model.Stage.Gems.GroupBy(gem => gem.GemType).ToArray();
            for (int index = 0; index < groups.Length; index++)
            {
                var group = groups[index];
                var plate = Instantiate(m_FoodPlatePrefab, m_FoodPlateRow, false);
                plate.name = $"FoodPlate_{group.Key}";
                var rect = (RectTransform)plate.transform;
                rect.anchorMin = new Vector2((float)index / groups.Length, 0f);
                rect.anchorMax = new Vector2((float)(index + 1) / groups.Length, 1f);
                rect.offsetMin = rect.offsetMax = Vector2.zero;
                plate.Bind(m_Config.GetGemVisual(group.Key), group.Count());
                foreach (GridSearchGemPlacement gem in group)
                    if (m_Model.IsGemCollected(gem.GemId)) plate.Collect();
                m_FoodPlates.Add(group.Key, plate);
            }
        }

        private void ClearFoodPlates()
        {
            foreach (GridSearchFoodPlateView plate in m_FoodPlates.Values)
            {
                plate.gameObject.SetActive(false);
                DestroyObject(plate.gameObject);
            }
            m_FoodPlates.Clear();
        }

        private void ApplyRestoredState()
        {
            for (int index = 0; index < m_Cells.Count; index++)
            {
                if (!m_Cells[index].gameObject.activeSelf) continue;
                if (m_Model.IsCellOpen(index)) m_Cells[index].SetOpenedImmediate();
                else m_Cells[index].SetClosed(m_Model.PickaxeCount > 0);
            }
            foreach (var gem in m_Gems)
                gem.Value.enabled = !m_Model.IsGemCollected(gem.Key);
        }

        private void HandleCellClicked(int cellId)
        {
            if (m_Model == null || m_IsClaimingReward || m_IsSwinging || m_IsAnimatingGem || m_IsStageTransitioning) return;
            GridSearchBoardModel model = m_Model;
            GridSearchDigResult result = model.Dig(cellId);
            if (!result.OpenedCell)
            {
                RefreshCellInteractivity();
                if (result.Status == GridSearchDigStatus.NoPickaxes) ShowNoHammersTip(cellId);
                return;
            }

            m_IsSwinging = true;
            m_IsAnimatingGem = result.CollectedGemIds.Count > 0;
            RefreshPickaxeCount();
            RefreshCellInteractivity();
            PublishState();
            if (m_Model != model) return;

            GridSearchCellView cell = m_Cells[cellId];
            PlayHammerStrike((RectTransform)cell.transform, () =>
            {
                if (m_Model != model) return;
                UIExtension.PlayClickVibration();
                GameEntry.Sound?.PlayUISound(SoundId.SFX_GridSearch_Dig);
                cell.PlayDig(m_DigShards, result.CollectedGemIds.Count > 0 ? () =>
                {
                    if (m_Model == model) PlayGemCollection(result.CollectedGemIds, model);
                } : null);
                m_IsSwinging = false;
                RefreshCellInteractivity();
            });
        }

        private void PlayHammerStrike(RectTransform cell, Action impact)
        {
            const int impactFrameIndex = 8;
            const float frameDuration = 1f / 32f;
            if (m_HammerFrames == null || m_HammerFrames.Length <= impactFrameIndex ||
                m_HammerFrames[impactFrameIndex] == null)
            {
                impact();
                return;
            }

            m_HammerTween?.Kill();
            if (m_HammerImage == null)
            {
                var hammer = new GameObject("DigHammer", typeof(RectTransform), typeof(Image));
                hammer.layer = m_GameArea.gameObject.layer;
                hammer.transform.SetParent(m_GameArea, false);
                m_HammerImage = hammer.GetComponent<Image>();
                m_HammerImage.raycastTarget = false;
            }

            Sprite hitSprite = m_HammerFrames[impactFrameIndex];
            RectTransform hammerRect = m_HammerImage.rectTransform;
            hammerRect.SetAsLastSibling();
            hammerRect.pivot = hitSprite.pivot / hitSprite.rect.size;
            hammerRect.sizeDelta = cell.rect.size * 1.85f;
            hammerRect.position = cell.TransformPoint(cell.rect.center);
            m_HammerImage.sprite = m_HammerFrames[0];
            m_HammerImage.enabled = true;

            Sequence sequence = DOTween.Sequence();
            m_HammerTween = sequence;
            for (int index = 1; index < m_HammerFrames.Length; index++)
            {
                int frame = index;
                sequence.AppendInterval(frameDuration).AppendCallback(() =>
                {
                    m_HammerImage.sprite = m_HammerFrames[frame];
                    if (frame == impactFrameIndex) impact();
                });
            }
            sequence.AppendInterval(frameDuration)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnKill(() =>
                {
                    m_HammerTween = null;
                    if (m_HammerImage != null) m_HammerImage.enabled = false;
                });
        }

        private void PlayGemCollection(IReadOnlyList<int> gemIds, GridSearchBoardModel model)
        {
            const float duration = 0.55f;
            var flyingImages = new List<Image>(gemIds.Count);
            var flightLayer = (RectTransform)transform;
            Sequence sequence = DOTween.Sequence().AppendInterval(duration);
            m_GemCollectionTween = sequence;
            foreach (int gemId in gemIds)
            {
                Image source = m_Gems[gemId];
                GridSearchGemPlacement gem = model.Stage.GetGem(gemId);
                if (m_FoodPlates.TryGetValue(gem.GemType, out GridSearchFoodPlateView plate))
                {
                    Image flying = Instantiate(source, flightLayer, false);
                    flying.name = "FlyingFood";
                    flying.raycastTarget = false;
                    RectTransform rect = flying.rectTransform;
                    rect.SetAsLastSibling();
                    rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.localScale = Vector3.one;
                    RectTransform origin = source.rectTransform;
                    rect.sizeDelta = GetFlightSize(origin, flightLayer);
                    rect.position = origin.TransformPoint(origin.rect.center);
                    rect.rotation = origin.rotation;
                    RectTransform destination = plate.Food.rectTransform;
                    sequence.Insert(0f, rect.DOMove(destination.TransformPoint(destination.rect.center), duration)
                            .SetEase(Ease.InOutCubic))
                        .Insert(0f, rect.DOSizeDelta(GetFlightSize(destination, flightLayer), duration)
                            .SetEase(Ease.InOutCubic))
                        .Insert(0f, rect.DORotateQuaternion(destination.rotation, duration).SetEase(Ease.InOutCubic));
                    flyingImages.Add(flying);
                }
                source.enabled = false;
            }

            if (flyingImages.Count > 0) GameEntry.Sound?.PlayUISound(SoundId.SFX_GridSearch_FoodFlight);
            sequence.SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(() =>
                {
                    if (flyingImages.Count > 0) GameEntry.Sound?.PlayUISound(SoundId.SFX_GridSearch_FoodLand);
                    m_IsAnimatingGem = false;
                    RefreshCellInteractivity();
                    foreach (int gemId in gemIds)
                    {
                        GridSearchGemPlacement gem = model.Stage.GetGem(gemId);
                        if (m_FoodPlates.TryGetValue(gem.GemType, out GridSearchFoodPlateView plate)) plate.Collect();
                        GemCollected?.Invoke(gemId);
                        if (m_Model != model) return;
                    }
                    if (model.IsStageComplete) NotifyStageCompleted();
                })
                .OnKill(() =>
                {
                    if (m_GemCollectionTween == sequence) m_GemCollectionTween = null;
                    foreach (Image image in flyingImages)
                    {
                        if (image == null) continue;
                        image.enabled = false;
                        DestroyObject(image.gameObject);
                    }
                });
        }

        private static Vector2 GetFlightSize(RectTransform source, RectTransform layer)
        {
            Vector2 size = source.rect.size;
            return new Vector2(
                layer.InverseTransformVector(source.TransformVector(Vector3.right * size.x)).magnitude,
                layer.InverseTransformVector(source.TransformVector(Vector3.up * size.y)).magnitude);
        }

        private void RefreshPickaxeCount()
        {
            if (m_GridView != null) m_GridView.PickaxeCountText.SetText("x{0}", m_Model?.PickaxeCount ?? 0);
        }

        private void HandlePickaxeCountChanged(int count)
        {
            if (m_Model == null) return;
            m_Model.SetPickaxeCount(count);
            RefreshPickaxeCount();
            RefreshCellInteractivity();
        }

        private void OpenDetails()
        {
            if (GameEntry.Activities == null ||
                !GameEntry.Activities.TryGetModule(GridSearchActivityModule.Id, out GridSearchActivityModule module)) return;
            module.OpenDetailsAsync().Forget(Debug.LogException);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
        private void BindTestControls(GridSearchBoardTestControls testControls)
        {
            m_TestControls = testControls;
            if (m_TestControls == null) return;
            m_TestControls.PickaxeCountChanged += HandleTestPickaxeCountChanged;
            HandleTestPickaxeCountChanged(m_TestControls.PickaxeCount);
        }

        private void HandleTestPickaxeCountChanged(int pickaxeCount)
        {
            if (m_Model == null) return;
            m_Model.SetPickaxeCount(pickaxeCount);
            RefreshPickaxeCount();
            RefreshCellInteractivity();
        }
#endif

        private void RefreshCellInteractivity()
        {
            bool canAttemptDig = m_Model != null && !m_IsClaimingReward && !m_IsSwinging && !m_IsAnimatingGem &&
                !m_IsStageTransitioning && !m_Model.IsStageComplete;
            for (int index = 0; index < m_Cells.Count; index++)
            {
                GridSearchCellView cell = m_Cells[index];
                if (cell.gameObject.activeSelf) cell.SetInteractable(canAttemptDig && !m_Model.IsCellOpen(index));
            }

            bool needsHammers = canAttemptDig && m_Model.PickaxeCount == 0;
            if (needsHammers)
            {
                RectTransform tip = (RectTransform)m_HammerGuideTip.transform;
                PositionTip(tip, m_HammerGuideTipBackground, m_GridView.PickaxeCounter);
                if (!tip.gameObject.activeSelf)
                    m_HammerGuideTipTween = AnimateTip(m_HammerGuideTip).OnKill(() => m_HammerGuideTipTween = null);
            }
            else
            {
                HideHammerTips();
            }
        }

        private void ShowNoHammersTip(int cellId)
        {
            m_NoHammersTipTween?.Kill();
            PositionTip((RectTransform)m_NoHammersTip.transform, m_NoHammersTipBackground,
                (RectTransform)m_Cells[cellId].transform, (RectTransform)m_GridView.Layout.transform);
            m_NoHammersTipTween = AnimateTip(m_NoHammersTip)
                .AppendInterval(1.56f)
                .OnComplete(() => m_NoHammersTip.gameObject.SetActive(false))
                .OnKill(() => m_NoHammersTipTween = null);
        }

        private static Sequence AnimateTip(CanvasGroup tip)
        {
            tip.alpha = 0f;
            tip.transform.localScale = Vector3.one * 0.88f;
            tip.gameObject.SetActive(true);
            return DOTween.Sequence()
                .Append(tip.transform.DOScale(1f, 0.24f).SetEase(Ease.OutBack))
                .Join(tip.DOFade(1f, 0.14f).SetEase(Ease.OutQuad))
                .SetUpdate(true)
                .SetLink(tip.gameObject, LinkBehaviour.KillOnDisable);
        }

        private void HideHammerTips()
        {
            m_HammerGuideTipTween?.Kill();
            m_HammerGuideTipTween = null;
            m_HammerGuideTip.gameObject.SetActive(false);
            m_NoHammersTipTween?.Kill();
            m_NoHammersTipTween = null;
            m_NoHammersTip.gameObject.SetActive(false);
        }

        private static void PositionTip(RectTransform tip, RectTransform background, RectTransform anchor,
            RectTransform horizontalBounds = null)
        {
            const float padding = 12f;
            var overlay = (RectTransform)tip.parent;
            Vector3 position = overlay.InverseTransformPoint(
                anchor.TransformPoint(new Vector3(anchor.rect.center.x, anchor.rect.yMax)));
            Rect bounds = overlay.rect;
            Vector2 size = tip.rect.size;
            float left = bounds.xMin + padding;
            float right = bounds.xMax - padding;
            if (horizontalBounds != null)
            {
                float boardLeft = overlay.InverseTransformPoint(
                    horizontalBounds.TransformPoint(new Vector3(horizontalBounds.rect.xMin, 0f))).x;
                float boardRight = overlay.InverseTransformPoint(
                    horizontalBounds.TransformPoint(new Vector3(horizontalBounds.rect.xMax, 0f))).x;
                left = Mathf.Max(left, boardLeft);
                right = Mathf.Min(right, boardRight);
            }
            bool pointFromLeft = position.x - left < size.x * 0.9f &&
                right - position.x > position.x - left;
            tip.pivot = new Vector2(pointFromLeft ? 0.1f : 0.9f, 0.13f);
            background.localScale = new Vector3(pointFromLeft ? -1f : 1f, 1f, 1f);
            float minX = left + size.x * tip.pivot.x;
            float maxX = right - size.x * (1f - tip.pivot.x);
            position.x = minX <= maxX ? Mathf.Clamp(position.x, minX, maxX) : (minX + maxX) * 0.5f;
            position.y = Mathf.Min(position.y + 6f, bounds.yMax - padding - size.y * (1f - tip.pivot.y));
            tip.localPosition = position;
        }

        private void PublishState()
        {
            if (m_Model == null) return;
            GridSearchBoardSnapshot snapshot = m_Model.CreateSnapshot();
            m_OpenArgs?.StateChanged?.Invoke(snapshot);
            StateChanged?.Invoke(snapshot);
        }

        private void NotifyStageCompleted()
        {
            if (m_HasNotifiedStageCompleted) return;
            m_HasNotifiedStageCompleted = true;
            GameEntry.Sound?.PlayUISound(SoundId.SFX_GridSearch_Reveal);
            PublishState();
            PlayStageTransition();
        }

        private void PlayStageTransition()
        {
            m_IsStageTransitioning = true;
            RefreshCellInteractivity();
            GridSearchStageDefinition completedStage = m_Model.Stage;
            if (completedStage.StepId < 5)
            {
                GridSearchStageDefinition nextStage = GetRuntimeStage(completedStage.EventId, completedStage.StepId + 1);
                PlayGridSwitch(nextStage, m_Model.PickaxeCount, CompleteStageAdvance);
            }
            else
            {
                PlayFinalGridExit(CompleteAllStages);
            }
        }

        private void PlayGridSwitch(GridSearchStageDefinition nextStage, int pickaxeCount, Action completed)
        {
            if (CurrentGridArea == null || m_GridAreaPrefab == null)
                throw new InvalidOperationException("GridSearch GridArea transition bindings are incomplete.");
            RectTransform outgoingGrid = CurrentGridArea;
            RectTransform parent = outgoingGrid.parent as RectTransform;
            if (parent == null) throw new InvalidOperationException("GridSearch GridArea has no RectTransform parent.");

            GridSearchGridAreaView incomingView = Instantiate(m_GridAreaPrefab, m_GameArea, false);
            incomingView.name = "GridArea_Next";
            RectTransform incomingGrid = incomingView.RectTransform;
            incomingGrid.SetSiblingIndex(outgoingGrid.GetSiblingIndex() + 1);

            Vector2 targetPosition = outgoingGrid.anchoredPosition;
            float slideDistance = GetGridSlideDistance(outgoingGrid, parent);
            incomingGrid.anchoredPosition = targetPosition - Vector2.up * slideDistance;
            m_OutgoingGridArea = outgoingGrid;
            BindGridArea(incomingView);
            m_Model = new GridSearchBoardModel(m_Config, nextStage, pickaxeCount);
            RefreshRewardProgress(nextStage);
            ConfigureGrid(nextStage);
            BuildGemViews(nextStage);
            BuildFoodPlates();
            ApplyRestoredState();
            RefreshPickaxeCount();
            RefreshCellInteractivity();

            Sequence sequence = DOTween.Sequence();
            m_GridTransitionTween = sequence;
            sequence.Append(outgoingGrid.DOAnchorPos(targetPosition + Vector2.up * slideDistance,
                    m_GridTransitionDuration).SetEase(Ease.InOutCubic))
                .Join(incomingGrid.DOAnchorPos(targetPosition, m_GridTransitionDuration)
                    .SetEase(Ease.InOutCubic))
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(() =>
                {
                    if (m_GridTransitionTween == sequence) m_GridTransitionTween = null;
                    if (m_OutgoingGridArea != null) DestroyObject(m_OutgoingGridArea.gameObject);
                    m_OutgoingGridArea = null;
                    incomingView.name = "GridArea";
                    completed?.Invoke();
                })
                .OnKill(() =>
                {
                    if (m_GridTransitionTween == sequence) m_GridTransitionTween = null;
                });
        }

        private void PlayFinalGridExit(Action completed)
        {
            if (CurrentGridArea == null)
            {
                completed?.Invoke();
                return;
            }

            RectTransform parent = CurrentGridArea.parent as RectTransform;
            float slideDistance = GetGridSlideDistance(CurrentGridArea, parent);
            float targetY = CurrentGridArea.anchoredPosition.y + slideDistance;
            Tween tween = null;
            tween = CurrentGridArea.DOAnchorPosY(targetY, m_GridTransitionDuration)
                .SetEase(Ease.InOutCubic)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(() =>
                {
                    if (m_GridTransitionTween == tween) m_GridTransitionTween = null;
                    completed?.Invoke();
                })
                .OnKill(() =>
                {
                    if (m_GridTransitionTween == tween) m_GridTransitionTween = null;
                });
            m_GridTransitionTween = tween;
        }

        private void CompleteStageAdvance()
        {
            m_HasNotifiedStageCompleted = false;
            m_IsStageTransitioning = false;
            RefreshPickaxeCount();
            RefreshCellInteractivity();
            PublishState();
            StageCompleted?.Invoke();
        }

        private void CompleteAllStages()
        {
            m_IsStageTransitioning = false;
            RefreshRewardProgress(m_Model.Stage);
            ShowCompletionPage();
            RefreshCellInteractivity();
            StageCompleted?.Invoke();
        }

        private void ShowCompletionPage()
        {
            CurrentGridArea.gameObject.SetActive(false);
            m_CompletionCanvasGroup.alpha = 0f;
            m_CompletionCanvasGroup.gameObject.SetActive(true);
            m_CompletionTween = m_CompletionCanvasGroup.DOFade(1f, 0.32f)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnKill(() => m_CompletionTween = null);
        }

        private static float GetGridSlideDistance(RectTransform gridArea, RectTransform parent)
        {
            float gridHeight = gridArea != null ? gridArea.rect.height : 0f;
            float parentHeight = parent != null ? parent.rect.height : 0f;
            // Include the tray handle below the grid and the viewport's bottom padding.
            return Mathf.Max(1f, Mathf.Max(gridHeight, parentHeight)) + 96f;
        }

        private void ResetRuntimeBoard()
        {
            if (m_OpenArgs != null) m_OpenArgs.PickaxeCountChanged -= HandlePickaxeCountChanged;
#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
            if (m_TestControls != null)
                m_TestControls.PickaxeCountChanged -= HandleTestPickaxeCountChanged;
            m_TestControls = null;
#endif
            m_HammerTween?.Kill();
            HideHammerTips();
            m_IsSwinging = false;
            m_GemCollectionTween?.Kill();
            m_CompletionTween?.Kill();
            KillGridTransition();
            KillRewardProgressTween();
            if (m_OutgoingGridArea != null)
            {
                DestroyObject(m_OutgoingGridArea.gameObject);
                m_OutgoingGridArea = null;
            }
            RectTransform grid = CurrentGridArea;
            if (grid != null)
            {
                grid.gameObject.SetActive(true);
                grid.name = "GridArea";
                grid.anchoredPosition = m_GridAreaPrefab.RectTransform.anchoredPosition;
                ClearChildren(m_GridView.GemRoot);
            }
            if (m_CompletionCanvasGroup != null)
            {
                m_CompletionCanvasGroup.gameObject.SetActive(false);
                m_CompletionCanvasGroup.alpha = 1f;
            }
            m_IsAnimatingGem = false;
            m_IsStageTransitioning = false;
            m_IsClaimingReward = false;
            m_HasNotifiedStageCompleted = false;
            m_ClaimedRewardStepIds.Clear();
            ClearFoodPlates();
            m_Gems.Clear();
            m_Model = null;
            m_OpenArgs = null;
            m_NextCountdownRefreshTime = 0f;
        }

        private void KillGridTransition()
        {
            if (m_GridTransitionTween != null && m_GridTransitionTween.IsActive())
                m_GridTransitionTween.Kill();
            m_GridTransitionTween = null;
        }

        private void KillRewardProgressTween()
        {
            if (m_RewardProgressTween != null && m_RewardProgressTween.IsActive())
                m_RewardProgressTween.Kill();
            m_RewardProgressTween = null;
        }

        private static Image CreatePuzzleImage(string objectName, Transform parent, Sprite sprite,
            Vector2Int baseGridSize, float cellSize, int quarterTurns)
        {
            var imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            imageObject.layer = parent.gameObject.layer;
            var rect = (RectTransform)imageObject.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(baseGridSize.x * cellSize, baseGridSize.y * cellSize);
            rect.localEulerAngles = new Vector3(0f, 0f,
                -90f * GridSearchGemVisualDefinition.NormalizeQuarterTurns(quarterTurns));
            var image = imageObject.GetComponent<Image>();
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            return image;
        }

        private GridSearchStageDefinition GetRuntimeStage(int eventId, int stepId)
        {
            return m_OpenArgs?.GetStage != null ? m_OpenArgs.GetStage(stepId) : m_Config.GetStage(eventId, stepId);
        }

        private static void ClearChildren(Transform root)
        {
            if (root == null) return;
            for (int index = root.childCount - 1; index >= 0; index--)
            {
                GameObject child = root.GetChild(index).gameObject;
                if (Application.isPlaying) UnityEngine.Object.Destroy(child);
                else UnityEngine.Object.DestroyImmediate(child);
            }
        }

        private static void DestroyObject(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }

        private static GridSearchBoardOpenArgs ExtractOpenArgs(object userData)
        {
            if (userData is GridSearchBoardOpenArgs directArgs) return directArgs;
            return (userData as ActivityPageUserData)?.Request.Arguments as GridSearchBoardOpenArgs;
        }
    }
}
