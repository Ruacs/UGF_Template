using System;
using Cysharp.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Race.UI
{
    /// <summary>报名页只绑定文档化的 Prefab 节点；标题、按钮和说明文案由 Prefab 数据维护。</summary>
    public sealed class RaceStartUIPanel : UGuiForm
    {
        private RaceActivityModule m_Module;
        [SerializeField] private RewardChestView[] m_RewardChests;
        [SerializeField] private Button m_StartButton;
        [SerializeField] private Button m_CloseButton;
        [SerializeField] private CountdownView m_Countdown;
        private bool m_IsStarting;
        private float m_NextRefreshAt;
        private int m_OpenVersion;
        private int m_BoundEventId;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);
            if (m_StartButton != null) m_StartButton.AddSafeClickWithSound(OnClickStart);
            if (m_CloseButton != null) m_CloseButton.AddSafeClickWithSound(() => Close(), SoundId.SFX_UI_Close);
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            m_OpenVersion++;
            var arguments = ActivityStartPageArguments.FromUserData(userData);
            m_Module = arguments?.Module as RaceActivityModule ?? ExtractModule(userData);
            if (m_Module != null) m_Module.StateChanged += Refresh;
            BindRewards();
            Refresh();
            arguments?.ConfirmShownAsync(this).Forget(Debug.LogException);
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            if (m_RewardChests != null)
                foreach (RewardChestView chest in m_RewardChests)
                    if (chest != null) chest.RefreshLocalization();
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            m_OpenVersion++;
            if (m_Module != null) m_Module.StateChanged -= Refresh;
            m_Module = null;
            m_Countdown?.Clear();
            m_IsStarting = false;
            if (m_RewardChests != null)
                foreach (RewardChestView chest in m_RewardChests)
                    if (chest != null) chest.HidePreview();
            base.OnClose(isShutdown, userData);
        }

        private void Update()
        {
            if (m_Module == null || Time.unscaledTime < m_NextRefreshAt) return;
            m_NextRefreshAt = Time.unscaledTime + 1f;
            if (!m_Module.IsOpen) { if (Available) Close(); return; }
            Refresh();
        }

        private void BindRewards()
        {
            if (m_RewardChests == null) return;
            m_BoundEventId = m_Module?.CurrentEventId ?? 0;
            var rewards = m_Module?.CurrentRankRewards;
            for (int index = 0; index < m_RewardChests.Length; index++)
            {
                RewardChestView chest = m_RewardChests[index];
                if (chest == null) continue;
                RewardDataSO bundle = rewards != null && index < rewards.Count ? rewards[index]?.Reward : null;
                chest.HidePreview();
                chest.gameObject.SetActive(bundle != null && bundle.Entries.Count > 0);
                if (bundle != null) chest.Bind(bundle.DisplayIcon, bundle.Entries);
            }
        }

        private void Refresh()
        {
            var snapshot = m_Module?.GetSnapshot();
            if (m_Countdown != null)
            {
                if (m_Module != null)
                    m_Countdown.SetEndTime(m_Module.Config.GetPeriod(DateTimeOffset.UtcNow).EndUtc);
                else m_Countdown.Clear();
            }
            if (m_Module != null && m_BoundEventId != m_Module.CurrentEventId) BindRewards();
            if (m_StartButton != null)
                m_StartButton.interactable = snapshot != null && !m_IsStarting && snapshot.CanJoin;
        }

        private void OnClickStart() => StartAsync().Forget(Debug.LogException);

        private async UniTask StartAsync()
        {
            if (m_IsStarting || m_Module == null || !m_Module.GetSnapshot().CanJoin) return;
            RaceActivityModule module = m_Module;
            var home = GameEntry.UI.GetUIForm(UIFormId.MainUIPanel) as MainUIPanel;
            if (home == null || !home.Available || home.PowerCurrency == null || home.PowerCurrency.rt_icon == null)
                throw new InvalidOperationException("Race start requires the home page and its power currency view.");
            int version = m_OpenVersion;
            m_IsStarting = true;
            Refresh();
            using IDisposable displayHold = home.PowerCurrency.HoldDisplay();
            try
            {
                if (await module.StartRaceAsync())
                {
                    if (version != m_OpenVersion || !ReferenceEquals(m_Module, module) || !home.Available) return;
                    Close(false);
                    await home.PresentRaceStartRewardAsync(module, displayHold);
                }
            }
            finally
            {
                if (version == m_OpenVersion && ReferenceEquals(m_Module, module))
                {
                    m_IsStarting = false;
                    Refresh();
                }
            }
        }

        private static RaceActivityModule ExtractModule(object userData) =>
            (userData as ActivityPageUserData)?.Request.Arguments as RaceActivityModule;
    }
}
