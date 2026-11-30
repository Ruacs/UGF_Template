using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using GameFramework.Setting;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;

namespace Lokas.Editor.Tests
{
    public sealed class TimedRewardTests
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const string Root = "Assets/GameMain/ScriptableObjects/Reward/";
        private static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Private).SetValue(obj, value);

        [Test]
        public void DurationOnlyDefinitionRejectsQuantityAndDisplaysMinutesWithoutInfinity()
        {
            var definition = AssetDatabase.LoadAssetAtPath<RewardDefinitionSO>(Root + "Definitions/Common_TrophyDouble.asset");
            Assert.That(definition.Kind, Is.EqualTo(RewardResourceKind.TimedEffect));
            Assert.Throws<InvalidOperationException>(() => new RewardEntry(definition, RewardGrantMode.AddQuantity, 1).Validate());
            Assert.Throws<InvalidOperationException>(() => new RewardEntry(definition, RewardGrantMode.UnlimitedUse, 600).Validate());
            var entry = new RewardEntry(definition, RewardGrantMode.ExtendDuration, 600);
            entry.Validate();
            Assert.That(entry.Unit, Is.EqualTo("second"));
            Assert.That(RewardPresentation.FormatValue(entry), Is.EqualTo("10m"));
            var shopReward = new ShopRewardData { definition = definition, grantMode = RewardGrantMode.ExtendDuration, count = 600 };
            shopReward.ToEntry().Validate();
            Assert.That(shopReward.ToEntry().ResourceKey, Is.EqualTo(TimedRewardSaveData.TrophyDoubleKey));
            Assert.That(RewardPresentation.FormatValue(shopReward.ToEntry()), Is.EqualTo("10m"));
        }

        [Test]
        public void PassBundlesUseCanonicalDefinitionsAndKeepUnlimitedLifeMinutes()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalogSO>(Root + "RewardCatalog.asset");
            catalog.ValidateDefinitions();
            Assert.That(catalog.Definitions.Select(x => x.id).Distinct().Count(), Is.EqualTo(catalog.Definitions.Count));
            int entries = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:RewardDataSO", new[] { "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Rewards" }))
            {
                var bundle = AssetDatabase.LoadAssetAtPath<RewardDataSO>(AssetDatabase.GUIDToAssetPath(guid));
                bundle.ValidateEntries();
                foreach (var entry in bundle.Entries) { Assert.IsTrue(catalog.Contains(entry.Definition), bundle.name); entries++; }
            }
            Assert.That(entries, Is.GreaterThanOrEqualTo(68));
            var timed = AssetDatabase.LoadAssetAtPath<RewardDataSO>("Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Rewards/SeasonPassDefault/Tier_05_Premium.asset").Entries[2];
            Assert.That(timed.ResourceKey, Is.EqualTo(TimedRewardSaveData.UnlimitedLifeKey));
            Assert.That(timed.Amount, Is.EqualTo(1800));
            Assert.That(timed.RequestAmount, Is.EqualTo(30));
            Assert.That(timed.Unit, Is.EqualTo("minute"));
        }

        [Test]
        public void AllActivityBundlesUseGameDefinitionsAndResolvableGrantModes()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<RewardCatalogSO>(Root + "RewardCatalog.asset");
            catalog.ValidateDefinitions();
            const string miningRoot = "Assets/GameMain/Activities/GridSearch/";
            var pickaxe = AssetDatabase.LoadAssetAtPath<RewardDefinitionSO>(
                miningRoot + "ScriptableObjects/Rewards/Definitions/grid_search_pickaxe.asset");
            int bundleCount = 0, pickaxeCount = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:RewardDataSO", new[] { "Assets/GameMain/Activities" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var bundle = AssetDatabase.LoadAssetAtPath<RewardDataSO>(path);
                bundle.ValidateEntries();
                bundleCount++;
                foreach (var entry in bundle.Entries)
                {
                    Assert.That(entry.DisplayIcon, Is.Not.Null, path);
                    if (entry.Definition == pickaxe)
                    {
                        Assert.That(path.StartsWith(miningRoot, StringComparison.Ordinal), Is.True, path);
                        Assert.That(entry.ResourceKey, Is.EqualTo("grid_search.pickaxe"));
                        Assert.That(entry.Definition.Scope, Is.EqualTo("GridSearch"));
                        Assert.That(entry.GrantMode, Is.EqualTo(RewardGrantMode.AddQuantity));
                        pickaxeCount++;
                        continue;
                    }
                    Assert.That(catalog.Contains(entry.Definition), Is.True, path);
                    Assert.That(AssetDatabase.GetAssetPath(entry.Definition), Does.StartWith(Root + "Definitions/"), path);
                    Assert.That(RewardQuantityUtility.TryResolve(entry, 1, out _, out string reason), Is.True, path + ": " + reason);
                }
            }
            Assert.That(bundleCount, Is.GreaterThan(50));
            Assert.That(pickaxeCount, Is.GreaterThan(0));
        }

        [Test]
        public void SameGrantIdDoesNotRegrantActivityRewards()
        {
            var backend = new Backend();
            var storage = new ActivityStorage(backend, "profile", "pass");
            var gateway = new GameFrameworkActivityRewardGateway(storage, new LogActivityRewardReceiver());
            var legacy = new ActivityRewardRequest("old", "pass", "profile", new[] { new ActivityRewardItem("prop.drill", "count", 1) });
            Assert.That(gateway.GrantAsync(legacy).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Granted));
            var canonical = new ActivityRewardRequest("old", "pass", "profile", new[] { new ActivityRewardItem("prop.drill", "count", 1) });
            Assert.That(gateway.GrantAsync(canonical).GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.AlreadyGranted));
        }

        private sealed class Backend : IActivityStorageBackend
        {
            private readonly Dictionary<string, string> m_Values = new();
            private int m_Writes;
            public int FailWrite;
            public string Read(string key) => m_Values.TryGetValue(key, out var value) ? value : null;
            public void Write(string key, string value)
            {
                if (++m_Writes == FailWrite) throw new IOException("Simulated receipt write interruption.");
                m_Values[key] = value;
            }
            public bool Flush() => true;
        }

    }
}
