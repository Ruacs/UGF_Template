#if UNITY_EDITOR || DEVELOPMENT_BUILD || ENABLE_TEST_MODE
using System;
using System.Collections.Generic;
using System.Globalization;
using Cysharp.Threading.Tasks;
using Lokas;
using UnityEngine;

namespace Lokas.Activities.StageChallenge
{
    /// <summary>Stage Challenge 专属测试页：切换 5/7 步模式并驱动跳跃、淘汰和失败流程。</summary>
    public sealed class StageChallengeTestModeModule : ITestModeModule
    {
        private const int FiveStepEventId = 2;
        private const int SevenStepEventId = 1;
        private const int MaxSimulatedWins = 7;

        private readonly StageChallengeActivityModule m_StageChallenge;
        private readonly string m_SessionId = "stage-challenge-debug-" + Guid.NewGuid().ToString("N");
        private long m_Sequence;

        public StageChallengeTestModeModule(StageChallengeActivityModule stageChallenge)
        {
            m_StageChallenge = stageChallenge ?? throw new ArgumentNullException(nameof(stageChallenge));
        }

        public string OwnerId => StageChallengeActivityModule.Id;
        public string PageName => "闯关挑战";
        public string ModuleName => "Progress";
        public int Order => 120;

        public void Build(TestModePage page, TestModeModuleContext context)
        {
            StageChallengeSnapshot snapshot = m_StageChallenge.GetSnapshot();

            page.AddItem<TestModeInfoItem>("StageChallengeState")
                .SetLabel("闯关挑战状态")
                .SetValueGetter(() => FormatState(m_StageChallenge.GetSnapshot()));

            page.AddItem<TestModeInfoItem>("StageChallengeProgress")
                .SetLabel("闯关挑战进度")
                .SetValueGetter(() => FormatProgress(m_StageChallenge.GetSnapshot()));

            TestModeDropdownItem mode = page.AddItem<TestModeDropdownItem>("StageChallengeMode");
            mode.SetLabel("挑战模式")
                .SetOptions(new[] { "5 Steps (Event 2)", "7 Steps (Event 1)" })
                .SetValue(snapshot.EventId == SevenStepEventId ? 1 : 0);

            page.AddItem<TestModeButtonItem>("ApplyStageChallengeMode")
                .SetLabel("挑战模式")
                .SetButtonText("应用模式并重置")
                .OnClick(() => ApplyMode(mode.Value, context));

            page.AddItem<TestModeButtonItem>("OpenStageChallengeMain")
                .SetLabel("闯关挑战界面")
                .SetButtonText("打开主页")
                .OnClick(() => OpenMainPage(context));

            page.AddItem<TestModeButtonItem>("JoinStageChallenge")
                .SetLabel("闯关挑战入口")
                .SetButtonText("加入/清空间隔")
                .OnClick(() => Join(context));

            TestModeIntStepperItem wins = page.AddItem<TestModeIntStepperItem>("StageChallengeWinCount");
            wins.SetLabel("模拟胜场数")
                .SetRange(1, MaxSimulatedWins)
                .SetValue(1)
                .SetNotifyOnStepButtonOrInputEnd(true);

            TestModeButtonItem simulateWins = page.AddItem<TestModeButtonItem>("SimulateStageChallengeWins")
                .SetLabel("闯关挑战进度")
                .SetButtonText("模拟+1胜")
                .OnClick(() => SimulateWins(wins.Value, context));
            wins.OnValueChanged(value => simulateWins.SetButtonText($"Simulate +{value} Wins"));

            page.AddItem<TestModeButtonItem>("SimulateStageChallengeLoss")
                .SetLabel("闯关挑战失败")
                .SetButtonText("模拟失败")
                .OnClick(() => SimulateLoss(context));

            page.AddItem<TestModeButtonItem>("ResetStageChallengeData")
                .SetLabel("闯关挑战数据")
                .SetButtonText("重置当前模式")
                .OnClick(() => ResetData(context));
        }

        private void ApplyMode(int option, TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            int eventId = option == 1 ? SevenStepEventId : FiveStepEventId;
            ApplyModeAsync(eventId, context).Forget(Debug.LogException);
        }

        private async UniTask ApplyModeAsync(int eventId, TestModeModuleContext context)
        {
            await m_StageChallenge.SetTestEventAsync(eventId);
            context.RequestRefresh();
        }

        private void OpenMainPage(TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            m_StageChallenge.OpenMainAsync(context.CancellationToken).Forget(Debug.LogException);
        }

