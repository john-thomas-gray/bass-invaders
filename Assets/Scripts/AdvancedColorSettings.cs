using System;
using UnityEngine;

namespace CandyCruisers
{
    [Serializable]
    public sealed class AdvancedColorSettings
    {
        [Range(0, 2), Tooltip("Expand or compress the range around middle gray.")]
        public float contrast = 1;
        [Range(-1, 1), Tooltip("Boost or soften muted colors more than saturated ones.")]
        public float vibrance;
        [Range(.25f, 3), Tooltip("Above 1 brightens midtones, below 1 darkens them.")]
        public float gamma = 1;
        [Range(-1, 1), Tooltip("Cool blue to warm orange.")]
        public float temperature;
        [Range(-1, 1), Tooltip("Green to magenta.")]
        public float tint;
        [Range(0, 1), Tooltip("Output level of black. Raise it to soften dark colors.")]
        public float blackLevel;
        [Range(0, 1), Tooltip("Output level of white. Lower it to soften highlights.")]
        public float whiteLevel = 1;
        [Range(0, 1), Tooltip("Multiply the artwork's opacity, including animated fades.")]
        public float opacity = 1;
        [Range(0, 2), Tooltip("Brighten the artwork itself. Use Bloom for a halo around it.")]
        public float emission;
        [Range(0, 2), Tooltip("Glow around bright artwork. Zero disables the glow.")]
        public float bloom;
        [ColorUsage(false)] public Color shadowTint = Color.white;
        [Range(0, 1)] public float shadowStrength;
        [ColorUsage(false)] public Color highlightTint = Color.white;
        [Range(0, 1)] public float highlightStrength;
        [Range(0, 32), Tooltip("Number of steps per color component. Zero or one keeps the full range.")]
        public int quantization;
        [Tooltip("Keep pure white palette colors white, even with a reduced Value or White Level.")]
        public bool preserveWhites;
        [Tooltip("Keep pure black palette colors black, even with lifted shadows.")]
        public bool preserveBlacks;

        [Serializable]
        public sealed class Swatch
        {
            [Range(-180, 180)] public float hueShift;
            [Range(0, 2)] public float saturationMultiplier = 1;
            [Range(0, 2)] public float valueMultiplier = 1;
            [Tooltip("Substitute the selected color and retain the brightness of its shades.")]
            public bool replace;
            [ColorUsage(false)] public Color replacement;
            internal bool Edited => replace || hueShift != 0 || saturationMultiplier != 1 || valueMultiplier != 1;
        }

        public Swatch[] colors = CreateSwatches();

        private static Swatch[] CreateSwatches()
        {
            var swatches = new Swatch[GamePalette.Colors.Count];
            foreach (var key in GamePalette.Colors)
                swatches[(int)key] = new Swatch { replacement = GamePalette.GetBaseColor(key) };
            return swatches;
        }

        internal bool HasSwatchEdits()
        {
            foreach (var swatch in colors)
                if (swatch.Edited) return true;
            return false;
        }

        internal bool HasGrading => contrast != 1 || vibrance != 0 || gamma != 1 || temperature != 0 ||
            tint != 0 || blackLevel != 0 || whiteLevel != 1 || shadowStrength > 0 || highlightStrength > 0 ||
            quantization >= 2 || emission > 0;

        internal Color Grade(Color color)
        {
            if (vibrance != 0)
            {
                Color.RGBToHSV(color, out float h, out float s, out float v);
                color = Color.HSVToRGB(h, s + vibrance * s * (1 - s), v);
            }
            color.r = Tone(color.r + .2f * temperature + .1f * tint);
            color.g = Tone(color.g + .04f * temperature - .2f * tint);
            color.b = Tone(color.b - .2f * temperature + .1f * tint);
            if (shadowStrength > 0 || highlightStrength > 0)
            {
                float light = color.grayscale;
                color = Color.Lerp(color, shadowTint, shadowStrength * Mathf.Clamp01(1 - 2 * light));
                color = Color.Lerp(color, highlightTint, highlightStrength * Mathf.Clamp01(2 * light - 1));
            }
            if (emission > 0)
            {
                // The game uses unlit sprites with bounded colors. Lift the bright core toward
                // white so even a swatch already at full value can look luminous.
                color = Color.Lerp(color, Color.white, .35f * emission * color.maxColorComponent);
            }
            if (quantization >= 2)
            {
                float steps = quantization - 1;
                color.r = Mathf.Round(color.r * steps) / steps;
                color.g = Mathf.Round(color.g * steps) / steps;
                color.b = Mathf.Round(color.b * steps) / steps;
            }
            return color;
        }

