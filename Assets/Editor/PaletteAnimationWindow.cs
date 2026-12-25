using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public sealed class PaletteAnimationWindow : EditorWindow
    {
        private PaletteTestScene scene;
        private EnemyGrid boundGrid;
        private PlayerConsumeAnimation boundPlayer;
        private TongueShot boundTongue;
        private SerializedObject gridData, playerData, tongueData;
        private VisualElement controls, enemySettings, playerSettings, returnSettings;
        private DropdownField animation, speed;
        private Toggle freeze, invincible, movePlayer;
        private Button play, stop, replay;
        private Label status;

        static PaletteAnimationWindow() => EditorSceneManager.sceneOpened += (opened, mode) =>
        {
            if (opened.path == PaletteTestScene.ScenePath && !Application.isBatchMode) Open();
        };

        [MenuItem("Candy Cruisers/Palette Animation Controls")]
        public static void Open()
        {
            var window = GetWindow<PaletteAnimationWindow>("Palette Animation");
            window.minSize = new Vector2(310, 420);
            window.Show();
        }

        private void OnEnable() => PaletteTestScene.EditorControlsOpen = true;
        private void OnDisable()
        {
            PaletteTestScene.EditorControlsOpen = false;
            Unbind();
        }

        public void CreateGUI()
        {
            Unbind();
            rootVisualElement.Clear();
            var scroll = new ScrollView();
            scroll.style.paddingLeft = scroll.style.paddingRight = 10;
            scroll.style.paddingTop = scroll.style.paddingBottom = 8;
            rootVisualElement.Add(scroll);
            var transport = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            play = new Button(() =>
            {
                PaletteTestEditor.Open();
                if (UnityEngine.SceneManagement.SceneManager.GetSceneByPath(PaletteTestScene.ScenePath).isLoaded)
                    EditorApplication.EnterPlaymode();
            }) { text = "Play scene", name = "play" };
            stop = new Button(EditorApplication.ExitPlaymode) { text = "Stop", name = "stop" };
            transport.Add(play); transport.Add(stop);
            scroll.Add(transport);
            status = new Label { name = "status", style = { whiteSpace = WhiteSpace.Normal, marginTop = 8, marginBottom = 8 } };
            scroll.Add(status);
            controls = new VisualElement { name = "controls" };
            scroll.Add(controls);
            var names = new List<string>();
            foreach (string name in Enum.GetNames(typeof(PaletteAnimationLoop.Animation)))
                names.Add(ObjectNames.NicifyVariableName(name));
            animation = new DropdownField("Animation", names, 0) { name = "animation" };
            animation.RegisterValueChangedCallback(_ => scene?.AnimationLoop.Select((PaletteAnimationLoop.Animation)animation.index));
            controls.Add(animation);
            speed = new DropdownField("Speed", new List<string>(AnimationPlaybackSpeeds.Names), 3) { name = "speed" };
            speed.RegisterValueChangedCallback(_ =>
            {
                if (scene?.AnimationLoop != null && speed.index >= 0) scene.AnimationLoop.Speed = AnimationPlaybackSpeeds.Values[speed.index];
            });
            controls.Add(speed);
            movePlayer = new Toggle("Move preview player") { name = "move-player" };
            movePlayer.RegisterValueChangedCallback(change => { if (scene?.AnimationLoop != null) scene.AnimationLoop.MovePlayer = change.newValue; });
            controls.Add(movePlayer);
            freeze = new Toggle("Freeze") { name = "freeze" };
            freeze.RegisterValueChangedCallback(change => scene?.Controls.SetFrozen(change.newValue));
            controls.Add(freeze);
            replay = new Button(() => scene?.AnimationLoop.Replay()) { text = "Replay loop", name = "replay" };
            controls.Add(replay);
            invincible = new Toggle("Invincible") { name = "invincible" };
            invincible.RegisterValueChangedCallback(change => { if (scene?.Controls != null) scene.Controls.Invincible = change.newValue; });
            controls.Add(invincible);
            controls.Add(new Button(() => scene?.Controls.ResetFleet()) { text = "Reset fleet", name = "reset" });
            controls.Add(new Label("Enemy contact") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 12 } });
            enemySettings = new VisualElement { name = "enemy-settings" };
            controls.Add(enemySettings);
            controls.Add(new Label("Player arrival") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 12 } });
            playerSettings = new VisualElement { name = "player-settings" };
            controls.Add(playerSettings);
            controls.Add(new Label("Returning tongue") { style = { unityFontStyleAndWeight = FontStyle.Bold, marginTop = 12 } });
            returnSettings = new VisualElement { name = "return-settings" };
            controls.Add(returnSettings);
            controls.Add(new HelpBox("Changes apply live during Play mode and reset when Play stops. Hold is the delay before firing; Gap follows the complete lick.", HelpBoxMessageType.Info));
            Refresh();
        }

        private void OnInspectorUpdate() => Refresh();

        private void Refresh()
        {
            if (controls == null) return;
            scene = Application.isPlaying ? FindFirstObjectByType<PaletteTestScene>() : null;
            bool ready = scene?.Session != null && scene.AnimationLoop != null;
            controls.SetEnabled(ready);
            play.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
            stop.SetEnabled(EditorApplication.isPlaying);
            status.text = ready ? scene.Controls.Frozen ? "Frozen — edit any value to preview it live." : "Playing Palette Test" :
                EditorApplication.isPlaying ? "Waiting for Palette Test. Stop Play to open the scene." : "Play the Palette Test scene to use these controls.";
            if (!ready) { Unbind(); return; }
            var loop = scene.AnimationLoop;
            animation.SetValueWithoutNotify(animation.choices[(int)loop.Selected]);
            speed.SetValueWithoutNotify(AnimationPlaybackSpeeds.Names[Mathf.Max(0, Array.IndexOf(AnimationPlaybackSpeeds.Values, loop.Speed))]);
            freeze.SetValueWithoutNotify(scene.Controls.Frozen);
            movePlayer.SetValueWithoutNotify(loop.MovePlayer);
            movePlayer.SetEnabled(loop.Selected == PaletteAnimationLoop.Animation.EnemyContact);
            invincible.SetValueWithoutNotify(scene.Controls.Invincible);
            replay.SetEnabled(loop.Active);
            var grid = scene.Session.GetComponent<EnemyGrid>();
            PlayerMovement player = null;
            foreach (var candidate in FindObjectsByType<PlayerMovement>(FindObjectsSortMode.None))
                if (candidate.gameObject.scene == scene.Session.gameObject.scene) { player = candidate; break; }
            var consume = player != null ? player.GetComponent<PlayerConsumeAnimation>() : null;
            if (grid != boundGrid)
            {
                enemySettings.Unbind(); enemySettings.Clear(); gridData?.Dispose();
                boundGrid = grid;
                gridData = new SerializedObject(grid);
                AddFields(enemySettings, gridData, "contactFeedback.", new[] { "flashSeconds", "pulseSeconds", "peakScale", "rotationDegrees", "previewHoldSeconds", "previewGapSeconds" });
            }
            if (consume != boundPlayer)
            {
                playerSettings.Unbind(); playerSettings.Clear(); playerData?.Dispose();
                boundPlayer = consume;
                playerData = consume != null ? new SerializedObject(consume) : null;
                if (playerData != null) AddFields(playerSettings, playerData, "", new[] { "peakScale", "flashSeconds", "pulseSeconds" });
            }
            var tongue = player != null ? player.Tongue : null;
            if (tongue != boundTongue)
            {
                returnSettings.Unbind(); returnSettings.Clear(); tongueData?.Dispose();
                boundTongue = tongue;
                tongueData = tongue != null ? new SerializedObject(tongue) : null;
                if (tongueData != null) AddFields(returnSettings, tongueData, "", new[] { "returnFollowDelay", "returnMovementWiggle" });
            }
        }

        private static void AddFields(VisualElement parent, SerializedObject data, string prefix, string[] names)
        {
            foreach (string name in names)
                parent.Add(new PropertyField(data.FindProperty(prefix + name)) { name = name });
            parent.Bind(data);
        }

        private void Unbind()
        {
            enemySettings?.Unbind(); playerSettings?.Unbind();
            returnSettings?.Unbind(); returnSettings?.Clear();
            enemySettings?.Clear(); playerSettings?.Clear();
            gridData?.Dispose(); playerData?.Dispose();
            tongueData?.Dispose(); tongueData = null; boundTongue = null;
            gridData = playerData = null;
            boundGrid = null; boundPlayer = null;
        }
    }
}