        private void Join(TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            JoinAsync(context).Forget(Debug.LogException);
        }

        private async UniTask JoinAsync(TestModeModuleContext context)
        {
            await m_StageChallenge.JoinTestAsync();
            context.RequestRefresh();
        }

        private void SimulateWins(int count, TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            SimulateWinsAsync(Mathf.Clamp(count, 1, MaxSimulatedWins), context).Forget(Debug.LogException);
        }

        private async UniTask SimulateWinsAsync(int count, TestModeModuleContext context)
        {
            StageChallengeSnapshot snapshot = m_StageChallenge.GetSnapshot();
            if (snapshot.CurrentProgress >= snapshot.StepCount) return;
            if (!snapshot.IsJoined)
            {
                await m_StageChallenge.JoinTestAsync();
                snapshot = m_StageChallenge.GetSnapshot();
            }

            string gameId = m_StageChallenge.GetTestModeGameId();
            if (string.IsNullOrWhiteSpace(gameId))
            {
                Debug.LogWarning("[StageChallengeTestMode] Stage Challenge has no registered game source.");
                return;
            }

            int remaining = snapshot.StepCount - snapshot.CurrentProgress;
            var facts = new List<ActivityLevelCompletedFact>(Mathf.Min(count, remaining));
            for (int index = 0; index < Mathf.Min(count, remaining); index++)
            {
                long sequence = ++m_Sequence;
                string factId = string.Concat(m_SessionId, ":",
                    sequence.ToString(CultureInfo.InvariantCulture));
                facts.Add(new ActivityLevelCompletedFact(factId, gameId, m_SessionId, sequence,
                    DateTimeOffset.UtcNow, sequence.ToString(CultureInfo.InvariantCulture), won: true));
            }
            m_StageChallenge.ProcessTestFacts(facts);
            context.RequestRefresh();
        }

        private void SimulateLoss(TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            SimulateLossAsync(context).Forget(Debug.LogException);
        }

        private async UniTask SimulateLossAsync(TestModeModuleContext context)
        {
            StageChallengeSnapshot snapshot = m_StageChallenge.GetSnapshot();
            if (!snapshot.IsJoined) await m_StageChallenge.JoinTestAsync();
            string gameId = m_StageChallenge.GetTestModeGameId();
            if (string.IsNullOrWhiteSpace(gameId)) return;

            long sequence = ++m_Sequence;
            var facts = new List<ActivityLevelCompletedFact>
            {
                new ActivityLevelCompletedFact(
                    string.Concat(m_SessionId, ":", sequence.ToString(CultureInfo.InvariantCulture)),
                    gameId, m_SessionId, sequence, DateTimeOffset.UtcNow, "loss", won: false)
            };
            m_StageChallenge.ProcessTestFacts(facts);
            context.RequestRefresh();
        }

        private void ResetData(TestModeModuleContext context)
        {
            if (!IsActive(context)) return;
            ResetDataAsync(context).Forget(Debug.LogException);
        }

        private async UniTask ResetDataAsync(TestModeModuleContext context)
        {
            await m_StageChallenge.ResetTestStateAsync();
            context.RequestRefresh();
        }

        private static bool IsActive(TestModeModuleContext context) => context != null && context.IsActive;

        private static string FormatState(StageChallengeSnapshot snapshot)
        {
            if (snapshot == null) return string.Empty;
            return string.Concat(snapshot.State.ToString(), snapshot.IsJoined ? " / Joined" : " / Not Joined",
                snapshot.IsFailed ? " / Failed" : string.Empty,
                snapshot.HasPendingProgress ? " / Animation Pending" : string.Empty);
        }

        private static string FormatProgress(StageChallengeSnapshot snapshot)
        {
            if (snapshot == null) return string.Empty;
            return string.Concat("Event ", snapshot.EventId.ToString(CultureInfo.InvariantCulture), " / ",
                snapshot.StepCount.ToString(CultureInfo.InvariantCulture), " steps / progress ",
                snapshot.CurrentProgress.ToString(CultureInfo.InvariantCulture), "/",
                snapshot.StepCount.ToString(CultureInfo.InvariantCulture), " / users ",
                snapshot.CurrentUserCount.ToString(CultureInfo.InvariantCulture), "/",
                snapshot.JoinedUserCount.ToString(CultureInfo.InvariantCulture), " / shown ",
                snapshot.LastPresentedProgress.ToString(CultureInfo.InvariantCulture));
        }
    }
}
#endif
