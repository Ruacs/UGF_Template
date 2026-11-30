using System;
using System.Collections;
using System.Linq;
using Ads;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using YzAdComponent;

namespace Lokas.Editor.Tests
{
    public sealed class TestModeWindowPlayModeTests
    {
        [UnityTest]
        public IEnumerator InstalledActivityTabsUseTheExistingRuntimeEnableGate()
        {
            EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 45f;
            while ((GameEntry.TestMode == null || GameEntry.Activity?.InstalledCatalog == null) &&
                   Time.realtimeSinceStartup < deadline)
                yield return null;

            var owner = GameEntry.TestMode;
            Assert.That(owner, Is.Not.Null);
            Assert.That(GameEntry.Activity?.InstalledCatalog, Is.Not.Null);
            string[] activityOwners = GameEntry.Activity.InstalledCatalog.Modules.Select(module => module.ModuleId).ToArray();
            CollectionAssert.IsSubsetOf(activityOwners, owner.Modules.Modules.Select(module => module.OwnerId).ToArray(),
                "Each enabled activity must register its test page after initialization.");
            bool originalEnabled = owner.IsEnabled;
            bool originalVisible = owner.IsWindowVisible;
            try
            {
                owner.SetEnabled(false);
                owner.Show();
                Assert.That(owner.IsWindowVisible, Is.False, "Registering activity tabs must not bypass the runtime enable gate.");

                owner.SetEnabled(true);
                owner.Show();
                yield return null;
                yield return null;
                var window = owner.GetComponentInChildren<TestModeWindow>(true);
                string[] tabs = window.GetComponentsInChildren<TestModeTabButton>(true)
                    .Select(tab => tab.gameObject.name).ToArray();
                foreach (string id in activityOwners)
                    Assert.That(tabs, Does.Contain(owner.Modules.Modules.Single(module => module.OwnerId == id).PageName));
                owner.SetEnabled(false);
                Assert.That(owner.IsWindowVisible, Is.False);
            }
            finally
            {
                owner.SetEnabled(originalEnabled);
                if (originalVisible) owner.Show();
            }
        }

        private sealed class ProbeModule : ITestModeModule
        {
            public string OwnerId => "Tests";
            public string ModuleName => "WindowLifecycle";
            public string PageName => "WindowLifecycle";
            public int Order => int.MinValue;
            public int Builds;
            public void Build(TestModePage page, TestModeModuleContext context)
            {
                Builds++;
                page.AddItem<TestModeInfoItem>("Probe").SetLabel("Probe").SetValue("Ready");
            }
        }

        [UnityTest]
        public IEnumerator EntryVisibilityAndModuleRefreshSurviveReopenAndDisable()
        {
            EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 45f;
            while ((GameEntry.TestMode == null || GameEntry.TestMode.Modules.Modules.Count < 4) && Time.realtimeSinceStartup < deadline)
                yield return null;

            var owner = GameEntry.TestMode;
            Assert.That(owner, Is.Not.Null);
            var window = owner.GetComponentInChildren<TestModeWindow>(true);
            var entry = owner.transform.Find("Canvas/Btn_ToggleWindow").GetComponent<Button>();
            var group = entry.GetComponent<CanvasGroup>();
            var close = (Button)new SerializedObject(window).FindProperty("m_CloseButton").objectReferenceValue;
            Assert.That(owner.GetComponentsInChildren<TestModeWindow>(true).Length, Is.EqualTo(1));
            bool originalEnabled = owner.IsEnabled;
            bool originalEntry = owner.ShowFloatingButton;
            bool originalIcon = owner.HideFloatingButtonIcon;
            int originalModules = owner.Modules.Modules.Count;
            var probe = new ProbeModule();
            try
            {
                owner.SetEnabled(true);
                owner.Hide();
                owner.ShowFloatingButton = true;
                owner.HideFloatingButtonIcon = true;
                Assert.That(group.alpha, Is.Zero);
                Assert.That(group.interactable && group.blocksRaycasts && entry.gameObject.activeInHierarchy, Is.True);

                owner.RegisterModule(probe);
                yield return null;
                Assert.That(probe.Builds, Is.Zero, "Hidden windows must not build test pages.");
                entry.onClick.Invoke();
                yield return null;
                yield return null;
                Assert.That(owner.IsWindowVisible, Is.True);
                Assert.That(probe.Builds, Is.EqualTo(1));
                Assert.That(window.GetComponentsInChildren<TestModeTabButton>(true).Length, Is.EqualTo(originalModules + 1));

                close.onClick.Invoke();
                Assert.That(owner.IsWindowVisible, Is.False);
                owner.Modules.GetContext(probe).RequestRefresh();
                yield return null;
                Assert.That(probe.Builds, Is.EqualTo(1));
                entry.onClick.Invoke();
                yield return null;
                yield return null;
                Assert.That(probe.Builds, Is.EqualTo(2));

                owner.enabled = false;
                Assert.That(owner.IsWindowVisible || entry.gameObject.activeInHierarchy, Is.False);
                owner.enabled = true;
                entry.onClick.Invoke();
                Assert.That(owner.IsWindowVisible, Is.True, "Re-enabling must not duplicate toggle listeners.");
                owner.ShowFloatingButton = false;
                Assert.That(entry.gameObject.activeInHierarchy, Is.False);
                owner.Hide();
                owner.ToggleVisible();
                Assert.That(owner.IsWindowVisible, Is.True, "Hiding the entry must not disable window controls.");

                owner.SetEnabled(false);
                owner.Show();
                Assert.That(owner.IsWindowVisible || entry.gameObject.activeInHierarchy, Is.False);
                owner.SetEnabled(true);
                Assert.That(owner.IsWindowVisible, Is.False, "Enabling alone must not open the window.");
                owner.UnregisterModule(probe);
                Assert.That(owner.Modules.Modules.Count, Is.EqualTo(originalModules));
                Assert.That(owner.Modules.GetContext(probe), Is.Null);
            }
            finally
            {
                owner.UnregisterModule(probe);
                owner.Hide();
                owner.HideFloatingButtonIcon = originalIcon;
                owner.ShowFloatingButton = originalEntry;
                owner.SetEnabled(originalEnabled);
            }
        }

