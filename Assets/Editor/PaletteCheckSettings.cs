using System;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    // Existing art checks assert the original flashes, beat colors and matching
    // accents. Give those fixtures neutral settings, independent of saved edits.
    internal sealed class PaletteCheckSettings : IDisposable
    {
        private readonly GamePaletteSettings previous = GamePalette.EditorSettings;
        private readonly GamePaletteSettings settings = ScriptableObject.CreateInstance<GamePaletteSettings>();

        public PaletteCheckSettings()
        {
            // Some checks reload the scene and unload unused assets between assertions.
            settings.hideFlags = HideFlags.DontSave;
            settings.name = "Temporary palette for automated checks";
            GamePalette.EditorSettings = settings;
        }

        public void Dispose()
        {
            GamePalette.EditorSettings = previous;
            UnityEngine.Object.DestroyImmediate(settings);
        }

        public static void CheckCategories()
        {
            using var fixture = new PaletteCheckSettings();
            using var data = new SerializedObject(fixture.settings);
            var groups = data.FindProperty("categories");
            Check(Resources.Load<GamePaletteSettings>(nameof(GamePaletteSettings)) != null &&
                GamePalette.Categories.Count == 15 && groups.arraySize == GamePalette.Categories.Count,
                "Shared asset and all categories exist");
            var original = GamePalette.Get(EnemyColor.Blue, PaletteCategory.Original);
            var hue = data.FindProperty("hueShift");
            hue.floatValue = 32;
            data.FindProperty("saturationMultiplier").floatValue = .8f;
            data.FindProperty("valueMultiplier").floatValue = .7f;
            data.ApplyModifiedPropertiesWithoutUndo();
            var global = GamePalette.AdjustColor(original, 32, .8f, .7f);
            foreach (var category in GamePalette.Categories)
            {
                var local = groups.GetArrayElementAtIndex((int)category);
                var link = local.FindPropertyRelative("linkHueToGlobal");
                Check(!local.FindPropertyRelative("flicker.enabled").boolValue && link.boolValue && GamePalette.Get(EnemyColor.Blue, category) == global, category + " inherits global settings");
                local.FindPropertyRelative("hueShift").floatValue = -75;
                local.FindPropertyRelative("saturationMultiplier").floatValue = .5f;
                local.FindPropertyRelative("valueMultiplier").floatValue = 1.25f;
                data.ApplyModifiedPropertiesWithoutUndo();
                Check(GamePalette.Get(EnemyColor.Blue, category) == GamePalette.AdjustColor(original, 32, .4f, .875f),
                    category + " links only hue and combines the other settings");
                link.boolValue = false;
                hue.floatValue = 145;
                data.ApplyModifiedPropertiesWithoutUndo();
                var independent = GamePalette.AdjustColor(original, -75, .4f, .875f);
                foreach (var other in GamePalette.Categories)
                    Check(GamePalette.Get(EnemyColor.Blue, other) == (other == category ? independent :
                        GamePalette.AdjustColor(original, 145, .8f, .7f)), category + " stays independent of " + other);
                var raw = new Color(.7f, .25f, .41f, .37f);
                Check(GamePalette.Tint(raw, category) == GamePalette.AdjustColor(raw, -75, .4f, .875f),
                    category + " adjusts authored colors and preserves transparency");
                if (category == PaletteCategory.Menu)
                    Check(MainMenu.MainMenuCharacterColor(1) == GamePalette.Tint(new Color(1, .025f, .04f), category),
                        "Menu keeps its original red");
                if (category == PaletteCategory.ColorBars)
                    Check(GameplayHud.ColorClearBarTint(EnemyColor.Blue, true) ==
                        new Color(independent.r, independent.g, independent.b, .95f), "Powered bar tint");
                if (category == PaletteCategory.RegularShields)
                    Check(MimicAbilityVisuals.ShieldBlue == independent, "Circular shields use the regular shield category");
                hue.floatValue = 32;
                link.boolValue = true;
                local.FindPropertyRelative("hueShift").floatValue = 0;
                local.FindPropertyRelative("saturationMultiplier").floatValue = local.FindPropertyRelative("valueMultiplier").floatValue = 1;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            CheckAdvancedColor();
            CheckCategoryMigration();
            CheckChannels();
            CheckFlicker();
            Debug.Log($"Palette checks passed for all {GamePalette.Categories.Count} groups, shield and warp migration, effect channels, hue preservation and flicker timing.");
        }

        private static void CheckAdvancedColor()
        {
            using var fixture = new PaletteCheckSettings();
            using var data = new SerializedObject(fixture.settings);
            var global = data.FindProperty("advancedColor");
            var enemy = data.FindProperty("categories").GetArrayElementAtIndex((int)PaletteCategory.Enemy);
            var local = enemy.FindPropertyRelative("advancedColor");
            var shared = data.FindProperty("channels").GetArrayElementAtIndex(0).FindPropertyRelative("advancedColor");
            var sample = new Color(.25f, .4f, .75f, .4f);
            Color Paint(Color color)
            {
                data.ApplyModifiedPropertiesWithoutUndo();
                return GamePalette.Tint(color, PaletteCategory.Enemy);
            }
            Color Sample(string name, float value, float neutral = 0)
            {
                var slider = local.FindPropertyRelative(name);
                slider.floatValue = value;
                var result = Paint(sample);
                slider.floatValue = neutral;
                Check(result.a == sample.a, name + " preserves authored alpha");
                return result;
            }
            Check(Sample("contrast", 2, 1) == new Color(0, .3f, 1, .4f) &&
                Mathf.Approximately(Sample("gamma", 2, 1).r, .5f), "Contrast and gamma affect midtones");
            Check(Sample("vibrance", 1).r < sample.r && Sample("temperature", 1).r > sample.r &&
                Sample("tint", 1).g < sample.g && Sample("emission", 1).b > sample.b,
                "Vibrance, warmth, magenta and emission have independent controls");
            local.FindPropertyRelative("quantization").intValue = 3;
            Check(Paint(sample) == new Color(0, .5f, 1, .4f), "Quantization limits the available shades");
            local.FindPropertyRelative("quantization").intValue = 0;
            local.FindPropertyRelative("shadowTint").colorValue = Color.red;
            local.FindPropertyRelative("highlightTint").colorValue = Color.blue;
            local.FindPropertyRelative("shadowStrength").floatValue = local.FindPropertyRelative("highlightStrength").floatValue = 1;
            Check(Paint(Color.black) == Color.red && Paint(Color.white) == Color.blue, "Shadow and highlight tints");
            local.FindPropertyRelative("shadowStrength").floatValue = local.FindPropertyRelative("highlightStrength").floatValue = 0;
            local.FindPropertyRelative("blackLevel").floatValue = .2f;
            local.FindPropertyRelative("whiteLevel").floatValue = .8f;
            Check(Mathf.Approximately(Paint(Color.white).r, .8f) && Mathf.Approximately(Paint(Color.black).g, .2f),
                "Black and white levels remap the endpoints");
            global.FindPropertyRelative("preserveWhites").boolValue = true;
            local.FindPropertyRelative("preserveBlacks").boolValue = true;
            Check(Paint(Color.black) == Color.black && Paint(Color.white) == Color.white, "Neutral protection at either level");
            local.FindPropertyRelative("blackLevel").floatValue = 0;
            local.FindPropertyRelative("whiteLevel").floatValue = 1;
            foreach (var key in GamePalette.Colors)
            {
                var swatch = global.FindPropertyRelative("colors").GetArrayElementAtIndex((int)key);
                var source = GamePalette.Get(key, PaletteCategory.Original);
                swatch.FindPropertyRelative("replace").boolValue = true;
                swatch.FindPropertyRelative("replacement").colorValue = Color.cyan;
                Check(Paint(source * .5f) == Color.cyan * .5f && GamePalette.StaticColor(key, PaletteCategory.Player) == Color.cyan &&
                    Paint(Color.gray) == Color.gray, key + " replacements retain shade, preserve gray and match the player");
                swatch.FindPropertyRelative("replace").boolValue = false;
                swatch.FindPropertyRelative("hueShift").floatValue = 35;
                swatch.FindPropertyRelative("saturationMultiplier").floatValue = .6f;
                swatch.FindPropertyRelative("valueMultiplier").floatValue = .75f;
                Check(Paint(source) == GamePalette.AdjustColor(source, 35, .6f, .75f) &&
                    GamePalette.StaticColor(key, PaletteCategory.Enemy) == Paint(source), key + " fine tuning matches cached swatches");
            }
            global.FindPropertyRelative("bloom").floatValue = .25f;
            local.FindPropertyRelative("bloom").floatValue = .5f;
            shared.FindPropertyRelative("bloom").floatValue = 1;
            shared.FindPropertyRelative("opacity").floatValue = .5f;
            enemy.FindPropertyRelative("advancedColorChannel").intValue = 1;
            Check(Paint(sample).a == .2f && GamePalette.Bloom(PaletteCategory.Enemy) == 1.25f &&
                GamePalette.Bloom(PaletteCategory.Player) == .25f, "Shared advanced settings leave other categories independent");
            data.FindProperty("advancedColorChannel").intValue = 1;
            Check(Paint(sample).a == .2f && GamePalette.Bloom(PaletteCategory.Enemy) == 1,
                "A channel subscribed at both levels is only applied once");
            enemy.FindPropertyRelative("advancedColorChannel").intValue = 0;
            Check(Paint(sample).a == .2f && GamePalette.Bloom(PaletteCategory.Enemy) == 1.5f &&
                GamePalette.Tint(sample, PaletteCategory.Original) == sample, "Unlinking restores local bloom and leaves originals intact");
            Debug.Log("Advanced color checks passed.");
        }

        private static void CheckCategoryMigration()
        {
            using var fixture = new PaletteCheckSettings();
            fixture.settings.AddChannel();
            using var data = new SerializedObject(fixture.settings);
            var groups = data.FindProperty("categories");
            // Simulate a saved palette from before special shields and warps had separate slots.
            groups.arraySize = 13;
            var original = groups.GetArrayElementAtIndex(5);
            original.FindPropertyRelative("valueMultiplier").floatValue = .4f;
            original.FindPropertyRelative("flicker.milliseconds").floatValue = 350;
            original.FindPropertyRelative("squash.stretchAmount").floatValue = .35f;
            original.FindPropertyRelative("shake.curve").animationCurveValue = AnimationCurve.Linear(0, 0, 1, .5f);
            var links = new[] { ("colorChannel", 1), ("flickerChannel", 2), ("squashChannel", 1), ("shakeChannel", 2) };
            foreach (var (link, channel) in links) original.FindPropertyRelative(link).intValue = channel;
            var abilities = groups.GetArrayElementAtIndex((int)PaletteCategory.Abilities);
            abilities.FindPropertyRelative("saturationMultiplier").floatValue = .7f;
            abilities.FindPropertyRelative("flickerChannel").intValue = 1;
            groups.GetArrayElementAtIndex(12).FindPropertyRelative("valueMultiplier").floatValue = .8f;
            data.ApplyModifiedPropertiesWithoutUndo();
            data.Update();

            groups = data.FindProperty("categories");
            Check(groups.arraySize == GamePalette.Categories.Count && (int)PaletteCategory.RegularShields == 5 &&
                (int)PaletteCategory.SpecialShields == 13 && (int)PaletteCategory.Warp == 14 &&
                groups.GetArrayElementAtIndex((int)PaletteCategory.LifeIndicators).FindPropertyRelative("valueMultiplier").floatValue == .8f,
                "Adding special shields and warp preserves the existing serialized slots");
            var warp = groups.GetArrayElementAtIndex((int)PaletteCategory.Warp);
            Check(warp.FindPropertyRelative("saturationMultiplier").floatValue == .7f &&
                warp.FindPropertyRelative("flickerChannel").intValue == 1, "Warp inherits abilities tuning and links");
            warp.FindPropertyRelative("saturationMultiplier").floatValue = 1;
            warp.FindPropertyRelative("flickerChannel").intValue = 0;
            var regular = groups.GetArrayElementAtIndex((int)PaletteCategory.RegularShields);
            var special = groups.GetArrayElementAtIndex((int)PaletteCategory.SpecialShields);
            foreach (var (link, channel) in links)
            {
                Check(special.FindPropertyRelative(link).intValue == channel, "Special shields inherit " + link);
                special.FindPropertyRelative(link).intValue = 0;
            }
            Check(special.FindPropertyRelative("flicker.milliseconds").floatValue == 350 &&
                special.FindPropertyRelative("squash.stretchAmount").floatValue == .35f &&
                Mathf.Approximately(special.FindPropertyRelative("shake.curve").animationCurveValue.Evaluate(.5f), .25f),
                "Special shields retain local effect tuning behind the copied links");
            special.FindPropertyRelative("flicker.milliseconds").floatValue = 175;
            special.FindPropertyRelative("squash.stretchAmount").floatValue = .1f;
            special.FindPropertyRelative("shake.curve").animationCurveValue = ShakeSettings.DefaultCurve;
            data.ApplyModifiedPropertiesWithoutUndo();
            data.Update();
            abilities = groups.GetArrayElementAtIndex((int)PaletteCategory.Abilities);
            Check(abilities.FindPropertyRelative("saturationMultiplier").floatValue == .7f &&
                abilities.FindPropertyRelative("flickerChannel").intValue == 1, "Warp edits leave abilities unchanged");
            foreach (var (link, channel) in links)
                Check(regular.FindPropertyRelative(link).intValue == channel &&
                    special.FindPropertyRelative(link).intValue == 0, "Unlinking special shields preserves regular " + link);
            var blue = GamePalette.Get(EnemyColor.Blue, PaletteCategory.Original);
            Check(GamePalette.Get(EnemyColor.Blue, PaletteCategory.SpecialShields) == GamePalette.AdjustColor(blue, value: .4f) &&
                MimicAbilityVisuals.ShieldBlue == blue && regular.FindPropertyRelative("flicker.milliseconds").floatValue == 350 &&
                regular.FindPropertyRelative("squash.stretchAmount").floatValue == .35f &&
                Mathf.Approximately(regular.FindPropertyRelative("shake.curve").animationCurveValue.Evaluate(.5f), .25f),
                "Unlinking and editing special shields leaves regular shields and their links intact");
        }

        private static void CheckChannels()
        {
            using var fixture = new PaletteCheckSettings();
            var palette = fixture.settings;
            Check(Resources.Load<GamePaletteSettings>(nameof(GamePaletteSettings)).ChannelCount >= 1 &&
                palette.ChannelCount == 1 && palette.ChannelName(1) == "Channel 1",
                "Existing palettes and new palettes have an initial channel");
            Check(palette.RenameChannel(1, "  Channel 2 ") && palette.ChannelName(1) == "Channel 2" &&
                palette.AddChannel() == 2 && palette.ChannelName(2) == "Channel 3",
                "Adding a channel after a rename generates a unique name");
            Check(!palette.RenameChannel(2, " ") && !palette.RenameChannel(2, "independent") &&
                !palette.RenameChannel(2, "channel 2") && !palette.RenameChannel(0, "Invalid"),
                "Empty, reserved and ambiguous channel names are rejected");

            using var data = new SerializedObject(palette);
            var channels = data.FindProperty("channels");
            var one = channels.GetArrayElementAtIndex(0);
            var two = channels.GetArrayElementAtIndex(1);
            var groups = data.FindProperty("categories");
            var enemy = groups.GetArrayElementAtIndex((int)PaletteCategory.Enemy);
            var player = groups.GetArrayElementAtIndex((int)PaletteCategory.Player);
            var local = GamePalette.Get(EnemyColor.Green);
            one.FindPropertyRelative("linkHueToGlobal").boolValue = false;
            one.FindPropertyRelative("hueShift").floatValue = 66;
            two.FindPropertyRelative("flicker.milliseconds").floatValue = 333;
            enemy.FindPropertyRelative("valueMultiplier").floatValue = .3f;
            enemy.FindPropertyRelative("colorChannel").intValue = 1;
            enemy.FindPropertyRelative("flickerChannel").intValue = 2;
            player.FindPropertyRelative("colorChannel").intValue = 1;
            data.ApplyModifiedPropertiesWithoutUndo();
            var shared = GamePalette.AdjustColor(local, 66);
            Check(GamePalette.Get(EnemyColor.Green) == shared &&
                GamePalette.Get(EnemyColor.Green, PaletteCategory.Player) == shared &&
                GamePalette.Get(EnemyColor.Green, PaletteCategory.Background) == local,
                "Channel colors affect just their subscribers");
            Check(palette.RenameChannel(1, "Cool") && palette.RenameChannel(2, "Pulse"), "Rename both channels");
            string snapshot = JsonUtility.ToJson(palette);
            using var reloaded = new PaletteCheckSettings();
            JsonUtility.FromJsonOverwrite(snapshot, reloaded.settings);
            using var restored = new SerializedObject(reloaded.settings);
            var linked = restored.FindProperty("categories").GetArrayElementAtIndex((int)PaletteCategory.Enemy);
            var color = linked.FindPropertyRelative("colorChannel");
            Check(reloaded.settings.ChannelName(color.intValue) == "Cool" &&
                reloaded.settings.ChannelName(linked.FindPropertyRelative("flickerChannel").intValue) == "Pulse" &&
                GamePalette.Get(EnemyColor.Green) == shared &&
                restored.FindProperty("channels").GetArrayElementAtIndex(1).FindPropertyRelative("flicker.milliseconds").floatValue == 333,
                "Renames and both independent links survive serialization");
            foreach (int index in new[] { 0, 99 })
            {
                color.intValue = index;
                restored.ApplyModifiedPropertiesWithoutUndo();
                Check(GamePalette.Get(EnemyColor.Green) == GamePalette.AdjustColor(local, value: .3f) &&
                    GamePalette.Get(EnemyColor.Green, PaletteCategory.Player) == shared,
                    "An independent or missing channel restores only that subscriber's local color");
            }
        }

        private static void CheckFlicker()
        {
            var migrated = JsonUtility.FromJson<FlickerSettings>("{\"rate\":1.19,\"enabled\":true,\"peakSaturation\":0.75,\"peakValue\":1.02}");
            Check(migrated.timing == FlickerTiming.Milliseconds && migrated.enabled &&
                Mathf.Abs(migrated.milliseconds - 1000f / 1.19f) < .001f &&
                migrated.peakSaturation == .75f && migrated.peakValue == 1.02f, "Existing flicker periods and peaks survive migration");
            var effect = new FlickerSettings { milliseconds = 500, peakSaturation = .5f, peakValue = .75f };
            Check(effect.SampleAt(.25) == Vector2.one, "Flicker starts disabled");
            effect.enabled = true;
            Check(effect.SampleAt(0) == Vector2.one && effect.SampleAt(.25) == new Vector2(.5f, .75f) &&
                effect.SampleAt(.5) == Vector2.one, "Two complete cycles per second");
            foreach (int frames in new[] { 30, 60, 120 })
                Check(effect.SampleAt((double)frames / frames + .125) == new Vector2(.75f, .875f),
                    "A quarter cycle is frame-rate independent");
            foreach (var key in GamePalette.Colors)
            {
                var source = GamePalette.StaticColor(key, PaletteCategory.Enemy);
                source.a = .36f;
                Color.RGBToHSV(source, out float hue, out float saturation, out float value);
                var peak = effect.Apply(source, .25);
                Color.RGBToHSV(peak, out float h, out float s, out float v);
                Check(Mathf.Abs(Mathf.DeltaAngle(hue * 360, h * 360)) < .001f &&
                    Mathf.Abs(s - saturation * .5f) < .0001f && Mathf.Abs(v - value * .75f) < .0001f &&
                    peak.a == source.a && effect.Apply(source, .5) == source, key + " keeps hue and opacity throughout flicker");
            }
            effect.peakSaturation = effect.peakValue = 2;
            Check(effect.Apply(new Color(.8f, .2f, .2f, .3f), .25) == new Color(1, 0, 0, .3f) &&
                effect.Apply(Color.gray, .25) == Color.white && effect.Apply(Color.black, .25) == Color.black,
                "Overdriven saturation and value clamp without coloring grays or black");
            effect.peakSaturation = 0;
            effect.peakValue = 1;
            Check(effect.Apply(new Color(.25f, .5f, .1f), .25) == Color.gray,
                "Zero saturation gives neutral gray at the same brightness");
            effect.milliseconds = 0;
            Check(effect.SampleAt(.25) == Vector2.one, "Zero milliseconds bypasses fixed flicker");
            effect.timing = FlickerTiming.BPM;
            var peakSample = new Vector2(0, 1);
            foreach (FlickerBeatLength length in Enum.GetValues(typeof(FlickerBeatLength)))
            {
                effect.beatLength = length;
                double beats = Math.Pow(2, (int)length - 2);
                Check(effect.SampleAt(.31, 0) == peakSample && effect.SampleAt(.71, beats / 2) == Vector2.one &&
                    effect.SampleAt(.85, beats) == peakSample, length + " follows song position independently of elapsed time");
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Palette check failed: " + message);
        }
    }
}
