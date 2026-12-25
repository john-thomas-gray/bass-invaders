using System;
using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    // Indices are serialized in GamePaletteSettings. Append new categories at the end.
    public enum PaletteCategory
    {
        Original = -1,
        Enemy, Player, Border, Menu, Background, RegularShields, Missiles, Text,
        PlayerShot, Particles, Abilities, ColorBars, LifeIndicators, SpecialShields, Warp
    }

    // Interpolate the two displayed colors, so transitions reach the same endpoints
    // as the palette swatches even with independent hue and saturation settings.
    internal readonly struct PaletteBlend
    {
        private readonly Color from, to;
        private readonly float progress;

        public PaletteBlend(Color from, Color to = default, float progress = 0)
        {
            this.from = from;
            this.to = to;
            this.progress = progress;
        }

        public Color For(PaletteCategory category) => GamePalette.ApplyFlicker(StaticFor(category), category);

        public Color StaticFor(PaletteCategory category) => progress <= 0 ? GamePalette.StaticTint(from, category) :
            Color.Lerp(GamePalette.StaticTint(from, category), GamePalette.StaticTint(to, category), progress);
    }

    public static class GamePalette
    {
        public static IReadOnlyList<EnemyColor> Colors { get; } =
            Array.AsReadOnly((EnemyColor[])Enum.GetValues(typeof(EnemyColor)));
        public static IReadOnlyList<PaletteCategory> Categories { get; } = Array.AsReadOnly(
            Array.FindAll((PaletteCategory[])Enum.GetValues(typeof(PaletteCategory)), c => c != PaletteCategory.Original));

        // Load on the first tint request, since Colors can be queried during serialization.
        private static readonly Color[,] AdjustedColors = new Color[Categories.Count, Colors.Count];
        private static readonly PaletteGrade[] Grades = new PaletteGrade[Categories.Count];
        private static bool anyBloom;
        private static readonly Color[,] FlickeringColors = new Color[Categories.Count, Colors.Count];
        private static readonly Vector2[] FlickerSamples = new Vector2[Categories.Count];
        private static readonly int[] FlickerFrames = new int[Categories.Count];
        private static readonly Vector2[] SquashSamples = new Vector2[Categories.Count];
        private static readonly int[] SquashFrames = new int[Categories.Count];
        private static readonly Vector2[] ShakeSamples = new Vector2[Categories.Count];
        private static int shakeFrame = -1, pixelScaleFrame = -1;
        private static float pixelsPerUnit;
        private static bool anyShake;
        private static GamePaletteSettings settings;
        private static volatile bool dirty = true;

#if UNITY_EDITOR
        internal static int Revision { get; private set; }

        // The visual regression fixtures compare the original authored colors.
        // Let them use an in-memory palette without writing to the artist's asset.
        public static GamePaletteSettings EditorSettings
        {
            get { EnsurePalette(); return settings; }
            set { settings = value; dirty = true; Revision++; }
        }

        internal static void Invalidate(GamePaletteSettings changed)
        {
            if (!ReferenceEquals(settings, changed)) return;
            dirty = true;
            Revision++;
        }
#endif

        private static void EnsurePalette()
        {
            if (!dirty) return;
            if (settings == null) settings = Resources.Load<GamePaletteSettings>(nameof(GamePaletteSettings));
            dirty = false;
            Array.Fill(FlickerFrames, -1);
            Array.Fill(SquashFrames, -1);
            shakeFrame = -1;
            anyBloom = false;
            foreach (var category in Categories)
            {
                int index = (int)category;
                Grades[index] = settings != null ? settings.Grade(category) : default;
                anyBloom |= Grades[index].Bloom > 0;
                foreach (var key in Colors)
                {
                    var original = GetBaseColor(key);
                    AdjustedColors[index, (int)key] = settings != null ? Grades[index].Apply(original, (int)key) : original;
                }
            }
        }

        public static Color Get(EnemyColor color) => Get(color, PaletteCategory.Enemy);

        public static Color Get(EnemyColor color, PaletteCategory category)
        {
            if (category == PaletteCategory.Original) return GetBaseColor(color);
            var palette = SampleFlicker(category) ? FlickeringColors : AdjustedColors;
            return palette[(int)category, ColorIndex(color)];
        }

        private static int ColorIndex(EnemyColor color) =>
            (uint)color < Colors.Count ? (int)color : (int)EnemyColor.Yellow;

        public static Color StaticColor(EnemyColor color, PaletteCategory category)
        {
            if (category == PaletteCategory.Original) return GetBaseColor(color);
            EnsurePalette();
            return AdjustedColors[(int)category, ColorIndex(color)];
        }

        // Always start from the authored color, including when several elements follow the same animation.
        public static Color Tint(Color original, PaletteCategory category) =>
            ApplyFlicker(StaticTint(original, category), category);

        internal static Color StaticTint(Color original, PaletteCategory category)
        {
            if (category == PaletteCategory.Original) return original;
            EnsurePalette();
            return settings != null ? Grades[(int)category].Apply(original) : original;
        }

        // For visuals that set an animated alpha after computing their palette tint.
        public static float Opacity(PaletteCategory category)
        {
            EnsurePalette();
            return category == PaletteCategory.Original || settings == null ? 1 : Grades[(int)category].Opacity;
        }

        public static float Bloom(PaletteCategory category)
        {
            EnsurePalette();
            return category == PaletteCategory.Original ? 0 : Grades[(int)category].Bloom;
        }

        internal static bool AnyBloom { get { EnsurePalette(); return anyBloom; } }

        internal static bool FlickerActive(PaletteCategory category)
        {
            if (category == PaletteCategory.Original) return false;
            EnsurePalette();
            return settings != null && settings.Flicker(category).Active && Application.isPlaying;
        }

        internal static FlickerSettings ChannelFlicker(int channel)
        {
            if (channel <= 0) return null;
            EnsurePalette();
            return settings != null ? settings.ChannelFlicker(channel) : null;
        }

        internal static bool UsesFlickerChannel(PaletteCategory category, int channel) =>
            channel > 0 && FlickerActive(category) && settings.Flicker(category) == settings.ChannelFlicker(channel);

        internal static SquashStretchSettings ChannelSquash(int channel)
        {
            if (channel <= 0) return null;
            EnsurePalette();
            return settings != null ? settings.ChannelSquash(channel) : null;
        }

        internal static WiggleSettings ChannelWiggle(int channel)
        {
            if (channel <= 0) return null;
            EnsurePalette();
            return settings != null ? settings.ChannelWiggle(channel) : null;
        }

        internal static Vector2 TongueWidths
        {
            get
            {
                EnsurePalette();
                return settings != null ? settings.TongueWidths :
                    new Vector2(GamePaletteSettings.DefaultTongueBaseWidth, GamePaletteSettings.DefaultTongueEndWidth);
            }
        }

        public static float TongueMaxLength
        {
            get
            {
                EnsurePalette();
                return settings != null ? settings.TongueMaxLength : GamePaletteSettings.DefaultTongueMaxLength;
            }
        }

        internal static WiggleSettings ShotWiggle(out bool linked)
        {
            EnsurePalette();
            linked = false;
            return settings != null ? settings.ShotWiggle(out linked) : null;
        }

        internal static bool UsesSquashChannel(PaletteCategory category, int channel)
        {
            if (category == PaletteCategory.Original || !Application.isPlaying) return false;
            var shared = ChannelSquash(channel);
            return shared != null && shared == settings.Squash(category);
        }

        public static Vector2 SquashScale(PaletteCategory category)
        {
            if (category == PaletteCategory.Original || !Application.isPlaying) return Vector2.one;
            EnsurePalette();
            int index = (int)category, frame = Time.frameCount;
            if (SquashFrames[index] != frame)
            {
                var effect = settings != null ? settings.Squash(category) : null;
                SquashSamples[index] = effect != null && effect.Active ?
                    effect.SampleAt(Time.unscaledTimeAsDouble) : Vector2.one;
                SquashFrames[index] = frame;
            }
            return SquashSamples[index];
        }

        internal static Vector3 SquashScale3(PaletteCategory category)
        {
            var scale = SquashScale(category);
            return new Vector3(scale.x, scale.y, 1);
        }

        internal static ShakeSettings ChannelShake(int channel)
        {
            if (channel <= 0) return null;
            EnsurePalette();
            return settings != null ? settings.ChannelShake(channel) : null;
        }

        // Sample once for both the render callbacks and all GUI passes, even while frozen.
        internal static bool AnyShake
        {
            get
            {
                if (!Application.isPlaying) return false;
                EnsurePalette();
                if (shakeFrame == Time.frameCount) return anyShake;
                shakeFrame = Time.frameCount;
                anyShake = false;
                double now = Time.unscaledTimeAsDouble;
                for (int i = 0; i < ShakeSamples.Length; i++)
                {
                    ShakeSamples[i] = settings != null ? settings.ShakeOffset((PaletteCategory)i, now) : Vector2.zero;
                    anyShake |= ShakeSamples[i] != Vector2.zero;
                }
                return anyShake;
            }
        }

        public static Vector2 ShakeOffset(PaletteCategory category) =>
            category != PaletteCategory.Original && AnyShake ? ShakeSamples[(int)category] : Vector2.zero;

        internal static Vector2 ShakePixels(PaletteCategory category)
        {
            var offset = ShakeOffset(category);
            if (offset == Vector2.zero) return Vector2.zero;
            if (pixelScaleFrame != Time.frameCount)
            {
                pixelScaleFrame = Time.frameCount;
                var camera = Camera.main;
                pixelsPerUnit = camera != null && camera.orthographic ?
                    camera.pixelHeight / (2 * camera.orthographicSize * GameSession.GuiScale) : GameSession.GuiHeight / 12;
            }
            return new Vector2(offset.x, -offset.y) * pixelsPerUnit;
        }

        public static Rect SquashRect(Rect rect, PaletteCategory category)
        {
            rect.position += ShakePixels(category);
            var scale = SquashScale(category);
            if (scale == Vector2.one) return rect;
            var size = Vector2.Scale(rect.size, scale);
            return new Rect(rect.center - size * .5f, size);
        }

        // Every enemy of a given color can reuse the same adjusted swatch for this frame.
        private static bool SampleFlicker(PaletteCategory category)
        {
            if (!FlickerActive(category)) return false;
            int index = (int)category;
            int frame = Time.frameCount;
            if (FlickerFrames[index] == frame) return true;
            var sample = settings.Flicker(category).SampleAt(Time.unscaledTimeAsDouble);
            FlickerSamples[index] = sample;
            for (int key = 0; key < Colors.Count; key++)
                FlickeringColors[index, key] = AdjustColor(AdjustedColors[index, key], 0, sample.x, sample.y);
            FlickerFrames[index] = frame;
            return true;
        }

        internal static Color ApplyFlicker(Color source, PaletteCategory category)
        {
            if (!SampleFlicker(category)) return source;
            var sample = FlickerSamples[(int)category];
            return AdjustColor(source, 0, sample.x, sample.y);
        }

        public static Color AdjustColor(Color color, float hueShift = 0f, float saturation = 1f,
            float value = 1f)
        {
            if (hueShift == 0f && saturation == 1f && value == 1f) return color;

            Color.RGBToHSV(color, out float h, out float s, out float v);
            h = Mathf.Repeat(h + hueShift / 360f, 1f);
            s = Mathf.Clamp01(s * saturation);
            v = Mathf.Clamp01(v * value);
            var result = Color.HSVToRGB(h, s, v);
            result.a = color.a;
            return result;
        }

        public static EnemyColor CycleColor(int index) => Colors[((index % Colors.Count) + Colors.Count) % Colors.Count];

        public static Color MagicFlashColor(GameplayMusicPlayer music, float time, PaletteCategory category = PaletteCategory.Player)
        {
            float phase = music != null && music.InGameplayRun ? Mathf.Max(0, music.BeatPosition) * 4 : time * 10;
            return Get(CycleColor(Mathf.FloorToInt(phase)), category);
        }

        internal static Color GetBaseColor(EnemyColor color)
        {
            switch (color)
            {
                case EnemyColor.Red: return new Color(1f, 0.26f, 0.33f);
                case EnemyColor.Blue: return new Color(0.22f, 0.64f, 1f);
                case EnemyColor.Green: return new Color(0.35f, 0.9f, 0.45f);
                case EnemyColor.Purple: return new Color(0.75f, 0.4f, 1f);
                case EnemyColor.Orange: return new Color(1f, 0.48f, 0.08f);
                default: return new Color(1f, 0.85f, 0.25f);
            }
        }
    }
}
