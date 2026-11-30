using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using Cysharp.Threading.Tasks;
using Lokas.Activities.Race.UI;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Lokas.Activities.Race.Editor.Tests
{
    public sealed class RaceLayoutVariantTests
    {
        private const string Root = "Assets/GameMain/Activities/Race/UI/";
        private const string Horizontal = Root + "RaceMainUIPanel.prefab";
        private const string Vertical = Root + "RaceMainUIPanel_Vertical.prefab";
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void BothLayoutsInheritTheSameBaseAndKeepBindings()
        {
            Assert.That(AssetDatabase.AssetPathToGUID(Horizontal), Is.EqualTo("ba64d4d15a9234242b310f96e0a6690d"));
            foreach (string path in new[] { Vertical, Horizontal })
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                Assert.That(PrefabUtility.GetPrefabAssetType(prefab), Is.EqualTo(PrefabAssetType.Variant));
                Assert.That(AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(prefab)),
                    Is.EqualTo(Root + "RaceMainUIPanel_Base.prefab"));
                Assert.That(prefab.GetComponents<UGuiForm>().Length, Is.EqualTo(1));
                var data = new SerializedObject(prefab.GetComponent<RaceMainUIPanel>());
                Assert.That(data.FindProperty("m_Lanes").arraySize, Is.EqualTo(5));
                foreach (string field in new[] { "m_Countdown", "m_CloseButton", "m_DetailsButton" })
                    Assert.That(data.FindProperty(field).objectReferenceValue, Is.Not.Null, path + ": " + field);
                Assert.That(prefab.GetComponentsInChildren<Transform>(true), Has.None.Property("name").EqualTo("RaceResultPanel"));
                RectTransform rect = prefab.GetComponent<RectTransform>();
                Assert.That(rect.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(rect.anchorMax, Is.EqualTo(Vector2.one));
                Assert.That(rect.sizeDelta, Is.EqualTo(Vector2.zero));
                Assert.That(rect.anchoredPosition, Is.EqualTo(Vector2.zero));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ProgressMovesOnlyOnTheConfiguredAxisAndNeverStretchesTheRacer(bool horizontal)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(horizontal ? Horizontal : Vertical);
            GameObject instance = UnityEngine.Object.Instantiate(prefab);
            try
            {
                RectTransform rootRect = instance.GetComponent<RectTransform>();
                rootRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, 1080);
                rootRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 2400);
                rootRect.ForceUpdateRectTransforms();
                LayoutRebuilder.ForceRebuildLayoutImmediate(rootRect);
                foreach (RaceLaneView lane in instance.GetComponentsInChildren<RaceLaneView>(true))
                {
                    var data = new SerializedObject(lane);
                    var racer = (RectTransform)data.FindProperty("m_CarTransform").objectReferenceValue;
                    var rank = (RectTransform)data.FindProperty("m_RankTransform").objectReferenceValue;
                    lane.Bind(Racer(0));
                    Vector2 start = racer.anchoredPosition;
                    Vector2 size = racer.rect.size;
                    Vector3 rankPosition = rank.position;
                    lane.Bind(Racer(0.5f));
                    Vector2 middle = racer.anchoredPosition;
                    lane.Bind(Racer(1));
                    Vector2 end = racer.anchoredPosition;
                    Assert.That(racer.rect.size, Is.EqualTo(size));
                    if (horizontal)
                    {
                        Assert.That(middle.x, Is.GreaterThan(start.x));
                        Assert.That(end.x, Is.GreaterThan(middle.x));
                        Assert.That(end.y, Is.EqualTo(start.y));
                        Assert.That(rank.position, Is.EqualTo(rankPosition));
                    }
                    else
                    {
                        Assert.That(middle.y, Is.GreaterThan(start.y));
                        Assert.That(end.y, Is.GreaterThan(middle.y));
                        Assert.That(end.x, Is.EqualTo(start.x));
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyHorizontalFinishHidesRanksOutsideTheTopThree(bool horizontal)
        {
            var instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(horizontal ? Horizontal : Vertical));
            try
            {
                foreach (var lane in instance.GetComponentsInChildren<RaceLaneView>(true))
                {
                    var data = new SerializedObject(lane);
                    var text = (TMPro.TMP_Text)data.FindProperty("m_Rank").objectReferenceValue;
                    var badge = (Image)data.FindProperty("m_RankBadge").objectReferenceValue;
                    foreach (int rank in new[] { 1, 2, 3, 4, 5, 1 })
                    {
                        lane.Bind(Racer(.5f, rank));
                        bool visible = text.gameObject.activeSelf || (badge != null && badge.enabled);
                        Assert.That(visible, Is.EqualTo(!horizontal || rank <= 3), $"{lane.name}: rank {rank}");
                        lane.Bind(Racer(.5f, rank), false);
                        Assert.That(text.gameObject.activeSelf, Is.False);
                        if (badge != null) Assert.That(badge.enabled, Is.False);
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        public static string RunChecks()
        {
            var tests = new RaceLayoutVariantTests();
            tests.BothLayoutsInheritTheSameBaseAndKeepBindings();
            tests.ProgressMovesOnlyOnTheConfiguredAxisAndNeverStretchesTheRacer(false);
            tests.ProgressMovesOnlyOnTheConfiguredAxisAndNeverStretchesTheRacer(true);
            tests.OnlyHorizontalFinishHidesRanksOutsideTheTopThree(false);
            tests.OnlyHorizontalFinishHidesRanksOutsideTheTopThree(true);
            return "Passed: sibling variants, bindings, movement, horizontal top-three ranks only (including rank changes), unchanged vertical ranks.";
        }

        private static RaceRacerSnapshot Racer(float progress, int rank = 1)
        {
            var racer = (RaceRacerSnapshot)Activator.CreateInstance(typeof(RaceRacerSnapshot), PrivateInstance, null,
                new object[] { "npc-1", "Racer", false, (int)(progress * 10), 10, progress, progress }, null);
            typeof(RaceRacerSnapshot).GetProperty("Rank").SetValue(racer, rank);
            return racer;
        }

        [UnityTest]
        public IEnumerator BothRaceLayoutsOpenCloseAndReopen()
        {
            EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            yield return RunRuntimeChecks();
        }

        [UnityTearDown]
        public IEnumerator StopLauncher()
        {
            if (!Application.isPlaying) yield break;
            UnityGameFramework.Runtime.GameEntry.Shutdown(UnityGameFramework.Runtime.ShutdownType.None);
            yield return null;
            yield return null;
            DG.Tweening.DOTween.Clear(true);
            yield return null;
            yield return new ExitPlayMode();
        }

        public static IEnumerator RunRuntimeChecks()
        {
            yield return Until(() => GameEntry.UI != null && GameEntry.Activities != null &&
                GameEntry.UI.GetUIForm(UIFormId.MainUIPanel) != null && ActivityPageRegistry.TryGetPage("race", "main", out _));
            new RaceLayoutVariantTests().OnlyHorizontalFinishHidesRanksOutsideTheTopThree(true);
            var scope = new ActivityScope("race-layout-test", "race", 999997, new[] { "Game" });
            var ui = new GameFrameworkActivityUI(scope);
            var module = new RaceActivityModule(AssetDatabase.LoadAssetAtPath<RaceActivityConfig>(
                "Assets/GameMain/Activities/Race/ScriptableObjects/Config/RaceDefault.asset"), new[] { "Game" });
            var serialIds = new List<int>();
            try
            {
                module.InitializeAsync(new Context(ui), default).GetAwaiter().GetResult();
                module.StartRaceAsync().GetAwaiter().GetResult();
                module.OpenMainAsync().GetAwaiter().GetResult();
                yield return Until(() => UIExtension.GetUIForm(GameEntry.UI, 321) != null);
                var registeredMain = UIExtension.GetUIForm(GameEntry.UI, 321);
                Assert.That(registeredMain.UIForm.UIFormAssetName, Is.EqualTo(Horizontal));
                int verticalSerial = GameEntry.UI.OpenUIForm(Vertical, "Default", 0, false,
                    new ActivityPageUserData(scope, new ActivityPageRequest("main", arguments: module)));
                serialIds.Add(verticalSerial);
                yield return Until(() => GameEntry.UI.GetUIForm(verticalSerial)?.Logic is RaceMainUIPanel);
                var vertical = (RaceMainUIPanel)GameEntry.UI.GetUIForm(verticalSerial).Logic;
                Assert.That(vertical.GetComponentsInChildren<RaceLaneView>().Length, Is.EqualTo(5));
                vertical.Close(false);
                registeredMain.Close(false);
                yield return new WaitForSecondsRealtime(0.15f);
                for (int run = 0; run < 2; run++)
                {
                    int serialId = GameEntry.UI.OpenUIForm(Horizontal, "Default", 0, false,
                        new ActivityPageUserData(scope, new ActivityPageRequest("main", arguments: module)));
                    serialIds.Add(serialId);
                    yield return Until(() => GameEntry.UI.GetUIForm(serialId) != null);
                    var panel = (RaceMainUIPanel)GameEntry.UI.GetUIForm(serialId).Logic;
                    yield return new WaitForSecondsRealtime(1.1f);
                    var lanes = panel.GetComponentsInChildren<RaceLaneView>();
                    Assert.That(lanes.Length, Is.EqualTo(5));
                    Assert.That(new SerializedObject(panel).FindProperty("m_PlayerLaneIndex").intValue, Is.Zero);
                    Assert.That(panel.transform.Find("SafeArea/Cars/RaceCars/Infos/Names/PlayerName")
                        .GetComponent<TMPro.TMP_Text>().text, Is.EqualTo(GameEntry.SaveData.PlayerName));
                    AssertAvatarFrames(lanes);
                    if (run == 0)
                    {
                        ((Button)new SerializedObject(panel).FindProperty("m_DetailsButton").objectReferenceValue).onClick.Invoke();
                        yield return Until(() => UIExtension.GetUIForm(GameEntry.UI, 322) != null);
                        UIExtension.GetUIForm(GameEntry.UI, 322).Close(false);
                    }
                    ((Button)new SerializedObject(panel).FindProperty("m_CloseButton").objectReferenceValue).onClick.Invoke();
                    yield return Until(() => GameEntry.UI.GetUIForm(serialId) == null);
                    yield return new WaitForSecondsRealtime(0.15f);
                }
            }
            finally
            {
                foreach (int serialId in serialIds)
                    if (GameEntry.UI.HasUIForm(serialId) || GameEntry.UI.IsLoadingUIForm(serialId)) GameEntry.UI.CloseUIForm(serialId);
                ui.CloseAllAsync().GetAwaiter().GetResult();
                module.ShutdownAsync().GetAwaiter().GetResult();
            }
        }

        private static IEnumerator Until(Func<bool> ready)
        {
            float deadline = Time.realtimeSinceStartup + 90;
            while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline)); yield return null; }
        }

        private static void AssertAvatarFrames(RaceLaneView[] lanes)
        {
            var database = GameEntry.CustomConfig.AvatarConfig;
            Assert.That(database, Is.Not.Null);
            var frames = database.GetAllFrames();
            Assert.That(frames.Count, Is.GreaterThan(0));
            foreach (var lane in lanes)
            {
                var data = new SerializedObject(lane);
                int index = data.FindProperty("m_LaneIndex").intValue;
                var avatar = (UI_AvatarBox)data.FindProperty("m_Avatar").objectReferenceValue;
                var image = (Image)new SerializedObject(avatar).FindProperty("m_AvatarFrameImg").objectReferenceValue;
                Sprite expected;
                if (index == 0)
                {
                    Assert.That(database.TryGetFrame(GameEntry.SaveData.AvatarFrameId, out var playerFrame), Is.True);
                    expected = playerFrame.sprite;
                }
                else expected = frames[index % frames.Count].sprite;
                Assert.That(expected, Is.Not.Null, lane.name);
                Assert.That(image.sprite, Is.SameAs(expected), lane.name);
                Assert.That(image.gameObject.activeSelf, Is.True, lane.name);
            }
        }

        private sealed class Context : IActivityContext
        {
            private static object Fake(string name) => Activator.CreateInstance(typeof(RaceActivityTests).GetNestedType(name, BindingFlags.NonPublic), true);
            public string ModuleId => "race";
            public string ProfileId => "race-layout-test";
            public long Generation => 999997;
            public CancellationToken LifetimeToken => default;
            public IActivityClock Clock { get; } = (IActivityClock)Fake("Clock");
            public IActivityStorage Storage { get; } = (IActivityStorage)Fake("Storage");
            public IActivityGameFacts GameFacts { get; } = (IActivityGameFacts)Fake("Facts");
            public IActivityRewardGateway Rewards { get; } = (IActivityRewardGateway)Fake("Rewards");
            public IActivityUI UI { get; }
            public Context(IActivityUI ui) { UI = ui; }
        }
    }
}
