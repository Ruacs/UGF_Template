using System;
using System.Collections;
using System.Linq;
using System.IO;
using GameFramework.Event;
using UnityGameFramework.Runtime;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas.Activities.Race.UI;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Lokas.Activities.Race.Editor.Tests
{
    public sealed class RaceResultPageTests
    {
        private const string Ui = "Assets/GameMain/Activities/Race/UI/";
        private const string Result = Ui + "RaceResultUIPanel.prefab";
        private const string Config = "Assets/GameMain/Activities/Race/ScriptableObjects/Config/RaceDefault.asset";
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        [Test]
        public void ResultIsAnIndependentRegisteredModalAndMainHasNoEmbeddedResult()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Result);
            Assert.That(prefab, Is.Not.Null);
            Assert.That(prefab.GetComponents<UGuiForm>().Length, Is.EqualTo(1));
            var panel = prefab.GetComponent<RaceResultUIPanel>();
            Assert.That(panel, Is.Not.Null);
            var data = new SerializedObject(panel);
            foreach (string field in new[] { "m_RankText", "m_NextButton" })
            {
                var component = data.FindProperty(field).objectReferenceValue as Component;
                Assert.That(component, Is.Not.Null, field);
                Assert.That(component.transform.IsChildOf(prefab.transform), Is.True);
            }
            Assert.That(data.FindProperty("m_RankContent").objectReferenceValue, Is.Not.Null);
            Assert.That(data.FindProperty("m_RewardIcon"), Is.Null);
            Assert.That(data.FindProperty("m_RewardText"), Is.Null);
            RectTransform root = prefab.GetComponent<RectTransform>();
            Assert.That(root.anchorMin, Is.EqualTo(Vector2.zero));
            Assert.That(root.anchorMax, Is.EqualTo(Vector2.one));
            Assert.That(root.sizeDelta, Is.EqualTo(Vector2.zero));
            Assert.That(root.anchoredPosition, Is.EqualTo(Vector2.zero));
            Assert.That(prefab.GetComponent<Image>().raycastTarget, Is.True);
            Assert.That(prefab.GetComponent<CanvasGroup>().blocksRaycasts, Is.True);
            Assert.That(prefab.GetComponent<Canvas>(), Is.Null);
            Assert.That(prefab.GetComponent<GraphicRaycaster>(), Is.Null);
            var definition = AssetDatabase.LoadAssetAtPath<RaceActivityDefinition>(
                "Assets/GameMain/Activities/Race/ScriptableObjects/Registry/RaceActivityDefinition.asset");
            var page = definition.Pages.Single(p => p.PageKey == RacePageKeys.Result);
            Assert.That(page.UIFormId, Is.EqualTo(323));
            Assert.That(page.PrefabAssetPath, Is.EqualTo(Result));
            Assert.That((int)Enum.Parse(typeof(UIFormId), "RaceResultUIPanel"), Is.EqualTo(323));
            Assert.That(System.IO.File.ReadAllLines("Assets/GameMain/DataTables/UIForm.txt"),
                Has.Some.EqualTo("\t323\tRace结算页面\tRaceResultUIPanel\tDialog\tFALSE\tFALSE"));
            foreach (string path in new[] { Ui + "RaceMainUIPanel_Base.prefab", Ui + "RaceMainUIPanel.prefab" })
            {
                var main = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.That(main.GetComponentsInChildren<Transform>(true).Any(t => t.name == "RaceResultPanel"), Is.False, path);
                var bindings = new SerializedObject(main.GetComponent<RaceMainUIPanel>());
                Assert.That(bindings.FindProperty("m_ClaimButton"), Is.Null);
                Assert.That(bindings.FindProperty("m_ResultPanel"), Is.Null);
            }
        }

        [Test]
        public void ResultShowsRankBeforeNextAndDoesNotGrantOrShowRewardsEarly()
        {
            var context = new Context(new TestUI());
            var module = new RaceActivityModule(AssetDatabase.LoadAssetAtPath<RaceActivityConfig>(Config), new[] { "Game" });
            GameObject instance = null;
            try
            {
                module.InitializeAsync(context, default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                context.AdvancePastDeadline();
                RaceSnapshot snapshot = module.GetSnapshot();
                Assert.That(snapshot.IsFinished, Is.True);
                Assert.That(snapshot.PlayerRank, Is.EqualTo(5));
                instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Result));
                var panel = instance.GetComponent<RaceResultUIPanel>();
                typeof(RaceResultUIPanel).GetField("m_Module", PrivateInstance).SetValue(panel, module);
                Refresh(panel);
                var data = new SerializedObject(panel);
                Assert.That(((TMP_Text)data.FindProperty("m_RankText").objectReferenceValue).text, Is.EqualTo("5th"));
                Assert.That(context.GrantCount, Is.Zero);
                Assert.That(((GameObject)data.FindProperty("m_RankContent").objectReferenceValue).activeSelf, Is.True);
                var claim = (Button)data.FindProperty("m_NextButton").objectReferenceValue;
                Assert.That(claim.interactable, Is.True);
                Assert.That(module.ClaimRewardAsync().GetAwaiter().GetResult().Status, Is.EqualTo(ActivityRewardStatus.Unsupported));
                module.AcknowledgeResultAsync().GetAwaiter().GetResult();
                Refresh(panel);
                Assert.That(claim.interactable, Is.False);
                Assert.That(context.GrantCount, Is.Zero);
            }
            finally
            {
                if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        public static string RunChecks()
        {
            var tests = new RaceResultPageTests();
            tests.ResultIsAnIndependentRegisteredModalAndMainHasNoEmbeddedResult();
            tests.ResultShowsRankBeforeNextAndDoesNotGrantOrShowRewardsEarly();
            RaceActivityTests.RunRuleChecks();
            RaceLayoutVariantTests.RunChecks();
            return "Passed: independent result, rank-first reward flow, finished entry routes through the track, idempotent grant, track variants and rank display.";
        }

        private static string Text(RaceResultUIPanel panel, string name) => ((TMP_Text)new SerializedObject(panel).FindProperty(name).objectReferenceValue).text;
        private static Button Button(RaceResultUIPanel panel, string name) => (Button)new SerializedObject(panel).FindProperty(name).objectReferenceValue;
        private static void Refresh(RaceResultUIPanel panel) => typeof(RaceResultUIPanel).GetMethod("Refresh", PrivateInstance).Invoke(panel, null);
        private sealed class TestUI : IActivityUI
        {
            public UniTask<ActivityUiOpenResult> OpenAsync(ActivityPageRequest request, CancellationToken cancellationToken = default) =>
                UniTask.FromResult(new ActivityUiOpenResult(ActivityUiOpenStatus.Opened, new ActivityPageHandle("race", 1, 1)));
            public UniTask CloseAsync(ActivityPageHandle handle) => UniTask.CompletedTask;
            public UniTask CloseAllAsync() => UniTask.CompletedTask;
        }

        private sealed class Context : IActivityContext
        {
            private static object Fake(string name) => Activator.CreateInstance(typeof(RaceActivityTests).GetNestedType(name, BindingFlags.NonPublic), true);
            public string ModuleId => "race";
            public string ProfileId => "race-result-test";
            public long Generation => 999995;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; } = (IActivityClock)Fake("Clock");
            public IActivityStorage Storage { get; } = (IActivityStorage)Fake("Storage");
            public IActivityGameFacts GameFacts { get; } = (IActivityGameFacts)Fake("Facts");
            public IActivityRewardGateway Rewards { get; } = (IActivityRewardGateway)Fake("Rewards");
            public IActivityUI UI { get; }
            public int GrantCount => (int)Rewards.GetType().GetProperty("Grants").GetValue(Rewards);
            public void AdvancePastDeadline() => Clock.GetType().GetProperty("UtcNow").SetValue(Clock, Clock.UtcNow.AddHours(1));
            public Context(IActivityUI ui) { UI = ui; }
        }
    }
}
