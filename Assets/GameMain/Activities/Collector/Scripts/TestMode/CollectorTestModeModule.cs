#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using System;
using System.Globalization;
using Cysharp.Threading.Tasks;
using Lokas;
using UnityEngine;

namespace Lokas.Activities.Collector
{
    /// <summary>Collector 专属测试页：模拟目标游戏通关事实，验证首页与任务列表刷新。</summary>
    public sealed class CollectorTestModeModule : ITestModeModule
    {
        private const int MaxSimulatedTiles = 999;

        private readonly CollectorActivityModule m_Collector;
        private readonly string m_SessionId = "collector-debug-" + Guid.NewGuid().ToString("N");
        private long m_Sequence;

        public CollectorTestModeModule(CollectorActivityModule collector)
        {
            m_Collector = collector ?? throw new ArgumentNullException(nameof(collector));
        }

        public string OwnerId => CollectorActivityModule.Id;
        public string PageName => "收集活动";
        public string ModuleName => "Progress";
        public int Order => 105;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            page.AddItem<TestModeInfoItem>("CollectorProgress")
                .SetLabel("收集进度")
                .SetValueGetter(() => FormatProgress(m_Collector.GetSnapshot()));

            TestModeIntStepperItem tiles = page.AddItem<TestModeIntStepperItem>("SimulateTileCount");
            tiles.SetLabel("模拟本局消除数量")
                .SetRange(1, MaxSimulatedTiles)
                .SetValue(10)
                .SetNotifyOnStepButtonOrInputEnd(true);

            TestModeButtonItem simulate = page.AddItem<TestModeButtonItem>("SimulateTileCollection")
                .SetLabel("收集进度")
                .SetButtonText("模拟消除 10 个")
                .OnClick(() => SimulateCollection(tiles.Value, context));
            tiles.OnValueChanged(value => simulate.SetButtonText($"模拟消除 {value} 个"));

            page.AddItem<TestModeButtonItem>("ResetCollectorData")
                .SetLabel("收集器数据")
                .SetButtonText("重置收集器数据")
                .OnClick(() => ResetCollectorData(context));
        }

        private void SimulateCollection(int count, TestModeModuleContext context)
        {
            if (!IsActive(context)) return;

            string gameId = m_Collector.GetTestModeGameId();
            if (string.IsNullOrWhiteSpace(gameId))
            {
                Debug.LogWarning("[CollectorTestMode] Collector has no registered game source.");
                return;
            }

            GameMode gameMode = GameEntry.GameManager?.PrimaryGameMode ?? GameMode.None;
            string levelId = (GameEntry.SubGames?.Get(gameMode)?.CurrentLevel ?? 0)
                .ToString(CultureInfo.InvariantCulture);
            long sequence = ++m_Sequence;
            string factId = string.Concat(m_SessionId, ":", sequence.ToString(CultureInfo.InvariantCulture));
            var completion = new ActivityLevelCompletedFact(factId, gameId, m_SessionId, sequence,
                DateTimeOffset.UtcNow, levelId, won: true);
            m_Collector.RecordClearedTiles(new ActivityTilesClearedFact(completion,
                Mathf.Clamp(count, 1, MaxSimulatedTiles)));
            context.RequestRefresh();
        }

        private void ResetCollectorData(TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            m_Collector.ResetTestStateAsync().Forget(Debug.LogException);
            context.RequestRefresh();
        }

        private static bool IsActive(TestModeModuleContext context) =>
            context != null && context.IsActive;

        private static string FormatProgress(CollectorSnapshot snapshot)
        {
            if (snapshot == null) return string.Empty;
            string current = snapshot.CurrentTask == null
                ? "Complete"
                : string.Concat("Tier ", snapshot.CurrentTask.Tier.ToString(CultureInfo.InvariantCulture));
            return string.Concat(snapshot.CollectedCount.ToString(CultureInfo.InvariantCulture), "/",
                snapshot.TargetCount.ToString(CultureInfo.InvariantCulture), "  ", current);
        }
    }
}
#endif
