using System.Linq;
using System;
using System.Collections;
using UnityEngine.TestTools;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas.Activities.GridSearch;
using Lokas.Activities.GridSearch.UI;
using NUnit.Framework;
using UnityEditor;

namespace Lokas.Editor.Tests.Activity
{
    public sealed class GridSearchActivityModuleTests
    {
        private const string ConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/GridSearchActivityConfig.asset";

        [Test]
        public void WinPickaxes_ConfiguredAmountDeduplicatesAcrossBoardSaveAndReload()
        {
            var config = UnityEngine.Object.Instantiate(LoadConfig());
            var so = new SerializedObject(config);
            so.FindProperty("m_PickaxesPerWin").intValue = 3;
            so.ApplyModifiedPropertiesWithoutUndo();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1) };
            var facts = new Facts();
            var storage = new Storage();
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            var win = new ActivityLevelCompletedFact("win-1", "HexaAway", "session", 1, clock.UtcNow, "20", true);
            const BindingFlags methods = BindingFlags.Instance | BindingFlags.NonPublic;
            var getHomeReward = typeof(GridSearchActivityModule).GetMethod("GetPendingHomePickaxes", methods);
            var completeFlight = typeof(GridSearchActivityModule).GetMethod("CompleteHomePickaxeFlight", methods);
            try
            {
                module.InitializeAsync(new Context(storage, ui, clock, facts: facts), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                Assert.That(GetOpenArgs(ui).PickaxeCount, Is.Zero);
                int displayed = -1;
                GetOpenArgs(ui).PickaxeCountChanged += count => displayed = count;
                facts.Publish(win);
                facts.Publish(win);
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(3));
                Assert.That(displayed, Is.EqualTo(3));
                var (count, revision) = ((int, long))getHomeReward.Invoke(module, null);
                Assert.That(count, Is.EqualTo(3));
                Assert.That(getHomeReward.Invoke(module, null), Is.EqualTo((count, revision)),
                    "An interrupted or deferred flight still has the same reward to present.");
                completeFlight.Invoke(module, new object[] { count, revision - 1 });
                Assert.That(getHomeReward.Invoke(module, null), Is.EqualTo((count, revision)));
                completeFlight.Invoke(module, new object[] { count, revision });
                Assert.That(((ValueTuple<int, long>)getHomeReward.Invoke(module, null)).Item1, Is.Zero);
                var model = new GridSearchBoardModel(config, GetOpenArgs(ui).GetStage(1), 3);
                model.Dig(0);
                GetOpenArgs(ui).StateChanged(model.CreateSnapshot());
                module.ShutdownAsync().GetAwaiter().GetResult();
                Assert.That(facts.Handler, Is.Null);
                module = new GridSearchActivityModule(config);
                module.InitializeAsync(new Context(storage, ui, clock, facts: facts), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                facts.Publish(win);
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(2));
                facts.Publish(new ActivityLevelCompletedFact("loss", "HexaAway", "session", 2, clock.UtcNow, "21", false));
                clock.UtcNow = config.ScheduleConfig.EndUtc;
                facts.Publish(new ActivityLevelCompletedFact("expired", "HexaAway", "session", 3, clock.UtcNow, "21", true));
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(2));
                clock.UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1);
                so.Update(); so.FindProperty("m_PickaxesPerWin").intValue = 0; so.ApplyModifiedPropertiesWithoutUndo();
                facts.Publish(new ActivityLevelCompletedFact("disabled", "HexaAway", "session", 4, clock.UtcNow, "21", true));
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(2));
                Assert.That(((ValueTuple<int, long>)getHomeReward.Invoke(module, null)).Item1, Is.Zero);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); UnityEngine.Object.DestroyImmediate(config); }
        }

        [Test]
        public void WinPickaxes_ExistingBalanceIsKeptAndOverflowSaturates()
        {
            var config = LoadConfig();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1) };
            var storage = new Storage();
            storage.Seed("{\"eventId\":1,\"stepId\":1,\"pickaxeCount\":99}");
            var facts = new Facts(); var ui = new UI(); var module = new GridSearchActivityModule(config);
            try
            {
                module.InitializeAsync(new Context(storage, ui, clock, facts: facts), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                Assert.That(GetOpenArgs(ui).PickaxeCount, Is.EqualTo(99));
                facts.Publish(new ActivityLevelCompletedFact("legacy-win", "HexaAway", "session", 1, clock.UtcNow, "21", true));
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(99 + config.PickaxesPerWin));
                InvokeTestVoid(module, "SetTestPickaxeCount", int.MaxValue);
                facts.Publish(new ActivityLevelCompletedFact("max-win", "HexaAway", "session", 2, clock.UtcNow, "22", true));
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(int.MaxValue));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void WinPickaxes_FinalStageCompletionDiscardsHomeFlightsBeforeClaimingChest()
        {
            var config = LoadConfig();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1) };
            var storage = new Storage();
            storage.Seed("{\"eventId\":1,\"stepId\":5,\"pickaxeCount\":300}");
            var facts = new Facts();
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            var getPending = typeof(GridSearchActivityModule).GetMethod("GetPendingHomePickaxes",
                BindingFlags.Instance | BindingFlags.NonPublic);
            try
            {
                module.InitializeAsync(new Context(storage, ui, clock, facts: facts), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                var board = GetOpenArgs(ui);
                Assert.That(board.StepId, Is.EqualTo(GridSearchRewardConfig.RewardCount));
                facts.Publish(new ActivityLevelCompletedFact("before-final-dig", "HexaAway", "session", 1,
                    clock.UtcNow, "20", true));
                var pending = ((int Count, long Revision))getPending.Invoke(module, null);
                Assert.That(pending.Count, Is.EqualTo(config.PickaxesPerWin).And.GreaterThan(0));

                var model = new GridSearchBoardModel(config, board.GetStage(board.StepId), board.GetPickaxeCount());
                int cellCount = model.Stage.CellCount * model.Stage.CellCount;
                for (int cellId = 0; cellId < cellCount && !model.IsStageComplete; cellId++)
                    model.Dig(cellId);
                Assert.That(model.IsStageComplete, Is.True);
                board.StateChanged(model.CreateSnapshot());
                Assert.That(((int Count, long Revision))getPending.Invoke(module, null), Is.EqualTo((0, 0L)));

                facts.Publish(new ActivityLevelCompletedFact("after-final-dig", "HexaAway", "session", 2,
                    clock.UtcNow, "21", true));
                Assert.That(board.GetPickaxeCount(), Is.EqualTo(model.PickaxeCount + config.PickaxesPerWin));
                Assert.That(((int Count, long Revision))getPending.Invoke(module, null), Is.EqualTo((0, 0L)));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void ReopeningEntry_RestoresLatestSnapshotFromMemoryAndStorage()
        {
            GridSearchActivityConfig config = LoadConfig();
            var storage = new Storage();
            var firstUi = new UI();
            var firstModule = new GridSearchActivityModule(config);
            firstModule.InitializeAsync(new Context(storage, firstUi), default).GetAwaiter().GetResult();
            firstModule.OpenEntryAsync("main", default).GetAwaiter().GetResult();

            GridSearchBoardOpenArgs initialArgs = GetOpenArgs(firstUi);
            var model = new GridSearchBoardModel(config, initialArgs.GetStage(3), 41);
            IReadOnlyList<int> gemCells = model.GetCellsForGem(model.Stage.Gems[0].GemId);
            model.Dig(gemCells[0]);
            GridSearchBoardSnapshot expected = model.CreateSnapshot();
            initialArgs.StateChanged(expected);

            firstModule.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            AssertOpenArgs(GetOpenArgs(firstUi), expected);
            Assert.That(storage.WriteCount, Is.GreaterThan(0));
            Assert.That(storage.SchemaVersion, Is.EqualTo(3));

            firstModule.ShutdownAsync().GetAwaiter().GetResult();

            var restoredUi = new UI();
            var restoredModule = new GridSearchActivityModule(config);
            restoredModule.InitializeAsync(new Context(storage, restoredUi), default).GetAwaiter().GetResult();
            restoredModule.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            AssertOpenArgs(GetOpenArgs(restoredUi), expected);
            restoredModule.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void CompletedNonFinalStage_RestoresAtFollowingStage()
        {
            GridSearchActivityConfig config = LoadConfig();
            var storage = new Storage();
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui), default).GetAwaiter().GetResult();
            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();

            var model = new GridSearchBoardModel(config, GetOpenArgs(ui).GetStage(2), 99);
            int cellCount = model.Stage.CellCount * model.Stage.CellCount;
            for (int cellId = 0; cellId < cellCount && !model.IsStageComplete; cellId++)
                model.Dig(cellId);
            Assert.That(model.IsStageComplete, Is.True);

            GetOpenArgs(ui).StateChanged(model.CreateSnapshot());
            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            GridSearchBoardOpenArgs restored = GetOpenArgs(ui);
            Assert.That(restored.EventId, Is.EqualTo(1));
            Assert.That(restored.StepId, Is.EqualTo(3));
            Assert.That(restored.PickaxeCount, Is.EqualTo(model.PickaxeCount));
            Assert.That(restored.OpenCellIds, Is.Empty);
            Assert.That(restored.CollectedGemIds, Is.Empty);
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void CompletedStage_ClaimPersistsAndCannotGrantTwice()
        {
            GridSearchActivityConfig config = LoadConfig();
            var storage = new Storage();
            var ui = new UI();
            var rewards = new Rewards();
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, rewards: rewards), default)
                .GetAwaiter().GetResult();
            var publishedBadgeCounts = new List<int>();
            module.EntriesChanged += () => publishedBadgeCounts.Add(module.GetEntries()[0].BadgeCount);
            Assert.That(module.GetEntries()[0].BadgeCount, Is.Zero);
            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();

            var model = new GridSearchBoardModel(config, GetOpenArgs(ui).GetStage(1), 99);
            int cellCount = model.Stage.CellCount * model.Stage.CellCount;
            for (int cellId = 0; cellId < cellCount && !model.IsStageComplete; cellId++)
                model.Dig(cellId);
            Assert.That(model.IsStageComplete, Is.True);
            GetOpenArgs(ui).StateChanged(model.CreateSnapshot());
            Assert.That(publishedBadgeCounts, Is.EqualTo(new[] { 1 }));

            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            GridSearchBoardOpenArgs claimArgs = GetOpenArgs(ui);
            Assert.That(claimArgs.StepId, Is.EqualTo(2));
            Assert.That(claimArgs.ClaimedRewardStepIds, Is.Empty);
            Assert.That(claimArgs.ClaimRewardAsync, Is.Not.Null);

            ActivityRewardReceipt first = claimArgs.ClaimRewardAsync(1).GetAwaiter().GetResult();
            ActivityRewardReceipt repeated = claimArgs.ClaimRewardAsync(1).GetAwaiter().GetResult();
            Assert.That(first.Status, Is.EqualTo(ActivityRewardStatus.Granted));
            Assert.That(repeated.Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
            Assert.That(publishedBadgeCounts, Is.EqualTo(new[] { 1, 0 }));
            Assert.That(rewards.Grants, Is.EqualTo(1));
            Assert.That(storage.SchemaVersion, Is.EqualTo(3));

            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            Assert.That(GetOpenArgs(ui).ClaimedRewardStepIds, Does.Contain(1));
            module.ShutdownAsync().GetAwaiter().GetResult();

            var restoredUi = new UI();
            var restoredModule = new GridSearchActivityModule(config);
            restoredModule.InitializeAsync(new Context(storage, restoredUi, rewards: rewards), default)
                .GetAwaiter().GetResult();
            Assert.That(restoredModule.GetEntries()[0].BadgeCount, Is.Zero);
            restoredModule.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            GridSearchBoardOpenArgs restoredArgs = GetOpenArgs(restoredUi);
            Assert.That(restoredArgs.ClaimedRewardStepIds, Does.Contain(1));
            Assert.That(restoredArgs.ClaimRewardAsync(1).GetAwaiter().GetResult().Status,
                Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
            Assert.That(rewards.Grants, Is.EqualTo(1));
            restoredModule.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void EntryAndPageArgs_UseConfiguredScheduleAndActivityClock()
        {
            GridSearchActivityConfig config = LoadConfig();
            var storage = new Storage();
            var ui = new UI();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddHours(6) };
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();

            IReadOnlyList<ActivityEntryInfo> entries = module.GetEntries();
            Assert.That(entries.Count, Is.EqualTo(1));
            Assert.That(entries[0].CountdownEndUtc, Is.EqualTo(config.ScheduleConfig.EndUtc));

            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            GridSearchBoardOpenArgs args = GetOpenArgs(ui);
            Assert.That(args.EventId, Is.EqualTo(config.ScheduleConfig.EventId));
            Assert.That(args.CountdownEndUtc, Is.EqualTo(config.ScheduleConfig.EndUtc));
            Assert.That(args.UtcNow, Is.Not.Null);
            Assert.That(args.UtcNow(), Is.EqualTo(clock.UtcNow));

            var createStartCountdown = typeof(GridSearchActivityModule).GetMethod("CreateStartCountdownSource",
                BindingFlags.Instance | BindingFlags.NonPublic);
            var remainingSeconds = (Func<long>)createStartCountdown.Invoke(module, null);
            Assert.That(remainingSeconds(), Is.EqualTo((long)(args.CountdownEndUtc.Value - clock.UtcNow).TotalSeconds));
            clock.UtcNow = args.CountdownEndUtc.Value.AddMilliseconds(-500);
            Assert.That(remainingSeconds(), Is.EqualTo(1L));
            clock.UtcNow = args.CountdownEndUtc.Value.AddSeconds(1);
            Assert.That(remainingSeconds(), Is.Zero);
            Assert.That(createStartCountdown.Invoke(module, null), Is.Null);

            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void SupplementalPages_OpenThroughTheirRegisteredKeys()
        {
            GridSearchActivityConfig config = LoadConfig();
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(new Storage(), ui), default).GetAwaiter().GetResult();

            module.OpenStartAsync().GetAwaiter().GetResult();
            Assert.That(ui.LastRequest.PageKey, Is.EqualTo(GridSearchPageKeys.Start));
            Assert.That(ui.LastRequest.Arguments, Is.SameAs(module));
            module.OpenDetailsAsync().GetAwaiter().GetResult();
            Assert.That(ui.LastRequest.PageKey, Is.EqualTo(GridSearchPageKeys.Details));
            Assert.That(ui.LastRequest.Arguments, Is.SameAs(module));
            module.OpenEndAsync().GetAwaiter().GetResult();
            Assert.That(ui.LastRequest.PageKey, Is.EqualTo(GridSearchPageKeys.End));
            Assert.That(ui.LastRequest.Arguments, Is.SameAs(module));
            module.OpenMainAsync().GetAwaiter().GetResult();
            Assert.That(ui.LastRequest.PageKey, Is.EqualTo(GridSearchPageKeys.Main));
            Assert.That(ui.LastRequest.Arguments, Is.TypeOf<GridSearchBoardOpenArgs>());

            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void CurrentSnapshotRestoresTheSelectedEvent()
        {
            GridSearchActivityConfig config = LoadConfig();
            var storage = new Storage();
            storage.Seed("{\"eventId\":2,\"stepId\":4,\"pickaxeCount\":12,\"openCellIds\":[]," +
                "\"collectedGemIds\":[]}");
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui), default).GetAwaiter().GetResult();
            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();

            GridSearchBoardOpenArgs args = GetOpenArgs(ui);
            Assert.That(args.EventId, Is.EqualTo(2));
            Assert.That(args.StepId, Is.EqualTo(4));
            Assert.That(args.PickaxeCount, Is.EqualTo(12));
            Assert.That(args.OpenCellIds, Is.Empty);
            Assert.That(args.CollectedGemIds, Is.Empty);
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void TestMode_PickaxesApplyIndependently_AndStageSelectionPreservesThem()
        {
            GridSearchActivityConfig config = LoadConfig();
            var storage = new Storage();
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            var testMode = new GridSearchTestModeModule(module);
            Assert.That(testMode.OwnerId, Is.EqualTo(GridSearchActivityModule.Id));
            Assert.That(testMode.PageName, Is.EqualTo("格子探索"));
            Assert.That(testMode.ModuleName, Is.EqualTo("Progress"));

            module.InitializeAsync(new Context(storage, ui), default).GetAwaiter().GetResult();
            InvokeTestVoid(module, "SetTestPickaxeCount", 321);
            Assert.That(ui.CloseAllCount, Is.Zero,
                "Changing pickaxes must not require opening or closing a GridSearch stage.");
            InvokeTestUniTask(module, "OpenTestStageAsync", 2, 4, CancellationToken.None);

            Assert.That(ui.CloseAllCount, Is.EqualTo(1));
            GridSearchBoardOpenArgs selected = GetOpenArgs(ui);
            Assert.That(selected.EventId, Is.EqualTo(2));
            Assert.That(selected.StepId, Is.EqualTo(4));
            Assert.That(selected.PickaxeCount, Is.EqualTo(321));
            Assert.That(selected.OpenCellIds, Is.Empty);
            Assert.That(selected.CollectedGemIds, Is.Empty);

            InvokeTestVoid(module, "SetTestPickaxeCount", 456);
            Assert.That(ui.CloseAllCount, Is.EqualTo(1));
            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            Assert.That(GetOpenArgs(ui).PickaxeCount, Is.EqualTo(456));

            InvokeTestUniTask(module, "ResetTestStateAsync", CancellationToken.None);
            Assert.That(ui.CloseAllCount, Is.EqualTo(2));
            module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
            GridSearchBoardOpenArgs reset = GetOpenArgs(ui);
            Assert.That(reset.EventId, Is.EqualTo(config.ScheduleConfig.EventId));
            Assert.That(reset.StepId, Is.EqualTo(1));
            Assert.That(reset.PickaxeCount, Is.Zero);
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        private static GridSearchBoardOpenArgs GetOpenArgs(UI ui)
        {
            Assert.That(ui.LastRequest, Is.Not.Null);
            Assert.That(ui.LastRequest.Arguments, Is.TypeOf<GridSearchBoardOpenArgs>());
            return (GridSearchBoardOpenArgs)ui.LastRequest.Arguments;
        }

        [Test]
        public void Pickaxe_StaysActivityOwnedAndMixedClaimUpdatesSavedBalanceOnce()
        {
            var definition = AssetDatabase.LoadAssetAtPath<RewardDefinitionSO>("Assets/GameMain/Activities/GridSearch/ScriptableObjects/Rewards/Definitions/grid_search_pickaxe.asset");
            Assert.That(definition.Scope, Is.EqualTo("GridSearch"));
            Assert.That(definition.ResourceKey, Is.EqualTo("grid_search.pickaxe"));
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalogSO>("Assets/GameMain/ScriptableObjects/Reward/RewardCatalog.asset");
            Assert.IsFalse(catalog.Contains(definition));
            Assert.That(RewardDefinitionPicker.LoadDefinitions(LoadConfig().GetStageReward(1, 3)), Does.Contain(definition));
            Assert.That(RewardDefinitionPicker.LoadDefinitions(catalog), Has.No.Member(definition));
            Assert.IsFalse(RewardQuantityUtility.TryResolve(new RewardEntry(definition, RewardGrantMode.AddQuantity, 5), 1, out _, out _));
            var storage = new Storage();
            storage.Seed("{\"eventId\":1,\"stepId\":4,\"pickaxeCount\":10}");
            var ui = new UI();
            var rewards = new Rewards();
            var module = new GridSearchActivityModule(LoadConfig());
            module.InitializeAsync(new Context(storage, ui, rewards: rewards), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            var args = GetOpenArgs(ui);
            Assert.That(module.ClaimRewardAsync(3).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
            Assert.That(args.GetPickaxeCount(), Is.EqualTo(15));
            foreach (var item in rewards.LastRequest.Items) Assert.That(item.ResourceKey, Is.Not.EqualTo("grid_search.pickaxe"));
            Assert.That(module.ClaimRewardAsync(3).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
            Assert.That(rewards.Grants, Is.EqualTo(1));
            module.ShutdownAsync().GetAwaiter().GetResult();
            module = new GridSearchActivityModule(LoadConfig());
            module.InitializeAsync(new Context(storage, ui, rewards: rewards), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            Assert.That(GetOpenArgs(ui).PickaxeCount, Is.EqualTo(15));
            Assert.That(module.ClaimRewardAsync(3).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
            var board = new GridSearchBoardModel(LoadConfig(), GetOpenArgs(ui).GetStage(4), 15);
            board.Dig(0);
            GetOpenArgs(ui).StateChanged(board.CreateSnapshot());
            Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(14));
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Pickaxe_FailedExternalGrantOrOverflowNeverCreditsLocalReward(bool overflow)
        {
            var storage = new Storage();
            storage.Seed("{\"eventId\":1,\"stepId\":4,\"pickaxeCount\":" + (overflow ? int.MaxValue : 10) + "}");
            var ui = new UI();
            var rewards = new Rewards { Result = ActivityRewardStatus.Failed };
            var module = new GridSearchActivityModule(LoadConfig());
            module.InitializeAsync(new Context(storage, ui, rewards: rewards), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            Assert.That(module.ClaimRewardAsync(3).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Failed));
            Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(overflow ? int.MaxValue : 10));
            Assert.That(rewards.Grants, Is.EqualTo(overflow ? 0 : 1));
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void Pickaxe_LocalOnlyRewardAndSaveRetryDoNotNeedPublicReceiverOrDuplicateCredit()
        {
            var config = UnityEngine.Object.Instantiate(LoadConfig());
            var table = UnityEngine.Object.Instantiate(config.RewardConfig);
            var bundle = UnityEngine.Object.Instantiate(table.Rewards[0]);
            var definition = AssetDatabase.LoadAssetAtPath<RewardDefinitionSO>("Assets/GameMain/Activities/GridSearch/ScriptableObjects/Rewards/Definitions/grid_search_pickaxe.asset");
            bundle.ConfigureEntries(new[] { new RewardEntry(definition, RewardGrantMode.AddQuantity, 4) });
            var so = new SerializedObject(table);
            so.FindProperty("m_Rewards").GetArrayElementAtIndex(0).objectReferenceValue = bundle;
            so.ApplyModifiedPropertiesWithoutUndo();
            so = new SerializedObject(config);
            so.FindProperty("m_RewardConfig").objectReferenceValue = table;
            so.ApplyModifiedPropertiesWithoutUndo();
            var storage = new Storage();
            storage.Seed("{\"eventId\":1,\"stepId\":2,\"pickaxeCount\":0}");
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            try
            {
                module.InitializeAsync(new Context(storage, ui), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                storage.FailWrites = true;
                Assert.Throws<System.IO.IOException>(() => module.ClaimRewardAsync(1).GetAwaiter().GetResult());
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(4));
                storage.FailWrites = false;
                Assert.That(module.ClaimRewardAsync(1).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
                Assert.That(GetOpenArgs(ui).GetPickaxeCount(), Is.EqualTo(4));
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new GridSearchActivityModule(config);
                module.InitializeAsync(new Context(storage, ui), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                Assert.That(GetOpenArgs(ui).PickaxeCount, Is.EqualTo(4));
                Assert.That(module.ClaimRewardAsync(1).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
            }
            finally
            {
                storage.FailWrites = false;
                module.ShutdownAsync().GetAwaiter().GetResult();
                UnityEngine.Object.DestroyImmediate(bundle);
                UnityEngine.Object.DestroyImmediate(table);
                UnityEngine.Object.DestroyImmediate(config);
            }
        }

        [Test]
        public void RandomLayouts_PersistBeforeDigAndAcrossReloadCollectionAndStageTransition()
        {
            var config = LoadConfig();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1) };
            var storage = new Storage();
            var ui = new UI();
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            string[] layouts = new string[5];
            for (int step = 1; step <= 5; step++)
                layouts[step - 1] = UnityEngine.JsonUtility.ToJson(GetOpenArgs(ui).GetStage(step));
            Assert.That(storage.Payload, Does.Contain("\"layouts\""));
            module.ShutdownAsync().GetAwaiter().GetResult();
            module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            for (int step = 1; step <= 5; step++)
                Assert.That(UnityEngine.JsonUtility.ToJson(GetOpenArgs(ui).GetStage(step)), Is.EqualTo(layouts[step - 1]));
            var model = new GridSearchBoardModel(config, GetOpenArgs(ui).GetStage(1), 99);
            int gemId = model.Stage.Gems[0].GemId;
            foreach (int cell in model.GetCellsForGem(gemId)) model.Dig(cell);
            GetOpenArgs(ui).StateChanged(model.CreateSnapshot());
            module.ShutdownAsync().GetAwaiter().GetResult();
            module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            Assert.That(GetOpenArgs(ui).CollectedGemIds, Does.Contain(gemId));
            Assert.That(UnityEngine.JsonUtility.ToJson(GetOpenArgs(ui).GetStage(1)), Is.EqualTo(layouts[0]));
            for (int cell = 0; cell < 16; cell++) model.Dig(cell);
            GetOpenArgs(ui).StateChanged(model.CreateSnapshot());
            // Exit immediately after completion, before the UI's incoming-board animation.
            module.ShutdownAsync().GetAwaiter().GetResult();
            module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
            module.OpenMainAsync().GetAwaiter().GetResult();
            Assert.That(GetOpenArgs(ui).StepId, Is.EqualTo(2));
            Assert.That(UnityEngine.JsonUtility.ToJson(GetOpenArgs(ui).GetStage(2)), Is.EqualTo(layouts[1]));
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [Test]
        public void LayoutSaveFailure_DoesNotOpenAnUncommittedBoard()
        {
            var config = LoadConfig();
            var storage = new Storage();
            var ui = new UI();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1) };
            var module = new GridSearchActivityModule(config);
            module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
            storage.FailWrites = true;
            Assert.Throws<System.IO.IOException>(() => module.OpenMainAsync().GetAwaiter().GetResult());
            Assert.That(ui.LastRequest, Is.Null);
            storage.FailWrites = false;
            module.OpenMainAsync().GetAwaiter().GetResult();
            Assert.That(GetOpenArgs(ui).GetStage(1), Is.Not.Null);
            module.ShutdownAsync().GetAwaiter().GetResult();
        }

        [UnityTest]
        public IEnumerator FoodRandomBoard_RuntimeClickAndReopenKeepPlacementsAndAlignment()
        {
            Selection.objects = Array.Empty<UnityEngine.Object>();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            float deadline = UnityEngine.Time.realtimeSinceStartup + 60;
            while (GameEntry.CustomConfig?.RewardCatalog == null)
            {
                Assert.That(UnityEngine.Time.realtimeSinceStartup, Is.LessThan(deadline));
                yield return null;
            }
            var config = LoadConfig();
            var storage = new Storage();
            var ui = new UI();
            var clock = new Clock { UtcNow = config.ScheduleConfig.StartUtc.AddMinutes(1) };
            var module = new GridSearchActivityModule(config);
            var canvasObject = new UnityEngine.GameObject("GridSearchFoodTestCanvas", typeof(UnityEngine.Canvas),
                typeof(UnityEngine.UI.CanvasScaler));
            var canvas = canvasObject.GetComponent<UnityEngine.Canvas>();
            canvas.renderMode = UnityEngine.RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = canvasObject.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new UnityEngine.Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0.5f;
            UnityEngine.GameObject page = null;
            try
            {
                module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
                InvokeTestUniTask(module, "OpenTestStageAsync", 1, 5, CancellationToken.None);
                InvokeTestVoid(module, "SetTestPickaxeCount", 99);
                module.OpenMainAsync().GetAwaiter().GetResult();
                var prefab = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
                    "Assets/GameMain/Activities/GridSearch/UI/GridSearchMainUIPanel.prefab");
                page = UnityEngine.Object.Instantiate(prefab, canvasObject.transform);
                var panel = page.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(GetOpenArgs(ui));
                string before = UnityEngine.JsonUtility.ToJson(panel.Model.Stage);
                foreach (var image in panel.CurrentGridArea.GetComponentsInChildren<UnityEngine.UI.Image>())
                {
                    if (image.name != "Gem" || !image.transform.parent.name.StartsWith("PuzzleGem_")) continue;
                    var hole = image.transform.parent.Find("Hole").GetComponent<UnityEngine.UI.Image>();
                    Assert.That(image.rectTransform.sizeDelta.x / image.sprite.rect.width,
                        Is.EqualTo(hole.rectTransform.sizeDelta.x / hole.sprite.rect.width).Within(0.0001f));
                    Assert.That(image.rectTransform.sizeDelta.y / image.sprite.rect.height,
                        Is.EqualTo(hole.rectTransform.sizeDelta.y / hole.sprite.rect.height).Within(0.0001f));
                    Assert.That(AssetDatabase.GetAssetPath(image.sprite), Does.Contain("/Textures/Food/"));
                }
                // Reveal only the visual cover for a screenshot; model progress remains untouched.
                foreach (var cell in panel.CurrentGridArea.GetComponentsInChildren<GridSearchCellView>())
                    cell.SetOpenedImmediate();
                yield return null;
                string screenshot = System.IO.Path.GetFullPath(System.IO.Path.Combine(UnityEngine.Application.dataPath,
                    "../Library/TestResults/GridSearch/FoodRandomBoard.png"));
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(screenshot));
                UnityEngine.ScreenCapture.CaptureScreenshot(screenshot);
                // EditMode-hosted UnityTests continue to accept only null yields after EnterPlayMode.
                yield return null;
                yield return null;
                typeof(GridSearchMainUIPanel).GetMethod("ApplyRestoredState", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(panel, null);
                int cellId = panel.Model.GetCellsForGem(panel.Model.Stage.Gems[0].GemId)[0];
                typeof(GridSearchMainUIPanel).GetMethod("HandleCellClicked", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(panel, new object[] { cellId });
                Assert.That(panel.Model.IsCellOpen(cellId), Is.True);
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(98));
                typeof(GridSearchMainUIPanel).GetMethod("ResetRuntimeBoard", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(panel, null);
                UnityEngine.Object.Destroy(page);
                yield return null;
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new GridSearchActivityModule(config);
                module.InitializeAsync(new Context(storage, ui, clock), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                page = UnityEngine.Object.Instantiate(prefab, canvasObject.transform);
                panel = page.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(GetOpenArgs(ui));
                Assert.That(UnityEngine.JsonUtility.ToJson(panel.Model.Stage), Is.EqualTo(before));
                Assert.That(panel.Model.IsCellOpen(cellId), Is.True);
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(98));
                typeof(GridSearchMainUIPanel).GetMethod("ResetRuntimeBoard", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(panel, null);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
                if (page != null) UnityEngine.Object.Destroy(page);
                UnityEngine.Object.Destroy(canvasObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator KitchenTray_RuntimeTransitionAndLocalizedClaimKeepCurrentTheme()
        {
            Selection.objects = Array.Empty<UnityEngine.Object>();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            float deadline = UnityEngine.Time.realtimeSinceStartup + 60;
            while (GameEntry.CustomConfig?.RewardCatalog == null || UGuiForm.TMP_MainFont == null)
            {
                Assert.That(UnityEngine.Time.realtimeSinceStartup, Is.LessThan(deadline));
                yield return null;
            }
            var config = LoadConfig();
            var module = new GridSearchActivityModule(config);
            var ui = new UI();
            var canvasObject = new UnityEngine.GameObject("GridSearchTrayTestCanvas", typeof(UnityEngine.Canvas),
                typeof(UnityEngine.UI.CanvasScaler));
            var canvas = canvasObject.GetComponent<UnityEngine.Canvas>();
            canvas.renderMode = UnityEngine.RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30000;
            var scaler = canvasObject.GetComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new UnityEngine.Vector2(1080, 2400);
            scaler.matchWidthOrHeight = .5f;
            UnityEngine.GameObject page = null;
            try
            {
                module.InitializeAsync(new Context(new Storage(), ui), default).GetAwaiter().GetResult();
                InvokeTestUniTask(module, "OpenTestStageAsync", 1, 2, CancellationToken.None);
                InvokeTestVoid(module, "SetTestPickaxeCount", 99);
                module.OpenMainAsync().GetAwaiter().GetResult();
                page = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
                    "Assets/GameMain/Activities/GridSearch/UI/GridSearchMainUIPanel.prefab"), canvasObject.transform);
                var panel = page.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(GetOpenArgs(ui));
                panel.InitLocalization();
                yield return null;
                UnityEngine.Canvas.ForceUpdateCanvases();
                var claim = page.transform.Find("SafeArea/RewardArea/ChestArea/Chest_1/Btn_Claim");
                Assert.That(claim.gameObject.activeSelf, Is.True);
                var label = claim.GetComponentInChildren<TMPro.TMP_Text>(true);
                label.ForceMeshUpdate();
                Assert.That(label.isTextOverflowing, Is.False, label.text);
                foreach (var text in page.GetComponentsInChildren<TMPro.TMP_Text>(true))
                    foreach (char character in text.text)
                        if (!char.IsControl(character) && character != ' ' && character != '<' && character != '>')
                            Assert.That(text.font.HasCharacter(character), Is.True, $"{text.name}: {character}, font={text.font.name}, path={AssetDatabase.GetAssetPath(text.font)}, main={UGuiForm.TMP_MainFont?.name}, glyphs={text.font.characterTable.Count}");
                string directory = System.IO.Path.GetFullPath("Library/TestResults/GridSearch");
                System.IO.Directory.CreateDirectory(directory);
                UnityEngine.ScreenCapture.CaptureScreenshot(directory + "/KitchenTray-Rest.png");
                yield return null;
                yield return null;
                var outgoing = panel.CurrentGridArea;
                float restY = outgoing.anchoredPosition.y;
                var traySprite = outgoing.Find("BG").GetComponent<UnityEngine.UI.Image>().sprite;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                bool completed = false;
                typeof(GridSearchMainUIPanel).GetMethod("PlayGridSwitch", flags).Invoke(panel,
                    new object[] { GetOpenArgs(ui).GetStage(3), 99, (Action)(() => completed = true) });
                panel.InitLocalization();
                var incoming = panel.CurrentGridArea;
                var tween = (DG.Tweening.Tween)typeof(GridSearchMainUIPanel).GetField("m_GridTransitionTween", flags).GetValue(panel);
                DG.Tweening.TweenExtensions.Pause(tween);
                DG.Tweening.TweenExtensions.Goto(tween, DG.Tweening.TweenExtensions.Duration(tween) * .5f, false);
                Assert.That(outgoing.anchoredPosition.y, Is.GreaterThan(restY));
                Assert.That(incoming.anchoredPosition.y, Is.LessThan(restY));
                Assert.That(incoming.Find("BG").GetComponent<UnityEngine.UI.Image>().sprite, Is.SameAs(traySprite));
                Assert.That(incoming.Find("Count_base_frame/Icon"), Is.Not.Null);
                UnityEngine.ScreenCapture.CaptureScreenshot(directory + "/KitchenTray-Switch.png");
                yield return null;
                yield return null;
                DG.Tweening.TweenExtensions.Complete(tween, true);
                yield return null;
                Assert.That(completed, Is.True);
                Assert.That(outgoing == null, Is.True);
                Assert.That(incoming.anchoredPosition.y, Is.EqualTo(restY));
                Assert.That(incoming.Find("GemRoot").GetComponent<UnityEngine.RectTransform>().anchoredPosition,
                    Is.EqualTo(incoming.Find("GridPanel").GetComponent<UnityEngine.RectTransform>().anchoredPosition));
                UnityEngine.ScreenCapture.CaptureScreenshot(directory + "/KitchenTray-Next.png");
                yield return null;
                yield return null;
                typeof(GridSearchMainUIPanel).GetMethod("ResetRuntimeBoard", flags).Invoke(panel, null);
                panel.InitializeBoard(GetOpenArgs(ui));
                yield return null;
                Assert.That(panel.CurrentGridArea.anchoredPosition.y, Is.EqualTo(restY));
                Assert.That(panel.CurrentGridArea.Find("Count_base_frame").gameObject.activeSelf, Is.True);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
                if (page != null) UnityEngine.Object.Destroy(page);
                UnityEngine.Object.Destroy(canvasObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator Pickaxe_RuntimePageRefreshesRewardThenPersistsConsumption()
        {
            Selection.objects = Array.Empty<UnityEngine.Object>();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            float deadline = UnityEngine.Time.realtimeSinceStartup + 60;
            while (GameEntry.CustomConfig?.RewardCatalog == null)
            {
                Assert.That(UnityEngine.Time.realtimeSinceStartup, Is.LessThan(deadline));
                yield return null;
            }
            var storage = new Storage();
            storage.Seed("{\"eventId\":1,\"stepId\":4,\"pickaxeCount\":0}");
            var ui = new UI();
            var module = new GridSearchActivityModule(LoadConfig());
            var canvas = new UnityEngine.GameObject("GridSearchPickaxeTestCanvas", typeof(UnityEngine.Canvas));
            UnityEngine.GameObject page = null;
            var facts = new Facts();
            var clock = new Clock { UtcNow = LoadConfig().ScheduleConfig.StartUtc.AddMinutes(1) };
            try
            {
                module.InitializeAsync(new Context(storage, ui, clock, rewards: new Rewards(), facts: facts), default).GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                var prefab = AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>("Assets/GameMain/Activities/GridSearch/UI/GridSearchMainUIPanel.prefab");
                page = UnityEngine.Object.Instantiate(prefab, canvas.transform);
                var panel = page.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(GetOpenArgs(ui));
                var count = page.transform.Find("SafeArea/GameArea/GridArea/Count_base_frame/CountText").GetComponent<TMPro.TMP_Text>();
                Assert.That(count.text, Is.EqualTo("x0"));
                var method = typeof(GridSearchMainUIPanel).GetMethod("ClaimRewardAsync", BindingFlags.Instance | BindingFlags.NonPublic);
                // Claim now includes the reward popup and flights; wait for its real asynchronous completion.
                yield return ((UniTask)method.Invoke(panel, new object[] { 3 })).ToCoroutine();
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(5));
                Assert.That(count.text, Is.EqualTo("x5"));
                ((UniTask)method.Invoke(panel, new object[] { 3 })).GetAwaiter().GetResult();
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(5));
                facts.Publish(new ActivityLevelCompletedFact("page-win", "HexaAway", "session", 1, clock.UtcNow, "21", true));
                int afterWin = 5 + LoadConfig().PickaxesPerWin;
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(afterWin));
                Assert.That(count.text, Is.EqualTo("x" + afterWin));
                panel.Model.Dig(0);
                typeof(GridSearchMainUIPanel).GetMethod("PublishState", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel, null);
                module.OpenMainAsync().GetAwaiter().GetResult();
                Assert.That(GetOpenArgs(ui).PickaxeCount, Is.EqualTo(afterWin - 1));
                typeof(GridSearchMainUIPanel).GetMethod("ResetRuntimeBoard", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(panel, null);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
                if (page != null) UnityEngine.Object.Destroy(page);
                UnityEngine.Object.Destroy(canvas);
            }
            yield return null;
            UnityGameFramework.Runtime.GameEntry.Shutdown(UnityGameFramework.Runtime.ShutdownType.None);
            yield return null;
            yield return null;
            DG.Tweening.DOTween.Clear(true);
            yield return null;
            yield return new ExitPlayMode();
        }

        [UnityTearDown]
        public IEnumerator LeavePickaxePlayMode()
        {
            if (s_TestConfig != null)
            {
                UnityEngine.Object.DestroyImmediate(s_TestConfig.ScheduleConfig);
                UnityEngine.Object.DestroyImmediate(s_TestConfig);
                s_TestConfig = null;
            }
            if (UnityEngine.Application.isPlaying) yield return new ExitPlayMode();
        }

        private static void AssertOpenArgs(GridSearchBoardOpenArgs actual, GridSearchBoardSnapshot expected)
        {
            Assert.That(actual.EventId, Is.EqualTo(expected.EventId));
            Assert.That(actual.StepId, Is.EqualTo(expected.StepId));
            Assert.That(actual.PickaxeCount, Is.EqualTo(expected.PickaxeCount));
            Assert.That(actual.OpenCellIds, Is.EquivalentTo(expected.OpenCellIds));
            Assert.That(actual.CollectedGemIds, Is.EquivalentTo(expected.CollectedGemIds));
        }

        private static void InvokeTestUniTask(GridSearchActivityModule module, string methodName,
            params object[] arguments)
        {
            MethodInfo method = typeof(GridSearchActivityModule).GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            var task = (UniTask)method.Invoke(module, arguments);
            task.GetAwaiter().GetResult();
        }

        private static void InvokeTestVoid(GridSearchActivityModule module, string methodName,
            params object[] arguments)
        {
            MethodInfo method = typeof(GridSearchActivityModule).GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null);
            method.Invoke(module, arguments);
        }

        private static GridSearchActivityConfig s_TestConfig;

        private static GridSearchActivityConfig LoadConfig()
        {
            if (s_TestConfig != null) return s_TestConfig;
            GridSearchActivityConfig asset = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(ConfigPath);
            Assert.That(asset, Is.Not.Null);
            s_TestConfig = UnityEngine.Object.Instantiate(asset);
            var schedule = UnityEngine.Object.Instantiate(asset.ScheduleConfig);
            // Board tests use a fixed open period and explicit EventIds; weekly selection is tested separately.
            var scheduleObject = new SerializedObject(schedule);
            scheduleObject.FindProperty("m_WeeklySchedule.Enabled").boolValue = false;
            scheduleObject.FindProperty("m_ContentSelection.Enabled").boolValue = false;
            scheduleObject.ApplyModifiedPropertiesWithoutUndo();
            var configObject = new SerializedObject(s_TestConfig);
            configObject.FindProperty("m_ScheduleConfig").objectReferenceValue = schedule;
            configObject.ApplyModifiedPropertiesWithoutUndo();
            return s_TestConfig;
        }

        [Serializable]
        private sealed class GridSearchBoardOpenArgsData
        {
            public int eventId;
        }

        private sealed class Storage : IActivityStorage
        {
            public string Payload { get; private set; }
            public int SchemaVersion { get; private set; }
            public int WriteCount { get; private set; }
            public bool FailWrites;

            public void Seed(string payload)
            {
                var config = LoadConfig();
                var board = UnityEngine.JsonUtility.FromJson<GridSearchBoardOpenArgsData>(payload);
                var layouts = config.GetEventConfig(board.eventId).Stages
                    .Select(stage => UnityEngine.JsonUtility.ToJson(GridSearchStageLayout.Capture(stage)));
                Payload = payload.Substring(0, payload.Length - 1) + ",\"layouts\":[" + string.Join(",", layouts) + "]}";
                SchemaVersion = 3;
            }

            public UniTask<ActivityStorageReadResult> ReadAsync(string key,
                CancellationToken cancellationToken = default)
            {
                return UniTask.FromResult(string.IsNullOrEmpty(Payload)
                    ? new ActivityStorageReadResult(ActivityStorageReadStatus.Missing)
                    : new ActivityStorageReadResult(ActivityStorageReadStatus.Found, Payload, SchemaVersion));
            }

            public UniTask WriteAsync(string key, string payload, int schemaVersion,
                CancellationToken cancellationToken = default)
            {
                if (FailWrites) throw new System.IO.IOException("Simulated GridSearch save failure.");
                Payload = payload;
                SchemaVersion = schemaVersion;
                WriteCount++;
                return UniTask.CompletedTask;
            }

            public UniTask FlushAsync(CancellationToken cancellationToken = default) => UniTask.CompletedTask;
        }

        private sealed class UI : IActivityUI
        {
            private int m_SerialId;
            public ActivityPageRequest LastRequest { get; private set; }
            public int CloseAllCount { get; private set; }

            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request,
                CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Opened,
                    new ActivityPageHandle(GridSearchActivityModule.Id, 1, ++m_SerialId)));
            }

            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync()
            {
                CloseAllCount++;
                return UniTask.CompletedTask;
            }
        }

        private sealed class Rewards : IActivityRewardGateway
        {
            public int Grants { get; private set; }
            public ActivityRewardRequest LastRequest;
            public ActivityRewardStatus Result = ActivityRewardStatus.Granted;

            public bool CanGrant(string resourceKey, string target)
            {
                return !string.IsNullOrWhiteSpace(resourceKey) && target == "profile";
            }

            public UniTask<ActivityRewardReceipt> GrantAsync(ActivityRewardRequest request,
                CancellationToken cancellationToken = default)
            {
                LastRequest = request;
                Grants++;
                return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId,
                    Result, "grid-search-test-receipt"));
            }

            public UniTask<ActivityRewardReceipt> GetReceiptAsync(string grantId,
                CancellationToken cancellationToken = default)
            {
                return UniTask.FromResult(new ActivityRewardReceipt(grantId,
                    ActivityRewardStatus.NotFound));
            }
        }

        private sealed class Context : IActivityContext
        {
            public string ModuleId => GridSearchActivityModule.Id;
            public string ProfileId => "grid-search-test-profile";
            public long Generation => 1;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; }
            public IActivityStorage Storage { get; }
            public IActivityGameFacts GameFacts { get; }
            public IActivityRewardGateway Rewards { get; }
            public IActivityUI UI { get; }

            public Context(Storage storage, UI ui, IActivityClock clock = null,
                IActivityRewardGateway rewards = null, IActivityGameFacts facts = null)
            {
                Storage = storage;
                UI = ui;
                Clock = clock ?? new Clock { UtcNow = LoadConfig().ScheduleConfig.StartUtc.AddMinutes(1) };
                Rewards = rewards;
                GameFacts = facts;
            }
        }

        private sealed class Facts : IActivityGameFacts
        {
            public Action<ActivityLevelCompletedFact> Handler;
            public IDisposable Subscribe<TFact>(Action<TFact> handler) where TFact : class, IActivityGameFact
            {
                Handler = fact => handler(fact as TFact);
                return new Subscription(() => Handler = null);
            }
            public void Publish(ActivityLevelCompletedFact fact) => Handler?.Invoke(fact);
            private sealed class Subscription : IDisposable
            {
                private readonly Action m_Dispose;
                public Subscription(Action dispose) { m_Dispose = dispose; }
                public void Dispose() => m_Dispose();
            }
        }

        private sealed class Clock : IActivityClock
        {
            public DateTimeOffset UtcNow { get; set; }
            public double MonotonicSeconds => 0d;
            public ActivityClockSource Source => ActivityClockSource.ServerSynchronized;
        }
    }
}
