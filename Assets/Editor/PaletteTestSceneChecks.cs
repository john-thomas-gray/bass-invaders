using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class PaletteTestSceneChecks
    {
        private const string Key = "CandyCruisers.PaletteTestSceneChecks";
        private static readonly string[] ProgressKeys = { GameSession.LastRunStartLevelKey, GameSession.HighestReachedLevelKey };
        private static IEnumerator checks;
        private static double deadline;

        static PaletteTestSceneChecks() => EditorApplication.update += Poll;
        public static void Run() => RunDesktop();
        public static void RunDesktop() => Begin(false);
        public static void RunPhone() => Begin(true);
        public static void RunLoopsDesktop() => Begin(false, true);
        public static void RunLoopsPhone() => Begin(true, true);
        public static void RunWindowControls() => Begin(false, true, true);

        private static void Begin(bool phone, bool loopsOnly = false, bool windowOnly = false)
        {
            foreach (var key in ProgressKeys) SessionState.SetInt(Key + key, PlayerPrefs.GetInt(key, -1));
            EditorSceneManager.OpenScene(PaletteTestScene.ScenePath);
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            foreach (var existing in Resources.FindObjectsOfTypeAll(type)) ((EditorWindow)existing).Close();
            var window = (EditorWindow)ScriptableObject.CreateInstance(type);
            window.ShowUtility();
            window.position = new Rect(40, 40, phone ? 440 : 960, phone ? 900 : 640);
            window.Focus();
            SessionState.SetBool(Key + ".Phone", phone);
            SessionState.SetBool(Key + ".LoopsOnly", loopsOnly);
            SessionState.SetBool(Key + ".WindowOnly", windowOnly);
            SessionState.SetBool(Key, true);
            EditorApplication.delayCall += () =>
            {
                var settings = Resources.Load<GamePaletteSettings>(nameof(GamePaletteSettings));
                if (settings == null || Selection.activeObject != settings)
                {
                    Debug.LogError("Opening the palette scene did not select the settings asset");
                    EditorApplication.Exit(1);
                    return;
                }
                // Play mode must recover even if the script was selected in the Project tab.
                Selection.activeObject = MonoScript.FromScriptableObject(settings);
                EditorApplication.EnterPlaymode();
            };
        }

        private static void Poll()
        {
            if (!SessionState.GetBool(Key, false) || !EditorApplication.isPlaying) return;
            int result = 0;
            try
            {
                if (checks == null)
                {
                    deadline = EditorApplication.timeSinceStartup + 90;
                    checks = Exercise(SessionState.GetBool(Key + ".Phone", false));
                }
                Check(EditorApplication.timeSinceStartup < deadline, "Timed out waiting for the palette scene");
                if (checks.MoveNext()) return;
            }
            catch (Exception error) { Debug.LogException(error); result = 1; }
            (checks as IDisposable)?.Dispose();
            foreach (var key in ProgressKeys)
            {
                int previous = SessionState.GetInt(Key + key, -1);
                if (PlayerPrefs.GetInt(key, -1) == previous) continue;
                if (previous == -1) PlayerPrefs.DeleteKey(key);
                else PlayerPrefs.SetInt(key, previous);
                PlayerPrefs.Save();
                Debug.LogError("Palette test changed saved progression: " + key);
                result = 1;
            }
            SessionState.SetBool(Key, false);
            if (result == 0) Debug.Log(SessionState.GetBool(Key + ".LoopsOnly", false)
                ? "Palette animation loop checks passed: dropdown, shooting, warp, enemy contact, live tuning, freeze, safe areas, resets and cleanup."
                : "Palette scene checks passed: Inspector selection, hue linking, advanced color, shared effect channels, live recoloring, flicker, squash and stretch, shake, tongue wiggle, isolated animation dropdown and loops, level 9, freeze, invincibility, unlimited lives, manual and ground resets.");
            EditorApplication.Exit(result);
        }

        private static IEnumerator Exercise(bool phone)
        {
            bool previousBackground = Application.runInBackground;
            int previousRate = Application.targetFrameRate;
            bool previousMobile = GameSession.ForceMobileMenuForTests;
            bool previousNotch = GameplayFraming.ForceIphoneNotchOffsetForTests;
            var sceneChecks = ExerciseScene(phone);
            try
            {
                while (sceneChecks.MoveNext()) yield return null;
            }
            finally
            {
                (sceneChecks as IDisposable)?.Dispose();
                Application.runInBackground = previousBackground;
                Application.targetFrameRate = previousRate;
                GameSession.ForceMobileMenuForTests = previousMobile;
                GameplayFraming.ForceIphoneNotchOffsetForTests = previousNotch;
            }
        }

        private static IEnumerator ExerciseScene(bool phone)
        {
            Application.runInBackground = true;
            Application.targetFrameRate = phone ? 30 : 60;
            GameSession.ForceMobileMenuForTests = phone;
            GameplayFraming.ForceIphoneNotchOffsetForTests = phone;
            PaletteTestScene scene;
            while ((scene = UnityEngine.Object.FindFirstObjectByType<PaletteTestScene>()) == null || scene.Session == null)
                yield return null;
            var session = scene.Session;
            var grid = session.GetComponent<EnemyGrid>();
            while (session.State != GameSession.RunState.Playing || grid.Formation.FormationMoving || grid.Model.Count == 0)
                yield return null;
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            var settings = Resources.Load<GamePaletteSettings>(nameof(GamePaletteSettings));
            Check(Selection.activeObject == settings, "Play selects the palette asset after loading Gameplay");
            var originalSettings = EditorJsonUtility.ToJson(settings);
            bool wasDirty = EditorUtility.IsDirty(settings);
            var controls = scene.Controls;
            if (SessionState.GetBool(Key + ".WindowOnly", false))
            {
                foreach (var frame in ExerciseWindowControls(scene)) yield return frame;
                yield break;
            }
            var level = RunProgress.MenuLevelFromNumber(9);
            Check(session.Progress.Level == level && GamePalette.Colors.All(color => grid.Model.ColorCount(color) > 0),
                "Regular level 9 opens with all six colors");
            var layout = controls.Current;
            if (SessionState.GetBool(Key + ".LoopsOnly", false))
            {
                controls.TryActivate(layout.Freeze.center);
                foreach (var frame in ExerciseAnimationLoops(scene, phone)) yield return frame;
                yield break;
            }
            Check(!layout.ResetFleet.Overlaps(layout.Freeze) && !layout.ResetFleet.Overlaps(layout.Invincibility) &&
                (layout.ResetFleet.yMax <= layout.Gameplay.yMin ||
                 layout.ResetFleet.xMin >= layout.Gameplay.center.x + layout.Gameplay.height * 3.2f / 12f),
                "Reset Fleet is outside the playfield and separate from both toggles");
            Check(Vector2.Distance(Camera.main.pixelRect.min, layout.Gameplay.min) < 2 &&
                Vector2.Distance(Camera.main.pixelRect.max, layout.Gameplay.max) < 2,
                $"Camera fits the available playfield. Camera {Camera.main.pixelRect}, playfield {layout.Gameplay}, screen {Screen.width}x{Screen.height}, safe {Screen.safeArea}");
            Check(controls.TryActivate(layout.Freeze.center) && controls.Frozen && session.IsPaused && Time.timeScale == 0,
                "Freeze stops gameplay");
            bool initial = controls.Invincible;
            foreach (bool expected in new[] { !initial, initial })
                Check(controls.TryActivate(layout.Invincibility.center) && controls.Invincible == expected &&
                    DeveloperOptions.PlayerInvincible == expected && controls.Frozen, "Invincibility toggles while frozen");
            var origin = grid.transform.position;
            var revision = grid.Model.Revision;
            var elapsed = session.ElapsedRoundSeconds;
            var enemies = grid.GetComponentsInChildren<GridEnemy>();
            var orange = enemies.First(enemy => enemy.Color == EnemyColor.Orange);
            var savedOrange = GamePalette.StaticColor(EnemyColor.Orange, PaletteCategory.Enemy);
            Directory.CreateDirectory("TestResults");
            ScreenCapture.CaptureScreenshot("TestResults/palette-test-" + (phone ? "phone" : "desktop") + ".png");
            double hold = EditorApplication.timeSinceStartup + .4;
            while (EditorApplication.timeSinceStartup < hold) yield return null;

            var inspector = (EditorWindow)ScriptableObject.CreateInstance(typeof(EditorWindow).Assembly.GetType("UnityEditor.InspectorWindow"));
            try
            {
                // Bind both Inspectors and their Undo records to a disposable test palette.
                using var testPalette = new PaletteCheckSettings();
                var temporary = GamePalette.EditorSettings;
                Check(temporary != settings && !EditorUtility.IsPersistent(temporary), "Test settings stay in memory");
                Selection.activeObject = temporary;
                inspector.ShowUtility();
                inspector.position = new Rect(40, 40, 240, 540);
                using var serialized = new SerializedObject(temporary);
                int opened = Time.frameCount;
                while (Time.frameCount < opened + 5) yield return null;
                var sliders = PaletteSliders(inspector);
                var global = inspector.rootVisualElement.Q<Foldout>("Global Palette");
                Check(global.Q<Toggle>("flicker") == null && global.Q<Toggle>("squash") == null &&
                    global.Q<Toggle>("shake") == null && global.Q<Toggle>("wiggle") == null &&
                    global.Q<DropdownField>("advancedColorChannel")?.index == 0,
                    "Global adjustments can subscribe to advanced color independently of timed effects");
                foreach (var category in GamePalette.Categories)
                {
                    var section = inspector.rootVisualElement.Q<Foldout>(ObjectNames.NicifyVariableName(category.ToString()));
                    bool shot = category == PaletteCategory.PlayerShot;
                    int effects = shot ? 4 : 3;
                    Check(section != null && section.Q<Button>("reset") != null &&
                        section.Query<PropertyField>().ToList().Count == (shot ? 21 : 12) &&
                        (section.Q("tongue") != null) == shot &&
                        section.Query<Toggle>().ToList().Any(t => t.label == "Link Hue to Global") &&
                        section.Q<DropdownField>("colorChannel")?.index == 0 && section.Q<DropdownField>("flickerChannel")?.index == 0 &&
                        section.Q<DropdownField>("squashChannel")?.index == 0 && section.Q("localFlicker").Q<ColorField>() == null &&
                        section.Q<Foldout>("advancedColor")?.value == false && section.Q<DropdownField>("advancedColorChannel")?.index == 0 &&
                        section.Q<DropdownField>("shakeChannel")?.index == 0 && section.Q<Toggle>("shake")?.value == false &&
                        section.Q<CurveField>("curve") != null &&
                        section.Q<Toggle>("flicker")?.value == false && section.Q<Toggle>("squash")?.value == false &&
                        (section.Q<DropdownField>("wiggleChannel") != null) == shot &&
                        (section.Q<Toggle>("wiggle") != null) == shot &&
                        section.Query<EnumField>("timing").ToList().Count == effects &&
                        section.Query<EnumField>("beatLength").ToList().Count == effects,
                        category + " offers its own effects and reset, with tongue controls limited to Player Shot");
                }
                foreach (var frame in ExerciseAdvancedColor(inspector)) yield return frame;
                sliders[0].value = 25;
                sliders[1].value = .75f;
                sliders[2].value = .8f;
                var playerSection = inspector.rootVisualElement.Q<Foldout>("Player");
                playerSection.value = true;
                int expanded = Time.frameCount;
                while (Time.frameCount < expanded + 5) yield return null;
                var local = PaletteSliders(inspector, "Player");
                var toggle = playerSection.Query<Toggle>().ToList().First(t => t.label == "Link Hue to Global");
                var flicker = playerSection.Q<Toggle>("flicker");
                var playerFlicker = playerSection.Q("localFlicker");
                var playerSquash = playerSection.Q("localSquash");
                var timing = playerFlicker.Q<EnumField>("timing");
                var beatLength = playerFlicker.Q<EnumField>("beatLength");
                var milliseconds = local[3];
                var peakSaturation = local[4];
                var peakValue = local[5];
                Check(toggle.value && !local[0].enabledInHierarchy && !flicker.value &&
                    local.Skip(3).All(s => !s.enabledInHierarchy) && !timing.enabledInHierarchy &&
                    milliseconds.lowValue == 0 && milliseconds.highValue == 5000 &&
                    milliseconds.value == FlickerSettings.DefaultMilliseconds && ShowsTiming(playerFlicker, FlickerTiming.Milliseconds) &&
                    local.Skip(4).Take(2).All(s => s.lowValue == 0 && s.highValue == 2) &&
                    ShowsTiming(playerSquash, FlickerTiming.Milliseconds) && local[6].value == FlickerSettings.DefaultMilliseconds &&
                    local.Skip(7).Take(2).All(s => s.lowValue == 0 && s.highValue == .6f) &&
                    local.Skip(10).All(s => s.lowValue == 0 && s.highValue == .5f),
                    "The narrow Inspector starts with linked hue and disabled timing, peak and deformation sliders");
                var before = orange.Visuals.Body.color;
                var key = player.Combat.Colors.ReadyColor.Value;
                var rawPlayer = GamePalette.Get(key, PaletteCategory.Original);
                var linkedPlayer = GamePalette.AdjustColor(rawPlayer, 25, .75f, .8f);
                Check(player.Combat.DisplayColor == linkedPlayer, "Linked player follows the global palette");
                toggle.value = false;
                int unlinked = Time.frameCount;
                while (Time.frameCount < unlinked + 5) yield return null;
                Check(local[0].enabledInHierarchy, "Unlinking enables the local hue slider");
                var textTint = session.Hud.GameplayTextColor;
                var barTint = session.Hud.ProgressBarColor;
                local[0].value = 90;
                local[1].value = .5f;
                local[2].value = .75f;
                int edited = Time.frameCount;
                while (Time.frameCount < edited + 3) yield return null;
                var steady = GamePalette.AdjustColor(rawPlayer, 90, .375f, .6f);
                Check(player.Combat.DisplayColor == steady && orange.Visuals.Body.color == before &&
                    textTint == session.Hud.GameplayTextColor && barTint == session.Hud.ProgressBarColor,
                    "Editing Player leaves enemies, text and bars independent while frozen");
                flicker.value = true;
                double enableDeadline = EditorApplication.timeSinceStartup + 1;
                while ((!timing.enabledInHierarchy || local.Skip(3).Take(3).Any(s => !s.enabledInHierarchy)) &&
                    EditorApplication.timeSinceStartup < enableDeadline) yield return null;
                Check(local.Skip(3).Take(3).All(s => s.enabledInHierarchy) && timing.enabledInHierarchy &&
                    local.Skip(6).All(s => !s.enabledInHierarchy), "Flicker enables only its timing and peak controls: " +
                    string.Join(", ", local.Select((slider, index) => index + " " + slider.label + "=" + slider.enabledInHierarchy)) +
                    ", timing=" + timing.enabledInHierarchy);
                milliseconds.value = 500;
                timing.value = FlickerTiming.BPM;
                int synced = Time.frameCount;
                while (Time.frameCount < synced + 5) yield return null;
                Check(ShowsTiming(playerFlicker, FlickerTiming.BPM) && beatLength.enabledInHierarchy &&
                    (FlickerBeatLength)beatLength.value == FlickerBeatLength.One,
                    "BPM replaces the millisecond slider with one beat per cycle");
                beatLength.value = FlickerBeatLength.Quarter;
                timing.value = FlickerTiming.Milliseconds;
                int switched = Time.frameCount;
                while (Time.frameCount < switched + 5) yield return null;
                Check(ShowsTiming(playerFlicker, FlickerTiming.Milliseconds) && milliseconds.value == 500 &&
                    (FlickerBeatLength)beatLength.value == FlickerBeatLength.Quarter,
                    "Switching back restores the 500 millisecond cycle and retains the beat subdivision");
                peakSaturation.value = 1;
                peakValue.value = 0;
                int applied = Time.frameCount;
                while (Time.frameCount < applied + 4) yield return null;
                float dimmest = 1, brightest = 0;
                double end = Time.unscaledTimeAsDouble + .8;
                while (Time.unscaledTimeAsDouble < end)
                {
                    var visible = player.Combat.DisplayColor;
                    Check(visible.a == steady.a && GamePalette.StaticColor(key, PaletteCategory.Player) == steady &&
                        orange.Visuals.Body.color == before && textTint == session.Hud.GameplayTextColor &&
                        barTint == session.Hud.ProgressBarColor, "Flicker preserves opacity and other categories");
                    dimmest = Mathf.Min(dimmest, visible.maxColorComponent);
                    brightest = Mathf.Max(brightest, visible.maxColorComponent);
                    yield return null;
                }
                Check(dimmest < .25f * steady.maxColorComponent && brightest > .75f * steady.maxColorComponent &&
                    controls.Frozen && Time.timeScale == 0, $"Player flickers while frozen, range {dimmest}–{brightest}");
                flicker.value = false;
                int disabled = Time.frameCount;
                while (Time.frameCount < disabled + 5) yield return null;
                Check(local.Skip(3).All(s => !s.enabledInHierarchy) && player.Combat.DisplayColor == steady &&
                    peakSaturation.value == 1 && peakValue.value == 0 && milliseconds.value == 500 && !timing.enabledInHierarchy,
                    "Disabling flicker keeps its settings and restores the steady tint");
                var visual = player.GetComponent<CharacterVisuals>();
                var effect = player.gameObject.AddComponent<TextureFlicker>();
                foreach (var frame in ExerciseComponent(inspector, effect, player, orange, linkedPlayer)) yield return frame;
                foreach (var frame in ExerciseSquashComponent(inspector)) yield return frame;
                foreach (var frame in ExerciseWiggle(inspector)) yield return frame;
                foreach (var frame in ExerciseShake(inspector)) yield return frame;
                Check(!toggle.value && local[0].value == 90 && local[1].value == .5f && local[2].value == .75f &&
                    !flicker.value && milliseconds.value == 500 && peakSaturation.value == 1 && peakValue.value == 0 &&
                    (FlickerBeatLength)beatLength.value == FlickerBeatLength.Quarter && player.Combat.DisplayColor == steady,
                    "Unsubscribing restores the player's independent color and stored flicker settings");
                effect.duration = 0;
                effect.flicker.peakSaturation = .25f;
                effect.flicker.peakValue = 1.5f;
                visual.Fired.AddListener(effect.BeginFlicker);
                visual.AnimationFinished.AddListener(effect.EndFlicker);
                Check(!effect.IsFlickering, "Object flicker waits for its event");
                visual.Fire(key);
                var block = new MaterialPropertyBlock();
                double started = Time.unscaledTimeAsDouble;
                while (Time.unscaledTimeAsDouble < started + .4) yield return null;
                visual.Body.GetPropertyBlock(block, 0);
                var sample = block.GetVector("_TextureFlicker");
                Check(effect.IsFlickering && sample.x >= .25f && sample.x < .5f && sample.y > 1.3f && sample.y <= 1.5f &&
                    Mathf.Abs((1 - sample.x) / .75f - (sample.y - 1) / .5f) < .001f &&
                    player.Combat.DisplayColor == steady && orange.Visuals.Body.color == before,
                    $"Firing samples relative saturation and value on the player alone. Shader values {sample}");
                visual.OnAnimationFinished();
                visual.Body.GetPropertyBlock(block, 0);
                Check(!effect.IsFlickering && block.isEmpty, "Animation end clears the event flicker");
                visual.Fired.RemoveListener(effect.BeginFlicker);
                visual.AnimationFinished.RemoveListener(effect.EndFlicker);
                flicker.value = true;
                int reenabled = Time.frameCount;
                while (Time.frameCount < reenabled + 3) yield return null;
                timing.value = FlickerTiming.BPM;
                int resynced = Time.frameCount;
                while (Time.frameCount < resynced + 5) yield return null;
                Check(ShowsTiming(playerFlicker, FlickerTiming.BPM) && (FlickerBeatLength)beatLength.value == FlickerBeatLength.Quarter,
                    "Reopening BPM retains the chosen subdivision");
                var music = player.Music;
                var oldTime = music.PreviewTime;
                float oldTempo = music.PreviewTempo;
                try
                {
                    // Start the object event halfway between pulses, then seek and change tempo.
                    effect.flicker.timing = FlickerTiming.BPM;
                    effect.flicker.beatLength = FlickerBeatLength.Quarter;
                    effect.BeginFlicker();
                    foreach (float tempo in new[] { 120f, 90f })
                    foreach (bool peak in new[] { false, true })
                    {
                        music.PreviewTempo = tempo;
                        music.PreviewTime = (peak ? 1.25f : 1.125f) * 60 / tempo;
                        int moved = Time.frameCount;
                        while (Time.frameCount < moved + 3) yield return null;
                        visual.Body.GetPropertyBlock(block, 0);
                        var pulse = block.GetVector("_TextureFlicker");
                        Check(player.Combat.DisplayColor == (peak ? Color.black : steady) &&
                            Mathf.Abs(pulse.x - (peak ? .25f : 1)) < .001f && Mathf.Abs(pulse.y - (peak ? 1.5f : 1)) < .001f,
                            $"Category and object follow the song together at {tempo} BPM, peak {peak}");
                    }
                }
                finally
                {
                    effect.EndFlicker();
                    UnityEngine.Object.Destroy(effect);
                    music.PreviewTime = oldTime;
                    music.PreviewTempo = oldTempo;
                }
                ResetSection(playerSection);
                int reset = Time.frameCount;
                while (Time.frameCount < reset + 6 || !toggle.value && Time.frameCount < reset + 40) yield return null;
                Check(toggle.value && !local[0].enabledInHierarchy && local[0].value == 0 &&
                    local[1].value == 1 && local[2].value == 1 && !flicker.value && !timing.enabledInHierarchy &&
                    ShowsTiming(playerFlicker, FlickerTiming.Milliseconds) && milliseconds.value == FlickerSettings.DefaultMilliseconds &&
                    (FlickerBeatLength)beatLength.value == FlickerBeatLength.One &&
                    peakSaturation.value == FlickerSettings.DefaultPeakSaturation && peakValue.value == FlickerSettings.DefaultPeakValue &&
                    playerSection.Q<DropdownField>("squashChannel").index == 0 && !playerSquash.Q<Toggle>("squash").value &&
                    ShowsTiming(playerSquash, FlickerTiming.Milliseconds) && local[6].value == FlickerSettings.DefaultMilliseconds &&
                    local[7].value == SquashStretchSettings.DefaultSquash && local[8].value == SquashStretchSettings.DefaultStretch &&
                    local.Skip(3).All(s => !s.enabledInHierarchy) &&
                    player.Combat.DisplayColor == linkedPlayer && orange.Visuals.Body.color == before,
                    $"Player Reset restores only that section and relinks the hue. Link {toggle.value}, hue enabled {local[0].enabledInHierarchy}, sliders {string.Join(", ", local.Select(s => s.value))}");
                playerSection.value = false;
                var enemyChecks = ExerciseEnemyFlicker(inspector, enemies, player, linkedPlayer);
                while (enemyChecks.MoveNext()) yield return null;
                var missile = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Missile.prefab"));
                var projectile = missile.GetComponent<EnemyMissile>();
                projectile.Suspended = true;
                projectile.SetTarget(player);
                var purple = enemies.First(e => e.Color == EnemyColor.Purple);
                var portal = SummonPortal.Create(grid, purple, new Vector2Int(0, GridModel.Rows - 1), EnemyColor.Blue);
                try
                {
                    var rift = portal.GetComponent<LineRenderer>();
                    var initialRift = rift.startColor;
                    serialized.Update();
                    var groups = serialized.FindProperty("categories");
                    foreach (var category in new[] { PaletteCategory.Missiles, PaletteCategory.Abilities, PaletteCategory.Background })
                        groups.GetArrayElementAtIndex((int)category).FindPropertyRelative("valueMultiplier").floatValue = 0;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    int tinted = Time.frameCount;
                    while (Time.frameCount < tinted + 3) yield return null;
                    Check(rift.startColor == initialRift && initialRift.maxColorComponent > 0,
                        "Abilities edits leave the warp portal unchanged");
                    groups.GetArrayElementAtIndex((int)PaletteCategory.Warp).FindPropertyRelative("valueMultiplier").floatValue = 0;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    tinted = Time.frameCount;
                    while (Time.frameCount < tinted + 3) yield return null;
                    Check(missile.GetComponent<SpriteRenderer>().color == Color.black &&
                        rift.startColor.maxColorComponent < .01f && rift.startColor.a > 0 &&
                        Camera.main.GetComponent<GameplayFraming>().Background.BackgroundTint == Color.black &&
                        orange.Visuals.Body.color == before, "Frozen missiles, portals and background accept independent edits");
                }
                finally
                {
                    UnityEngine.Object.Destroy(missile);
                    UnityEngine.Object.Destroy(portal.gameObject);
                }
                // Exercise the actual bound controls, including their deferred refresh.
                sliders[2].value = 0;
                // Several editor polls can run before a single game frame.
                int changed = Time.frameCount;
                while (Time.frameCount < changed + 2) yield return null;
                Check(orange.Visuals.Body.color != before && orange.Visuals.Body.color == GamePalette.Get(EnemyColor.Orange) &&
                    player.Combat.DisplayColor == orange.Visuals.Body.color,
                    $"Frozen player and enemy receive the edited tint. Before {before}, now {orange.Visuals.Body.color}, player {player.Combat.DisplayColor}, palette {GamePalette.Get(EnemyColor.Orange)}");
                Check(session.ElapsedRoundSeconds == elapsed && grid.Model.Revision == revision && grid.transform.position == origin,
                    "The simulation stays still during the edit");
                var frozenPlan = grid.Fleet.ActivePlan;
                var palette = GamePalette.Colors.Select(GamePalette.Get).ToArray();
                Check(controls.TryActivate(layout.ResetFleet.center) && controls.Frozen && session.IsPaused &&
                    Time.timeScale == 0 && grid.Fleet.ActivePlan == frozenPlan && !grid.Formation.FormationMoving &&
                    grid.Model.Count == frozenPlan.OccupiedColors().Length && !orange.gameObject.activeSelf,
                    "Reset replaces the fleet immediately and stays frozen");
                enemies = grid.GetComponentsInChildren<GridEnemy>();
                orange = enemies.First(enemy => enemy.Color == EnemyColor.Orange);
                Check(GamePalette.Colors.Select(GamePalette.Get).SequenceEqual(palette) &&
                    orange.Visuals.Body.color == GamePalette.Get(EnemyColor.Orange),
                    "Reset keeps the edited colors on the new enemies");
                Selection.activeGameObject = scene.gameObject;
                int selected = Time.frameCount;
                while (Time.frameCount < selected + 5) yield return null;
                var embedded = PaletteSliders(inspector);
                Check(embedded[0].value == 25 && embedded[1].value == .75f && embedded[2].value == 0,
                    "The Palette Test object displays the shared palette");
                Check(EditorApplication.ExecuteMenuItem("Candy Cruisers/Palette Settings") && Selection.activeObject == temporary,
                    "The menu reselects the active test palette");
            }
            finally
            {
                inspector.Close();
                Selection.activeObject = settings;
            }
            int restored = Time.frameCount;
            while (Time.frameCount < restored + 2) yield return null;
            Check(GamePalette.EditorSettings == settings && EditorJsonUtility.ToJson(settings) == originalSettings &&
                EditorUtility.IsDirty(settings) == wasDirty && GamePalette.StaticColor(EnemyColor.Orange, PaletteCategory.Enemy) == savedOrange,
                "The original palette, including unsaved edits, is unchanged");
            foreach (var frame in ExerciseAnimationLoops(scene, phone)) yield return frame;
            Check(controls.TryActivate(layout.Freeze.center) && !controls.Frozen && !session.IsPaused && Time.timeScale > 0,
                "Unfreeze resumes gameplay");
            Check(controls.TryActivate(layout.Invincibility.center) && controls.Invincible && !player.Survival.Hit(true),
                "An invincible player rejects a hit");
            session.Progress.RegisterClear(1, false);
            int lives = player.Survival.Lives;
            long score = session.Progress.Score;
            var plan = grid.Fleet.ActivePlan;
            var spawner = grid.GetComponent<EnemyRowSpawner>();
            Check(spawner.TryAdvance(true) && controls.TryActivate(layout.ResetFleet.center) &&
                controls.Invincible && !controls.Frozen && !session.IsPaused, "Reset during descent preserves the toggles");
            while (orange != null || grid.Formation.FormationMoving) yield return null;
            Check(enemies.All(enemy => enemy == null) && grid.Fleet.ActivePlan == plan &&
                grid.Model.Count == plan.OccupiedColors().Length && session.Progress.Level == level &&
                player.Survival.Lives == lives && session.Progress.Score == score && session.Progress.ClearedFleets == 0,
                "Manual reset replays the formation and preserves progress");
            enemies = grid.GetComponentsInChildren<GridEnemy>();
            orange = enemies.First(enemy => enemy.Color == EnemyColor.Orange);
            Check(controls.TryActivate(layout.Invincibility.center) && !controls.Invincible,
                "The bottom-row rule works without invincibility");
            for (int row = 0; row < GridModel.Rows && grid.Model.CanDescend; row++)
            {
                Check(spawner.TryAdvance(true), "Advance toward the bottom row");
                grid.Formation.FinishFormationMotion();
            }
            Check(!grid.Model.CanDescend, "Enemies landed at the bottom");
            while (orange != null || session.State != GameSession.RunState.Playing ||
                grid.Formation.FormationMoving || grid.Model.Count == 0) yield return null;
            Check(enemies.All(enemy => enemy == null) && grid.Fleet.ActivePlan == plan && grid.Model.CanDescend &&
                session.Progress.Level == level && player.Survival.Lives == lives && session.Progress.Score == score &&
                session.Progress.ClearedFleets == 0, "Ground reset replaces the fleet without changing progress or lives");

            var survival = player.Survival;
            Check(survival.ExtraLives == 2 && survival.Hit(), "Palette Test starts with two normal spares");
            survival.TickSurvival(PlayerLifeIcons.Duration + 2);
            Check(survival.ExtraLives == 1, "The first spent spare stays spent");
            for (int loss = 0; loss < 3; loss++)
            {
                Check(survival.Hit() && survival.LifeIcons.ConsumedSlot == 0 && survival.ExtraLives == 0,
                    "The final spare leaves its slot");
                survival.TickSurvival(PlayerLifeIcons.ApexSeconds);
                Check(survival.ReplacementFalling && survival.ExtraLives == 0 && !survival.Hit(true),
                    "The last spare stays protected and its slot stays empty during the fall");
                if (loss == 0)
                {
                    Check(controls.TryActivate(layout.Freeze.center) && controls.Frozen, "Freeze mid-jump");
                    survival.TickSurvival(PlayerLifeIcons.Duration);
                    Check(survival.ReplacementFalling && survival.ExtraLives == 0, "Freeze delays replenishment");
                    Check(controls.TryActivate(layout.Freeze.center) && !controls.Frozen, "Resume mid-jump");
                }
                survival.TickSurvival(PlayerLifeIcons.Duration - PlayerLifeIcons.ApexSeconds);
                Check(survival.Alive && survival.RespawnProtectionActive && survival.ExtraLives == 1 &&
                    !survival.LifeIcons.Active && !survival.LifeIcons.Gain.Active && session.State == GameSession.RunState.Playing,
                    "Landing restores exactly one spare without starting a reward or ending the run");
                survival.TickSurvival(2);
            }
        }

        private static bool ShowsTiming(VisualElement section, FlickerTiming timing)
        {
            bool synced = timing == FlickerTiming.BPM;
            var mode = section.Q<EnumField>("timing");
            var beats = section.Q("beatLengthControl");
            var milliseconds = section.Q("millisecondsControl");
            return mode != null && (FlickerTiming)mode.value == timing && mode.worldBound.width > 80 &&
                (beats.resolvedStyle.display == DisplayStyle.Flex) == synced &&
                (milliseconds.resolvedStyle.display == DisplayStyle.Flex) != synced &&
                (synced ? section.Q<EnumField>("beatLength").worldBound.width : milliseconds.worldBound.width) > 80;
        }

        private static InspectorElement AttachComponent(EditorWindow inspector, MonoBehaviour effect)
        {
            var component = new InspectorElement(effect);
            component.style.position = Position.Absolute;
            component.style.width = 220;
            inspector.rootVisualElement.Add(component);
            return component;
        }

        private static IEnumerable ExerciseComponentTiming(InspectorElement component,
            Func<TimedEffectSettings> settings, string title, float milliseconds = TimedEffectSettings.DefaultMilliseconds)
        {
            int opened = Time.frameCount;
            while (Time.frameCount < opened + 5) yield return null;
            Check(ShowsTiming(component, FlickerTiming.Milliseconds), title + " starts in milliseconds");
            var timing = component.Q<EnumField>("timing");
            var beats = component.Q<EnumField>("beatLength");
            timing.value = FlickerTiming.BPM;
            int switched = Time.frameCount;
            while (Time.frameCount < switched + 5) yield return null;
            Check(ShowsTiming(component, FlickerTiming.BPM) && settings().timing == FlickerTiming.BPM,
                title + " exposes beat timing in its Inspector");
            foreach (FlickerBeatLength length in Enum.GetValues(typeof(FlickerBeatLength)))
            {
                beats.value = length;
                int changed = Time.frameCount;
                while (Time.frameCount < changed + 2) yield return null;
                Check(settings().beatLength == length, title + " accepts the beat length " + length);
            }
            beats.value = FlickerBeatLength.One;
            timing.value = FlickerTiming.Milliseconds;
            int restored = Time.frameCount;
            while (Time.frameCount < restored + 5) yield return null;
            Check(ShowsTiming(component, FlickerTiming.Milliseconds) && settings().timing == FlickerTiming.Milliseconds &&
                settings().milliseconds == milliseconds && settings().beatLength == FlickerBeatLength.One,
                title + " keeps its millisecond setting when switching units");
        }

        private static IEnumerable ExerciseAdvancedColor(EditorWindow inspector)
        {
            var root = inspector.rootVisualElement;
            var global = root.Q<Foldout>("Global Palette").Q<Foldout>("advancedColor");
            var enemy = root.Q<Foldout>("Enemy");
            var local = enemy.Q<Foldout>("advancedColor");
            var channels = root.Q<Foldout>("Effect Channels");
            var channel = channels.Q<Foldout>("channel1");
            var shared = channel.Q<Foldout>("advancedColor");
            var globalSource = global.Q<DropdownField>("advancedColorChannel");
            var source = local.Q<DropdownField>("advancedColorChannel");
            Slider Opacity(Foldout group) => group.Q<PropertyField>("opacity").Q<Slider>();
            Color Orange(PaletteCategory category) => GamePalette.StaticColor(EnemyColor.Orange, category);
            enemy.value = global.value = local.value = true;
            int opened = Time.frameCount;
            while (Time.frameCount < opened + 8) yield return null;
            Check(new[] { "contrast", "vibrance", "gamma", "temperature", "tint", "blackLevel", "whiteLevel",
                    "opacity", "emission", "bloom", "shadowStrength", "highlightStrength" }
                .All(name => local.Q<PropertyField>(name)?.Q<Slider>()?.worldBound.width > 80) &&
                local.Q<PropertyField>("quantization")?.Q<SliderInt>() != null && local.Q<ColorField>("shadowTint") != null &&
                local.Q<ColorField>("highlightTint") != null && local.Q<Toggle>("preserveWhites") != null &&
                local.Q<Toggle>("preserveBlacks") != null && GamePalette.Colors.All(key =>
                    BoundSliders(local.Q<Foldout>(key.ToString())).Length == 3),
                "Advanced Color has usable sliders, shadow and highlight tints, protection and six color adjustments");
            var orange = local.Q<Foldout>("Orange");
            orange.value = true;
            var replace = orange.Q<Toggle>("replace");
            var replacement = orange.Q<ColorField>("replacement");
            var original = Orange(PaletteCategory.Enemy);
            Check(!replacement.enabledInHierarchy && replacement.value == original, "Orange starts with the authored swatch");
            replace.value = true;
            Opacity(global).value = Opacity(local).value = .5f;
            int changed = Time.frameCount;
            while (Time.frameCount < changed + 5) yield return null;
            replacement.value = Color.green;
            int replaced = Time.frameCount;
            while (Time.frameCount < replaced + 5) yield return null;
            var adjusted = Orange(PaletteCategory.Enemy);
            Check(replacement.enabledInHierarchy && adjusted.g > adjusted.r && adjusted.a == .25f &&
                Orange(PaletteCategory.Player).a == .5f && Orange(PaletteCategory.Player).r == original.r,
                "Enemy replacement and local opacity stack with global opacity while frozen");

            source.index = 1;
            Submit(local.Q<Button>("editAdvancedColorChannel"));
            int editing = Time.frameCount;
            while (Time.frameCount < editing + 8) yield return null;
            Check(channels.value && channel.value && shared.value && shared.Q<DropdownField>("advancedColorChannel") == null &&
                local.Q("localAdvancedColor").resolvedStyle.display == DisplayStyle.None &&
                enemy.Q<DropdownField>("colorChannel").index == 0, "Edit opens the shared Advanced Color group independently");
            Opacity(shared).value = .125f;
            globalSource.index = 1;
            int linked = Time.frameCount;
            while (Time.frameCount < linked + 5) yield return null;
            Check(Orange(PaletteCategory.Enemy).a == .125f && Orange(PaletteCategory.Player).a == .125f,
                "Global and category subscriptions to the same Advanced Color channel apply it once");
            globalSource.index = source.index = 0;
            int unlinked = Time.frameCount;
            while (Time.frameCount < unlinked + 5) yield return null;
            Check(Orange(PaletteCategory.Enemy) == adjusted && Opacity(shared).value == .125f,
                "Unlinking restores both advanced layers and keeps channel edits");
            globalSource.index = source.index = 1;
            int relinked = Time.frameCount;
            while (Time.frameCount < relinked + 4) yield return null;
            Submit(global.Q<Button>("resetAdvancedColor"));
            ResetSection(enemy);
            ResetSection(channel);
            int reset = Time.frameCount;
            while (Time.frameCount < reset + 8 || (source.index != 0 || globalSource.index != 0) &&
                Time.frameCount < reset + 40) yield return null;
            Check(globalSource.index == 0 && source.index == 0 && !replace.value && replacement.value == original &&
                Opacity(shared).value == 1 && Opacity(local).value == 1 && Opacity(global).value == 1 &&
                Orange(PaletteCategory.Enemy) == original,
                $"Reset restores advanced defaults. Channels {globalSource.index}, {source.index}, replace {replace.value}, " +
                $"swatch {replacement.value}, opacity {Opacity(global).value}, {Opacity(local).value}, {Opacity(shared).value}, " +
                $"live orange {Orange(PaletteCategory.Enemy)} expected {original}");
            channels.value = channel.value = shared.value = enemy.value = global.value = local.value = false;
            Debug.Log("Advanced Color Inspector checks passed.");
        }

        private static IEnumerable ExerciseTongueDimensions(EditorWindow inspector, GameObject host, Slider[] dimensions)
        {
            var tongue = host.AddComponent<TongueShot>();
            var line = host.GetComponent<LineRenderer>();
            line.forceRenderingOff = tongue.TipBulb.forceRenderingOff = true;
            var component = AttachComponent(inspector, tongue);
            try
            {
                int opened = Time.frameCount;
                while (Time.frameCount < opened + 6) yield return null;
                var direct = BoundSliders(component.Q("tongue"));
                Check(direct.Length == 3 && direct.All(slider => slider.enabledInHierarchy && slider.worldBound.width > 80) &&
                    component.Query<PropertyField>().ToList().Any(p => p.bindingPath == "extendSpeed") &&
                    component.Query<PropertyField>().ToList().Any(p => p.bindingPath == "retractSpeed"),
                    "Tongue Shot directly exposes the shared dimensions alongside its own speed controls");
                foreach (var frame in EditTongueDimensions(tongue, line, dimensions, direct)) yield return frame;
            }
            finally { component.RemoveFromHierarchy(); }
        }

        private static IEnumerable EditTongueDimensions(TongueShot tongue, LineRenderer line, Slider[] dimensions, Slider[] direct)
        {
            int updates = 0;
            tongue.MotionUpdated += () => ++updates;
            foreach (bool magic in new[] { false, true })
            {
                Check(tongue.TryFire(EnemyColor.Red, magic), "Test tongue can fire while gameplay is frozen");
                tongue.Tick(.02f);
                float length = tongue.Length;
                int before = updates;
                var controls = magic ? direct : dimensions;
                controls[0].value = magic ? .09f : .1f;
                controls[1].value = magic ? .12f : .135f;
                controls[2].value = magic ? 6.5f : 7.5f;
                int changed = Time.frameCount;
                while (Time.frameCount < changed + 8) yield return null;
                Check(direct.Select(s => s.value).SequenceEqual(dimensions.Select(s => s.value)) &&
                    dimensions[2].value == (magic ? 6.5f : 7.5f), "The palette and the Tongue Shot Inspector stay in sync");
                float multiplier = magic ? 1.2f : 1;
                Check(Time.timeScale == 0 && updates == before && tongue.Length == length &&
                    Mathf.Approximately(line.startWidth, dimensions[0].value * multiplier) &&
                    Mathf.Approximately(line.endWidth, dimensions[1].value * multiplier) &&
                    Mathf.Approximately(tongue.TipBulb.transform.localScale.x, line.endWidth * TongueShot.TipBulbWidthMultiplier) &&
                    Mathf.Approximately(tongue.RemainingReturnSeconds * tongue.ReturnSpeed, dimensions[2].value),
                    $"Live tongue edits update both widths, tip and reach without advancing a frozen shot. Magic {magic}, " +
                    $"widths {line.startWidth}, {line.endWidth}, reach {tongue.RemainingReturnSeconds * tongue.ReturnSpeed}");
                tongue.Cancel();
            }
        }

        private static IEnumerable ExerciseWiggle(EditorWindow inspector)
        {
            var shot = inspector.rootVisualElement.Q<Foldout>("Player Shot");
            var channels = inspector.rootVisualElement.Q<Foldout>("Effect Channels");
            var channel = channels.Q<Foldout>("channel1");
            var local = shot.Q("localWiggle");
            var shared = channel.Q("localWiggle");
            var dimensions = BoundSliders(shot.Q("tongue"));
            bool DefaultDimensions() => dimensions.Length == 3 &&
                dimensions[0].value == GamePaletteSettings.DefaultTongueBaseWidth &&
                dimensions[1].value == GamePaletteSettings.DefaultTongueEndWidth &&
                dimensions[2].value == GamePaletteSettings.DefaultTongueMaxLength;
            var source = shot.Q<DropdownField>("wiggleChannel");
            var host = new GameObject("Tongue wiggle Inspector check");
            var effect = host.AddComponent<TongueWiggle>();
            var component = AttachComponent(inspector, effect);
            bool Defaults(VisualElement group)
            {
                var values = BoundSliders(group);
                return group.Q<Toggle>("wiggle").value && ShowsTiming(group, FlickerTiming.Milliseconds) &&
                    (WiggleDirection)group.Q<EnumField>("direction").value == WiggleDirection.Outward &&
                    group.Q<Toggle>("pinTip").value && !group.Q<Toggle>("wiggleOnRetract").value &&
                    values.Length == 6 && values.All(s => s.enabledInHierarchy) &&
                    values[0].value == WiggleSettings.DefaultMilliseconds && values[1].value == WiggleSettings.DefaultAmplitude &&
                    values[2].value == WiggleSettings.DefaultFrequency && values[3].value == WiggleSettings.DefaultStraightenAt &&
                    values[4].value == WiggleSettings.DefaultVerticalStretch && values[5].value == WiggleSettings.DefaultDamping;
            }
            try
            {
                shot.value = false;
                GamePaletteSettingsEditor.SelectPlayerShot();
                Check(shot.value, "The animation preview shortcut opens Player Shot on an already selected palette");
                channels.value = channel.value = true;
                foreach (var frame in ExerciseComponentTiming(component, () => effect.wiggle, "Tongue Wiggle",
                    WiggleSettings.DefaultMilliseconds)) yield return frame;
                PaletteSliders(inspector, "Player Shot");
                Check(DefaultDimensions() && channel.Q("tongue") == null, "Only Player Shot offers tongue dimensions");
                var eventLocal = component.Q("localWiggle");
                var eventSource = component.Q<DropdownField>("wiggleChannel");
                Check(source.index == 0 && source.choices[1] == "Fleet pulse" && eventSource.index == 0 &&
                    Defaults(local) && Defaults(shared) && Defaults(eventLocal),
                    "Player Shot, shared channels and individual tongue events start with the outward, pinned wave");
                var sliders = BoundSliders(local);
                sliders[1].value = .32f;
                local.Q<EnumField>("direction").value = WiggleDirection.Standing;
                local.Q<Toggle>("wiggleOnRetract").value = true;
                sliders[5].value = .3f;
                shared.Q<EnumField>("timing").value = FlickerTiming.BPM;
                eventLocal.Q<Toggle>("pinTip").value = false;
                BoundSliders(eventLocal)[4].value = .4f;
                int edited = Time.frameCount;
                while (Time.frameCount < edited + 5) yield return null;
                Check(local.Q<Toggle>("wiggleOnRetract").value && sliders[5].value == .3f && ShowsTiming(shared, FlickerTiming.BPM) &&
                    ShowsTiming(local, FlickerTiming.Milliseconds) && !effect.wiggle.pinTip && effect.wiggle.verticalStretch == .4f,
                    "Retract and damping are editable, and timing and event artwork stay independent");
                source.index = eventSource.index = 1;
                int linked = Time.frameCount;
                while (Time.frameCount < linked + 5) yield return null;
                Check(effect.wiggleChannel == 1 && local.resolvedStyle.display == DisplayStyle.None &&
                    eventLocal.resolvedStyle.display == DisplayStyle.None && shot.Q<DropdownField>("squashChannel").index == 0 &&
                    shot.Q<DropdownField>("flickerChannel").index == 0 && shot.Q<DropdownField>("colorChannel").index == 0,
                    "A named channel can supply only the wiggle to the shot and event");
                Check(dimensions.All(slider => slider.enabledInHierarchy && slider.worldBound.width > 80),
                    "Tongue dimensions stay editable with a linked wiggle");
                foreach (var frame in ExerciseTongueDimensions(inspector, host, dimensions)) yield return frame;
                source.index = eventSource.index = 0;
                ResetSection(channel);
                int unlinked = Time.frameCount;
                while (Time.frameCount < unlinked + 6) yield return null;
                Check(Defaults(shared) && local.resolvedStyle.display == DisplayStyle.Flex && sliders[1].value == .32f &&
                    dimensions[0].value == .09f && dimensions[1].value == .12f && dimensions[2].value == 6.5f &&
                    (WiggleDirection)local.Q<EnumField>("direction").value == WiggleDirection.Standing &&
                    effect.wiggleChannel == 0 && !effect.wiggle.pinTip && effect.wiggle.verticalStretch == .4f,
                    "Resetting a channel preserves the stored shot and event settings");
                source.index = 1;
                int relinked = Time.frameCount;
                while (Time.frameCount < relinked + 4) yield return null;
                Check(local.resolvedStyle.display == DisplayStyle.None, "The shot has subscribed again before Reset");
                ResetSection(shot);
                int reset = Time.frameCount;
                while (Time.frameCount < reset + 6) yield return null;
                Check(source.index == 0 && local.resolvedStyle.display == DisplayStyle.Flex, "Player Shot Reset unlinks wiggle");
                Check(Defaults(local) && DefaultDimensions(), "Player Shot Reset restores the tongue dimensions and enabled wiggle defaults");
            }
            finally
            {
                shot.value = channels.value = false;
                component.RemoveFromHierarchy();
                UnityEngine.Object.Destroy(host);
            }
        }

        private static IEnumerable ExerciseShake(EditorWindow inspector)
        {
            var category = inspector.rootVisualElement.Q<Foldout>("Border");
            var channels = inspector.rootVisualElement.Q<Foldout>("Effect Channels");
            var channel = channels.Q<Foldout>("channel1");
            var local = category.Q("localShake");
            var source = category.Q<DropdownField>("shakeChannel");
            var shared = channel.Q("localShake");
            var host = new GameObject("Shake Inspector check", typeof(SpriteRenderer));
            var effect = host.AddComponent<Shake>();
            var component = AttachComponent(inspector, effect);
            bool Defaults(VisualElement group, bool enabled)
            {
                var sliders = BoundSliders(group);
                var curve = group.Q<CurveField>("curve");
                return group.Q<Toggle>("shake").value == enabled && ShowsTiming(group, FlickerTiming.Milliseconds) &&
                    sliders.Length == 3 && sliders.All(s => s.enabledInHierarchy == enabled) &&
                    sliders[0].value == ShakeSettings.DefaultMilliseconds && sliders[1].value == ShakeSettings.DefaultXRange &&
                    sliders[2].value == ShakeSettings.DefaultYRange && curve.enabledInHierarchy == enabled &&
                    curve.worldBound.width > 80 && Mathf.Approximately(curve.value.Evaluate(.25f), ShakeSettings.DefaultCurve.Evaluate(.25f));
            }
            try
            {
                category.value = channels.value = channel.value = true;
                foreach (var frame in ExerciseComponentTiming(component, () => effect.shake, "Shake",
                    ShakeSettings.DefaultMilliseconds)) yield return frame;
                var objectSettings = component.Q("localShake");
                var objectSource = component.Q<DropdownField>("shakeChannel");
                Check(source.choices[1] == "Fleet pulse" && objectSource.choices[1] == source.choices[1] &&
                    Defaults(local, false) && Defaults(shared, true) && Defaults(objectSettings, true),
                    "Shake exposes separate category, channel and object controls in a narrow Inspector");
                local.Q<Toggle>("shake").value = true;
                int enabled = Time.frameCount;
                while (Time.frameCount < enabled + 4) yield return null;
                var amounts = BoundSliders(local);
                amounts[0].value = 180;
                amounts[1].value = .3f;
                amounts[2].value = 0;
                local.Q<CurveField>("curve").value = AnimationCurve.Linear(0, 0, 1, 1);
                shared.Q<EnumField>("timing").value = FlickerTiming.BPM;
                shared.Q<CurveField>("curve").value = AnimationCurve.Linear(0, 0, 1, .5f);
                BoundSliders(objectSettings)[2].value = .35f;
                objectSettings.Q<CurveField>("curve").value = AnimationCurve.Linear(0, 0, 1, .75f);
                int edited = Time.frameCount;
                while (Time.frameCount < edited + 5) yield return null;
                Check(ShowsTiming(shared, FlickerTiming.BPM) && ShowsTiming(local, FlickerTiming.Milliseconds) &&
                    amounts.All(s => s.enabledInHierarchy) && effect.shake.yRange == .35f &&
                    Mathf.Approximately(effect.shake.curve.Evaluate(.5f), .375f), "Live shake edits keep the object and channel independent");
                source.index = objectSource.index = 1;
                int linked = Time.frameCount;
                while (Time.frameCount < linked + 5) yield return null;
                Check(effect.shakeChannel == 1 && objectSettings.resolvedStyle.display == DisplayStyle.None &&
                    local.resolvedStyle.display == DisplayStyle.None && category.Q<DropdownField>("flickerChannel").index == 0 &&
                    category.Q<DropdownField>("squashChannel").index == 0 && category.Q<DropdownField>("colorChannel").index == 0,
                    "Object and category subscribe only to shake");
                source.index = objectSource.index = 0;
                ResetSection(channel);
                int unlinked = Time.frameCount;
                while (Time.frameCount < unlinked + 6) yield return null;
                Check(Defaults(shared, true) && effect.shakeChannel == 0 && effect.shake.yRange == .35f &&
                    local.resolvedStyle.display == DisplayStyle.Flex && amounts[0].value == 180 && amounts[1].value == .3f &&
                    amounts[2].value == 0 && Mathf.Approximately(local.Q<CurveField>("curve").value.Evaluate(.25f), .25f),
                    "Channel Reset restores its curve, and unlinking preserves independent ranges and curves");
                source.index = 1;
                int relinked = Time.frameCount;
                while (Time.frameCount < relinked + 4) yield return null;
                ResetSection(category);
                int reset = Time.frameCount;
                while (Time.frameCount < reset + 6) yield return null;
                Check(source.index == 0 && Defaults(local, false), "Category Reset unlinks and disables shake");
            }
            finally
            {
                category.value = channels.value = false;
                component.RemoveFromHierarchy();
                UnityEngine.Object.Destroy(host);
            }
        }

        private static IEnumerable ExerciseSquashComponent(EditorWindow inspector)
        {
            var host = new GameObject("Squash Inspector check", typeof(SpriteRenderer));
            var effect = host.AddComponent<SquashAndStretch>();
            var component = AttachComponent(inspector, effect);
            try
            {
                foreach (var frame in ExerciseComponentTiming(component, () => effect.squash, "Squash & Stretch"))
                    yield return frame;
                var source = component.Q<DropdownField>("squashChannel");
                var local = component.Q("localSquash");
                var sliders = BoundSliders(local);
                Check(source.index == 0 && source.choices[1] == "Fleet pulse" && sliders.Length == 3,
                    "Object squash has independent timing, amount sliders and a channel selector");
                sliders[1].value = .1f;
                sliders[2].value = .4f;
                source.index = 1;
                int linked = Time.frameCount;
                while (Time.frameCount < linked + 4) yield return null;
                Check(effect.squashChannel == 1 && local.resolvedStyle.display == DisplayStyle.None,
                    "Selecting a squash channel hides local object settings");
                source.index = 0;
                int restored = Time.frameCount;
                while (Time.frameCount < restored + 4) yield return null;
                Check(effect.squashChannel == 0 && local.resolvedStyle.display == DisplayStyle.Flex &&
                    effect.squash.squashAmount == .1f && effect.squash.stretchAmount == .4f,
                    "Unlinking restores the object's stored squash and stretch amounts");
            }
            finally
            {
                component.RemoveFromHierarchy();
                UnityEngine.Object.Destroy(host);
            }
        }

        private static IEnumerable ExerciseComponent(EditorWindow inspector, TextureFlicker effect,
            PlayerMovement player, GridEnemy enemy, Color linkedPlayer)
        {
            var component = AttachComponent(inspector, effect);
            try
            {
                foreach (var frame in ExerciseComponentTiming(component, () => effect.flicker, "Texture Flicker"))
                    yield return frame;
                var source = component.Q<DropdownField>("flickerChannel");
                Check(source != null && source.index == 0 && source.value == "Independent",
                    "Texture Flicker exposes its own independent channel selector");
                foreach (var frame in ExerciseChannels(inspector, source, effect, player, enemy, linkedPlayer)) yield return frame;
            }
            finally { component.RemoveFromHierarchy(); }
        }

        private static IEnumerable ExerciseChannels(EditorWindow inspector, DropdownField componentChannel,
            TextureFlicker effect, PlayerMovement player, GridEnemy enemy, Color linkedPlayer)
        {
            var root = inspector.rootVisualElement;
            var channels = root.Q<Foldout>("Effect Channels");
            var sections = new[] { "Enemy", "Player", "Background" }.Select(name => root.Q<Foldout>(name)).ToArray();
            var sources = sections.Select(section => section.Q<DropdownField>("flickerChannel")).ToArray();
            var playerColor = sections[1].Q<DropdownField>("colorChannel");
            Check(channels != null && channels.Q<Foldout>("channel1") != null &&
                sources.All(field => field.choices.Count == 2 && field.value == "Independent"),
                "Every category can subscribe to the default channel");
            channels.value = true;
            foreach (var section in sections) section.value = true;
            int opened = Time.frameCount;
            while (Time.frameCount < opened + 5) yield return null;
            Submit(channels.Q<Button>("addChannel"));
            int added = Time.frameCount;
            while (Time.frameCount < added + 5) yield return null;
            var pulse = channels.Q<Foldout>("channel1");
            var colors = channels.Q<Foldout>("channel2");
            Check(colors != null && GamePalette.EditorSettings.ChannelCount == 2 && playerColor.choices.Count == 3 &&
                componentChannel.choices.Count == 3, "Adding a channel updates the open palette and component Inspectors");
            pulse.value = colors.value = true;
            int expanded = Time.frameCount;
            while (Time.frameCount < expanded + 5) yield return null;
            var pulseSliders = PaletteSliders(inspector, "channel1");
            var colorSliders = PaletteSliders(inspector, "channel2");
            Check(pulse.Q<Toggle>("flicker").value && pulseSliders[5].enabledInHierarchy,
                "A new shared flicker is ready to use");
            var background = Camera.main.GetComponent<GameplayFraming>().Background;
            var originalBackground = background.BackgroundTint;
            var originalEnemy = enemy.Visuals.Body.color;
            var originalPlayer = player.Combat.DisplayColor;
            var body = player.GetComponent<CharacterVisuals>().Body;
            var material = body.sharedMaterial;
            var block = new MaterialPropertyBlock();
            var music = player.Music;
            var oldTime = music.PreviewTime;
            float oldTempo = music.PreviewTempo;
            try
            {
                // Hold a beat peak so the frozen renderers can be compared without frame-rate tolerances.
                music.PreviewTempo = 120;
                music.PreviewTime = .5f;
                pulse.Q("localFlicker").Q<EnumField>("timing").value = FlickerTiming.BPM;
                pulseSliders[4].value = 1;
                pulseSliders[5].value = .5f;
                colorSliders[2].value = .5f;
                foreach (var source in sources) source.index = 1;
                int linked = Time.frameCount;
                while (Time.frameCount < linked + 5) yield return null;
                bool Matches(Color baseline, Color current, float value) =>
                    current == GamePalette.AdjustColor(baseline, value: value);
                Check(Time.timeScale == 0 && playerColor.index == 0 &&
                    sections.All(s => s.Q("localFlicker").resolvedStyle.display == DisplayStyle.None &&
                        s.Q("localColor").resolvedStyle.display == DisplayStyle.Flex) &&
                    Matches(originalBackground, background.BackgroundTint, .5f) &&
                    Matches(originalEnemy, enemy.Visuals.Body.color, .5f) && Matches(originalPlayer, player.Combat.DisplayColor, .5f),
                    "Enemy, Player and Background share the pulse and retain their own colors during Freeze");

                var name = pulse.Q<TextField>("channelName");
                name.Focus();
                name.value = "Fleet pulse";
                name.Blur();
                int renamed = Time.frameCount;
                while (Time.frameCount < renamed + 5) yield return null;
                Check(GamePalette.EditorSettings.ChannelName(1) == "Fleet pulse" && componentChannel.choices[1] == "Fleet pulse" &&
                    sources.All(field => field.index == 1 && field.value == "Fleet pulse"),
                    "Renaming the channel updates all selectors and preserves the subscriptions");
                playerColor.index = 2;
                componentChannel.index = 1;
                pulseSliders[5].value = .25f;
                int edited = Time.frameCount;
                while (Time.frameCount < edited + 5) yield return null;
                Check(effect.flickerChannel == 1 && sections[1].Q("localColor").resolvedStyle.display == DisplayStyle.None &&
                    Matches(originalBackground, background.BackgroundTint, .25f) &&
                    Matches(originalEnemy, enemy.Visuals.Body.color, .25f) && Matches(linkedPlayer, player.Combat.DisplayColor, .125f),
                    "A live peak edit reaches all three subscribers while Player uses a separate half-brightness color channel");
                effect.FlickerFor(0);
                int started = Time.frameCount;
                while (Time.frameCount < started + 3) yield return null;
                body.GetPropertyBlock(block, 0);
                Check(effect.IsFlickering && body.sharedMaterial == material && block.isEmpty &&
                    Matches(linkedPlayer, player.Combat.DisplayColor, .125f),
                    "A body event on the same channel remains active without applying a second pulse");
                music.PreviewTime = .75f;
                int resting = Time.frameCount;
                while (Time.frameCount < resting + 3) yield return null;
                Check(enemy.Visuals.Body.color == originalEnemy && background.BackgroundTint == originalBackground &&
                    Matches(linkedPlayer, player.Combat.DisplayColor, .5f), "The shared pulse reaches rest between beats");

                var beatLength = pulse.Q("localFlicker").Q<EnumField>("beatLength");
                foreach (int subdivision in new[] { 16, 32 })
                {
                    beatLength.value = subdivision == 16 ? FlickerBeatLength.Sixteenth : FlickerBeatLength.ThirtySecond;
                    foreach (bool peak in new[] { false, true })
                    {
                        // Hold exact song positions so even a slow test frame sees both ends of a short pulse.
                        music.PreviewTime = .5f + (peak ? .5f : .25f) / subdivision;
                        int changed = Time.frameCount;
                        while (Time.frameCount < changed + 4) yield return null;
                        Check(Matches(originalEnemy, enemy.Visuals.Body.color, peak ? .25f : 1) &&
                            Matches(originalBackground, background.BackgroundTint, peak ? .25f : 1) &&
                            Matches(linkedPlayer, player.Combat.DisplayColor, peak ? .125f : .5f),
                            $"Shared 1/{subdivision} beat timing, peak {peak}");
                    }
                }
                beatLength.value = FlickerBeatLength.One;
                music.PreviewTime = .5f;
                foreach (var source in sources) source.index = 0;
                playerColor.index = 0;
                int unlinked = Time.frameCount;
                while (Time.frameCount < unlinked + 5) yield return null;
                body.GetPropertyBlock(block, 0);
                Check(effect.IsFlickering && block.GetVector("_TextureFlicker") == new Vector4(1, .25f, 0, 0) &&
                    player.Combat.DisplayColor == originalPlayer && enemy.Visuals.Body.color == originalEnemy &&
                    background.BackgroundTint == originalBackground && sections.All(s =>
                        s.Q("localFlicker").resolvedStyle.display == DisplayStyle.Flex && s.Q("localColor").resolvedStyle.display == DisplayStyle.Flex),
                    "Unlinking restores each category and the ongoing object event takes over the pulse");
                effect.EndFlicker();
                componentChannel.index = 0;
                int independent = Time.frameCount;
                while (Time.frameCount < independent + 5) yield return null;
                Check(effect.flickerChannel == 0 && effect.flicker.timing == FlickerTiming.Milliseconds &&
                    effect.flicker.milliseconds == FlickerSettings.DefaultMilliseconds,
                    "Unlinking the event restores its local timing");
                foreach (var frame in ExerciseSquash(player, enemy, sections[1], sections[0], pulse, colors))
                    yield return frame;
            }
            finally
            {
                effect.EndFlicker();
                music.PreviewTime = oldTime;
                music.PreviewTempo = oldTempo;
                channels.value = sections[0].value = sections[2].value = false;
            }
        }

        private static IEnumerable ExerciseSquash(PlayerMovement player, GridEnemy enemy,
            Foldout playerSection, Foldout enemySection, Foldout firstChannel, Foldout secondChannel)
        {
            var playerSource = playerSection.Q<DropdownField>("squashChannel");
            var enemySource = enemySection.Q<DropdownField>("squashChannel");
            var local = playerSection.Q("localSquash");
            var localSliders = BoundSliders(local);
            var first = firstChannel.Q("localSquash");
            var second = secondChannel.Q("localSquash");
            var firstSliders = BoundSliders(first);
            var secondSliders = BoundSliders(second);
            Check(first.Q<Toggle>("squash").value && second.Q<Toggle>("squash").value && !local.Q<Toggle>("squash").value &&
                playerSource.choices[1] == "Fleet pulse", "Shared squash starts enabled and follows channel renames");
            local.Q<Toggle>("squash").value = true;
            first.Q<EnumField>("timing").value = second.Q<EnumField>("timing").value = FlickerTiming.BPM;
            int enabled = Time.frameCount;
            while (Time.frameCount < enabled + 5) yield return null;
            Check(localSliders.All(s => s.enabledInHierarchy) && ShowsTiming(first, FlickerTiming.BPM) &&
                ShowsTiming(second, FlickerTiming.BPM), "Squash timing is independent of flicker timing");
            localSliders[0].value = 650;
            localSliders[1].value = .4f;
            localSliders[2].value = .1f;
            local.Q<Toggle>("squash").value = false;
            firstSliders[1].value = .3f;
            firstSliders[2].value = .15f;
            secondSliders[1].value = .1f;
            second.Q<EnumField>("beatLength").value = FlickerBeatLength.Sixteenth;

            // The existing beat animation changes the artwork's baseline at each preview position.
            var music = player.Music;
            var playerBody = player.GetComponent<CharacterVisuals>().Body.transform;
            var enemyBody = enemy.Visuals.Body.transform;
            music.PreviewTime = .75f;
            int between = Time.frameCount;
            while (Time.frameCount < between + 5) yield return null;
            var playerBetween = playerBody.lossyScale;
            var enemyBetween = enemyBody.lossyScale;
            var playerBounds = player.HitBounds;
            var enemyBounds = enemy.HitBounds;
            bool Frozen() => Time.timeScale == 0 && player.HitBounds == playerBounds && enemy.HitBounds == enemyBounds;
            music.PreviewTime = .5f;
            int beat = Time.frameCount;
            while (Time.frameCount < beat + 5) yield return null;
            var playerBeat = playerBody.lossyScale;
            var enemyBeat = enemyBody.lossyScale;
            var playerTint = player.Combat.DisplayColor;
            var enemyTint = enemy.Visuals.Body.color;
            playerSource.index = enemySource.index = 1;
            int linked = Time.frameCount;
            while (Time.frameCount < linked + 5) yield return null;
            Check(Frozen() && Scaled(playerBody, playerBeat, .7f) && Scaled(enemyBody, enemyBeat, .7f) &&
                player.Combat.DisplayColor == playerTint && enemy.Visuals.Body.color == enemyTint &&
                local.resolvedStyle.display == DisplayStyle.None &&
                playerSection.Q("localFlicker").resolvedStyle.display == DisplayStyle.Flex &&
                playerSection.Q("localColor").resolvedStyle.display == DisplayStyle.Flex,
                $"Frozen artwork squashes on the beat without affecting hit bounds or tints. Player {playerBeat} to {playerBody.lossyScale}, enemy {enemyBeat} to {enemyBody.lossyScale}");
            music.PreviewTime = .75f;
            int stretched = Time.frameCount;
            while (Time.frameCount < stretched + 4) yield return null;
            Check(Frozen() && Scaled(playerBody, playerBetween, 1.15f) && Scaled(enemyBody, enemyBetween, 1.15f),
                "Half a cycle later the shared stretch lengthens both bodies and keeps hit bounds fixed");
            playerSource.index = 2;
            int switched = Time.frameCount;
            while (Time.frameCount < switched + 4) yield return null;
            Check(Frozen() && Scaled(playerBody, playerBetween, .9f) && Scaled(enemyBody, enemyBetween, 1.15f),
                "Switching the player to a sixteenth-beat channel leaves the enemy on its original cycle");
            playerSource.index = enemySource.index = 0;
            int restored = Time.frameCount;
            while (Time.frameCount < restored + 4) yield return null;
            Check(Frozen() && playerBody.lossyScale == playerBetween && enemyBody.lossyScale == enemyBetween &&
                local.resolvedStyle.display == DisplayStyle.Flex && localSliders[0].value == 650 &&
                localSliders[1].value == .4f && localSliders[2].value == .1f && !local.Q<Toggle>("squash").value,
                "Unlinking restores both bodies and preserves independent squash settings");
            ResetSection(firstChannel);
            int reset = Time.frameCount;
            while (Time.frameCount < reset + 6) yield return null;
            Check(first.Q<Toggle>("squash").value && ShowsTiming(first, FlickerTiming.Milliseconds) &&
                firstSliders[1].value == SquashStretchSettings.DefaultSquash && firstSliders[2].value == SquashStretchSettings.DefaultStretch &&
                firstChannel.text == "Fleet pulse" && secondSliders[1].value == .1f,
                "Channel Reset restores enabled squash defaults without renaming the channel or changing another channel");
        }

        private static bool Scaled(Transform body, Vector3 original, float height)
        {
            var expected = Vector3.Scale(original, new Vector3(1 / Mathf.Sqrt(height), height, 1));
            return Vector3.Distance(body.lossyScale, expected) < .001f;
        }

        private static IEnumerator ExerciseEnemyFlicker(EditorWindow inspector, GridEnemy[] enemies,
            PlayerMovement player, Color steadyPlayer)
        {
            var section = inspector.rootVisualElement.Q<Foldout>("Enemy");
            section.value = true;
            int opened = Time.frameCount;
            while (Time.frameCount < opened + 5) yield return null;
            var sliders = PaletteSliders(inspector, "Enemy");
            var flicker = section.Q<Toggle>("flicker");
            var originals = GamePalette.Colors.Select(key => GamePalette.StaticColor(key, PaletteCategory.Enemy)).ToArray();
            // Sample an unmodified body of each color, excluding any active ability highlights.
            var fleet = GamePalette.Colors.Select((key, i) => enemies.FirstOrDefault(e =>
                e.Color == key && e.Visuals.Body.color == originals[i])).ToArray();
            Check(fleet.Length == 6 && fleet.All(e => e != null), "All six enemy colors match the steady palette");
            flicker.value = true;
            int enabled = Time.frameCount;
            while (Time.frameCount < enabled + 5) yield return null;
            // The global saturation is 0.75, so a 1.25 multiplier never clips these six colors.
            sliders[3].value = 500;
            sliders[4].value = 1.25f;
            sliders[5].value = .5f;
            int applied = Time.frameCount;
            while (Time.frameCount < applied + 4) yield return null;
            float low = 1, high = 0;
            double end = Time.unscaledTimeAsDouble + .8;
            while (Time.unscaledTimeAsDouble < end)
            {
                // Derive the phase from one visible enemy, independent of when the editor polls the game frame.
                float brightness = fleet[0].Visuals.Body.color.maxColorComponent / originals[0].maxColorComponent;
                float saturation = 1 + (1 - brightness) * .5f;
                low = Mathf.Min(low, brightness);
                high = Mathf.Max(high, brightness);
                for (int i = 0; i < fleet.Length; i++)
                {
                    var visible = fleet[i].Visuals.Body.color;
                    Color.RGBToHSV(originals[i], out var h, out var s, out var v);
                    Color.RGBToHSV(visible, out var hue, out var sat, out var value);
                    Check(Mathf.Abs(Mathf.DeltaAngle(h * 360, hue * 360)) < .01f &&
                        Mathf.Abs(sat - s * saturation) < .001f && Mathf.Abs(value - v * brightness) < .001f &&
                        visible.a == originals[i].a && GamePalette.StaticColor(fleet[i].Color, PaletteCategory.Enemy) == originals[i],
                        $"{fleet[i].Color} preserves its hue and follows the fleet's relative saturation and brightness");
                }
                Check(Time.timeScale == 0 && player.Combat.DisplayColor == steadyPlayer,
                    "Enemy flicker leaves the player and frozen simulation alone");
                yield return null;
            }
            Check(low >= .499f && low < .6f && high > .9f && high <= 1.001f,
                $"The frozen fleet pulses between half and full brightness. Observed {low}–{high}");
            ResetSection(section);
            int reset = Time.frameCount;
            while (Time.frameCount < reset + 6 || flicker.value && Time.frameCount < reset + 40) yield return null;
            Check(!flicker.value && sliders[3].value == FlickerSettings.DefaultMilliseconds &&
                sliders[4].value == FlickerSettings.DefaultPeakSaturation &&
                sliders[5].value == FlickerSettings.DefaultPeakValue && sliders.Skip(3).All(s => !s.enabledInHierarchy) &&
                fleet.Select((e, i) => e.Visuals.Body.color == originals[i]).All(restored => restored) &&
                player.Combat.DisplayColor == steadyPlayer, "Enemy Reset restores the original six colors and flicker defaults");
            section.value = false;
        }

        private static IEnumerable ExerciseAnimationLoops(PaletteTestScene scene, bool phone)
        {
            var session = scene.Session;
            var controls = scene.Controls;
            var loop = scene.AnimationLoop;
            var grid = session.GetComponent<EnemyGrid>();
            var player = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            var revision = grid.Model.Revision;
            var position = grid.transform.position;
            var elapsed = session.ElapsedRoundSeconds;
            long score = session.Progress.Score;
            int lives = player.Survival.Lives;
            int level = session.Progress.Level;
            var layout = controls.Current;
            foreach (var screen in new[] { new Vector2(960, 640), new Vector2(390, 844), new Vector2(844, 390), new Vector2(320, 568) })
            {
                var safe = new Rect(24, 24, screen.x - 48, screen.y - 48);
                var calculated = PaletteTestControls.Calculate(screen, safe, screen.x != 960);
                var buttons = new[] { calculated.Freeze, calculated.Invincibility, calculated.ResetFleet, calculated.Animation, calculated.Speed };
                for (int i = 0; i < buttons.Length; i++)
                {
                    Check(safe.Contains(buttons[i].min) && safe.Contains(buttons[i].max - Vector2.one),
                        "Controls fit the safe area in portrait and landscape");
                    for (int j = i + 1; j < buttons.Length; j++)
                        Check(!buttons[i].Overlaps(buttons[j]), "The dropdown and switches do not overlap");
                }
                Check(safe.Contains(calculated.AnimationOptions.min) &&
                    safe.Contains(calculated.AnimationOptions.max - Vector2.one), "Dropdown choices fit the safe area");
                Check(safe.Contains(calculated.SpeedOptions.min) &&
                    safe.Contains(calculated.SpeedOptions.max - Vector2.one), "Speed choices fit the safe area");
                Check(safe.Contains(calculated.ContactPanel.min) && safe.Contains(calculated.ContactPanel.max - Vector2.one),
                    "Contact tuning panel fits the safe area");
                for (int i = 0; i < 6; i++)
                    Check(calculated.ContactPanel.Contains(calculated.ContactCell(i).center) &&
                        calculated.ContactPanel.Contains(calculated.ContactButton(i, false).min) &&
                        calculated.ContactPanel.Contains(calculated.ContactButton(i, true).max - Vector2.one),
                        "Contact controls fit the panel in portrait and landscape");
            }
            Check(controls.TryActivate(layout.Animation.center) && controls.DropdownOpen &&
                controls.TryActivate(layout.Gameplay.center) && !controls.DropdownOpen && !loop.Active && session.BlocksGameplayInput,
                "Dismissing the dropdown consumes the playfield press");
            Select(PaletteAnimationLoop.Animation.TongueShooting);
            Check(controls.Frozen && session.IsPaused && loop.Tongue.Active,
                "Selecting a loop preserves Freeze and pauses the game");
            Check(grid.GetComponentsInChildren<Renderer>(true).All(renderer => renderer.forceRenderingOff),
                "The fleet is hidden during isolated playback");
            float length = loop.Tongue.Length;
            int frame = Time.frameCount;
            while (Time.frameCount < frame + 3) yield return null;
            Check(loop.Tongue.Length == length, "Freeze holds the preview shot");
            var originalTongue = loop.Tongue;
            for (int i = 0; i < AnimationPlaybackSpeeds.Values.Length; i++)
            {
                SelectSpeed(i);
                Check(loop.Tongue == originalTongue && loop.Tongue.Length == length && controls.Frozen,
                    "Changing playback speed preserves the frozen frame and preview object");
            }
            Check(controls.TryActivate(layout.Speed.center) && controls.SpeedDropdownOpen &&
                controls.TryActivate(layout.Gameplay.center) && !controls.SpeedDropdownOpen && session.BlocksGameplayInput,
                "Dismissing the speed menu consumes the playfield press");
            Check(controls.TryActivate(layout.Freeze.center) && !controls.Frozen && session.IsPaused && Time.timeScale == 0,
                "Unfreezing a loop leaves gameplay paused");
            foreach (int speedIndex in new[] { 0, 2, 4 })
            {
                SelectSpeed(speedIndex);
                loop.Tongue.Cancel();
                loop.Tongue.TryFire(EnemyColor.Blue, 100);
                float started = Time.unscaledTime;
                while (Time.unscaledTime - started < .08f) yield return null;
                float expected = (Time.unscaledTime - started) * loop.Speed *
                    new SerializedObject(loop.Tongue).FindProperty("extendSpeed").floatValue;
                Check(Mathf.Abs(loop.Tongue.Length - expected) < .02f,
                    "Playback speed scales the tongue clock at " + loop.Speed);
            }
            SelectSpeed(3);
            loop.Tongue.Cancel();
            loop.Tongue.TryFire(EnemyColor.Blue);
            int returns = 0;
            bool wasReturning = false;
            while (returns < 2)
            {
                if (loop.Tongue.Retracting && !wasReturning) returns++;
                wasReturning = loop.Tongue.Retracting;
                yield return null;
            }
            Check(loop.Tongue.Length > 0 && !player.Combat.ShotActive,
                "The tongue repeatedly extends and retracts without entering player combat");
            ScreenCapture.CaptureScreenshot("TestResults/palette-loop-tongue-" + (phone ? "phone" : "desktop") + ".png");
            yield return null;
            Select(PaletteAnimationLoop.Animation.EnemyWarpIn);
            Check(loop.Tongue == null && loop.Portal != null && !controls.Frozen && session.IsPaused,
                "Switching animations replaces the preview without resuming gameplay");
            var portal = loop.Portal;
            while (portal != null && portal.Progress < .4f) yield return null;
            Check(portal != null && portal.Progress >= .4f, "The warp uses the shared portal animation");
            Check(controls.TryActivate(layout.Freeze.center) && controls.Frozen, "Freeze holds the warp");
            float progress = portal.Progress;
            frame = Time.frameCount;
            while (Time.frameCount < frame + 3) yield return null;
            Check(portal.Progress == progress, "The frozen warp keeps its progress");
            using (var testPalette = new PaletteCheckSettings())
            using (var palette = new SerializedObject(GamePalette.EditorSettings))
            {
                palette.FindProperty("categories").GetArrayElementAtIndex((int)PaletteCategory.Warp)
                    .FindPropertyRelative("valueMultiplier").floatValue = 0;
                palette.ApplyModifiedPropertiesWithoutUndo();
                frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                var tint = portal.GetComponent<LineRenderer>().startColor;
                Check(tint.maxColorComponent < .01f && tint.a > 0 && portal.Progress == progress,
                    "Palette edits recolor the isolated warp while frozen");
            }
            ScreenCapture.CaptureScreenshot("TestResults/palette-loop-warp-" + (phone ? "phone" : "desktop") + ".png");
            yield return null;
            Check(controls.TryActivate(layout.Freeze.center) && !controls.Frozen, "Resume the warp preview");
            while (loop.Portal == null || loop.Portal == portal) yield return null;
            Check(grid.Model.Revision == revision && grid.transform.position == position &&
                session.ElapsedRoundSeconds == elapsed && session.Progress.Score == score &&
                session.Progress.Level == level && player.Survival.Lives == lives,
                "Repeated previews preserve the fleet, clock, score, level and lives");
            portal = loop.Portal;
            Check(controls.TryActivate(layout.ResetFleet.center) && loop.Portal != portal &&
                loop.Selected == PaletteAnimationLoop.Animation.EnemyWarpIn && session.IsPaused && !controls.Frozen &&
                !grid.Formation.FormationMoving, "Reset Fleet restarts the loop and keeps gameplay paused");
            foreach (var frameInContact in ExerciseFullContactLoop(scene, phone)) yield return frameInContact;
            Check(controls.TryActivate(layout.Freeze.center) && controls.Frozen, "Freeze before leaving the loop");
            Select(PaletteAnimationLoop.Animation.NormalGameplay);
            Check(!loop.Active && loop.Tongue == null && loop.Portal == null && controls.Frozen && session.IsPaused &&
                player.Tongue.GetComponentsInChildren<Renderer>(true).All(renderer => !renderer.forceRenderingOff),
                "Returning to normal clears previews, restores the live tongue and preserves Freeze");
            Check(grid.GetComponentsInChildren<Renderer>(true).All(renderer => !renderer.forceRenderingOff),
                "Leaving isolated playback restores the fleet renderers");
            // Cover leaving a running preview as well as a frozen preview.
            controls.TryActivate(layout.Freeze.center);
            Select(PaletteAnimationLoop.Animation.TongueShooting);
            Select(PaletteAnimationLoop.Animation.NormalGameplay);
            Check(!session.IsPaused && !controls.Frozen && Time.timeScale > 0,
                "Returning from a running loop resumes gameplay");
            controls.TryActivate(layout.Freeze.center);

            void Select(PaletteAnimationLoop.Animation animation)
            {
                Check(controls.TryActivate(layout.Animation.center) && controls.DropdownOpen &&
                    controls.TryActivate(layout.AnimationOption((int)animation).center) && !controls.DropdownOpen &&
                    loop.Selected == animation, "The dropdown selects " + animation);
            }

            void SelectSpeed(int index)
            {
                Check(controls.TryActivate(layout.Speed.center) && controls.SpeedDropdownOpen &&
                    controls.TryActivate(layout.SpeedOption(index).center) && !controls.SpeedDropdownOpen &&
                    loop.Speed == AnimationPlaybackSpeeds.Values[index], "Speed menu selects " + AnimationPlaybackSpeeds.Names[index]);
            }
        }

        private static IEnumerable ExerciseFullContactLoop(PaletteTestScene scene, bool phone)
        {
            var session = scene.Session;
            var livePlayer = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
            var grid = session.GetComponent<EnemyGrid>();
            var controls = scene.Controls;
            var loop = scene.AnimationLoop;
            var layout = controls.Current;
            var revision = grid.Model.Revision;
            var score = session.Progress.Score;
            var lives = livePlayer.Survival.Lives;
            var magic = livePlayer.Combat.MagicCharges;
            var position = livePlayer.transform.position;
            Check(controls.TryActivate(layout.Animation.center) && controls.TryActivate(
                layout.AnimationOption((int)PaletteAnimationLoop.Animation.EnemyContact).center), "Select the full contact loop");
            Check(loop.Tongue != null && loop.PreviewPlayer != livePlayer && loop.Target.enabled && loop.Contact == null && session.IsPaused,
                "The full loop starts with an isolated player, tongue and untouched target");
            var settings = grid.ContactFeedback;
            var saved = JsonUtility.ToJson(settings);
            var art = CharacterVisuals.Ensure(loop.PreviewPlayer.gameObject);
            var consume = loop.PreviewPlayer.GetComponent<PlayerConsumeAnimation>();
            int deliveries = 0, captures = 0;
            bool extending = false, sawWhite = false, sawGrowth = false, sawNextColor = false, wasPulling = false;
            void Delivered() => deliveries++;
            loop.Tongue.EnemyDelivered += Delivered;
            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(new EnemyContactSettings()), settings);
                settings.previewHoldSeconds = .05f;
                settings.previewGapSeconds = .05f;
                settings.rotationDegrees = 0;
                double deadline = EditorApplication.timeSinceStartup + 8;
                while (deliveries < 2 || !sawWhite || !sawGrowth || !sawNextColor)
                {
                    Check(EditorApplication.timeSinceStartup < deadline, "The full lick loop repeats through arrival and color reveal");
                    extending |= loop.Tongue.Active && !loop.Tongue.PullingEnemy && !loop.Tongue.Retracting;
                    bool pulling = loop.Tongue.PullingEnemy;
                    if (pulling && !wasPulling)
                    {
                        captures++;
                        Check(!loop.Target.enabled && loop.Contact != null && loop.Tongue.PulledEnemy != null,
                            "Tongue contact replaces only the preview target with its carried body");
                    }
                    wasPulling = pulling;
                    sawWhite |= consume.Flashing && art.Body.color == Color.white;
                    sawGrowth |= consume.Scale > 1.27f;
                    if (deliveries > 0 && !consume.Flashing && !loop.Tongue.Active)
                        sawNextColor |= art.Body.color == GamePalette.Get(GamePalette.CycleColor((int)loop.Tongue.ShotColor + 1), PaletteCategory.Player);
                    yield return null;
                }
                Check(extending && captures >= 2, "Every loop includes extension, actual contact and pull-back");
                while (!loop.Tongue.PullingEnemy) yield return null;
                controls.TryActivate(layout.Freeze.center);
                var held = loop.Contact.transform.Find("Dying body").GetComponent<SpriteRenderer>();
                float length = loop.Tongue.Length;
                var scale = held.transform.localScale;
                var rotation = held.transform.localRotation;
                int frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                Check(loop.Tongue.Length == length && held.transform.localScale == scale && held.transform.localRotation == rotation,
                    $"Freeze holds the full tongue and enemy return: length {length:R} -> {loop.Tongue.Length:R}, " +
                    $"scale {scale.ToString("F6")} -> {held.transform.localScale.ToString("F6")}, rotation {rotation} -> {held.transform.localRotation}");
                for (int i = 0; i < 6; i++) Check(controls.TryActivate(layout.ContactButton(i, true).center), "Live full-loop control accepts input");
                Check(settings.flashSeconds > .1f && settings.pulseSeconds > .2f && settings.peakScale > 1.2f &&
                    settings.rotationDegrees == 15 && settings.previewHoldSeconds > .05f && settings.previewGapSeconds > .05f,
                    "All six controls remain live in the full lick loop");
                ScreenCapture.CaptureScreenshot("TestResults/palette-loop-contact-" + (phone ? "phone" : "desktop") + ".png");
                frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                controls.TryActivate(layout.Freeze.center);
                while (!consume.Active || consume.Scale < 1.01f) yield return null;
                controls.TryActivate(layout.Freeze.center);
                float playerScale = consume.Scale;
                var playerTint = art.Body.color;
                frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                Check(consume.Scale == playerScale && art.Body.color == playerTint, "Freeze also holds the player arrival pulse and flash");
                ScreenCapture.CaptureScreenshot("TestResults/palette-loop-arrival-" + (phone ? "phone" : "desktop") + ".png");
                frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                controls.TryActivate(layout.Freeze.center);
                Check(grid.Model.Revision == revision && session.Progress.Score == score && livePlayer.Survival.Lives == lives &&
                    livePlayer.Combat.MagicCharges == magic && livePlayer.transform.position == position,
                    "Repeated full previews preserve fleet, score, lives, magic and real player position");
                settings.flashSeconds = 1;
                settings.previewHoldSeconds = .1f;
                controls.TryActivate(layout.ContactButton(4, true).center);
                Check(Mathf.Abs(settings.PreviewHoldSeconds - .2f) < .001f, "The pre-fire hold is independent of contact effect duration");
                settings.previewHoldSeconds = settings.previewGapSeconds = .05f;
                settings.flashSeconds = .1f;
                for (int i = 0; i < AnimationPlaybackSpeeds.Values.Length; i++)
                {
                    var currentPlayer = loop.PreviewPlayer;
                    Check(controls.TryActivate(layout.Speed.center) && controls.SpeedDropdownOpen &&
                        controls.TryActivate(layout.SpeedOption(i).center) &&
                        loop.Speed == AnimationPlaybackSpeeds.Values[i] && loop.PreviewPlayer == currentPlayer,
                        "Live speed selection keeps the full lick at its current point");
                    int goal = deliveries + 1;
                    deadline = EditorApplication.timeSinceStartup + 12;
                    while (deliveries < goal)
                    {
                        Check(EditorApplication.timeSinceStartup < deadline, "Full lick completes at " + loop.Speed + "x");
                        yield return null;
                    }
                    Check(consume.Flashing && art.Body.color == Color.white, "Each playback speed reaches the white arrival flash");
                    float started = Time.unscaledTime;
                    while (consume.Flashing) yield return null;
                    Check(Mathf.Abs(Time.unscaledTime - started - PlayerConsumeAnimation.DefaultFlashSeconds / loop.Speed) <
                        2 * Time.unscaledDeltaTime + .025f, "Arrival flash shares the selected playback speed");
                }
            }
            finally
            {
                loop.Speed = 1;
                loop.Tongue.EnemyDelivered -= Delivered;
                JsonUtility.FromJsonOverwrite(saved, settings);
            }
        }

        private static IEnumerable ExerciseWindowControls(PaletteTestScene scene)
        {
            var window = EditorWindow.GetWindow<PaletteAnimationWindow>("Palette Animation");
            window.position = new Rect(40, 40, 330, 760);
            window.Show();
            var settings = scene.Session.GetComponent<EnemyGrid>().ContactFeedback;
            string saved = JsonUtility.ToJson(settings);
            try
            {
                double until = EditorApplication.timeSinceStartup + 3;
                while (window.rootVisualElement.Q<DropdownField>("animation")?.enabledInHierarchy != true)
                {
                    Check(EditorApplication.timeSinceStartup < until, "The separate window binds to the running Palette Test");
                    yield return null;
                }
                var root = window.rootVisualElement;
                var animation = root.Q<DropdownField>("animation");
                var speed = root.Q<DropdownField>("speed");
                var freeze = root.Q<Toggle>("freeze");
                animation.index = (int)PaletteAnimationLoop.Animation.EnemyContact;
                int frame = Time.frameCount;
                while (Time.frameCount < frame + 8 || root.Q("player-settings").Q<FloatField>() == null) yield return null;
                var loop = scene.AnimationLoop;
                var viewport = scene.Controls.Current.Gameplay;
                Check(loop.Selected == PaletteAnimationLoop.Animation.EnemyContact && loop.PreviewPlayer != null &&
                    scene.UsesWindowControls && scene.Controls.Current.ContactPanel.height == 0 &&
                    Vector2.Distance(Camera.main.pixelRect.min, viewport.min) < 2 &&
                    Vector2.Distance(Camera.main.pixelRect.max, viewport.max) < 2,
                    $"The separate window runs the full lick and frees the Game view: {loop.Selected}, player {loop.PreviewPlayer}, " +
                    $"window {scene.UsesWindowControls}, layout {scene.Controls.Current.Gameplay}, safe {Screen.safeArea}, camera {Camera.main.pixelRect}");
                freeze.value = true;
                var preview = loop.PreviewPlayer;
                float held = loop.Tongue.Length;
                for (int i = 0; i < AnimationPlaybackSpeeds.Values.Length; i++)
                {
                    speed.index = i;
                    Check(loop.Speed == AnimationPlaybackSpeeds.Values[i] && loop.PreviewPlayer == preview,
                        "Separate window changes speed without restarting the animation");
                }
                var field = root.Q("enemy-settings").Q<PropertyField>("flashSeconds").Q<FloatField>();
                Check(field != null && root.Q("enemy-settings").Query<PropertyField>().ToList().Count == 6 &&
                    root.Q("player-settings").Query<PropertyField>().ToList().Count == 3,
                    "All contact and arrival settings are available in the separate window");
                field.value = .3f;
                var scale = root.Q("player-settings").Q<PropertyField>("peakScale").Q<Slider>();
                Check(scale != null, "The arrival scale is adjustable in the separate window");
                scale.value = 1.5f;
                frame = Time.frameCount;
                while (Time.frameCount < frame + 5) yield return null;
                using (var data = new SerializedObject(preview.GetComponent<PlayerConsumeAnimation>()))
                    Check(Mathf.Abs(settings.flashSeconds - .3f) < .001f &&
                        Mathf.Abs(data.FindProperty("peakScale").floatValue - 1.5f) < .001f &&
                        scene.Controls.Frozen && loop.Tongue.Length == held,
                        "Separate-window edits apply live while the animation stays frozen");
                Submit(root.Q<Button>("replay"));
                Check(loop.PreviewPlayer != preview && scene.Controls.Frozen && loop.Speed == 2,
                    "Replay preserves the window's speed and Freeze settings");
                var moving = root.Q<Toggle>("move-player");
                moving.value = true;
                speed.index = 2;
                Check(loop.MovePlayer && root.Q("return-settings").Query<PropertyField>().ToList().Count == 2,
                    "The window exposes movement preview, follow delay and movement wiggle");
                freeze.value = false;
                var line = loop.Tongue.GetComponent<LineRenderer>();
                while (!loop.Tongue.Retracting || Mathf.Abs(line.GetPosition(line.positionCount - 1).x) < .05f) yield return null;
                freeze.value = true;
                var points = new Vector3[line.positionCount];
                line.GetPositions(points);
                frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                for (int i = 0; i < points.Length; i++) Check(line.GetPosition(i) == points[i], "Freeze holds the moving preview's complete delayed tongue shape");
                ScreenCapture.CaptureScreenshot("TestResults/palette-animation-window-game.png");
                window.Repaint();
                frame = Time.frameCount;
                while (Time.frameCount < frame + 3) yield return null;
                Debug.Log("Palette Animation window checks passed: full lick, five speeds, Freeze, bound contact and arrival fields, replay and reclaimed Game view.");
            }
            finally
            {
                JsonUtility.FromJsonOverwrite(saved, settings);
                window.Close();
            }
            int restored = Time.frameCount;
            while (Time.frameCount < restored + 3) yield return null;
            Check(!scene.UsesWindowControls && scene.Controls.Current.ContactPanel.height > 0,
                "Closing the separate window restores the scene controls");
        }

        private static void ResetSection(Foldout section) => Submit(section.Q<Button>("reset"));

        private static void Submit(Button button)
        {
            button.Focus();
            using var submit = NavigationSubmitEvent.GetPooled();
            button.SendEvent(submit);
        }

        private static Slider[] PaletteSliders(EditorWindow inspector, string title = "Global Palette")
        {
            var section = inspector.rootVisualElement.Q<Foldout>(title);
            var advanced = section.Q<Foldout>("advancedColor");
            var sliders = BoundSliders(section).Where(s => !advanced.Contains(s)).ToArray();
            int expected = title == "Global Palette" ? 3 : title == "Player Shot" ? 21 : title.StartsWith("channel") ? 18 : 12;
            Check(sliders.Length == expected && sliders.All(s => s.visible && s.worldBound.width > 80 && s.worldBound.height > 0),
                $"All {expected} sliders are visible in a narrow Inspector. Found {sliders.Length} sliders");
            return sliders;
        }

        private static Slider[] BoundSliders(VisualElement section) => section.Query<PropertyField>().ToList()
            .Select(field => field.Q<Slider>()).Where(s => s != null).ToArray();

        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Palette scene check failed: " + message); }
    }
}
