using UnityEngine;

namespace CandyCruisers
{
    public enum FlickerTiming { Milliseconds, BPM }
    // Serialized values are powers of two relative to a quarter beat.
    // Keep the existing options numbered 0–5 so saved timings do not move.
    public enum FlickerBeatLength
    {
        [InspectorName("1⁄32 beat")] ThirtySecond = -3,
        [InspectorName("1⁄16 beat")] Sixteenth = -2,
        [InspectorName("Quarter beat")] Quarter = 0,
        [InspectorName("Half beat")] Half,
        [InspectorName("1 beat")] One,
        [InspectorName("2 beats")] Two,
        [InspectorName("4 beats")] Four,
        [InspectorName("8 beats")] Eight
    }

    [System.Serializable]
    public abstract class TimedEffectSettings
    {
        public const float DefaultMilliseconds = 1000f;
        public bool enabled;
        [Tooltip("Follow the song's beat or use a fixed duration for each pulse.")]
        public FlickerTiming timing;
        [Range(0f, 5000f), Tooltip("Milliseconds for one full pulse. Zero stops the effect.")]
        public float milliseconds = DefaultMilliseconds;
        [Tooltip("Length of one pulse. The peak is aligned to the song's beat.")]
        public FlickerBeatLength beatLength = FlickerBeatLength.One;

        internal bool Active => enabled && !OpeningWarning.FlickerDisabled &&
            (timing == FlickerTiming.BPM || milliseconds > 0);

        private double BeatsPerCycle => beatLength switch
        {
            FlickerBeatLength.ThirtySecond => 1d / 32,
            FlickerBeatLength.Sixteenth => 1d / 16,
            FlickerBeatLength.Quarter => .25,
            FlickerBeatLength.Half => .5,
            FlickerBeatLength.Two => 2,
            FlickerBeatLength.Four => 4,
            FlickerBeatLength.Eight => 8,
            _ => 1
        };

        protected double Cycle(double seconds, double? songBeat) => timing == FlickerTiming.BPM
            ? (songBeat ?? EffectBeatClock.Beat) / BeatsPerCycle
            : seconds * 1000 / milliseconds;
    }

    [System.Serializable]
    public sealed class FlickerSettings : TimedEffectSettings, ISerializationCallbackReceiver
    {
        public const float DefaultPeakSaturation = .5f;
        public const float DefaultPeakValue = .65f;
        [Range(0f, 2f), Tooltip("Saturation at the peak relative to each current color. Zero is gray. One keeps its saturation.")]
        public float peakSaturation = DefaultPeakSaturation;
        [Range(0f, 2f), Tooltip("Brightness at the peak relative to each current color. Zero is black. One keeps its brightness.")]
        public float peakValue = DefaultPeakValue;

        // Preserve edited rates on assets and components serialized before timing modes were added.
        [SerializeField, HideInInspector] private float rate = -1f;

        void ISerializationCallbackReceiver.OnBeforeSerialize() { }
        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (rate < 0) return;
            timing = FlickerTiming.Milliseconds;
            milliseconds = rate > 0 ? 1000f / rate : 0;
            beatLength = FlickerBeatLength.One;
            rate = -1;
        }

        // Fixed pulses start at rest. Beat pulses peak on the beat, even if
        // an object event starts partway through a cycle.
        public Vector2 SampleAt(double seconds, double? songBeat = null)
        {
            if (!Active) return Vector2.one;
            double cycles = Cycle(seconds, songBeat) + (timing == FlickerTiming.BPM ? .5 : 0);
            float strength = (float)(.5 - .5 * System.Math.Cos(cycles * 2 * System.Math.PI));
            return Vector2.Lerp(Vector2.one, new Vector2(peakSaturation, peakValue), strength);
        }

