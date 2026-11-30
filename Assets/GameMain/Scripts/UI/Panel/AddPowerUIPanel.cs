using Ads;
using Cysharp.Threading.Tasks;
using System;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>
    /// 加体力界面（由 SettingUIPanel 预制体复制而来）。
    /// 显示当前体力与剩余恢复时间；可用金币或看激励视频换取体力 +1。
    /// 金币不足提示对齐 ReviveUIPanel.OnClickAddMoveByCoin（Tips.payFailedCoin）；
    /// 购买 / 看视频成功后：从屏幕中间飞一个体力图标到本面板体力栏图标，
    /// 图标落位后才加体力（体力栏数字随之刷新），最后关闭面板。
    /// </summary>
    public class AddPowerUIPanel : UGuiForm
    {
        /// <summary>用金币购买所需金币数。</summary>
        private const int CoinCost = 500;

        /// <summary>每次购买获得的体力。</summary>
        private const int AddPowerPerPurchase = 1;

        [Header("引用（面板拖拽）")]
        [SerializeField] private RectTransform m_closeBtnRT;

        [Tooltip("当前体力数值（Root/panelRoot/content/power/curPowerNum）")]
        [SerializeField] private TMP_Text m_CurPowerNumTMP;

        [Tooltip("剩余恢复时间（Root/panelRoot/content/timer/tmp_time）")]
        [SerializeField] private TMP_Text m_TimeTMP;

        [Tooltip("金币购买按钮（Root/panelRoot/buttons/btn_addMove_byCoin）")]
        [SerializeField] private Button m_BtnBuyByCoin;

        [Tooltip("看视频按钮（Root/panelRoot/buttons/btn_addMove_byVedio）")]
        [SerializeField] private Button m_BtnBuyByVideo;

        [SerializeField] private TMP_Text m_BuyByCoinText;
        [SerializeField] private TMP_Text m_BuyByVideoText;
        [SerializeField] private TMP_Text m_CoinCostText;

        [Tooltip("金币购买按钮：金币足够时的显示根（btn_addMove_byCoin/states/canBuy）")]
        [SerializeField] private GameObject m_CanBuyState;

        [Tooltip("金币购买按钮：金币不足时的显示根（btn_addMove_byCoin/states/canNotBuy）")]
        [SerializeField] private GameObject m_CanNotBuyState;

        [Header("顶部货币栏（面板拖拽）")]
        [Tooltip("本面板的体力栏（TopPanel/PowerCurrency）：飞体力图标的终点，落位后由它刷新数值")]
        [SerializeField] private PowerCurrency m_PowerCurrency;

        [Tooltip("本面板的金币栏（TopPanel/GoldCurrency）：扣金币时播数字变化动画")]
        [SerializeField] private GoldCurrency m_GoldCurrency;

        private PowerSaveData m_PowerData;
        private CancellationTokenSource m_PowerFlight;

        protected override void OnInit(object userData)
        {
            base.OnInit(userData);

            m_closeBtnRT?.GetComponent<Button>()?.AddSafeClick(OnClickClose);
            m_BtnBuyByCoin?.AddSafeClick(OnClickBuyByCoin);
            m_BtnBuyByVideo?.AddSafeClick(OnClickBuyByVideo);
        }

        protected override void OnOpen(object userData)
        {
            base.OnOpen(userData);

            // 面板复用：飞行期间会临时禁用按钮，这里恢复
            SetBuyButtonsInteractable(true);
            m_PowerData = GameEntry.SaveData?.Get<PowerSaveData>();
            RefreshPurchaseTexts();
            RefreshDisplay();
        }

        public override void InitLocalization()
        {
            base.InitLocalization();
            RefreshPurchaseTexts();
        }

        private void RefreshPurchaseTexts()
        {
            string amountText = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                GameEntry.Localization.GetString(LocalizationKeys.AddPower_GetNum), AddPowerPerPurchase);
            SetText(m_BuyByCoinText, amountText);
            SetText(m_BuyByVideoText, amountText);
            SetText(m_CoinCostText, CoinCost.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        protected override void OnClose(bool isShutdown, object userData)
        {
            if (m_PowerFlight != null)
            {
                var flight = m_PowerFlight;
                m_PowerFlight = null;
                flight.Cancel();
                flight.Dispose();
                AddPowerValue(AddPowerPerPurchase);
            }
            base.OnClose(isShutdown, userData);
        }

        protected override void OnUpdate(float elapseSeconds, float realElapseSeconds)
        {
            base.OnUpdate(elapseSeconds, realElapseSeconds);

            // 体力按时间恢复，倒计时需实时刷新（SetText 内部判重，不会每帧重设文本）
            RefreshDisplay();
        }

        /// <summary>刷新体力数值、剩余恢复时间与金币购买按钮的双状态。</summary>
        private void RefreshDisplay()
        {
            if (m_PowerData == null)
            {
                m_PowerData = GameEntry.SaveData?.Get<PowerSaveData>();
                if (m_PowerData == null)
                {
                    return;
                }
            }

            int amount = m_PowerData.Amount;
            SetText(m_CurPowerNumTMP, m_PowerData.IsUnlimited ? string.Empty : amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            SetText(m_TimeTMP, m_PowerData.IsUnlimited ? RewardPresentation.FormatDuration(m_PowerData.UnlimitedRemainingSeconds) : m_PowerData.IsFull ? GetFullTimeText() : NumberFormatUtil.FormatToTime(m_PowerData.RemainingSeconds));

            ApplyBuyState();
        }

        /// <summary>按金币是否足够切换 canBuy / canNotBuy 两套显示（对齐 ReviveUIPanel）。</summary>
        private void ApplyBuyState()
        {
            bool enough = GameEntry.SaveData != null && GameEntry.SaveData.Money >= CoinCost;

            if (m_CanBuyState != null)
            {
                m_CanBuyState.SetActive(enough);
            }

            if (m_CanNotBuyState != null)
            {
                m_CanNotBuyState.SetActive(!enough);
            }
        }

        /// <summary>体力已满时的文案（与首页体力栏一致：Power.Full，取不到用 MAX）。</summary>
        private static string GetFullTimeText()
        {
            var localization = GameEntry.Localization;
            return localization != null && localization.HasRawString(LocalizationKeys.Power_Full)
                ? localization.GetString(LocalizationKeys.Power_Full)
                : "MAX";
        }

        /// <summary>金币购买体力：不够提示金币不足；够则扣金币（金币栏播数字动画）+ 播消耗金币音效，飞图标落位后才入账。</summary>
        private void OnClickBuyByCoin()
        {
            if (GameEntry.SaveData == null)
            {
                return;
            }

            if (GameEntry.SaveData.Money < CoinCost)
            {
                // 金币不足：保留通用点击反馈 + 提示
                PlayUISound(SoundId.SFX_UI_Click);
                PromptUIPanel.ShowToast(GameEntry.Localization.GetString(LocalizationKeys.Tips_payFailedCoin));
                return;
            }

            // 扣金币：走金币栏的 Spend，触发金币数字滚动动画
            if (m_GoldCurrency != null)
            {
                m_GoldCurrency.Spend(CoinCost);
            }
            else
            {
                GameEntry.SaveData.Money -= CoinCost;
            }

            // 有效购买：只播消耗金币音效（不播通用按钮音效）
            PlayUISound(SoundId.SFX_Coin_Spend);

            PlayPowerFlyThenApply();
        }

        /// <summary>看视频：成功不提示（直接飞图标，落位后入账并关面板）；失败弹「视频奖励失败」提示。点按钮时仍播通用音效。</summary>
        private void OnClickBuyByVideo()
        {
            PlayUISound(SoundId.SFX_UI_Click);

            // 诊断：确认按钮回调有进来（定位"点了无反应"用，稳定后可删）
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[AddPower] 点击看视频按钮 | GMMode={0} RewardedAdReady={1}",
                GameEntry.GMMode, GameEntry.RewardedAdReady));

            AdsManager.ShowRewardedAd(
                () =>
                {
                    // 成功：不弹提示，与金币购买同一套表现
                    Debug.Log("[AddPower] 激励视频成功回调 → 飞体力图标 " + AddPowerPerPurchase);
                    PlayPowerFlyThenApply();
                },
                error =>
                {
                    Debug.LogWarning("[AddPower] 激励视频失败：" + error);
                    PromptUIPanel.ShowToast(GameEntry.Localization.GetString(LocalizationKeys.Tips_VideoRewardFailed));
                });
        }

        /// <summary>给玩家加体力（存 PowerSaveData；满时由其自身按持有上限封顶）。</summary>
        private static void AddPowerValue(int count)
        {
            PowerSaveData data = GameEntry.SaveData?.Get<PowerSaveData>();
            data?.Add(count);
        }

        /// <summary>
        /// 从屏幕中间飞体力图标到本面板体力栏（TopPanel/PowerCurrency/icon）；
        /// 面板保持打开，图标落位后才加体力并关闭。
        /// </summary>
        private void PlayPowerFlyThenApply()
        {
            // 飞行期间禁止再次购买，避免重复扣费
            SetBuyButtonsInteractable(false);

            RectTransform endRT = m_PowerCurrency != null ? m_PowerCurrency.rt_icon : null;
            m_PowerFlight = new CancellationTokenSource();
            FinishPowerPurchaseAsync(endRT, m_PowerFlight.Token).Forget();
        }

        private async UniTask FinishPowerPurchaseAsync(RectTransform end, CancellationToken token)
        {
            try
            {
                await UIExtension.PlayPowerFlyToAsync(this, end, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            if (token.IsCancellationRequested) return;

            m_PowerFlight.Dispose();
            m_PowerFlight = null;
            AddPowerValue(AddPowerPerPurchase);
            if (Available) Close();
        }

        /// <summary>飞行期间临时禁用两个购买按钮（OnOpen 会恢复）。</summary>
        private void SetBuyButtonsInteractable(bool value)
        {
            if (m_BtnBuyByCoin != null)
            {
                m_BtnBuyByCoin.interactable = value;
            }

            if (m_BtnBuyByVideo != null)
            {
                m_BtnBuyByVideo.interactable = value;
            }
        }

        private static void SetText(TMP_Text target, string text)
        {
            if (target != null && target.text != text)
            {
                target.text = text;
            }
        }

        private void OnClickClose()
        {
            PlayUISound(SoundId.SFX_UI_Close);
            Close();
        }
    }
}
