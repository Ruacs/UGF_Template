#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using UnityEngine;
using UnityEngine.UI;
using UnityGameFramework.Runtime;

namespace Lokas
{
    /// <summary>Owns test-mode availability, entry points and module lifetime.</summary>
    public class TestModeComponent : GameFrameworkComponent
    {
        [Header("Input")]
        [SerializeField] private KeyCode m_ToggleKey = KeyCode.F12;

        [Header("Floating Entry")]
        [Tooltip("关闭后隐藏整个按钮及点击热区；F12 仍可使用。")]
        [SerializeField] private bool m_ShowFloatingButton = true;
        [Tooltip("录屏时勾选：入口完全透明，但原位置仍可点击；不影响 F12。")]
        [SerializeField] private bool m_HideFloatingButtonIcon;
        [SerializeField] private Button m_FloatingButton;
        [SerializeField, HideInInspector] private CanvasGroup m_FloatingButtonCanvasGroup;

        [Header("Window")]
        [SerializeField] private TestModeWindow m_Window;

        private bool m_IsEnabled;
        private bool m_PresentationDirty;
        private TestModeModuleRegistry m_Modules;

        public bool IsEnabled { get => m_IsEnabled; set => SetEnabled(value); }
        public bool IsWindowVisible => IsEnabled && isActiveAndEnabled && m_Window != null && m_Window.IsVisible;
        internal bool SimulateIapSuccess { get; set; }
        public bool ShowFloatingButton
        {
            get => m_ShowFloatingButton;
            set { m_ShowFloatingButton = value; RefreshVisibility(); }
        }
        public bool HideFloatingButtonIcon
        {
            get => m_HideFloatingButtonIcon;
            set { m_HideFloatingButtonIcon = value; RefreshVisibility(); }
        }

        public TestModeModuleRegistry Modules
        {
            get
            {
                if (m_Modules == null)
                {
                    m_Modules = new TestModeModuleRegistry(SimulateRankReward);
                    m_Modules.Register(new AdsTestModeModule());
                    m_Modules.Register(new RuntimeTestModeModule());
                    m_Modules.Register(new CheatTestModeModule());
                }
                return m_Modules;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            if (m_FloatingButtonCanvasGroup == null && m_FloatingButton != null)
                m_FloatingButtonCanvasGroup = m_FloatingButton.GetComponent<CanvasGroup>();
            if (m_Window != null) m_Window.BindModules(Modules);
        }

        private void OnEnable()
        {
            if (m_FloatingButton != null) m_FloatingButton.onClick.AddListener(ToggleVisible);
            if (m_Window != null) m_Window.CloseRequested += Hide;
            RefreshVisibility();
        }

        private void OnDisable()
        {
            if (m_FloatingButton != null) m_FloatingButton.onClick.RemoveListener(ToggleVisible);
            if (m_Window != null) m_Window.CloseRequested -= Hide;
            Hide();
            if (m_FloatingButton != null) m_FloatingButton.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (m_Window != null) m_Window.BindModules(null);
            m_Modules?.Dispose();
            m_Modules = null;
        }

        private void OnValidate() => m_PresentationDirty = true;

        private void Update()
        {
            if (m_PresentationDirty) RefreshVisibility();
            if (IsEnabled && m_ToggleKey != KeyCode.None && Input.GetKeyDown(m_ToggleKey))
                ToggleVisible();
        }

        public bool RegisterModule(ITestModeModule module) => Modules.Register(module);
        public bool UnregisterModule(ITestModeModule module) => m_Modules != null && m_Modules.Unregister(module);

        public void SetEnabled(bool enabled)
        {
            m_IsEnabled = enabled;
            if (!enabled) SimulateIapSuccess = false;
            RefreshVisibility();
        }

        public void RefreshVisibility()
        {
            m_PresentationDirty = false;
            bool available = IsEnabled && isActiveAndEnabled;
            if (m_FloatingButtonCanvasGroup != null)
            {
                // CanvasGroup keeps Button colour transitions from revealing the icon during recording.
                m_FloatingButtonCanvasGroup.alpha = m_HideFloatingButtonIcon ? 0f : 1f;
                m_FloatingButtonCanvasGroup.interactable = true;
                m_FloatingButtonCanvasGroup.blocksRaycasts = true;
            }
            if (m_FloatingButton != null)
                m_FloatingButton.gameObject.SetActive(available && m_ShowFloatingButton);
            if (!available) Hide();
        }

        public void Show()
        {
            if (!IsEnabled || !isActiveAndEnabled || m_Window == null) return;
            m_Window.SetVisible(true);
        }

        public void Hide()
        {
            if (m_Window != null) m_Window.SetVisible(false);
        }

        public void ToggleVisible()
        {
            if (IsWindowVisible) Hide();
            else Show();
        }

        public void SimulateRankReward(int rank)
        {
            if (GameEntry.Rank == null)
            {
                return;
            }

            int clampedRank = Mathf.Clamp(rank, 1, RankComponent.MaxRankRewardRank);
            GameEntry.Rank.DEV_ForceRankReward(clampedRank);

            if (GameEntry.UI == null || !GameEntry.UI.HasUIForm(UIFormId.MainUIPanel))
            {
                return;
            }

            MainUIPanel mainUI = GameEntry.UI.GetUIForm(UIFormId.MainUIPanel) as MainUIPanel;
            mainUI?.TryOpenRankReward().Forget();
        }

    }
}
#endif
