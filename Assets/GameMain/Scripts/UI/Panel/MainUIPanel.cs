using Ads;
using DG.Tweening;
using GameFramework;
using System;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityGameFramework.Runtime;
using Lokas.Activities.Collector;
using Lokas.Activities.Race;
using Lokas.Activities.Collector.UI;

using Cysharp.Threading.Tasks;
namespace Lokas
{
    public partial class MainUIPanel : UGuiForm
    {
        [SerializeField] private RectTransform m_SettingRect;
        [SerializeField] private Button m_ProfileBtn;
        [SerializeField] private Button m_RankingBtn;
        [SerializeField] private UI_AvatarBox m_avatarBox;
        [SerializeField] private TMP_Text m_playerName;

        [SerializeField] private Button m_TaskBtn;
        [SerializeField] private UIGraphicColorGroup m_rankingBtnGraphicGroup;
        [SerializeField] private UIGraphicColorGroup m_dailyBtnGraphicGroup;
        [SerializeField] private UIGraphicColorGroup m_shopBtnGraphicGroup;


        [SerializeField] private TMP_Text m_rankingLockTips;
        [SerializeField] private TMP_Text m_dailyLockTips;
        [SerializeField] private TMP_Text m_shopLockTips;

        [SerializeField] private RectTransform m_LevelRect;
        internal RectTransform RewardStartTarget => m_LevelRect;
        internal RectTransform HomeRewardTarget => m_LevelRect;
        public PowerCurrency PowerCurrency => GetComponentInChildren<PowerCurrency>();
        internal GoldCurrency GoldCurrency => GetComponentInChildren<GoldCurrency>();
        private Tween m_RewardLandingTween;
        private GiftPackEntry[] m_GiftPackEntries;
        private float m_GiftPackRefresh;

        internal void PlayGoldRollFrom(int fromValue, float duration) =>
            GoldCurrency?.PlayRollFrom(fromValue, duration);

