using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>显示宝箱图标与奖励预览，奖励领取由业务模块处理。</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Button))]
    public sealed class RewardChestView : MonoBehaviour
    {
        [Header("View")]
        [SerializeField] private Button m_Button;
        [SerializeField] private Image m_ChestIcon;
        [SerializeField] private RewardTooltipView m_Tooltip;
        [Tooltip("启用宝箱或绑定奖励时自动显示预览；关闭方式由 Tooltip 配置。")]
        [SerializeField] private bool m_ShowPreviewAutomatically;

        private IReadOnlyList<RewardItemViewData> m_Presentation;
        private IReadOnlyList<RewardEntry> m_Rewards;
        private bool m_AutomaticPreviewPending;

        private void Awake()
        {
            ResolveBindings();
        }

        private void OnEnable()
        {
            ResolveBindings();
            BindButton();
            RefreshInteractable();
            // Child tooltip OnEnable can run after the chest's OnEnable.
            m_AutomaticPreviewPending = m_ShowPreviewAutomatically;
        }

        private void LateUpdate()
        {
            if (!m_AutomaticPreviewPending) return;
            m_AutomaticPreviewPending = false;
            ShowAutomaticPreview();
        }

        private void OnDisable()
        {
            m_AutomaticPreviewPending = false;
            if (m_Button != null)
                m_Button.onClick.RemoveListener(OnClick);

            HidePreview();
        }

        public void Bind(Sprite chestIcon, IReadOnlyList<RewardEntry> rewards)
        {
            BindPresentation(chestIcon, RewardPresentation.Build(rewards));
            m_Rewards = rewards == null ? null : new List<RewardEntry>(rewards);
        }

        public void SetIcon(Sprite chestIcon)
        {
            ResolveBindings();
            if (m_ChestIcon == null)
                return;

            m_ChestIcon.sprite = chestIcon;
            m_ChestIcon.enabled = chestIcon != null;
        }

        public void SetRewards(IReadOnlyList<RewardEntry> rewards)
        {
            ResolveBindings();
            m_Presentation = RewardPresentation.Build(rewards);
            m_Rewards = rewards == null ? null : new List<RewardEntry>(rewards);
            HidePreview();
            if (isActiveAndEnabled)
                BindButton();
            RefreshInteractable();
            ShowAutomaticPreview();
        }

        public void BindPresentation(Sprite chestIcon, IReadOnlyList<RewardItemViewData> rewards)
        {
            ResolveBindings();
            HidePreview();
            SetIcon(chestIcon);
            m_Rewards = null;
            m_Presentation = rewards == null ? new List<RewardItemViewData>() : new List<RewardItemViewData>(rewards);
            if (isActiveAndEnabled) BindButton();
            RefreshInteractable();
            ShowAutomaticPreview();
        }

        public void RefreshLocalization()
        {
            if (m_Rewards != null) RefreshPresentation(RewardPresentation.Build(m_Rewards));
        }

        // Refresh text without closing the preview or restarting its scale animation.
        internal void RefreshPresentation(IReadOnlyList<RewardItemViewData> rewards)
        {
            m_Presentation = rewards;
            if (m_Tooltip != null) m_Tooltip.RefreshPresentation(rewards);
        }

        public void ShowPreview()
        {
            if (!isActiveAndEnabled || m_Button == null || !m_Button.IsInteractable() ||
                m_Tooltip == null || !HasRewards())
                return;

            if (m_ShowPreviewAutomatically)
                m_Tooltip.ShowPersistentPresentation(m_Presentation);
            else
                m_Tooltip.ShowPresentation(m_Presentation, (RectTransform)transform);
        }

        /// <summary>在绑定奖励前启用自动预览；点击不会提前关闭，0 秒表示持续显示。</summary>
        public void EnableAutomaticPreview(float autoHideDelay)
        {
            ResolveBindings();
            m_ShowPreviewAutomatically = true;
            if (m_Tooltip != null) m_Tooltip.ConfigureDismissal(false, autoHideDelay);
        }

        public void HidePreview()
        {
            m_AutomaticPreviewPending = false;
            if (m_Tooltip != null)
                m_Tooltip.HideImmediate();
        }

        private void ShowAutomaticPreview()
        {
            // Keep previews attached to their scroll rows, without popup sound or screen-edge fitting.
            if (m_ShowPreviewAutomatically && isActiveAndEnabled && m_Tooltip != null && HasRewards())
            {
                m_AutomaticPreviewPending = false;
                m_Tooltip.ShowPersistentPresentation(m_Presentation);
            }
        }

        private void OnClick()
        {
            if (!isActiveAndEnabled || m_Button == null || !m_Button.IsInteractable() || m_Tooltip == null)
                return;

            UIExtension.PlayClickVibration();
            if (m_Tooltip.IsVisible)
            {
                if (m_Tooltip.CanDismissByInput) m_Tooltip.Hide();
            }
            else
                ShowPreview();
        }

        private void BindButton()
        {
            ResolveBindings();
            if (m_Button == null)
                return;

            m_Button.onClick.RemoveListener(OnClick);
            m_Button.onClick.AddListener(OnClick);
        }

        private void RefreshInteractable()
        {
            if (m_Button != null)
                m_Button.interactable = m_Tooltip != null && HasRewards();
        }

        private bool HasRewards()
        {
            return m_Presentation != null && m_Presentation.Count > 0;
        }

        private void ResolveBindings()
        {
            if (m_Button == null)
                m_Button = GetComponent<Button>();
            if (m_ChestIcon == null)
            {
                Transform icon = transform.Find("Root/Icon_Chest");
                if (icon == null)
                    icon = transform.Find("Chest_Close");
                m_ChestIcon = icon != null ? icon.GetComponent<Image>() : null;
            }
            if (m_Tooltip == null)
                m_Tooltip = GetComponentInChildren<RewardTooltipView>(true);
        }

#if UNITY_EDITOR
        private void Reset()
        {
            ResolveBindings();
        }
#endif
    }
}
