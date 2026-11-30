#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Lokas
{
    internal static class TestModePropCountBuilder
    {
        private const int MaxPropCount = 999;

        public static void AddPropCountStepper(
            TestModePage page,
            string itemName,
            string label,
            Func<int> getCount,
            Action<int> setCount)
        {
            var stepper = page.AddItem<TestModeIntStepperItem>(itemName);
            stepper
                .SetLabel(label)
                .SetRange(0, MaxPropCount)
                .SetValue(Mathf.Clamp(getCount(), 0, MaxPropCount))
                .SetNotifyOnStepButtonOrInputEnd(true)
                .OnValueChanged(value =>
                {
                    int count = Mathf.Clamp(value, 0, MaxPropCount);
                    setCount(count);
                    Debug.Log($"{label}: {count}");
                });
        }
    }

    public sealed class AdsTestModeModule : ITestModeModule
    {
        public string OwnerId => TestModeModuleRegistry.CommonOwnerId;
        public string PageName => "广告";

        public string ModuleName => "Ads";

        public int Order => 8;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            var adCallbackSuccess = page.AddItem<TestModeToggleItem>("AdCallbackSuccess");
            adCallbackSuccess
                .SetLabel("广告回调成功")
                .SetValue(GameEntry.AdCallbackSuccess)
                .OnValueChanged(value =>
                {
                    GameEntry.AdCallbackSuccess = value;
                    Debug.Log("Ad Callback Success: " + value);
                });

            var testMode = GameEntry.TestMode;
            if (testMode != null)
            {
                page.AddItem<TestModeToggleItem>("SimulateIapSuccess")
                    .SetLabel("模拟内购成功")
                    .SetValue(testMode.SimulateIapSuccess)
                    .OnValueChanged(value => testMode.SimulateIapSuccess = value);
            }

            var rewardedAdReady = page.AddItem<TestModeToggleItem>("RewardedAdReady");
            rewardedAdReady
                .SetLabel("激励视频就绪")
                .SetValue(GameEntry.RewardedAdReady)
                .OnValueChanged(value =>
                {
                    GameEntry.RewardedAdReady = value;
                    Debug.Log("Rewarded Ad Ready: " + value);
                });

            var networkReachable = page.AddItem<TestModeToggleItem>("NetworkReachable");
            networkReachable
                .SetLabel("网络可达")
                .SetValue(GameEntry.NetworkReachable)
                .OnValueChanged(value =>
                {
                    GameEntry.NetworkReachable = value;
                    Debug.Log("Network Reachable: " + value);
                });
        }
    }

    public sealed class RuntimeTestModeModule : ITestModeModule
    {
        public string OwnerId => TestModeModuleRegistry.CommonOwnerId;
        public string PageName => "运行";

        public string ModuleName => "Runtime";

        public int Order => 30;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            if (GameEntry.Debugger != null)
            {
                GameEntry.Debugger.ActiveWindow = false;
            }

            page.AddItem<TestModeInfoItem>("关卡逻辑耗时")
                .SetLabel("关卡逻辑耗时")
                .SetValueGetter(GetCurrentLevelLogicTimeText);

            var debuggerWindow = page.AddItem<TestModeToggleItem>("DebuggerWindow");
            debuggerWindow
                .SetLabel("调试器窗口")
                .SetValue(false)
                .OnValueChanged(value =>
                {
                    if (GameEntry.Debugger != null)
                    {
                        GameEntry.Debugger.ActiveWindow = value;
                    }

                    Debug.Log("Debugger Window: " + value);
                });

            var GMMode = page.AddItem<TestModeToggleItem>("GMMode");
            GMMode
                .SetLabel("GM模式")
                .SetValue(GameEntry.GMMode)
                .OnValueChanged(value =>
                {
                    GameEntry.GMMode = value;
                    Debug.Log("GM Mode: " + value);
                });

            var showLog = page.AddItem<TestModeToggleItem>("ShowLog");
            showLog
                .SetLabel("显示日志")
                .SetValue(GameEntry.ShowLog)
                .OnValueChanged(value =>
                {
                    GameEntry.SetShowLog(value);
                    Debug.Log("Show Log: " + value);
                });

            var shopVisible = page.AddItem<TestModeToggleItem>("ShopVisible");
            shopVisible
                .SetLabel("商店可见")
                .SetValue(GameEntry.Shop != null && GameEntry.Shop.IsAvailable)
                .OnValueChanged(value =>
                {
                    if (GameEntry.Shop != null)
                    {
                        GameEntry.Shop.EnableShop = value;
                        if (value)
                        {
                            GameEntry.Shop.RefreshProductInfo(true);
                        }
                    }

                    Debug.Log("Shop Visible: " + value);
                });
        }

        private static string GetCurrentLevelLogicTimeText()
        {
            return GameEntry.GameManager != null
                ? GameEntry.GameManager.CurrentLevelLogicTime.ToString("0.0")
                : "0.0";
        }
    }

    /// <summary>
    /// 作弊调试页（简体中文）：设置金币 / 设置体力 / 立马关卡胜利 / 立马关卡失败。
    /// 金币 = SaveData.Money 直写 + SaveAll（与 ZBP 自定义金币工具同口径）；
    /// 体力 = 经 PowerSaveData.Add/Spend 按差值设值（触发 OnAmountChanged 刷新 UI 并持久化）；
    /// 胜负 = SubGameManagerComponent.GameWin/GameFail（守卫与 ZBPGameShortcuts 快捷键一致：
    /// 仅在 ProcedureGameHexaAway 且关卡已加载、未暂停、进行中时可触发）。
    /// </summary>
    public sealed class CheatTestModeModule : ITestModeModule
    {
        private const int GoldMax = 9999999;
        private const int PowerMax = 999;

        public string OwnerId => TestModeModuleRegistry.CommonOwnerId;
        public string PageName => "作弊";
        public string ModuleName => "作弊";
        public int Order => 40;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            if (GameEntry.SaveData == null || !GameEntry.SaveData.IsInitialized)
            {
                page.AddItem<TestModeInfoItem>("NoSaveData")
                    .SetLabel("存档未就绪")
                    .SetValueGetter(() => "SaveData == null");
                return;
            }

            // —— 设置金币 ——
            page.AddItem<TestModeIntStepperItem>("Gold")
                .SetLabel("设置金币")
                .SetRange(0, GoldMax)
                .SetValue(Mathf.Clamp(GameEntry.SaveData.Money, 0, GoldMax))
                .SetNotifyOnStepButtonOrInputEnd(true)
                .OnValueChanged(value =>
                {
                    if (GameEntry.SaveData == null) return;
                    GameEntry.SaveData.Money = value;
                    GameEntry.SaveData.SaveAll();
                    Debug.Log($"[作弊] 设置金币：{value}");
                });

            // —— 设置体力 ——
            PowerSaveData power = GameEntry.SaveData.Get<PowerSaveData>();
            page.AddItem<TestModeIntStepperItem>("Power")
                .SetLabel("设置体力")
                .SetRange(0, PowerMax)
                .SetValue(power != null ? Mathf.Clamp(power.Amount, 0, PowerMax) : 0)
                .SetNotifyOnStepButtonOrInputEnd(true)
                .OnValueChanged(value =>
                {
                    PowerSaveData data = GameEntry.SaveData != null ? GameEntry.SaveData.Get<PowerSaveData>() : null;
                    if (data == null) return;
                    int delta = value - data.Amount;
                    if (delta > 0)
                    {
                        data.Add(delta);
                    }
                    else if (delta < 0)
                    {
                        data.Spend(-delta);
                    }

                    Debug.Log($"[作弊] 设置体力：{data.Amount}");
                });

        }
    }
}
#endif
