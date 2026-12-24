using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PerformancePlatformChecks
    {
        public static void Build()
        {
            const string path = "Assets/__PerformancePlatform.unity";
            bool phone = Environment.GetEnvironmentVariable("PERFORMANCE_PLATFORM") == "ios";
            var namedTarget = phone ? NamedBuildTarget.iOS : NamedBuildTarget.Standalone;
            var previousIdentifier = PlayerSettings.GetApplicationIdentifier(namedTarget);
            var previousTarget = EditorUserBuildSettings.activeBuildTarget;
            var previousSdk = PlayerSettings.iOS.sdkVersion;
            var previousArchitecture = PlayerSettings.iOS.simulatorSdkArchitecture;
            try
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var camera = new GameObject("Probe camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
                camera.orthographic = true; camera.orthographicSize = 5.8f;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                camera.tag = "MainCamera";
                var probe = new GameObject("Performance platform checks").AddComponent<PerformancePlatformProbe>();
                probe.BluePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Blue Enemy.prefab");
                probe.Missile = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Missile.prefab");
                probe.Shield = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ShieldArc.png");
                probe.PlayerSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/PlayerPlaceholder.png");
                EditorSceneManager.SaveScene(scene, path);
                PlayerSettings.SetApplicationIdentifier(namedTarget, "com.johngray.bassinvaders.performanceprobe");
                var target = phone ? BuildTarget.iOS : BuildTarget.StandaloneOSX;
                if (phone)
                {
                    PlayerSettings.iOS.sdkVersion = iOSSdkVersion.SimulatorSDK;
                    PlayerSettings.iOS.simulatorSdkArchitecture = AppleMobileArchitectureSimulator.ARM64;
                }
                string output = Environment.GetEnvironmentVariable("PERFORMANCE_BUILD_PATH");
                if (string.IsNullOrEmpty(output)) throw new Exception("Set PERFORMANCE_BUILD_PATH for the isolated probe build.");
                var result = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                    scenes = new[] { path }, target = target, locationPathName = output, options = BuildOptions.Development });
                if (result.summary.result != BuildResult.Succeeded) throw new Exception("Performance platform build failed: " + result.summary.result);
            }
            finally
            {
                AssetDatabase.DeleteAsset(path);
                PlayerSettings.SetApplicationIdentifier(namedTarget, previousIdentifier);
                PlayerSettings.iOS.sdkVersion = previousSdk;
                PlayerSettings.iOS.simulatorSdkArchitecture = previousArchitecture;
                if (EditorUserBuildSettings.activeBuildTarget != previousTarget)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(previousTarget), previousTarget);
            }
        }
    }
}
