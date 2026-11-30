using System;
using System.Collections.Generic;
using System.Reflection;
using Lokas.Activities.GridSearch;
using Lokas.Activities.GridSearch.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Lokas.Editor.Tests.Activity
{
    public sealed class GridSearchLayoutTests
    {
        private const string Root = "Assets/GameMain/Activities/GridSearch/";

        [Test]
        public void ActiveFoods_KeepOneFootprintPerSprite_AndCookiesAlwaysOccupyFourCells()
        {
            var config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(Root + "ScriptableObjects/GridSearchActivityConfig.asset");
            var sizes = new Dictionary<Sprite, Vector2Int>();
            foreach (var ev in config.EventConfigs)
            foreach (var stage in ev.Stages)
            foreach (var gem in stage.Gems)
            {
                var visual = config.GetGemVisual(gem.GemType);
                Assert.That(gem.GemType, Is.Not.EqualTo(23));
                if (sizes.TryGetValue(visual.GemSprite, out Vector2Int size))
                    Assert.That(visual.GridSize, Is.EqualTo(size));
                sizes[visual.GemSprite] = visual.GridSize;
                if (visual.GemSprite == config.GetGemVisual(5).GemSprite)
                    Assert.That(visual.GridSize, Is.EqualTo(new Vector2Int(2, 2)));
            }

            Assert.DoesNotThrow(() => config.ValidateConfiguration());
        }

        [TestCase(1)]
        [TestCase(2)]
        public void DefaultStageRegeneration_UsesFixedFoodsAndFitsAllStages(int eventId)
        {
            var config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(Root + "ScriptableObjects/GridSearchActivityConfig.asset");
            var authored = config.GetEventConfig(eventId);
            var copy = UnityEngine.Object.Instantiate(authored);
            try
            {
                typeof(GridSearchEventConfig).GetMethod("RegenerateDefaultStages", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(copy, null);
                Assert.DoesNotThrow(() => copy.ValidateConfiguration(config.GemVisualConfig));
                for (int step = 1; step <= 5; step++)
                {
                    var stage = copy.GetStage(step);
                    var expected = authored.GetStage(step);
                    Assert.That(stage.CellCount, Is.EqualTo(expected.CellCount));
                    Assert.That(stage.RewardId, Is.EqualTo(expected.RewardId));
                    Assert.That(stage.Gems.Count, Is.EqualTo(expected.Gems.Count));
                    foreach (var gem in stage.Gems)
                        Assert.That(gem.GemType, Is.EqualTo(expected.GetGem(gem.GemId).GemType));
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(copy); }
        }

        [Test]
        public void TenConfiguredStages_ThousandSeedsEach_KeepContentsAndFitWithoutOverlap()
        {
            var config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(Root + "ScriptableObjects/GridSearchActivityConfig.asset");
            foreach (GridSearchEventConfig eventConfig in config.EventConfigs)
            foreach (GridSearchStageDefinition template in eventConfig.Stages)
            {
                string original = JsonUtility.ToJson(template);
                var distinct = new HashSet<string>();
                for (int seed = 0; seed < 1000; seed++)
                {
                    GridSearchStageLayout layout = GridSearchLayoutGenerator.Generate(config, template, seed);
                    // Round-trip the exact serialized placements used by the activity storage.
                    string json = JsonUtility.ToJson(layout);
                    distinct.Add(json);
                    GridSearchStageDefinition stage = JsonUtility.FromJson<GridSearchStageLayout>(json).Restore(config, template);
                    var occupied = new HashSet<int>();
                    var board = new GridSearchBoardModel(config, stage, 999);
                    Assert.That(stage.Gems.Count, Is.EqualTo(template.Gems.Count));
                    foreach (GridSearchGemPlacement gem in stage.Gems)
                    {
                        GridSearchGemPlacement expected = template.GetGem(gem.GemId);
                        Assert.That(gem.GemType, Is.EqualTo(expected.GemType));
                        Assert.That(gem.GridQuarterTurns, Is.InRange(0, 1));
                        Assert.That(gem.GatePosition, Is.EqualTo(expected.GatePosition));
                        Assert.That(gem.GateRotation, Is.EqualTo(expected.GateRotation));
                        Assert.That(gem.GateScale, Is.EqualTo(expected.GateScale));
                        Vector2Int size = config.GetGemVisual(gem.GemType).GridSize;
                        Assert.That(board.GetCellsForGem(gem.GemId).Count, Is.EqualTo(size.x * size.y));
                        foreach (int cell in board.GetCellsForGem(gem.GemId))
                        {
                            Assert.That(cell, Is.InRange(0, stage.CellCount * stage.CellCount - 1));
                            Assert.That(occupied.Add(cell), Is.True, "Overlapping gems");
                            board.Dig(cell);
                        }
                    }
                    Assert.That(board.IsStageComplete, Is.True);
                }
                Assert.That(distinct.Count, Is.GreaterThan(1), "Every seed produced the same board");
                Assert.That(JsonUtility.ToJson(template), Is.EqualTo(original), "Shared asset was mutated");
            }
        }

        [Test]
        public void InvalidSavedLayout_IsRejectedInsteadOfSilentlyReshufflingProgress()
        {
            var config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(Root + "ScriptableObjects/GridSearchActivityConfig.asset");
            var template = config.GetStage(1, 1);
            var layout = GridSearchLayoutGenerator.Generate(config, template, 123);
            layout.gems[1].origin = layout.gems[0].origin;
            Assert.Throws<InvalidOperationException>(() => layout.Restore(config, template));
            layout = GridSearchLayoutGenerator.Generate(config, template, 123);
            layout.gems[0].origin = new Vector2Int(-1, 0);
            Assert.Throws<InvalidOperationException>(() => layout.Restore(config, template));
        }

        [Test]
        public void FoodCatalog_AllTripletsAreBoundWithCenteredSpriteImports()
        {
            var config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(Root + "ScriptableObjects/GridSearchActivityConfig.asset");
            foreach (GridSearchGemVisualDefinition visual in config.GemVisualConfig.GemVisuals)
            {
                // Small portions and old-save footprints reuse complete compact food triplets.
                int artworkType = visual.GemType switch { 1 => 5, 2 => 20, 3 => 19, 7 => 21, 8 => 22, _ => visual.GemType };
                var art = config.GetGemVisual(artworkType);
                string prefix = Root + $"Textures/Food/food_{art.GridSize.x}x{art.GridSize.y}_{artworkType:D2}";
                Assert.That(AssetDatabase.GetAssetPath(visual.GemSprite), Is.EqualTo(prefix + ".png"));
                Assert.That(AssetDatabase.GetAssetPath(visual.HoleSprite), Is.EqualTo(prefix + "_hole.png"));
                Assert.That(AssetDatabase.GetAssetPath(visual.FrameSprite), Is.EqualTo(prefix + "_frame.png"));
                foreach (Sprite sprite in new[] { visual.GemSprite, visual.HoleSprite, visual.FrameSprite })
                {
                    var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sprite));
                    Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single));
                    Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(100));
                    Assert.That(importer.mipmapEnabled, Is.False);
                    Assert.That(sprite.pivot, Is.EqualTo(sprite.rect.size * 0.5f));
                }
            }
        }

        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void FoodViews_HolesFillHitFootprintsAndBodiesStayInside(int turns)
        {
            var config = AssetDatabase.LoadAssetAtPath<GridSearchActivityConfig>(Root + "ScriptableObjects/GridSearchActivityConfig.asset");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "UI/GridSearchMainUIPanel.prefab");
            var page = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var panel = page.GetComponent<GridSearchMainUIPanel>();
                panel.InitializeBoard(new GridSearchBoardOpenArgs(1, 1, 5));
                var grid = panel.CurrentGridArea.Find("GridPanel").GetComponent<GridLayoutGroup>();
                grid.cellSize = new Vector2(80f, 80f);
                const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
                foreach (var visual in config.GemVisualConfig.GemVisuals)
                {
                    var stage = JsonUtility.FromJson<GridSearchStageDefinition>(
                        "{\"m_Gems\":[{\"m_GemId\":1,\"m_GemType\":" + visual.GemType +
                        ",\"m_GridQuarterTurns\":" + turns + "}]}");
                    typeof(GridSearchMainUIPanel).GetMethod("BuildGemViews", fields).Invoke(panel, new object[] { stage });
                    var container = (RectTransform)panel.CurrentGridArea.Find("GemRoot/PuzzleGem_1");
                    var hole = container.Find("Hole").GetComponent<Image>();
                    var body = container.Find("Gem").GetComponent<Image>();
                    Assert.That(hole.preserveAspect, Is.False, $"Type {visual.GemType}");
                    var corners = new Vector3[4];
                    foreach (var image in new[] { hole, body })
                    {
                        image.rectTransform.GetWorldCorners(corners);
                        foreach (var corner in corners)
                        {
                            Vector3 local = container.InverseTransformPoint(corner);
                            Assert.That(local.x, Is.InRange(-0.001f, container.rect.width + 0.001f));
                            Assert.That(local.y, Is.InRange(-container.rect.height - 0.001f, 0.001f));
                            if (image == hole)
                            {
                                Assert.That(Mathf.Min(Mathf.Abs(local.x), Mathf.Abs(local.x - container.rect.width)), Is.LessThan(0.001f));
                                Assert.That(Mathf.Min(Mathf.Abs(local.y), Mathf.Abs(local.y + container.rect.height)), Is.LessThan(0.001f));
                            }
                        }
                    }
                    bool historicalStrip = Mathf.Min(visual.GridSize.x, visual.GridSize.y) == 1 && visual.GridSize != Vector2Int.one;
                    if (!historicalStrip)
                    {
                        Assert.That(body.preserveAspect, Is.False);
                        Assert.That(body.rectTransform.sizeDelta.x / body.sprite.rect.width,
                            Is.EqualTo(hole.rectTransform.sizeDelta.x / hole.sprite.rect.width).Within(0.0001f));
                        Assert.That(body.rectTransform.sizeDelta.y / body.sprite.rect.height,
                            Is.EqualTo(hole.rectTransform.sizeDelta.y / hole.sprite.rect.height).Within(0.0001f));
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(page); }
        }
    }
}
