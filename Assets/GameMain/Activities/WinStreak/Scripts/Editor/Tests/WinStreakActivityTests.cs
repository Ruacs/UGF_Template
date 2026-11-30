using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using Lokas.Activities.WinStreak.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Lokas.Activities.WinStreak.Editor.Tests
{
    public sealed class WinStreakActivityTests
    {
        private const string RootPath = "Assets/GameMain/Activities/WinStreak";
        private const string ConfigPath = RootPath + "/ScriptableObjects/Config/WinStreakDefault.asset";
        private const string DefinitionPath = RootPath + "/ScriptableObjects/Registry/WinStreakActivityDefinition.asset";
        private const string MainPrefabPath = RootPath + "/UI/WinStreakMainUIPanel.prefab";
        private const string TowerPrefabPath = RootPath + "/UI/TowerMainView.prefab";
        private readonly List<UnityEngine.Object> m_TestAssets = new List<UnityEngine.Object>();

        [Test]
        public void CloseButtonRemainsInteractableWhileAnimationLocksTheRestOfThePage()
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath));
            try
            {
                var panel = instance.GetComponent<WinStreakMainUIPanel>();
                var data = new SerializedObject(panel);
                var close = (Button)data.FindProperty("m_CloseButton").objectReferenceValue;
                var details = (Button)data.FindProperty("m_DetailsButton").objectReferenceValue;
                var setInteraction = typeof(WinStreakMainUIPanel).GetMethod("SetPageInteraction", BindingFlags.Instance | BindingFlags.NonPublic);
                setInteraction.Invoke(panel, new object[] { false });
                Assert.That(instance.GetComponent<CanvasGroup>().interactable, Is.False);
                Assert.That(instance.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
                Assert.That(close.IsInteractable(), Is.True, "Animation locks must leave the exit usable.");
                Assert.That(details.IsInteractable(), Is.False, "Other page actions remain locked.");
                setInteraction.Invoke(panel, new object[] { true });
                Assert.That(close.IsInteractable(), Is.True);
                Assert.That(details.IsInteractable(), Is.True);
                Assert.That(close.GetComponent<CanvasGroup>().ignoreParentGroups, Is.False,
                    "Restore normal parent interaction rules when the animation lock ends.");
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        public static IEnumerator VerifyCloseButtonInPlayMode()
        {
            Assert.That(Application.isPlaying, Is.True);
            yield return WaitForRuntime(() => GameEntry.UI != null && EventSystem.current != null &&
                ActivityPageRegistry.TryGetPage(WinStreakActivityModule.Id, WinStreakPageKeys.Main, out _));
            WinStreakMainUIPanel Page() => (WinStreakMainUIPanel)UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.WinStreakMainUIPanel);
            WinStreakDetailUIPanel Rules() => (WinStreakDetailUIPanel)UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.WinStreakDetailUIPanel);
            bool RulesReady()
            {
                var rules = Rules();
                if (rules == null || !rules.Visible) return false;
                var opening = (Tween)typeof(UGuiForm).GetField("_openTween",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rules);
                return opening == null || !opening.IsActive() || opening.IsComplete();
            }
            Assert.That(Page(), Is.Null, "Do not replace the player's page.");
            Assert.That(Rules(), Is.Null);
            var fixture = new WinStreakActivityTests();
            var config = fixture.CreateConfig();
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var rewards = new Rewards();
            var ui = new GameFrameworkActivityUI(new ActivityScope("ws-close-playmode", WinStreakActivityModule.Id,
                999990, new[] { "WS-close-isolated" }));
            var context = new Context(clock, storage, facts, rewards, ui);
            var module = new WinStreakActivityModule(config, new[] { "WS-close-isolated" });
            object Field(object target, string name) => target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
            Button CloseButton() => (Button)Field(Page(), "m_CloseButton");
            string output = Path.GetFullPath("Library/WinStreakClose-20261118");
            Directory.CreateDirectory(output);
            var checks = new List<string>();
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                module.MarkTutorialComplete();
                for (int n = 1; n <= 2; n++)
                    facts.Publish(Fact("close-win-" + n, "WS-close-isolated", n, clock.UtcNow, true));
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible &&
                    (float)Field(Page(), "m_AnimatedProgress") > .01f);
                var page = Page();
                Assert.That((bool)Field(page, "m_IsAnimatingProgress"), Is.True);
                Assert.That(page.GetComponent<CanvasGroup>().interactable, Is.False);
                Assert.That(((Button)Field(page, "m_DetailsButton")).IsInteractable(), Is.False);
                ClickRuntimeButton(CloseButton());
                Assert.That(Field(page, "m_ProgressTween"), Is.Null);
                yield return WaitForRuntime(() => Page() == null);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(2));
                checks.Add("Pointer click closes during progress animation; other actions stay locked and pending progress stays unacknowledged.");

                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                Assert.That((float)Field(Page(), "m_AnimatedProgress"), Is.Zero.Within(.001f));
                yield return WaitForRuntime(() => module.GetSnapshot().LastCheckedProgress == 2);
                ClickRuntimeButton(CloseButton());
                yield return WaitForRuntime(() => Page() == null);
                checks.Add("Reopening replays pending progress; pointer click closes normally after the animation.");

                module.ShutdownAsync().GetAwaiter().GetResult();
                context = new Context(clock, new Storage(), new Facts(), rewards, ui);
                module = new WinStreakActivityModule(config, new[] { "WS-close-isolated" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(RulesReady);
                var ruleContinue = (Button)typeof(RulesUIPanel).GetField("m_ContinueButton",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Rules());
                ClickRuntimeButton(ruleContinue);
                yield return WaitForRuntime(() => Rules() == null && Page() != null &&
                    (bool)Field(Page(), "m_IsPlayingTutorialScroll"));
                Assert.That(Page().GetComponent<CanvasGroup>().interactable, Is.False);
                ClickRuntimeButton(CloseButton());
                yield return WaitForRuntime(() => Page() == null);
                Assert.That(module.GetSnapshot().IsTutorialComplete, Is.False);
                checks.Add("Pointer click closes during the first-entry tower tour without acknowledging an unfinished tutorial.");

                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(RulesReady);
                ruleContinue = (Button)typeof(RulesUIPanel).GetField("m_ContinueButton",
                    BindingFlags.Instance | BindingFlags.NonPublic).GetValue(Rules());
                ClickRuntimeButton(ruleContinue);
                yield return WaitForRuntime(() => Rules() == null && module.GetSnapshot().IsTutorialComplete);
                ClickRuntimeButton(CloseButton());
                yield return WaitForRuntime(() => Page() == null);
                Assert.That(rewards.Grants, Is.Zero);
                checks.Add("Interrupted tutorial reopens and finishes correctly; closing remains usable; reward requests remain zero.");
            }
            finally
            {
                ui.CloseAllAsync().GetAwaiter().GetResult();
                module.ShutdownAsync().GetAwaiter().GetResult();
                fixture.TearDown();
            }
            File.WriteAllLines(Path.Combine(output, "verified.txt"), checks);
            Debug.Log("[WinStreak close PlayMode] Passed " + checks.Count + " pointer-click scenarios.");
        }

        private static void ClickRuntimeButton(Button button)
        {
            Assert.That(button.gameObject.activeInHierarchy && button.IsInteractable(), Is.True,
                "The visible button must accept actual pointer clicks, including CanvasGroup rules.");
            Canvas.ForceUpdateCanvases();
            Vector3 center = ((RectTransform)button.transform).TransformPoint(((RectTransform)button.transform).rect.center);
            var pointer = new PointerEventData(EventSystem.current)
            {
                button = PointerEventData.InputButton.Left,
                position = RectTransformUtility.WorldToScreenPoint(GameEntry.UI.UICamera, center)
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits.Count, Is.GreaterThan(0));
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject), Is.SameAs(button.gameObject),
                "No transparent overlay or higher window may intercept this button.");
            ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
        }

        /// <summary>Exercises the real GF open/cover/reveal/close lifecycle without using player activity storage or grants.</summary>
        public static IEnumerator VerifyProgressInPlayMode()
        {
            Assert.That(Application.isPlaying, Is.True);
            yield return WaitForRuntime(() => GameEntry.UI != null &&
                ActivityPageRegistry.TryGetPage(WinStreakActivityModule.Id, WinStreakPageKeys.Main, out _));
            Assert.That(UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.WinStreakMainUIPanel), Is.Null);
            Assert.That(UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.WinStreakDetailUIPanel), Is.Null);
            var fixture = new WinStreakActivityTests();
            var config = fixture.CreateConfig();
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var rewards = new Rewards();
            var ui = new GameFrameworkActivityUI(new ActivityScope("ws01-playmode", WinStreakActivityModule.Id,
                999992, new[] { "WS01-isolated" }));
            var context = new Context(clock, storage, facts, rewards, ui);
            var module = new WinStreakActivityModule(config, new[] { "WS01-isolated" });
            string output = Path.GetFullPath("Library/ActivityFlowPlayMode-20261116");
            Directory.CreateDirectory(output);
            var checks = new List<string>();
            object Field(object target, string name) => target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
            WinStreakMainUIPanel Page() => (WinStreakMainUIPanel)UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.WinStreakMainUIPanel);
            WinStreakDetailUIPanel Rules() => (WinStreakDetailUIPanel)UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.WinStreakDetailUIPanel);
            PromptUIPanel ToastHost() => GameEntry.UI.GetUIForm(UIFormId.PromptUIPanel) as PromptUIPanel;
            float Displayed() => (float)Field(Page(), "m_AnimatedProgress");
            void Win(int number) => facts.Publish(Fact("ws01-runtime-" + number, "WS01-isolated", number, clock.UtcNow, true));
            bool openToastHost = ToastHost() == null;
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                module.MarkTutorialComplete();
                // Warm the actual rules resource so its loading time cannot outlast the short progress tween.
                module.OpenRulesAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Rules() != null && Rules().Visible);
                Rules().Close(false);
                yield return WaitForRuntime(() => Rules() == null);

                if (openToastHost) PromptUIPanel.ShowToast("Win Streak progress test", 0.1f);
                yield return WaitForRuntime(() => ToastHost() != null && ToastHost().Visible);
                Win(1);
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                var panel = Page();
                Assert.That(Field(panel, "m_Module"), Is.SameAs(module));
                var entrance = (Tween)Field(panel, "m_OpeningTween");
                Assert.That(entrance != null && entrance.IsActive() && !entrance.IsComplete(), Is.True);
                Assert.That(Displayed(), Is.Zero.Within(.001f));
                Assert.That(((Tween)Field(panel, "m_ProgressTween")).IsPlaying(), Is.False);
                Win(2);
                Assert.That((int)Field(panel, "m_AnimationTargetProgress"), Is.EqualTo(2));
                while (entrance.IsActive() && !entrance.IsComplete())
                {
                    Assert.That(Displayed(), Is.Zero.Within(.001f));
                    Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);
                    yield return null;
                }
                checks.Add("Progress stays at 0 through the actual entrance; queued wins coalesce to target 2.");
                yield return WaitForRuntime(() => Displayed() > .01f);
                Assert.That(ToastHost().Depth, Is.GreaterThan(panel.Depth));
                Assert.That(ToastHost().GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
                Assert.That(panel.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f).Within(.001f));
                Assert.That(Displayed(), Is.LessThan(2f));
                checks.Add("The higher, persistent toast host does not block the progress animation.");
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "ws01-visible-progress.png"));
                yield return null;

                module.OpenRulesAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Rules() != null &&
                    !((Tween)Field(panel, "m_ProgressTween")).IsPlaying());
                Assert.That(Rules().UIForm.UIGroup.Name, Is.Not.EqualTo(panel.UIForm.UIGroup.Name),
                    "Exercise the production Dialog-over-Default grouping.");
                float held = Displayed();
                Assert.That(held, Is.LessThan(2f));
                Assert.That(((Tween)Field(panel, "m_ProgressTween")).IsPlaying(), Is.False);
                Assert.That(Field(panel, "m_SwimSoundSerial"), Is.Null);
                yield return RuntimeDelay(.8f);
                Assert.That(Displayed(), Is.EqualTo(held).Within(.001f));
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);
                Rules().Close(false);
                yield return WaitForRuntime(() => Rules() == null);
                yield return WaitForRuntime(() => Field(panel, "m_SwimSoundSerial") != null);
                yield return WaitForRuntime(() => module.GetSnapshot().LastCheckedProgress == 2);
                Assert.That(Displayed(), Is.EqualTo(2f).Within(.001f));
                checks.Add("A Dialog-group rules popup pauses Default-group progress and loop audio for 0.8 seconds; closing it resumes both and acknowledges 2.");
                panel.Close(false);
                yield return WaitForRuntime(() => Page() == null);

                Win(3);
                Win(4);
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                panel = Page();
                Assert.That(Displayed(), Is.EqualTo(2f).Within(.001f));
                yield return WaitForRuntime(() => Displayed() > 2.01f);
                float beforeRetarget = Displayed();
                Assert.That(beforeRetarget, Is.LessThan(4f));
                Win(5);
                Assert.That(Displayed(), Is.EqualTo(beforeRetarget).Within(.001f), "A new target must start from the currently rendered marker.");
                Assert.That((int)Field(panel, "m_AnimationTargetProgress"), Is.EqualTo(5));
                panel.Close();
                Assert.That(Field(panel, "m_ProgressTween"), Is.Null, "Stop progress at the start of the close animation.");
                yield return WaitForRuntime(() => Page() == null);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(2));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(5));
                checks.Add("New progress retargets without jumping; closing mid-animation retains the last confirmed value 2.");

                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new WinStreakActivityModule(config, new[] { "WS01-isolated" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(2), "Loading the reached checkpoint must not consume its pending presentation.");
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                Assert.That(Displayed(), Is.EqualTo(2f).Within(.001f));
                yield return WaitForRuntime(() => module.GetSnapshot().LastCheckedProgress == 5);
                Assert.That(Displayed(), Is.EqualTo(5f).Within(.001f));
                ScreenCapture.CaptureScreenshot(Path.Combine(output, "ws01-replayed-checkpoint.png"));
                yield return RuntimeDelay(.15f);
                checks.Add("Reload preserves pending checkpoint progress; the registered page visibly replays 2 to 5.");
                Page().Close(false);
                yield return WaitForRuntime(() => Page() == null);

                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                Assert.That(Field(Page(), "m_ProgressTween"), Is.Null);
                yield return RuntimeDelay(.8f);
                Assert.That(Field(Page(), "m_ProgressTween"), Is.Null);
                Assert.That(Displayed(), Is.EqualTo(5f).Within(.001f));
                Assert.That(rewards.Grants, Is.Zero);
                checks.Add("Reopening without new progress does not replay; no reward requests were made.");
            }
            finally
            {
                ui.CloseAllAsync().GetAwaiter().GetResult();
                if (openToastHost && ToastHost() is PromptUIPanel toastHost) toastHost.Close(false);
                module.ShutdownAsync().GetAwaiter().GetResult();
                fixture.TearDown();
            }
            File.WriteAllLines(Path.Combine(output, "ws01-verified.txt"), checks);
            Debug.Log("[WS-01 PlayMode] Passed " + checks.Count + " registered-page scenarios; memory storage only.");
        }

        private static IEnumerator WaitForRuntime(Func<bool> condition)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, "WS-01 runtime page condition timed out.");
        }

        private static IEnumerator RuntimeDelay(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object asset in m_TestAssets)
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
            m_TestAssets.Clear();
        }

        [Test]
        public void LossWarningRequiresOpenUnlockedParticipationAndRecordsThisFailure()
        {
            var config = CreateConfig(resetOnLoss: true);
            var clock = new Clock(); var facts = new Facts();
            var module = new WinStreakActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default).GetAwaiter().GetResult();
                Assert.That(module.HasLossWarning, Is.False);
                module.JoinAsync().GetAwaiter().GetResult();
                Assert.That(module.HasLossWarning, Is.False, "No progress can be lost immediately after joining.");
                facts.Publish(Fact("warning-win", "Game", 1, clock.UtcNow, true));
                Assert.That(module.HasLossWarning, Is.True);
                facts.Publish(Fact("warning-loss", "Game", 2, clock.UtcNow, false));
                Assert.That(module.HasLossWarning, Is.False);
                Assert.That(module.LastLossFactId, Is.EqualTo("warning-loss"));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.Zero);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(1));
                clock.UtcNow = config.EndUtc;
                Assert.That(module.HasLossWarning, Is.False);
                Assert.That(module.GetEntries(), Is.Empty);
                facts.Publish(Fact("closed-loss", "Game", 3, clock.UtcNow, false));
                Assert.That(module.LastLossFactId, Is.EqualTo("warning-loss"));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void WinsAccumulateWithoutCheckpointResetAndLossKeepsReachedRewards()
        {
            Clock clock = new Clock();
            Storage storage = new Storage();
            Facts facts = new Facts();
            Rewards rewards = new Rewards();
            WinStreakActivityModule module = new WinStreakActivityModule(CreateConfig(resetOnLoss: true),
                new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, storage, facts, rewards), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().State, Is.EqualTo(WinStreakActivityState.ReadyToJoin));
                Assert.That(module.JoinAsync().GetAwaiter().GetResult(), Is.True);

                facts.Publish(Fact("other", "Other", 1, clock.UtcNow, won: true));
                facts.Publish(Fact("win-1", "Game", 2, clock.UtcNow, won: true));
                facts.Publish(Fact("win-1", "Game", 2, clock.UtcNow, won: true));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(1));

                facts.Publish(Fact("win-2", "Game", 3, clock.UtcNow, won: true));
                facts.Publish(Fact("win-3", "Game", 4, clock.UtcNow, won: true));
                WinStreakSnapshot accumulated = module.GetSnapshot();
                Assert.That(accumulated.CurrentProgress, Is.EqualTo(3),
                    "Crossing checkpoint 2 must not reset the current cumulative streak.");
                Assert.That(accumulated.BestProgress, Is.EqualTo(3));
                Assert.That(accumulated.MaxCheckpointIndex, Is.EqualTo(0));
                Assert.That(accumulated.Checkpoints[0].IsReached, Is.True);

                facts.Publish(Fact("loss", "Game", 5, clock.UtcNow, won: false));
                WinStreakSnapshot afterLoss = module.GetSnapshot();
                Assert.That(afterLoss.CurrentProgress, Is.EqualTo(2));
                Assert.That(afterLoss.BestProgress, Is.EqualTo(3));
                Assert.That(afterLoss.Checkpoints[0].IsReached, Is.True,
                    "A loss keeps progress at the last earned checkpoint.");

                facts.Publish(Fact("win-4", "Game", 6, clock.UtcNow, won: true));
                facts.Publish(Fact("win-5", "Game", 7, clock.UtcNow, won: true));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(4));
                Assert.That(module.ClaimAsync(2).GetAwaiter().GetResult().Status,
                    Is.EqualTo(ActivityRewardStatus.Granted));
                Assert.That(module.ClaimAsync(2).GetAwaiter().GetResult().Status,
                    Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
                Assert.That(module.GetSnapshot().RewardReceiveProgress, Is.EqualTo(2));
                Assert.That(rewards.Grants, Is.EqualTo(1));
                Assert.That(storage.Payload, Does.Contain("win-5"));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StateRoundTripPreservesProgressBestReachedAndClaimedCheckpoint(bool legacyLossSave)
        {
            WinStreakActivityConfig config = CreateConfig(resetOnLoss: true);
            Clock clock = new Clock();
            Storage storage = new Storage();
            Rewards rewards = new Rewards();
            Facts firstFacts = new Facts();
            WinStreakActivityModule first = new WinStreakActivityModule(config, new[] { "Game" });
            first.InitializeAsync(new Context(clock, storage, firstFacts, rewards), default).GetAwaiter().GetResult();
            first.JoinAsync().GetAwaiter().GetResult();
            firstFacts.Publish(Fact("persist-1", "Game", 1, clock.UtcNow, true));
            firstFacts.Publish(Fact("persist-2", "Game", 2, clock.UtcNow, true));
            first.ClaimAsync(2).GetAwaiter().GetResult();
            Assert.That(first.GetSnapshot().IsTutorialComplete, Is.False);
            first.MarkTutorialComplete();
            Assert.That(first.GetSnapshot().IsTutorialComplete, Is.True);
            first.ShutdownAsync().GetAwaiter().GetResult();
            if (legacyLossSave)
                storage.Payload = storage.Payload.Replace("\"currentProgress\":2", "\"currentProgress\":0");

            WinStreakActivityModule restored = new WinStreakActivityModule(config, new[] { "Game" });
            try
            {
                restored.InitializeAsync(new Context(clock, storage, new Facts(), rewards), default)
                    .GetAwaiter().GetResult();
                WinStreakSnapshot snapshot = restored.GetSnapshot();
                Assert.That(snapshot.IsJoined, Is.True);
                Assert.That(snapshot.CurrentProgress, Is.EqualTo(2));
                Assert.That(snapshot.BestProgress, Is.EqualTo(2));
                Assert.That(snapshot.Checkpoints[0].IsReached, Is.True);
                Assert.That(snapshot.Checkpoints[0].IsClaimed, Is.True);
                Assert.That(snapshot.RewardReceiveProgress, Is.EqualTo(2));
                Assert.That(snapshot.IsTutorialComplete, Is.True,
                    "The first-entry rules and reward tour must only run once per activity state.");
            }
            finally
            {
                restored.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase(0, false, 0)]
        [TestCase(8, false, 8)]
        [TestCase(9, true, 8)]
        [TestCase(15, true, 8)]
        [TestCase(16, false, 16)]
        public void LossWarningAndRollbackUseTheLastReachedCheckpoint(int progress, bool warning, int floor)
        {
            var config = CreateConfig();
            var serialized = new SerializedObject(config);
            var checkpoints = serialized.FindProperty("m_Checkpoints");
            checkpoints.GetArrayElementAtIndex(0).FindPropertyRelative("m_Checkpoint").intValue = 8;
            checkpoints.GetArrayElementAtIndex(1).FindPropertyRelative("m_Checkpoint").intValue = 16;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var clock = new Clock();
            var facts = new Facts();
            var module = new WinStreakActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                for (int win = 1; win <= progress; win++)
                    facts.Publish(Fact("checkpoint-win-" + win, "Game", win, clock.UtcNow, true));
                Assert.That(module.HasLossWarning, Is.EqualTo(warning));
                if (warning) Assert.That(module.GetSnapshot().NextCheckpoint.Checkpoint, Is.EqualTo(16));
                facts.Publish(Fact("checkpoint-loss", "Game", progress + 1, clock.UtcNow, false));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(floor));
                Assert.That(module.HasLossWarning, Is.False);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void HomeCheckpointOpensOnceAfterActualPresentationAcrossReload()
        {
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var ui = new UI();
            var context = new Context(clock, storage, facts, new Rewards(), ui);
            var module = new WinStreakActivityModule(CreateConfig(), new[] { "Game" });
            var open = BindHomeCheckpointOpen(module);
            ActivityUiOpenStatus Open() => open(default).GetAwaiter().GetResult().Status;
            bool ConfirmShown()
            {
                object args = ui.LastRequest.Arguments;
                return (bool)args.GetType().GetMethod("TryConfirmShown").Invoke(args, null);
            }

            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("before-first", "Game", 1, clock.UtcNow, true));
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Unavailable));

                facts.Publish(Fact("first-checkpoint", "Game", 2, clock.UtcNow, true));
                facts.Publish(Fact("before-loss", "Game", 3, clock.UtcNow, true));
                facts.Publish(Fact("after-first-loss", "Game", 4, clock.UtcNow, false));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(2));
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);
                ui.OpenStatus = ActivityUiOpenStatus.Failed;
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Failed));
                ui.OpenStatus = ActivityUiOpenStatus.Opened;
                using (var owner = new CancellationTokenSource())
                {
                    Assert.That(open(owner.Token).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityUiOpenStatus.Opened));
                    owner.Cancel();
                    Assert.That(ConfirmShown(), Is.False);
                }

                module.ShutdownAsync().GetAwaiter().GetResult();
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Opened));
                Assert.That(ui.LastRequest.PageKey, Is.EqualTo(WinStreakPageKeys.Main));
                Assert.That(ConfirmShown(), Is.True);
                Assert.That(ConfirmShown(), Is.False);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero,
                    "Opening the page must not acknowledge an unfinished animation.");
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Unavailable));

                module.ShutdownAsync().GetAwaiter().GetResult();
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Unavailable));
                module.AddProgress(2);
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Unavailable));
                module.AddProgress(1);
                Assert.That(module.GetSnapshot().IsComplete, Is.True);
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Opened));
                Assert.That(ConfirmShown(), Is.True);
                Assert.That(Open(), Is.EqualTo(ActivityUiOpenStatus.Unavailable));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        private static Func<CancellationToken, UniTask<ActivityUiOpenResult>> BindHomeCheckpointOpen(
            WinStreakActivityModule module)
        {
            var method = typeof(WinStreakActivityModule).GetMethod("OpenPendingHomeCheckpointAsync",
                BindingFlags.Instance | BindingFlags.NonPublic);
            return (Func<CancellationToken, UniTask<ActivityUiOpenResult>>)method.CreateDelegate(
                typeof(Func<CancellationToken, UniTask<ActivityUiOpenResult>>), module);
        }

        [Test]
        public void ProgressRemainsUncheckedUntilTheUiAcknowledgesItsAnimation()
        {
            Clock clock = new Clock();
            Storage storage = new Storage();
            Facts facts = new Facts();
            WinStreakActivityConfig config = CreateConfig();
            WinStreakActivityModule module = new WinStreakActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, storage, facts, new Rewards()), default)
                    .GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("unchecked-1", "Game", 1, clock.UtcNow, true));

                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(1));
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero,
                    "Winning records the new progress but must leave it pending for the next UI animation.");

                module.MarkProgressChecked(1);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(1));

                facts.Publish(Fact("unchecked-2", "Game", 2, clock.UtcNow, true));
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(2));
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(1));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void ReloadRetainsUnseenCheckpointProgressUntilPresentationCompletes()
        {
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var config = CreateConfig();
            var module = new WinStreakActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, storage, facts, new Rewards()), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("unseen-checkpoint-1", "Game", 1, clock.UtcNow, true));
                facts.Publish(Fact("unseen-checkpoint-2", "Game", 2, clock.UtcNow, true));
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new WinStreakActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, storage, new Facts(), new Rewards()), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(2));
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero,
                    "Reaching a protected checkpoint must not acknowledge an unseen animation on reload.");
                module.MarkProgressChecked(2);
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new WinStreakActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, storage, new Facts(), new Rewards()), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(2));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ProgressWaitsForEntrancePausesUnderCoverAndKeepsInterruptedProgressPending(bool interrupt)
        {
            var clock = new Clock();
            var facts = new Facts();
            var module = new WinStreakActivityModule(CreateConfig(), new[] { "Game" });
            GameObject instance = null;
            Tween opening = null;
            Tween closing = null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                module.MarkTutorialComplete();
                facts.Publish(Fact("entrance-1", "Game", 1, clock.UtcNow, true));
                instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath));
                ((RectTransform)instance.transform).sizeDelta = new Vector2(1080, 1600);
                var panel = instance.GetComponent<WinStreakMainUIPanel>();
                object Call(string name, params object[] args) => typeof(WinStreakMainUIPanel).GetMethod(name, flags).Invoke(panel, args);
                void Set(string name, object value) => typeof(WinStreakMainUIPanel).GetField(name, flags).SetValue(panel, value);
                Tween Progress() => (Tween)typeof(WinStreakMainUIPanel).GetField("m_ProgressTween", flags).GetValue(panel);
                Call("ResolveBindings");
                Call("PrepareContent");
                Set("m_Module", module);
                float entrance = 0;
                opening = DOTween.To(() => entrance, value => entrance = value, 1, .6f).SetAutoKill(false).Pause();
                Set("m_OpeningTween", opening);
                Call("BindTowerSegments", module.GetSnapshot(), 0f);
                Call("RebuildTowerLayout");
                Call("CacheCharacterProgressOffset", module.GetSnapshot());
                // Drive the actual sequence with an unfinished entrance; no Editor lifecycle is simulated.
                Call("StartProgressAnimation", 0f, 1);
                Tween first = Progress();
                Assert.That(first.IsPlaying(), Is.False);
                Call("TryPlayVisibleAnimations");
                Assert.That(first.IsPlaying(), Is.False);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);

                // A newer target replaces the waiting animation without consuming either update.
                facts.Publish(Fact("entrance-2", "Game", 2, clock.UtcNow, true));
                Call("CancelProgressAnimation", false);
                Call("StartProgressAnimation", 0f, 2);
                Tween progress = Progress();
                Assert.That(progress.IsPlaying(), Is.False);
                opening.Complete();
                Call("TryPlayVisibleAnimations");
                Assert.That(progress.IsPlaying(), Is.True);
                progress.Goto(progress.Duration() * .25f, andPlay: true);
                float held = progress.Elapsed();
                Call("OnCover");
                Assert.That(progress.IsPlaying(), Is.False);
                Call("TryPlayVisibleAnimations");
                Assert.That(progress.Elapsed(), Is.EqualTo(held));
                Assert.That(progress.IsPlaying(), Is.False);
                Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);

                if (interrupt)
                {
                    closing = (Tween)Call("OnCloseUIAnimation");
                    // DOTween may recycle the killed sequence as the closing animation.
                    Assert.That(Progress(), Is.Null);
                    Assert.That(module.GetSnapshot().LastCheckedProgress, Is.Zero);
                    Assert.That(module.GetSnapshot().CurrentProgress, Is.EqualTo(2));
                }
                else
                {
                    // OnReveal also refreshes the model; keep this EditMode fixture on its live sequence.
                    Set("m_IsCovered", false);
                    Call("TryPlayVisibleAnimations");
                    Assert.That(progress.IsPlaying(), Is.True);
                    progress.Complete(withCallbacks: true);
                    Assert.That(module.GetSnapshot().LastCheckedProgress, Is.EqualTo(2));
                }
            }
            finally
            {
                opening?.Kill();
                closing?.Kill();
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void EntryRoutesToStartMainAndEndPages()
        {
            Clock clock = new Clock();
            UI ui = new UI();
            WinStreakActivityConfig config = CreateConfig();
            WinStreakActivityModule module = new WinStreakActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), new Facts(), new Rewards(), ui), default)
                    .GetAwaiter().GetResult();
                module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(WinStreakPageKeys.Start));
                module.JoinAsync().GetAwaiter().GetResult();
                module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(WinStreakPageKeys.Main));
                clock.UtcNow = config.EndUtc.AddMinutes(1);
                module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(WinStreakPageKeys.End));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void InstalledEvent2MatchesAnalyzedCheckpointsAndRewards()
        {
            WinStreakActivityConfig config = AssetDatabase.LoadAssetAtPath<WinStreakActivityConfig>(ConfigPath);
            Assert.That(config, Is.Not.Null);
            Assert.DoesNotThrow(config.ValidateConfiguration);
            Assert.That(config.EventId, Is.EqualTo(2));
            Assert.That(config.UnlockLevel, Is.EqualTo(40));
            Assert.That(config.ProgressPerWin, Is.EqualTo(1));
            Assert.That(config.ResetOnLoss, Is.True);
            Assert.That(config.Checkpoints.Select(item => item.Checkpoint),
                Is.EqualTo(new[] { 2, 5, 8, 16, 24, 36, 48, 70 }));
            Assert.That(config.Checkpoints.Select(item => item.RewardId),
                Is.EqualTo(new[] { 5001, 5002, 5003, 5005, 5006, 5007, 5010, 5012 }));
            Assert.That(config.Checkpoints[0].Rewards[0].RequestAmount, Is.EqualTo(300));
            Assert.That(config.Checkpoints[1].Rewards[0].GrantMode, Is.EqualTo(RewardGrantMode.UnlimitedUse));
            Assert.That(config.Checkpoints[1].Rewards[0].RequestAmount, Is.EqualTo(900));
            Assert.That(config.Checkpoints[7].Rewards.Count, Is.EqualTo(5));
            Assert.That(config.Checkpoints[7].Rewards.Last().RequestAmount, Is.EqualTo(3600));
        }

        [TestCase(1, 5)]
        [TestCase(1, 12)]
        [TestCase(2, 5)]
        [TestCase(3, 5)]
        public void MainPanelClaimPresentationMatchesCurrentContentRewardAndDoesNotReplay(int eventId, int checkpoint)
        {
            var config = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<WinStreakActivityConfig>(ConfigPath));
            m_TestAssets.Add(config);
            config.SetInstallationData(2, "claim-content-test", "Claim Test", "STREAK",
                1789430000, 1789433600, 0, 1, true, false, config.GetCheckpoints(2));
            config.WeeklySchedule.Enabled = false;
            config.ContentSelection.Enabled = true;
            config.ContentSelection.Rules = new[] { new ActivityContentRule { EventIds = new[] { eventId } } };
            var clock = new Clock();
            var facts = new Facts();
            var rewards = new Rewards();
            var module = new WinStreakActivityModule(config, new[] { "Game" }, () => 1);
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                for (int win = 1; win <= checkpoint; win++)
                    facts.Publish(Fact("claim-content-" + win, "Game", win, clock.UtcNow, true));
                var snapshot = module.GetSnapshot();
                Assert.That(snapshot.EventId, Is.EqualTo(eventId));
                var expected = snapshot.Checkpoints.Single(item => item.Checkpoint == checkpoint);
                Assert.That(expected.CanClaim, Is.True);

                instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath));
                var panel = instance.GetComponent<WinStreakMainUIPanel>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(WinStreakMainUIPanel).GetMethod("ResolveBindings", flags).Invoke(panel, null);
                typeof(WinStreakMainUIPanel).GetMethod("PrepareContent", flags).Invoke(panel, null);
                typeof(WinStreakMainUIPanel).GetField("m_Module", flags).SetValue(panel, module);
                object presenter = typeof(WinStreakMainUIPanel).GetField("m_ClaimPresentation", flags).GetValue(panel);
                RewardClaimData shown = null;
                int presentations = 0;
                presenter.GetType().GetField("m_Show", flags).SetValue(presenter, (Func<RewardClaimData, int?>)(data =>
                {
                    shown = data;
                    presentations++;
                    return null;
                }));
                var claim = typeof(WinStreakMainUIPanel).GetMethod("ClaimAsync", flags);
                ((UniTask)claim.Invoke(panel, new object[] { checkpoint })).GetAwaiter().GetResult();

                Assert.That(shown, Is.Not.Null, "A checkpoint unique to the current content must still show its reward.");
                var closeButton = (Button)new SerializedObject(panel).FindProperty("m_CloseButton").objectReferenceValue;
                Assert.That(shown.PropTarget, Is.SameAs(closeButton.transform), "Props land on the Win Streak page's own close button.");
                Assert.That(shown.ChestStyle, Is.SameAs(expected.Reward.ChestStyle));
                Assert.That(shown.Items.Count, Is.EqualTo(expected.Rewards.Count));
                Assert.That(rewards.LastRequest.Items.Count, Is.EqualTo(expected.Rewards.Count));
                for (int index = 0; index < expected.Rewards.Count; index++)
                {
                    RewardEntry entry = expected.Rewards[index];
                    Assert.That(shown.Items[index].Reward, Is.SameAs(entry));
                    Assert.That(rewards.LastRequest.Items[index].ResourceKey, Is.EqualTo(entry.ResourceKey));
                    Assert.That(rewards.LastRequest.Items[index].Unit, Is.EqualTo(entry.Unit));
                    Assert.That(rewards.LastRequest.Items[index].Amount, Is.EqualTo(entry.RequestAmount));
                }
                Assert.That(module.GetSnapshot().Checkpoints.Single(item => item.Checkpoint == checkpoint).IsClaimed, Is.True);
                if (eventId == 1 && checkpoint == 5)
                    Assert.That(shown.Items.Any(item => item.Reward.ResourceKey == TimedRewardSaveData.UnlimitedLifeKey), Is.False,
                        "Event 1 checkpoint 5 grants Extra Move, not the default content's 15 minutes of life.");
                else
                    Assert.That(shown.Items.Single(item => item.Reward.ResourceKey == TimedRewardSaveData.UnlimitedLifeKey).Amount,
                        Is.EqualTo(900));

                ((UniTask)claim.Invoke(panel, new object[] { checkpoint })).GetAwaiter().GetResult();
                Assert.That(rewards.Grants, Is.EqualTo(1));
                Assert.That(presentations, Is.EqualTo(1), "Already granted rewards must not replay their presentation.");
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void RegistrationAndPrefabUseReusableTowerRowsAndBackgroundLayer()
        {
            WinStreakActivityDefinition definition =
                AssetDatabase.LoadAssetAtPath<WinStreakActivityDefinition>(DefinitionPath);
            Assert.That(definition, Is.Not.Null);
            Assert.That(definition.ModuleId, Is.EqualTo(WinStreakActivityModule.Id));
            Assert.That(definition.Pages.Select(page => page.UIFormId), Is.EqualTo(new[]
            {
                UIFormIdRanges.WinStreakStartPage,
                UIFormIdRanges.WinStreakMain,
                UIFormIdRanges.WinStreakDetails,
                UIFormIdRanges.WinStreakEndPage
            }));
            Assert.That(definition.Pages.All(page => page.AssetName.EndsWith("UIPanel", StringComparison.Ordinal)),
                Is.True);

            AssertPanel<WinStreakStartUIPanel>(RootPath + "/UI/WinStreakStartUIPanel.prefab");
            AssertPanel<WinStreakMainUIPanel>(MainPrefabPath);
            AssertPanel<WinStreakDetailUIPanel>(RootPath + "/UI/WinStreakDetailUIPanel.prefab");
            AssertPanel<WinStreakEndUIPanel>(RootPath + "/UI/WinStreakEndUIPanel.prefab");

            GameObject main = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            WinStreakMainUIPanel panel = main.GetComponent<WinStreakMainUIPanel>();
            SerializedObject serialized = new SerializedObject(panel);
            Transform content = serialized.FindProperty("m_CheckpointContent").objectReferenceValue as Transform;
            Assert.That(content, Is.Not.Null);
            VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
            Assert.That(layout, Is.Not.Null);
            Assert.That(content.GetComponent<ContentSizeFitter>(), Is.Not.Null);
            Assert.That(layout.spacing, Is.Zero,
                "Tower segments meet at their edges; content-wide spacing caused cross-row overlap.");
            WinStreakCheckpointRowView rowTemplate = serialized.FindProperty("m_CheckpointRowTemplate")
                .objectReferenceValue as WinStreakCheckpointRowView;
            Assert.That(rowTemplate, Is.Not.Null);
            Assert.That(rowTemplate.Type, Is.EqualTo(TowerType.Main));
            Assert.That(rowTemplate.GetComponent<LayoutElement>(), Is.Not.Null);
            SerializedObject rowData = new SerializedObject(rowTemplate);
            Assert.That(rowData.FindProperty("m_UsePrefabLayout"), Is.Null);
            Assert.That(rowData.FindProperty("m_TowerTypeDatas"), Is.Null,
                "Separate prefabs own their layout; binding must not need a type-position table.");
            foreach (string field in new[] { "m_TopRowTemplate", "m_BottomRowTemplate" })
            {
                var template = serialized.FindProperty(field).objectReferenceValue as WinStreakCheckpointRowView;
                Assert.That(template, Is.Not.Null);
                Assert.That(template, Is.Not.SameAs(rowTemplate));
                Assert.That(new SerializedObject(template).FindProperty("m_ChestView").objectReferenceValue, Is.Not.Null);
            }
            Assert.That(layout.reverseArrangement, Is.True);
            Assert.That(rowData.FindProperty("m_StageBoxRT").objectReferenceValue, Is.Not.Null);
            Assert.That(rowData.FindProperty("m_CheckpointBadgeRT").objectReferenceValue, Is.Not.Null);
            Assert.That(rowData.FindProperty("m_ProgressTrackRT").objectReferenceValue, Is.Not.Null);
            Assert.That(rowData.FindProperty("m_ProgressFill").objectReferenceValue, Is.TypeOf<Image>());
            Assert.That(rowData.FindProperty("m_Chest").objectReferenceValue, Is.TypeOf<Image>());
            Assert.That(rowData.FindProperty("m_ClaimedState").objectReferenceValue, Is.TypeOf<GameObject>());
            Assert.That(rowData.FindProperty("m_ChestView").objectReferenceValue, Is.TypeOf<RewardChestView>());
            ScrollRect checkpointScroll = serialized.FindProperty("m_CheckpointScroll").objectReferenceValue as ScrollRect;
            Assert.That(checkpointScroll, Is.Not.Null);
            Assert.That(checkpointScroll.viewport.Find("BackgroundLayer"), Is.Not.Null,
                "BackgroundLayer is kept as a sibling of the scrolling content for parallax movement.");
            Image viewportGraphic = checkpointScroll.viewport.GetComponent<Image>();
            Mask viewportMask = checkpointScroll.viewport.GetComponent<Mask>();
            Assert.That(viewportGraphic, Is.Not.Null);
            Assert.That(viewportMask, Is.Not.Null);
            Assert.That(viewportMask.showMaskGraphic, Is.False);

            string uiForm = File.ReadAllText("Assets/GameMain/DataTables/UIForm.txt");
            Assert.That(uiForm, Does.Contain($"{UIFormIdRanges.WinStreakStartPage}\tWinStreak报名页面\tWinStreakStartUIPanel"));
            Assert.That(uiForm, Does.Contain($"{UIFormIdRanges.WinStreakEndPage}\tWinStreak结束页面\tWinStreakEndUIPanel"));
        }

        [Test]
        public void CheckpointRowPopulatesRewardTooltipFromConfiguredRewards()
        {
            WinStreakActivityModule module = new WinStreakActivityModule(CreateConfig(), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), new Rewards()), default)
                    .GetAwaiter().GetResult();
                WinStreakCheckpointSnapshot checkpoint = module.GetSnapshot().Checkpoints[0];
                instance = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(TowerPrefabPath));
                WinStreakCheckpointRowView row = instance.GetComponent<WinStreakCheckpointRowView>();

                row.Bind(checkpoint, currentProgress: 0, segmentStart: 1, segmentEnd: 2, claimAction: null);

                RewardTooltipView tooltip = row.GetComponentInChildren<RewardTooltipView>(true);
                Assert.That(tooltip, Is.Not.Null);
                Assert.That(tooltip.IsVisible, Is.False, "Binding must not open previews.");
                Button chestButton = row.GetComponentInChildren<RewardChestView>(true).GetComponent<Button>();
                chestButton.onClick.Invoke();
                Assert.That(tooltip.IsVisible, Is.True);
                Assert.That(tooltip.GetComponentsInChildren<RewardItemView>(true)
                        .Count(item => item.gameObject.activeSelf),
                    Is.EqualTo(checkpoint.Rewards.Count));
                Assert.That(tooltip.GetComponentsInChildren<TMP_Text>(true)
                        .Any(label => label.gameObject.activeInHierarchy && label.text.Contains("x10")),
                    Is.True, "The reward amount must be bound into the visible tooltip item.");

                chestButton.onClick.Invoke();
                Assert.That(tooltip.IsVisible, Is.False, "A second click closes the preview.");
                chestButton.onClick.Invoke();
                row.Bind(checkpoint, 0, 1, 2, null);
                Assert.That(tooltip.IsVisible, Is.False, "Rebinding clears the previous reward preview.");
                tooltip.HideImmediate();
                tooltip.Show(checkpoint.Rewards);
                Assert.That(tooltip.IsVisible, Is.True,
                    "The existing transient tooltip API must remain available for reward chests.");
                tooltip.Hide();
                Assert.That(tooltip.IsVisible, Is.False);
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase("Top")]
        [TestCase("Main")]
        [TestCase("Bottom")]
        public void SeparateTowerPrefabsKeepAuthoredLayoutDuringBinding(string type)
        {
            var module = new WinStreakActivityModule(CreateConfig(), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), new Rewards()), default)
                    .GetAwaiter().GetResult();
                instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(
                    RootPath + "/UI/Tower" + type + "View.prefab"));
                var row = instance.GetComponent<WinStreakCheckpointRowView>();
                var data = new SerializedObject(row);
                var stage = (RectTransform)data.FindProperty("m_StageBoxRT").objectReferenceValue;
                var badge = (RectTransform)data.FindProperty("m_CheckpointBadgeRT").objectReferenceValue;
                var track = (RectTransform)data.FindProperty("m_ProgressTrackRT").objectReferenceValue;
                var wall = (Image)data.FindProperty("m_Tower").objectReferenceValue;
                Sprite authoredSprite = wall.sprite;
                stage.anchoredPosition += new Vector2(19f, 37f);
                badge.anchoredPosition += new Vector2(11f, 23f);
                track.sizeDelta += new Vector2(0f, 29f);
                Vector2 stagePosition = stage.anchoredPosition;
                Vector2 badgePosition = badge.anchoredPosition;
                Vector2 trackSize = track.sizeDelta;
                for (int refresh = 0; refresh < 2; refresh++)
                {
                    if (type == "Bottom") row.BindBottom(2, refresh);
                    else row.Bind(module.GetSnapshot().Checkpoints[0], refresh, 2, 5, null);
                }
                Assert.That(stage.anchoredPosition, Is.EqualTo(stagePosition));
                Assert.That(badge.anchoredPosition, Is.EqualTo(badgePosition));
                Assert.That(track.sizeDelta, Is.EqualTo(trackSize));
                Assert.That(wall.sprite, Is.SameAs(authoredSprite));
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void TowerChestUsesRewardStyleAndSwitchesOnlyAfterClaim()
        {
            var config = CreateConfig();
            var style = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<RewardChestStyleSO>(
                "Assets/GameMain/ScriptableObjects/Reward/Chests/Chest_Common.asset"));
            m_TestAssets.Add(style);
            Assert.That(style.ClosedSprite, Is.Not.Null);
            Assert.That(style.OpenedSprite, Is.Not.Null);
            config.Checkpoints[0].Reward.ConfigureEntries(config.Checkpoints[0].Rewards, style);
            var clock = new Clock();
            var facts = new Facts();
            var module = new WinStreakActivityModule(config, new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default)
                    .GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(TowerPrefabPath));
                var row = instance.GetComponent<WinStreakCheckpointRowView>();
                var data = new SerializedObject(row);
                Assert.That(data.FindProperty("m_ChestSprites"), Is.Null);
                var chest = (Image)data.FindProperty("m_Chest").objectReferenceValue;
                WinStreakCheckpointSnapshot locked = module.GetSnapshot().Checkpoints[0];
                row.Bind(locked, 0, 2, 5, null);
                Assert.That(chest.sprite, Is.SameAs(style.ClosedSprite));
                facts.Publish(Fact("chest-1", "Game", 1, clock.UtcNow, true));
                facts.Publish(Fact("chest-2", "Game", 2, clock.UtcNow, true));
                row.Bind(module.GetSnapshot().Checkpoints[0], 2, 2, 5, null);
                Assert.That(chest.sprite, Is.SameAs(style.ClosedSprite), "Reached is still an unopened reward.");
                Assert.That(module.ClaimAsync(2).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
                row.Bind(module.GetSnapshot().Checkpoints[0], 2, 2, 5, null);
                Assert.That(chest.sprite, Is.SameAs(style.OpenedSprite));
                row.Bind(locked, 0, 2, 5, null);
                Assert.That(chest.sprite, Is.SameAs(style.ClosedSprite), "Rebinding a pooled row resets its chest image.");
                var styleData = new SerializedObject(style);
                styleData.FindProperty("m_OpenedSprite").objectReferenceValue = null;
                styleData.ApplyModifiedPropertiesWithoutUndo();
                row.Bind(module.GetSnapshot().Checkpoints[0], 2, 2, 5, null);
                Assert.That(chest.sprite, Is.SameAs(style.ClosedSprite), "Styles without an open image retain the closed image.");
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void MainPanelBuildsConfiguredRowsAndUpdatesEachLocalSegmentProgress()
        {
            Clock clock = new Clock();
            Facts facts = new Facts();
            UI ui = new UI();
            WinStreakActivityModule module = new WinStreakActivityModule(CreateConfig(), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards(), ui), default)
                    .GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("panel-1", "Game", 1, clock.UtcNow, true));
                facts.Publish(Fact("panel-2", "Game", 2, clock.UtcNow, true));
                facts.Publish(Fact("panel-3", "Game", 3, clock.UtcNow, true));
                facts.Publish(Fact("panel-4", "Game", 4, clock.UtcNow, true));

                instance = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath));
                WinStreakMainUIPanel panel = instance.GetComponent<WinStreakMainUIPanel>();
                // Keep this scrolling fixture independent of the prefab's editor preview size.
                ((RectTransform)instance.transform).sizeDelta = new Vector2(1080f, 1600f);
                var fixtureScroll = instance.GetComponentInChildren<ScrollRect>(true);
                ((RectTransform)fixtureScroll.content.Find("Character")).anchoredPosition = new Vector2(342f, 162f);
                FieldInfo moduleField = typeof(WinStreakMainUIPanel).GetField("m_Module",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo refresh = typeof(WinStreakMainUIPanel).GetMethod("Refresh",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo resolveBindings = typeof(WinStreakMainUIPanel).GetMethod("ResolveBindings",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo prepareContent = typeof(WinStreakMainUIPanel).GetMethod("PrepareContent",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo cacheBackground = typeof(WinStreakMainUIPanel).GetMethod("CacheBackgroundPosition",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo applyParallax = typeof(WinStreakMainUIPanel).GetMethod("ApplyBackgroundParallax",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo applyAnimatedProgress = typeof(WinStreakMainUIPanel).GetMethod("ApplyAnimatedProgress",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo setPageInteraction = typeof(WinStreakMainUIPanel).GetMethod("SetPageInteraction",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo startProgressAnimation = typeof(WinStreakMainUIPanel).GetMethod("StartProgressAnimation",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo beginFirstEntryTutorial = typeof(WinStreakMainUIPanel).GetMethod(
                    "BeginFirstEntryTutorial", BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo characterField = typeof(WinStreakMainUIPanel).GetField("m_Character",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo characterOffsetField = typeof(WinStreakMainUIPanel).GetField("m_CharacterPositionOffset",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo progressTweenField = typeof(WinStreakMainUIPanel).GetField("m_ProgressTween",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo tutorialTweenField = typeof(WinStreakMainUIPanel).GetField("m_TutorialTween",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo isAnimatingField = typeof(WinStreakMainUIPanel).GetField("m_IsAnimatingProgress",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(moduleField, Is.Not.Null);
                Assert.That(refresh, Is.Not.Null);
                Assert.That(resolveBindings, Is.Not.Null);
                Assert.That(prepareContent, Is.Not.Null);
                Assert.That(cacheBackground, Is.Not.Null);
                Assert.That(applyParallax, Is.Not.Null);
                Assert.That(applyAnimatedProgress, Is.Not.Null);
                Assert.That(setPageInteraction, Is.Not.Null);
                Assert.That(startProgressAnimation, Is.Not.Null);
                Assert.That(beginFirstEntryTutorial, Is.Not.Null);
                Assert.That(characterField, Is.Not.Null);
                Assert.That(characterOffsetField, Is.Not.Null);
                Assert.That(progressTweenField, Is.Not.Null);
                Assert.That(tutorialTweenField, Is.Not.Null);
                Assert.That(isAnimatingField, Is.Not.Null);
                resolveBindings.Invoke(panel, null);
                prepareContent.Invoke(panel, null);
                cacheBackground.Invoke(panel, null);
                moduleField.SetValue(panel, module);
                refresh.Invoke(panel, null);

                SerializedObject panelData = new SerializedObject(panel);
                Transform content = panelData.FindProperty("m_CheckpointContent").objectReferenceValue as Transform;
                Assert.That(content, Is.Not.Null);
                Assert.That(content.GetComponent<VerticalLayoutGroup>().childControlHeight, Is.True,
                    "Runtime setup must apply each cloned row's preferred height without editing the prefab.");
                WinStreakCheckpointRowView[] rows = content.GetComponentsInChildren<WinStreakCheckpointRowView>(false);
                Assert.That(rows.Length, Is.EqualTo(3));
                WinStreakCheckpointRowView top = content.Find("TowerTop").GetComponent<WinStreakCheckpointRowView>();
                WinStreakCheckpointRowView rowTwo = content.Find("TowerMain_2")
                    .GetComponent<WinStreakCheckpointRowView>();
                WinStreakCheckpointRowView bottom = content.Find("TowerBottom")
                    .GetComponent<WinStreakCheckpointRowView>();
                WinStreakCheckpointRowView topRow = content.Find("TowerTop")
                    .GetComponent<WinStreakCheckpointRowView>();
                Assert.That(top.Type, Is.EqualTo(TowerType.Top));
                Assert.That(rowTwo.Type, Is.EqualTo(TowerType.Main));
                Assert.That(bottom.Type, Is.EqualTo(TowerType.Bottom));
                Assert.That(content.Find("TowerWallLayer"), Is.Null);
                Assert.That(top.transform.GetSiblingIndex(), Is.GreaterThan(rowTwo.transform.GetSiblingIndex()),
                    "Upper checkpoint badges must cover the incoming track from the row below.");
                Assert.That(((RectTransform)top.transform).anchoredPosition.y,
                    Is.GreaterThan(((RectTransform)rowTwo.transform).anchoredPosition.y));
                Assert.That(top.SurfaceRect, Is.Not.Null);
                var topPlatform = (Image)new SerializedObject(top).FindProperty("m_Tower").objectReferenceValue;
                Assert.That(top.SurfaceRect.GetSiblingIndex(), Is.LessThan(topPlatform.transform.GetSiblingIndex()));
                Assert.That(top.SurfaceRect.IsChildOf(top.transform), Is.True);
                Assert.That(topPlatform.transform.IsChildOf(top.transform), Is.True);
                int[] siblingOrder = rows.Select(row => row.transform.GetSiblingIndex()).ToArray();
                refresh.Invoke(panel, null);
                Assert.That(rows.Select(row => row.transform.GetSiblingIndex()), Is.EqualTo(siblingOrder),
                    "Repeated binding must preserve row drawing order.");
                Assert.That(content.Find("Character").GetSiblingIndex(), Is.EqualTo(content.childCount - 1),
                    "The character stays in front after refreshing or reusing the page.");

                Button topClaimButton = new SerializedObject(topRow)
                    .FindProperty("m_ClaimButton").objectReferenceValue as Button;
                Assert.That(topClaimButton, Is.Not.Null);
                Assert.That(topClaimButton.gameObject.activeSelf, Is.False,
                    "An unreached checkpoint must not show its Claim button.");

                RewardTooltipView topTooltip = top.GetComponentInChildren<RewardTooltipView>(true);
                Assert.That(topTooltip, Is.Not.Null);
                Assert.That(topTooltip.IsVisible, Is.True);
                Assert.That(topTooltip.CanDismissByInput, Is.False);
                top.GetComponentInChildren<RewardChestView>(true).GetComponent<Button>().onClick.Invoke();
                Assert.That(topTooltip.IsVisible, Is.True);
                Assert.That(topTooltip.GetComponentsInChildren<RewardItemView>(true)
                        .Count(item => item.gameObject.activeSelf),
                    Is.EqualTo(module.GetSnapshot().Checkpoints.Last().Rewards.Count),
                    "The tooltip must create one visible reward item for every configured reward entry.");

                SerializedObject topData = new SerializedObject(top);
                RectTransform topTrack = topData.FindProperty("m_ProgressTrackRT").objectReferenceValue as RectTransform;
                Assert.That(topTrack.gameObject.activeSelf, Is.False,
                    "TowerTop is a terminal reward and must not expose an outgoing progress track.");

                SerializedObject bottomData = new SerializedObject(bottom);
                Image bottomFill = bottomData.FindProperty("m_ProgressFill").objectReferenceValue as Image;
                GameObject bottomClaimed = bottomData.FindProperty("m_ClaimedState").objectReferenceValue as GameObject;
                Assert.That(GetFillProgress(bottomFill), Is.EqualTo(1f).Within(0.001f),
                    "The base 1->2 segment is full once the cumulative count reaches 2.");
                Image rowFill = new SerializedObject(rowTwo).FindProperty("m_ProgressFill").objectReferenceValue as Image;
                Assert.That(bottomClaimed.activeSelf, Is.True,
                    "TowerBottom has no reward and its checkpoint marker is claimed by default.");
                Assert.That(GetFillProgress(rowFill), Is.EqualTo(2f / 3f).Within(0.001f),
                    "At 4 wins, the 2->5 segment is two of its three levels complete, not 4/5 global progress.");

                Button rowTwoClaimButton = new SerializedObject(rowTwo)
                    .FindProperty("m_ClaimButton").objectReferenceValue as Button;
                Assert.That(rowTwoClaimButton, Is.Not.Null);
                Assert.That(rowTwoClaimButton.gameObject.activeSelf, Is.True,
                    "A reached and claimable checkpoint must show its Claim button.");

                RectTransform character = characterField.GetValue(panel) as RectTransform;
                Assert.That(character, Is.Not.Null);
                applyAnimatedProgress.Invoke(panel, new object[] { 2f });
                float characterAtTwo = character.anchoredPosition.y;
                Assert.That(GetFillProgress(rowFill), Is.Zero.Within(0.001f));
                applyAnimatedProgress.Invoke(panel, new object[] { 3.5f });
                float characterAtThreePointFive = character.anchoredPosition.y;
                Assert.That(GetFillProgress(rowFill), Is.EqualTo(0.5f).Within(0.001f),
                    "Fill must interpolate continuously inside the current local segment.");
                applyAnimatedProgress.Invoke(panel, new object[] { 4f });
                Assert.That(characterAtThreePointFive, Is.GreaterThan(characterAtTwo));
                Assert.That(character.anchoredPosition.y, Is.GreaterThan(characterAtThreePointFive),
                    "Character must move from the same interpolated progress value as the fill.");

                characterOffsetField.SetValue(panel, Vector2.zero);
                applyAnimatedProgress.Invoke(panel, new object[] { 3f });
                Vector2 characterWithoutOffset = character.anchoredPosition;
                characterOffsetField.SetValue(panel, new Vector2(17f, 23f));
                applyAnimatedProgress.Invoke(panel, new object[] { 3f });
                Assert.That(character.anchoredPosition.x,
                    Is.EqualTo(characterWithoutOffset.x + 17f).Within(0.001f));
                Assert.That(character.anchoredPosition.y,
                    Is.EqualTo(characterWithoutOffset.y + 23f).Within(0.001f));
                characterOffsetField.SetValue(panel, Vector2.zero);

                applyAnimatedProgress.Invoke(panel, new object[] { 1.999f });
                float characterBeforeFirstCheckpoint = character.anchoredPosition.y;
                applyAnimatedProgress.Invoke(panel, new object[] { 2f });
                float characterAtFirstCheckpoint = character.anchoredPosition.y;
                applyAnimatedProgress.Invoke(panel, new object[] { 2.001f });
                float characterAfterFirstCheckpoint = character.anchoredPosition.y;
                Assert.That(Mathf.Abs(characterAtFirstCheckpoint - characterBeforeFirstCheckpoint),
                    Is.LessThan(2f), "Character must not skip the visual gap at the first checkpoint.");
                Assert.That(Mathf.Abs(characterAfterFirstCheckpoint - characterAtFirstCheckpoint),
                    Is.LessThan(2f), "Character must remain continuous after entering the next tower segment.");

                applyAnimatedProgress.Invoke(panel, new object[] { 4.999f });
                float characterBeforeTopCheckpoint = character.anchoredPosition.y;
                applyAnimatedProgress.Invoke(panel, new object[] { 5f });
                Assert.That(Mathf.Abs(character.anchoredPosition.y - characterBeforeTopCheckpoint),
                    Is.LessThan(2f), "Character must not jump when a main segment reaches TowerTop.");

                CanvasGroup pageGroup = panel.GetComponent<CanvasGroup>();
                setPageInteraction.Invoke(panel, new object[] { false });
                Assert.That(pageGroup.interactable, Is.False);
                Assert.That(pageGroup.blocksRaycasts, Is.True,
                    "The disabled page must still block input from reaching UI below it.");
                setPageInteraction.Invoke(panel, new object[] { true });
                Assert.That(pageGroup.interactable, Is.True);

                applyAnimatedProgress.Invoke(panel, new object[] { 2f });
                startProgressAnimation.Invoke(panel, new object[] { 2f, 4 });
                Assert.That(pageGroup.interactable, Is.False,
                    "Starting the Character/progress animation must lock page interaction.");
                Assert.That(isAnimatingField.GetValue(panel), Is.True);
                Tween progressTween = progressTweenField.GetValue(panel) as Tween;
                Assert.That(progressTween, Is.Not.Null);
                Assert.That(progressTween.Duration(includeLoops: false), Is.GreaterThan(0.45f),
                    "Scroll uses a longer duration than the 0.45-second Fill/Character tween.");
                progressTween.Complete(withCallbacks: true);
                Assert.That(pageGroup.interactable, Is.True);
                Assert.That(isAnimatingField.GetValue(panel), Is.False);
                Assert.That(GetFillProgress(rowFill), Is.EqualTo(2f / 3f).Within(0.001f));

                ScrollRect scroll = panelData.FindProperty("m_CheckpointScroll").objectReferenceValue as ScrollRect;
                Assert.That(scroll.verticalNormalizedPosition, Is.InRange(0f, 1f));
                Assert.That(scroll.verticalNormalizedPosition, Is.GreaterThan(0f),
                    "Opening the page must focus the current progress instead of always jumping to the bottom.");

                Assert.That(module.GetSnapshot().IsTutorialComplete, Is.False);
                beginFirstEntryTutorial.Invoke(panel, null);
                Assert.That(ui.LastPage, Is.EqualTo(WinStreakPageKeys.Details));
                Assert.That(pageGroup.interactable, Is.False,
                    "The main page stays locked while its first-entry rules are displayed.");
                Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(0.001f),
                    "Position at the tower top before showing rules, not after they disappear.");
                float rulesPosition = scroll.verticalNormalizedPosition;
                module.NotifyRulesPageClosed();
                Tween tutorialTween = tutorialTweenField.GetValue(panel) as Tween;
                Assert.That(tutorialTween, Is.Not.Null);
                Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(0.001f),
                    "The reward tour must begin at the top of the tower.");
                Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(rulesPosition).Within(0.001f));
                tutorialTween.Goto(tutorialTween.Duration(includeLoops: false) * 0.5f, andPlay: false);
                Assert.That(scroll.verticalNormalizedPosition, Is.InRange(0.001f, 0.999f));
                tutorialTween.Complete(withCallbacks: true);
                Assert.That(module.GetSnapshot().IsTutorialComplete, Is.True);
                Assert.That(pageGroup.interactable, Is.True);

                RectTransform background = panelData.FindProperty("m_BackgroundLayer").objectReferenceValue
                    as RectTransform;
                Assert.That(background, Is.Not.Null);
                ((RectTransform)content).anchoredPosition = Vector2.zero;
                applyParallax.Invoke(panel, null);
                Vector2 basePosition = background.anchoredPosition;
                ((RectTransform)content).anchoredPosition = Vector2.up * 120f;
                applyParallax.Invoke(panel, null);
                Assert.That(background.anchoredPosition.y,
                    Is.EqualTo(basePosition.y + 120f).Within(0.001f),
                    "The visible sea and island must move together, regardless of parallax speed.");
                ((RectTransform)content).anchoredPosition = Vector2.up * 10000f;
                applyParallax.Invoke(panel, null);
                RectTransform backgroundBottom = (RectTransform)panelData.FindProperty("m_BackgroundBottom").objectReferenceValue;
                float bottomY = scroll.viewport.InverseTransformPoint(backgroundBottom.TransformPoint(
                    new Vector3(0f, backgroundBottom.rect.yMin, 0f))).y;
                Assert.That(bottomY, Is.LessThanOrEqualTo(scroll.viewport.rect.yMin + 0.01f),
                    "Elastic overscroll must not expose the page underneath the background.");
                ((RectTransform)content).anchoredPosition = Vector2.zero;
                applyParallax.Invoke(panel, null);
                Assert.That(background.anchoredPosition, Is.EqualTo(basePosition),
                    "Returning to the top must not accumulate parallax drift.");
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase(1080f, 2400f)]
        [TestCase(1696f, 2400f)] // 2120x3000 with the project's CanvasScaler.
        public void BackgroundFollowsSeventyAndHundredNodeCountsWithoutEarlyClamping(float width, float height)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath));
            try
            {
                ((RectTransform)instance.transform).sizeDelta = new Vector2(width,height);
                var panel = instance.GetComponent<WinStreakMainUIPanel>();
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                object Call(string method, params object[] args) => typeof(WinStreakMainUIPanel).GetMethod(method,flags).Invoke(panel,args);
                Call("ResolveBindings"); Call("PrepareContent");
                var scroll = instance.GetComponentInChildren<ScrollRect>();
                var data = new SerializedObject(panel);
                var background = (RectTransform)data.FindProperty("m_BackgroundLayer").objectReferenceValue;
                var bottom = (RectTransform)data.FindProperty("m_BackgroundBottom").objectReferenceValue;
                int previousCount = 0;
                float previousHeight = 0f;
                float seventyHeight = 0f;
                foreach(int eventId in new[]{2,1,2})
                {
                    var config = ScriptableObject.CreateInstance<WinStreakActivityConfig>(); m_TestAssets.Add(config);
                    config.SetInstallationData(eventId,"background-test","Test","STREAK",1789430000,1789433600,0,1,true,false,
                        AssetDatabase.LoadAssetAtPath<WinStreakActivityConfig>(ConfigPath).GetCheckpoints(eventId));
                    var module = new WinStreakActivityModule(config,new[]{"Game"});
                    try
                    {
                        module.InitializeAsync(new Context(new Clock(),new Storage(),new Facts(),new Rewards()),default).GetAwaiter().GetResult();
                        module.JoinAsync().GetAwaiter().GetResult();
                        Assert.That(module.GetSnapshot().Checkpoints.Count,Is.EqualTo(eventId==1?12:8));
                        Call("BindTowerSegments",module.GetSnapshot(),0f); Call("RebuildTowerLayout");
                        float maxScroll = scroll.content.rect.height-scroll.viewport.rect.height;
                        Assert.That(maxScroll,Is.GreaterThan(3000f));
                        scroll.content.anchoredPosition=Vector2.up*(maxScroll-200f); Call("ApplyBackgroundParallax");
                        float previousY=background.anchoredPosition.y;
                        scroll.content.anchoredPosition=Vector2.up*(maxScroll-100f); Call("ApplyBackgroundParallax");
                        Assert.That(background.anchoredPosition.y-previousY,Is.EqualTo(62f).Within(.05f),"Deep parallax must remain 0.62 until the end.");
                        scroll.content.anchoredPosition=Vector2.up*maxScroll; Call("ApplyBackgroundParallax");
                        float bottomY=scroll.viewport.InverseTransformPoint(bottom.TransformPoint(new Vector3(0,bottom.rect.yMin,0))).y;
                        Assert.That(bottomY,Is.EqualTo(scroll.viewport.rect.yMin).Within(.05f));
                        int count=background.GetComponentsInChildren<Image>().Count(i=>i.name=="Main"||i.name.StartsWith("Middle_"));
                        float backgroundHeight = -bottom.anchoredPosition.y + bottom.rect.height;
                        if(eventId==1)
                        {
                            Assert.That(backgroundHeight,Is.GreaterThan(previousHeight));
                            Assert.That(count,Is.GreaterThanOrEqualTo(previousCount));
                        }
                        else if(seventyHeight > 0f) Assert.That(backgroundHeight,Is.EqualTo(seventyHeight).Within(.05f));
                        else seventyHeight=backgroundHeight;
                        previousHeight=backgroundHeight;
                        previousCount=count;
                        scroll.content.anchoredPosition=Vector2.zero; Call("ApplyBackgroundParallax");
                        Assert.That(background.anchoredPosition.y,Is.EqualTo(0f).Within(.01f));
                    }
                    finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        [Test]
        public void TowerVisualStylesCycleByOrdinalAndSupportOneOrNoEntries()
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(RootPath + "/UI/TowerMainView.prefab"));
            try
            {
                var row = instance.GetComponent<WinStreakCheckpointRowView>();
                var data = new SerializedObject(row);
                var normal = (Image)data.FindProperty("m_DefaultNode").objectReferenceValue;
                var claimed = ((GameObject)data.FindProperty("m_ClaimedState").objectReferenceValue).GetComponent<Image>();
                var stage = (Image)data.FindProperty("m_Stage").objectReferenceValue;
                row.SetVisualIndex(0);
                Assert.That(normal.sprite.name, Is.EqualTo("tower_progress_node_purple"));
                Assert.That(claimed.sprite.name, Is.EqualTo("tower_progress_node_blue"));
                row.SetVisualIndex(1);
                Assert.That(normal.sprite.name, Is.EqualTo("tower_progress_node_pink"));
                Assert.That(claimed.sprite.name, Is.EqualTo("tower_progress_node_green"));
                row.SetVisualIndex(2);
                Assert.That(normal.sprite.name, Is.EqualTo("tower_progress_node_purple"));

                Sprite authoredStage = stage.sprite;
                var stages = data.FindProperty("m_StageSprites");
                stages.arraySize = 2;
                stages.GetArrayElementAtIndex(0).objectReferenceValue = authoredStage;
                stages.GetArrayElementAtIndex(1).objectReferenceValue = normal.sprite;
                data.ApplyModifiedPropertiesWithoutUndo();
                row.SetVisualIndex(1);
                Assert.That(stage.sprite.name, Is.EqualTo("tower_progress_node_purple"));
                row.SetVisualIndex(2);
                Assert.That(stage.sprite, Is.SameAs(authoredStage));
                data.Update();
                data.FindProperty("m_NodeStyles").arraySize = 1;
                data.FindProperty("m_StageSprites").arraySize = 1;
                data.ApplyModifiedPropertiesWithoutUndo();
                row.SetVisualIndex(3);
                Assert.That(normal.sprite.name, Is.EqualTo("tower_progress_node_purple"));
                Assert.That(claimed.sprite.name, Is.EqualTo("tower_progress_node_blue"));
                Assert.That(stage.sprite, Is.SameAs(authoredStage));
                data.Update();
                data.FindProperty("m_NodeStyles").ClearArray();
                data.FindProperty("m_StageSprites").ClearArray();
                data.ApplyModifiedPropertiesWithoutUndo();
                row.SetVisualIndex(4);
                Assert.That(stage.sprite, Is.SameAs(authoredStage));
                Assert.That(stage.enabled, Is.True);
                row.BindBottom(2, 1);
                Assert.That(normal.gameObject.activeSelf, Is.False);
                Assert.That(claimed.gameObject.activeInHierarchy, Is.True);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        [Test]
        public void BalloonIdleMovesOnlyArtworkAndResetsOnStop()
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(
                AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath));
            try
            {
                var panel = instance.GetComponent<WinStreakMainUIPanel>();
                var balloon = (RectTransform)new SerializedObject(panel).FindProperty("m_Balloon").objectReferenceValue;
                var character = (RectTransform)balloon.parent;
                Vector2 balloonStart = balloon.anchoredPosition, characterStart = character.anchoredPosition;
                var start = typeof(WinStreakMainUIPanel).GetMethod("StartBalloonIdle", BindingFlags.Instance | BindingFlags.NonPublic);
                var stop = typeof(WinStreakMainUIPanel).GetMethod("StopBalloonIdle", BindingFlags.Instance | BindingFlags.NonPublic);
                var tweenField = typeof(WinStreakMainUIPanel).GetField("m_BalloonIdleTween", BindingFlags.Instance | BindingFlags.NonPublic);
                start.Invoke(panel, null);
                var tween = (Tween)tweenField.GetValue(panel);
                tween.Goto(0.9f, andPlay: false);
                Assert.That(balloon.anchoredPosition.y, Is.GreaterThan(balloonStart.y));
                Assert.That(character.anchoredPosition, Is.EqualTo(characterStart));
                stop.Invoke(panel, null);
                Assert.That(balloon.anchoredPosition, Is.EqualTo(balloonStart));
                Assert.That(tweenField.GetValue(panel), Is.Null);
                start.Invoke(panel, null);
                Assert.That(balloon.anchoredPosition, Is.EqualTo(balloonStart), "Reopen must not accumulate drift.");
                stop.Invoke(panel, null);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        [TestCase(1080, 2400)]
        [TestCase(2120, 3000)]
        public void WholeTowerKeepsRelativeLayoutAndClipsArt(int width, int height)
        {
            var canvasRoot = new GameObject("TowerTestCanvas", typeof(RectTransform), typeof(Canvas));
            try
            {
                var canvas = canvasRoot.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                canvas.sortingOrder = 100;
                var viewport = (RectTransform)canvasRoot.transform;
                viewport.sizeDelta = new Vector2(width, height);
                var row = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                    RootPath + "/UI/TowerMainView.prefab"), viewport).GetComponent<WinStreakCheckpointRowView>();
                var data = new SerializedObject(row);
                var badge = (RectTransform)data.FindProperty("m_CheckpointBadgeRT").objectReferenceValue;
                var stage = (RectTransform)data.FindProperty("m_StageBoxRT").objectReferenceValue;
                var wall = (Image)data.FindProperty("m_Tower").objectReferenceValue;
                var rowRect = (RectTransform)row.transform;
                float before = stage.InverseTransformPoint(badge.position).x;
                rowRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
                Assert.That(stage.InverseTransformPoint(badge.position).x, Is.EqualTo(before).Within(0.01f));
                Assert.That(badge.anchorMin.x, Is.Zero);
                row.ConfigureArtLayer(canvas, viewport);
                var art = row.GetComponentInChildren<WinStreakArtLayer>();
                Assert.That(wall.transform.IsChildOf(row.transform), Is.True);
                Assert.That(wall.canvas.sortingOrder, Is.EqualTo(98));
                var platform = (Image)data.FindProperty("m_Stage").objectReferenceValue;
                Assert.That(platform.transform.parent, Is.SameAs(stage), "Drawing layers must preserve authored platform layout.");
                Assert.That(platform.canvas.sortingOrder, Is.EqualTo(99), "Rock platform stays behind the progress track.");
                canvas.sortingOrder = 500;
                row.ConfigureArtLayer(canvas, viewport);
                row.ConfigureArtLayer(canvas, viewport);
                Assert.That(wall.canvas.sortingOrder, Is.EqualTo(498), "Page depth updates must be absolute, without drift.");
                Assert.That(platform.canvas.sortingOrder, Is.EqualTo(499));
                rowRect.anchoredPosition = Vector2.up * 10000;
                Canvas.ForceUpdateCanvases();
                art.RefreshClip();
                platform.GetComponent<WinStreakArtLayer>().RefreshClip();
                Assert.That(wall.canvasRenderer.cull, Is.True, "Locally sorted art must still respect the viewport.");
                Assert.That(platform.canvasRenderer.cull, Is.True);
                rowRect.anchorMin = rowRect.anchorMax = new Vector2(0.5f, 0.5f);
                rowRect.anchoredPosition = Vector2.zero;
                Canvas.ForceUpdateCanvases();
                art.RefreshClip();
                Assert.That(wall.canvasRenderer.cull, Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(canvasRoot); }
        }
        private void AssertPanel<T>(string path) where T : Component
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            Assert.That(prefab.GetComponent<T>(), Is.Not.Null, path);
        }

        private static float GetFillProgress(Image fill)
        {
            Assert.That(fill, Is.Not.Null);
            return fill.type == Image.Type.Filled ? fill.fillAmount : fill.rectTransform.anchorMax.y;
        }

        private WinStreakActivityConfig CreateConfig(bool resetOnLoss = true)
        {
            RewardDefinitionSO resource = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            resource.Configure("common", "currency.money", "Coins", null, RewardResourceKind.Currency);
            WinStreakRewardDefinition first = CreateReward(resource, 10);
            WinStreakRewardDefinition second = CreateReward(resource, 20);
            WinStreakActivityConfig config = ScriptableObject.CreateInstance<WinStreakActivityConfig>();
            config.SetInstallationData(2, "win-streak-test", "Win Streak Test", "STREAK",
                1789430000, 1789433600, unlockLevel: 0, progressPerWin: 1, resetOnLoss: resetOnLoss,
                editorAlwaysUnlocked: false,
                checkpoints: new[]
                {
                    new WinStreakCheckpointDefinition(2, 9001, WinStreakChestTier.Blue, first),
                    new WinStreakCheckpointDefinition(5, 9002, WinStreakChestTier.Pink, second)
                });
            m_TestAssets.Add(resource);
            m_TestAssets.Add(first);
            m_TestAssets.Add(second);
            m_TestAssets.Add(config);
            return config;
        }

        private WinStreakRewardDefinition CreateReward(RewardDefinitionSO resource, long amount)
        {
            WinStreakRewardDefinition reward = ScriptableObject.CreateInstance<WinStreakRewardDefinition>();
            reward.ConfigureEntries(new[] { new RewardEntry(resource, RewardGrantMode.AddQuantity, amount) });
            return reward;
        }

        private static ActivityLevelCompletedFact Fact(string id, string gameId, long sequence,
            DateTimeOffset occurredAt, bool won) =>
            new ActivityLevelCompletedFact(id, gameId, "win-streak-test-session", sequence, occurredAt,
                sequence.ToString(), won);

        private sealed class Clock : IActivityClock
        {
            public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1789430400);
            public double MonotonicSeconds => 1d;
            public ActivityClockSource Source => ActivityClockSource.LocalEstimated;
        }

        private sealed class Storage : IActivityStorage
        {
            public string Payload;
            public int SchemaVersion = 1;

            public UniTask<ActivityStorageReadResult> ReadAsync(string key,
                CancellationToken cancellationToken = default) =>
                UniTask.FromResult(string.IsNullOrEmpty(Payload)
                    ? new ActivityStorageReadResult(ActivityStorageReadStatus.Missing)
                    : new ActivityStorageReadResult(ActivityStorageReadStatus.Found, Payload, SchemaVersion));

            public UniTask WriteAsync(string key, string payload, int schemaVersion,
                CancellationToken cancellationToken = default)
            {
                Payload = payload;
                SchemaVersion = schemaVersion;
                return UniTask.CompletedTask;
            }

            public UniTask FlushAsync(CancellationToken cancellationToken = default) => UniTask.CompletedTask;
        }

        private sealed class Facts : IActivityGameFacts
        {
            private readonly List<Action<IActivityGameFact>> m_Handlers = new List<Action<IActivityGameFact>>();

            public IDisposable Subscribe<TFact>(Action<TFact> handler) where TFact : class, IActivityGameFact
            {
                Action<IActivityGameFact> wrapper = fact =>
                {
                    if (fact is TFact typed) handler(typed);
                };
                m_Handlers.Add(wrapper);
                return new Subscription(() => m_Handlers.Remove(wrapper));
            }

            public void Publish(IActivityGameFact fact)
            {
                foreach (Action<IActivityGameFact> handler in m_Handlers.ToArray()) handler(fact);
            }

            private sealed class Subscription : IDisposable
            {
                private readonly Action m_Dispose;
                public Subscription(Action dispose) => m_Dispose = dispose;
                public void Dispose() => m_Dispose();
            }
        }

        private sealed class Rewards : IActivityRewardGateway
        {
            public int Grants { get; private set; }
            public ActivityRewardRequest LastRequest { get; private set; }
            public bool CanGrant(string resourceKey, string target) =>
                !string.IsNullOrWhiteSpace(resourceKey) && target == "profile";

            public UniTask<ActivityRewardReceipt> GrantAsync(ActivityRewardRequest request,
                CancellationToken cancellationToken = default)
            {
                Grants++;
                LastRequest = request;
                return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId,
                    ActivityRewardStatus.Granted, "test"));
            }

            public UniTask<ActivityRewardReceipt> GetReceiptAsync(string grantId,
                CancellationToken cancellationToken = default) =>
                UniTask.FromResult(new ActivityRewardReceipt(grantId, ActivityRewardStatus.NotFound));
        }

        private sealed class UI : IActivityUI
        {
            public ActivityPageRequest LastRequest { get; private set; }
            public string LastPage => LastRequest?.PageKey;
            public ActivityUiOpenStatus OpenStatus { get; set; } = ActivityUiOpenStatus.Opened;

            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request,
                CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                var handle = OpenStatus == ActivityUiOpenStatus.Opened
                    ? new ActivityPageHandle(WinStreakActivityModule.Id, 1, 1)
                    : default;
                return UniTask.FromResult(new ActivityUiOpenResult(OpenStatus, handle));
            }

            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync() => UniTask.CompletedTask;
        }

        private sealed class Context : IActivityContext
        {
            public string ModuleId => WinStreakActivityModule.Id;
            public string ProfileId => "win-streak-test-profile";
            public long Generation => 1;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; }
            public IActivityStorage Storage { get; }
            public IActivityGameFacts GameFacts { get; }
            public IActivityRewardGateway Rewards { get; }
            public IActivityUI UI { get; }

            public Context(Clock clock, Storage storage, Facts facts, Rewards rewards, IActivityUI ui = null)
            {
                Clock = clock;
                Storage = storage;
                GameFacts = facts;
                Rewards = rewards;
                UI = ui ?? new UI();
            }
        }
    }
}