        private float Tone(float component)
        {
            component = Mathf.Clamp01((component - .5f) * contrast + .5f);
            if (gamma != 1) component = Mathf.Pow(component, 1 / gamma);
            return Mathf.Lerp(blackLevel, whiteLevel, component);
        }
    }

    // Resolve subscriptions and check for neutral controls once per palette edit.
    internal readonly struct PaletteGrade
    {
        private readonly float hue, saturation, value;
        private readonly AdvancedColorSettings global, local;
        private readonly bool swatches, gradeGlobal, gradeLocal, keepWhite, keepBlack;
        public readonly float Opacity, Bloom;

        internal PaletteGrade(float hue, float saturation, float value,
            AdvancedColorSettings global, AdvancedColorSettings local)
        {
            this.hue = hue;
            this.saturation = saturation;
            this.value = value;
            this.global = global;
            this.local = global == local ? null : local;
            swatches = global.HasSwatchEdits() || this.local?.HasSwatchEdits() == true;
            gradeGlobal = global.HasGrading;
            gradeLocal = this.local?.HasGrading == true;
            keepWhite = global.preserveWhites || local.preserveWhites;
            keepBlack = global.preserveBlacks || local.preserveBlacks;
            Opacity = global.opacity * (this.local?.opacity ?? 1);
            Bloom = Mathf.Min(2, global.bloom + (this.local?.bloom ?? 0));
        }

        public Color Apply(Color source, int key = -1)
        {
            float alpha = source.a * Opacity;
            if (keepWhite && source.r == 1 && source.g == 1 && source.b == 1 ||
                keepBlack && source.r == 0 && source.g == 0 && source.b == 0)
                return new Color(source.r, source.g, source.b, alpha);

            float rotation = hue, sat = saturation, brightness = value;
            if (swatches)
            {
                if (key < 0) key = ClosestHue(source);
                if (key >= 0)
                {
                    var first = global.colors[key];
                    var second = local?.colors[key];
                    var replacement = second?.replace == true ? second : first;
                    if (replacement.replace)
                    {
                        float shade = source.maxColorComponent / GamePalette.GetBaseColor((EnemyColor)key).maxColorComponent;
                        source = replacement.replacement * shade;
                    }
                    rotation += first.hueShift + (second?.hueShift ?? 0);
                    sat *= first.saturationMultiplier * (second?.saturationMultiplier ?? 1);
                    brightness *= first.valueMultiplier * (second?.valueMultiplier ?? 1);
                }
            }
            var color = GamePalette.AdjustColor(source, rotation, sat, brightness);
            if (gradeGlobal) color = global.Grade(color);
            if (gradeLocal) color = local.Grade(color);
            color.a = alpha;
            return color;
        }

        // Resolve blended artwork from the authored hue, before any rotation or replacement.
        // Grays have no hue and must never be mistaken for red.
        private static readonly float[] Hues = BaseHues();

        private static float[] BaseHues()
        {
            var hues = new float[GamePalette.Colors.Count];
            foreach (var key in GamePalette.Colors)
                Color.RGBToHSV(GamePalette.GetBaseColor(key), out hues[(int)key], out _, out _);
            return hues;
        }

        private static int ClosestHue(Color color)
        {
            Color.RGBToHSV(color, out float hue, out float saturation, out _);
            if (saturation < .01f) return -1;
            int closest = 0;
            float best = 1;
            for (int i = 0; i < Hues.Length; ++i)
            {
                float distance = Mathf.Abs(hue - Hues[i]);
                distance = Mathf.Min(distance, 1 - distance);
                if (distance >= best) continue;
                best = distance;
                closest = i;
            }
            return closest;
        }
    }
}
