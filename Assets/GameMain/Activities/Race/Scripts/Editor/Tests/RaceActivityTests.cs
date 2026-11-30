using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas.Activities.Race.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Lokas.Activities.Race.Editor.Tests
{
    public sealed class RaceActivityTests
    {
        private readonly List<UnityEngine.Object> m_Assets = new List<UnityEngine.Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (UnityEngine.Object asset in m_Assets)
                if (asset != null) UnityEngine.Object.DestroyImmediate(asset);
            m_Assets.Clear();
        }

        [Test]
        public void JoinedRaceIgnoresWinsAfterActivityCloses()
        {
            var config = CreateConfig(); var clock = new Clock(); var facts = new Facts(); var storage = new Storage();
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, storage, facts, new Rewards(), new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                string before = storage.Payload;
                clock.UtcNow = config.EndUtc;
                facts.Publish(Fact("expired-race", "Game", 1, clock.UtcNow));
                Assert.That(module.GetSnapshot().CompletedStages, Is.Zero, "Closed-period facts must not advance the old race.");
                Assert.That(module.GetSnapshot().IsFinished, Is.True);
                Assert.That(module.HasPendingResult, Is.True);
                Assert.That(module.GetEntries(), Is.Empty);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void RacePagesUseTheCorrectTemplatesAndSharedAvatarPrefab()
        {
            const string uiPath = "Assets/GameMain/Activities/Race/UI/";
            const string avatarPath = "Assets/GameMain/UI/UIPrefabs/Avatar/AvatarBox.prefab";
            GameObject start = AssetDatabase.LoadAssetAtPath<GameObject>(uiPath + "RaceStartUIPanel.prefab");
            GameObject main = AssetDatabase.LoadAssetAtPath<GameObject>(uiPath + "RaceMainUIPanel.prefab");
            GameObject detail = AssetDatabase.LoadAssetAtPath<GameObject>(uiPath + "RaceDetailUIPanel.prefab");
            Assert.That(start, Is.Not.Null);
            Assert.That(main, Is.Not.Null);
            Assert.That(detail, Is.Not.Null);
            Assert.That(start.transform.Find("Root/Content/RewardArea"), Is.Not.Null);
            // The designer-authored rules page and both track layouts no longer use the old Content_01/Cars paths.
            var rules = new SerializedObject(detail.GetComponent<RulesUIPanel>());
            foreach (string field in new[] { "m_CloseButton", "m_ContinueButton" })
            {
                var button = rules.FindProperty(field).objectReferenceValue as Component;
                Assert.That(button, Is.Not.Null, field);
                Assert.That(button.transform.IsChildOf(detail.transform), Is.True);
            }
            foreach (string step in new[] { "Step01", "Step02", "Step03" })
                Assert.That(detail.GetComponentsInChildren<Transform>(true).Any(node => node.name == step), Is.True, step);

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(main);
            try
            {
                var bindings = new SerializedObject(instance.GetComponent<RaceMainUIPanel>()).FindProperty("m_Lanes");
                Assert.That(bindings.arraySize, Is.EqualTo(5));
                for (int index = 0; index < bindings.arraySize; index++)
                {
                    var lane = bindings.GetArrayElementAtIndex(index).objectReferenceValue as RaceLaneView;
                    Assert.That(lane, Is.Not.Null);
                    var avatar = new SerializedObject(lane).FindProperty("m_Avatar").objectReferenceValue as UI_AvatarBox;
                    Assert.That(avatar, Is.Not.Null);
                    Assert.That(PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(avatar.gameObject), Is.EqualTo(avatarPath));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        [Test]
        public void StartPageUsesConfiguredRewardBundlesInChests()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/GameMain/Activities/Race/UI/RaceStartUIPanel.prefab");
            RaceActivityConfig config = AssetDatabase.LoadAssetAtPath<RaceActivityConfig>(
                "Assets/GameMain/Activities/Race/ScriptableObjects/Config/RaceDefault.asset");
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                RaceStartUIPanel panel = instance.GetComponent<RaceStartUIPanel>();
                Assert.That(panel, Is.Not.Null);
                var bindings = new SerializedObject(panel);
                Assert.That(bindings.FindProperty("m_StartButton").objectReferenceValue,
                    Is.SameAs(instance.transform.Find("Root/Content/FreeStartBtn").GetComponent<UnityEngine.UI.Button>()));
                Assert.That(bindings.FindProperty("m_CloseButton").objectReferenceValue,
                    Is.SameAs(instance.transform.Find("Root/Btn_Close").GetComponent<UnityEngine.UI.Button>()));
                var chests = bindings.FindProperty("m_RewardChests");
                Assert.That(chests.arraySize, Is.EqualTo(3));
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                typeof(RaceStartUIPanel).GetField("m_Module", flags).SetValue(panel,
                    new RaceActivityModule(config, new[] { "Game" }));
                typeof(RaceStartUIPanel).GetMethod("BindRewards", flags).Invoke(panel, null);
                for (int index = 0; index < chests.arraySize; index++)
                {
                    var chest = (RewardChestView)chests.GetArrayElementAtIndex(index).objectReferenceValue;
                    RewardDataSO reward = config.RankRewards[index].Reward;
                    Assert.That(reward.Entries.Count, Is.GreaterThan(0));
                    Assert.That(chest.transform.parent.name, Is.EqualTo($"Reward_{index + 1:00}"));
                    Assert.That(chest.gameObject.activeSelf, Is.True);
                    var chestBindings = new SerializedObject(chest);
                    var icon = (UnityEngine.UI.Image)chestBindings.FindProperty("m_ChestIcon").objectReferenceValue;
                    Assert.That(icon.sprite, Is.SameAs(reward.ChestStyle.ClosedSprite));
                    chest.ShowPreview();
                    var tooltip = (RewardTooltipView)chestBindings.FindProperty("m_Tooltip").objectReferenceValue;
                    Assert.That(tooltip.IsVisible, Is.True);
                    var items = tooltip.GetComponentsInChildren<RewardItemView>(true).Where(item => item.gameObject.activeSelf).ToArray();
                    Assert.That(items.Length, Is.EqualTo(reward.Entries.Count));
                    for (int rewardIndex = 0; rewardIndex < items.Length; rewardIndex++)
                        Assert.That(items[rewardIndex].GetComponentInChildren<TMPro.TMP_Text>(true).text,
                            Is.EqualTo(RewardPresentation.FormatValue(reward.Entries[rewardIndex])));
                    chest.HidePreview();
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        [Test]
        public void InstalledRaceUsesTheTwoAuthoredRankRewardSets()
        {
            const string rewardsPath = "Assets/GameMain/Activities/Race/ScriptableObjects/Rewards/";
            var config = AssetDatabase.LoadAssetAtPath<RaceActivityConfig>(
                "Assets/GameMain/Activities/Race/ScriptableObjects/Config/RaceDefault.asset");
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalogSO>("Assets/GameMain/ScriptableObjects/Reward/RewardCatalog.asset");
            config.ValidateConfiguration();
            for (int rank = 1; rank <= 3; rank++)
            {
                var event2 = AssetDatabase.LoadAssetAtPath<RaceRewardDefinition>(rewardsPath + "Event2/Reward_405" + rank + ".asset");
                var event3 = AssetDatabase.LoadAssetAtPath<RaceRewardDefinition>(rewardsPath + "Event3/Reward_406" + rank + ".asset");
                Assert.That(config.RankRewards[rank - 1].Reward, Is.SameAs(event2));
                Assert.That(config.GetRewardForRank(rank, 1).Reward, Is.SameAs(event2));
                Assert.That(config.GetRewardForRank(rank, 2).Reward, Is.SameAs(event2));
                Assert.That(config.GetRewardForRank(rank, 3).Reward, Is.SameAs(event3));
                foreach (var bundle in new[] { event2, event3 })
                    foreach (var entry in bundle.Entries)
                        Assert.That(catalog.Contains(entry.Definition), Is.True, bundle.name + ": " + entry.ResourceKey);
            }
        }

        [Test]
        public void MainPageChestButtonsPreviewTheirConfiguredRankRewards()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/GameMain/Activities/Race/UI/RaceMainUIPanel.prefab");
            var config = AssetDatabase.LoadAssetAtPath<RaceActivityConfig>(
                "Assets/GameMain/Activities/Race/ScriptableObjects/Config/RaceDefault.asset");
            var instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var panel = instance.GetComponent<RaceMainUIPanel>();
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(RaceMainUIPanel).GetField("m_Module", flags).SetValue(panel,
                    new RaceActivityModule(config, new[] { "Game" }));
                typeof(RaceMainUIPanel).GetMethod("BindRewards", flags).Invoke(panel, null);
                var chests = new SerializedObject(panel).FindProperty("m_RewardChests");
                Assert.That(chests.arraySize, Is.EqualTo(3));
                for (int index = 0; index < 3; index++)
                {
                    var chest = (RewardChestView)chests.GetArrayElementAtIndex(index).objectReferenceValue;
                    Assert.That(chest.transform.parent.name, Is.EqualTo("RaceTop"));
                    Assert.That(chest.name, Is.EqualTo("RewardChest_Rank" + (index + 1)));
                    var image = chest.GetComponent<UnityEngine.UI.Image>();
                    Assert.That(image.color.a, Is.Zero);
                    Assert.That(image.raycastTarget, Is.True);
                    var button = chest.GetComponent<UnityEngine.UI.Button>();
                    Assert.That(button.interactable, Is.True);
                    var tooltip = chest.GetComponentInChildren<RewardTooltipView>(true);
                    button.onClick.Invoke();
                    Assert.That(tooltip.IsVisible, Is.True);
                    var reward = config.GetRewardForRank(index + 1).Reward;
                    Assert.That(tooltip.GetComponentInChildren<RewardItemView>(true)
                        .GetComponentInChildren<TMPro.TMP_Text>(true).text,
                        Is.EqualTo(RewardPresentation.FormatValue(reward.Entries[0])));
                    button.onClick.Invoke();
                    Assert.That(tooltip.IsVisible, Is.False);
                    chest.ShowPreview();
                    typeof(RaceMainUIPanel).GetMethod("HideRewardPreviews", flags).Invoke(panel, null);
                    Assert.That(tooltip.IsVisible, Is.False);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        [Test]
        public void CarProgressMovesTheImageWithoutChangingItsSize()
        {
            const string lanePath = "Assets/GameMain/Activities/Race/UI/RaceCars.prefab";
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(lanePath);
            Assert.That(prefab, Is.Not.Null);

            var clock = new Clock();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), new Facts(), new Rewards(), new UI()), default)
                    .GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                Transform laneTransform = instance.transform;
                RaceLaneView lane = laneTransform.GetComponent<RaceLaneView>();
                RectTransform car = laneTransform.Find("Handle/RaceCars/RaceCar") as RectTransform;
                Assert.That(lane, Is.Not.Null);
                Assert.That(car, Is.Not.Null);

                float height = car.rect.height;
                lane.Bind(module.GetSnapshot().Racers[1]);
                float initialY = car.anchoredPosition.y;
                clock.UtcNow = clock.UtcNow.AddMinutes(15);
                lane.Bind(module.GetSnapshot().Racers[1]);

                Assert.That(car.anchorMin.y, Is.EqualTo(car.anchorMax.y));
                Assert.That(car.rect.height, Is.EqualTo(height).Within(0.01f));
                Assert.That(car.anchoredPosition.y, Is.GreaterThan(initialY));
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void JoinConsumesOnlyConfiguredGameFactsAndClaimsOnceAfterTheGoal()
        {
            var clock = new Clock();
            var storage = new Storage();
            var facts = new Facts();
            var rewards = new Rewards();
            var ui = new UI();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, storage, facts, rewards, ui), default).GetAwaiter().GetResult();
                module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(RacePageKeys.Start));

                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
                ActivityRewardRequest startReward = rewards.StartRequests.Single();
                Assert.That(startReward.Target, Is.EqualTo("profile"));
                Assert.That(startReward.Items.Single().ResourceKey, Is.EqualTo(TimedRewardSaveData.UnlimitedLifeKey));
                Assert.That(startReward.Items.Single().Unit, Is.EqualTo("second"));
                Assert.That(startReward.Items.Single().Amount, Is.EqualTo(900));
                RaceSnapshot started = module.GetSnapshot();
                Assert.That(started.State, Is.EqualTo(RaceActivityState.Racing));
                Assert.That(started.Racers.Count, Is.EqualTo(5));
                Assert.That(started.CompletedStages, Is.Zero);
                Assert.Throws<InvalidOperationException>(() => module.OpenResultAsync().GetAwaiter().GetResult());
                Assert.That(started.Racers, Has.All.Property(nameof(RaceRacerSnapshot.Progress01)).EqualTo(0f));

                facts.Publish(Fact("other-game", "Other", 1, clock.UtcNow));
                Assert.That(module.GetSnapshot().CompletedStages, Is.Zero);
                facts.Publish(Fact("race-1", "Game", 1, clock.UtcNow));
                facts.Publish(Fact("race-1", "Game", 1, clock.UtcNow));
                Assert.That(module.GetSnapshot().CompletedStages, Is.EqualTo(1));
                facts.Publish(Fact("race-2", "Game", 2, clock.UtcNow));
                Assert.That(module.GetSnapshot().IsFinished, Is.False, "One finisher must not end the race.");
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(1));
                FinishAtDeadline(clock, module);
                RaceSnapshot finished = module.GetSnapshot();
                Assert.That(finished.IsFinished, Is.True);
                Assert.That(finished.PlayerRank, Is.InRange(1, 5));
                Assert.That(finished.CanClaim, Is.True);
                module.OpenResultAsync().GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(RacePageKeys.Main), "Public result requests must show the track first.");
                module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(RacePageKeys.Main));
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
                Assert.That(rewards.Grants, Is.EqualTo(1));
                Assert.That(rewards.StartRequests.Count, Is.EqualTo(1), "Opening the track and claiming rank rewards cannot grant more time.");
                Assert.That(module.GetSnapshot().State, Is.EqualTo(RaceActivityState.ReadyToJoin));
                Assert.That(module.GetSnapshot().IsRewardClaimed, Is.True);
                Assert.Throws<InvalidOperationException>(() => module.OpenResultAsync().GetAwaiter().GetResult());
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void RaceEndsAtItsOwnDeadlineWhenThePlayerHasNotReachedTheGoal()
        {
            var clock = new Clock();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), new Facts(), new Rewards(), new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                clock.UtcNow = clock.UtcNow.AddMinutes(31);

                RaceSnapshot snapshot = module.GetSnapshot();
                Assert.That(snapshot.IsFinished, Is.True);
                Assert.That(snapshot.CompletedStages, Is.Zero);
                Assert.That(snapshot.PlayerRank, Is.InRange(1, 5));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void UntracedStartModesAreNotEnabledByTheLocalMvp()
        {
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), new Rewards(), new UI()), default)
                    .GetAwaiter().GetResult();
                Assert.Throws<NotSupportedException>(() => module.StartRaceAsync(RaceStartType.Ad).GetAwaiter().GetResult());
                Assert.That(module.GetSnapshot().IsJoined, Is.False);
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [Test]
        public void RaceUsesThirtyMinuteTermAndFifteenMinuteInfiniteHeartWindow()
        {
            RaceActivityConfig config = CreateConfig();
            Assert.That(config.TermHours, Is.EqualTo(0.5f));
            Assert.That(config.InfiniteHeartHours, Is.EqualTo(0.25f));
            Assert.That(config.PlayerMinGoalRate, Is.LessThan(config.PlayerMaxGoalRate));
            Assert.That(config.PlayerMaxGoalRate, Is.GreaterThan(config.NpcMinGoalRate));
        }

        [Test]
        public void ReopeningDuringStartWaitsForTheSameGrant()
        {
            var rewards = new Rewards { PendingStart = new UniTaskCompletionSource<ActivityRewardReceipt>() };
            var ui = new UI();
            var module = new RaceActivityModule(CreateConfig());
            try
            {
                module.InitializeAsync(new Context(new Clock(), new Storage(), new Facts(), rewards, ui), default)
                    .GetAwaiter().GetResult();
                var start = module.StartRaceAsync();
                Assert.That(module.GetSnapshot().IsJoined, Is.False);
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.False);
                var reopen = module.OpenEntryAsync("main", default);
                Assert.That(reopen.Status, Is.EqualTo(UniTaskStatus.Pending));
                rewards.PendingStart.TrySetResult(new ActivityRewardReceipt(rewards.StartRequests.Single().GrantId, ActivityRewardStatus.Granted));
                Assert.That(start.GetAwaiter().GetResult(), Is.True);
                reopen.GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(RacePageKeys.Main));
                Assert.That(rewards.StartRequests.Count, Is.EqualTo(1));
            }
            finally
            {
                rewards.PendingStart.TrySetCanceled();
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StartRewardUsesCheckpointedDurationAndReceiptAfterConfirmationWriteFails(bool reload)
        {
            var config = CreateConfig();
            var clock = new Clock();
            var storage = new Storage();
            var rewards = new Rewards();
            var ui = new UI();
            var context = new Context(clock, storage, new Facts(), rewards, ui);
            var module = new RaceActivityModule(config);
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                storage.FailWriteAt = storage.Writes + 2;
                Assert.Throws<IOException>(() => module.StartRaceAsync().GetAwaiter().GetResult());
                Assert.That(module.GetSnapshot().IsJoined, Is.False);
                ActivityRewardRequest original = rewards.StartRequests.Single();
                Assert.That(storage.Payload, Does.Contain(original.GrantId), "The reward checkpoint must survive an interrupted confirmation.");
                Assert.That(rewards.StartReceipts.Count, Is.EqualTo(1));

                var settings = new SerializedObject(config);
                settings.FindProperty("m_InfiniteHeartHours").floatValue = .5f;
                settings.ApplyModifiedPropertiesWithoutUndo();
                clock.UtcNow = clock.UtcNow.AddMinutes(1);
                if (reload)
                {
                    module.ShutdownAsync().GetAwaiter().GetResult();
                    module = new RaceActivityModule(config);
                    module.InitializeAsync(context, default).GetAwaiter().GetResult();
                    module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                    Assert.That(ui.LastPage, Is.EqualTo(RacePageKeys.Main));
                }
                else
                {
                    Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
                }
                Assert.That(module.GetSnapshot().IsJoined, Is.True);
                Assert.That(module.GetSnapshot().EndUtc, Is.EqualTo(clock.UtcNow.AddMinutes(30)));
                Assert.That(rewards.StartRequests.Count, Is.EqualTo(2));
                Assert.That(rewards.StartRequests[1].GrantId, Is.EqualTo(original.GrantId));
                Assert.That(rewards.StartRequests[1].Items.Single().Amount, Is.EqualTo(900));
                Assert.That(rewards.StartReceipts.Count, Is.EqualTo(1));
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.False);

                FinishAtDeadline(clock, module);
                module.AcknowledgeResultAsync().GetAwaiter().GetResult();
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
                Assert.That(rewards.StartRequests.Last().GrantId, Is.Not.EqualTo(original.GrantId));
                Assert.That(rewards.StartRequests.Last().Items.Single().Amount, Is.EqualTo(1800));
                Assert.That(rewards.StartReceipts.Count, Is.EqualTo(2));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void NpcsAdvanceWithElapsedTimeAndWinInitialProgressTies()
        {
            var clock = new Clock();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), new Facts(), new Rewards(), new UI()), default)
                    .GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().PlayerRank, Is.EqualTo(5));

                clock.UtcNow = clock.UtcNow.AddMinutes(15);
                RaceSnapshot halfway = module.GetSnapshot();
                RaceRacerSnapshot player = null;
                foreach (RaceRacerSnapshot racer in halfway.Racers)
                    if (racer.IsPlayer) player = racer;
                Assert.That(player, Is.Not.Null);
                Assert.That(player.Progress01, Is.Zero);
                Assert.That(halfway.Racers[0].Progress01, Is.GreaterThan(0f));
            }
            finally
            {
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClaimedRaceCanRejoinAfterReloadAndKeepsDistinctReceipts(bool legacySave)
        {
            var clock = new Clock(); var store = new Storage(); var facts = new Facts();
            var rewards = new Rewards(); var ui = new UI(); var config = CreateConfig();
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, ui), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                SetNpcRates(module, 1.5f, 1.4f, .8f, .8f);
                int goal = module.GetSnapshot().TargetLevel - 1;
                var oldWin = Fact("round-one", "Game", goal, clock.UtcNow);
                facts.Publish(oldWin);
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.False, "Unclaimed result cannot be overwritten");
                string first = module.ClaimRewardAsync().GetAwaiter().GetResult().GrantId;
                module.ShutdownAsync().GetAwaiter().GetResult();
                if (legacySave) store.Payload = store.Payload.Replace("\"roundIndex\":1", "\"roundIndex\":0");
                module = new RaceActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, store, facts, rewards, ui), default).GetAwaiter().GetResult();
                Assert.That(module.GetEntries()[0].Interactable, Is.True);
                Assert.That(module.GetSnapshot().CanJoin, Is.True);
                Assert.That(module.GetSnapshot().EndUtc, Is.EqualTo(config.EndUtc));
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().GrantId, Is.EqualTo(first));
                module.OpenEntryAsync("main", default).GetAwaiter().GetResult();
                Assert.That(ui.LastPage, Is.EqualTo(RacePageKeys.Start));
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
                SetNpcRates(module, 1.5f, 1.4f, .8f, .8f);
                Assert.That(module.GetSnapshot().CompletedStages, Is.Zero);
                facts.Publish(oldWin);
                Assert.That(module.GetSnapshot().CompletedStages, Is.Zero, "Previous race fact must not replay");
                facts.Publish(Fact("round-two", "Game", module.GetSnapshot().TargetLevel - 1, clock.UtcNow));
                string second = module.ClaimRewardAsync().GetAwaiter().GetResult().GrantId;
                Assert.That(second, Is.Not.EqualTo(first), "Same-second rounds need different receipts");
                Assert.That(rewards.Grants, Is.EqualTo(2));
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
                clock.UtcNow = config.EndUtc;
                Assert.That(module.GetSnapshot().CanJoin, Is.False);
                Assert.That(module.GetEntries(), Is.Empty);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void PendingOrFailedClaimCannotStartNextRace()
        {
            var clock = new Clock(); var facts = new Facts(); var rewards = new Rewards();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("win", "Game", module.GetSnapshot().TargetLevel - 1, clock.UtcNow));
                FinishAtDeadline(clock, module);
                rewards.Pending = new UniTaskCompletionSource<ActivityRewardReceipt>();
                var pending = module.ClaimRewardAsync();
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.False);
                rewards.Pending.TrySetResult(new ActivityRewardReceipt("failed", ActivityRewardStatus.Failed));
                Assert.That(pending.GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Failed));
                Assert.That(module.GetSnapshot().CanJoin, Is.False);
                Assert.That(module.GetSnapshot().CanClaim, Is.True);
                rewards.Pending = null;
                module.ClaimRewardAsync().GetAwaiter().GetResult();
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void TimedOutRaceCanRejoinAfterAcknowledgingResultWithFreshTimer()
        {
            var clock = new Clock(); var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), new Facts(), new Rewards(), new UI()), default).GetAwaiter().GetResult();
                Assert.That(module.GetEntries().Single().TitleKey, Is.EqualTo(LocalizationKeys.Challenge_Start));
                Assert.That(module.GetEntries().Single().BadgeCount, Is.EqualTo(1), "Available registration shows the entry dot.");
                Assert.That(module.GetEntries().Single().CountdownEndUtc, Is.Null);
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
                DateTimeOffset deadline = clock.UtcNow.AddMinutes(30);
                Assert.That(module.GetEntries().Single().CountdownEndUtc, Is.EqualTo(deadline));
                Assert.That(module.GetEntries().Single().BadgeCount, Is.Zero, "A joined race does not show a registration dot.");
                Assert.That(module.NextEntryRefreshUtc, Is.EqualTo(clock.UtcNow.AddSeconds(1)));
                clock.UtcNow = deadline;
                Assert.That(module.GetSnapshot().IsFinished, Is.True);
                Assert.That(module.GetSnapshot().CanClaim, Is.False);
                Assert.That(module.GetEntries().Single().TitleKey, Is.EqualTo(module.Config.EntryLabel));
                Assert.That(module.GetEntries().Single().BadgeCount, Is.Zero, "A pending result is not a registration reminder.");
                Assert.That(module.GetEntries().Single().CountdownEndUtc, Is.Null);
                module.AcknowledgeResultAsync().GetAwaiter().GetResult();
                Assert.That(module.GetEntries().Single().TitleKey, Is.EqualTo(LocalizationKeys.Challenge_Start));
                Assert.That(module.GetEntries().Single().BadgeCount, Is.EqualTo(1), "Available registration shows the entry dot.");
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.True);
                Assert.That(module.GetSnapshot().EndUtc - clock.UtcNow, Is.EqualTo(TimeSpan.FromMinutes(30)));
                Assert.That(module.GetSnapshot().IsFinished, Is.False);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        private RaceActivityConfig CreateConfig()
        {
            var resource = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            resource.Configure("common", "currency.money", "金币", null, RewardResourceKind.Currency);
            var first = Bundle(resource, 500);
            var second = Bundle(resource, 300);
            var third = Bundle(resource, 150);
            var config = ScriptableObject.CreateInstance<RaceActivityConfig>();
            config.SetInstallationData("race-test", "Race Test", "RACE", 1788220800, 1798761599,
                unlockLevel: 0, editorAlwaysUnlocked: false, termHours: 0.5f, targetStageDifference: 2,
                defaultStartType: RaceStartType.Free,
                rankRewards: new[]
                {
                    new RaceRankRewardDefinition("First", 1, 1, first),
                    new RaceRankRewardDefinition("Second", 2, 2, second),
                    new RaceRankRewardDefinition("Third", 3, 3, third)
                });
            var settings = new SerializedObject(config);
            settings.FindProperty("m_NpcMinGoalRate").floatValue = .8f;
            settings.FindProperty("m_NpcMaxGoalRate").floatValue = .8f;
            settings.ApplyModifiedPropertiesWithoutUndo();
            m_Assets.Add(resource);
            m_Assets.Add(config);
            return config;
        }

        private static void FinishAtDeadline(Clock clock, RaceActivityModule module)
        {
            clock.UtcNow = module.GetSnapshot().EndUtc;
            module.GetSnapshot();
        }

        private static void SetNpcRates(RaceActivityModule module, params float[] rates)
        {
            object state = typeof(RaceActivityModule).GetField("m_State", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(module);
            state.GetType().GetField("npcGoalRates").SetValue(state, rates);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ThirdNpcEndsRaceAndUnfinishedPlayerReceivesNothing(bool playerHasProgress)
        {
            var clock = new Clock(); var store = new Storage(); var facts = new Facts(); var rewards = new Rewards(); var config = CreateConfig();
            var module = new RaceActivityModule(config, new[] { "Game" });
            DateTimeOffset joined = clock.UtcNow;
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                SetNpcRates(module, 1.5f, 1.4f, 1.3f, .5f);
                if (playerHasProgress) facts.Publish(Fact("partial", "Game", 1, clock.UtcNow));
                clock.UtcNow = joined.AddMinutes(21);
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(1));
                Assert.That(module.GetSnapshot().IsFinished, Is.False);
                clock.UtcNow = joined.AddMinutes(22);
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(2));
                Assert.That(module.GetSnapshot().IsFinished, Is.False);
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new RaceActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(2), "Crossing order survives reload.");
                clock.UtcNow = joined.AddMinutes(24);
                RaceSnapshot finished = module.GetSnapshot();
                Assert.That(finished.IsFinished, Is.True);
                Assert.That(finished.FinishedRacerCount, Is.EqualTo(3));
                Assert.That(finished.PlayerRank, Is.EqualTo(playerHasProgress ? 4 : 5));
                Assert.That(finished.CanClaim, Is.False);
                Assert.That(finished.EarnedReward, Is.Null);
                Assert.That(finished.Racers.Count(r => r.Progress01 >= 1), Is.EqualTo(3));
                float[] frozen = finished.Racers.Select(r => r.Progress01).ToArray();
                clock.UtcNow = joined.AddMinutes(29);
                Assert.That(module.GetSnapshot().Racers.Select(r => r.Progress01), Is.EqualTo(frozen));
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Unsupported));
                module.AcknowledgeResultAsync().GetAwaiter().GetResult();
                Assert.That(rewards.Grants, Is.Zero);
                Assert.That(module.GetSnapshot().CanJoin, Is.True);
                Assert.That(config.GetRewardForRank(4), Is.Null);
                Assert.That(config.GetRewardForRank(5), Is.Null);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void TimeoutDoesNotRewardAHighRankThatNeverCrossed()
        {
            var clock = new Clock(); var facts = new Facts(); var rewards = new Rewards();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                SetNpcRates(module, .4f, .4f, .4f, .4f);
                facts.Publish(Fact("partial", "Game", 1, clock.UtcNow));
                FinishAtDeadline(clock, module);
                var snapshot = module.GetSnapshot();
                Assert.That(snapshot.IsFinished, Is.True);
                Assert.That(snapshot.PlayerRank, Is.EqualTo(1));
                Assert.That(snapshot.FinishedRacerCount, Is.Zero);
                Assert.That(snapshot.EarnedReward, Is.Null);
                Assert.That(snapshot.CanClaim, Is.False);
                module.AcknowledgeResultAsync().GetAwaiter().GetResult();
                Assert.That(rewards.Grants, Is.Zero);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void FirstFinisherKeepsItsRankAndThirdFinisherEndsRace()
        {
            var clock = new Clock(); var facts = new Facts(); var rewards = new Rewards();
            var module = new RaceActivityModule(CreateConfig(), new[] { "Game" });
            DateTimeOffset joined = clock.UtcNow;
            try
            {
                module.InitializeAsync(new Context(clock, new Storage(), facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                SetNpcRates(module, .8f, .8f, .8f, .8f);
                facts.Publish(Fact("goal", "Game", 2, clock.UtcNow));
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(1));
                Assert.That(module.GetSnapshot().IsFinished, Is.False);
                SetNpcRates(module, 1.5f, 1.4f, .8f, .8f);
                clock.UtcNow = joined.AddMinutes(22);
                var snapshot = module.GetSnapshot();
                Assert.That(snapshot.IsFinished, Is.True);
                Assert.That(snapshot.PlayerRank, Is.EqualTo(1), "Later NPC progress cannot overtake a recorded finisher.");
                Assert.That(snapshot.FinishedRacerCount, Is.EqualTo(3));
                Assert.That(snapshot.CanClaim, Is.True);
                module.ClaimRewardAsync().GetAwaiter().GetResult();
                Assert.That(rewards.Grants, Is.EqualTo(1));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        public static string RunRuleChecks()
        {
            var tests = new RaceActivityTests();
            try
            {
                tests.JoinConsumesOnlyConfiguredGameFactsAndClaimsOnceAfterTheGoal();
                tests.ThirdNpcEndsRaceAndUnfinishedPlayerReceivesNothing(false);
                tests.ThirdNpcEndsRaceAndUnfinishedPlayerReceivesNothing(true);
                tests.TimeoutDoesNotRewardAHighRankThatNeverCrossed();
                tests.FirstFinisherKeepsItsRankAndThirdFinisherEndsRace();
                tests.RaceEndsAtItsOwnDeadlineWhenThePlayerHasNotReachedTheGoal();
                tests.ClaimedRaceCanRejoinAfterReloadAndKeepsDistinctReceipts(false);
                tests.ClaimedRaceCanRejoinAfterReloadAndKeepsDistinctReceipts(true);
                tests.PendingOrFailedClaimCannotStartNextRace();
                tests.TimedOutRaceCanRejoinAfterAcknowledgingResultWithFreshTimer();
                tests.LegacyFinishedSaveWithoutCrossingFieldsRetainsRankAndReceipt(false);
                tests.LegacyFinishedSaveWithoutCrossingFieldsRetainsRankAndReceipt(true);
                tests.LegacyEarlyUnclaimedResultResumesUntilThirdFinisherOrDeadline();
                tests.OfflineResultRetainsOriginalRewardAndReceiptAcrossPeriods(false);
                tests.OfflineResultRetainsOriginalRewardAndReceiptAcrossPeriods(true);
                tests.FrozenRequestKeepsItemOrderAndLegacyMinuteUnitsDuringPendingClaim();
                tests.FailedConfirmationAndMissingRewardNeverConsumeAWinningResult();
                return "Passed: first/second finisher continues, third ends, timeout ends, finish order survives reload, frozen positions, rank 4/5 and non-finishers get no reward, winner idempotency and rejoin.";
            }
            finally { tests.TearDown(); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LegacyFinishedSaveWithoutCrossingFieldsRetainsRankAndReceipt(bool claimed)
        {
            var config = CreateConfig(); var clock = new Clock(); var store = new Storage(); var facts = new Facts(); var rewards = new Rewards();
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                SetNpcRates(module, 1.5f, 1.4f, .8f, .8f);
                facts.Publish(Fact("legacy-goal", "Game", 2, clock.UtcNow));
                Assert.That(module.GetSnapshot().PlayerRank, Is.EqualTo(3));
                string grantId = claimed ? module.ClaimRewardAsync().GetAwaiter().GetResult().GrantId : null;
                module.ShutdownAsync().GetAwaiter().GetResult();
                store.Payload = System.Text.RegularExpressions.Regex.Replace(store.Payload,
                    ",\"(?:finishedRacerIds|finishedRacerUtcMilliseconds|finalRacerProgress)\":\\[[^\\]]*\\]", string.Empty);
                Assert.That(store.Payload, Does.Not.Contain("finishedRacerIds"));
                module = new RaceActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().PlayerRank, Is.EqualTo(3));
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(3));
                Assert.That(module.GetSnapshot().CanClaim, Is.EqualTo(!claimed));
                var receipt = module.ClaimRewardAsync().GetAwaiter().GetResult();
                Assert.That(receipt.Status, Is.EqualTo(claimed ? ActivityRewardStatus.AlreadyGranted : ActivityRewardStatus.Granted));
                if (claimed) Assert.That(receipt.GrantId, Is.EqualTo(grantId));
                Assert.That(rewards.Grants, Is.EqualTo(1));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void LegacyEarlyUnclaimedResultResumesUntilThirdFinisherOrDeadline()
        {
            var config = CreateConfig(); var clock = new Clock(); var store = new Storage(); var facts = new Facts(); var rewards = new Rewards();
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("early-goal", "Game", 2, clock.UtcNow));
                module.ShutdownAsync().GetAwaiter().GetResult();
                store.Payload = System.Text.RegularExpressions.Regex.Replace(store.Payload,
                    ",\"(?:finishedRacerIds|finishedRacerUtcMilliseconds|finalRacerProgress)\":(?:\\[[^\\]]*\\]|null)", string.Empty)
                    .Replace("\"finished\":false", "\"finished\":true")
                    .Replace("\"finalPlayerRank\":0", "\"finalPlayerRank\":1")
                    .Replace("\"finishedUtcUnixSeconds\":0", "\"finishedUtcUnixSeconds\":" + clock.UtcNow.ToUnixTimeSeconds());
                module = new RaceActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().IsFinished, Is.False);
                Assert.That(module.GetSnapshot().FinishedRacerCount, Is.EqualTo(1));
                Assert.That(module.GetSnapshot().CanClaim, Is.False);
                FinishAtDeadline(clock, module);
                Assert.That(module.GetSnapshot().CanClaim, Is.True);
                module.ClaimRewardAsync().GetAwaiter().GetResult();
                Assert.That(rewards.Grants, Is.EqualTo(1));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OfflineResultRetainsOriginalRewardAndReceiptAcrossPeriods(bool alreadyFinished)
        {
            var config = CreateConfig(); var clock = new Clock(); var facts = new Facts(); var store = new Storage(); var rewards = new Rewards();
            config.WeeklySchedule.Enabled = true;
            config.WeeklySchedule.Windows = new[] { new ActivityWeeklyWindow(0, 0, 7, 0) };
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("old-winner", "Game", module.GetSnapshot().TargetLevel - 1, clock.UtcNow));
                if (alreadyFinished) FinishAtDeadline(clock, module);
                object oldState = typeof(RaceActivityModule).GetField("m_State", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(module);
                string oldPeriod = (string)oldState.GetType().GetField("periodKey").GetValue(oldState);
                clock.UtcNow = clock.UtcNow.AddDays(15);
                RaceSnapshot old = module.GetSnapshot();
                Assert.That(old.IsFinished, Is.True);
                Assert.That(old.HasEarnedReward, Is.True);
                string id = old.ResultId;
                Assert.That(id, Does.Contain("/rank-1"));
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.False);
                long originalAmount = old.EarnedReward.Rewards[0].RequestAmount;
                var changed = config.GetRewardForRank(1, module.CurrentEventId).Reward;
                changed.ConfigureEntries(new[] { new RewardEntry(changed.Entries[0].Definition, RewardGrantMode.AddQuantity, 99999) });
                module.ShutdownAsync().GetAwaiter().GetResult();
                module = new RaceActivityModule(config, new[] { "Game" });
                module.InitializeAsync(new Context(clock, store, new Facts(), rewards, new UI()), default).GetAwaiter().GetResult();
                Assert.That(module.GetSnapshot().ResultId, Is.EqualTo(id));
                Assert.That(module.GetSnapshot().EarnedReward.Rewards[0].RequestAmount, Is.EqualTo(originalAmount));
                var receipt = module.ClaimRewardAsync().GetAwaiter().GetResult();
                Assert.That(receipt.GrantId, Is.EqualTo(id));
                Assert.That(rewards.RankRequests.Single().Items[0].Amount, Is.EqualTo(originalAmount));
                object state = typeof(RaceActivityModule).GetField("m_State", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(module);
                Assert.That(state.GetType().GetField("periodKey").GetValue(state), Is.Not.EqualTo(oldPeriod));
                Assert.That(module.GetSnapshot().CanJoin, Is.True);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void FrozenRequestKeepsItemOrderAndLegacyMinuteUnitsDuringPendingClaim()
        {
            var config = CreateConfig(); var clock = new Clock(); var facts = new Facts(); var store = new Storage(); var rewards = new Rewards();
            var life = ScriptableObject.CreateInstance<RewardDefinitionSO>();
            m_Assets.Add(life);
            life.Configure("common", "life", "Life", null, RewardResourceKind.Life, TimedRewardSaveData.UnlimitedLifeKey);
            var reward = config.GetRewardForRank(1).Reward;
            reward.ConfigureEntries(new[] { reward.Entries[0], new RewardEntry(life, RewardGrantMode.UnlimitedUse, 900, true) },
                AssetDatabase.LoadAssetAtPath<RewardChestStyleSO>("Assets/GameMain/ScriptableObjects/Reward/Chests/Chest_Common.asset"));
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("ordered-winner", "Game", module.GetSnapshot().TargetLevel - 1, clock.UtcNow));
                FinishAtDeadline(clock, module);
                string id = module.GetSnapshot().ResultId;
                rewards.Pending = new UniTaskCompletionSource<ActivityRewardReceipt>();
                var pending = module.ClaimRewardAsync();
                var request = rewards.RankRequests.Single();
                Assert.That(request.Items.Select(item => item.ResourceKey), Is.EqualTo(new[] { "currency.money", TimedRewardSaveData.UnlimitedLifeKey }));
                Assert.That(request.Items.Select(item => item.Unit), Is.EqualTo(new[] { "count", "minute" }));
                Assert.That(request.Items[1].Amount, Is.EqualTo(15));
                clock.UtcNow = config.EndUtc.AddDays(8);
                Assert.That(module.GetSnapshot().ResultId, Is.EqualTo(id));
                Assert.That(module.StartRaceAsync().GetAwaiter().GetResult(), Is.False);
                rewards.Pending.TrySetResult(new ActivityRewardReceipt(id, ActivityRewardStatus.Failed));
                Assert.That(pending.GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Failed));
                Assert.That(module.HasPendingResult, Is.True);
                rewards.Pending = null;
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().GrantId, Is.EqualTo(id));
                var retry = rewards.RankRequests.Last();
                Assert.That(retry.Items.Select(item => (item.ResourceKey, item.Unit, item.Amount)),
                    Is.EqualTo(request.Items.Select(item => (item.ResourceKey, item.Unit, item.Amount))));
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        [Test]
        public void FailedConfirmationAndMissingRewardNeverConsumeAWinningResult()
        {
            var config = CreateConfig(); var clock = new Clock(); var facts = new Facts(); var store = new Storage(); var rewards = new Rewards();
            var module = new RaceActivityModule(config, new[] { "Game" });
            try
            {
                module.InitializeAsync(new Context(clock, store, facts, rewards, new UI()), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("winner", "Game", module.GetSnapshot().TargetLevel - 1, clock.UtcNow));
                FinishAtDeadline(clock, module);
                string id = module.GetSnapshot().ResultId;
                store.FailWriteAt = store.Writes + 1;
                Assert.Throws<IOException>(() => module.ClaimRewardAsync().GetAwaiter().GetResult());
                Assert.That(module.HasPendingResult, Is.True);
                Assert.That(module.GetSnapshot().ResultId, Is.EqualTo(id));
                store.FailWriteAt = 0;
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().GrantId, Is.EqualTo(id));
                Assert.That(rewards.RankRequests.Select(request => request.GrantId).Distinct().Count(), Is.EqualTo(1));

                module.StartRaceAsync().GetAwaiter().GetResult();
                facts.Publish(Fact("winner-two", "Game", module.GetSnapshot().TargetLevel - 1, clock.UtcNow));
                // Remove the original reward before terminal snapshot creation.
                var reward = config.GetRewardForRank(1).Reward;
                var savedEntries = reward.Entries.ToArray();
                reward.ConfigureEntries(Array.Empty<RewardEntry>());
                FinishAtDeadline(clock, module);
                Assert.That(module.GetSnapshot().HasEarnedReward, Is.True);
                Assert.That(module.GetSnapshot().CanClaim, Is.False);
                Assert.Throws<InvalidOperationException>(() => module.AcknowledgeResultAsync().GetAwaiter().GetResult());
                Assert.That(module.HasPendingResult, Is.True);
                reward.ConfigureEntries(savedEntries);
                Assert.That(module.GetSnapshot().CanClaim, Is.True);
            }
            finally { module.ShutdownAsync().GetAwaiter().GetResult(); }
        }

        private RaceRewardDefinition Bundle(RewardDefinitionSO resource, long amount)
        {
            var bundle = ScriptableObject.CreateInstance<RaceRewardDefinition>();
            bundle.ConfigureEntries(new[] { new RewardEntry(resource, RewardGrantMode.AddQuantity, amount) });
            m_Assets.Add(bundle);
            return bundle;
        }

        private static ActivityLevelCompletedFact Fact(string id, string gameId, int level, DateTimeOffset time) =>
            new ActivityLevelCompletedFact(id, gameId, "session", level, time, level.ToString(), true);

        private sealed class Clock : IActivityClock
        {
            public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1789430400);
            public double MonotonicSeconds => 1d;
            public ActivityClockSource Source => ActivityClockSource.LocalEstimated;
        }

        private sealed class Storage : IActivityStorage
        {
            public string Payload;
            public int Writes;
            public int FailWriteAt;
            public UniTask<ActivityStorageReadResult> ReadAsync(string key, CancellationToken cancellationToken = default) =>
                UniTask.FromResult(string.IsNullOrEmpty(Payload)
                    ? new ActivityStorageReadResult(ActivityStorageReadStatus.Missing)
                    : new ActivityStorageReadResult(ActivityStorageReadStatus.Found, Payload, 1));
            public UniTask WriteAsync(string key, string payload, int schemaVersion, CancellationToken cancellationToken = default)
            {
                if (++Writes == FailWriteAt) throw new IOException("Simulated Race save failure.");
                Payload = payload;
                return UniTask.CompletedTask;
            }
            public UniTask FlushAsync(CancellationToken cancellationToken = default) => UniTask.CompletedTask;
        }

        private sealed class Facts : IActivityGameFacts
        {
            private readonly List<Action<IActivityGameFact>> m_Handlers = new List<Action<IActivityGameFact>>();
            public IDisposable Subscribe<TFact>(Action<TFact> handler) where TFact : class, IActivityGameFact
            {
                Action<IActivityGameFact> wrapped = fact => { if (fact is TFact typed) handler(typed); };
                m_Handlers.Add(wrapped);
                return new Subscription(() => m_Handlers.Remove(wrapped));
            }
            public void Publish(IActivityGameFact fact)
            {
                foreach (Action<IActivityGameFact> handler in m_Handlers.ToArray()) handler(fact);
            }
            private sealed class Subscription : IDisposable
            {
                private readonly Action m_Dispose;
                public Subscription(Action dispose) { m_Dispose = dispose; }
                public void Dispose() => m_Dispose();
            }
        }

        private sealed class Rewards : IActivityRewardGateway
        {
            public UniTaskCompletionSource<ActivityRewardReceipt> Pending;
            public UniTaskCompletionSource<ActivityRewardReceipt> PendingStart;
            public readonly List<ActivityRewardRequest> RankRequests = new List<ActivityRewardRequest>();
            public readonly List<ActivityRewardRequest> StartRequests = new List<ActivityRewardRequest>();
            public readonly HashSet<string> StartReceipts = new HashSet<string>();
            public int Grants { get; private set; }
            public bool CanGrant(string resourceKey, string target) =>
                (resourceKey == "currency.money" || resourceKey == TimedRewardSaveData.UnlimitedLifeKey ||
                 resourceKey == "prop.hammer" || resourceKey == "prop.drill" ||
                 resourceKey == "prop.tnt" || resourceKey == "prop.extramove") && target == "profile";
            public UniTask<ActivityRewardReceipt> GrantAsync(ActivityRewardRequest request, CancellationToken cancellationToken = default)
            {
                if (request.Items[0].ResourceKey == TimedRewardSaveData.UnlimitedLifeKey)
                {
                    StartRequests.Add(request);
                    if (PendingStart != null) return PendingStart.Task;
                    return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId,
                        StartReceipts.Add(request.GrantId) ? ActivityRewardStatus.Granted : ActivityRewardStatus.AlreadyGranted));
                }
                RankRequests.Add(request);
                Grants++;
                if (Pending != null) return Pending.Task;
                return UniTask.FromResult(new ActivityRewardReceipt(request.GrantId, ActivityRewardStatus.Granted, "test"));
            }
            public UniTask<ActivityRewardReceipt> GetReceiptAsync(string grantId, CancellationToken cancellationToken = default) =>
                UniTask.FromResult(new ActivityRewardReceipt(grantId, ActivityRewardStatus.NotFound));
        }

        private sealed class UI : IActivityUI
        {
            public string LastPage { get; private set; }
            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request, CancellationToken cancellationToken = default)
            {
                LastPage = request.PageKey;
                return UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Opened,
                    new ActivityPageHandle(RaceActivityModule.Id, 1, 1)));
            }
            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync() => UniTask.CompletedTask;
        }

        private sealed class Context : IActivityContext
        {
            public string ModuleId => RaceActivityModule.Id;
            public string ProfileId => "test";
            public long Generation => 1;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; }
            public IActivityStorage Storage { get; }
            public IActivityGameFacts GameFacts { get; }
            public IActivityRewardGateway Rewards { get; }
            public IActivityUI UI { get; }

            public Context(Clock clock, Storage storage, Facts facts, Rewards rewards, UI ui)
            {
                Clock = clock;
                Storage = storage;
                GameFacts = facts;
                Rewards = rewards;
                UI = ui;
            }
        }
    }
}
