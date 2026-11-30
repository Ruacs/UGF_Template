using System;
using System.Globalization;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.SeasonPass.UI
{
    /// <summary>显示完成全部常规通行证档位后的 Gold Pass Bonus Bank 进度。</summary>
    public sealed class SeasonPassBonusBankView : MonoBehaviour
    {
        private const float ProgressTweenDuration = 0.35f;

        [SerializeField] private GameObject m_LockedMask;
        [SerializeField] private GameObject m_RewardContentRoot;
        [SerializeField] private Image m_TokenImg;
        [SerializeField] private TMP_Text m_TierText;
        [SerializeField] private TMP_Text m_ProgressText;
        [SerializeField] private Image m_ProgressFill;
        [SerializeField] private CanvasGroup m_CoinAmountGroup;
        [SerializeField] private TMP_Text m_BankCoinsText;
        [SerializeField] private Button m_BonusBankButton;

        private Action m_OnGoldPassPurchase;
        private bool m_GoldPassActivated;
        private bool m_BonusBankButtonListenerBound;
        private Tween m_ProgressTween;
        private float m_ProgressTarget;
        private bool m_HasProgressTarget;

        private void OnEnable()
        {
            if (m_BonusBankButton == null || m_BonusBankButtonListenerBound) return;
            m_BonusBankButton.onClick.AddListener(OpenGoldPassPurchase);
            m_BonusBankButtonListenerBound = true;
        }

        private void OnDisable()
        {
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            m_HasProgressTarget = false;
        }

        private void OnDestroy()
        {
            if (m_BonusBankButtonListenerBound && m_BonusBankButton != null)
                m_BonusBankButton.onClick.RemoveListener(OpenGoldPassPurchase);
            m_BonusBankButtonListenerBound = false;
            m_OnGoldPassPurchase = null;
        }

        public void Bind(bool visible, int tier, int currentProgress, int requiredProgress, bool goldPassActivated,
            Action onGoldPassPurchase)
        {
            m_GoldPassActivated = goldPassActivated;
            m_OnGoldPassPurchase = onGoldPassPurchase;
            gameObject.SetActive(visible);
            if (!visible) return;

            int target = Mathf.Max(1, requiredProgress);
            int current = Mathf.Clamp(currentProgress, 0, target);
            int currentTier = Mathf.Max(0, tier);
            if (m_ProgressText != null) m_ProgressText.SetText("{0}/{1}", current, target);
            SetProgress(current / (float)target);
            if (m_LockedMask != null) m_LockedMask.SetActive(!goldPassActivated);
            if (m_RewardContentRoot != null) m_RewardContentRoot.SetActive(goldPassActivated);
            if (m_CoinAmountGroup != null) m_CoinAmountGroup.alpha = goldPassActivated ? 1f : 0f;

            if (m_TierText != null) m_TierText.SetText("{0}", currentTier);
            UpdateCoinsText(currentTier);
        }

        private void OpenGoldPassPurchase()
        {
            if (m_GoldPassActivated) return;
            UIExtension.PlayClickVibration();
            GameEntry.Sound?.PlayUISound(SoundId.SFX_UI_Click);
            m_OnGoldPassPurchase?.Invoke();
        }

        internal void SetDisplayedProgress(float totalProgress, int required, bool completedStep)
        {
            int tier = Mathf.FloorToInt(totalProgress / required);
            float current = totalProgress - tier * required;
            if (completedStep && totalProgress > 0f && Mathf.Approximately(current, 0f))
            {
                tier--;
                current = required;
            }
            m_ProgressTween?.Kill();
            m_ProgressTween = null;
            m_ProgressTarget = current / required;
            m_HasProgressTarget = true;
            if (m_ProgressFill != null) m_ProgressFill.fillAmount = m_ProgressTarget;
            if (m_ProgressText != null) m_ProgressText.SetText("{0}/{1}", Mathf.FloorToInt(current), required);
            if (m_TierText != null) m_TierText.SetText("{0}", tier);
            UpdateCoinsText(tier);
        }

        private void UpdateCoinsText(int tier)
        {
            if (m_BankCoinsText == null) return;
            long amount = (long)tier * SeasonPassSnapshot.CoinsPerBonusBankTier;
            m_BankCoinsText.text = "x" + amount.ToString("N0", CultureInfo.InvariantCulture);
        }

        private void SetProgress(float target)
        {
            if (m_ProgressFill == null) return;
            target = Mathf.Clamp01(target);

            if (!m_HasProgressTarget)
            {
                m_ProgressFill.fillAmount = target;
                m_ProgressTarget = target;
                m_HasProgressTarget = true;
                return;
            }

            if (Mathf.Approximately(m_ProgressTarget, target)) return;
            m_ProgressTween?.Kill();
            m_ProgressTarget = target;
            m_ProgressTween = DOTween.To(() => m_ProgressFill.fillAmount,
                    value => m_ProgressFill.fillAmount = value, target, ProgressTweenDuration)
                .SetEase(Ease.OutCubic)
                .SetTarget(this);
        }
    }
}
