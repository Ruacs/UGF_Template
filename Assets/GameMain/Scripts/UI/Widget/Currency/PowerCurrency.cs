using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas
{
    /// <summary>显示当前体力和下一点恢复倒计时，所有实例共享体力存档。</summary>
    public sealed class PowerCurrency : CurrencyBase
    {
        [SerializeField] private TMP_Text m_RemainTime;
        [SerializeField] private Sprite m_UnlimitedIcon;

        [Tooltip("加号按钮（Btn_Add）：点击打开加体力界面；体力满时自动隐藏")]
        [SerializeField] private Button m_AddBtn;

        [Tooltip("本实例始终隐藏加号按钮（用于补充生命弹窗，避免重复打开自身）")]
        [SerializeField] private bool m_HideAddButton;

        private PowerSaveData m_Data;
        private bool m_IsSubscribed;
        private float m_RefreshTimer;
        private Image m_IconImage;
        private readonly HashSet<DisplayHold> m_DisplayHolds = new();

        /// <summary>暂缓本实例的显示刷新，入账与计时仍使用真实存档。</summary>
        internal IDisposable HoldDisplay() => new DisplayHold(this);

        private sealed class DisplayHold : IDisposable
        {
            private PowerCurrency m_View;
            public DisplayHold(PowerCurrency view)
            {
                m_View = view;
                view.m_DisplayHolds.Add(this);
            }
            public void Dispose()
            {
                var view = m_View;
                m_View = null;
                if (view != null && view.m_DisplayHolds.Remove(this) && view.m_DisplayHolds.Count == 0 && view.isActiveAndEnabled)
                    view.Refresh();
            }
        }

        public override string CurrencyName { get; protected set; } = "Power";
        public override int Amount => GetData()?.Amount ?? 0;
        public int MaxAmount => GetData()?.MaxAmount ?? PowerSaveData.DefaultMaxAmount;
        public bool IsFull => GetData()?.IsFull ?? false;
        public int RemainingSeconds => GetData()?.RemainingSeconds ?? 0;

        protected override void Awake()
        {
            base.Awake();
            m_IconImage = rt_icon != null ? rt_icon.GetComponent<Image>() : null;
            // 只绑一次（OnEnable 会反复触发，重复 AddListener 会叠加回调）
            m_AddBtn?.AddSafeClick(OnClickAdd);
        }

        private void OnEnable()
        {
            m_RefreshTimer = 0f;
            Refresh();
        }

        private void OnDisable()
        {
            m_DisplayHolds.Clear();
            if (m_Data != null) m_Data.OnAmountChanged -= HandleAmountChanged;
            m_Data = null;
            m_IsSubscribed = false;
        }

        private void Update()
        {
            m_RefreshTimer += Time.unscaledDeltaTime;
            if (m_RefreshTimer < 1f) return;

            m_RefreshTimer = 0f;
            Refresh();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && isActiveAndEnabled) Refresh();
        }

        public override void Refresh()
        {
            if (m_DisplayHolds.Count > 0) return;
            PowerSaveData data = GetData();
            if (data == null) return;

            int remainingSeconds = data.RemainingSeconds;
            int amount = data.Amount;
            bool isUnlimited = data.IsUnlimited;
            if (m_IconImage != null)
                m_IconImage.sprite = isUnlimited && m_UnlimitedIcon != null ? m_UnlimitedIcon : Icon;
            SetText(tmp_Amount, isUnlimited ? string.Empty : amount.ToString());
            SetText(m_RemainTime, isUnlimited ? RewardPresentation.FormatDuration(data.UnlimitedRemainingSeconds) : amount >= data.MaxAmount
                ? GetFullText()
                : NumberFormatUtil.FormatToTime(remainingSeconds));

            // 体力已满时隐藏"加号"按钮（满体力无需补充）
            if (m_AddBtn != null)
            {
                bool shouldShow = !m_HideAddButton && !data.IsFull;
                if (m_AddBtn.gameObject.activeSelf != shouldShow)
                {
                    m_AddBtn.gameObject.SetActive(shouldShow);
                }
            }
        }

        public override void Add(int value)
        {
            GetData()?.Add(value);
            Refresh();
        }

        public override bool Spend(int value)
        {
            PowerSaveData data = GetData();
            bool spent = data != null && data.Spend(value);
            Refresh();
            return spent;
        }

        private PowerSaveData GetData()
        {
            PowerSaveData data = GameEntry.SaveData?.Get<PowerSaveData>();
            if (!ReferenceEquals(m_Data, data))
            {
                if (m_Data != null) m_Data.OnAmountChanged -= HandleAmountChanged;
                m_Data = data;
                m_IsSubscribed = false;
            }
            if (m_Data != null && isActiveAndEnabled && !m_IsSubscribed)
            {
                m_Data.OnAmountChanged += HandleAmountChanged;
                m_IsSubscribed = true;
            }
            return data;
        }

        /// <summary>点加号：打开加体力界面。</summary>
        private void OnClickAdd()
        {
            // PowerCurrency 继承 CurrencyBase（不是 UGuiForm），没有 PlayUISound ⇒ 直接用 Sound 组件
            //（与 GoldCurrency.OnClickAdd 的写法一致）
            GameEntry.Sound.PlayUISound(SoundId.SFX_UI_Click);
            GameEntry.UI?.OpenUIForm(UIFormId.AddPowerUIPanel);
        }

        private void HandleAmountChanged(int amount)
        {
            Refresh();
            NotifyAmountChange();
        }

        private static string GetFullText()
        {
            var localization = GameEntry.Localization;
            return localization != null && localization.HasRawString(LocalizationKeys.Power_Full)
                ? localization.GetString(LocalizationKeys.Power_Full)
                : "MAX";
        }

        private static void SetText(TMP_Text target, string text)
        {
            if (target != null && target.text != text) target.text = text;
        }
    }
}
