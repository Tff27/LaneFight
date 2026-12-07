using System;
using UnityEditor;
using UnityEngine;

namespace LaneFight.UnityClient.EditorTools
{
    /// <summary>
    /// Applies the per-platform import settings to the staged LaneFight plugins.
    /// The three <c>LaneFight.Steam.dll</c> copies share an assembly name, so only
    /// the folder matching the current platform (and the editor's host OS) may be
    /// active. Running this on every domain reload keeps the generated plugin
    /// folder disposable: <c>tools/build-core.ps1</c> can recreate it at any time.
    /// </summary>
    [InitializeOnLoad]
    internal static class LaneFightPluginSettings
    {
        private const string PluginRoot = "Assets/Plugins/LaneFight";

        private static readonly PlatformSetup[] Platforms =
        {
            new PlatformSetup("win-x64", "Windows", "x86_64", "x86_64", BuildTarget.StandaloneWindows64),
            new PlatformSetup("linux-x64", "Linux", "x86_64", "x86_64", BuildTarget.StandaloneLinux64),
            new PlatformSetup("osx", "OSX", "AnyCPU", "AnyCPU", BuildTarget.StandaloneOSX)
        };

        static LaneFightPluginSettings()
        {
            // Let the initial import finish before touching the importers.
            EditorApplication.delayCall += () => Apply(false);
        }

        [MenuItem("LaneFight/Reapply Plugin Import Settings")]
        private static void ApplyFromMenu()
        {
            Apply(true);
        }

        /// <summary>
        /// Entry point for headless setup: <c>Unity -batchmode -quit -executeMethod
        /// LaneFight.UnityClient.EditorTools.LaneFightPluginSettings.ApplyFromCommandLine</c>.
        /// </summary>
        public static void ApplyFromCommandLine()
        {
            Apply(true);
            AssetDatabase.SaveAssets();
        }

        private static void Apply(bool log)
        {
            string editorOs = HostEditorOs();
            int changed = 0;

            for (int i = 0; i < Platforms.Length; i++)
            {
                changed += Configure(Platforms[i], editorOs);
            }

            if (log)
            {
                Debug.Log("LaneFight: applied plugin import settings to " + changed + " file(s).");
            }
        }

        private static int Configure(PlatformSetup setup, string editorOs)
        {
            string folder = PluginRoot + "/" + setup.Folder;
            if (!AssetDatabase.IsValidFolder(folder))
            {
                return 0;
            }

            bool editorHost = string.Equals(setup.EditorOs, editorOs, StringComparison.Ordinal);
            string[] guids = AssetDatabase.FindAssets(string.Empty, new[] { folder });
            int changed = 0;

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (AssetDatabase.IsValidFolder(path)
                    || !path.StartsWith(folder + "/", StringComparison.Ordinal))
                {
                    continue;
                }

                PluginImporter importer = AssetImporter.GetAtPath(path) as PluginImporter;
                if (importer == null)
                {
                    continue;
                }

                string cpu = importer.isNativePlugin ? setup.NativeCpu : setup.ManagedCpu;

                if (!NeedsUpdate(importer, setup, editorHost, cpu))
                {
                    continue;
                }

                importer.SetCompatibleWithAnyPlatform(false);
                importer.SetCompatibleWithEditor(editorHost);

                if (editorHost)
                {
                    importer.SetEditorData("OS", setup.EditorOs);
                    importer.SetEditorData("CPU", cpu);
                }

                for (int p = 0; p < Platforms.Length; p++)
                {
                    PlatformSetup candidate = Platforms[p];
                    bool enabled = candidate == setup;
                    importer.SetCompatibleWithPlatform(candidate.BuildTarget, enabled);
                    importer.SetPlatformData(candidate.BuildTarget, "CPU", cpu);
                }

                importer.SaveAndReimport();
                changed++;
            }

            return changed;
        }

        private static bool NeedsUpdate(PluginImporter importer, PlatformSetup setup, bool editorHost, string cpu)
        {
            if (importer.GetCompatibleWithAnyPlatform()
                || importer.GetCompatibleWithEditor() != editorHost)
            {
                return true;
            }

            if (editorHost
                && (!string.Equals(importer.GetEditorData("OS"), setup.EditorOs, StringComparison.Ordinal)
                    || !string.Equals(importer.GetEditorData("CPU"), cpu, StringComparison.Ordinal)))
            {
                return true;
            }

            for (int p = 0; p < Platforms.Length; p++)
            {
                PlatformSetup candidate = Platforms[p];
                if (importer.GetCompatibleWithPlatform(candidate.BuildTarget) != (candidate == setup)
                    || !string.Equals(importer.GetPlatformData(candidate.BuildTarget, "CPU"), cpu, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static string HostEditorOs()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                    return "Windows";
                case RuntimePlatform.LinuxEditor:
                    return "Linux";
                case RuntimePlatform.OSXEditor:
                    return "OSX";
                default:
                    return string.Empty;
            }
        }

        private sealed class PlatformSetup
        {
            public PlatformSetup(
                string folder,
                string editorOs,
                string managedCpu,
                string nativeCpu,
                BuildTarget buildTarget)
            {
                Folder = folder;
                EditorOs = editorOs;
                ManagedCpu = managedCpu;
                NativeCpu = nativeCpu;
                BuildTarget = buildTarget;
            }

            public string Folder { get; }

            public string EditorOs { get; }

            public string ManagedCpu { get; }

            public string NativeCpu { get; }

            public BuildTarget BuildTarget { get; }
        }
    }
}
