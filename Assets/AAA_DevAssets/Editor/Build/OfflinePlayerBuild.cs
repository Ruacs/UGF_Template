using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityGameFramework.Editor.ResourceTools;

namespace Lokas.Editor
{
    public static class OfflinePlayerBuild
    {
        internal const string DefaultResourceOutput = "Builds/GFResources";

        [InitializeOnLoadMethod]
        private static void PrepareOutputDirectory() => Directory.CreateDirectory(DefaultResourceOutput);

        public static void Build(BuildTarget target, string destination)
        {
            if (target != EditorUserBuildSettings.activeBuildTarget)
                throw new BuildFailedException("Switch to the requested build target before building the offline player.");
            PrepareResources(target);
            var options = new BuildPlayerOptions
            {
                target = target,
                scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
                locationPathName = destination,
                options = BuildOptions.StrictMode
            };
            TestModeBuildProcessor.ApplyCleanBuildIfRequired(ref options);
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Player build " + report.summary.result + ": " + destination);
            Debug.Log("Offline player built: " + report.summary.outputPath);
        }

        internal static void PrepareResources(BuildTarget target)
        {
            var builder = new ResourceBuilderController();
            if (!builder.Load() || !builder.RefreshCompressionHelper() || !builder.RefreshBuildEventHandler() ||
                builder.BuildEventHandlerTypeName != typeof(ResourceBuildEventHandler).FullName)
                throw new BuildFailedException("Check the GF Resource Builder configuration and package publisher.");
            builder.Platforms = ResourcePlatform(target);
            builder.OutputPackageSelected = true;
            builder.OutputPackedSelected = false;
            builder.OutputFullSelected = false;
            Directory.CreateDirectory(builder.OutputDirectory);
            if (!builder.BuildResources()) throw new BuildFailedException("GF package build failed. See the GF build report.");
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        internal static Platform ResourcePlatform(BuildTarget target)
        {
            switch (target)
            {
                case BuildTarget.StandaloneOSX: return Platform.MacOS;
                case BuildTarget.StandaloneWindows: return Platform.Windows;
                case BuildTarget.StandaloneWindows64: return Platform.Windows64;
                case BuildTarget.StandaloneLinux64: return Platform.Linux;
                case BuildTarget.Android: return Platform.Android;
                case BuildTarget.iOS: return Platform.IOS;
                case BuildTarget.WebGL: return Platform.WebGL;
                case BuildTarget.WSAPlayer: return Platform.WindowsStore;
                default: throw new BuildFailedException("GF resources do not support " + target);
            }
        }
    }
}
