using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using TMPro;
using Lokas;
using Lokas.Activities.Collector.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Activities.Collector.Editor.Tests
{
    /// <summary>
    /// Collector 的业务和页面回归测试：通关事实必须驱动进度，页面打开后必须按配置生成任务行。
    /// </summary>
    public sealed class CollectorActivityTests
    {
        private const string MainPanelPrefabPath = "Assets/GameMain/Activities/Collector/UI/CollectorMainPanel.prefab";
        private const string HomeWidgetPrefabPath = "Assets/GameMain/Activities/Collector/UI/CollectorHomeWidget.prefab";
        private readonly List<UnityEngine.Object> m_TestAssets = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object asset in m_TestAssets)
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
            m_TestAssets.Clear();
        }

        [Test]
        public void WonTilesAdvanceAtArrivalAndIgnoreDuplicatesOrOtherGames()
        {
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var rewards = new Rewards();
            var module = new CollectorActivityModule(CreateConfig(), new[] { "Game" });
            int stateChanges = 0;

            try
            {
                module.StateChanged += () => stateChanges++;
                module.InitializeAsync(new Context(clock, storage, facts, rewards), default)
                    .GetAwaiter().GetResult();

                CollectorSnapshot initial = module.GetSnapshot();
                Assert.That(initial.CollectedCount, Is.Zero);
                Assert.That(initial.CurrentTask.Tier, Is.EqualTo(1));
                Assert.That(initial.Progress01, Is.Zero);

                facts.Publish(Tiles("other-game", "Other", 1, clock.UtcNow, 2));
                facts.Publish(Fact("failed", "Game", 2, clock.UtcNow, won: false));
                facts.Publish(Fact("win-without-cells", "Game", 3, clock.UtcNow, won: true));
                Assert.That(Pending(module).Count, Is.Zero);

                var win = Tiles("win-1", "Game", 4, clock.UtcNow, 1);
                facts.Publish(win);
                facts.Publish(win);
                Assert.That(module.GetSnapshot().CollectedCount, Is.Zero);
                Assert.That(Pending(module).Count, Is.EqualTo(1));
                Land(module, Pending(module));
                CollectorSnapshot partial = module.GetSnapshot();
                Assert.That(partial.CollectedCount, Is.EqualTo(1));
                Assert.That(partial.CurrentTask.Tier, Is.EqualTo(1));
                Assert.That(partial.Progress01, Is.EqualTo(0.5f));

                facts.Publish(Tiles("win-2", "Game", 5, clock.UtcNow, 2));
                Land(module, Pending(module));
                CollectorSnapshot reached = module.GetSnapshot();
                Assert.That(reached.CollectedCount, Is.EqualTo(1));
                Assert.That(reached.CurrentTask.Tier, Is.EqualTo(2));
                Assert.That(reached.Tasks[0].IsReached, Is.True);
                Assert.That(reached.Tasks[0].CanClaim, Is.True);
                Assert.That(stateChanges, Is.GreaterThanOrEqualTo(3));

                Assert.That(module.ClaimAsync(1).GetAwaiter().GetResult().Status,
                    Is.EqualTo(ActivityRewardStatus.Granted));
                Assert.That(module.ClaimAsync(1).GetAwaiter().GetResult().Status,
                    Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
                Assert.That(rewards.Grants, Is.EqualTo(1));
                Assert.That(storage.Payload, Does.Contain("win-1"));
                Assert.That(storage.Payload, Does.Contain("win-2"));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void PendingWinsSurviveReloadAndDuplicateArrivalCannotApplyAnotherBatch()
        {
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var rewards = new Rewards();
            var config = CreateConfig();
            var context = new Context(clock, storage, facts, rewards);
            var module = new CollectorActivityModule(config, new[] { "Game" });

            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                var firstWin = Tiles("before-reload", "Game", 1, clock.UtcNow, 1);
                facts.Publish(firstWin);
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new CollectorActivityModule(config, new[] { "Game" });
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().CollectedCount, Is.Zero);
                facts.Publish(firstWin);
                Assert.That(Pending(module).Count, Is.EqualTo(1));

                var flight = Pending(module);
                facts.Publish(Tiles("later-win", "Game", 2, clock.UtcNow, 2));
                Land(module, flight);
                Land(module, flight);
                Assert.That(module.GetSnapshot().CollectedCount, Is.EqualTo(1));
                Assert.That(Pending(module).Count, Is.EqualTo(2));
                Land(module, Pending(module));
                CollectorSnapshot snapshot = module.GetSnapshot();
                Assert.That(snapshot.CurrentTask.Tier, Is.EqualTo(2));
                Assert.That(snapshot.CollectedCount, Is.EqualTo(1));
                Assert.That(snapshot.TargetCount, Is.EqualTo(2));
                Assert.That(snapshot.Tasks[0].IsReached, Is.True);
                Assert.That(Pending(module).Count, Is.Zero);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void AutoClaimGrantsAllReachedTiersOnceAfterLanding()
        {
            var clock = new Clock();
            var facts = new Facts();
            var rewards = new Rewards();
            var module = new CollectorActivityModule(CreateConfig(), new[] { "Game" });
            var autoClaim = typeof(CollectorActivityModule).GetMethod("ClaimReachedRewardsAsync",
                BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards), default)
                    .GetAwaiter().GetResult();
                facts.Publish(Tiles("both-tiers", "Game", 1, clock.UtcNow, 4));
                Assert.That(TryClaim(), Is.False);

                Land(module, Pending(module));
                Assert.That(TryClaim(), Is.True);
                Assert.That(module.GetSnapshot().Tasks[0].IsClaimed, Is.True);
                Assert.That(module.GetSnapshot().Tasks[1].IsClaimed, Is.True);
                Assert.That(TryClaim(), Is.False);
                Assert.That(rewards.Grants, Is.EqualTo(2));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }

            bool TryClaim() =>
                ((UniTask<bool>)autoClaim.Invoke(module, new object[] { CancellationToken.None, null }))
                .GetAwaiter().GetResult();
        }

        [TestCase(50, 3)]
        [TestCase(150, 3)]
        [TestCase(240, 3)]
        [TestCase(1000, 11)]
        public void HomeWidgetSignalsEachMilestoneAndWaitsForItsRewardPage(int wonTiles, int tierCount)
        {
            const int startingProgress = 60;
            const int target = 100;
            int totalProgress = startingProgress + wonTiles;
            int completedTiers = Math.Min(tierCount, totalProgress / target);
            var clock = new Clock();
            var facts = new Facts();
            var module = new CollectorActivityModule(CreateConfig(requiredCount: target, tierCount: tierCount), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, new Rewards()), default)
                    .GetAwaiter().GetResult();
                facts.Publish(Tiles("first-win", "Game", 1, clock.UtcNow, startingProgress));
                Land(module, Pending(module));

                instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HomeWidgetPrefabPath));
                var widget = instance.GetComponent<CollectorHomeWidget>();
                var serialized = new SerializedObject(widget);
                var fill = (Image)serialized.FindProperty("m_ProgressFill").objectReferenceValue;
                var progress = (TMP_Text)serialized.FindProperty("m_Progress").objectReferenceValue;
                var visible = (CanvasGroup)serialized.FindProperty("m_RewardSlot1CanvasGroup").objectReferenceValue;
                var hidden = (CanvasGroup)serialized.FindProperty("m_RewardSlot2CanvasGroup").objectReferenceValue;
                float progressDuration = serialized.FindProperty("m_ProgressAnimationDuration").floatValue;
                float exitDuration = serialized.FindProperty("m_RewardExitDuration").floatValue;
                float enterDuration = serialized.FindProperty("m_RewardEnterDuration").floatValue;
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                MethodInfo bind = typeof(CollectorHomeWidget).GetMethod("BindSnapshot", fields);
                var transition = typeof(CollectorHomeWidget).GetField("m_CollectionTransition", fields);
                UniTaskCompletionSource rewardPage = null;
                int presentedTier = 0;
                int milestoneCount = 0;
                var milestone = typeof(CollectorHomeWidget).GetEvent("MilestoneReached", fields);
                milestone.GetAddMethod(nonPublic: true).Invoke(widget, new object[] { (Action)(() => milestoneCount++) });
                typeof(CollectorHomeWidget).GetProperty("PresentMilestoneAsync", fields).SetValue(widget,
                    (Func<CollectorTaskSnapshot, CancellationToken, UniTask>)((task, token) =>
                    {
                        presentedTier = task.Tier;
                        rewardPage = new UniTaskCompletionSource();
                        return rewardPage.Task.AttachExternalCancellation(token);
                    }));
                BindSnapshot();
                Assert.That(progress.text, Is.EqualTo("60/100"));
                Assert.That(Fill(), Is.EqualTo(.6f).Within(.001f));

                facts.Publish(Tiles("cross-tier-win", "Game", 2, clock.UtcNow, wonTiles));
                Land(module, Pending(module));
                BindSnapshot();
                object activeTransition = transition.GetValue(widget);
                Assert.That(activeTransition, Is.Not.Null);
                UseManualUpdate();

                for (int tier = 0; tier < completedTiers; tier++)
                {
                    float start = Fill();
                    Step(progressDuration * .5f);
                    Assert.That(Fill(), Is.GreaterThan(start).And.LessThan(1f));
                    Assert.That(visible.alpha, Is.EqualTo(1f));
                    Assert.That(milestoneCount, Is.EqualTo(tier));
                    BindSnapshot();
                    Assert.That(transition.GetValue(widget), Is.SameAs(activeTransition));

                    Step((progressDuration + exitDuration) * .5f);
                    Assert.That(Fill(), Is.EqualTo(1f));
                    Assert.That(progress.text, Is.EqualTo("100/100"));
                    Assert.That(visible.alpha, Is.InRange(.001f, .999f));
                    Assert.That(milestoneCount, Is.EqualTo(tier + 1), "Filling a tier signals the sound before its reward page opens.");
                    Assert.That(presentedTier, Is.EqualTo(tier), "The page must not open mid-fade.");

                    Step(exitDuration * .5f + .001f);
                    Assert.That(visible.alpha, Is.Zero);
                    Assert.That(presentedTier, Is.EqualTo(tier + 1));
                    Step(progressDuration);
                    Assert.That(progress.text, Is.EqualTo("100/100"), "Progress stays full while the page is open.");
                    Assert.That(hidden.alpha, Is.Zero);
                    rewardPage.TrySetResult();

                    if (tier == tierCount - 1) break;
                    UseManualUpdate();
                    Step(enterDuration * .5f);
                    Assert.That(hidden.alpha, Is.EqualTo(1f));
                    Assert.That(Fill(), Is.Zero);
                    Assert.That(progress.text, Is.EqualTo("0/100"));
                    Step(enterDuration * .5f);
                    (visible, hidden) = (hidden, visible);
                }

                if (completedTiers < tierCount)
                {
                    int remaining = totalProgress % target;
                    float finalFill = (float)remaining / target;
                    Step(progressDuration * .5f);
                    Assert.That(Fill(), Is.GreaterThan(0f).And.LessThan(finalFill));
                    Step(progressDuration);
                    Assert.That(Fill(), Is.EqualTo(finalFill).Within(.001f));
                    Assert.That(progress.text, Is.EqualTo($"{remaining}/{target}"));
                }
                else
                {
                    Assert.That(Fill(), Is.EqualTo(1f));
                    Assert.That(progress.text, Is.EqualTo("100/100"));
                }
                Assert.That(milestoneCount, Is.EqualTo(completedTiers));
                Assert.That(transition.GetValue(widget), Is.Null);
                Assert.That(visible.alpha, Is.EqualTo(1f));
                Assert.That(hidden.alpha, Is.Zero);

                void UseManualUpdate()
                {
                    var tweens = DOTween.TweensByTarget(widget);
                    Assert.That(tweens, Has.Count.EqualTo(1));
                    tweens[0].SetUpdate(UpdateType.Manual);
                }

                void BindSnapshot() => bind.Invoke(widget, new object[] { null, module.GetSnapshot(), "" });
                float Fill() => fill.type == Image.Type.Filled ? fill.fillAmount : fill.rectTransform.anchorMax.x;
                static void Step(float seconds) => DOTween.ManualUpdate(seconds, seconds);
            }
            finally
            {
                if (instance != null)
                {
                    var widget = instance.GetComponent<CollectorHomeWidget>();
                    typeof(CollectorHomeWidget).GetMethod("StopCollectionTransition", BindingFlags.Instance | BindingFlags.NonPublic)
                        .Invoke(widget, null);
                    UnityEngine.Object.DestroyImmediate(instance);
                }
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void MainPanelRefreshCreatesOneActiveRowPerConfiguredTask()
        {
            var module = new CollectorActivityModule(CreateConfig(), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), new Rewards()), default)
                    .GetAwaiter().GetResult();

                instance = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(MainPanelPrefabPath));
                Assert.That(instance, Is.Not.Null);
                CollectorMainPanel panel = instance.GetComponent<CollectorMainPanel>();
                Assert.That(panel, Is.Not.Null);

                FieldInfo moduleField = typeof(CollectorMainPanel).GetField("m_Module",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo contentField = typeof(CollectorMainPanel).GetField("m_TaskContent",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                FieldInfo templateField = typeof(CollectorMainPanel).GetField("m_TaskRowTemplate",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo refresh = typeof(CollectorMainPanel).GetMethod("Refresh",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(moduleField, Is.Not.Null);
                Assert.That(contentField, Is.Not.Null);
                Assert.That(templateField, Is.Not.Null);
                Assert.That(refresh, Is.Not.Null);

                moduleField.SetValue(panel, module);
                Transform content = (Transform)contentField.GetValue(panel);
                CollectorTaskRowView template = (CollectorTaskRowView)templateField.GetValue(panel);
                Assert.That(content, Is.Not.Null);
                Assert.That(template, Is.Not.Null);
                template.gameObject.SetActive(false);

                refresh.Invoke(panel, null);

                int activeRows = 0;
                var activeTiers = new List<int>();
                for (int index = 0; index < content.childCount; index++)
                {
                    Transform child = content.GetChild(index);
                    CollectorTaskRowView row = child.GetComponent<CollectorTaskRowView>();
                    if (row == null || !child.gameObject.activeSelf) continue;
                    activeRows++;
                    activeTiers.Add(ReadTier(row));
                }

                Assert.That(activeRows, Is.EqualTo(module.Config.Tasks.Count));
                Assert.That(activeTiers, Is.EqualTo(new[] { 2, 1 }));
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void EntryUsesStartUntilPresentedThenOpensMainPage()
        {
            var ui = new UI();
            var clock = new Clock();
            var storage = new Storage();
            var module = new CollectorActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, storage, new Facts(), new Rewards(), ui), default)
                    .GetAwaiter().GetResult();

                ActivityEntryInfo entry = module.GetEntries()[0];
                Assert.That(entry.Visible, Is.True);
                Assert.That(entry.Interactable, Is.True);
                Assert.That(entry.CountdownEndUtc, Is.EqualTo(module.Config.EndUtc));

                module.OpenEntryAsync(CollectorPageKeys.Main, default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(CollectorPageKeys.Start));
                Assert.That(storage.ReadAsync("startPage").GetAwaiter().GetResult().Status,
                    Is.EqualTo(ActivityStorageReadStatus.Missing));
                object arguments = ui.LastArguments;
                var confirmation = (UniTask<bool>)arguments.GetType().GetMethod("TryConfirmShownAsync")
                    .Invoke(arguments, null);
                Assert.That(confirmation.GetAwaiter().GetResult(), Is.True);

                module.OpenEntryAsync(CollectorPageKeys.Main, default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(CollectorPageKeys.Main));
                module.OpenRulesAsync().GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(CollectorPageKeys.Rules));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        private CollectorActivityConfig CreateConfig(int requiredCount = 2, int tierCount = 2)
        {
            RewardDefinitionSO resource = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            resource.Configure("common", "currency.money", "Coins", null, RewardResourceKind.Currency);

            var tasks = new CollectorTaskDefinition[tierCount];
            for (int index = 0; index < tasks.Length; index++)
            {
                int tier = index + 1;
                CollectorRewardDefinition reward = CreateReward(resource, tier * 10);
                m_TestAssets.Add(reward);
                tasks[index] = new CollectorTaskDefinition(tier, requiredCount, reward);
            }

            var config = ScriptableObject.CreateInstance<CollectorActivityConfig>();
            config.SetInstallationData("collector-test", "Collector Test", "COLLECTOR",
                1789430000, 1789433600, unlockLevel: 0, editorAlwaysUnlocked: false,
                targetCount: requiredCount, collectibleIcon: null, tasks: tasks);
            m_TestAssets.Add(resource);
            m_TestAssets.Add(config);
            return config;
        }

        private CollectorRewardDefinition CreateReward(RewardDefinitionSO resource, long amount)
        {
            var reward = ScriptableObject.CreateInstance<CollectorRewardDefinition>();
            reward.ConfigureEntries(new[] { new RewardEntry(resource, RewardGrantMode.AddQuantity, amount) });
            return reward;
        }

        private static int ReadTier(CollectorTaskRowView row)
        {
            var serialized = new SerializedObject(row);
            TMP_Text text = serialized.FindProperty("m_TaskNumber").objectReferenceValue as TMP_Text;
            return int.Parse(text.text);
        }

        private static ActivityLevelCompletedFact Fact(string id, string gameId, long sequence,
            DateTimeOffset occurredAt, bool won)
        {
            return new ActivityLevelCompletedFact(id, gameId, "collector-test-session", sequence,
                occurredAt, sequence.ToString(), won);
        }

        private static ActivityTilesClearedFact Tiles(string id, string gameId, long sequence, DateTimeOffset utc, int count) =>
            new ActivityTilesClearedFact(Fact(id, gameId, sequence, utc, won: true), count);

        private static (long Count, long Revision) Pending(CollectorActivityModule module) =>
            ((long, long))typeof(CollectorActivityModule).GetMethod("GetPendingHomeCollection",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(module, null);

        private static void Land(CollectorActivityModule module, (long Count, long Revision) flight) =>
            ((UniTask<bool>)typeof(CollectorActivityModule).GetMethod("CompleteHomeCollectionAsync",
                BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(module, new object[] { flight.Count, flight.Revision })).GetAwaiter().GetResult();

        private sealed class Clock : IActivityClock
        {
            public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1789430400);
            public double MonotonicSeconds => 1d;
            public ActivityClockSource Source => ActivityClockSource.LocalEstimated;
        }

        private sealed class Storage : IActivityStorage
        {
            public string Payload;
            private readonly Dictionary<string, ActivityStorageReadResult> m_Values =
                new Dictionary<string, ActivityStorageReadResult>();

            public UniTask<ActivityStorageReadResult> ReadAsync(string key,
                CancellationToken cancellationToken = default) =>
                UniTask.FromResult(m_Values.TryGetValue(key, out ActivityStorageReadResult value)
                    ? value : new ActivityStorageReadResult(ActivityStorageReadStatus.Missing));

            public UniTask WriteAsync(string key, string payload, int schemaVersion,
                CancellationToken cancellationToken = default)
            {
                if (key == "state") Payload = payload;
                m_Values[key] = new ActivityStorageReadResult(ActivityStorageReadStatus.Found, payload, schemaVersion);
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

            public bool CanGrant(string resourceKey, string target) =>
                resourceKey == "currency.money" && target == "profile";

            public UniTask<ActivityRewardReceipt> GrantAsync(ActivityRewardRequest request,
                CancellationToken cancellationToken = default)
            {
                Grants++;
                return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId,
                    ActivityRewardStatus.Granted, "test"));
            }

            public UniTask<ActivityRewardReceipt> GetReceiptAsync(string grantId,
                CancellationToken cancellationToken = default) =>
                UniTask.FromResult(new ActivityRewardReceipt(grantId, ActivityRewardStatus.NotFound));
        }

        private sealed class UI : IActivityUI
        {
            public string LastPage { get; private set; }
            public object LastArguments { get; private set; }

            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request,
                CancellationToken cancellationToken = default)
            {
                LastPage = request.PageKey;
                LastArguments = request.Arguments;
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Opened,
                    new ActivityPageHandle(CollectorActivityModule.Id, 1, 1)));
            }

            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync() => UniTask.CompletedTask;
        }

        private sealed class Context : IActivityContext
        {
            public string ModuleId => CollectorActivityModule.Id;
            public string ProfileId => "collector-test-profile";
            public long Generation => 1;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; }
            public IActivityStorage Storage { get; }
            public IActivityGameFacts GameFacts { get; }
            public IActivityRewardGateway Rewards { get; }
            public IActivityUI UI { get; }

            public Context(Clock clock, Storage storage, Facts facts, Rewards rewards, UI ui = null)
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
