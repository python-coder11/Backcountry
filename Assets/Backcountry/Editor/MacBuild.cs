using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace Backcountry.Editor
{
    public static class MacBuild
    {
        public const string Scene = "Assets/Backcountry/Scenes/JuniperRidge.unity";

        [MenuItem("Backcountry/Build Mac player")]
        public static void Run()
        {
            EditorUserBuildSettings.SetPlatformSettings("Standalone", "OSXUniversal", "Architecture", "ARM64");
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = new[] { Scene },
                target = BuildTarget.StandaloneOSX,
                locationPathName = "Builds/Backcountry.app",
                options = BuildOptions.StrictMode
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException(report.summary.result.ToString());
        }
    }
}
