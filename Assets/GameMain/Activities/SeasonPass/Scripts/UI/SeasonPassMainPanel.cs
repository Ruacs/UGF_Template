using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    /// <summary>
    /// 通行证主页面的行为脚本。视觉层完全由模块内 Prefab 持有；设计师在 Inspector 绑定字段。
    /// </summary>
    public sealed class SeasonPassMainPanel : UGuiForm
    {
        private readonly ActivityRewardClaimPresentation m_ClaimPresentation = new ActivityRewardClaimPresentation();
        private const float ProgressTweenDuration = 0.35f;

        [Header("Designer-owned bindings")]
        [SerializeField] private TMP_Text m_Title;
        [SerializeField] private TMP_Text m_Countdown;
        [SerializeField] private TMP_Text m_Progress;
        [SerializeField] private Image m_ProgressFill;
        [SerializeField] private TMP_Text m_TierTMP;
        [SerializeField] private Button m_ActivateButton;
        [SerializeField] private Button m_RulesButton;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private Transform m_TierContent;
        [SerializeField] private SeasonPassTierRowView m_TierRowTemplate;
        [SerializeField] private Transform m_BonusBankRowRoot;
        [Tooltip("留空时保留项目当前语言字体；有中文正文时由页面 Prefab 显式指定。")]
        [SerializeField] private TMP_FontAsset m_TextFont;

        private readonly List<SeasonPassTierRowView> m_Rows = new List<SeasonPassTierRowView>();
        private SeasonPassActivityModule m_Module;
        private SeasonPassBonusBankView m_BonusBankView;
        private Tween m_ProgressTween;
        private int m_ProgressTarget;
        private float m_BonusProgressTarget;
        private int m_OpenVersion;
        private bool m_HasProgressTarget;
        private Tween m_FocusTierTween;
        private Tween m_InlineRewardTween;
        private bool m_ReportedMissingBindings;
        private bool m_ShouldFocusCurrentTier;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_RulesButton != null) m_RulesButton.AddSafeClickWithSound(OnClickRules);
            if (m_ActivateButton != null) m_ActivateButton.AddSafeClickWithSound(OnClickActivate);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
            if (m_TierRowTemplate != null) m_TierRowTemplate.gameObject.SetActive(false);
            m_BonusBankView = m_BonusBankRowRoot != null
                ? m_BonusBankRowRoot.GetComponent<SeasonPassBonusBankView>()
                : null;
            ApplyConfiguredFont();
            ReportMissingBindingsOnce();
        }

        protected override void OnOpen(object userData)
        {
            m_OpenVersion++;
            m_Module = ExtractModule(userData);
            m_ShouldFocusCurrentTier = true;
            base.OnOpen(userData);
            ApplyConfiguredFont();
            Refresh();
        }

        private void OnDestroy() => m_ClaimPresentation.Cancel();

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_Module != null) RefreshCountdown(m_Module.GetSnapshot());
            foreach (SeasonPassTierRowView row in m_Rows)
                if (row != null) row.RefreshRewardLocalization();
        }

        private void RefreshCountdown(SeasonPassSnapshot snapshot)
        {
            TimeSpan remaining = snapshot.EndUtc - DateTimeOffset.UtcNow;
            if (NumberFormatUtil.UsesUnifiedTimeUnits)
            {
                SetText(m_Countdown, NumberFormatUtil.FormatDayHourUnits((long)remaining.TotalSeconds));
                return;
            }
            SetText(m_Countdown, string.Format(
                GameEntry.Localization?.GetString(LocalizationKeys.Activity_Time_DaysHours) ?? "{0}d{1:00}h",
                remaining.Days, remaining.Hours));
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_ClaimPresentation.Cancel();
            m_OpenVersion++;
            m_InlineRewardTween?.Kill();
            StopProgressAnimation();
            m_FocusTierTween?.Kill();
            m_FocusTierTween = null;
            m_ShouldFocusCurrentTier = false;
            base.OnClose(isShutdown, userData);
            m_Module = null;
        }

        private void OnDisable()
        {
            m_OpenVersion++;
            m_InlineRewardTween?.Kill();
            StopProgressAnimation();
            m_FocusTierTween?.Kill();
            m_FocusTierTween = null;
        }

        private void OnEnable()
        {
            if (m_Module != null && !m_HasProgressTarget) Refresh();
        }

        protected override void SubscribeEvents()
        {
            base.SubscribeEvents();
            if (m_Module != null) m_Module.StateChanged += Refresh;
            if (GameEntry.Shop != null) GameEntry.Shop.OnEnableShopChanged += OnShopEnabledChanged;
        }

        protected override void UnsubscribeEvents()
        {
            if (m_Module != null) m_Module.StateChanged -= Refresh;
            if (GameEntry.Shop != null) GameEntry.Shop.OnEnableShopChanged -= OnShopEnabledChanged;
            base.UnsubscribeEvents();
        }

        private void OnShopEnabledChanged(bool enabled) => Refresh();

        private void Refresh()
        {
            if (m_Module == null) return;
            SeasonPassSnapshot snapshot = m_Module.GetSnapshot();

            SetText(m_Title, GameEntry.Localization != null
                ? GameEntry.Localization.GetString(LocalizationKeys.SeasonPass_Rules_Title) : snapshot.DisplayName);
            RefreshCountdown(snapshot);
            bool showPurchase = !snapshot.IsPremiumActivated &&
                (Ads.AdsManager.IsIapEnabled || m_Module.HasPaidGoldPassPendingSave);
            SetActive(m_ActivateButton, showPurchase);
            Action openPurchase = showPurchase ? OnClickPremiumLane : null;

            EnsureRows(snapshot.Tiers.Count);
            for (int i = 0; i < m_Rows.Count; i++)
            {
                bool visible = i < snapshot.Tiers.Count;
                m_Rows[i].gameObject.SetActive(visible);
                if (visible)
                {
                    SeasonPassTierSnapshot tier = snapshot.Tiers[i];
                    m_Rows[i].Bind(tier, snapshot.Charge, snapshot.GetTierFillAmount(tier), OnClaimFree, OnClaimPremium,
                        openPurchase, snapshot.IsPremiumActivated);
                }
            }

            if (m_BonusBankView != null)
                m_BonusBankView.Bind(true, snapshot.BonusBankTier, snapshot.BonusBankTokens,
                    snapshot.BonusBankRequiredTokens, snapshot.IsBonusBankUnlocked, openPurchase);
            if (m_BonusBankRowRoot != null) m_BonusBankRowRoot.SetAsLastSibling();

            SetProgress(snapshot);

            if (!m_ShouldFocusCurrentTier) return;
            m_ShouldFocusCurrentTier = false;
            FocusCurrentTierAsync(SeasonPassTierProgress.Create(
                Mathf.FloorToInt(m_Module.DisplayedCharge), snapshot.Tiers).TargetTier).Forget(Debug.LogException);
        }

        private async UniTask FocusCurrentTierAsync(int tier)
        {
            int version = m_OpenVersion;
            // Wait for the dynamic rows and their layout groups to calculate their final size.
            await UniTask.Yield(PlayerLoopTiming.LastPostLateUpdate);
            if (version != m_OpenVersion || m_Module == null || !isActiveAndEnabled || m_TierContent == null || tier <= 0 || tier > m_Rows.Count) return;

            ScrollRect scrollRect = m_TierContent.GetComponentInParent<ScrollRect>();
            RectTransform content = scrollRect != null ? scrollRect.content : null;
            RectTransform viewport = scrollRect != null
                ? scrollRect.viewport ?? scrollRect.GetComponent<RectTransform>()
                : null;
            RectTransform target = m_Rows[tier - 1].transform as RectTransform;
            if (scrollRect == null || content == null || viewport == null || target == null) return;

            Canvas.ForceUpdateCanvases();
            float scrollableHeight = content.rect.height - viewport.rect.height;
            if (scrollableHeight <= 0f) return;

            Bounds targetBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(content, target);
            float targetOffset = Mathf.Clamp(-targetBounds.center.y - viewport.rect.height * 0.5f, 0f, scrollableHeight);
            float targetPosition = 1f - targetOffset / scrollableHeight;

            scrollRect.StopMovement();
            m_FocusTierTween?.Kill();
            m_FocusTierTween = DOTween.To(
                    () => scrollRect.verticalNormalizedPosition,
                    value => scrollRect.verticalNormalizedPosition = value,
                    targetPosition,
                    0.35f)
                .SetEase(Ease.OutCubic)
                .SetUpdate(true)
                .SetTarget(this);
        }

        private void EnsureRows(int count)
        {
            if (m_TierContent == null || m_TierRowTemplate == null) return;
            while (m_Rows.Count < count)
            {
                SeasonPassTierRowView row = Instantiate(m_TierRowTemplate, m_TierContent);
                row.name = $"Tier_{m_Rows.Count + 1}";
                if (m_TextFont != null) row.ApplyFont(m_TextFont);
                row.gameObject.SetActive(true);
                m_Rows.Add(row);
            }
        }

        private void SetProgress(SeasonPassSnapshot snapshot)
        {
            int requiredBonusTokens = snapshot.BonusBankRequiredTokens;
            float bonusTarget = (float)snapshot.BonusBankTier * requiredBonusTokens + snapshot.BonusBankTokens;
            bool firstRefresh = !m_HasProgressTarget;
            // Claim/purchase notifications must not restart an in-flight animation.
            if (!firstRefresh && m_ProgressTarget == snapshot.Charge && m_BonusProgressTarget == bonusTarget)
            {
                RenderProgress(snapshot, false);
                return;
            }
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            m_ProgressTarget = snapshot.Charge;
            m_BonusProgressTarget = bonusTarget;
            m_HasProgressTarget = true;
            m_Module.DisplayedCharge = Mathf.Clamp(m_Module.DisplayedCharge, 0f, snapshot.Charge);
            m_Module.DisplayedBonusProgress = Mathf.Clamp(m_Module.DisplayedBonusProgress, 0f, bonusTarget);
            RenderProgress(snapshot, false);
            if (m_Module.DisplayedCharge == snapshot.Charge && m_Module.DisplayedBonusProgress == bonusTarget) return;

            Sequence sequence = DOTween.Sequence();
            sequence.SetUpdate(true).SetTarget(this);
            m_ProgressTween = sequence;
            if (firstRefresh) sequence.AppendInterval(0.4f);
            int boundary = 0;
            float start = m_Module.DisplayedCharge;
            foreach (SeasonPassTierSnapshot tier in snapshot.Tiers)
            {
                boundary += Mathf.Max(0, tier.RequiredCharge);
                float end = Mathf.Min(boundary, snapshot.Charge);
                if (end <= start) continue;
                AppendProgressStep(sequence, snapshot, start, end, false, end >= boundary);
                start = end;
            }
            start = m_Module.DisplayedBonusProgress;
            while (start < bonusTarget)
            {
                float bonusBoundary = (Mathf.Floor(start / requiredBonusTokens) + 1) * requiredBonusTokens;
                float end = Mathf.Min(bonusBoundary, bonusTarget);
                AppendProgressStep(sequence, snapshot, start, end, true, end >= bonusBoundary);
                start = end;
            }
            sequence.OnComplete(() =>
            {
                m_ProgressTween = null;
                RenderProgress(snapshot, false);
                FocusCurrentTierAsync(snapshot.CurrentTier).Forget(Debug.LogException);
            });
        }

        private void AppendProgressStep(Sequence sequence, SeasonPassSnapshot snapshot, float start, float end,
            bool bonus, bool reachesMilestone)
        {
            float value = start;
            sequence.Append(DOTween.To(() => value, next =>
            {
                value = next;
                if (bonus) m_Module.DisplayedBonusProgress = next;
                else m_Module.DisplayedCharge = next;
                RenderProgress(snapshot, true);
            }, end, ProgressTweenDuration).SetEase(Ease.OutCubic)
                .OnStart(() => GameEntry.Sound?.PlayUISound(SoundId.SFX_Pass_Progress))
                .OnComplete(() =>
                {
                    if (reachesMilestone) GameEntry.Sound?.PlayUISound(SoundId.SFX_Pass_Unlock);
                }));
            // Keep a full bar visible before resetting to the following tier.
            sequence.AppendInterval(0.1f);
            sequence.AppendCallback(() =>
            {
                RenderProgress(snapshot, false);
                if (!bonus)
                    FocusCurrentTierAsync(SeasonPassTierProgress.Create(
                        Mathf.FloorToInt(m_Module.DisplayedCharge), snapshot.Tiers).TargetTier).Forget(Debug.LogException);
            });
        }

        private void RenderProgress(SeasonPassSnapshot snapshot, bool completedStep)
        {
            float charge = m_Module.DisplayedCharge;
            int before = 0;
            bool headerSet = false;
            for (int i = 0; i < snapshot.Tiers.Count; i++)
            {
                SeasonPassTierSnapshot tier = snapshot.Tiers[i];
                int required = Mathf.Max(0, tier.RequiredCharge);
                float local = Mathf.Clamp(charge - before, 0f, required);
                float fill = required > 0 ? local / required : 1f;
                bool isCurrent = !headerSet && (charge < before + required ||
                    (completedStep && required > 0 && charge == before + required) || i == snapshot.Tiers.Count - 1);
                if (i < m_Rows.Count)
                {
                    m_Rows[i].SetDisplayedProgress(fill);
                    m_Rows[i].SetCurrentHighlight(isCurrent && fill < 1f);
                }
                if (isCurrent)
                {
                    SetText(m_TierTMP, "{0}", tier.Tier);
                    SetText(m_Progress, "{0} / {1}", Mathf.FloorToInt(local), required);
                    ApplyProgress(fill);
                    headerSet = true;
                }
                before += required;
            }
            if (!headerSet)
            {
                SetText(m_TierTMP, "{0}", 0);
                SetText(m_Progress, "{0} / {1}", 0, 0);
                ApplyProgress(0f);
            }
            if (m_BonusBankView != null)
                m_BonusBankView.SetDisplayedProgress(m_Module.DisplayedBonusProgress, snapshot.BonusBankRequiredTokens, completedStep);
        }

        private void ApplyProgress(float fill)
        {
            if (m_ProgressFill == null) return;
            if (m_ProgressFill.type == Image.Type.Filled)
            {
                m_ProgressFill.fillAmount = fill;
                return;
            }

            RectTransform rect = m_ProgressFill.rectTransform;
            rect.anchorMax = new Vector2(fill, rect.anchorMax.y);
        }

        private void StopProgressAnimation()
        {
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            m_HasProgressTarget = false;
        }

        private void OnClaimFree(int tier)
        {
            ClaimAsync(tier, SeasonPassTrack.Free).Forget(Debug.LogException);
        }

        private void OnClaimPremium(int tier)
        {
            ClaimAsync(tier, SeasonPassTrack.Premium).Forget(Debug.LogException);
        }

        private async UniTask ClaimAsync(int tier, SeasonPassTrack track)
        {
            if (m_Module == null || m_ClaimPresentation.IsBusy) return;
            var module = m_Module;
            int version = m_ClaimPresentation.Version;
            int openVersion = m_OpenVersion;
            var definition = module.Config.GetTier(tier);
            var reward = track == SeasonPassTrack.Premium ? definition?.PremiumReward : definition?.FreeReward;
            var data = ActivityRewardClaimPresentation.Build(reward, nameof(SeasonPassMainPanel));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            data.ReplayAlreadyGranted = GameEntry.TestMode?.IsEnabled == true;
#endif
            bool inline = data.Items.Count == 1 && data.Items[0].IsProp;
            var row = tier > 0 && tier <= m_Rows.Count ? m_Rows[tier - 1] : null;
            if (inline)
            {
                var source = row?.GetSingleRewardView(track);
                data.PlayInlinePresentation = () => PlaySingleRewardFeedbackAsync(source);
            }
            RectTransform powerTarget = GameEntry.UI?.GetMainPanel()?.PowerCurrency?.rt_icon;
            foreach (var item in data.Items)
                if (item.Reward.Definition.Kind == RewardResourceKind.Life)
                    item.Target = powerTarget;

            bool presentationCompleted = false;
            data.OnCompleted = () => presentationCompleted = true;
            ActivityRewardReceipt receipt = await m_ClaimPresentation.ClaimAsync(data,
                () => track == SeasonPassTrack.Premium ? module.ClaimPremiumAsync(tier) : module.ClaimFreeAsync(tier),
                () => ReferenceEquals(m_Module, module) && (!inline || openVersion == m_OpenVersion));
            if (version != m_ClaimPresentation.Version || !ReferenceEquals(m_Module, module) ||
                (inline && openVersion != m_OpenVersion)) return;
            Refresh();
            if (presentationCompleted)
            {
                row?.PlayClaimedFeedback(track);
                if (!inline) GameEntry.Sound?.PlayUISound(SoundId.SFX_Pass_ClaimReward);
            }
            else if (receipt.Status != ActivityRewardStatus.Granted && receipt.Status != ActivityRewardStatus.AlreadyGranted)
            {
                Debug.LogWarning($"[SeasonPassMainPanel] Claim failed: {receipt.Reason}");
            }
        }

        private async UniTask PlaySingleRewardFeedbackAsync(RewardItemView source)
        {
            if (source == null || !source.isActiveAndEnabled) return;

            var sourceRect = (RectTransform)source.transform;
            var floating = Instantiate(source, transform, true);
            floating.name = "ClaimedRewardFloat";
            var rect = (RectTransform)floating.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.sizeDelta = sourceRect.rect.size;
            rect.position = sourceRect.position;
            rect.SetAsLastSibling();
            var group = floating.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false;
            group.blocksRaycasts = false;

            GameEntry.Sound?.PlayUISound(SoundId.SFX_Pass_ItemReward);
            m_InlineRewardTween = DOTween.Sequence().SetUpdate(true)
                .Append(rect.DOAnchorPosY(rect.anchoredPosition.y + 150f, .6f).SetEase(Ease.OutQuad))
                .Insert(.14f, group.DOFade(0f, .46f).SetEase(Ease.InQuad))
                .OnKill(() =>
                {
                    m_InlineRewardTween = null;
                    if (floating != null) Destroy(floating.gameObject);
                });
            await m_InlineRewardTween.ToUniTask();
        }

        private void OnClickRules()
        {
            if (m_Module != null) m_Module.OpenRulesAsync().Forget(Debug.LogException);
        }

        private void OnClickActivate()
        {
            if (m_Module != null) m_Module.OpenGoldPassPurchaseAsync().Forget(Debug.LogException);
        }

        private void OnClickPremiumLane()
        {
            if (m_Module != null) m_Module.OpenGoldPassPurchaseAsync().Forget(Debug.LogException);
        }

        private void ApplyConfiguredFont()
        {
            if (m_TextFont == null) return;
            foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true)) text.font = m_TextFont;
        }

        private void ReportMissingBindingsOnce()
        {
            if (m_ReportedMissingBindings) return;
            var missing = new List<string>();
            if (m_Title == null) missing.Add(nameof(m_Title));
            if (m_Countdown == null) missing.Add(nameof(m_Countdown));
            if (m_Progress == null) missing.Add(nameof(m_Progress));
            if (m_ProgressFill == null) missing.Add(nameof(m_ProgressFill));
            if (m_ActivateButton == null) missing.Add(nameof(m_ActivateButton));
            if (m_RulesButton == null) missing.Add(nameof(m_RulesButton));
            if (m_CloseButton == null) missing.Add(nameof(m_CloseButton));
            if (m_TierContent == null) missing.Add(nameof(m_TierContent));
            if (m_TierRowTemplate == null) missing.Add(nameof(m_TierRowTemplate));
            if (m_BonusBankRowRoot == null) missing.Add(nameof(m_BonusBankRowRoot));
            else if (m_BonusBankView == null) missing.Add(nameof(SeasonPassBonusBankView));
            if (missing.Count == 0) return;
            m_ReportedMissingBindings = true;
            Debug.LogWarning($"[SeasonPassMainPanel] Bind these fields on the designer-owned Prefab: {string.Join(", ", missing)}.");
        }

        private static SeasonPassActivityModule ExtractModule(object userData)
        {
            return (userData as ActivityPageUserData)?.Request.Arguments as SeasonPassActivityModule;
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null) text.SetText(value);
        }

        private static void SetText(TMP_Text text, string format,  int arg0)
        {
            if (text != null) text.SetText(format, arg0);
        }


        private static void SetText(TMP_Text text, string format, float arg0, float arg1, float arg2)
        {
            if (text != null) text.SetText(format, arg0, arg1, arg2);
        }

        private static void SetText(TMP_Text text, string format, float arg0, float arg1)
        {
            if (text != null) text.SetText(format, arg0, arg1);
        }

        private static void SetActive(Button button, bool active)
        {
            if (button != null) button.gameObject.SetActive(active);
        }
    }
}