        [UnityTest]
        public IEnumerator AdsTabCanSimulateIapSuccessForTheCurrentTestSession()
        {
            EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            float deadline = Time.realtimeSinceStartup + 45f;
            while (GameEntry.TestMode == null && Time.realtimeSinceStartup < deadline)
                yield return null;

            var owner = GameEntry.TestMode;
            Assert.That(owner, Is.Not.Null);
            bool originalEnabled = owner.IsEnabled;
            bool originalVisible = owner.IsWindowVisible;
            try
            {
                owner.SetEnabled(true);
                owner.Show();

                var window = owner.GetComponentInChildren<TestModeWindow>(true);
                TestModeTabButton adsTab;
                deadline = Time.realtimeSinceStartup + 5f;
                while ((adsTab = window.GetComponentsInChildren<TestModeTabButton>(true)
                           .SingleOrDefault(tab => tab.name == "广告")) == null &&
                       Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(adsTab, Is.Not.Null, "Opening test mode must build the Ads tab.");
                adsTab.GetComponent<Button>().onClick.Invoke();
                var item = window.GetComponentsInChildren<TestModeToggleItem>(true)
                    .Single(toggle => toggle.name == "SimulateIapSuccess");
                var toggleControl = item.GetComponentInChildren<Toggle>();
                Assert.That(toggleControl.isOn, Is.False);
                AssertIapUsesSdkFallback();

                toggleControl.isOn = true;
                int successes = 0;
                string failure = null;
                PurchaseTestProduct(() => successes++, error => failure = error);
                Assert.That(successes, Is.Zero, "An IAP success must arrive after the caller enters its pending state.");
                deadline = Time.realtimeSinceStartup + 5f;
                while (successes == 0 && failure == null && Time.realtimeSinceStartup < deadline)
                    yield return null;
                Assert.That(successes, Is.EqualTo(1));
                Assert.That(failure, Is.Null);

                AdsManager.PurchaseProduct(" ", "Test IAP", () => successes++, error => failure = error);
                Assert.That(failure, Is.EqualTo("Product id is empty."));
                toggleControl.isOn = false;
                AssertIapUsesSdkFallback();

                toggleControl.isOn = true;
                owner.SetEnabled(false);
                owner.SetEnabled(true);
                AssertIapUsesSdkFallback();
            }
            finally
            {
                owner.SetEnabled(false);
                owner.SetEnabled(originalEnabled);
                if (originalVisible) owner.Show();
            }
        }

        private static void AssertIapUsesSdkFallback()
        {
            bool succeeded = false;
            string failure = null;
            PurchaseTestProduct(() => succeeded = true, error => failure = error);
            Assert.That(succeeded, Is.False);
            Assert.That(failure, Is.EqualTo("Product Not Found!"));
        }

        private static void PurchaseTestProduct(Action onSuccess, Action<string> onFailure)
        {
            bool originalOpenAd = YzUtils.openAd;
            var originalTool = YzUtils.yzTool;
            try
            {
                // Exercise the SDK's failure branch without sending a real payment request.
                YzUtils.openAd = true;
                YzUtils.yzTool = null;
                AdsManager.PurchaseProduct("test-iap", "Test IAP", onSuccess, onFailure);
            }
            finally
            {
                YzUtils.openAd = originalOpenAd;
                YzUtils.yzTool = originalTool;
            }
        }

        [UnityTest]
        public IEnumerator LauncherLoadsActivitiesShopAndCompletesRewardFlight()
        {
            EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();

            // Allocate the coroutine’s captured state after the Play Mode domain reload.
            yield return VerifyLauncherRuntime();
        }

        private static IEnumerator VerifyLauncherRuntime()
        {
            yield return WaitFor(() => GameEntry.UI?.GetMainPanel() != null, "main menu");
            var configured = AssetDatabase.LoadAssetAtPath<ActivityModuleCatalogConfig>(AssetUtility.GetScriptableObjectAsset(GameEntry.Activity.CatalogAssetName));
            Assert.That(configured, Is.Not.Null);
            CollectionAssert.AreEquivalent(configured.Modules.Select(module => module.ModuleId),
                GameEntry.Activity.InstalledCatalog.Modules.Select(module => module.ModuleId));
            Assert.That(GameEntry.Shop.Catalog, Is.Not.Null);
            var primary = GameEntry.SubGames.Get(GameEntry.GameManager.PrimaryGameMode);
            bool shopUnlocked = primary != null && primary.DisplayLevel >= AdsServerConfig.Common.ShopUnlockLevel;
            bool shopAvailable = shopUnlocked && GameEntry.Shop.EnableShop;
            Assert.That(GameEntry.Shop.IsAvailable, Is.EqualTo(shopAvailable));
            if (shopAvailable)
                Assert.That(GameEntry.Shop.GetVisibleItems().Any(item => item.priceType == ShopPriceType.Free), Is.True);
            else
                Assert.That(GameEntry.Shop.GetVisibleItems(), Is.Empty);

            Assert.That(GameEntry.CustomConfig.RewardCatalog.TryGetDefinition("common", "currency.money", out var coins), Is.True);
            Assert.That(coins.sprite, Is.Not.Null);
            Assert.That(GameEntry.FlyItem, Is.Not.Null);

            var main = GameEntry.UI.GetMainPanel();
            var gold = main.GetComponentInChildren<GoldCurrency>();
            Assert.That(gold, Is.Not.Null);
            var shopButton = gold.GetComponentsInChildren<Button>().Single(button =>
                Enumerable.Range(0, button.onClick.GetPersistentEventCount()).Any(index =>
                    button.onClick.GetPersistentMethodName(index) == nameof(GoldCurrency.OnClickAdd)));
            shopButton.onClick.Invoke();
            if (shopAvailable)
            {
                yield return WaitFor(() => GameEntry.UI.GetUIForm(UIFormId.ShopUIPanel) is ShopUIPanel shop &&
                    shop.Visible, "shop");
                ((ShopUIPanel)GameEntry.UI.GetUIForm(UIFormId.ShopUIPanel)).Close(false);
            }
            Assert.That(GameEntry.UI.HasUIForm(UIFormId.ShopUIPanel), Is.False);

            Vector2 center = new Vector2(Screen.width, Screen.height) * .5f;
            var flight = RewardFlightUIPanel.PlayAsync(new UnityGameFramework.Runtime.FlyItemUIData
            {
                sprite = coins.sprite,
                startPos = center,
                endPos = center + Vector2.up * 40
            }).GetAwaiter();
            yield return WaitFor(() => flight.IsCompleted, "reward flight");
            Assert.That(flight.GetResult(), Is.True);
            yield return WaitFor(() => GameEntry.UI.GetUIForm(UIFormId.RewardFlightUIPanel) == null, "flight layer to close");
        }

        private static IEnumerator WaitFor(Func<bool> condition, string target)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!condition())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Timed out waiting for " + target);
                yield return null;
            }
        }

        [UnityTearDown]
        public IEnumerator ExitRuntime()
        {
            if (!Application.isPlaying) yield break;
            UnityGameFramework.Runtime.GameEntry.Shutdown(UnityGameFramework.Runtime.ShutdownType.None);
            yield return null;
            yield return null;
            DG.Tweening.DOTween.Clear(true);
            yield return null;
            yield return new ExitPlayMode();
        }
    }
}
