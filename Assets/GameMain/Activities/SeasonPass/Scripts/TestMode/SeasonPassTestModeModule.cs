#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using System;
using System.Threading;
using UnityEngine;
using Cysharp.Threading.Tasks;

namespace Lokas.Activities.SeasonPass
{
    /// <summary>通行证专属测试页；由活动模块初始化时注册，停用时自动注销。</summary>
    public sealed class SeasonPassTestModeModule : ITestModeModule
    {
        private const int MaxSimulatedWins = 99;

        private readonly SeasonPassActivityModule m_SeasonPass;

        public SeasonPassTestModeModule(SeasonPassActivityModule seasonPass)
        {
            m_SeasonPass = seasonPass;
        }

        public string OwnerId => SeasonPassActivityModule.Id;
        public string PageName => "赛季通行证";
        public string ModuleName => "Progress";
        public int Order => 100;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            page.AddItem<TestModeInfoItem>("PassStatus")
                .SetLabel("活动状态")
                .SetValueGetter(() => FormatStatus(m_SeasonPass.GetSnapshot()));
            page.AddItem<TestModeInfoItem>("CurrentCharge")
                .SetLabel("档位 / 充能")
                .SetValueGetter(() => FormatProgress(m_SeasonPass.GetSnapshot()));
            page.AddItem<TestModeInfoItem>("BonusBankStatus")
                .SetLabel("金库档位 / Token")
                .SetValueGetter(() => FormatBank(m_SeasonPass.GetSnapshot()));

            AddAction("CompleteAllTiers", "通行证进度", "解锁全部档位", m_SeasonPass.CompleteTestTiersAsync);

            page.AddItem<TestModeToggleItem>("SimulatedGoldPass")
                .SetLabel("模拟开通 Gold Pass（本次运行）")
                .SetValue(m_SeasonPass.TestGoldPassActivated)
                .OnValueChanged(value =>
                {
                    if (context?.IsActive != true) return;
                    m_SeasonPass.SetTestGoldPassActivated(value);
                    if (m_SeasonPass.TestGoldPassActivated != value) context.RequestRefresh();
                });

            AddAction("AddBankTier", "金库进度", "金库 +1 档",
                token => m_SeasonPass.SimulateTestWinsAsync(SeasonPassSnapshot.BonusBankRequiredProgress, true, token));
            AddAction("ClearBank", "金库进度", "清空金库", m_SeasonPass.ClearTestBankAsync);

            page.AddItem<TestModeToggleItem>("IgnoreUnlockLevel")
                .SetLabel("跳过等级门槛（本次运行）")
                .SetValue(m_SeasonPass.TestIgnoreUnlockLevel)
                .OnValueChanged(value =>
                {
                    if (context?.IsActive == true) m_SeasonPass.SetTestIgnoreUnlockLevel(value);
                });

            TestModeIntStepperItem wins = page.AddItem<TestModeIntStepperItem>("SimulateWinCount");
            wins
                .SetLabel("模拟胜场数")
                .SetRange(1, MaxSimulatedWins)
                .SetValue(1)
                .SetNotifyOnStepButtonOrInputEnd(true);

            TestModeButtonItem simulateWins = AddAction("SimulateWins", "通行证进度", "模拟 +1 胜",
                token => m_SeasonPass.SimulateTestWinsAsync(wins.Value, false, token));
            wins.OnValueChanged(value => simulateWins.SetButtonText($"模拟 +{value} 胜"));

            AddAction("OpenMain", "页面预览", "打开主页", m_SeasonPass.OpenMainAsync, openPage: true);
            AddAction("OpenStart", "页面预览", "开场弹窗", m_SeasonPass.OpenStartAsync, openPage: true);
            AddAction("OpenPurchase", "页面预览", "购买弹窗", m_SeasonPass.OpenGoldPassPurchaseAsync, openPage: true);
            AddAction("OpenRules", "页面预览", "规则页", m_SeasonPass.OpenRulesAsync, openPage: true);
            AddAction("ResetPassData", "通行证数据", "重置通行证数据", async token =>
            {
                await m_SeasonPass.ResetTestStateAsync(token);
                context.RequestRefresh();
            });

            TestModeButtonItem AddAction(string key, string label, string text,
                Func<CancellationToken, UniTask> action, bool openPage = false) =>
                page.AddItem<TestModeButtonItem>(key)
                    .SetLabel(label)
                    .SetButtonText(text)
                    .OnClick(() => RunActionAsync(context, action, openPage).Forget(Debug.LogException));
        }

        private static async UniTask RunActionAsync(TestModeModuleContext context,
            Func<CancellationToken, UniTask> action, bool openPage)
        {
            if (context?.IsActive != true) return;
            await action(context.CancellationToken);
            if (openPage && context.IsActive) GameEntry.TestMode?.Hide();
        }

        private static string FormatStatus(SeasonPassSnapshot snapshot)
        {
            if (!snapshot.IsActive) return "档期未开放";
            return snapshot.IsUnlocked ? "开放" : $"第 {snapshot.UnlockLevel} 关解锁";
        }

        private static string FormatProgress(SeasonPassSnapshot snapshot) =>
            snapshot.IsBasePassCompleted ? $"满档 {snapshot.Tiers.Count} / {snapshot.Charge}"
                : $"目标 {snapshot.CurrentTier} / {snapshot.Charge}";

        private static string FormatBank(SeasonPassSnapshot snapshot) =>
            $"{snapshot.BonusBankTier} 档 · {snapshot.BonusBankTokens}/{snapshot.BonusBankRequiredTokens} · " +
            (snapshot.IsBonusBankUnlocked ? "已开通" : "未开通");
    }
}
#endif