        internal async UniTask PresentRaceStartRewardAsync(RaceActivityModule module, IDisposable displayHold)
        {
            var token = m_ActivityPopupLifetime?.Token ?? this.GetCancellationTokenOnDestroy();
            try
            {
                using (displayHold)
                {
                    var power = PowerCurrency;
                    if (power != null) await UIExtension.PlayPowerFlyToAsync(this, power.rt_icon, token, power.Icon);
                }
                if (Available && module.IsOpen) await module.OpenMainAsync(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        public void OpenShopFromHome()
        {
            if (GameEntry.Shop?.EnableShop != true) { ShopUIPanel.ShowDisabledToast(); return; }
            if (GameEntry.Shop.IsAvailable && !GameEntry.UI.HasUIForm(UIFormId.ShopUIPanel))
                GameEntry.UI.OpenUIForm(UIFormId.ShopUIPanel, m_ProcedureMenu);
        }

        internal void TryBounceStartButton(ClaimRewardsUIPanel claim)
        {
            if (claim == null || m_LevelRect == null || !m_LevelRect.gameObject.activeInHierarchy) return;
            m_RewardLandingTween?.Kill();
            Vector3 scale = m_LevelRect.localScale;
            m_RewardLandingTween = m_LevelRect.DOPunchScale(scale * .1f, .28f, 2, .35f).SetUpdate(true)
                .OnKill(() => { if (m_LevelRect != null) m_LevelRect.localScale = scale; });
        }
        [SerializeField] private ButtonStateController m_StartStateBtn;
        [SerializeField] private TMP_Text m_LevelTMP;


        [SerializeField] private RectTransform m_RectMatchLevelRT;
        [SerializeField] private ButtonStateController m_RectMatchStateBtn;
        [SerializeField] private TMP_Text m_RectMatchLevelTMP;


        private ProcedureMenu m_ProcedureMenu;
        [SerializeField] private GameMode m_SecondaryGameMode = GameMode.None;
        private SubGameManagerComponent m_BoundPrimary;
        private SubGameManagerComponent m_BoundSecondary;
        private TaskComponent m_BoundTask;
        private ActivityEntryLauncher m_ActivityEntryLauncher;
        private ActivityModuleHost m_BoundActivityHost;
        private CollectorActivityModule m_CollectorModule;

        [Header("Activity widgets")]
        [SerializeField] private CollectorHomeWidget m_CollectorHomeWidget;

        protected override void OnInit(object userData)
        {
            m_ProcedureMenu = (ProcedureMenu)userData;
            m_SettingRect.GetComponent<Button>().AddSafeClick(OnClickSetting);
            m_StartStateBtn.OnClick.AddListener(OnClickStart);
            m_RectMatchStateBtn.OnClick.AddListener(OnClickStartRectMatch);
            m_ProfileBtn.AddSafeClick(OnClickProfile);
            m_RankingBtn.AddSafeClick(OnClickRanking);
            m_TaskBtn.AddSafeClick(OnClickTask);
            if (m_CollectorHomeWidget != null)
                m_CollectorHomeWidget.MainPanelRequested += OnClickCollectorMainPanel;
            m_ActivityEntryLauncher = GetComponent<ActivityEntryLauncher>() ?? gameObject.AddComponent<ActivityEntryLauncher>();
            base.OnInit(userData);
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            SetStartBtnState();

        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);
            SetStartBtnState();
            UpdatePlayerInfo();
            SetStartBtnState();
            SetUIInteractable();
            m_ActivityEntryLauncher?.Bind();
            BindCollectorModule();
            m_GiftPackEntries = GetComponentsInChildren<GiftPackEntry>(true);
            RefreshGiftPackVisibility();
            TryOpenRankReward();
            StartActivityPopups();
            AdsAnalytics.EventWithName("首页_打开");
            AdsManager.ShowBanner(AdsServerConfig.PrimaryGameMode);
        }

        protected override void OnReveal()
        {

            UpdatePlayerInfo();
            SetStartBtnState();
            SetUIInteractable();
            BindCollectorModule();
            RefreshGiftPackVisibility();
            base.OnReveal();
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);
            m_GiftPackRefresh += realElapseSeconds;
            if (m_GiftPackRefresh < 1f) return;
            m_GiftPackRefresh = 0;
            RefreshGiftPackVisibility();
        }

        private void RefreshGiftPackVisibility()
        {
            if (m_GiftPackEntries == null) return;
            foreach (var entry in m_GiftPackEntries) entry.RefreshVisibility();
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            StopActivityPopups();
            m_RewardLandingTween?.Kill();
            m_ActivityEntryLauncher?.Unbind();
            UnbindCollectorModule();
            base.OnClose(isShutdown, userData);

            AdsAnalytics.EventWithName("首页_关闭");

        }

        public async UniTaskVoid TryOpenRankReward()
        {
            SetBlocksRaycasts(false);
            try
            {
                if (GameEntry.Rank == null || GameEntry.UI == null)
                {
                    return;
                }

                if (!GameEntry.Rank.TryPopPendingRankReward(out int rank))
                {
                    return;
                }

                await UniTask.Delay(1000);
                var rankRewardList = GameEntry.CustomConfig?.RewardConfig?.RankRewardList;
                if (rankRewardList == null || rank < 1 || rank > RankComponent.MaxRankRewardRank || rank > rankRewardList.Count)
                {
                    return;
                }

                var rewardDataSO = rankRewardList[rank - 1];
                if (rewardDataSO?.Entries == null || rewardDataSO.Entries.Count == 0)
                {
                    return;
                }

                ChestSkinType chestSkinType = ChestSkinType.Chest_4;
                switch (rank)
                {
                    case 1:
                        chestSkinType = ChestSkinType.Chest_1;
                        break;
                    case 2:
                        chestSkinType = ChestSkinType.Chest_2;
                        break;
                    case 3:
                        chestSkinType = ChestSkinType.Chest_3;
                        break;
                }

                var chestRewardData = new ChestRewardData(true, chestSkinType, rewardDataSO.Entries, sourcePage: "Main");

                chestRewardData.OnClaim = () =>
                {
                    if (m_LevelRect != null)
                    {
                        m_LevelRect.PlayScale(1, 0.8f, 0.3f).Forget();
                    }
                };

                if (m_LevelRect != null && GameEntry.UI.UICamera != null)
                {
                    chestRewardData.userData = GameEntry.UI.UICamera.WorldToScreenPoint(m_LevelRect.position);
                }

                GameEntry.UI.OpenUIForm(UIFormId.ClaimRewardsUIPanel, chestRewardData);
            }
            finally
            {
                SetBlocksRaycasts(true);
            }
        }

        public static ButtonState GetLevelBtnState()
        {
            return ButtonState.Normal;
        }


        private void SetStartBtnState()
        {
            m_StartStateBtn.SetState(GetLevelBtnState());
            m_RectMatchStateBtn.SetState(GetLevelBtnState());
            var primary = GameEntry.SubGames?.Get(GameEntry.GameManager.PrimaryGameMode);
            var secondary = GameEntry.SubGames?.Get(m_SecondaryGameMode);
            m_StartStateBtn.gameObject.SetActive(primary != null);
            m_RectMatchStateBtn.gameObject.SetActive(secondary != null && secondary != primary);
            m_LevelTMP.text = primary != null ? GameEntry.Localization.GetString(LocalizationKeys.LEVEL, primary.DisplayLevel) : string.Empty;
            m_RectMatchLevelTMP.text = secondary != null ? GameEntry.Localization.GetString(LocalizationKeys.LEVEL, secondary.DisplayLevel) : string.Empty;

        }

        private void UpdatePlayerInfo()
        {
            m_playerName.text = GameEntry.SaveData.PlayerName;

            var db = GameEntry.CustomConfig.AvatarConfig;
            Sprite avatarSpr = db.TryGetAvatar(GameEntry.SaveData.AvatarId, out var avatarSO) ? avatarSO.sprite : null;
            Sprite frameSpr = db.TryGetFrame(GameEntry.SaveData.AvatarFrameId, out var frameSO) ? frameSO.sprite : null;
            m_avatarBox.SetAvatar(avatarSpr);
            m_avatarBox.SetFrame(frameSpr);
        }


        protected override void SubscribeEvents()
        {
            base.SubscribeEvents();
            m_BoundTask = GameEntry.Task;
            if (m_BoundTask != null) m_BoundTask.Initialized += RefreshTaskEntry;
            m_BoundPrimary = GameEntry.SubGames?.Get(GameEntry.GameManager.PrimaryGameMode);
            m_BoundSecondary = GameEntry.SubGames?.Get(m_SecondaryGameMode);
            if (m_BoundPrimary != null) m_BoundPrimary.ProgressChanged += OnCurrentLevelChanged;
            if (m_BoundSecondary != null && m_BoundSecondary != m_BoundPrimary) m_BoundSecondary.ProgressChanged += OnRectMatchCurrentLevelChanged;
        }


        protected override void UnsubscribeEvents()
        {
            base.UnsubscribeEvents();
            if (m_BoundTask != null) m_BoundTask.Initialized -= RefreshTaskEntry;
            m_BoundTask = null;
            if (m_BoundPrimary != null) m_BoundPrimary.ProgressChanged -= OnCurrentLevelChanged;
            if (m_BoundSecondary != null && m_BoundSecondary != m_BoundPrimary) m_BoundSecondary.ProgressChanged -= OnRectMatchCurrentLevelChanged;
            m_BoundPrimary = null;
            m_BoundSecondary = null;

        }

        private void OnCurrentLevelChanged(int obj)
        {
            SetUIInteractable();
            SetStartBtnState();
        }

        private void OnRectMatchCurrentLevelChanged(int obj)
        {
            SetStartBtnState();
        }


        private void SetUIInteractable()
        {
            var config = AdsServerConfig.Common;
            bool hasProgress = AdsServerConfig.TryGetPrimaryLevel(out int level);
            RefreshTaskEntry();
            m_rankingBtnGraphicGroup?.SetInteractable(GameEntry.Rank.IsUnlocked);
            m_dailyBtnGraphicGroup?.SetInteractable(hasProgress && level >= config.FirstWinUnlockLevel);

            m_rankingLockTips?.SetText(Utility.Text.Format("Lv.{0}", config.RankUnlockLevel));
            m_dailyLockTips?.SetText(Utility.Text.Format("Lv.{0}", config.FirstWinUnlockLevel));
        }

        #region 按钮点击事件绑定

        private void RefreshTaskEntry()
        {
            m_TaskBtn.gameObject.SetActive(GameEntry.Task is { IsUnlocked: true });
        }

        private void OnClickTask()
        {
            if (GameEntry.Task is not { IsUnlocked: true }) return;
            PlayUISound(SoundId.UI_Click);
            GameEntry.UI.OpenUIForm(UIFormId.TaskUIPanel);
        }

        /// <summary>
        /// 点击设置按钮
        /// </summary>
        private void OnClickSetting()
        {
            PlayUISound(SoundId.UI_Click);
            GameEntry.UI.OpenUIForm(UIFormId.SettingUIPanel, new SettingUIData(SettingType.Main));
            Log.Info("设置按钮被点击了");
        }

        /// <summary>
        /// 点击开始按钮
        /// </summary>
        private void OnClickStart()
        {
            PlayUISound(SoundId.UI_Click);


            if (!GameEntry.SaveData.GetEventData("FirstStartGame"))
            {
                GameEntry.SaveData.SetEventData("FirstStartGame");
                AdsAnalytics.EventWithName("用户首次点击开始游戏");
            }


            Log.Info("开始按钮被点击了");
            m_ProcedureMenu.StartGame();

        }

        /// <summary>
        /// 从首页进入 RectMatch 子游戏。
        /// </summary>
        private void OnClickStartRectMatch()
        {
            PlayUISound(SoundId.UI_Click);

            if (!GameEntry.SaveData.GetEventData("FirstStartGame"))
            {
                GameEntry.SaveData.SetEventData("FirstStartGame");
                AdsAnalytics.EventWithName("用户首次点击开始游戏");
            }

            Log.Info("开始已配置副玩法: {0}", m_SecondaryGameMode);
            m_ProcedureMenu?.StartGame(m_SecondaryGameMode);
        }


        private void OnClickProfile()
        {
            PlayUISound(SoundId.UI_Click);
            GameEntry.UI.OpenUIForm(UIFormId.ProfileUIPanel);
            Log.Info("个人信息按钮被点击了");
        }

        private void OnClickRanking()
        {
            PlayUISound(SoundId.UI_Click);
           
            if (GameEntry.Rank.IsUnlocked)
            {
                GameEntry.UI.OpenUIForm(UIFormId.RankingUIPanel);
            }
            else
            {
                PromptUIPanel.ShowToast(GameEntry.Localization.GetString(LocalizationKeys.Rank_LockTips, AdsServerConfig.Common.RankUnlockLevel));
            }

            Log.Info("排行榜按钮被点击了");
        }

        private void OnClickCollectorMainPanel()
        {
            PlayUISound(SoundId.UI_Click);
            if (m_CollectorModule != null)
            {
                m_CollectorModule.OpenEntryAsync(CollectorPageKeys.Main, CancellationToken.None)
                    .Forget(Debug.LogException);
                return;
            }

            Log.Warning("Collector 主页面打开失败：活动模块尚未初始化。");
        }

        private void BindCollectorModule()
        {
            ActivityModuleHost host = GameEntry.Activities;
            if (!ReferenceEquals(host, m_BoundActivityHost))
            {
                UnbindCollectorModule();
                m_BoundActivityHost = host;
                if (m_BoundActivityHost != null) m_BoundActivityHost.EntriesChanged += OnActivityEntriesChanged;
            }

            CollectorActivityModule currentModule = null;
            if (m_BoundActivityHost != null)
                m_BoundActivityHost.TryGetModule(CollectorActivityModule.Id, out currentModule);

            if (!ReferenceEquals(currentModule, m_CollectorModule))
            {
                if (m_CollectorModule != null) m_CollectorModule.StateChanged -= RefreshCollectorWidget;
                m_CollectorModule = currentModule;
                if (m_CollectorModule != null) m_CollectorModule.StateChanged += RefreshCollectorWidget;
            }

            RefreshCollectorWidget();
        }

        private void UnbindCollectorModule()
        {
            if (m_CollectorModule != null) m_CollectorModule.StateChanged -= RefreshCollectorWidget;
            m_CollectorModule = null;
            if (m_BoundActivityHost != null) m_BoundActivityHost.EntriesChanged -= OnActivityEntriesChanged;
            m_BoundActivityHost = null;
        }

        private void OnActivityEntriesChanged()
        {
            // CollectorActivityModule raises StateChanged and EntriesChanged together.
            // The widget already refreshes from StateChanged; only rebind here when the
            // host/module identity actually changed, otherwise the same progress tween
            // would be restarted immediately by the second notification.
            ActivityModuleHost host = GameEntry.Activities;
            CollectorActivityModule currentModule = null;
            if (host != null)
                host.TryGetModule(CollectorActivityModule.Id, out currentModule);
            if (!ReferenceEquals(host, m_BoundActivityHost) ||
                !ReferenceEquals(currentModule, m_CollectorModule))
                BindCollectorModule();
        }

        private void RefreshCollectorWidget()
        {
            if (m_CollectorHomeWidget == null) return;
            if (m_CollectorModule == null)
            {
                m_CollectorHomeWidget.gameObject.SetActive(false);
                return;
            }

            CollectorSnapshot snapshot = m_CollectorModule.GetSnapshot();
            bool visible = snapshot.IsActive;
            m_CollectorHomeWidget.gameObject.SetActive(visible);
            if (!visible) return;

            CollectorTaskSnapshot current = snapshot.CurrentTask;
            CollectorTaskSnapshot next = snapshot.NextTask;
            TimeSpan remaining = snapshot.EndUtc - DateTimeOffset.UtcNow;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            string countdown = string.Concat(remaining.Days.ToString(), "d ", remaining.Hours.ToString("00"), "h");
            m_CollectorHomeWidget.Bind(
                m_CollectorModule.Config.CollectibleIcon,
                snapshot.CollectedCount,
                snapshot.TargetCount,
                current?.Reward,
                next?.Reward,
                countdown);
        }

        #endregion
    }
}
