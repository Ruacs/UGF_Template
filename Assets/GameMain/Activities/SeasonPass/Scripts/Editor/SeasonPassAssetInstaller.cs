using System;
using System.Collections.Generic;
using System.Linq;
using Lokas.Editor;
using Lokas.Activities.SeasonPass.UI;
using UnityEditor;
using UnityEngine;

namespace Lokas.Activities.SeasonPass.Editor
{
    /// <summary>可重复执行的安装器：创建活动配置和注册信息，不创建或修改设计师维护的 Prefab。</summary>
    public static class SeasonPassAssetInstaller
    {
        private const string ConfigPath = "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Config/SeasonPassDefault.asset";
        private const string DefinitionPath = "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Registry/SeasonPassActivityDefinition.asset";
        private const string CatalogPath = "Assets/GameMain/ScriptableObjects/ActivitySystem/ActivityModuleCatalog.asset";
        private const string UiPath = "Assets/GameMain/Activities/SeasonPass/UI";

        [MenuItem("Tools/Activity/Season Pass/Install Config And Validate UI")]
        public static void InstallOrUpdate()
        {
            SeasonPassActivityConfig config = AssetDatabase.LoadAssetAtPath<SeasonPassActivityConfig>(ConfigPath);
            if (config == null)
            {
                var tiers = CreateDefaultTiers();
                config = ScriptableObject.CreateInstance<SeasonPassActivityConfig>();
                config.SetInstallationData("season_pass_default", "Season Pass",
                    "2026-01-01 00:00:00 +08:00", "2030-01-01 00:00:00 +08:00",
                    unlockLevel: 50, chargePerCompletedLevel: 3, editorAlwaysUnlocked: true, tiers: tiers,
                    entryLabel: "Activity.Entry.SeasonPass");
                config.ValidateConfiguration();
                AssetDatabase.CreateAsset(config, ConfigPath);
            }
            config.ValidateConfiguration();

            var pages = new[]
            {
                new ActivityPageDefinition(SeasonPassPageKeys.Main, UIFormIdRanges.SeasonPassMain, "SeasonPassMainPanel", UiPath + "/SeasonPassMainPanel.prefab"),
                new ActivityPageDefinition(SeasonPassPageKeys.Rules, UIFormIdRanges.SeasonPassRules, "SeasonPassRulesPanel", UiPath + "/SeasonPassRulesPanel.prefab"),
                new ActivityPageDefinition(SeasonPassPageKeys.GoldPassPurchase, UIFormIdRanges.SeasonPassGoldPassPurchase, "SeasonPassGoldPassPurchasePanel", UiPath + "/SeasonPassGoldPassPurchasePanel.prefab"),
                new ActivityPageDefinition(SeasonPassPageKeys.Start, UIFormIdRanges.SeasonPassStartPage, "SeasonPassStartUIPanel", UiPath + "/SeasonPassStartUIPanel.prefab"),
                new ActivityPageDefinition(SeasonPassPageKeys.End, UIFormIdRanges.SeasonPassEndPage, "SeasonPassEndUIPanel", UiPath + "/SeasonPassEndUIPanel.prefab")
            };
            SeasonPassActivityDefinition definition = LoadOrCreate<SeasonPassActivityDefinition>(DefinitionPath);
            definition.SetInstallationData(config, new[] { GameMode.HexaAway.ToString() }, pages);
            EditorUtility.SetDirty(definition);

            ActivityModuleCatalogConfig catalog = LoadOrCreate<ActivityModuleCatalogConfig>(CatalogPath);
            var modules = catalog.Modules.Where(module => module != null && module.ModuleId != SeasonPassActivityModule.Id).ToList();
            modules.Add(definition);
            catalog.SetModules(modules.ToArray());
            EditorUtility.SetDirty(catalog);

            UIFormPanelGeneratorWindow.SynchronizeRegistrationFiles();
            ReportDesignerOwnedPrefabs(pages);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Season Pass config and registrations installed: 25 tiers and UIForm IDs 300-304. Module UI Prefabs remain designer-owned.");
        }

