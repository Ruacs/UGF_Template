using System;
using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Lokas.Editor.Tests
{
    public sealed class ShopAssetLoadingTests
    {
        [UnityTest]
        public IEnumerator LauncherLoadsTheCatalogAndRegisteredShopForms()
        {
            EditorSceneManager.OpenScene("Assets/GameMain/Scenes/GameLauncher.unity");
            yield return new EnterPlayMode();
            yield return VerifyShopAssets();
        }

        private static IEnumerator VerifyShopAssets()
        {
            yield return WaitFor(() => GameEntry.UI?.GetMainPanel() != null, "main menu");
            var startupOverlay = GameEntry.BuiltinView.GetComponentInChildren<LoadingViews>(true);
            Assert.That(startupOverlay, Is.Not.Null);
            yield return WaitFor(() => !startupOverlay.gameObject.activeInHierarchy, "startup transition to finish");

            var shop = GameEntry.Shop;
            Assert.That(shop.Catalog, Is.Not.Null);
            string catalogPath = AssetUtility.GetScriptableObjectAsset(shop.CatalogAssetName);
            Assert.That(AssetDatabase.LoadAssetAtPath<ShopCatalogSO>(catalogPath), Is.SameAs(shop.Catalog));

            foreach (UIFormId id in new[] { UIFormId.ShopUIPanel, UIFormId.BeginnerPackUIPanel,
                         UIFormId.NoAdsPackUIPanel, UIFormId.WelcomePackUIPanel })
            {
                var row = GameEntry.DataTable.GetDataTable<DRUIForm>().GetDataRow((int)id);
                Assert.That(row.Module, Is.EqualTo("Shop"), id.ToString());
                string prefabPath = $"Assets/GameMain/Modules/Shop/UI/Panels/{row.AssetName}.prefab";
                Assert.That(AssetUtility.GetUIFormAsset(row.AssetName), Is.EqualTo(prefabPath));
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Assert.That(prefab, Is.Not.Null, prefabPath);
                Type logicType = id == UIFormId.ShopUIPanel ? typeof(ShopUIPanel) : typeof(GiftPackUIPanel);
                Assert.That(prefab.GetComponent(logicType), Is.Not.Null, prefabPath);
                if (id == UIFormId.ShopUIPanel && !shop.EnableShop)
                {
                    TestContext.WriteLine("Shop is disabled. Verified the main shop prefab without opening it.");
                    continue;
                }

                Assert.That(GameEntry.UI.OpenUIForm(id), Is.Not.Null, id.ToString());
                yield return WaitFor(() => GameEntry.UI.GetUIForm(id)?.Visible == true, id.ToString());
                var form = GameEntry.UI.GetUIForm(id);
                Assert.That(form.UIForm.UIFormAssetName, Is.EqualTo(prefabPath));
                TestContext.WriteLine("Opened " + prefabPath);
                form.Close(false);
                yield return WaitFor(() => GameEntry.UI.GetUIForm(id) == null, "close " + id);
            }
        }

        private static IEnumerator WaitFor(Func<bool> condition, string target)
        {
            float deadline = Time.realtimeSinceStartup + 20f;
            while (!condition())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), target);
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
