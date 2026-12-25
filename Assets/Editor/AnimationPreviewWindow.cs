using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public sealed class AnimationPreviewWindow : EditorWindow
    {
        private static readonly float[] Speeds = { .1f, .25f, .5f, 1, 2 };
        private static readonly string[] SpeedNames = { "0.1x", "0.25x", "0.5x", "1x", "2x" };
        private const string Key = AnimationPreviewStage.SettingsKey;
        private static readonly AnimationPreviewStage.Animation[] Choices = Enum.GetValues(typeof(AnimationPreviewStage.Animation))
            .Cast<AnimationPreviewStage.Animation>().OrderBy(choice => choice == AnimationPreviewStage.Animation.StartGame ? 1.5 :
                choice == AnimationPreviewStage.Animation.TongueLoop ? 1.75 :
                choice == AnimationPreviewStage.Animation.ShieldSpawn ? 4.5 : (int)choice).ToArray();
        private static string[] choiceNames;
        private Vector2 scroll;
        private static readonly string[] EntranceNames = { "All Three", "Flip Right", "Skid Left", "Tractor Beam" };
        private static readonly MenuIntroAnimation.Entrance[] Entrances = { MenuIntroAnimation.Entrance.AllVariants,
            MenuIntroAnimation.Entrance.FlipRight, MenuIntroAnimation.Entrance.SkidLeft, MenuIntroAnimation.Entrance.TractorBeam };

        static AnimationPreviewWindow() => EditorSceneManager.sceneOpened += (scene, mode) =>
        {
            if (scene.path == AnimationPreviewStage.ScenePath && !Application.isBatchMode) Open();
        };

        [MenuItem("Candy Cruisers/Animation Preview")]
        public static void Open()
        {
            var window = GetWindow<AnimationPreviewWindow>("Animation Preview");
            window.minSize = new Vector2(310, 390);
            window.Show();
        }

        public static void CreateScene()
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(AnimationPreviewStage.ScenePath) != null) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("Animation Preview", typeof(AnimationPreviewStage));
            EditorSceneManager.SaveScene(scene, AnimationPreviewStage.ScenePath);
            AssetDatabase.SaveAssets();
        }

        private static void OpenScene()
        {
            if (EditorApplication.isPlaying || !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreateScene();
            EditorSceneManager.OpenScene(AnimationPreviewStage.ScenePath);
            Selection.activeGameObject = GameObject.Find("Animation Preview");
        }

        private void OnInspectorUpdate() => Repaint();

        private void OnGUI()
        {
            float width = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 116;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            try { DrawPanel(); }
            finally { EditorGUILayout.EndScrollView(); EditorGUIUtility.labelWidth = width; }
        }

        private void DrawPanel()
        {
            choiceNames ??= Choices.Select(ChoiceName).ToArray();
            var stage = AnimationPreviewStage.Instance;
            bool running = Application.isPlaying && stage != null;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                    if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("FolderOpened Icon").image,
                        "Open preview scene"), EditorStyles.toolbarButton, GUILayout.Width(32))) OpenScene();
                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying && !running))
                    if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("PlayButton").image,
                        "Play preview"), EditorStyles.toolbarButton, GUILayout.Width(32)))
                    {
                        if (running)
                        {
                            if (stage.PlaybackElapsed >= stage.PlaybackSeconds) stage.Replay();
                            else EditorApplication.isPaused = false;
                        }
                        else
                        {
                            OpenScene();
                            if (SceneManager.GetActiveScene().path == AnimationPreviewStage.ScenePath)
                                EditorApplication.EnterPlaymode();
                        }
                    }
                using (new EditorGUI.DisabledScope(!running || stage.Loading))
                {
                    bool paused = GUILayout.Toggle(EditorApplication.isPaused,
                        new GUIContent(EditorGUIUtility.IconContent("PauseButton").image, "Pause preview"),
                        EditorStyles.toolbarButton, GUILayout.Width(32));
                    if (running && paused != EditorApplication.isPaused) EditorApplication.isPaused = paused;
                    if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("StepButton").image,
                        "Advance one frame"), EditorStyles.toolbarButton, GUILayout.Width(32)))
                    { EditorApplication.isPaused = true; EditorApplication.Step(); }
                    if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("Refresh").image,
                        "Replay from the beginning"), EditorStyles.toolbarButton, GUILayout.Width(32))) stage.Replay();
                }
                GUILayout.FlexibleSpace();
                GUILayout.Label(running ? stage.Loading ? "Loading" : EditorApplication.isPaused ? "Paused" : "Playing" : "Stopped",
                    EditorStyles.miniLabel);
            }

            EditorGUILayout.Space(12);
            if (running && stage.Failure != null) EditorGUILayout.HelpBox(stage.Failure, MessageType.Error);
            EditorGUI.BeginChangeCheck();
            var saved = (AnimationPreviewStage.Animation)SessionState.GetInt(Key + "Animation", (int)AnimationPreviewStage.Animation.LifeLoss);
            var selected = Choices[EditorGUILayout.Popup("Animation", Mathf.Max(0, Array.IndexOf(Choices, saved)), choiceNames)];
            var entrance = (MenuIntroAnimation.Entrance)SessionState.GetInt(Key + "MenuEntranceMode", -2);
            if (entrance == MenuIntroAnimation.Entrance.Random) entrance = MenuIntroAnimation.Entrance.AllVariants;
            if (selected == AnimationPreviewStage.Animation.MenuArrival)
                entrance = Entrances[EditorGUILayout.Popup("Character entrance", Mathf.Max(0, Array.IndexOf(Entrances, entrance)), EntranceNames)];
            bool performance = AnimationPreviewStage.IsPerformanceAnimation(selected);
            bool tongueLoop = selected == AnimationPreviewStage.Animation.TongueLoop;
            int color = SessionState.GetInt(Key + "Color", (int)EnemyColor.Blue);
            int level = SessionState.GetInt(Key + "Level", 19);
            if (performance || selected == AnimationPreviewStage.Animation.ShieldSpawn)
                EditorGUILayout.LabelField("Fixtures", "Fixed layouts, level 19");
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.PrefixLabel("Color");
                    foreach (EnemyColor choice in Enum.GetValues(typeof(EnemyColor)))
                    {
                        var previous = GUI.backgroundColor;
                        GUI.backgroundColor = GamePalette.Get(choice);
                        if (GUILayout.Toggle(color == (int)choice, new GUIContent("", choice.ToString()), "Button",
                            GUILayout.Width(24), GUILayout.Height(22))) color = (int)choice;
                        GUI.backgroundColor = previous;
                    }
                }
                if (!tongueLoop) level = EditorGUILayout.IntSlider("Level", level, 1, 99);
            }
            float tempo = EditorGUILayout.Slider("Beats per minute", SessionState.GetFloat(Key + "Tempo", 120), 40, 240);
            if (EditorGUI.EndChangeCheck())
            {
                SessionState.SetInt(Key + "Animation", (int)selected);
                SessionState.SetInt(Key + "MenuEntranceMode", (int)entrance);
                SessionState.SetInt(Key + "Color", color);
                SessionState.SetInt(Key + "Level", level);
                SessionState.SetFloat(Key + "Tempo", tempo);
                if (running) { stage.ReadSettings(); stage.Replay(); }
            }
            if (tongueLoop && GUILayout.Button("Edit Player Shot in Inspector"))
                GamePaletteSettingsEditor.SelectPlayerShot();
            EditorGUILayout.Space(12);
            EditorGUI.BeginChangeCheck();
            int speedIndex = Array.IndexOf(Speeds, SessionState.GetFloat(Key + "Speed", 1));
            float speed = Speeds[EditorGUILayout.Popup("Speed", Mathf.Max(0, speedIndex), SpeedNames)];
            float duration = SessionState.GetFloat(Key + "Duration", 10);
            if (!tongueLoop && selected != AnimationPreviewStage.Animation.GreenTempo)
                duration = EditorGUILayout.Slider("Minimum seconds", duration, 2, 30);
            bool loop = EditorGUILayout.Toggle("Loop", SessionState.GetBool(Key + "Loop", true));
            bool sound = EditorGUILayout.Toggle("Sound effects", SessionState.GetBool(Key + "Sound", false));
            if (EditorGUI.EndChangeCheck())
            {
                SessionState.SetFloat(Key + "Speed", speed);
                SessionState.SetFloat(Key + "Duration", duration);
                SessionState.SetBool(Key + "Loop", loop);
                SessionState.SetBool(Key + "Sound", sound);
                if (running) stage.ReadSettings();
            }
            EditorGUILayout.Space(12);
            var progress = GUILayoutUtility.GetRect(1, 22, GUILayout.ExpandWidth(true));
            EditorGUI.ProgressBar(progress, running ? Mathf.Clamp01(stage.PlaybackElapsed / stage.PlaybackSeconds) : 0,
                running ? stage.PlaybackElapsed.ToString("F2") + " / " + stage.PlaybackSeconds.ToString("F2") + " s" : "Ready");
            if (running && stage.Ready)
            {
                EditorGUILayout.Space(8);
                if (stage.Selected == AnimationPreviewStage.Animation.ShieldSpawn)
                    EditorGUILayout.LabelField(stage.ShieldSpawnTitle, EditorStyles.wordWrappedLabel);
                else EditorGUILayout.LabelField("State", stage.Session.State.ToString());
                EditorGUILayout.LabelField("Beat", (stage.Elapsed * stage.Tempo / 60).ToString("F2"));
            }
            if (performance)
            {
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox("Use 1x speed and Play to assess live frame pacing. World loading and fixture setup are reported separately; the first two setup frames are excluded from the live-play peak.", MessageType.Info);
                if (selected == AnimationPreviewStage.Animation.PerformancePreparedSounds || selected == AnimationPreviewStage.Animation.PerformanceSuite)
                    EditorGUILayout.LabelField("Enable Sound effects to hear the prepared cue sequence.", EditorStyles.wordWrappedMiniLabel);
                if (running && stage.Ready) DrawPerformance(stage);
            }
        }

        private static string ChoiceName(AnimationPreviewStage.Animation choice)
        {
            switch (choice)
            {
                case AnimationPreviewStage.Animation.PerformanceSuite: return "Performance / All fixed issues";
                case AnimationPreviewStage.Animation.PerformanceShieldMesh: return "Performance / Shield mesh reuse";
                case AnimationPreviewStage.Animation.PerformancePreparedSounds: return "Performance / Prepared sounds and key changes";
                case AnimationPreviewStage.Animation.PerformanceDeathPool: return "Performance / Pooled death effects";
                case AnimationPreviewStage.Animation.PerformanceMimicConnectivity: return "Performance / Mimic connectivity";
                case AnimationPreviewStage.Animation.PerformancePlayerReachability: return "Performance / Player-color reachability";
                default: return ObjectNames.NicifyVariableName(choice.ToString());
            }
        }

        private static void DrawPerformance(AnimationPreviewStage stage)
        {
            EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(stage.ActivePerformanceIssue.ToString()), EditorStyles.boldLabel);
            EditorGUILayout.LabelField(stage.PerformancePhase, EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField(stage.PerformanceCounters, EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField($"Frame: {stage.PerformanceLastFrameMilliseconds:F1} ms   Worst: {stage.PerformancePeak(stage.ActivePerformanceIssue):F1} ms");
            EditorGUILayout.LabelField($"World load: {stage.PerformanceWorldLoadMilliseconds:F0} ms   Fixture setup: {stage.PerformanceSetupMilliseconds:F0} ms", EditorStyles.miniLabel);
            var chart = GUILayoutUtility.GetRect(1, 64, GUILayout.ExpandWidth(true));
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(chart, new Color(.1f, .1f, .1f));
                float range = Mathf.Clamp(stage.PerformancePeak(stage.ActivePerformanceIssue), 33.34f, 100);
                float width = chart.width / 240;
                for (int i = 0; i < stage.PerformanceFrameCount; i++)
                {
                    float frame = stage.PerformanceFrame(i);
                    float height = chart.height * Mathf.Clamp01(frame / range);
                    EditorGUI.DrawRect(new Rect(chart.x + i * width, chart.yMax - height, Mathf.Max(1, width), height),
                        frame > 33.34f ? new Color(1, .3f, .3f) : frame > 16.67f ? new Color(1, .75f, .2f) : new Color(.3f, .8f, .5f));
                }
                float guide = chart.yMax - chart.height * 16.67f / range;
                EditorGUI.DrawRect(new Rect(chart.x, guide, chart.width, 1), Color.gray);
            }
            EditorGUILayout.LabelField("Last 240 frames; gray line = 16.7 ms. Counts show reuse, not a frame-rate pass/fail result.", EditorStyles.wordWrappedMiniLabel);
            foreach (AnimationPreviewStage.PerformanceIssue issue in Enum.GetValues(typeof(AnimationPreviewStage.PerformanceIssue)))
            {
                if (issue == AnimationPreviewStage.PerformanceIssue.None || (stage.PerformanceCompletedMask & 1 << ((int)issue - 1)) == 0) continue;
                EditorGUILayout.LabelField(ObjectNames.NicifyVariableName(issue.ToString()), stage.PerformancePeak(issue).ToString("F1") + " ms worst");
            }
        }
    }
}
