using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using Lokas.Activities.StageChallenge.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using TMPro;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Lokas.Activities.StageChallenge.Editor.Tests
{
    public sealed class StageChallengeActivityTests
    {
        private const string Root = "Assets/GameMain/Activities/StageChallenge/";
        private const string CatalogPath =
            "Assets/GameMain/ScriptableObjects/ActivitySystem/ActivityModuleCatalog.asset";
        private readonly List<StageChallengeActivityConfig> m_RuntimeConfigs = new List<StageChallengeActivityConfig>();

        /// <summary>Runs against the registered GF page in the current Play Mode, with memory-only activity storage.</summary>
        public static IEnumerator VerifyPreparationInPlayMode()
        {
            Assert.That(Application.isPlaying, Is.True);
            yield return WaitForRuntime(() => GameEntry.UI != null &&
                ActivityPageRegistry.TryGetPage(StageChallengeActivityModule.Id, StageChallengePageKeys.Main, out _));
            Assert.That(UIExtension.GetUIForm(GameEntry.UI, (int)UIFormId.StageChallengeMainUIPanel), Is.Null,
                "Do not replace an activity page already owned by the player.");
            var fixture = new StageChallengeActivityTests();
            var config = fixture.CreateRuntimeConfig();
            var storage = new Storage();
            var ui = new GameFrameworkActivityUI(new ActivityScope("sur02-playmode", StageChallengeActivityModule.Id,
                999991, new[] { "SUR02-isolated" }));
            var context = new Context(storage, new Facts(), ui);
            var module = new StageChallengeActivityModule(config, new[] { "SUR02-isolated" }, () => 1);
            string output = System.IO.Path.GetFullPath("Library/ActivityFlowPlayMode-20261116");
            System.IO.Directory.CreateDirectory(output);
            var checks = new List<string>();
            StageChallengeMainUIPanel Page() => (StageChallengeMainUIPanel)UIExtension.GetUIForm(GameEntry.UI,
                (int)UIFormId.StageChallengeMainUIPanel);
            object Field(object target, string name) => target.GetType().GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                var panel = Page();
                Assert.That(Field(panel, "m_Module"), Is.SameAs(module));
                var overlay = (GameObject)Field(panel, "m_ReadyOverlay");
                var matching = (StageChallengeMatchmakingView)Field(panel, "m_Matchmaking");
                var next = (Button)Field(panel, "m_TapToContinueButton");
                Assert.That(overlay.activeInHierarchy, Is.True);
                Assert.That(matching.IsComplete, Is.False);
                Assert.That(next.IsInteractable(), Is.False);
                next.onClick.Invoke();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True);
                checks.Add("First join opens preparation; early continue does not confirm it.");

                panel.Close(false);
                yield return WaitForRuntime(() => Page() == null);
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                panel = Page();
                overlay = (GameObject)Field(panel, "m_ReadyOverlay");
                matching = (StageChallengeMatchmakingView)Field(panel, "m_Matchmaking");
                Assert.That(overlay.activeInHierarchy, Is.True);
                yield return WaitForRuntime(() => matching.IsComplete);
                next = (Button)Field(panel, "m_TapToContinueButton");
                Assert.That(next.gameObject.activeInHierarchy && next.IsInteractable(), Is.True);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "sur02-ready.png"));
                yield return RuntimeDelay(.15f);
                next.onClick.Invoke();
                yield return WaitForRuntime(() => !overlay.activeSelf && !module.GetSnapshot().NeedsPreparation);
                Assert.That(module.GetSnapshot().CurrentProgress, Is.Zero);
                Assert.That(module.GetSnapshot().IsJoined, Is.True);
                checks.Add("Interrupted preparation replays; the actual continue button confirms without adding progress.");
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(output, "sur02-confirmed.png"));
                yield return RuntimeDelay(.15f);

                ((Button)Field(panel, "m_CloseButton")).onClick.Invoke();
                yield return WaitForRuntime(() => Page() == null);
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                panel = Page();
                Assert.That(((GameObject)Field(panel, "m_ReadyOverlay")).activeSelf, Is.False);
                Assert.That(((StageChallengeMatchmakingView)Field(panel, "m_Matchmaking")).IsComplete, Is.False,
                    "The previously confirmed round must not replay matching.");
                checks.Add("Reopening the confirmed zero-progress round skips preparation.");
                panel.Close(false);
                yield return WaitForRuntime(() => Page() == null);
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new StageChallengeActivityModule(config, new[] { "SUR02-isolated" }, () => 1);
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                Assert.That(((GameObject)Field(Page(), "m_ReadyOverlay")).activeSelf, Is.False);
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.False);
                checks.Add("Reloading the module from memory storage retains confirmation.");
                Page().Close(false);
                yield return WaitForRuntime(() => Page() == null);

                module.EndRoundAsync().GetAwaiter().GetResult();
                ((Clock)context.Clock).UtcNow = module.GetSnapshot().IntervalEndUtc.Value.AddSeconds(1);
                module.JoinAsync().GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return WaitForRuntime(() => Page() != null && Page().Visible);
                Assert.That(((GameObject)Field(Page(), "m_ReadyOverlay")).activeInHierarchy, Is.True);
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True);
                Assert.That(((Rewards)context.Rewards).Grants, Is.Zero);
                checks.Add("A new round shows preparation again; no reward requests were made.");
            }
            finally
            {
                ui.CloseAllAsync().GetAwaiter().GetResult();
                module.ShutdownAsync().GetAwaiter().GetResult();
                fixture.DestroyRuntimeConfigs();
            }
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output, "sur02-verified.txt"), checks);
            Debug.Log("[SUR-02 PlayMode] Passed " + checks.Count + " registered-page scenarios; memory storage only.");
        }

        private static IEnumerator WaitForRuntime(Func<bool> condition)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!condition() && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.That(condition(), Is.True, "SUR-02 runtime page condition timed out.");
        }

        private static IEnumerator RuntimeDelay(float seconds)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < until) yield return null;
        }

        [Test]
        public void PreparationConfirmationPersistsAndOnlyResetsForANewRound()
        {
            var config = CreateRuntimeConfig();
            var storage = new Storage();
            var context = new Context(storage, new Facts());
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                StageChallengeSnapshot first = module.GetSnapshot();
                Assert.That(first.NeedsPreparation, Is.True);
                module.OpenMainAsync().GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True, "Opening must not acknowledge preparation.");
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new StageChallengeActivityModule(config, new[] { "Game" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True, "Interrupted preparation is replayed after reload.");
                Assert.That(module.ConfirmPreparationAsync(module.GetSnapshot()).GetAwaiter().GetResult(), Is.True);
                module.JoinAsync().GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.False, "Joining an existing round must not reset preparation.");
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new StageChallengeActivityModule(config, new[] { "Game" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.False);
                Assert.That(module.GetSnapshot().CurrentProgress, Is.Zero);

                module.EndRoundAsync().GetAwaiter().GetResult();
                ((Clock)context.Clock).UtcNow = module.GetSnapshot().IntervalEndUtc.Value.AddSeconds(1);
                module.JoinAsync().GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True);
                Assert.That(module.ConfirmPreparationAsync(first).GetAwaiter().GetResult(), Is.False,
                    "A callback from the old round cannot acknowledge the new preparation.");
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void PreparationFailureOrCancellationLeavesTheRoundPending()
        {
            var storage = new Storage();
            var module = new StageChallengeActivityModule(CreateRuntimeConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(storage, new Facts()), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                StageChallengeSnapshot presented = module.GetSnapshot();
                storage.FailWrites = true;
                Assert.Throws<System.IO.IOException>(() => module.ConfirmPreparationAsync(presented).GetAwaiter().GetResult());
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True);
                storage.FailWrites = false;
                using (var cancelled = new CancellationTokenSource())
                {
                    cancelled.Cancel();
                    Assert.Throws<OperationCanceledException>(() =>
                        module.ConfirmPreparationAsync(presented, cancelled.Token).GetAwaiter().GetResult());
                }
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True);
                Assert.That(module.ConfirmPreparationAsync(presented).GetAwaiter().GetResult(), Is.True);
                Assert.That(module.ConfirmPreparationAsync(presented).GetAwaiter().GetResult(), Is.False);
            }
            finally { storage.FailWrites = false; module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void LegacyPreparationCanBeAcknowledgedAndOldPeriodCallbacksAreRejected()
        {
            var config = CreateRuntimeConfig();
            var storage = new Storage();
            var context = new Context(storage, new Facts());
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                module.ShutdownAsync().GetAwaiter().GetResult();
                storage.Payload = System.Text.RegularExpressions.Regex.Replace(storage.Payload,
                    ",\"preparation(?:Complete|RoundIndex)\":(?:false|true|[0-9]+)", string.Empty);
                module = new StageChallengeActivityModule(config, new[] { "Game" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                StageChallengeSnapshot legacy = module.GetSnapshot();
                Assert.That(legacy.NeedsPreparation, Is.True);
                Assert.That(module.ConfirmPreparationAsync(legacy).GetAwaiter().GetResult(), Is.True);
                ((Clock)context.Clock).UtcNow = context.Clock.UtcNow.AddDays(7);
                module.JoinAsync().GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True);
                Assert.That(module.ConfirmPreparationAsync(legacy).GetAwaiter().GetResult(), Is.False);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void AuthoredPreparationOverlayConfirmsOnlyAfterMatchingAndKeepsZeroProgress()
        {
            var module = new StageChallengeActivityModule(CreateRuntimeConfig(), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(new Storage(), new Facts()), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                instance = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab("StageChallengeMainUIPanel"));
                var panel = instance.GetComponent<StageChallengeMainUIPanel>();
                var serialized = new SerializedObject(panel);
                var overlay = serialized.FindProperty("m_ReadyOverlay").objectReferenceValue as GameObject;
                var matching = serialized.FindProperty("m_Matchmaking").objectReferenceValue as StageChallengeMatchmakingView;
                Assert.That(overlay, Is.Not.Null);
                Assert.That(matching, Is.Not.Null);
                Assert.That(serialized.FindProperty("m_TapToContinueButton").objectReferenceValue, Is.Not.Null);
                SetPrivateField(panel, "m_Module", module);
                SetPrivateField(panel, "m_ReadySnapshot", module.GetSnapshot());
                SetPrivateField(panel, "m_IsReadyOverlayVisible", true);
                overlay.SetActive(true);
                matching.Stop();
                ((UniTask)InvokePrivate(panel, "ConfirmPreparationAsync")).GetAwaiter().GetResult();
                Assert.That(overlay.activeSelf, Is.True);
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.True,
                    "An early continue must not consume an unfinished matching presentation.");

                typeof(StageChallengeMatchmakingView).GetProperty("IsComplete").SetValue(matching, true);
                ((UniTask)InvokePrivate(panel, "ConfirmPreparationAsync")).GetAwaiter().GetResult();
                Assert.That(overlay.activeSelf, Is.False);
                Assert.That(module.GetSnapshot().NeedsPreparation, Is.False);
                Assert.That(module.GetSnapshot().CurrentProgress, Is.Zero);
                Assert.That(module.GetSnapshot().IsJoined, Is.True);
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [UnityTest]
        public IEnumerator MatchmakingCountsUnscaledCancelsAndReplaysInPlayMode()
        {
            yield return new EnterPlayMode();
            var config = CreateRuntimeConfig();
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            GameObject instance = null;
            float previousTimeScale = Time.timeScale;
            try
            {
                module.InitializeAsync(new Context(new Storage(), new Facts()), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                instance = UnityEngine.Object.Instantiate(LoadPrefab("StageChallengeMainUIPanel"));
                var overlay = instance.transform.Find("GCM_ReadyOverlay").gameObject;
                overlay.SetActive(true);
                var view = overlay.GetComponent<StageChallengeMatchmakingView>();
                var count = overlay.transform.Find("GCM_MatchCard/GCM_MatchCount").GetComponent<TMP_Text>();
                var button = overlay.transform.Find("GCM_TapToContinueButton").GetComponent<Button>();
                var matchingAvatars = overlay.transform.Find("MatchingAvatars")
                    .GetComponentsInChildren<StageChallengeAvatarCellView>(true);
                Time.timeScale = 0f;
                view.Play(module.GetSnapshot());
                Assert.That(count.text, Is.EqualTo("0/100"));
                Assert.That(matchingAvatars.Count(cell => cell.gameObject.activeSelf), Is.Zero);
                Assert.That(button.interactable, Is.False);
                yield return WaitForRuntime(() => matchingAvatars.Any(cell => cell.gameObject.activeSelf));
                int shown = matchingAvatars.Count(cell => cell.gameObject.activeSelf);
                Assert.That(shown, Is.InRange(1, matchingAvatars.Length - 1));
                Assert.That(count.text, Is.EqualTo($"{100 * shown / matchingAvatars.Length}/100"));
                overlay.SetActive(false);
                string cancelledCount = count.text;
                yield return new WaitForSecondsRealtime(.25f);
                Assert.That(count.text, Is.EqualTo(cancelledCount), "Closed overlays must not retain a running tween.");
                overlay.SetActive(true);
                view.Play(module.GetSnapshot());
                Assert.That(count.text, Is.EqualTo("0/100"));
                yield return new WaitForSecondsRealtime(2.8f);
                Assert.That(count.text, Is.EqualTo("100/100"));
                Assert.That(view.IsComplete, Is.True);
                Assert.That(button.interactable, Is.True);
                var hint = button.transform.GetChild(0).GetComponent<CanvasGroup>();
                Assert.That(hint.alpha, Is.EqualTo(1f));
                Assert.That(overlay.transform.Find("MatchingAvatars").GetComponentsInChildren<StageChallengeAvatarCellView>().Length, Is.EqualTo(15));
            }
            finally
            {
                Time.timeScale = previousTimeScale;
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
                DestroyRuntimeConfigs();
            }
            yield return new ExitPlayMode();
        }

        private StageChallengeActivityConfig CreateRuntimeConfig()
        {
            var config = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<StageChallengeActivityConfig>(
                Root + "ScriptableObjects/Config/StageChallengeDefault.asset"));
            m_RuntimeConfigs.Add(config);
            // 隔离测试没有游戏存档；仅副本免解锁，保留产品配置与真实周末档期。
            var serialized = new SerializedObject(config);
            serialized.FindProperty("m_UnlockLevel").intValue = 0;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return config;
        }

        [TearDown]
        public void DestroyRuntimeConfigs()
        {
            foreach (var config in m_RuntimeConfigs) UnityEngine.Object.DestroyImmediate(config);
            m_RuntimeConfigs.Clear();
        }

        [Test]
        public void InstalledDefinitionRegistersEveryAuthoredPage()
        {
            StageChallengeActivityConfig config = AssetDatabase.LoadAssetAtPath<StageChallengeActivityConfig>(
                Root + "ScriptableObjects/Config/StageChallengeDefault.asset");
            StageChallengeActivityDefinition definition =
                AssetDatabase.LoadAssetAtPath<StageChallengeActivityDefinition>(
                    Root + "ScriptableObjects/Registry/StageChallengeActivityDefinition.asset");
            ActivityModuleCatalogConfig catalog =
                AssetDatabase.LoadAssetAtPath<ActivityModuleCatalogConfig>(CatalogPath);

            Assert.That(config, Is.Not.Null);
            Assert.That(definition, Is.Not.Null);
            Assert.That(catalog, Is.Not.Null);
            Assert.DoesNotThrow(config.ValidateConfiguration);
            Assert.That(definition.Config, Is.SameAs(config));
            Assert.That(definition.ModuleId, Is.EqualTo(StageChallengeActivityModule.Id));
            Assert.That(definition.GameIds, Is.EqualTo(new[] { "HexaAway" }));
            Assert.That(catalog.Modules, Does.Contain(definition));

            string[] keys = definition.Pages.Select(page => page.PageKey).ToArray();
            int[] ids = definition.Pages.Select(page => page.UIFormId).ToArray();
            Assert.That(keys, Is.EqualTo(new[] { "start", "main", "details", "end", "interval" }));
            Assert.That(ids, Is.EqualTo(new[]
            {
                UIFormIdRanges.StageChallengeStartPage,
                UIFormIdRanges.StageChallengeMain,
                UIFormIdRanges.StageChallengeDetails,
                UIFormIdRanges.StageChallengeEndPage,
                UIFormIdRanges.StageChallengeInterval
            }));
            foreach (ActivityPageDefinition page in definition.Pages)
                Assert.That(AssetDatabase.LoadAssetAtPath<GameObject>(page.PrefabAssetPath), Is.Not.Null,
                    page.PrefabAssetPath);
        }

        [Test]
        public void ConfigCreatesStrictlyDecreasingFiveAndSevenStepCrowds()
        {
            StageChallengeActivityConfig config = AssetDatabase.LoadAssetAtPath<StageChallengeActivityConfig>(
                Root + "ScriptableObjects/Config/StageChallengeDefault.asset");
            Assert.That(config, Is.Not.Null);

            foreach (int id in new[] { 1, 2 })
            {
                var definition = config.GetEvent(id);
                bool sevenWins = definition.StepCount == 7;
                var rounds = Enumerable.Range(0, 256).Select(definition.CreateUserCounts).ToArray();
                foreach (var counts in rounds)
                {
                    AssertCrowdSequence(definition, counts, sevenWins ? 4 : 6, sevenWins ? 6 : 7);
                    Assert.That(counts[1], Is.InRange(sevenWins ? 74 : 65, sevenWins ? 86 : 80));
                }
                Assert.That(definition.CreateUserCounts(100), Is.EqualTo(rounds[100]));
                var sameWinners = rounds.Where(counts => counts.Last() == rounds[0].Last()).ToArray();
                for (int step = 1; step < definition.StepCount; step++)
                    Assert.That(sameWinners.Select(counts => counts[step]).Distinct().Count(),
                        Is.GreaterThan(1), $"Step {step} should vary even with the same winner count.");
            }
        }

        [Test]
        public void TestModeSwitchesToSevenStepsAdvancesAndResetsTheSelectedMode()
        {
            StageChallengeActivityConfig config = CreateRuntimeConfig();
            var storage = new Storage();
            var facts = new Facts();
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            var testMode = new StageChallengeTestModeModule(module);

            Assert.That(testMode.OwnerId, Is.EqualTo(StageChallengeActivityModule.Id));
            Assert.That(testMode.PageName, Is.EqualTo("闯关挑战"));
            Assert.That(testMode.ModuleName, Is.EqualTo("Progress"));

            try
            {
                module.InitializeAsync(new Context(storage, facts), default).GetAwaiter().GetResult();
                ((UniTask)InvokePrivate(module, "SetTestEventAsync", 1)).GetAwaiter().GetResult();
                StageChallengeSnapshot selected = module.GetSnapshot();
                Assert.That(selected.EventId, Is.EqualTo(1));
                Assert.That(selected.StepCount, Is.EqualTo(7));
                Assert.That(selected.CurrentProgress, Is.Zero);

                ((UniTask)InvokePrivate(module, "JoinTestAsync")).GetAwaiter().GetResult();
                var simulatedWins = new List<ActivityLevelCompletedFact>
                {
                    new ActivityLevelCompletedFact("galaxy-test-mode-1", "Game", "galaxy-test-mode", 1,
                        new Clock().UtcNow, "1", true),
                    new ActivityLevelCompletedFact("galaxy-test-mode-2", "Game", "galaxy-test-mode", 2,
                        DateTimeOffset.FromUnixTimeSeconds(1789430401), "2", true)
                };
                InvokePrivate(module, "ProcessTestFacts", simulatedWins);

                StageChallengeSnapshot advanced = module.GetSnapshot();
                Assert.That(advanced.CurrentProgress, Is.EqualTo(2));
                Assert.That(advanced.HasPendingProgress, Is.True);
                Assert.That(advanced.CurrentUserCount, Is.LessThan(advanced.JoinedUserCount));

                ((UniTask)InvokePrivate(module, "ResetTestStateAsync")).GetAwaiter().GetResult();
                StageChallengeSnapshot reset = module.GetSnapshot();
                Assert.That(reset.EventId, Is.EqualTo(1));
                Assert.That(reset.StepCount, Is.EqualTo(7));
                Assert.That(reset.CurrentProgress, Is.Zero);
                Assert.That(reset.IsJoined, Is.False);
                Assert.That(reset.HasPendingProgress, Is.False);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void WonProgressRemainsPendingUntilTheAvatarAnimationAcknowledgesIt()
        {
            StageChallengeActivityConfig config = CreateRuntimeConfig();
            var storage = new Storage();
            var facts = new Facts();
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(storage, facts), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(new ActivityLevelCompletedFact("galaxy-win-1", "Game", "galaxy-session", 1,
                    new Clock().UtcNow, "1", true));

                StageChallengeSnapshot pending = module.GetSnapshot();
                Assert.That(pending.CurrentProgress, Is.EqualTo(1));
                Assert.That(pending.LastPresentedProgress, Is.Zero);
                Assert.That(pending.HasPendingProgress, Is.True);
                Assert.That(pending.UserCountsInStep.Count, Is.EqualTo(pending.StepCount + 1));

                module.MarkProgressPresented(1);
                StageChallengeSnapshot presented = module.GetSnapshot();
                Assert.That(presented.LastPresentedProgress, Is.EqualTo(1));
                Assert.That(presented.HasPendingProgress, Is.False);
                Assert.That(storage.SchemaVersion, Is.EqualTo(3));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void HomeReturnRoutesPendingResultBeforeIntervalAndKeepsItAcrossReload(bool won)
        {
            var config = CreateRuntimeConfig();
            var storage = new Storage();
            var facts = new Facts();
            var context = new Context(storage, facts);
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                Assert.That(module.OpenPendingProgressAsync().GetAwaiter().GetResult().Handle.IsValid, Is.False);
                facts.Publish(new ActivityLevelCompletedFact("home-result", "Game", "home-test", 1,
                    context.Clock.UtcNow, "1", won));
                Assert.That(module.GetSnapshot().State,
                    Is.EqualTo(won ? StageChallengeState.Running : StageChallengeState.Interval));
                module.OpenEntryAsync(StageChallengeActivityModule.EntryId, default).GetAwaiter().GetResult();
                Assert.That(((UI)context.UI).LastPage, Is.EqualTo(StageChallengePageKeys.Main));
                var result = module.OpenPendingProgressAsync().GetAwaiter().GetResult();
                Assert.That(result.Handle.IsValid, Is.True);
                Assert.That(module.GetSnapshot().LastPresentedProgress, Is.Zero, "Opening must not consume animation.");
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new StageChallengeActivityModule(config, new[] { "Game" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().HasPendingProgress, Is.True, "Interrupted presentation must survive reload.");
                module.OpenPendingProgressAsync().GetAwaiter().GetResult();
                Assert.That(((UI)context.UI).LastPage, Is.EqualTo(StageChallengePageKeys.Main));
                module.MarkProgressPresented(1);
                Assert.That(module.OpenPendingProgressAsync().GetAwaiter().GetResult().Handle.IsValid, Is.False);
                module.OpenEntryAsync(StageChallengeActivityModule.EntryId, default).GetAwaiter().GetResult();
                Assert.That(((UI)context.UI).LastPage,
                    Is.EqualTo(won ? StageChallengePageKeys.Main : StageChallengePageKeys.Interval));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void FinishedUnclaimedRoundReopensVictoryAndCancelledHomeDoesNotOpen()
        {
            var config = CreateRuntimeConfig();
            var facts = new Facts();
            var context = new Context(new Storage(), facts);
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(module.HasLossWarning, Is.False);
                module.JoinAsync().GetAwaiter().GetResult();
                Assert.That(module.HasLossWarning, Is.True);
                int steps = module.GetSnapshot().StepCount;
                for (int i = 1; i <= steps; i++)
                    facts.Publish(new ActivityLevelCompletedFact("final-" + i, "Game", "home-test", i,
                        context.Clock.UtcNow, i.ToString(), true));
                using (var cancelled = new CancellationTokenSource())
                {
                    cancelled.Cancel();
                    Assert.Throws<OperationCanceledException>(() => module.OpenPendingProgressAsync(cancelled.Token)
                        .GetAwaiter().GetResult());
                    Assert.That(((UI)context.UI).LastPage, Is.Null);
                }
                module.MarkProgressPresented(steps);
                Assert.That(module.HasLossWarning, Is.False);
                module.OpenEntryAsync(StageChallengeActivityModule.EntryId, default).GetAwaiter().GetResult();
                Assert.That(((UI)context.UI).LastPage, Is.EqualTo(StageChallengePageKeys.Main));
                Assert.That(module.GetSnapshot().CanReceiveReward, Is.True);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [TestCase(1)]
        [TestCase(2)]
        public void FailedLevelPresentsNextStepWhilePlayerFallsBeforeLanding(int eventId)
        {
            StageChallengeActivityConfig config = CreateRuntimeConfig();
            var storage = new Storage();
            var facts = new Facts();
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            Scene previewScene = default;
            GameObject instance = null;
            Sequence sequence = null;
            try
            {
                module.InitializeAsync(new Context(storage, facts), default).GetAwaiter().GetResult();
                ((UniTask)InvokePrivate(module, "SetTestEventAsync", eventId)).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(new ActivityLevelCompletedFact("galaxy-fail-1", "Game", "galaxy-session", 1,
                    new Clock().UtcNow, "1", false));
                StageChallengeSnapshot snapshot = module.GetSnapshot();
                Assert.That(snapshot.CurrentProgress, Is.EqualTo(1));
                Assert.That(snapshot.IsFailed, Is.True);
                Assert.That(module.LastLossFactId, Is.EqualTo("galaxy-fail-1"));
                Assert.That(module.HasLossWarning, Is.False, "失败后已退出报名，不再显示进行中的挑战损失提示。");
                Assert.That(snapshot.State, Is.EqualTo(StageChallengeState.Interval));
                Assert.That(snapshot.HasPendingProgress, Is.True);
                Assert.That(snapshot.IntervalEndUtc, Is.Not.Null);

                previewScene = EditorSceneManager.NewPreviewScene();
                instance = UnityEngine.Object.Instantiate(LoadPrefab("StageChallengeMainUIPanel"));
                SceneManager.MoveGameObjectToScene(instance, previewScene);
                StageChallengeMainUIPanel panel = instance.GetComponent<StageChallengeMainUIPanel>();
                SetPrivateField(panel, "m_Module", module);
                InvokePrivate(panel, "CacheAuthoredAvatarLayout");
                InvokePrivate(panel, "ResolveActiveContainer", snapshot.StepCount);
                var serialized = new SerializedObject(panel);
                SerializedProperty avatars = serialized.FindProperty("m_Avatars");
                var player = (StageChallengeAvatarCellView)avatars.GetArrayElementAtIndex(0).objectReferenceValue;
                InvokePrivate(panel, "ApplyStableState", snapshot, 1);
                Vector2 destination = player.RectTransform.anchoredPosition;
                InvokePrivate(panel, "ApplyStableState", snapshot, 0);
                Vector2 origin = player.RectTransform.anchoredPosition;
                sequence = InvokePrivate(panel, "BuildStepTransition", snapshot, 0, 1) as Sequence;
                float fallMidpoint = .01f + serialized.FindProperty("m_CrouchDuration").floatValue +
                    .5f * (serialized.FindProperty("m_JumpDuration").floatValue +
                           serialized.FindProperty("m_DropDuration").floatValue);
                sequence.Goto(fallMidpoint);
                float playerX = player.RectTransform.anchoredPosition.x;
                Assert.That(player.gameObject.activeSelf, Is.True);
                Assert.That(playerX, Is.InRange(Mathf.Min(origin.x, destination.x) + 20f,
                    Mathf.Max(origin.x, destination.x) - 20f));
                Assert.That(Quaternion.Angle(player.RectTransform.localRotation, Quaternion.identity),
                    Is.GreaterThan(10f), "The player must already be falling while still over the gap.");
                Assert.That(module.GetSnapshot().HasPendingProgress, Is.True);

                sequence.Complete(true);
                Assert.That(player.gameObject.activeSelf, Is.False);
                Assert.That(module.GetSnapshot().HasPendingProgress, Is.False);
            }
            finally
            {
                sequence?.Kill(false);
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void AuthoredAvatarPoolCompletesOneJumpAndEliminationTransition()
        {
            StageChallengeActivityConfig config = CreateRuntimeConfig();
            var storage = new Storage();
            var facts = new Facts();
            var module = new StageChallengeActivityModule(config, new[] { "Game" });
            Scene previewScene = default;
            GameObject instance = null;
            Sequence sequence = null;
            try
            {
                module.InitializeAsync(new Context(storage, facts), default).GetAwaiter().GetResult();
                module.JoinAsync().GetAwaiter().GetResult();
                facts.Publish(new ActivityLevelCompletedFact("galaxy-animation-1", "Game", "galaxy-session", 1,
                    new Clock().UtcNow, "1", true));
                StageChallengeSnapshot snapshot = module.GetSnapshot();

                previewScene = EditorSceneManager.NewPreviewScene();
                instance = UnityEngine.Object.Instantiate(LoadPrefab("StageChallengeMainUIPanel"));
                SceneManager.MoveGameObjectToScene(instance, previewScene);
                StageChallengeMainUIPanel panel = instance.GetComponent<StageChallengeMainUIPanel>();
                SetPrivateField(panel, "m_Module", module);
                InvokePrivate(panel, "CacheAuthoredAvatarLayout");
                InvokePrivate(panel, "ResolveActiveContainer", snapshot.StepCount);
                var serialized = new SerializedObject(panel);
                SerializedProperty avatars = serialized.FindProperty("m_Avatars");
                var player = (StageChallengeAvatarCellView)avatars.GetArrayElementAtIndex(0).objectReferenceValue;
                var fallingNpc = (StageChallengeAvatarCellView)avatars.GetArrayElementAtIndex(avatars.arraySize - 1)
                    .objectReferenceValue;
                InvokePrivate(panel, "ApplyStableState", snapshot, 1);
                Vector2 destination = player.RectTransform.anchoredPosition;
                InvokePrivate(panel, "ApplyStableState", snapshot, 0);

                sequence = InvokePrivate(panel, "BuildStepTransition", snapshot, 0, 1) as Sequence;
                Assert.That(sequence, Is.Not.Null);
                float landingTime = .01f + serialized.FindProperty("m_CrouchDuration").floatValue +
                    serialized.FindProperty("m_JumpDuration").floatValue;
                sequence.Goto(landingTime + .01f);
                Assert.That(Vector2.Distance(player.RectTransform.anchoredPosition, destination), Is.LessThan(.01f));
                Assert.That(Quaternion.Angle(fallingNpc.RectTransform.localRotation, Quaternion.identity),
                    Is.GreaterThan(1f), "An eliminated opponent must be falling while the player lands.");
                sequence.Complete(true);

                StageChallengeSnapshot presented = module.GetSnapshot();
                Assert.That(presented.LastPresentedProgress, Is.EqualTo(1));
                Assert.That(presented.HasPendingProgress, Is.False);

                int visibleCount = 0;
                for (int index = 0; index < avatars.arraySize; index++)
                {
                    StageChallengeAvatarCellView avatar = avatars.GetArrayElementAtIndex(index)
                        .objectReferenceValue as StageChallengeAvatarCellView;
                    if (avatar != null && avatar.gameObject.activeSelf) visibleCount++;
                }
                int finalVisible = Mathf.Clamp(snapshot.UserCountsInStep[snapshot.StepCount], 1, 24);
                float remaining = (snapshot.CurrentUserCount - finalVisible) /
                    (float)(snapshot.JoinedUserCount - finalVisible);
                int expectedVisible = Mathf.RoundToInt(finalVisible + (24 - finalVisible) * remaining);
                Assert.That(visibleCount, Is.EqualTo(expectedVisible));
                Assert.That(24 - visibleCount, Is.GreaterThanOrEqualTo(3),
                    "The enlarged visual pool should show several avatars falling per step.");
                Assert.That(player.gameObject.activeSelf, Is.True, "The current player is never eliminated.");
            }
            finally
            {
                sequence?.Kill(false);
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                if (previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(previewScene);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void PrefabsKeepAllInspectorReferencesInsideTheAuthoredPages()
        {
            AssertReferences<StageChallengeStartUIPanel>("StageChallengeStartUIPanel",
                "m_Countdown", "m_Description", "m_StartButton", "m_CloseButton");
            AssertReferences<StageChallengeDetailUIPanel>("StageChallengeDetailUIPanel",
                "m_CloseButton", "m_ContinueButton");
            AssertReferences<StageChallengeEndUIPanel>("StageChallengeEndUIPanel", "m_CloseButton");
            AssertReferences<StageChallengeIntervalUIPanel>("StageChallengeIntervalUIPanel",
                "m_Countdown", "m_CloseButton");

            GameObject prefab = LoadPrefab("StageChallengeMainUIPanel");
            StageChallengeMainUIPanel panel = prefab.GetComponent<StageChallengeMainUIPanel>();
            Assert.That(panel, Is.Not.Null);
            var serialized = new SerializedObject(panel);
            foreach (string propertyName in new[]
                     {
                         "m_Countdown", "m_Description", "m_LevelCount", "m_PlayerCount", "m_PrizePool",
                         "m_DetailButton", "m_CloseButton", "m_Level5Container", "m_Level7Container",
                         "m_AvatarLayer", "m_AvatarLayoutOrigin", "m_GoalReadyState", "m_FailedState",
                         "m_ReadyOverlay", "m_TapToContinueButton", "m_Matchmaking", "m_VictoryOverlay", "m_VictoryReward",
                         "m_VictoryClaimButton", "m_VictoryPlayerAvatar"
                     })
                Assert.That(serialized.FindProperty(propertyName).objectReferenceValue, Is.Not.Null, propertyName);

            AssertStepContainer(serialized.FindProperty("m_Level5Container").objectReferenceValue as
                StageChallengeStepContainerView, 6);
            AssertStepContainer(serialized.FindProperty("m_Level7Container").objectReferenceValue as
                StageChallengeStepContainerView, 8);

            SerializedProperty avatars = serialized.FindProperty("m_Avatars");
            Assert.That(avatars.arraySize, Is.EqualTo(24));
            HashSet<int> authoredRows = new HashSet<int>();
            for (int index = 0; index < avatars.arraySize; index++)
            {
                StageChallengeAvatarCellView avatar = avatars.GetArrayElementAtIndex(index).objectReferenceValue
                    as StageChallengeAvatarCellView;
                Assert.That(avatar, Is.Not.Null, $"Avatar {index}");
                var avatarSerialized = new SerializedObject(avatar);
                Assert.That(avatarSerialized.FindProperty("m_Avatar").objectReferenceValue, Is.Not.Null,
                    $"Avatar {index}: m_Avatar");
                CanvasGroup canvasGroup = avatarSerialized.FindProperty("m_CanvasGroup").objectReferenceValue
                    as CanvasGroup;
                Assert.That(canvasGroup, Is.Not.Null, $"Avatar {index}: m_CanvasGroup");
                Assert.That(canvasGroup.blocksRaycasts, Is.False);
                Assert.That(canvasGroup.interactable, Is.False);
                GameObject source = PrefabUtility.GetCorrespondingObjectFromSource(avatar.gameObject);
                Assert.That(AssetDatabase.GetAssetPath(source),
                    Is.EqualTo("Assets/GameMain/UI/UIPrefabs/Avatar/AvatarBox.prefab"));
                RectTransform rect = avatar.RectTransform;
                authoredRows.Add(Mathf.RoundToInt(rect.anchoredPosition.y));
            }

            Assert.That(authoredRows.Count, Is.GreaterThanOrEqualTo(3),
                "Avatar cells should be authored in front, middle and back rows.");
            StageChallengeAvatarCellView playerAvatar = avatars.GetArrayElementAtIndex(0).objectReferenceValue
                as StageChallengeAvatarCellView;
            Assert.That(playerAvatar.RectTransform.anchoredPosition.x, Is.EqualTo(0f));
            for (int index = 1; index < avatars.arraySize; index++)
            {
                var other = (StageChallengeAvatarCellView)avatars.GetArrayElementAtIndex(index).objectReferenceValue;
                Assert.That(playerAvatar.RectTransform.anchoredPosition.y,
                    Is.LessThan(other.RectTransform.anchoredPosition.y), "The player stays in the front row.");
            }
            Assert.That(playerAvatar.transform.GetSiblingIndex(), Is.GreaterThan(0),
                "The player avatar is authored above the other crowd layers.");

            SerializedProperty winnerAvatars = serialized.FindProperty("m_VictoryWinnerAvatars");
            Assert.That(winnerAvatars.arraySize, Is.EqualTo(6));
            for (int index = 0; index < winnerAvatars.arraySize; index++)
                Assert.That(winnerAvatars.GetArrayElementAtIndex(index).objectReferenceValue, Is.Not.Null);
            SerializedProperty winnerSlots = serialized.FindProperty("m_VictoryWinnerSlots");
            Assert.That(winnerSlots.arraySize, Is.EqualTo(winnerAvatars.arraySize));
            for (int index = 0; index < winnerSlots.arraySize; index++)
            {
                var cell = (StageChallengeAvatarCellView)winnerAvatars.GetArrayElementAtIndex(index).objectReferenceValue;
                Assert.That(winnerSlots.GetArrayElementAtIndex(index).objectReferenceValue,
                    Is.EqualTo(cell.transform.parent.gameObject), "Hide the layout slot as well as its avatar.");
            }

            RectTransform avatarLayer = serialized.FindProperty("m_AvatarLayer").objectReferenceValue
                as RectTransform;
            GameObject readyOverlay = serialized.FindProperty("m_ReadyOverlay").objectReferenceValue
                as GameObject;
            Assert.That(readyOverlay.transform.GetSiblingIndex(), Is.GreaterThan(avatarLayer.GetSiblingIndex()),
                "The authored ready overlay must render above the board and avatar layer.");
        }

        private static void AssertStepContainer(StageChallengeStepContainerView container, int expectedCount)
        {
            Assert.That(container, Is.Not.Null);
            var serialized = new SerializedObject(container);
            SerializedProperty steps = serialized.FindProperty("m_Steps");
            Assert.That(steps.arraySize, Is.EqualTo(expectedCount));
            for (int index = 0; index < steps.arraySize; index++)
            {
                StageChallengeStepView step = steps.GetArrayElementAtIndex(index).objectReferenceValue
                    as StageChallengeStepView;
                Assert.That(step, Is.Not.Null, $"Step slot {index}");
                Assert.That(new SerializedObject(step).FindProperty("m_PeopleRoot").objectReferenceValue,
                    Is.Not.Null, $"Step slot {index}: m_PeopleRoot");
            }
        }

        private static void AssertCrowdSequence(StageChallengeEventDefinition definition, int[] counts,
            int minFinal, int maxFinal)
        {
            Assert.That(counts.Length, Is.EqualTo(definition.StepCount + 1));
            Assert.That(counts[0], Is.EqualTo(definition.JoinedUserCount));
            Assert.That(counts[counts.Length - 1], Is.InRange(minFinal, maxFinal));
            for (int index = 1; index < counts.Length; index++)
                Assert.That(counts[index], Is.LessThan(counts[index - 1]), $"Step {index}");
            Assert.That(definition.IsValidUserCounts(counts), Is.True);
        }

        private static void AssertReferences<T>(string prefabName, params string[] properties)
            where T : Component
        {
            GameObject prefab = LoadPrefab(prefabName);
            T component = prefab.GetComponent<T>();
            Assert.That(component, Is.Not.Null, prefabName);
            var serialized = new SerializedObject(component);
            foreach (string propertyName in properties)
                Assert.That(serialized.FindProperty(propertyName).objectReferenceValue, Is.Not.Null,
                    $"{prefabName}: {propertyName}");
        }

        private static GameObject LoadPrefab(string prefabName)
        {
            string path = Root + "UI/" + prefabName + ".prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            Assert.That(prefab.GetComponentsInChildren<Component>(true), Has.None.Null, path);
            return prefab;
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, fieldName);
            field.SetValue(target, value);
        }

        private static object InvokePrivate(object target, string methodName, params object[] arguments)
        {
            MethodInfo method = target.GetType().GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, methodName);
            return method.Invoke(target, arguments);
        }

        private sealed class Clock : IActivityClock
        {
            // 使用真实开放的周五，业务测试不依赖产品配置的 EditorAlwaysOpen 开关。
            public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset(2026, 9, 18, 0, 0, 0, TimeSpan.Zero);
            public double MonotonicSeconds => 1d;
            public ActivityClockSource Source => ActivityClockSource.LocalEstimated;
        }

        private sealed class Storage : IActivityStorage
        {
            public string Payload;
            public int SchemaVersion;
            public bool FailWrites;

            public UniTask<ActivityStorageReadResult> ReadAsync(string key,
                CancellationToken cancellationToken = default) =>
                UniTask.FromResult(string.IsNullOrEmpty(Payload)
                    ? new ActivityStorageReadResult(ActivityStorageReadStatus.Missing)
                    : new ActivityStorageReadResult(ActivityStorageReadStatus.Found, Payload, SchemaVersion));

            public UniTask WriteAsync(string key, string payload, int schemaVersion,
                CancellationToken cancellationToken = default)
            {
                if (FailWrites) throw new System.IO.IOException("Simulated preparation save failure.");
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
            public bool CanGrant(string resourceKey, string target) => false;
            public UniTask<ActivityRewardReceipt> GrantAsync(ActivityRewardRequest request,
                CancellationToken cancellationToken = default)
            {
                Grants++;
                return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId, ActivityRewardStatus.Unsupported));
            }
            public UniTask<ActivityRewardReceipt> GetReceiptAsync(string grantId,
                CancellationToken cancellationToken = default) =>
                UniTask.FromResult(new ActivityRewardReceipt(grantId, ActivityRewardStatus.NotFound));
        }

        private sealed class UI : IActivityUI
        {
            public string LastPage;
            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request,
                CancellationToken cancellationToken = default)
            {
                cancellationToken.ThrowIfCancellationRequested();
                LastPage = request.PageKey;
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Opened,
                    new ActivityPageHandle(StageChallengeActivityModule.Id, 1, 1)));
            }
            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync() => UniTask.CompletedTask;
        }

        private sealed class Context : IActivityContext
        {
            public string ModuleId => StageChallengeActivityModule.Id;
            public string ProfileId => "stage-challenge-test";
            public long Generation => 1;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; } = new Clock();
            public IActivityStorage Storage { get; }
            public IActivityGameFacts GameFacts { get; }
            public IActivityRewardGateway Rewards { get; } = new Rewards();
            public IActivityUI UI { get; }

            public Context(Storage storage, Facts facts, IActivityUI ui = null)
            {
                Storage = storage;
                GameFacts = facts;
                UI = ui ?? new UI();
            }
        }
    }
}
