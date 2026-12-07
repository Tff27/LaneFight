using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LaneFight.UnityClient.EditorTools
{
    /// <summary>
    /// Development player builds. CI only compiles the shared libraries; this is
    /// the manual step that proves the Unity project and the staged plugins build
    /// together.
    /// </summary>
    internal static class LaneFightBuild
    {
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";

        [MenuItem("LaneFight/Build Windows 64")]
        private static void BuildWindows64FromMenu()
        {
            BuildWindows64();
        }

        /// <summary>
        /// Headless entry point used by the integration check in the docs.
        /// </summary>
        public static void BuildWindows64FromCommandLine()
        {
            BuildWindows64();
        }

        private static void BuildWindows64()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string outputDirectory = Path.GetFullPath(
                Path.Combine(projectRoot, "..", "..", "artifacts", "unity-build"));
            Directory.CreateDirectory(outputDirectory);

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = Path.Combine(outputDirectory, "LaneFight.exe"),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);

            if (report.summary.result != BuildResult.Succeeded)
            {
                string errors = string.Join(
                    Environment.NewLine,
                    report.steps
                        .SelectMany(step => step.messages)
                        .Where(message => message.type == LogType.Error || message.type == LogType.Exception)
                        .Select(message => message.content));

                throw new InvalidOperationException(
                    "Windows build failed: " + report.summary.result + Environment.NewLine + errors);
            }

            Debug.Log("LaneFight Windows build OK: " + options.locationPathName);

            // Development builds need the app id beside the executable. Release
            // builds must not ship it; Steam supplies the installed app id.
            string appIdFile = Path.GetFullPath(Path.Combine(projectRoot, "..", "..", "steam_appid.txt"));
            if (File.Exists(appIdFile))
            {
                File.Copy(appIdFile, Path.Combine(outputDirectory, "steam_appid.txt"), true);
            }
        }
    }
}