        private static T LoadOrCreate<T>(string assetPath) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
            if (asset != null) return asset;
            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, assetPath);
            return asset;
        }

        private static void ReportDesignerOwnedPrefabs(IEnumerable<ActivityPageDefinition> pages)
        {
            foreach (ActivityPageDefinition page in pages)
            {
                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(page.PrefabAssetPath);
                if (prefab == null)
                {
                    Debug.LogWarning($"[SeasonPass] Waiting for designer Prefab: {page.PrefabAssetPath} ({page.AssetName}).");
                    continue;
                }

                switch (page.AssetName)
                {
                    case "SeasonPassMainPanel":
                        SeasonPassMainPanel main = prefab.GetComponent<SeasonPassMainPanel>();
                        ReportBindings(main, page.PrefabAssetPath, "m_Title", "m_Countdown", "m_Progress", "m_ProgressFill",
                            "m_ActivateButton", "m_RulesButton", "m_CloseButton", "m_TierContent", "m_TierRowTemplate",
                            "m_BonusBankRowRoot");
                        if (main != null)
                        {
                            var mainSerialized = new SerializedObject(main);
                            var template = mainSerialized.FindProperty("m_TierRowTemplate")?.objectReferenceValue as SeasonPassTierRowView;
                            ReportTierRowBindings(template, page.PrefabAssetPath + " / TierRowTemplate");
                            var bonusBankRoot = mainSerialized.FindProperty("m_BonusBankRowRoot")?.objectReferenceValue as Transform;
                            ReportBindings(bonusBankRoot != null ? bonusBankRoot.GetComponent<SeasonPassBonusBankView>() : null,
                                page.PrefabAssetPath + " / BonusBank", "m_LockedMask", "m_RewardContentRoot", "m_TokenImg",
                                "m_TierText", "m_ProgressText", "m_ProgressFill", "m_CoinAmountGroup", "m_BankCoinsText", "m_BonusBankButton");
                        }
                        break;
                    case "SeasonPassRulesPanel":
                        ReportBindings(prefab.GetComponent<SeasonPassRulesPanel>(), page.PrefabAssetPath, "m_CloseButton");
                        break;
                    case "SeasonPassStartUIPanel":
                        ReportBindings(prefab.GetComponent<SeasonPassStartUIPanel>(), page.PrefabAssetPath,
                            "m_NextButton", "m_CloseButton", "m_Countdown");
                        break;
                    case "SeasonPassEndUIPanel":
                        ReportBindings(prefab.GetComponent<SeasonPassEndUIPanel>(), page.PrefabAssetPath,
                            "m_NextButton", "m_CloseButton");
                        break;
                    case "SeasonPassGoldPassPurchasePanel":
                        ReportBindings(prefab.GetComponent<SeasonPassGoldPassPurchasePanel>(), page.PrefabAssetPath, "m_CloseButton");
                        ReportBindings(prefab.GetComponentInChildren<SeasonPassGoldPassPurchaseView>(true),
                            page.PrefabAssetPath + " / PurchaseView", "m_PurchaseButton", "m_PriceText", "m_Product");
                        break;
                }
            }
        }

        private static void ReportTierRowBindings(SeasonPassTierRowView row, string label)
        {
            ReportBindings(row, label, "m_TierText", "m_ProgressFill",
                "m_FreeLane.m_RewardContentRoot", "m_FreeLane.m_RewardSlot", "m_FreeLane.m_ClaimButton",
                "m_FreeLane.m_ClaimButtonText", "m_FreeLane.m_LockedMask", "m_FreeLane.m_ClaimedMask", "m_FreeLane.m_ClaimedMark",
                "m_PremiumLane.m_RewardContentRoot", "m_PremiumLane.m_RewardSlot", "m_PremiumLane.m_ClaimButton",
                "m_PremiumLane.m_ClaimButtonText", "m_PremiumLane.m_LockedMask", "m_PremiumLane.m_ClaimedMask", "m_PremiumLane.m_ClaimedMark");
        }

        private static void ReportBindings(UnityEngine.Object target, string label, params string[] propertyNames)
        {
            if (target == null)
            {
                Debug.LogWarning($"[SeasonPass] {label} is missing its required page component.");
                return;
            }

            var serialized = new SerializedObject(target);
            var missing = new List<string>();
            foreach (string propertyName in propertyNames)
            {
                SerializedProperty property = serialized.FindProperty(propertyName);
                if (property == null || property.objectReferenceValue == null) missing.Add(propertyName);
            }
            if (missing.Count > 0)
                Debug.LogWarning($"[SeasonPass] {label} has unbound fields: {string.Join(", ", missing)}.");
        }

        private static SeasonPassTierDefinition[] CreateDefaultTiers()
        {
            const string folder = "Assets/GameMain/Activities/SeasonPass/ScriptableObjects/Rewards/SeasonPassDefault";
            int[] charges = { 0, 6, 9, 9, 15, 18, 18, 21, 21, 24, 24, 27, 30, 36, 39, 48, 54, 57, 60, 75, 90, 105, 135, 165, 210 };
            var tiers = new SeasonPassTierDefinition[charges.Length];
            for (int index = 0; index < tiers.Length; index++)
            {
                int tier = index + 1;
                var free = AssetDatabase.LoadAssetAtPath<SeasonPassRewardDefinition>($"{folder}/Tier_{tier:D2}_Free.asset");
                var premium = AssetDatabase.LoadAssetAtPath<SeasonPassRewardDefinition>($"{folder}/Tier_{tier:D2}_Premium.asset");
                if (free == null || premium == null)
                    throw new InvalidOperationException($"Season Pass template is missing reward assets for tier {tier}.");
                tiers[index] = new SeasonPassTierDefinition(tier, charges[index], free, premium);
            }
            return tiers;
        }
    }
}
