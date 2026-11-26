using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

namespace CandyCruisers.Editor
{
    public static class PhoneBuildCommand
    {
        public static void BuildIos()
        {
            BuildIos(BuildOptions.Development | BuildOptions.AllowDebugging);
        }

        public static void BuildIosDistribution()
        {
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
            BuildIos(BuildOptions.None);
        }

        private static void BuildIos(BuildOptions options)
        {
            string output = Environment.GetEnvironmentVariable("CANDY_CRUISERS_IOS_BUILD_PATH");
            if (string.IsNullOrWhiteSpace(output))
                output = Path.Combine(Path.GetTempPath(), "bass-invaders-ios-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"));

            var scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (scenes.Length == 0)
                throw new InvalidOperationException("No enabled scenes are configured for the iOS build.");

            Directory.CreateDirectory(output);
            EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = BuildTarget.iOS,
                options = options
            });

            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException(
                    $"iOS build failed with {report.summary.result}: {report.summary.totalErrors} errors.");
        }
    }
}
