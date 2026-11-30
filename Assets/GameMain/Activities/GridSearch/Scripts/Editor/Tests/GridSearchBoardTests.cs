using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using Cysharp.Threading.Tasks;
using DG.Tweening;
using Lokas.Activities.GridSearch;
using Lokas.Activities.GridSearch.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Editor.Tests.Activity
{
    public sealed class GridSearchBoardTests
    {
        private const string ConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/GridSearchActivityConfig.asset";
        private const string GemVisualConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/GridSearchGemVisualConfig.asset";
        private const string ScheduleConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/GridSearchScheduleConfig.asset";
        private const string Event01ConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/GridSearchEvent01Config.asset";
        private const string Event02ConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/GridSearchEvent02Config.asset";
        private const string RewardConfigPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/Rewards/GridSearchRewardConfig.asset";
        private const string DefinitionPath =
            "Assets/GameMain/Activities/GridSearch/ScriptableObjects/Registry/GridSearchActivityDefinition.asset";
        private const string CatalogPath =
            "Assets/GameMain/ScriptableObjects/ActivitySystem/ActivityModuleCatalog.asset";
        private const string UiFormBytesPath = "Assets/GameMain/DataTables/UIForm.bytes";
        private const string MainPrefabPath =
            "Assets/GameMain/Activities/GridSearch/UI/GridSearchMainUIPanel.prefab";
        private const string StartPrefabPath =
            "Assets/GameMain/Activities/GridSearch/UI/GridSearchStartUIPanel.prefab";
        private const string DetailPrefabPath =
            "Assets/GameMain/Activities/GridSearch/UI/GridSearchDetailUIPanel.prefab";
        private const string EndPrefabPath =
            "Assets/GameMain/Activities/GridSearch/UI/GridSearchEndUIPanel.prefab";
        private const string GridAreaPrefabPath =
            "Assets/GameMain/Activities/GridSearch/UI/GridArea.prefab";
        private const string GatePrefabPath =
            "Assets/GameMain/Activities/GridSearch/UI/Gate.prefab";

        [Test]
        public void SplitConfigAssets_ContainTenStagesSixtyThreeGems()
        {
            GridSearchActivityConfig config = LoadConfig();
            Assert.DoesNotThrow(() => config.ValidateConfiguration(false));
            Assert.That(config.ScheduleConfig, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(config.ScheduleConfig), Is.EqualTo(ScheduleConfigPath));
            Assert.That(config.ScheduleConfig.EventId, Is.EqualTo(1));
            Assert.That(config.ScheduleConfig.EndUtc, Is.GreaterThan(config.ScheduleConfig.StartUtc));
            Assert.That(config.GetEventConfig(config.ScheduleConfig.EventId), Is.Not.Null);
            Assert.That(config.GemVisualConfig, Is.Not.Null);
            Assert.That(config.GemVisualConfig.GemVisuals.Count, Is.EqualTo(22));
            Assert.That(AssetDatabase.GetAssetPath(config.GemVisualConfig), Is.EqualTo(GemVisualConfigPath));
            Assert.That(config.GateThemeConfig, Is.Null);
            for (int stepId = 1; stepId <= 5; stepId++)
                Assert.That(config.GetGateTheme(stepId), Is.Null);
            Assert.That(AssetDatabase.GetAssetPath(config.CrackCellSprite),
                Is.EqualTo("Assets/GameMain/Activities/GridSearch/Textures/DigFX/ChocolateCrack.png"));
            Assert.That(config.ClashCellSprite, Is.Null);
            Assert.That(config.EventConfigs.Count, Is.EqualTo(2));
            Assert.That(AssetDatabase.GetAssetPath(config.GetEventConfig(1)), Is.EqualTo(Event01ConfigPath));
            Assert.That(AssetDatabase.GetAssetPath(config.GetEventConfig(2)), Is.EqualTo(Event02ConfigPath));

            int stageCount = 0;
            int gemCount = 0;
            for (int eventIndex = 0; eventIndex < config.EventConfigs.Count; eventIndex++)
            {
                GridSearchEventConfig eventConfig = config.EventConfigs[eventIndex];
                Assert.That(eventConfig.Stages.Count, Is.EqualTo(5));
                stageCount += eventConfig.Stages.Count;
                for (int stageIndex = 0; stageIndex < eventConfig.Stages.Count; stageIndex++)
                    gemCount += eventConfig.Stages[stageIndex].Gems.Count;
            }

            Assert.That(stageCount, Is.EqualTo(10));
            Assert.That(gemCount, Is.EqualTo(63));
        }

        [Test]
        public void RewardConfig_ContainsRuntimeExportBundlesAndBothEventsResolveThem()
        {
            GridSearchActivityConfig config = LoadConfig();
            Assert.That(config.RewardConfig, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(config.RewardConfig), Is.EqualTo(RewardConfigPath));
            Assert.That(config.RewardConfig.Rewards.Count, Is.EqualTo(5));

            AssertReward(config.GetReward(9001),
                new[] { "currency.money", "prop.extramove", "grid_search.pickaxe", "effect.win_trophy_x2" },
                new[] { RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity,
                    RewardGrantMode.AddQuantity, RewardGrantMode.ExtendDuration },
                new long[] { 100, 1, 3, 600 });
            AssertReward(config.GetReward(9002),
                new[] { "currency.money", "prop.hammer", "grid_search.pickaxe", "effect.win_trophy_x2" },
                new[] { RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity,
                    RewardGrantMode.AddQuantity, RewardGrantMode.ExtendDuration },
                new long[] { 300, 1, 3, 600 });
            AssertReward(config.GetReward(9003),
                new[] { "currency.money", "prop.drill", "prop.hammer", "grid_search.pickaxe" },
                new[] { RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity,
                    RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity },
                new long[] { 300, 2, 1, 5 });
            AssertReward(config.GetReward(9004),
                new[] { "currency.money", "prop.hammer", "prop.extramove", "effect.unlimited_life",
                    "grid_search.pickaxe" },
                new[] { RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity,
                    RewardGrantMode.AddQuantity, RewardGrantMode.UnlimitedUse, RewardGrantMode.AddQuantity },
                new long[] { 500, 1, 2, 1800, 5 });
            AssertReward(config.GetReward(9005),
                new[] { "currency.money", "prop.tnt", "prop.hammer", "prop.drill", "prop.extramove" },
                new[] { RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity,
                    RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity, RewardGrantMode.AddQuantity },
                new long[] { 1000, 1, 1, 2, 2 });

            for (int eventId = 1; eventId <= 2; eventId++)
            {
                for (int stepId = 1; stepId <= 5; stepId++)
                {
                    GridSearchStageDefinition stage = config.GetStage(eventId, stepId);
                    Assert.That(config.GetStageReward(eventId, stepId).id, Is.EqualTo(stage.RewardId));
                }
            }
        }

        [Test]
        public void DiggingAllGemCells_CollectsGemOnlyOnLastCell()
        {
            GridSearchActivityConfig config = LoadConfig();
            GridSearchStageDefinition stage = config.GetStage(1, 1);
            var model = new GridSearchBoardModel(config, stage, 99);
            GridSearchGemPlacement gem = stage.Gems.First(food => model.GetCellsForGem(food.GemId).Count > 1);
            IReadOnlyList<int> cells = model.GetCellsForGem(gem.GemId);
            Assert.That(cells.Count, Is.GreaterThan(1));

            for (int index = 0; index < cells.Count - 1; index++)
                Assert.That(model.Dig(cells[index]).CollectedGemIds, Is.Empty);
            GridSearchDigResult finalDig = model.Dig(cells[cells.Count - 1]);
            Assert.That(finalDig.CollectedGemIds, Is.EquivalentTo(new[] { gem.GemId }));
            Assert.That(model.IsGemCollected(gem.GemId), Is.True);
        }

        [Test]
        public void ActivityRoute_IsRegisteredForHomepageTestEntry()
        {
            GridSearchActivityConfig config = LoadConfig();
            GridSearchActivityDefinition definition =
                AssetDatabase.LoadAssetAtPath<GridSearchActivityDefinition>(DefinitionPath);
            Assert.That(definition, Is.Not.Null);
            Assert.That(definition.Config, Is.SameAs(config));
            Assert.That(definition.ModuleId, Is.EqualTo(GridSearchActivityModule.Id));
            Assert.That(definition.GameIds, Is.EquivalentTo(new[] { "HexaAway" }));
            Assert.That(definition.Pages.Count, Is.EqualTo(4));

            AssertPage(definition, GridSearchPageKeys.Start, UIFormIdRanges.GridSearchStartPage, "GridSearchStartUIPanel", StartPrefabPath);
            AssertPage(definition, GridSearchPageKeys.Main, UIFormIdRanges.GridSearchMain, "GridSearchMainUIPanel", MainPrefabPath);
            AssertPage(definition, GridSearchPageKeys.Details, UIFormIdRanges.GridSearchDetails, "GridSearchDetailUIPanel", DetailPrefabPath);
            AssertPage(definition, GridSearchPageKeys.End, UIFormIdRanges.GridSearchEndPage, "GridSearchEndUIPanel", EndPrefabPath);
            Assert.That((int)UIFormId.GridSearchMainUIPanel, Is.EqualTo(UIFormIdRanges.GridSearchMain));
            Assert.That((int)UIFormId.GridSearchStartUIPanel, Is.EqualTo(UIFormIdRanges.GridSearchStartPage));
            Assert.That((int)UIFormId.GridSearchDetailUIPanel, Is.EqualTo(UIFormIdRanges.GridSearchDetails));
            Assert.That((int)UIFormId.GridSearchEndUIPanel, Is.EqualTo(UIFormIdRanges.GridSearchEndPage));

            ActivityModuleCatalogConfig catalog =
                AssetDatabase.LoadAssetAtPath<ActivityModuleCatalogConfig>(CatalogPath);
            Assert.That(catalog, Is.Not.Null);
            Assert.That(catalog.Modules, Does.Contain(definition));
            Assert.That(definition.CreateModule(), Is.TypeOf<GridSearchActivityModule>());

            TextAsset uiFormBytes = AssetDatabase.LoadAssetAtPath<TextAsset>(UiFormBytesPath);
            Assert.That(uiFormBytes, Is.Not.Null);
            Assert.That(uiFormBytes.bytes.Length, Is.GreaterThan(0));
        }

        [Test]
        public void DuplicateCell_DoesNotConsumeSecondPickaxe()
        {
            GridSearchActivityConfig config = LoadConfig();
            var model = new GridSearchBoardModel(config, config.GetStage(1, 1), 2);
            GridSearchDigResult first = model.Dig(0);
            GridSearchDigResult duplicate = model.Dig(0);
            Assert.That(first.Status, Is.EqualTo(GridSearchDigStatus.Opened));
            Assert.That(duplicate.Status, Is.EqualTo(GridSearchDigStatus.AlreadyOpened));
            Assert.That(model.PickaxeCount, Is.EqualTo(1));
        }

        [Test]
        public void RestoredCollectedGem_RepairsItsOpenedCells()
        {
            GridSearchActivityConfig config = LoadConfig();
            GridSearchStageDefinition stage = config.GetStage(2, 1);
            GridSearchGemPlacement gem = stage.Gems[0];
            var model = new GridSearchBoardModel(config, stage, 5, null, new[] { gem.GemId });
            foreach (int cellId in model.GetCellsForGem(gem.GemId))
                Assert.That(model.IsCellOpen(cellId), Is.True);
        }

        [Test]
        public void TrayTemplate_ContainsCurrentKitchenFrameCounterAndAlignedFoodLayer()
        {
            var main = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var template = AssetDatabase.LoadAssetAtPath<GameObject>(GridAreaPrefabPath);
            var authored = main.transform.Find("SafeArea/GameArea/GridArea");
            foreach (string path in new[] { "BG", "Count_base_frame", "Count_base_frame/Icon" })
            {
                var expected = authored.Find(path).GetComponent<Image>();
                var actual = template.transform.Find(path).GetComponent<Image>();
                Assert.That(actual.sprite, Is.SameAs(expected.sprite), path);
                if (path != "Count_base_frame/Icon")
                    Assert.That(actual.rectTransform.sizeDelta, Is.EqualTo(expected.rectTransform.sizeDelta), path);
                Assert.That(actual.rectTransform.rect.width, Is.GreaterThan(0f), path);
            }
            var mask = main.transform.Find("SafeArea/GameArea").GetComponent<RectMask2D>();
            Assert.That(mask, Is.Not.Null);
            Assert.That(mask.padding.y, Is.LessThanOrEqualTo(-64f), "Keep the entire handle visible at rest");
            for (int step = 1; step <= 5; step++)
            {
                var button = main.transform.Find($"SafeArea/RewardArea/ChestArea/Chest_{step}/Btn_Claim");
                var label = button.GetComponentInChildren<TMPro.TMP_Text>(true);
                Assert.That(((RectTransform)button).sizeDelta, Is.EqualTo(new Vector2(160, 64)));
                Assert.That(label.enableAutoSizing, Is.True);
                Assert.That(label.enableWordWrapping, Is.False);
                Assert.That(label.fontSizeMax, Is.LessThanOrEqualTo(28f));
                Assert.That(label.margin.x, Is.GreaterThanOrEqualTo(12f));
            }
        }

        [Test]
        public void TraySwitch_ExitsUpAndEntersFromBelow_MovesWholeThemeAndResetsWhenInterrupted()
        {
            var canvasObject = new GameObject("GridSearchTrayTransitionCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject page = null;
            try
            {
                page = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath), canvasObject.transform);
                var panel = page.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 1, 99));
                RectTransform outgoing = panel.CurrentGridArea;
                Vector2 rest = outgoing.anchoredPosition;
                var grid = (RectTransform)outgoing.Find("GridPanel");
                var food = (RectTransform)outgoing.Find("GemRoot");
                Assert.That(food.anchoredPosition, Is.EqualTo(grid.anchoredPosition));
                Assert.That(food.sizeDelta, Is.EqualTo(grid.sizeDelta));
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                typeof(GridSearchMainUIPanel).GetMethod("PlayGridSwitch", flags)
                    .Invoke(panel, new object[] { panel.Config.GetStage(1, 2), 99, (System.Action)(() => { }) });
                RectTransform incoming = panel.CurrentGridArea;
                Assert.That(incoming.anchoredPosition.y, Is.LessThan(rest.y));
                foreach (string path in new[] { "BG", "Count_base_frame", "Count_base_frame/Icon" })
                    Assert.That(incoming.Find(path).GetComponent<Image>().sprite,
                        Is.SameAs(outgoing.Find(path).GetComponent<Image>().sprite));
                var tween = (Tween)typeof(GridSearchMainUIPanel).GetField("m_GridTransitionTween", flags).GetValue(panel);
                tween.Pause();
                tween.Goto(tween.Duration() * .5f, false);
                Assert.That(outgoing.anchoredPosition.y, Is.GreaterThan(rest.y));
                Assert.That(incoming.anchoredPosition.y, Is.LessThan(rest.y));
                Assert.That(incoming.Find("Count_base_frame").IsChildOf(incoming), Is.True);
                typeof(GridSearchMainUIPanel).GetMethod("ResetRuntimeBoard", flags).Invoke(panel, null);
                Assert.That(outgoing == null, Is.True);
                Assert.That(panel.CurrentGridArea.anchoredPosition, Is.EqualTo(rest));
                Assert.That(panel.CurrentGridArea.Find("Count_base_frame").gameObject.activeSelf, Is.True);

                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 1, 3));
                Assert.That(panel.CurrentGridArea, Is.SameAs(incoming));
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(3));
            }
            finally
            {
                if (page != null) Object.DestroyImmediate(page);
                Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void ConfigAsset_AndPrefabs_AreFullyBound()
        {
            GridSearchActivityConfig config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(ConfigPath);
            Assert.That(config, Is.Not.Null);
            Assert.DoesNotThrow(() => config.ValidateConfiguration());

            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            Assert.That(mainPrefab, Is.Not.Null);
            GridSearchMainUIPanel panel = mainPrefab.GetComponent<GridSearchMainUIPanel>();
            Assert.That(panel, Is.Not.Null);
            Assert.That(panel.Config, Is.SameAs(config));
            var gridAreaPrefab = GetObjectReference(panel, "m_GridAreaPrefab") as GridSearchGridAreaView;
            Assert.That(gridAreaPrefab, Is.Not.Null);
            Assert.That(AssetDatabase.GetAssetPath(gridAreaPrefab), Is.EqualTo(GridAreaPrefabPath));
            Transform initialGrid = mainPrefab.transform.Find("SafeArea/GameArea/GridArea");
            var initialGridView = GetObjectReference(panel, "m_InitialGridArea") as GridSearchGridAreaView;
            Assert.That(initialGridView, Is.Not.Null);
            Assert.That(initialGridView.transform, Is.SameAs(initialGrid));
            AssertGridBindings(initialGridView);
            AssertGridBindings(gridAreaPrefab);

            foreach (string field in new[] { "m_CloseButton", "m_DetailButton", "m_RewardSlider", "m_CountdownText",
                "m_HammerGuideTip", "m_HammerGuideTipBackground", "m_NoHammersTip", "m_NoHammersTipBackground" })
                Assert.That(GetObjectReference(panel, field), Is.Not.Null, field);

            SerializedProperty chests = new SerializedObject(panel).FindProperty("m_RewardChestViews");
            Assert.That(chests.arraySize, Is.EqualTo(5));
            for (int index = 0; index < chests.arraySize; index++)
            {
                SerializedProperty chest = chests.GetArrayElementAtIndex(index);
                foreach (string field in new[] { "ChestView", "ClosedImage", "ClaimedMark", "StepLabel", "StepText", "ClaimButton" })
                    Assert.That(chest.FindPropertyRelative(field).objectReferenceValue, Is.Not.Null,
                        $"Step {index + 1}: {field}");
            }

            GameObject completionPage = panel.CompletionPage;
            Assert.That(completionPage, Is.Not.Null);
            Transform safeArea = mainPrefab.transform.Find("SafeArea");
            Assert.That(completionPage.transform.parent, Is.SameAs(safeArea));
            Assert.That(completionPage.transform.GetSiblingIndex(),
                Is.GreaterThan(safeArea.Find("GameArea").GetSiblingIndex()));
            Assert.That(completionPage.transform.GetSiblingIndex(),
                Is.LessThan(safeArea.Find("RewardArea").GetSiblingIndex()));
            Assert.That(completionPage.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
            Assert.That(completionPage.activeSelf, Is.False);
            RectTransform completionRect = completionPage.GetComponent<RectTransform>();
            Assert.That(completionRect.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(completionRect.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(completionPage.GetComponent<UnityEngine.UI.Image>().raycastTarget, Is.True);
            Assert.That(mainPrefab.transform.Find("SafeArea/GateArea/Gate"), Is.Null);
            Assert.That(mainPrefab.transform.Find("SafeArea/GateArea/Gate_Next"), Is.Null);
            Transform foodPlateRow = mainPrefab.transform.Find("SafeArea/GateArea/desk/FoodPlateRow");
            Assert.That(foodPlateRow, Is.Not.Null);
            Assert.That(GetObjectReference(panel, "m_FoodPlateRow"), Is.SameAs(foodPlateRow));
            Assert.That(GetObjectReference(panel, "m_FoodPlatePrefab"), Is.TypeOf<GridSearchFoodPlateView>());

            Assert.That(AssetDatabase.GetDependencies(MainPrefabPath), Does.Not.Contain(GatePrefabPath));
        }

        [Test]
        public void PopupPrefabs_HaveTheirPageComponentsAndButtonBindings()
        {
            AssertPopupPrefab<GridSearchStartUIPanel>(StartPrefabPath, "m_StartButton", "m_CloseButton");
            AssertPopupPrefab<GridSearchDetailUIPanel>(DetailPrefabPath, "m_ContinueButton");
            AssertPopupPrefab<GridSearchEndUIPanel>(EndPrefabPath, "m_NextButton");
        }

        [Test]
        public void StartPrefab_BindsTitleCountdownView()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(StartPrefabPath);
            var panel = prefab.GetComponent<GridSearchStartUIPanel>();
            var countdown = prefab.GetComponentInChildren<CountdownView>(true);

            Assert.That(countdown, Is.Not.Null);
            Assert.That(GetObjectReference(panel, "m_CountdownView"), Is.SameAs(countdown));
        }

        [Test]
        public void RewardProgress_BindsStageChestStylesAndScheduleCountdown()
        {
            GridSearchActivityConfig config = LoadConfig();
            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var canvasObject = new GameObject("GridSearchRewardProgressCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject panelObject = null;
            System.DateTimeOffset now = config.ScheduleConfig.EndUtc - System.TimeSpan.FromDays(9) -
                System.TimeSpan.FromHours(15);
            try
            {
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                panelObject = Object.Instantiate(mainPrefab, canvasObject.transform);
                GridSearchMainUIPanel panel = panelObject.GetComponent<GridSearchMainUIPanel>();
                int claimedStepId = 0;
                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 3, 99,
                    countdownEndUtc: config.ScheduleConfig.EndUtc, utcNow: () => now,
                    claimedRewardStepIds: new[] { 1 }, claimRewardAsync: stepId =>
                    {
                        claimedStepId = stepId;
                        return UniTask.FromResult(new ActivityRewardReceipt($"test/{stepId}",
                            ActivityRewardStatus.Granted));
                    }));

                Slider slider = panelObject.transform.Find("SafeArea/RewardArea/RewardSlider")
                    ?.GetComponent<Slider>();
                Assert.That(slider, Is.Not.Null);
                Assert.That(slider.interactable, Is.False);
                Assert.That(slider.normalizedValue, Is.EqualTo(0.5f).Within(0.001f));

                slider.SetValueWithoutNotify(slider.minValue);
                MethodInfo refreshProgress = typeof(GridSearchMainUIPanel).GetMethod("RefreshRewardProgress",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(refreshProgress, Is.Not.Null);
                refreshProgress.Invoke(panel, new object[] { config.GetStage(1, 3), true });
                Tween progressTween = (Tween)typeof(GridSearchMainUIPanel)
                    .GetField("m_RewardProgressTween", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.GetValue(panel);
                Assert.That(progressTween, Is.Not.Null);
                Assert.That(progressTween.IsActive(), Is.True);
                Assert.That(slider.normalizedValue, Is.Zero.Within(0.001f));
                progressTween.Complete(true);
                Assert.That(slider.normalizedValue, Is.EqualTo(0.5f).Within(0.001f));

                for (int stepId = 1; stepId <= 5; stepId++)
                {
                    Transform chest = panelObject.transform.Find(
                        $"SafeArea/RewardArea/ChestArea/Chest_{stepId}");
                    Assert.That(chest, Is.Not.Null);
                    Image closedImage = chest.Find("RewardChest/Root/Icon_Chest")?.GetComponent<Image>();
                    Assert.That(closedImage, Is.Not.Null);
                    var style = config.GetStageReward(1, stepId).ChestStyle;
                    Assert.That(closedImage.sprite, Is.SameAs(stepId == 1 ? style.OpenedSprite : style.ClosedSprite));
                    Assert.That(chest.Find("Label_Step")?.GetComponentInChildren<TMPro.TMP_Text>(true)?.text,
                        Is.EqualTo($"Step{stepId}"));
                    Assert.That(chest.Find("RewardChest").GetComponent<Button>(), Is.Not.Null);
                    Assert.That(chest.Find("RewardChest").GetComponent<RewardChestView>(), Is.Not.Null);
                }

                Transform firstChest = panelObject.transform.Find(
                    "SafeArea/RewardArea/ChestArea/Chest_1");
                Assert.That(firstChest.Find("RewardChest/Root/Icon_Chest").gameObject.activeSelf, Is.True);
                Assert.That(firstChest.Find("ClaimedMark").gameObject.activeSelf, Is.False);
                Assert.That(firstChest.Find("Label_Step").gameObject.activeSelf, Is.False);
                Assert.That(firstChest.Find("Btn_Claim").gameObject.activeSelf, Is.False);

                Transform secondChest = panelObject.transform.Find(
                    "SafeArea/RewardArea/ChestArea/Chest_2");
                Assert.That(secondChest.Find("RewardChest/Root/Icon_Chest").gameObject.activeSelf, Is.True);
                Assert.That(secondChest.Find("ClaimedMark").gameObject.activeSelf, Is.False);
                Assert.That(secondChest.Find("Label_Step").gameObject.activeSelf, Is.False);
                Button secondClaimButton = secondChest.Find("Btn_Claim").GetComponent<Button>();
                Assert.That(secondClaimButton.gameObject.activeSelf, Is.True);
                Assert.That(secondClaimButton.interactable, Is.True);

                Transform thirdChest = panelObject.transform.Find(
                    "SafeArea/RewardArea/ChestArea/Chest_3");
                Assert.That(thirdChest.Find("Label_Step").gameObject.activeSelf, Is.True);
                Assert.That(thirdChest.Find("Btn_Claim").gameObject.activeSelf, Is.False);

                RewardTooltipView tooltip = firstChest.GetComponentInChildren<RewardTooltipView>(true);
                Assert.That(tooltip, Is.Not.Null);
                firstChest.Find("RewardChest").GetComponent<Button>().onClick.Invoke();
                Assert.That(tooltip.IsVisible, Is.True);
                tooltip.HideImmediate();

                secondClaimButton.onClick.Invoke();
                Assert.That(claimedStepId, Is.EqualTo(2));
                Assert.That(secondChest.Find("Btn_Claim").gameObject.activeSelf, Is.False);
                Assert.That(secondChest.Find("RewardChest/Root/Icon_Chest").gameObject.activeSelf, Is.True);
                Assert.That(secondChest.Find("RewardChest/Root/Icon_Chest").GetComponent<Image>().sprite,
                    Is.SameAs(config.GetStageReward(1, 2).ChestStyle.OpenedSprite));

                Assert.That(panel.CountdownText, Is.Not.Null);
                Assert.That(panel.CountdownText.text, Is.EqualTo("9d 15h"));

                now = config.ScheduleConfig.EndUtc - new System.TimeSpan(0, 1, 2, 3);
                MethodInfo refreshCountdown = typeof(GridSearchMainUIPanel).GetMethod("RefreshCountdown",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(refreshCountdown, Is.Not.Null);
                refreshCountdown.Invoke(panel, null);
                Assert.That(panel.CountdownText.text, Is.EqualTo("01h 02m 03s"));
            }
            finally
            {
                DOTween.KillAll();
                if (panelObject != null) Object.DestroyImmediate(panelObject);
                Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void TestPickaxeControl_UpdatesOpenBoardImmediately()
        {
            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var canvasObject = new GameObject("GridSearchPickaxeControlCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject panelObject = null;
            try
            {
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                panelObject = Object.Instantiate(mainPrefab, canvasObject.transform);
                GridSearchMainUIPanel panel = panelObject.GetComponent<GridSearchMainUIPanel>();
                var args = new GridSearchBoardOpenArgs(1, 1, 3);

                System.Type controlsType = typeof(GridSearchBoardOpenArgs).Assembly.GetType(
                    "Lokas.Activities.GridSearch.UI.GridSearchBoardTestControls");
                Assert.That(controlsType, Is.Not.Null);
                object controls = System.Activator.CreateInstance(controlsType, true);
                MethodInfo synchronize = controlsType.GetMethod("SynchronizePickaxeCount",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo setPickaxes = controlsType.GetMethod("SetPickaxeCount",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                MethodInfo attach = typeof(GridSearchBoardOpenArgs).GetMethod("AttachTestControls",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.That(synchronize, Is.Not.Null);
                Assert.That(setPickaxes, Is.Not.Null);
                Assert.That(attach, Is.Not.Null);
                synchronize.Invoke(controls, new object[] { 3 });
                attach.Invoke(args, new[] { controls });

                panel.InitializeBoard(args);
                var pickaxeText = GetObjectReference(panel.CurrentGridArea.GetComponent<GridSearchGridAreaView>(),
                    "m_PickaxeCountText") as TMPro.TMP_Text;
                Assert.That(pickaxeText, Is.Not.Null);
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(3));
                Assert.That(pickaxeText.text, Is.EqualTo("x3"));

                setPickaxes.Invoke(controls, new object[] { 777 });
                Assert.That(panel.Model.PickaxeCount, Is.EqualTo(777));
                Assert.That(pickaxeText.text, Is.EqualTo("x777"));

                setPickaxes.Invoke(controls, new object[] { 0 });
                Assert.That(panel.Model.PickaxeCount, Is.Zero);
                Assert.That(pickaxeText.text, Is.EqualTo("x0"));

                var guide = (CanvasGroup)GetObjectReference(panel, "m_HammerGuideTip");
                var empty = (CanvasGroup)GetObjectReference(panel, "m_NoHammersTip");
                var grid = panel.CurrentGridArea.Find("GridPanel");
                Assert.That(guide.gameObject.activeSelf, Is.True);
                Assert.That(guide.alpha, Is.Zero);
                Assert.That(guide.transform.localScale.x, Is.LessThan(1f));
                Assert.That(empty.gameObject.activeSelf, Is.False);
                DOTween.CompleteAll(true);
                Assert.That(guide.alpha, Is.EqualTo(1f));
                Assert.That(guide.transform.localScale, Is.EqualTo(Vector3.one));

                setPickaxes.Invoke(controls, new object[] { 0 });
                Assert.That(guide.alpha, Is.EqualTo(1f));

                grid.GetChild(0).GetComponent<GridSearchCellView>().OnPointerClick(null);
                Assert.That(empty.gameObject.activeSelf, Is.True);
                Assert.That(empty.alpha, Is.Zero);
                Assert.That(panel.Model.IsCellOpen(0), Is.False);
                Assert.That(panel.Model.PickaxeCount, Is.Zero);
                DOTween.CompleteAll(true);
                Assert.That(empty.gameObject.activeSelf, Is.False);
                Assert.That(guide.gameObject.activeSelf, Is.True);

                grid.GetChild(1).GetComponent<GridSearchCellView>().OnPointerClick(null);
                Assert.That(empty.gameObject.activeSelf, Is.True);
                setPickaxes.Invoke(controls, new object[] { 1 });
                Assert.That(guide.gameObject.activeSelf, Is.False);
                Assert.That(empty.gameObject.activeSelf, Is.False);
            }
            finally
            {
                DOTween.KillAll();
                if (panelObject != null) Object.DestroyImmediate(panelObject);
                Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void CollectingGem_UpdatesFoodPlateAndRestoresItOnReopen()
        {
            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var canvasObject = new GameObject("GridSearchTestCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject panelObject = null;
            try
            {
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                panelObject = Object.Instantiate(mainPrefab, canvasObject.transform);
                GridSearchMainUIPanel panel = panelObject.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 1, 99));

                GridSearchGemPlacement gem = panel.Model.Stage.Gems[0];
                int required = panel.Model.Stage.Gems.Count(item => item.GemType == gem.GemType);
                Transform row = panelObject.transform.Find("SafeArea/GateArea/desk/FoodPlateRow");
                Assert.That(row.childCount, Is.EqualTo(panel.Model.Stage.Gems.Select(item => item.GemType).Distinct().Count()));
                var plate = row.Find($"FoodPlate_{gem.GemType}").GetComponent<GridSearchFoodPlateView>();
                var count = plate.GetComponentInChildren<TMPro.TMP_Text>();
                Assert.That(plate.Food.enabled, Is.False);
                Assert.That(count.text, Is.EqualTo($"0/{required}"));

                IReadOnlyList<int> cellIds = panel.Model.GetCellsForGem(gem.GemId);
                Transform gridPanel = panelObject.transform.Find("SafeArea/GameArea/GridArea/GridPanel");
                int collectedGemId = 0;
                panel.GemCollected += gemId => collectedGemId = gemId;

                for (int index = 0; index < cellIds.Count; index++)
                {
                    GridSearchCellView cell = gridPanel.GetChild(cellIds[index]).GetComponent<GridSearchCellView>();
                    Assert.That(cell, Is.Not.Null);
                    cell.OnPointerClick(null);
                    DOTween.CompleteAll(true);
                }
                DOTween.CompleteAll(true);

                Assert.That(panel.Model.IsGemCollected(gem.GemId), Is.True);
                Assert.That(collectedGemId, Is.EqualTo(gem.GemId));
                var gemImage = panel.CurrentGridArea.Find($"GemRoot/PuzzleGem_{gem.GemId}/Gem").GetComponent<Image>();
                Assert.That(gemImage.enabled, Is.False);
                Assert.That(panel.transform.Find("FlyingFood"), Is.Null);
                Assert.That(plate.Food.enabled, Is.True);
                Assert.That(count.text, Is.EqualTo($"1/{required}"));

                GridSearchBoardSnapshot snapshot = panel.Model.CreateSnapshot();
                panel.InitializeBoard(new GridSearchBoardOpenArgs(snapshot.EventId, snapshot.StepId, snapshot.PickaxeCount,
                    snapshot.OpenCellIds, snapshot.CollectedGemIds));
                var restoredPlate = row.Find($"FoodPlate_{gem.GemType}").GetComponent<GridSearchFoodPlateView>();
                Assert.That(restoredPlate.Food.enabled, Is.True);
                Assert.That(restoredPlate.GetComponentInChildren<TMPro.TMP_Text>(true).text, Is.EqualTo($"1/{required}"));
                var restoredGem = panel.CurrentGridArea.Find($"GemRoot/PuzzleGem_{gem.GemId}/Gem").GetComponent<Image>();
                Assert.That(restoredGem.enabled, Is.False);
            }
            finally
            {
                DOTween.KillAll();
                if (panelObject != null) Object.DestroyImmediate(panelObject);
                Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void CompletingStage_ReplacesTheGrid()
        {
            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var canvasObject = new GameObject("GridSearchGridTransitionCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject panelObject = null;
            try
            {
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                panelObject = Object.Instantiate(mainPrefab, canvasObject.transform);
                GridSearchMainUIPanel panel = panelObject.GetComponent<GridSearchMainUIPanel>();
                int completedCount = 0;
                panel.StageCompleted += () => completedCount++;
                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 1, 99));

                RectTransform firstGrid = panel.CurrentGridArea;
                CompleteCurrentStage(panel);

                Assert.That(completedCount, Is.EqualTo(1));
                Assert.That(panel.Model.Stage.StepId, Is.EqualTo(2));
                Assert.That(panel.CurrentGridArea, Is.Not.SameAs(firstGrid));
                Assert.That(firstGrid == null, Is.True);
                Assert.That(panel.CurrentGridArea.anchoredPosition, Is.EqualTo(AuthoredGridPosition));
                Assert.That(panel.CompletionPage.activeSelf, Is.False);
            }
            finally
            {
                if (panelObject != null) Object.DestroyImmediate(panelObject);
                Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void RestoringCompletedFinalStage_ShowsCompletionPage()
        {
            GridSearchActivityConfig config = LoadConfig();
            GridSearchStageDefinition stage = config.GetStage(1, 5);
            var restoredModel = new GridSearchBoardModel(config, stage, 999);
            int cellCount = stage.CellCount * stage.CellCount;
            for (int cellId = 0; cellId < cellCount && !restoredModel.IsStageComplete; cellId++)
                restoredModel.Dig(cellId);
            GridSearchBoardSnapshot snapshot = restoredModel.CreateSnapshot();
            Assert.That(snapshot.IsStageComplete, Is.True);

            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var canvasObject = new GameObject("GridSearchCompletedRestoreCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject panelObject = null;
            try
            {
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                panelObject = Object.Instantiate(mainPrefab, canvasObject.transform);
                GridSearchMainUIPanel panel = panelObject.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(new GridSearchBoardOpenArgs(snapshot.EventId, snapshot.StepId,
                    snapshot.PickaxeCount, snapshot.OpenCellIds, snapshot.CollectedGemIds));

                Assert.That(panel.Model.Stage.StepId, Is.EqualTo(5));
                Assert.That(panel.Model.IsStageComplete, Is.True);
                Assert.That(panel.CurrentGridArea.gameObject.activeSelf, Is.False);
                Assert.That(panel.CompletionPage.activeSelf, Is.True);
                var completionCanvasGroup = panel.CompletionPage.GetComponent<CanvasGroup>();
                Assert.That(completionCanvasGroup.alpha, Is.Zero);
                DOTween.Complete(completionCanvasGroup);
                Assert.That(completionCanvasGroup.alpha, Is.EqualTo(1f));
            }
            finally
            {
                DOTween.KillAll();
                if (panelObject != null) Object.DestroyImmediate(panelObject);
                Object.DestroyImmediate(canvasObject);
            }
        }

        [Test]
        public void CompletingFiveStages_LoopsGridAreas_ThenShowsCompletionPage()
        {
            GameObject mainPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainPrefabPath);
            var canvasObject = new GameObject("GridSearchFiveStageCanvas", typeof(RectTransform), typeof(Canvas));
            GameObject panelObject = null;
            try
            {
                canvasObject.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                panelObject = Object.Instantiate(mainPrefab, canvasObject.transform);
                GridSearchMainUIPanel panel = panelObject.GetComponent<GridSearchMainUIPanel>();
                int completedCount = 0;
                panel.StageCompleted += () => completedCount++;
                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 1, 999));
                Slider rewardSlider = panelObject.transform.Find("SafeArea/RewardArea/RewardSlider")
                    ?.GetComponent<Slider>();
                Assert.That(rewardSlider, Is.Not.Null);
                Assert.That(rewardSlider.normalizedValue, Is.Zero.Within(0.001f));
                Assert.That(panelObject.transform.Find("SafeArea/RewardArea/ChestArea/Chest_1/Label_Step")
                    .gameObject.activeSelf, Is.True);

                for (int stepId = 1; stepId <= 5; stepId++)
                {
                    Assert.That(panel.Model.Stage.StepId, Is.EqualTo(stepId));
                    CompleteCurrentStage(panel);
                    Assert.That(completedCount, Is.EqualTo(stepId));
                    Assert.That(rewardSlider.normalizedValue,
                        Is.EqualTo(Mathf.Min(stepId, 4) / 4f).Within(0.001f));
                    Transform reachedChest = panelObject.transform.Find(
                        $"SafeArea/RewardArea/ChestArea/Chest_{stepId}");
                    Assert.That(reachedChest.Find("Label_Step").gameObject.activeSelf, Is.False);
                    Assert.That(reachedChest.Find("Btn_Claim").gameObject.activeSelf, Is.True);
                    Assert.That(reachedChest.Find("ClaimedMark").gameObject.activeSelf, Is.False);

                    if (stepId < 5)
                    {
                        Assert.That(panel.Model.Stage.StepId, Is.EqualTo(stepId + 1));
                        Assert.That(panel.CurrentGridArea.anchoredPosition, Is.EqualTo(AuthoredGridPosition));
                        Assert.That(panel.CompletionPage.activeSelf, Is.False);
                    }
                    else
                    {
                        Assert.That(panel.Model.IsStageComplete, Is.True);
                        Assert.That(panel.CurrentGridArea.gameObject.activeSelf, Is.False);
                        Assert.That(panel.CompletionPage.activeSelf, Is.True);
                        Assert.That(panel.CompletionPage.GetComponent<CanvasGroup>().alpha, Is.EqualTo(1f));
                    }
                }
            }
            finally
            {
                if (panelObject != null) Object.DestroyImmediate(panelObject);
                Object.DestroyImmediate(canvasObject);
            }
        }

        private static void CompleteCurrentStage(GridSearchMainUIPanel panel)
        {
            GridSearchBoardModel model = panel.Model;
            Transform gridPanel = panel.CurrentGridArea.Find("GridPanel");
            var requiredCells = new SortedSet<int>();
            for (int gemIndex = 0; gemIndex < model.Stage.Gems.Count; gemIndex++)
            {
                IReadOnlyList<int> cells = model.GetCellsForGem(model.Stage.Gems[gemIndex].GemId);
                for (int cellIndex = 0; cellIndex < cells.Count; cellIndex++)
                    requiredCells.Add(cells[cellIndex]);
            }

            foreach (int cellId in requiredCells)
            {
                GridSearchCellView cell = gridPanel.GetChild(cellId).GetComponent<GridSearchCellView>();
                Assert.That(cell, Is.Not.Null);
                cell.OnPointerClick(null);
                for (int tweenPass = 0; tweenPass < 8; tweenPass++) DOTween.CompleteAll(true);
                if (model.IsStageComplete) break;
            }

            for (int tweenPass = 0; tweenPass < 8; tweenPass++) DOTween.CompleteAll(true);
            Assert.That(model.IsStageComplete, Is.True);
        }

        private static void AssertPage(GridSearchActivityDefinition definition, string pageKey, int uiFormId,
            string assetName, string prefabPath)
        {
            ActivityPageDefinition match = default;
            bool found = false;
            foreach (ActivityPageDefinition page in definition.Pages)
            {
                if (page.PageKey != pageKey) continue;
                match = page;
                found = true;
                break;
            }
            Assert.That(found, Is.True, $"Missing GridSearch page '{pageKey}'.");
            Assert.That(match.UIFormId, Is.EqualTo(uiFormId));
            Assert.That(match.AssetName, Is.EqualTo(assetName));
            Assert.That(match.PrefabAssetPath, Is.EqualTo(prefabPath));
        }

        private static void AssertGridBindings(GridSearchGridAreaView view)
        {
            var grid = view.transform;
            Transform gridPanel = grid.Find("GridPanel");
            Assert.That(GetObjectReference(view, "m_Layout"), Is.SameAs(gridPanel.GetComponent<GridLayoutGroup>()));
            Assert.That(GetObjectReference(view, "m_GemRoot"), Is.SameAs(grid.Find("GemRoot")));
            Assert.That(GetObjectReference(view, "m_PickaxeCounter"), Is.SameAs(grid.Find("Count_base_frame")));
            Assert.That(GetObjectReference(view, "m_PickaxeCountText"), Is.Not.Null);

            SerializedProperty cells = new SerializedObject(view).FindProperty("m_Cells");
            Assert.That(cells.arraySize, Is.EqualTo(gridPanel.childCount));
            for (int index = 0; index < cells.arraySize; index++)
            {
                Transform child = gridPanel.GetChild(index);
                Object cell = cells.GetArrayElementAtIndex(index).objectReferenceValue;
                Assert.That(cell, Is.Not.Null, child.name);
                Assert.That(cell, Is.SameAs(child.GetComponent<GridSearchCellView>()));
                Assert.That(GetObjectReference(cell, "m_Image"), Is.SameAs(child.GetComponent<Image>()));
            }
        }

        private static void AssertPopupPrefab<T>(string prefabPath, params string[] buttonProperties)
            where T : Component
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            Assert.That(prefab, Is.Not.Null, prefabPath);
            T panel = prefab.GetComponent<T>();
            Assert.That(panel, Is.Not.Null, prefabPath);
            Assert.That(prefab.GetComponent<CanvasGroup>(), Is.Not.Null, prefabPath);
            if (prefabPath != DetailPrefabPath)
            {
                Transform card = prefab.transform.Find("CardArea/ReferenceImage");
                Assert.That(card.GetComponent<Image>().sprite.name, Is.EqualTo(prefabPath == StartPrefabPath ? "mining_start" : "mining_end"));
                if (prefabPath == StartPrefabPath)
                    Assert.That(card.GetComponent<AspectRatioFitter>().aspectMode, Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));
            }
            foreach (string propertyName in buttonProperties)
                Assert.That(GetObjectReference(panel, propertyName), Is.Not.Null,
                    $"{prefabPath} has no binding for {propertyName}.");
        }

        private static Vector2 AuthoredGridPosition =>
            AssetDatabase.LoadAssetAtPath<GameObject>(GridAreaPrefabPath).GetComponent<RectTransform>().anchoredPosition;

        private static Object GetObjectReference(Object target, string propertyPath)
        {
            var serializedObject = new SerializedObject(target);
            SerializedProperty property = serializedObject.FindProperty(propertyPath);
            Assert.That(property, Is.Not.Null, $"Missing serialized property {propertyPath}.");
            return property.objectReferenceValue;
        }

        private static void AssertReward(GridSearchRewardDefinition reward, string[] resourceKeys,
            RewardGrantMode[] grantModes, long[] amounts)
        {
            Assert.That(reward, Is.Not.Null);
            Assert.That(reward.Entries.Count, Is.EqualTo(resourceKeys.Length));
            Assert.That(grantModes.Length, Is.EqualTo(resourceKeys.Length));
            Assert.That(amounts.Length, Is.EqualTo(resourceKeys.Length));
            for (int index = 0; index < resourceKeys.Length; index++)
            {
                RewardEntry entry = reward.Entries[index];
                Assert.That(entry.ResourceKey,
                    Is.EqualTo(resourceKeys[index]),
                    $"RewardId={reward.id}, entry={index}");
                Assert.That(entry.GrantMode, Is.EqualTo(grantModes[index]), $"RewardId={reward.id}, entry={index}");
                Assert.That(entry.RequestAmount, Is.EqualTo(amounts[index]), $"RewardId={reward.id}, entry={index}");
            }
        }

        private static GridSearchActivityConfig LoadConfig()
        {
            GridSearchActivityConfig config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(ConfigPath);
            Assert.That(config, Is.Not.Null);
            return config;
        }

    }
}