        public Color Apply(Color source, double seconds)
        {
            var sample = SampleAt(seconds);
            return GamePalette.AdjustColor(source, 0, sample.x, sample.y);
        }
    }

    [System.Serializable]
    public sealed class SquashStretchSettings : TimedEffectSettings
    {
        public const float DefaultSquash = .2f;
        public const float DefaultStretch = .2f;
        [Range(0f, .6f), Tooltip("How much height is lost as the artwork widens.")]
        public float squashAmount = DefaultSquash;
        [Range(0f, .6f), Tooltip("How much height is gained as the artwork narrows.")]
        public float stretchAmount = DefaultStretch;

        // Use the landing animation's width compensation for each axis of the artwork.
        internal static Vector2 ScaleForHeight(float height) => new Vector2(1 / Mathf.Sqrt(height), height);

        public Vector2 SampleAt(double seconds, double? songBeat = null)
        {
            if (!Active) return Vector2.one;
            double angle = Cycle(seconds, songBeat) * 2 * System.Math.PI;
            float wave = (float)(timing == FlickerTiming.BPM ? System.Math.Cos(angle) : System.Math.Sin(angle));
            float amount = Mathf.Clamp(wave > 0 ? squashAmount : stretchAmount, 0, .6f);
            return ScaleForHeight(1 - wave * amount);
        }
    }

    // Categories and event-driven sprites share a single sample of the song clock per frame.
    internal static class EffectBeatClock
    {
        private static GameplayMusicPlayer music;
        private static int frame = -1;
        private static double beat, previewStarted, previewBeat, beatsPerSecond;
        private static bool previewing;

        internal static void Bind(GameplayMusicPlayer player)
        {
            music = player;
            frame = -1;
            previewing = false;
        }

        internal static void Unbind(GameplayMusicPlayer player)
        {
            if (music == player) Bind(null);
        }

        internal static double Beat
        {
            get
            {
                if (frame == Time.frameCount) return beat;
                frame = Time.frameCount;
                double now = Time.unscaledTimeAsDouble;
                if (music == null) return beat = now / AbilityBeatClock.DefaultBeatSeconds;
                if (music.BeatClockRunning)
                {
                    previewing = false;
                    return beat = music.BeatPosition - music.CurrentDownbeatOffsetBeats;
                }

                // Keep a frozen palette preview moving at the paused tempo.
                // Resume sampling the actual beat map as soon as playback resumes.
                if (!previewing)
                {
                    previewing = true;
                    previewStarted = now;
                    previewBeat = music.BeatPosition - music.CurrentDownbeatOffsetBeats;
                    beatsPerSecond = music.CurrentTempo / 60;
                }
                return beat = previewBeat + (now - previewStarted) * beatsPerSecond;
            }
        }
    }

    public sealed class GamePaletteSettings : ScriptableObject
    {
        [SerializeField, Range(-180f, 180f), Tooltip("Rotate linked hues in degrees. Zero keeps the original hues.")]
        private float hueShift;
        [SerializeField, Range(0f, 2f), Tooltip("Zero removes all saturation. One keeps the original saturation.")]
        private float saturationMultiplier = 1f;
        [SerializeField, Range(0f, 2f), Tooltip("Scale brightness. One keeps the original value. Highlights stop at full brightness.")]
        private float valueMultiplier = 1f;
        [SerializeField] private AdvancedColorSettings advancedColor = new AdvancedColorSettings();
        [SerializeField] private int advancedColorChannel;

        [System.Serializable]
        private class Effects
        {
            public bool linkHueToGlobal = true;
            [Range(-180f, 180f), Tooltip("When unlinked, rotate the original hue independently of Global Palette.")]
            public float hueShift;
            [Range(0f, 2f), Tooltip("Multiply global saturation. One leaves it unchanged.")]
            public float saturationMultiplier = 1f;
            [Range(0f, 2f), Tooltip("Multiply global brightness. One leaves it unchanged.")]
            public float valueMultiplier = 1f;
            public AdvancedColorSettings advancedColor = new AdvancedColorSettings();
            public FlickerSettings flicker = new FlickerSettings();
            public SquashStretchSettings squash = new SquashStretchSettings();
            public ShakeSettings shake = new ShakeSettings();
        }

        [System.Serializable]
        private sealed class Category : Effects
        {
            // Zero selects the local settings. Each effect can choose its own source.
            public int colorChannel;
            public int advancedColorChannel;
            public int flickerChannel;
            public int squashChannel;
            public int shakeChannel;
        }

        [System.Serializable]
        private sealed class Channel : Effects
        {
            public string name;
            public WiggleSettings wiggle = new WiggleSettings();

            public Channel()
            {
                // Also initialize effects added after a channel was first saved.
                flicker.enabled = squash.enabled = shake.enabled = true;
            }
        }

        [SerializeField] private Category[] categories = CreateCategories();
        // The tongue is the only category with a deformable line.
        public const float DefaultTongueBaseWidth = .075f;
        public const float DefaultTongueEndWidth = .11f;
        public const float DefaultTongueMaxLength = 8.4f; // From the gameplay mouth at -4.4 to the previous limit at 4.
        [SerializeField, Range(.01f, .5f)] private float tongueBaseWidth = DefaultTongueBaseWidth;
        [SerializeField, Range(.01f, .5f)] private float tongueEndWidth = DefaultTongueEndWidth;
        [SerializeField, Range(.1f, 12f)] private float tongueMaxLength = DefaultTongueMaxLength;
        internal Vector2 TongueWidths => new Vector2(tongueBaseWidth, tongueEndWidth);
        internal float TongueMaxLength => Mathf.Max(.1f, tongueMaxLength);
        [SerializeField] private WiggleSettings wiggle = new WiggleSettings();
        [SerializeField] private int wiggleChannel;
        // Channels are append-only. Subscriptions use their position, never the editable name.
        [SerializeField] private Channel[] channels = { new Channel { name = "Channel 1" } };

        public int ChannelCount => channels.Length;
        private Channel GetChannel(int channel) => channel > 0 && channel <= ChannelCount ? channels[channel - 1] : null;
        public string ChannelName(int channel) => GetChannel(channel)?.name ?? "Independent";
        internal FlickerSettings ChannelFlicker(int channel) => GetChannel(channel)?.flicker;
        internal SquashStretchSettings ChannelSquash(int channel) => GetChannel(channel)?.squash;
        internal ShakeSettings ChannelShake(int channel) => GetChannel(channel)?.shake;
        internal WiggleSettings ChannelWiggle(int channel) => GetChannel(channel)?.wiggle;
        internal WiggleSettings ShotWiggle(out bool linked)
        {
            var shared = ChannelWiggle(wiggleChannel);
            linked = shared != null;
            return shared ?? wiggle;
        }

#if UNITY_EDITOR
        private bool NameTaken(string name, int except = -1)
        {
            for (int i = 0; i <= ChannelCount; i++)
                if (i != except && string.Equals(name, ChannelName(i), System.StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        public int AddChannel()
        {
            int number = ChannelCount + 1;
            while (NameTaken("Channel " + number)) number++;
            System.Array.Resize(ref channels, ChannelCount + 1);
            channels[ChannelCount - 1] = new Channel { name = "Channel " + number };
            GamePalette.Invalidate(this);
            return ChannelCount;
        }

        public bool RenameChannel(int channel, string name)
        {
            var entry = GetChannel(channel);
            if (entry == null || string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            if (NameTaken(name, channel)) return false;
            entry.name = name;
            GamePalette.Invalidate(this);
            return true;
        }
#endif

        private static Category[] CreateCategories()
        {
            var result = new Category[GamePalette.Categories.Count];
            for (int i = 0; i < result.Length; i++) result[i] = new Category();
            return result;
        }

        private void OnEnable() => EnsureCategories();

        private void EnsureCategories()
        {
            int count = categories?.Length ?? 0;
            if (count >= GamePalette.Categories.Count) return;
            System.Array.Resize(ref categories, GamePalette.Categories.Count);
            for (int i = count; i < categories.Length; i++)
            {
                // Copy the old tuning and channel choices once, including the nested shake curve.
                // Later edits to either local effect must not change the other group.
                Category source = (PaletteCategory)i switch
                {
                    PaletteCategory.SpecialShields => categories[(int)PaletteCategory.RegularShields],
                    PaletteCategory.Warp => categories[(int)PaletteCategory.Abilities],
                    _ => null
                };
                categories[i] = source == null ? new Category() : JsonUtility.FromJson<Category>(JsonUtility.ToJson(source));
            }
        }

        internal PaletteGrade Grade(PaletteCategory category)
        {
            var local = categories[(int)category];
            Effects colors = GetChannel(local.colorChannel) ?? (Effects)local;
            // Combine multipliers before clamping.
            return new PaletteGrade(colors.linkHueToGlobal ? hueShift : colors.hueShift,
                saturationMultiplier * colors.saturationMultiplier, valueMultiplier * colors.valueMultiplier,
                GetChannel(advancedColorChannel)?.advancedColor ?? advancedColor,
                GetChannel(local.advancedColorChannel)?.advancedColor ?? local.advancedColor);
        }

        internal Vector2 ShakeOffset(PaletteCategory category, double now)
        {
            var local = categories[(int)category];
            var shared = ChannelShake(local.shakeChannel);
            // Independent categories have distinct paths. Subscribers share the channel's path.
            return shared != null ? shared.SampleAt(now, seed: local.shakeChannel) :
                local.shake.SampleAt(now, seed: -(int)category - 1);
        }

        internal SquashStretchSettings Squash(PaletteCategory category)
        {
            var local = categories[(int)category];
            return ChannelSquash(local.squashChannel) ?? local.squash;
        }

        internal FlickerSettings Flicker(PaletteCategory category)
        {
            var local = categories[(int)category];
            return ChannelFlicker(local.flickerChannel) ?? local.flicker;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            EnsureCategories();
            GamePalette.Invalidate(this);
        }
#endif
    }
}
