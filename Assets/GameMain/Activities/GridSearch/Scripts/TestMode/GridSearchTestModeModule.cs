#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using System;
using System.Globalization;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace Lokas.Activities.GridSearch
{
    /// <summary>GridSearch 专属测试页：选择期次与关卡直接开局，并可重置持久化进度。</summary>
    public sealed class GridSearchTestModeModule : ITestModeModule
    {
        private const int MaxTestPickaxes = 9999;
        private readonly GridSearchActivityModule m_GridSearch;

        public GridSearchTestModeModule(GridSearchActivityModule mining)
        {
            m_GridSearch = mining ?? throw new ArgumentNullException(nameof(mining));
        }

        public string OwnerId => GridSearchActivityModule.Id;
        public string PageName => "格子探索";
        public string ModuleName => "Progress";
        public int Order => 115;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            GridSearchBoardSnapshot snapshot = m_GridSearch.GetTestSnapshot();
            int currentEventId = snapshot?.EventId ?? m_GridSearch.Config.ScheduleConfig.EventId;
            int currentStepId = snapshot?.StepId ?? 1;
            int currentPickaxes = snapshot?.PickaxeCount ?? 99;

            page.AddItem<TestModeInfoItem>("GridSearchProgress")
                .SetLabel("格子探索进度")
                .SetValueGetter(() => FormatProgress(m_GridSearch.GetTestSnapshot()));

            TestModeDropdownItem eventSelector = page.AddItem<TestModeDropdownItem>("GridSearchEvent");
            eventSelector.SetLabel("事件")
                .SetOptions(new[] { "Event 1", "Event 2" })
                .SetValue(Mathf.Clamp(currentEventId - 1, 0, 1));

            TestModeIntStepperItem stepSelector = page.AddItem<TestModeIntStepperItem>("GridSearchStep");
            stepSelector.SetLabel("阶段")
                .SetRange(1, 5)
                .SetValue(currentStepId)
                .SetNotifyOnStepButtonOrInputEnd(true);

            TestModeIntStepperItem pickaxeSelector = page.AddItem<TestModeIntStepperItem>("GridSearchPickaxes");
            pickaxeSelector.SetLabel("镐子（立即）")
                .SetRange(0, MaxTestPickaxes)
                .SetValue(currentPickaxes)
                .SetNotifyOnStepButtonOrInputEnd(true);
            pickaxeSelector.OnValueChanged(value => SetPickaxeCount(value, context));

            page.AddItem<TestModeButtonItem>("OpenGridSearchStage")
                .SetLabel("格子探索关卡")
                .SetButtonText("打开所选关卡")
                .OnClick(() => OpenSelectedStage(eventSelector.Value + 1, stepSelector.Value, context));

            page.AddItem<TestModeButtonItem>("ResetGridSearchData")
                .SetLabel("格子探索数据")
                .SetButtonText("重置格子探索数据")
                .OnClick(() => ResetData(context));
        }

        private void OpenSelectedStage(int eventId, int stepId, TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            OpenSelectedStageAsync(eventId, stepId, context).Forget(Debug.LogException);
        }

        private async UniTask OpenSelectedStageAsync(int eventId, int stepId,
            TestModeModuleContext context)
        {
            await m_GridSearch.OpenTestStageAsync(eventId, stepId, context.CancellationToken);
            context.RequestRefresh();
        }

        private void SetPickaxeCount(int pickaxeCount, TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            m_GridSearch.SetTestPickaxeCount(pickaxeCount);
        }

        private void ResetData(TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            ResetDataAsync(context).Forget(Debug.LogException);
        }

        private async UniTask ResetDataAsync(TestModeModuleContext context)
        {
            await m_GridSearch.ResetTestStateAsync(context.CancellationToken);
            context.RequestRefresh();
        }

        private static bool IsActive(TestModeModuleContext context) =>
            context != null && context.IsActive;

        private static string FormatProgress(GridSearchBoardSnapshot snapshot)
        {
            if (snapshot == null) return "Not initialized";
            return string.Concat(
                "Event ", snapshot.EventId.ToString(CultureInfo.InvariantCulture),
                " / Step ", snapshot.StepId.ToString(CultureInfo.InvariantCulture),
                " / Pickaxes ", snapshot.PickaxeCount.ToString(CultureInfo.InvariantCulture),
                " / Cells ", snapshot.OpenCellIds.Count.ToString(CultureInfo.InvariantCulture),
                " / Gems ", snapshot.CollectedGemIds.Count.ToString(CultureInfo.InvariantCulture));
        }
    }
}
#endif
