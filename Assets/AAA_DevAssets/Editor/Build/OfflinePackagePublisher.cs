using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GameFramework.Resource;
using UnityGameFramework.Runtime;

namespace Lokas.Editor
{
    internal static class OfflinePackagePublisher
    {
        private const string Index = ResourceExtensionConfig.RemoteVersionListFileName;

        internal static void Publish(string package, string destination)
        {
            var expected = PackageFiles(package);
            string previousIndex = Path.Combine(destination, Index);
            var previous = File.Exists(previousIndex) ? PackageFiles(destination) : new Dictionary<string, long>();
            string transaction = Path.GetFullPath("Library/GFPackagePublish-" + Guid.NewGuid().ToString("N"));
            string staged = Path.Combine(transaction, "new");
            string backup = Path.Combine(transaction, "previous");
            Directory.CreateDirectory(staged);
            try
            {
                // Preserve unrelated StreamingAssets and the importer metadata of surviving assets.
                if (Directory.Exists(destination))
                    foreach (string file in Directory.GetFiles(destination, "*", SearchOption.AllDirectories))
                        Copy(file, Path.Combine(staged, file.Substring(destination.Length + 1)));
                foreach (string name in previous.Keys.Except(expected.Keys))
                {
                    File.Delete(Path.Combine(staged, name));
                    File.Delete(Path.Combine(staged, name + ".meta"));
                }
                foreach (var item in expected)
                {
                    string input = Path.Combine(package, item.Key);
                    var info = new FileInfo(input);
                    if (!info.Exists || (item.Value >= 0 && info.Length != item.Value))
                        throw new InvalidDataException("Missing or incomplete GF output: " + input);
                    string target = Path.Combine(staged, item.Key);
                    if (!previous.ContainsKey(item.Key) && File.Exists(target))
                        throw new IOException("GF output collides with an existing StreamingAsset: " + item.Key);
                    Copy(input, target);
                }
                if (Directory.Exists(destination)) Directory.Move(destination, backup);
                try { Directory.Move(staged, destination); }
                catch
                {
                    if (Directory.Exists(backup)) Directory.Move(backup, destination);
                    throw;
                }
            }
            finally
            {
                if (Directory.Exists(destination) || !Directory.Exists(backup)) Directory.Delete(transaction, true);
            }
        }

        private static void Copy(string source, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(source, target, true);
        }

        private static Dictionary<string, long> PackageFiles(string directory)
        {
            var serializer = new PackageVersionListSerializer();
            serializer.RegisterDeserializeCallback(0, BuiltinVersionListSerializer.PackageVersionListDeserializeCallback_V0);
            serializer.RegisterDeserializeCallback(1, BuiltinVersionListSerializer.PackageVersionListDeserializeCallback_V1);
            serializer.RegisterDeserializeCallback(2, BuiltinVersionListSerializer.PackageVersionListDeserializeCallback_V2);
            using var input = File.OpenRead(Path.Combine(directory, Index));
            long indexLength = input.Length;
            var list = serializer.Deserialize(input);
            if (!list.IsValid) throw new InvalidDataException("Invalid GF version list: " + directory);
            var files = new Dictionary<string, long>(StringComparer.Ordinal) { [Index] = indexLength };
            var packed = new HashSet<int>();
            foreach (var system in list.GetFileSystems())
            {
                files.Add(system.Name + "." + ResourceExtensionConfig.DefaultExtension, -1);
                packed.UnionWith(system.GetResourceIndexes());
            }
            var resources = list.GetResources();
            for (int i = 0; i < resources.Length; i++)
            {
                if (packed.Contains(i)) continue;
                var item = resources[i];
                string name = string.IsNullOrEmpty(item.Variant) ? item.Name : item.Name + "." + item.Variant;
                files.Add(name + "." + item.Extension, item.Length);
            }
            return files;
        }
    }
}
