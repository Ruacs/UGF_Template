using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    /// <summary>通行证奖励行：按 Prefab 的里程碑、免费和高级轨道分别刷新显示。</summary>
    [DisallowMultipleComponent]
    public sealed class SeasonPassTierRowView : MonoBehaviour
    {
        private const float ProgressTweenDuration = 0.35f;

        [Header("Milestone Lane")]
        [SerializeField] private TMP_Text m_TierText;
        [SerializeField] private TMP_Text m_RequiredChargeText;
        [Tooltip("奖励列表的总充能时间线（0 到 1），独立于主页顶部的当前 Tier 局部进度。")]
        [SerializeField] private Image m_ProgressFill;
        [SerializeField] private Image m_MilestoneBadge;
        [SerializeField] private Sprite m_IncompleteBadge;
        [SerializeField] private Sprite m_CompletedBadge;
        [SerializeField] private GameObject m_CurrentHighlight;

        [Header("Reward Lanes")]
        [SerializeField] private RewardLaneBindings m_FreeLane = new RewardLaneBindings();
        [SerializeField] private RewardLaneBindings m_PremiumLane = new RewardLaneBindings();

        private int m_Tier;
        private Action<int> m_OnClaimFree;
        private Action<int> m_OnClaimPremium;
        private Action m_OnPremiumLaneClick;
        private bool m_FreeClaimListenerBound;
        private bool m_FreeLaneListenerBound;
        private bool m_PremiumClaimListenerBound;
        private bool m_PremiumLaneListenerBound;
        private bool m_CanClaimFree;
        private bool m_CanClaimPremium;
        private bool m_PremiumActivated;
        private Tween m_ProgressTween;
        private float m_ProgressTarget;
        private bool m_HasProgressTarget;

        private enum RewardState
        {
            Empty,
            Locked,
            Unavailable,
            Claimable,
            Claimed
        }

        /// <summary>两条奖励轨道共用相同的绑定和显示规则，奖励内容由 Prefab 提供。</summary>
        [Serializable]
        private sealed class RewardLaneBindings
        {
            [SerializeField] private Transform m_RewardContentRoot;
            [SerializeField] private RewardSlotView m_RewardSlot;
            [Tooltip("可选的文本奖励展示；使用图标布局时可留空。")]
            [SerializeField] private TMP_Text m_RewardsText;
            [SerializeField] private Button m_RewardButton;
            [SerializeField] private Button m_ClaimButton;
            [SerializeField] private TMP_Text m_ClaimButtonText;
            [SerializeField] private GameObject m_ClaimGlow;
            [SerializeField] private GameObject m_LockedMask;
            [SerializeField] private GameObject m_ClaimedMask;
            [SerializeField] private RectTransform m_ClaimedMark;
            private IReadOnlyList<RewardEntry> m_Rewards;
            private Tween m_ClaimGlowTween;
            private Tween m_ClaimedFeedbackTween;

            public Button RewardButton => m_RewardButton;
            public Button ClaimButton => m_ClaimButton;
            public RewardItemView SingleRewardView => m_RewardSlot != null ? m_RewardSlot.SingleItemView : null;

            public void Refresh(SeasonPassRewardDefinition bundle, IReadOnlyList<RewardEntry> rewards, RewardState state,
                bool showLockedMask, bool allowRewardCardClick)
            {
                m_Rewards = rewards;
                bool hasRewards = state != RewardState.Empty;
                bool claimed = state == RewardState.Claimed;
                bool canClaim = state == RewardState.Claimable;

                if (m_ClaimButtonText != null && GameEntry.Localization != null)
                    m_ClaimButtonText.text = GameEntry.Localization.GetString(LocalizationKeys.Btn_Claim);
                SetText(m_RewardsText, Describe(rewards));
                if (m_RewardSlot != null) m_RewardSlot.Bind(bundle);
                if (m_RewardContentRoot != null) m_RewardContentRoot.gameObject.SetActive(hasRewards);
                // 宝箱由奖励槽绑定并处理预览。高级卡片的背景点击用于打开购买页。
                if (m_RewardButton != null) m_RewardButton.interactable = allowRewardCardClick;
                if (m_ClaimButton != null)
                {
                    m_ClaimButton.interactable = canClaim;
                    m_ClaimButton.gameObject.SetActive(canClaim);
                }

                SetActive(m_ClaimGlow, canClaim);
                RefreshClaimGlow();
                if (!claimed) StopClaimedFeedback();
                SetActive(m_ClaimedMask, claimed);
                SetActive(m_LockedMask, showLockedMask && hasRewards);
            }

            public void RefreshLocalization()
            {
                if (m_ClaimButtonText != null && GameEntry.Localization != null)
                    m_ClaimButtonText.text = GameEntry.Localization.GetString(LocalizationKeys.Btn_Claim);
                SetText(m_RewardsText, Describe(m_Rewards));
                if (m_RewardSlot != null) m_RewardSlot.RefreshLocalization();
            }

            public void RefreshClaimGlow()
            {
                if (m_ClaimGlow == null || !m_ClaimGlow.activeInHierarchy)
                {
                    StopClaimGlow();
                    return;
                }
                if (m_ClaimGlowTween != null) return;

                m_ClaimGlowTween = m_ClaimGlow.transform
                    .DOLocalRotate(new Vector3(0f, 0f, -360f), 8f, RotateMode.FastBeyond360)
                    .SetRelative().SetEase(Ease.Linear).SetLoops(-1).SetUpdate(true);
            }

            public void StopClaimGlow()
            {
                m_ClaimGlowTween?.Kill();
                m_ClaimGlowTween = null;
            }

            public void PlayClaimedFeedback()
            {
                StopClaimedFeedback();
                if (m_ClaimedMark == null || !m_ClaimedMark.gameObject.activeInHierarchy) return;

                Vector3 restScale = m_ClaimedMark.localScale;
                m_ClaimedFeedbackTween = m_ClaimedMark.DOPunchScale(restScale * .28f, .34f, 3, .4f)
                    .SetUpdate(true)
                    .OnKill(() =>
                    {
                        if (m_ClaimedMark != null) m_ClaimedMark.localScale = restScale;
                        m_ClaimedFeedbackTween = null;
                    });
            }

            public void StopClaimedFeedback() => m_ClaimedFeedbackTween?.Kill();
        }

        private void OnEnable()
        {
            EnsureClaimListener();
            m_FreeLane.RefreshClaimGlow();
            m_PremiumLane.RefreshClaimGlow();
        }

        private void OnDisable()
        {
            m_FreeLane.StopClaimGlow();
            m_PremiumLane.StopClaimGlow();
            m_FreeLane.StopClaimedFeedback();
            m_PremiumLane.StopClaimedFeedback();
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            m_HasProgressTarget = false;
        }

        private void OnDestroy()
        {
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            if (m_FreeClaimListenerBound && m_FreeLane.ClaimButton != null)
                m_FreeLane.ClaimButton.onClick.RemoveListener(ClaimFree);
            if (m_FreeLaneListenerBound && m_FreeLane.RewardButton != null)
                m_FreeLane.RewardButton.onClick.RemoveListener(OnRewardCardClicked);
            if (m_PremiumClaimListenerBound && m_PremiumLane.ClaimButton != null)
                m_PremiumLane.ClaimButton.onClick.RemoveListener(ClaimPremium);
            if (m_PremiumLaneListenerBound && m_PremiumLane.RewardButton != null)
                m_PremiumLane.RewardButton.onClick.RemoveListener(OpenGoldPassPurchase);
            m_OnClaimFree = null;
            m_OnClaimPremium = null;
            m_OnPremiumLaneClick = null;
        }

        /// <param name="tierProgressFill">本档位的局部进度；已完成为 1，未到达为 0。</param>
        public void Bind(SeasonPassTierSnapshot tier, int passCharge, float tierProgressFill, Action<int> onClaim)
        {
            Bind(tier, passCharge, tierProgressFill, onClaim, null, null, false);
        }

        public void Bind(SeasonPassTierSnapshot tier, int passCharge, float tierProgressFill, Action<int> onClaimFree,
            Action<int> onClaimPremium, Action onPremiumLaneClick, bool premiumActivated = false)
        {
            if (tier == null) throw new ArgumentNullException(nameof(tier));

            EnsureClaimListener();
            m_Tier = tier.Tier;
            m_OnClaimFree = onClaimFree;
            m_OnClaimPremium = onClaimPremium;
            m_OnPremiumLaneClick = onPremiumLaneClick;
            m_PremiumActivated = premiumActivated;

            // RequiredCharge is local to this tier; the local fill tells whether it is reached.
            bool unlocked = tierProgressFill >= 1f;
            RefreshMilestone(tier, tierProgressFill);

            RewardState freeState = GetRewardState(tier.FreeRewards, tier.FreeClaimed, unlocked, tier.CanClaimFree);
            m_CanClaimFree = freeState == RewardState.Claimable && onClaimFree != null;
            m_FreeLane.Refresh(tier.FreeReward, tier.FreeRewards, freeState,
                showLockedMask: false, allowRewardCardClick: freeState != RewardState.Empty);

            RewardState premiumState = GetRewardState(tier.PremiumRewards, tier.PremiumClaimed, unlocked, tier.CanClaimPremium);
            m_CanClaimPremium = premiumState == RewardState.Claimable && onClaimPremium != null;
            m_PremiumLane.Refresh(tier.PremiumReward, tier.PremiumRewards, premiumState,
                showLockedMask: !premiumActivated, allowRewardCardClick: !premiumActivated);
        }

        public void RefreshRewardLocalization()
        {
            m_FreeLane.RefreshLocalization();
            m_PremiumLane.RefreshLocalization();
        }

        internal void PlayClaimedFeedback(SeasonPassTrack track)
        {
            (track == SeasonPassTrack.Premium ? m_PremiumLane : m_FreeLane).PlayClaimedFeedback();
        }

        internal RewardItemView GetSingleRewardView(SeasonPassTrack track) =>
            (track == SeasonPassTrack.Premium ? m_PremiumLane : m_FreeLane).SingleRewardView;

        public void ApplyFont(TMP_FontAsset font)
        {
            if (font == null) return;
            foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true)) text.font = font;
        }

        private void EnsureClaimListener()
        {
            if (!m_FreeClaimListenerBound && m_FreeLane.ClaimButton != null)
            {
                m_FreeLane.ClaimButton.onClick.AddListener(ClaimFree);
                m_FreeClaimListenerBound = true;
            }
            if (!m_FreeLaneListenerBound && m_FreeLane.RewardButton != null)
            {
                m_FreeLane.RewardButton.onClick.AddListener(OnRewardCardClicked);
                m_FreeLaneListenerBound = true;
            }
            if (!m_PremiumClaimListenerBound && m_PremiumLane.ClaimButton != null)
            {
                m_PremiumLane.ClaimButton.onClick.AddListener(ClaimPremium);
                m_PremiumClaimListenerBound = true;
            }
            if (!m_PremiumLaneListenerBound && m_PremiumLane.RewardButton != null)
            {
                m_PremiumLane.RewardButton.onClick.AddListener(OpenGoldPassPurchase);
                m_PremiumLaneListenerBound = true;
            }
        }

        private void ClaimFree()
        {
            if (!m_CanClaimFree) return;
            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.SFX_UI_Click);
            m_OnClaimFree?.Invoke(m_Tier);
        }

        private void OnRewardCardClicked()
        {
            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.SFX_UI_Click);
        }

        private void ClaimPremium()
        {
            if (!m_CanClaimPremium) return;
            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.SFX_UI_Click);
            m_OnClaimPremium?.Invoke(m_Tier);
        }

        private void OpenGoldPassPurchase()
        {

            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.SFX_UI_Click);
            if (m_PremiumActivated) return;
            m_OnPremiumLaneClick?.Invoke();
        }

        private void RefreshMilestone(SeasonPassTierSnapshot tier, float tierProgressFill)
        {
            SetText(m_TierText, tier.Tier.ToString());
            SetText(m_RequiredChargeText, tier.RequiredCharge.ToString());
            SetProgress(Mathf.Clamp01(tierProgressFill));
        }

        internal void SetDisplayedProgress(float fill)
        {
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            m_ProgressTarget = Mathf.Clamp01(fill);
            m_HasProgressTarget = true;
            ApplyDisplayedFill(m_ProgressTarget);
        }

        internal void SetCurrentHighlight(bool isCurrent) => SetActive(m_CurrentHighlight, isCurrent);

        private void ApplyDisplayedFill(float fill)
        {
            if (m_ProgressFill != null) m_ProgressFill.fillAmount = fill;
            if (m_MilestoneBadge != null)
                m_MilestoneBadge.sprite = fill >= 1f ? m_CompletedBadge : m_IncompleteBadge;
        }

        private void SetProgress(float target)
        {
            if (m_ProgressFill == null) return;

            if (!Application.isPlaying || !m_HasProgressTarget)
            {
                ApplyDisplayedFill(target);
                m_ProgressTarget = target;
                m_HasProgressTarget = true;
                return;
            }

            if (Mathf.Approximately(m_ProgressTarget, target)) return;
            m_ProgressTween?.Kill();
            m_ProgressTarget = target;
            m_ProgressTween = DOTween.To(() => m_ProgressFill.fillAmount,
                    ApplyDisplayedFill, target, ProgressTweenDuration)
                .SetEase(Ease.OutCubic)
                .SetTarget(this);
        }

        private static RewardState GetRewardState(IReadOnlyList<RewardEntry> rewards,
            bool claimed, bool unlocked, bool canClaim)
        {
            if (rewards == null || rewards.Count == 0) return RewardState.Empty;
            if (claimed) return RewardState.Claimed;
            if (!unlocked) return RewardState.Locked;
            return canClaim ? RewardState.Claimable : RewardState.Unavailable;
        }

        private static string Describe(IReadOnlyList<RewardEntry> rewards)
        {
            if (rewards == null || rewards.Count == 0) return "—";
            var values = new string[rewards.Count];
            for (int i = 0; i < rewards.Count; i++) values[i] = RewardPresentation.FormatValue(rewards[i]);
            return string.Join("\n", values);
        }

        private static void SetText(TMP_Text text, string value)
        {
            if (text != null) text.text = value;
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null) target.SetActive(active);
        }
    }
}
