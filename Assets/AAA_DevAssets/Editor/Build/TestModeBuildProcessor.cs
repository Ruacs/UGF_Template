using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Lokas.Editor
{
    internal sealed class TestModeBuildProcessor : BuildPlayerProcessor, IProcessSceneWithReport, IPostprocessBuildWithReport
    {
        private const string EnableSymbol = "ENABLE_TEST_MODE";
        private static bool s_IncludeTestMode;

        public override int callbackOrder => 0;

        [InitializeOnLoadMethod]
        private static void RegisterBuildHandler()
        {
            BuildPlayerWindow.RegisterBuildPlayerHandler(BuildFromWindow);
        }

        private static void BuildFromWindow(BuildPlayerOptions options)
        {
            OfflinePlayerBuild.PrepareResources(options.target);
            ApplyCleanBuildIfRequired(ref options);
            BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(options);
        }

        internal static void ApplyCleanBuildIfRequired(ref BuildPlayerOptions options)
        {
            if (NeedsCleanBuild(GetCacheStampPath(options.target, options.subtarget), IncludesTestMode(options)))
                options.options |= BuildOptions.CleanBuildCache;
        }

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            var options = context.BuildPlayerOptions;
            s_IncludeTestMode = IncludesTestMode(options);
            string cacheStamp = GetCacheStampPath(options.target, options.subtarget);
            bool clean = (options.options & BuildOptions.CleanBuildCache) != 0;
            bool scriptsOnly = (options.options & BuildOptions.BuildScriptsOnly) != 0;
            if (NeedsCleanBuild(cacheStamp, s_IncludeTestMode) && (!clean || scriptsOnly))
                throw new BuildFailedException("TestMode 构建状态已变化或未记录。请执行完整 Clean Build，脚本构建需传入 BuildOptions.CleanBuildCache。");

            // A failed clean build cannot tell us which scene data Unity left in its cache.
            if (clean) File.Delete(cacheStamp);
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!BuildPipeline.isBuildingPlayer || report == null || s_IncludeTestMode) return;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (var testMode in root.GetComponentsInChildren<TestModeComponent>(true))
                {
                    if (testMode != null) UnityEngine.Object.DestroyImmediate(testMode.gameObject);
                }
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            var summary = report.summary;
            if ((summary.options & BuildOptions.BuildScriptsOnly) != 0) return;
            int subtarget = BuildPipeline.GetBuildTargetGroup(summary.platform) == BuildTargetGroup.Standalone
                ? (int)summary.GetSubtarget<StandaloneBuildSubtarget>()
                : 0;
            File.WriteAllText(GetCacheStampPath(summary.platform, subtarget), GetCacheStamp(s_IncludeTestMode));
        }

        private static bool IncludesTestMode(BuildPlayerOptions options)
        {
            if ((options.options & BuildOptions.Development) != 0) return true;
            if (options.extraScriptingDefines != null && Array.IndexOf(options.extraScriptingDefines, EnableSymbol) >= 0)
                return true;

            var group = BuildPipeline.GetBuildTargetGroup(options.target);
            var target = IsDedicatedServer(group, options.subtarget)
                ? NamedBuildTarget.Server
                : NamedBuildTarget.FromBuildTargetGroup(group);
            PlayerSettings.GetScriptingDefineSymbols(target, out string[] playerDefines);
            return Array.IndexOf(playerDefines, EnableSymbol) >= 0;
        }

        private static bool NeedsCleanBuild(string cacheStamp, bool includeTestMode) =>
            !File.Exists(cacheStamp) || File.ReadAllText(cacheStamp) != GetCacheStamp(includeTestMode);

        private static string GetCacheStampPath(BuildTarget target, int subtarget)
        {
            bool server = IsDedicatedServer(BuildPipeline.GetBuildTargetGroup(target), subtarget);
            return Path.Combine("Library", server ? $"TestModeBuild-{target}-Server.txt" : $"TestModeBuild-{target}.txt");
        }

        private static bool IsDedicatedServer(BuildTargetGroup group, int subtarget) =>
            group == BuildTargetGroup.Standalone && subtarget == (int)StandaloneBuildSubtarget.Server;

        private static string GetCacheStamp(bool includeTestMode) => includeTestMode ? "enabled" : "disabled";
    }
}
