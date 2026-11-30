using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.StageChallenge.UI
{
    /// <summary>
    /// 主页面只驱动 Prefab 中已经排好的 5/7 步平台和头像池。运行时不创建 UI，也不做屏幕适配；
    /// RectTransform 的坐标变化仅用于玩家要求的跳跃、落下和淘汰演出。
    /// </summary>
    public sealed class StageChallengeMainUIPanel : UGuiForm
    {
        private const float MaxTakeoffSpread = .16f;
        private const float SplashFadeDuration = .12f;
        private readonly ActivityRewardClaimPresentation m_ClaimPresentation = new ActivityRewardClaimPresentation();
        [Header("Header")]
        [SerializeField] private TMP_Text m_Countdown;
        [SerializeField] private TMP_Text m_Description;
        [SerializeField] private TMP_Text m_LevelCount;
        [SerializeField] private TMP_Text m_PlayerCount;
        [SerializeField] private TMP_Text m_PrizePool;
        [SerializeField] private Button m_DetailButton;
        [SerializeField] private Button m_CloseButton;

        [Header("Authored Board Modes")]
        [SerializeField] private StageChallengeStepContainerView m_Level5Container;
        [SerializeField] private StageChallengeStepContainerView m_Level7Container;

        [Header("Authored Avatar Pool")]
        [SerializeField] private RectTransform m_AvatarLayer;
        [SerializeField] private RectTransform m_AvatarLayoutOrigin;
        [SerializeField] private StageChallengeAvatarCellView[] m_Avatars =
            Array.Empty<StageChallengeAvatarCellView>();

        [Header("Board States")]
        [SerializeField] private GameObject m_GoalReadyState;
        [SerializeField] private GameObject m_FailedState;
        [SerializeField] private TMP_Text m_FailedLabel;
        [SerializeField] private GameObject m_ReadyOverlay;
        [SerializeField] private Button m_TapToContinueButton;
        [SerializeField] private StageChallengeMatchmakingView m_Matchmaking;
        [SerializeField] private TMP_Text[] m_OverlayPrizePools = Array.Empty<TMP_Text>();

        [Header("Victory Overlay")]
        [SerializeField] private GameObject m_VictoryOverlay;
        [SerializeField] private TMP_Text m_VictoryReward;
        [SerializeField] private Button m_VictoryClaimButton;
        [SerializeField] private StageChallengeAvatarCellView m_VictoryPlayerAvatar;
        [SerializeField] private StageChallengeAvatarCellView[] m_VictoryWinnerAvatars =
            Array.Empty<StageChallengeAvatarCellView>();
        [SerializeField] private GameObject[] m_VictoryWinnerSlots = Array.Empty<GameObject>();

        [Header("Avatar Animation")]
        [SerializeField, Min(0f)] private float m_CrouchDuration = 0.1f;
        [SerializeField, Min(0.01f)] private float m_JumpDuration = 0.48f;
        [SerializeField, Min(0f)] private float m_LandDuration = 0.12f;
        [SerializeField, Min(0f)] private float m_AvatarStagger = 0.025f;
        [SerializeField, Min(0f)] private float m_JumpPower = 72f;
        [SerializeField, Min(0.01f)] private float m_DropDuration = 0.42f;
        [SerializeField, Min(0f)] private float m_DropDistance = 260f;

        private StageChallengeActivityModule m_Module;
        private StageChallengeStepContainerView m_ActiveContainer;
        private Vector2[] m_AuthoredAvatarOffsets = Array.Empty<Vector2>();
        private Vector3[] m_AuthoredAvatarScales = Array.Empty<Vector3>();
        private Transform[] m_AvatarDrawOrder = Array.Empty<Transform>();
        private bool m_DropInForeground;
        private Sequence m_TransitionSequence;
        private float m_NextRefreshAt;
        private bool m_IsAnimating;
        private bool m_IsReadyOverlayVisible;
        private bool m_IsConfirmingPreparation;
        private StageChallengeSnapshot m_ReadySnapshot;
        private bool m_AudioSuppressed;
        private int m_DisplayedProgress;
        private int m_BoundEventId = int.MinValue;
        private int m_BoundCrowdSeed = int.MinValue;
        private int m_TransitionEventId = int.MinValue;
        private int m_TransitionCrowdSeed = int.MinValue;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_DetailButton != null) m_DetailButton.AddSafeClickWithSound(OnDetailClicked);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
            if (m_TapToContinueButton != null) m_TapToContinueButton.AddSafeClickWithSound(HideReadyOverlay);
            if (m_VictoryClaimButton != null)
                m_VictoryClaimButton.AddSafeClickWithSound(() => ClaimVictoryAsync().Forget(Debug.LogException));
            CacheAuthoredAvatarLayout();
        }

        protected override void OnOpen(object userData)
        {
            m_AudioSuppressed = false;
            m_Matchmaking?.SetAudioSuppressed(false);
            m_Module = StageChallengeUIUtility.ResolveModule(userData);
            if (m_Module != null) m_Module.StateChanged += Refresh;
            StageChallengeSnapshot openingSnapshot = m_Module?.GetSnapshot();
            m_ReadySnapshot = openingSnapshot;
            m_IsConfirmingPreparation = false;
            m_IsReadyOverlayVisible = m_ReadyOverlay != null && openingSnapshot != null &&
                openingSnapshot.NeedsPreparation;
            if (m_ReadyOverlay != null) m_ReadyOverlay.SetActive(m_IsReadyOverlayVisible);
            base.OnOpen(userData);
            Refresh();
            if (m_IsReadyOverlayVisible) m_Matchmaking?.Play(openingSnapshot);
            if (!m_IsReadyOverlayVisible) TryPlayPendingProgress();
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_ActiveContainer == null || m_Module == null) return;
            RefreshDescription(m_ActiveContainer.Count - 1, m_DisplayedProgress);
            if (m_FailedState != null && m_FailedState.activeSelf)
                RefreshFailedLabel(m_Module.GetSnapshot());
            for (int index = 0; index < m_ActiveContainer.Count; index++)
                m_ActiveContainer.GetStep(index)?.RefreshLabel(index);
        }

        private void OnDestroy() => m_ClaimPresentation.Cancel();

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_AudioSuppressed = true;
            m_ClaimPresentation.Cancel();
            m_Matchmaking?.Stop();
            KillTransition();
            if (m_Module != null) m_Module.StateChanged -= Refresh;
            m_ReadySnapshot = null;
            m_IsConfirmingPreparation = false;
            m_Module = null;
            base.OnClose(isShutdown, userData);
        }

        protected override Tween OnCloseUIAnimation()
        {
            m_AudioSuppressed = true;
            m_Matchmaking?.SetAudioSuppressed(true);
            return base.OnCloseUIAnimation();
        }

        protected override void OnCover()
        {
            base.OnCover();
            m_AudioSuppressed = true;
            m_Matchmaking?.SetAudioSuppressed(true);
        }

        protected override void OnReveal()
        {
            base.OnReveal();
            m_AudioSuppressed = false;
            m_Matchmaking?.SetAudioSuppressed(false);
        }

        private void PlayAnimationSound(int soundId)
        {
            if (!m_AudioSuppressed && m_Module != null && Application.isPlaying)
                GameEntry.Sound?.PlayUISound(soundId);
        }

        private void Update()
        {
            if (m_Module == null || Time.unscaledTime < m_NextRefreshAt) return;
            m_NextRefreshAt = Time.unscaledTime + 1f;
            if (!m_Module.IsOpen) { if (Available) Close(); return; }
            RefreshCountdown(m_Module.GetSnapshot());
        }

        private void Refresh()
        {
            if (m_Module == null) return;
            StageChallengeSnapshot snapshot = m_Module.GetSnapshot();
            RefreshCountdown(snapshot);
            ResolveActiveContainer(snapshot.StepCount);
            if (m_IsAnimating && (snapshot.EventId != m_TransitionEventId ||
                                  snapshot.CrowdSeed != m_TransitionCrowdSeed))
                KillTransition();
            BindAvatarSprites(snapshot);
            if (m_IsAnimating) return;

            int displayedProgress = snapshot.HasPendingProgress
                ? snapshot.LastPresentedProgress
                : snapshot.CurrentProgress;
            ApplyStableState(snapshot, displayedProgress);
            if (!m_IsReadyOverlayVisible) TryPlayPendingProgress(snapshot);
        }

        private void TryPlayPendingProgress(StageChallengeSnapshot snapshot = null)
        {
            if (m_Module == null || m_IsAnimating || m_IsReadyOverlayVisible) return;
            snapshot ??= m_Module.GetSnapshot();
            if (!snapshot.HasPendingProgress)
            {
                ApplyStableState(snapshot, snapshot.CurrentProgress);
                return;
            }
            if (m_ActiveContainer == null || m_Avatars == null || m_Avatars.Length == 0)
            {
                m_Module.MarkProgressPresented(snapshot.CurrentProgress);
                ApplyStableState(snapshot, snapshot.CurrentProgress);
                return;
            }

            var sequence = DOTween.Sequence().Pause();
            for (int progress = snapshot.LastPresentedProgress + 1;
                 progress <= snapshot.CurrentProgress;
                 progress++)
            {
                int fromProgress = progress - 1;
                int toProgress = progress;
                sequence.Append(BuildStepTransition(snapshot, fromProgress, toProgress));
            }

            m_IsAnimating = true;
            m_TransitionEventId = snapshot.EventId;
            m_TransitionCrowdSeed = snapshot.CrowdSeed;
            m_TransitionSequence = sequence;
            sequence
                .SetUpdate(true)
                .SetLink(gameObject, LinkBehaviour.KillOnDisable)
                .OnComplete(() =>
                {
                    m_IsAnimating = false;
                    m_TransitionSequence = null;
                    m_TransitionEventId = int.MinValue;
                    m_TransitionCrowdSeed = int.MinValue;
                    if (m_Module == null) return;
                    Refresh();
                })
                .OnKill(() =>
                {
                    if (m_TransitionSequence != sequence) return;
                    m_TransitionSequence = null;
                    m_IsAnimating = false;
                    m_TransitionEventId = int.MinValue;
                    m_TransitionCrowdSeed = int.MinValue;
                });
            m_TransitionSequence.Play();
        }

        private Sequence BuildStepTransition(StageChallengeSnapshot snapshot, int fromProgress, int toProgress)
        {
            int sourceVisible = GetVisualAvatarCount(snapshot, fromProgress);
            int targetVisible = GetVisualAvatarCount(snapshot, toProgress);
            bool logicalElimination = snapshot.UserCountsInStep[fromProgress] >
                snapshot.UserCountsInStep[toProgress];
            int dropCount = Mathf.Max(sourceVisible - targetVisible, logicalElimination ? 1 : 0);
            int movingCount = Mathf.Min(m_Avatars.Length, targetVisible + dropCount);
            movingCount = Mathf.Max(movingCount, sourceVisible);

            StageChallengeStepView sourceStep = m_ActiveContainer.GetStep(fromProgress);
            StageChallengeStepView targetStep = m_ActiveContainer.GetStep(toProgress);
            Vector2 sourceCenter = GetLayerPosition(sourceStep?.PeopleRoot);
            Vector2 targetCenter = GetLayerPosition(targetStep?.PeopleRoot);
            Vector2 gap = Vector2.Lerp(sourceCenter, targetCenter, .5f);
            bool eliminatePlayer = snapshot.IsFailed && toProgress == snapshot.CurrentProgress;
            float riseDuration = m_JumpDuration * .5f;
            float stagger = Mathf.Min(m_AvatarStagger, MaxTakeoffSpread / Mathf.Max(1, movingCount - 1));
            const float preparationDelay = 0.01f;
            var stepSequence = DOTween.Sequence().Pause();
            stepSequence.AppendCallback(() => PrepareTransition(snapshot, fromProgress, movingCount, sourceCenter));
            stepSequence.AppendInterval(preparationDelay);
            bool hasTakeoffCue = false;
            bool hasLandingCue = false;
            bool hasFallCue = false;
            for (int index = 0; index < movingCount; index++)
            {
                StageChallengeAvatarCellView cell = m_Avatars[index];
                if (cell == null || cell.RectTransform == null) continue;
                RectTransform avatar = cell.RectTransform;
                Vector3 baseScale = GetAuthoredScale(index);
                Vector3 crouchScale = new Vector3(baseScale.x * 1.08f, baseScale.y * 0.82f, baseScale.z);
                Vector2 offset = GetAuthoredOffset(index);
                Vector2 destination = targetCenter + offset;
                Vector2 apex = gap + offset;
                apex.y = Mathf.Max(sourceCenter.y + offset.y, destination.y) + m_JumpPower;
                var jump = DOTween.Sequence().Pause()
                    .Append(avatar.DOScale(crouchScale, m_CrouchDuration).SetEase(Ease.OutQuad));
                if (!hasTakeoffCue)
                {
                    jump.AppendCallback(() => PlayAnimationSound(SoundId.SFX_Challenge_Flight));
                    hasTakeoffCue = true;
                }
                jump.Append(avatar.DOAnchorPosX(apex.x, riseDuration).SetEase(Ease.Linear))
                    .Join(avatar.DOAnchorPosY(apex.y, riseDuration).SetEase(Ease.OutQuad))
                    .Join(avatar.DOScale(baseScale, riseDuration).SetEase(Ease.OutQuad));

                if (index >= targetVisible || (index == 0 && eliminatePlayer))
                {
                    // The eliminated avatar leaves the jump at the apex and falls into the gap.
                    Vector2 water = gap + new Vector2(Mathf.Clamp(offset.x * .45f, -34f, 34f),
                        -m_DropDistance + Mathf.Clamp(offset.y * .25f, -12f, 12f));
                    float direction = targetCenter.x >= sourceCenter.x ? 1f : -1f;
                    AppendFall(jump, cell, water, -direction * 55f, !hasFallCue);
                    hasFallCue = true;
                }
                else
                {
                    float descentDuration = m_JumpDuration - riseDuration;
                    jump.Append(avatar.DOAnchorPosX(destination.x, descentDuration).SetEase(Ease.Linear))
                        .Join(avatar.DOAnchorPosY(destination.y, descentDuration).SetEase(Ease.InQuad));
                    if (!hasLandingCue)
                    {
                        jump.AppendCallback(() => PlayAnimationSound(SoundId.SFX_Challenge_Arrival));
                        hasLandingCue = true;
                    }
                    Vector3 impactScale = new Vector3(baseScale.x * 1.06f, baseScale.y * .88f, baseScale.z);
                    jump.Append(avatar.DOScale(impactScale, m_LandDuration / 3f).SetEase(Ease.OutQuad))
                        .Append(avatar.DOScale(baseScale, m_LandDuration * (2f / 3f)).SetEase(Ease.OutBack));
                }
                stepSequence.Insert(preparationDelay + index * stagger, jump);
            }

            stepSequence.AppendCallback(() => CompleteTransitionStep(snapshot, toProgress));
            return stepSequence;
        }

        private void PrepareTransition(StageChallengeSnapshot snapshot, int fromProgress, int movingCount,
            Vector2 sourceCenter)
        {
            RefreshText(snapshot, fromProgress);
            m_ActiveContainer?.Bind(snapshot, fromProgress);
            for (int index = 0; index < m_Avatars.Length; index++)
            {
                StageChallengeAvatarCellView cell = m_Avatars[index];
                if (cell == null || cell.RectTransform == null) continue;
                bool visible = index < movingCount;
                cell.SetVisible(visible);
                if (!visible) continue;
                RectTransform avatar = cell.RectTransform;
                avatar.anchoredPosition = sourceCenter + GetAuthoredOffset(index);
                avatar.localScale = GetAuthoredScale(index);
                avatar.localEulerAngles = Vector3.zero;
                if (cell.CanvasGroup != null) cell.CanvasGroup.alpha = 1f;
            }
        }

        private void CompleteTransitionStep(StageChallengeSnapshot snapshot, int progress)
        {
            if (m_Module == null) return;
            m_Module.MarkProgressPresented(progress);
            ApplyStableState(snapshot, progress);
            if (progress == snapshot.CurrentProgress)
            {
                if (snapshot.IsFailed) PlayAnimationSound(SoundId.SFX_Challenge_Fail);
                else if (progress >= snapshot.StepCount) PlayAnimationSound(SoundId.SFX_Challenge_Finish);
            }
        }

        private void ApplyStableState(StageChallengeSnapshot snapshot, int displayedProgress)
        {
            if (snapshot == null) return;
            RestoreAvatarDrawOrder();
            displayedProgress = Mathf.Clamp(displayedProgress, 0, snapshot.StepCount);
            ResolveActiveContainer(snapshot.StepCount);
            BindAvatarSprites(snapshot);
            RefreshText(snapshot, displayedProgress);
            m_ActiveContainer?.Bind(snapshot, displayedProgress);

            StageChallengeStepView step = m_ActiveContainer?.GetStep(displayedProgress);
            Vector2 center = GetLayerPosition(step?.PeopleRoot);
            int visibleCount = GetVisualAvatarCount(snapshot, displayedProgress);
            for (int index = 0; index < m_Avatars.Length; index++)
            {
                StageChallengeAvatarCellView cell = m_Avatars[index];
                if (cell == null || cell.RectTransform == null) continue;
                bool visible = index < visibleCount &&
                    !(snapshot.IsFailed && displayedProgress >= snapshot.CurrentProgress && index == 0);
                cell.SetVisible(visible);
                RectTransform avatar = cell.RectTransform;
                avatar.anchoredPosition = center + GetAuthoredOffset(index);
                avatar.localScale = GetAuthoredScale(index);
                avatar.localEulerAngles = Vector3.zero;
                if (cell.CanvasGroup != null) cell.CanvasGroup.alpha = visible ? 1f : 0f;
            }
        }

        private void RefreshText(StageChallengeSnapshot snapshot, int displayedProgress)
        {
            m_DisplayedProgress = displayedProgress;
            int people = displayedProgress < snapshot.UserCountsInStep.Count
                ? snapshot.UserCountsInStep[displayedProgress]
                : snapshot.CurrentUserCount;
            RefreshDescription(snapshot.StepCount, displayedProgress);
            if (m_LevelCount != null) m_LevelCount.SetText("{0}/{1}", displayedProgress, snapshot.StepCount);
            if (m_PlayerCount != null) m_PlayerCount.SetText("{0}/{1}", people, snapshot.JoinedUserCount);
            if (m_PrizePool != null) m_PrizePool.SetText("{0}", snapshot.RewardCoinPool);
            foreach (TMP_Text pool in m_OverlayPrizePools)
                if (pool != null) pool.SetText("{0}", snapshot.RewardCoinPool);
            if (m_GoalReadyState != null)
                m_GoalReadyState.SetActive(displayedProgress >= snapshot.StepCount);
            if (m_FailedState != null)
            {
                bool failed = snapshot.IsFailed && displayedProgress >= snapshot.CurrentProgress;
                if (failed) RefreshFailedLabel(snapshot);
                m_FailedState.SetActive(failed);
            }
            RefreshVictoryOverlay(snapshot, displayedProgress);
        }

        private void RefreshDescription(int stepCount, int displayedProgress)
        {
            if (m_Description != null && GameEntry.Localization != null)
                m_Description.text = GameEntry.Localization.GetString(LocalizationKeys.Challenge_LevelsRemaining,
                    Mathf.Max(0, stepCount - displayedProgress));
        }

        private void RefreshFailedLabel(StageChallengeSnapshot snapshot)
        {
            if (m_FailedLabel == null || GameEntry.Localization == null) return;
            int waitMinutes = Mathf.CeilToInt(snapshot.IntervalSeconds / 60f);
            m_FailedLabel.text = GameEntry.Localization.GetString(LocalizationKeys.Challenge_RoundFailed, waitMinutes);
        }

        private void ResolveActiveContainer(int stepCount)
        {
            StageChallengeStepContainerView selected = m_Level5Container != null &&
                m_Level5Container.Supports(stepCount)
                ? m_Level5Container
                : m_Level7Container != null && m_Level7Container.Supports(stepCount)
                    ? m_Level7Container
                    : null;
            if (m_Level5Container != null) m_Level5Container.gameObject.SetActive(selected == m_Level5Container);
            if (m_Level7Container != null) m_Level7Container.gameObject.SetActive(selected == m_Level7Container);
            m_ActiveContainer = selected;
        }

        private void CacheAuthoredAvatarLayout()
        {
            int count = m_Avatars?.Length ?? 0;
            m_AuthoredAvatarOffsets = new Vector2[count];
            m_AuthoredAvatarScales = new Vector3[count];
            if (m_AvatarLayer == null) return;
            m_AvatarDrawOrder = new Transform[m_AvatarLayer.childCount];
            for (int i = 0; i < m_AvatarDrawOrder.Length; i++)
                m_AvatarDrawOrder[i] = m_AvatarLayer.GetChild(i);
            Vector2 origin = GetLayerPosition(m_AvatarLayoutOrigin);
            for (int index = 0; index < count; index++)
            {
                StageChallengeAvatarCellView cell = m_Avatars[index];
                if (cell == null || cell.RectTransform == null) continue;
                m_AuthoredAvatarOffsets[index] = GetLayerPosition(cell.RectTransform) - origin;
                m_AuthoredAvatarScales[index] = cell.RectTransform.localScale;
            }
        }

        private void BindAvatarSprites(StageChallengeSnapshot snapshot)
        {
            if (snapshot.EventId == m_BoundEventId && snapshot.CrowdSeed == m_BoundCrowdSeed) return;
            AvatarDatabaseSO database = GameEntry.CustomConfig == null ? null : GameEntry.CustomConfig.AvatarConfig;
            if (database == null) return;
            IReadOnlyList<AvatarEntrySO> avatars = database.GetAllAvatars();
            for (int index = 0; index < m_Avatars.Length; index++)
            {
                StageChallengeAvatarCellView cell = m_Avatars[index];
                if (cell == null) continue;
                Sprite avatar = null;
                Sprite frame = null;
                if (index == 0)
                {
                    if (database.TryGetAvatar(GameEntry.SaveData.AvatarId, out AvatarEntrySO avatarEntry))
                        avatar = avatarEntry.sprite;
                    if (database.TryGetFrame(GameEntry.SaveData.AvatarFrameId, out AvatarFrameEntrySO frameEntry))
                        frame = frameEntry.sprite;
                }
                else if (avatars.Count > 0)
                {
                    uint value = unchecked((uint)snapshot.CrowdSeed + (uint)index * 2654435761u);
                    AvatarEntrySO entry = avatars[(int)(value % (uint)avatars.Count)];
                    if (entry != null) avatar = entry.sprite;
                    IReadOnlyList<AvatarFrameEntrySO> frames = database.GetAllFrames();
                    if (frames.Count > 0)
                    {
                        AvatarFrameEntrySO frameEntry = frames[(int)((value >> 8) % (uint)frames.Count)];
                        if (frameEntry != null) frame = frameEntry.sprite;
                    }
                }
                cell.Bind(avatar, frame);
            }
            BindVictoryAvatars(database, avatars, snapshot);
            m_BoundEventId = snapshot.EventId;
            m_BoundCrowdSeed = snapshot.CrowdSeed;
        }

        private int GetVisualAvatarCount(StageChallengeSnapshot snapshot, int progress)
        {
            int poolCount = m_Avatars?.Length ?? 0;
            if (poolCount == 0) return 0;
            int finalCount = snapshot.UserCountsInStep.Count > snapshot.StepCount
                ? snapshot.UserCountsInStep[snapshot.StepCount]
                : 1;
            int finalVisible = Mathf.Clamp(finalCount, 1, poolCount);
            if (progress <= 0) return poolCount;
            if (progress >= snapshot.StepCount) return finalVisible;
            float remaining = Mathf.InverseLerp(finalCount, snapshot.JoinedUserCount,
                snapshot.UserCountsInStep[progress]);
            return Mathf.RoundToInt(Mathf.Lerp(finalVisible, poolCount, remaining));
        }

        private Vector2 GetLayerPosition(RectTransform target)
        {
            if (m_AvatarLayer == null || target == null) return Vector2.zero;
            return m_AvatarLayer.InverseTransformPoint(target.position);
        }

        private Vector2 GetAuthoredOffset(int index) => index >= 0 && index < m_AuthoredAvatarOffsets.Length
            ? m_AuthoredAvatarOffsets[index]
            : Vector2.zero;

        private Vector3 GetAuthoredScale(int index) => index >= 0 && index < m_AuthoredAvatarScales.Length &&
            m_AuthoredAvatarScales[index] != Vector3.zero
            ? m_AuthoredAvatarScales[index]
            : Vector3.one;

        private void RefreshCountdown(StageChallengeSnapshot snapshot)
        {
            if (m_Countdown != null)
                m_Countdown.SetText(StageChallengeUIUtility.FormatCountdown(snapshot.EndUtc - DateTimeOffset.UtcNow));
        }

        private void OnDetailClicked()
        {
            if (m_Module != null) m_Module.OpenRulesAsync().Forget(Debug.LogException);
        }

        private void HideReadyOverlay() => ConfirmPreparationAsync().Forget(Debug.LogException);

        private async UniTask ConfirmPreparationAsync()
        {
            if (!m_IsReadyOverlayVisible || m_IsConfirmingPreparation || m_Module == null ||
                (m_Matchmaking != null && !m_Matchmaking.IsComplete)) return;
            var module = m_Module;
            var presented = m_ReadySnapshot;
            m_IsConfirmingPreparation = true;
            try
            {
                bool confirmed = await module.ConfirmPreparationAsync(presented, this.GetCancellationTokenOnDestroy());
                if (!confirmed || !ReferenceEquals(module, m_Module) || !ReferenceEquals(presented, m_ReadySnapshot)) return;
                m_IsReadyOverlayVisible = false;
                if (m_ReadyOverlay != null) m_ReadyOverlay.SetActive(false);
                TryPlayPendingProgress();
            }
            finally
            {
                if (ReferenceEquals(presented, m_ReadySnapshot)) m_IsConfirmingPreparation = false;
            }
        }

        private void RefreshVictoryOverlay(StageChallengeSnapshot snapshot, int displayedProgress)
        {
            bool visible = snapshot != null && !snapshot.IsFailed && displayedProgress >= snapshot.StepCount &&
                snapshot.CurrentProgress >= snapshot.StepCount;
            if (m_VictoryOverlay != null) m_VictoryOverlay.SetActive(visible);
            if (!visible) return;
            if (m_VictoryReward != null) m_VictoryReward.SetText("x{0}", snapshot.RewardCoinShare);
            if (m_VictoryClaimButton != null) m_VictoryClaimButton.interactable = snapshot.CanReceiveReward && !m_ClaimPresentation.IsBusy;
        }

        private async UniTask ClaimVictoryAsync()
        {
            if (m_Module == null || m_ClaimPresentation.IsBusy || m_VictoryClaimButton == null || !m_VictoryClaimButton.interactable) return;
            var module = m_Module;
            int version = m_ClaimPresentation.Version;
            var catalog = GameEntry.CustomConfig?.RewardCatalog;
            if (catalog == null || !catalog.TryGetDefinition("common", "currency.money", out var gold))
            {
                Debug.LogWarning("[StageChallengeMainUIPanel] Gold reward definition is not loaded.");
                return;
            }
            var data = new RewardClaimData { SourcePage = nameof(StageChallengeMainUIPanel) };
            data.Add(new RewardEntry(gold, RewardGrantMode.AddQuantity, module.GetSnapshot().RewardCoinShare));
            m_VictoryClaimButton.interactable = false;
            try
            {
                ActivityRewardReceipt receipt = await m_ClaimPresentation.ClaimAsync(data,
                    () => module.ClaimRewardAsync(), () => ReferenceEquals(m_Module, module));
                if (version != m_ClaimPresentation.Version || !ReferenceEquals(m_Module, module)) return;
                if (receipt.Status == ActivityRewardStatus.Granted || receipt.Status == ActivityRewardStatus.AlreadyGranted)
                    Close();
                else
                    Refresh();
            }
            finally
            {
                if (version == m_ClaimPresentation.Version && ReferenceEquals(m_Module, module)) Refresh();
            }
        }

        private void BindVictoryAvatars(AvatarDatabaseSO database, IReadOnlyList<AvatarEntrySO> avatars,
            StageChallengeSnapshot snapshot)
        {
            if (database == null || snapshot == null) return;
            BindAvatarCell(m_VictoryPlayerAvatar, database, avatars, snapshot, 0, true);
            if (m_VictoryPlayerAvatar != null) m_VictoryPlayerAvatar.SetVisible(true);
            if (m_VictoryWinnerAvatars == null) return;
            int finalWinnerCount = snapshot.UserCountsInStep.Count > snapshot.StepCount
                ? snapshot.UserCountsInStep[snapshot.StepCount]
                : 1;
            int npcWinnerCount = Mathf.Clamp(finalWinnerCount - 1, 0, m_VictoryWinnerAvatars.Length);
            for (int index = 0; index < m_VictoryWinnerAvatars.Length; index++)
            {
                BindAvatarCell(m_VictoryWinnerAvatars[index], database, avatars, snapshot, index + 1, false);
                if (m_VictoryWinnerAvatars[index] != null)
                    m_VictoryWinnerAvatars[index].SetVisible(index < npcWinnerCount);
                if (index < m_VictoryWinnerSlots.Length && m_VictoryWinnerSlots[index] != null)
                    m_VictoryWinnerSlots[index].SetActive(index < npcWinnerCount);
            }
        }

        internal static void BindAvatarCell(StageChallengeAvatarCellView cell, AvatarDatabaseSO database,
            IReadOnlyList<AvatarEntrySO> avatars, StageChallengeSnapshot snapshot, int index, bool player)
        {
            if (cell == null) return;
            Sprite avatar = null;
            Sprite frame = null;
            uint value = unchecked((uint)snapshot.CrowdSeed + (uint)Mathf.Max(1, index) * 2654435761u);
            if (player)
            {
                if (database.TryGetAvatar(GameEntry.SaveData.AvatarId, out AvatarEntrySO avatarEntry)) avatar = avatarEntry.sprite;
                if (database.TryGetFrame(GameEntry.SaveData.AvatarFrameId, out AvatarFrameEntrySO frameEntry)) frame = frameEntry.sprite;
            }
            else if (avatars.Count > 0)
            {
                AvatarEntrySO entry = avatars[(int)(value % (uint)avatars.Count)];
                if (entry != null) avatar = entry.sprite;
                IReadOnlyList<AvatarFrameEntrySO> frames = database.GetAllFrames();
                if (frames.Count > 0)
                {
                    AvatarFrameEntrySO frameEntry = frames[(int)((value >> 8) % (uint)frames.Count)];
                    if (frameEntry != null) frame = frameEntry.sprite;
                }
            }
            cell.Bind(avatar, frame);
        }

        private void AppendFall(Sequence jump, StageChallengeAvatarCellView cell, Vector2 water,
            float tilt, bool playCues)
        {
            RectTransform avatar = cell.RectTransform;
            jump.AppendCallback(() =>
            {
                avatar.SetAsLastSibling();
                m_DropInForeground = true;
                if (playCues) PlayAnimationSound(SoundId.SFX_Challenge_Fall);
            });
            jump.Append(avatar.DOAnchorPosX(water.x, m_DropDuration).SetEase(Ease.OutQuad))
                .Join(avatar.DOAnchorPosY(water.y, m_DropDuration).SetEase(Ease.InQuad))
                .Join(avatar.DOLocalRotate(new Vector3(0f, 0f, tilt), m_DropDuration).SetEase(Ease.OutQuad));
            if (playCues) jump.AppendCallback(() => PlayAnimationSound(SoundId.SFX_Challenge_Splash));
            if (cell.CanvasGroup != null)
                jump.Append(cell.CanvasGroup.DOFade(0f, SplashFadeDuration));
            jump.AppendCallback(() => cell.SetVisible(false));
        }

        private void RestoreAvatarDrawOrder()
        {
            if (!m_DropInForeground) return;
            foreach (var child in m_AvatarDrawOrder)
                if (child != null) child.SetAsLastSibling();
            m_DropInForeground = false;
        }

        private void KillTransition()
        {
            Sequence sequence = m_TransitionSequence;
            m_TransitionSequence = null;
            m_IsAnimating = false;
            m_TransitionEventId = int.MinValue;
            m_TransitionCrowdSeed = int.MinValue;
            sequence?.Kill(false);
            RestoreAvatarDrawOrder();
        }
    }
}
