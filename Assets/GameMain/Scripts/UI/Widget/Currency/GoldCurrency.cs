using Lokas;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
namespace Lokas
{
    public class GoldCurrency : CurrencyBase
    {
        public override int Amount => GameEntry.SaveData.Money;
        public override string CurrencyName { get; protected set; } = "Gold";
        private int lastAmount;
        internal RectTransform IconRect => rt_icon;
        private bool m_UseCompactFormat;
        private readonly HashSet<DisplayHold> m_DisplayHolds = new();
        public bool IsDisplayHeld => m_DisplayHolds.Count > 0;

        // One request can hold every visible copy (home, shop, sign-in). Overlapping
        // requests release independently; disabling/reopening a widget ends its old holds.
        internal static IDisposable HoldVisibleDisplays()
        {
            return new DisplayHold(UnityEngine.Object.FindObjectsOfType<GoldCurrency>());
        }

        private sealed class DisplayHold : IDisposable
        {
            private GoldCurrency[] m_Views;
            public DisplayHold(GoldCurrency[] views)
            {
                m_Views = views;
                foreach (var view in views)
                {
                    if (!view.isActiveAndEnabled) continue;
                    view.StopAllCoroutines();
                    view.m_DisplayHolds.Add(this);
                }
            }
            public void Dispose()
            {
                if (m_Views == null) return;
                foreach (var view in m_Views)
                    if (view != null && view.m_DisplayHolds.Remove(this) && !view.IsDisplayHeld && GameEntry.SaveData != null)
                        view.Refresh();
                m_Views = null;
            }
        }

        /// <summary>保留旧调用入口；金币栏现统一显示完整整数，此开关不再影响格式。</summary>
        public bool UseCompactFormat
        {
            get => m_UseCompactFormat;
            set
            {
                if (m_UseCompactFormat == value) return;
                m_UseCompactFormat = value;
                if (isActiveAndEnabled && GameEntry.SaveData != null) Refresh();
            }
        }

        /// <summary>金币栏统一显示完整整数，不使用千位分隔符或 k/m 缩写。</summary>
        public string FormatAmount(int amount)
        {
            return amount.ToString(CultureInfo.InvariantCulture);
        }

        protected override void Awake()
        {
            base.Awake();
            OnAmountChange += GoldCurrency_OnAmountChange;
        }

        private void OnEnable()
        {
            if (GameEntry.SaveData != null) Refresh();
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            m_DisplayHolds.Clear();
            if (GameEntry.SaveData != null && tmp_Amount != null) Refresh();
        }

        public override void Refresh()
        {
            if (IsDisplayHeld) return;
            StopAllCoroutines();
            lastAmount = Amount;
            tmp_Amount.text = FormatAmount(Amount);

        }

        /// <summary>
        /// 外部直接改存档后（如领奖面板默认入账），让数字栏从 fromValue 滚到当前存档值；
        /// 时长一般传「首个图标到达→全部到达」的跨度，与飞行节奏对齐。
        /// </summary>
        public void PlayRollFrom(int fromValue, float duration)
        {
            if (IsDisplayHeld || tmp_Amount == null)
            {
                return;
            }

            StopAllCoroutines();
            lastAmount = Amount;

            if (duration <= 0.01f)
            {
                tmp_Amount.text = FormatAmount(Amount);
                return;
            }

            StartCoroutine(tmp_Amount.ValueTween(fromValue, Amount, FormatAmount, duration));
        }



        /// <summary>
        /// 更新金币显示
        /// </summary>
        private void GoldCurrency_OnAmountChange(object sender, ICurrency.OnAmountChangeEvent e)
        {
            if (IsDisplayHeld) return;
            // 隐藏时只同步数值，不能在未激活的对象上启动协程。
            if (!isActiveAndEnabled)
            {
                Refresh();
                return;
            }

            int from = lastAmount;
            int to = e.Amount;

            if (from == to) return; // 无变化直接返回

            StopAllCoroutines(); // 停止之前的动画
            StartCoroutine(tmp_Amount.ValueTween(from, to, FormatAmount));
            lastAmount = to;
        }


        public override void Add(int value)
        {
            GameEntry.SaveData.Money += value;
            NotifyAmountChange();
        }

        public override bool Spend(int value)
        {
            if (GameEntry.SaveData.Money < value) return false;

            GameEntry.SaveData.Money -= value;
            NotifyAmountChange();
            return true;
        }

        /// <summary>
        /// 播放金币飞向 UI 的动画，并在动画结束后增加金币
        /// </summary>
        /// <param name="value">
        /// 实际增加的金币数量（动画完成后才会结算）
        /// </param>
        /// <param name="startPos">
        /// 金币动画起点（UI 本地坐标）
        /// 如果不传，则默认从 Vector2.zero 开始
        /// </param>
        public void AddWithItemTween(int value,Action onComplete = null, Vector2? startPos = null)
        {
            // 如果没有传起点，使用默认位置
            Vector2 realStartPos = startPos ?? Vector2.zero;

            // 构建金币飞行动画参数
            ItemInfo itemInfo = new ItemInfo
            {
                positionsAreScreen = true,
                startPos = RectTransformUtility.WorldToScreenPoint(GameEntry.UI.UICamera,
                    transform.parent.parent.TransformPoint(realStartPos)),
                // 动画终点：金币 UI 图标位置（转成当前 UI 坐标系）
                endPos = RectTransformUtility.WorldToScreenPoint(GameEntry.UI.UICamera, rt_icon.position),
                sprite = Icon,
                count = value,
                sizeReference = rt_icon,
                playGoldArrivalEffect = true,
                onComplete = () =>
                {
                    Add(value);
                    onComplete?.Invoke();
                }
            };


            // 播放金币飞行动画
            RewardFlightUIPanel.ShowItemTween(itemInfo);
        }

        /// <summary>
        /// 加钱按钮（点击金币栏）：打开商店页面。
        /// 原先“直接加 200 金币”是测试行为，已按需求取消。
        /// </summary>
        public void OnClickAdd()
        {
            GameEntry.Sound.PlayUISound(SoundId.UI_Click);

            // 已打开则不重复打开（例如商店页自身的金币栏）。
            if (GameEntry.UI.HasUIForm(UIFormId.ShopUIPanel))
            {
                return;
            }

            // 首页的金币栏：走首页上下文打开（首次播入场，二次恢复列表位置）。
            MainUIPanel mainPanel = GetComponentInParent<MainUIPanel>();
            if (mainPanel != null)
            {
                mainPanel.OpenShopFromHome();
                return;
            }

            GameEntry.UI.OpenUIForm(UIFormId.ShopUIPanel);
        }




    }

}
