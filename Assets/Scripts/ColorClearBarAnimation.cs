using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class FullSetCelebration
    {
        public enum BarOrder { Wave, Random, Varied, ClearOrder }
        public const float StepDuration = 60f / GameplayMusicPlayer.DefaultBeatsPerMinute;
        public const int MaxRewardBars = 6;
        public const float BuildupBeats = 4;
        public const float FirstJumpDelayBeats = 3;
        public const float ShaftExtensionSeconds = .18f;
        public const float ColorTransitionSeconds = .2f;
        public const float JumpIntervalBeats = 2;
        public const float Duration = StepDuration * MaxRewardBars;
        public const float SpikePhase = .5f;
        public const float DefaultPeakScale = 10;
        internal const float PowerDownPeakScale = 5.4f;
        public static float SpikeScale(float phase, float peakScale = DefaultPeakScale)
        {
            float spike = Mathf.Sin(Mathf.Clamp01(phase) * Mathf.PI);
            return 1 + (peakScale - 1) * spike * spike;
        }
        public static float WaveScale(float phase, bool overlap, float peakScale = DefaultPeakScale)
        {
            float riseStart = overlap ? -.35f : 0;
            float envelope = phase < SpikePhase ? SpikePhase * Mathf.InverseLerp(riseStart, SpikePhase, phase) : phase;
            return SpikeScale(envelope, peakScale);
        }
        public float FinalSpikeTime
        {
            get
            {
                if (!Active) return 0;
                float start = colors.Count == 1 ? holdSeconds : stepEnds[colors.Count - 2];
                return Mathf.Lerp(start, PlaybackDuration, SpikePhase);
            }
        }
        private readonly List<EnemyColor> colors = new List<EnemyColor>();
        private float age;
        private float holdSeconds;
        private int startedBars;
        private bool simultaneousPowerDown;
        private bool randomOrder;
        private readonly List<float> stepEnds = new List<float>();
        private readonly List<float> buildupSeconds = new List<float>();
        public float PlaybackDuration => Active ? stepEnds[stepEnds.Count - 1] : 0;
        public static float DurationForBars(float barBeats, float beatDuration) =>
            Mathf.Max(0, barBeats) * Mathf.Max(.0001f, beatDuration);
        private static float BeatDurationForTotal(float duration, int bars) =>
            Mathf.Max(.0001f, Mathf.Max(.0001f, duration) / Mathf.Max(1, bars));
        private readonly System.Random random = new System.Random();
        public event System.Action<EnemyColor> ColorRemoved;
        public event System.Action<EnemyColor> BarStarted;
        public event System.Action<EnemyColor, float> BarSpiked;
        public EnemyColor? LastColor => Active ? colors[colors.Count - 1] : (EnemyColor?)null;
        public bool Active => colors.Count > 0;
        public bool Waiting => Active && age < holdSeconds;
        public bool Finished => Active && age >= PlaybackDuration;
        public float EndingColorProgress => Active ? Mathf.SmoothStep(0, 1,
            Mathf.InverseLerp(Mathf.Max(0, PlaybackDuration - ColorTransitionSeconds), PlaybackDuration, age)) : 0;
        public EnemyColor? EndingColor { get; set; }
        private int Step
        {
            get
            {
                int step = 0;
                while (step < colors.Count - 1 && age >= stepEnds[step]) step++;
                return step;
            }
        }
        public EnemyColor? NextBarColor => Active && !simultaneousPowerDown ?
            colors[Waiting ? 0 : Mathf.Min(Step + 1, colors.Count - 1)] : (EnemyColor?)null;
        public Color Color => NextBarColor.HasValue || Active && Finished ?
            SourceColor.For(PaletteCategory.Player) : UnityEngine.Color.white;
        internal PaletteBlend SourceColor => EndingColor.HasValue && NextBarColor.HasValue && EndingColorProgress > 0 ?
            new PaletteBlend(BarColor.For(PaletteCategory.Original), GamePalette.GetBaseColor(EndingColor.Value), EndingColorProgress) : BarColor;
        private PaletteBlend BarColor
        {
            get
            {
                if (!NextBarColor.HasValue)
                    return new PaletteBlend(Active && Finished ? GamePalette.GetBaseColor(LastColor.Value) : UnityEngine.Color.white);
                int index = Waiting ? 0 : Mathf.Min(Step + 1, colors.Count - 1);
                if (index == 0) return new PaletteBlend(GamePalette.GetBaseColor(colors[0]));
                float start = index == 1 ? holdSeconds : stepEnds[index - 2];
                float duration = Mathf.Min(ColorTransitionSeconds, Mathf.Max(.0001f, stepEnds[index - 1] - start));
                float blend = Mathf.SmoothStep(0, 1, (age - start) / duration);
                return new PaletteBlend(GamePalette.GetBaseColor(colors[index - 1]), GamePalette.GetBaseColor(colors[index]), blend);
            }
        }
        public bool SimultaneousPowerDown => Active && simultaneousPowerDown;
        public float PowerDownProgress => SimultaneousPowerDown ?
            Mathf.Clamp01((age - holdSeconds) / Mathf.Max(.0001f, PlaybackDuration - holdSeconds)) : 0;
        public float PowerDownProgressFor(EnemyColor color)
        {
            int index = colors.IndexOf(color);
            if (!Active || index < 0) return 0;
            if (SimultaneousPowerDown) return PowerDownProgress;
            float start = index == 0 ? holdSeconds : stepEnds[index - 1];
            float peak = Mathf.Lerp(start, stepEnds[index], .5f);
            return Mathf.Clamp01((age - peak) / Mathf.Max(.0001f, stepEnds[index] - peak));
        }
        public bool IsNextBar(EnemyColor color) => Active && !Finished && !simultaneousPowerDown &&
            colors.IndexOf(color) == (Waiting ? 0 : Step + 1);
        public float ShaftExtensionFor(EnemyColor color)
        {
            if (!IsNextBar(color)) return 0;
            int index = colors.IndexOf(color);
            float appeared = index == 0 ? 0 : index == 1 ? holdSeconds : stepEnds[index - 2];
            float t = Mathf.Clamp01((age - appeared) / ShaftExtensionSeconds);
            return 1 - Mathf.Pow(1 - t, 3);
        }
        public float IlluminationFor(EnemyColor color)
        {
            int index = colors.IndexOf(color);
            if (!Active || simultaneousPowerDown || index < 0 || age >= stepEnds[index]) return 0;
            float start = index == 0 ? holdSeconds : stepEnds[index - 1];
            if (age < start)
                return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start - buildupSeconds[index], start, age));
            float phase = (age - start) / Mathf.Max(.0001f, stepEnds[index] - start);
            return 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.5f, 1, phase));
        }
        public void Begin(List<EnemyColor> earned, EnemyColor[] plan = null, float duration = -1,
            float[] beatDurations = null, float holdDuration = 0, bool simultaneousPowerDown = false,
            BarOrder order = BarOrder.Wave, float[] buildupDurations = null)
        {
            colors.Clear(); colors.AddRange(earned); age = 0; startedBars = 0; EndingColor = null;
            holdSeconds = Mathf.Max(0, holdDuration);
            this.simultaneousPowerDown = simultaneousPowerDown;
            randomOrder = !simultaneousPowerDown && colors.Count > 1 &&
                (order == BarOrder.Random || order == BarOrder.Varied && random.Next(2) == 0);
            float totalDuration = duration >= 0 ? duration : DurationForBars(colors.Count, StepDuration);
            float fallback = BeatDurationForTotal(totalDuration - holdSeconds, colors.Count);
            stepEnds.Clear(); buildupSeconds.Clear();
            float end = holdSeconds;
            for (int i = 0; i < colors.Count; i++)
            {
                if (simultaneousPowerDown)
                {
                    stepEnds.Add(Mathf.Max(.0001f, totalDuration));
                    continue;
                }
                float step = beatDurations != null && beatDurations.Length == colors.Count ? beatDurations[i] : fallback;
                end += Mathf.Max(.0001f, step);
                stepEnds.Add(end);
            }
            float defaultBuildup = BuildupBeats * (colors.Count > 0 ? stepEnds[0] - holdSeconds : fallback);
            for (int i = 0; i < colors.Count; i++)
                buildupSeconds.Add(Mathf.Max(.0001f, buildupDurations != null && buildupDurations.Length == colors.Count
                    ? buildupDurations[i] : defaultBuildup));
            // Clear-order playback keeps the fleet's chronological reward history.
            if (!simultaneousPowerDown && order == BarOrder.ClearOrder) return;
            colors.Sort();
            if (!simultaneousPowerDown && !randomOrder)
            {
                // Match the left-to-right slot order; the session reserves the final color in the next fleet.
                return;
            }
            for (int i = colors.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                var swap = colors[i]; colors[i] = colors[j]; colors[j] = swap;
            }
            if (randomOrder)
            {
                // A random variation should visibly differ from the regular left-to-right wave.
                bool sorted = true;
                for (int i = 1; i < colors.Count; i++)
                    if (colors[i - 1].CompareTo(colors[i]) > 0) { sorted = false; break; }
                if (sorted)
                { var swap = colors[0]; colors[0] = colors[1]; colors[1] = swap; }
                return;
            }
            // Prefer a final color already in the reserved fleet without consuming gameplay random numbers.
            if (plan != null)
                for (int i = colors.Count - 1; i >= 0; i--)
                    if (System.Array.IndexOf(plan, colors[i]) >= 0)
                    { var swap = colors[colors.Count - 1]; colors[colors.Count - 1] = colors[i]; colors[i] = swap; break; }
        }
        public void PowerDownRemaining(EnemyColor missedColor, float duration)
        {
            int index = colors.IndexOf(missedColor);
            if (index < 0 || simultaneousPowerDown) return;
            Begin(colors.GetRange(index, colors.Count - index), duration: duration, simultaneousPowerDown: true);
        }
        public void Reset() { EndingColor = null; colors.Clear(); stepEnds.Clear(); buildupSeconds.Clear(); age = 0; holdSeconds = 0; startedBars = 0; simultaneousPowerDown = randomOrder = false; }
        public void Tick(float seconds)
        {
            float previous = age;
            age += Mathf.Max(0, seconds);
            // Walk chronological removal boundaries, including those crossed by a long frame.
            for (int index = 0; Active && index < colors.Count; index++)
            {
                float removalTime = stepEnds[index];
                float start = index == 0 ? holdSeconds : stepEnds[index - 1];
                if (!simultaneousPowerDown && index >= startedBars && age >= start)
                {
                    startedBars = index + 1;
                    BarStarted?.Invoke(colors[index]);
                }
                float spikeTime = start + (removalTime - start) * SpikePhase;
                if (!simultaneousPowerDown && previous < spikeTime && age >= spikeTime)
                {
                    BarSpiked?.Invoke(colors[index], removalTime - start);
                    // A missed bounce can replace the sequence during the spike callback.
                    if (simultaneousPowerDown) return;
                }
                if (previous < removalTime && age >= removalTime) ColorRemoved?.Invoke(colors[index]);
            }
        }
        public bool Visible(EnemyColor color)
        {
            int index = colors.IndexOf(color);
            return !Active || index >= 0 && age < stepEnds[index];
        }
        public Rect Present(EnemyColor color, Rect resting, float peakScale = DefaultPeakScale)
        {
            int index = colors.IndexOf(color);
            if (!Active || index < 0) return resting;
            if (simultaneousPowerDown)
            {
                float progress = Mathf.Clamp01((age - holdSeconds) / Mathf.Max(.0001f, PlaybackDuration - holdSeconds));
                float rise = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress / .18f));
                float fall = Mathf.SmoothStep(0, 1, Mathf.Clamp01((progress - .18f) / .82f));
                float spike = rise * (1 - fall);
                float spikeHeight = resting.height * Mathf.Lerp(1, PowerDownPeakScale, spike);
                return new Rect(resting.x, resting.yMax - spikeHeight, resting.width, spikeHeight);
            }
            float start = index == 0 ? holdSeconds : stepEnds[index - 1];
            float end = stepEnds[index];
            // Anticipate the next rise without moving any beat-counted removal or reward.
            float phase = (age - start) / Mathf.Max(.0001f, end - start);
            float height = resting.height * WaveScale(phase, !randomOrder && index > 0, peakScale);
            return new Rect(resting.x, resting.yMax - height, resting.width, height);
        }
    }

    // Interpolate each color's share of the row so neighboring bars never overlap.
    public sealed class ColorClearBarLayoutAnimation
    {
        private static readonly EnemyColor[] AllColors = (EnemyColor[])System.Enum.GetValues(typeof(EnemyColor));
        private readonly List<EnemyColor> colors = new List<EnemyColor>();
        private readonly float[] fromWidths = new float[AllColors.Length];
        private readonly float[] toWidths = new float[AllColors.Length];
        private readonly float[] fromGaps = new float[AllColors.Length];
        private readonly float[] toGaps = new float[AllColors.Length];
        private float elapsed, duration;
        public bool Active => elapsed < duration;
        public IReadOnlyList<EnemyColor> Colors => colors;
        private float Progress => Active ? Mathf.SmoothStep(0, 1, elapsed / duration) : 1;

        public void Reset()
        {
            elapsed = duration = 0;
            colors.Clear();
        }

        public void Begin(IReadOnlyList<EnemyColor> outgoing, IReadOnlyList<EnemyColor> incoming, float seconds)
        {
            if (outgoing.Count == 0 || incoming.Count == 0) { Reset(); return; }
            float progress = Progress;
            bool changed = false;
            colors.Clear();
            for (int i = 0; i < AllColors.Length; i++)
            {
                var color = AllColors[i];
                float oldWidth = Share(outgoing, color);
                float newWidth = Share(incoming, color);
                fromWidths[i] = Active ? Mathf.Lerp(fromWidths[i], toWidths[i], progress) : oldWidth;
                fromGaps[i] = Active ? Mathf.Lerp(fromGaps[i], toGaps[i], progress) : oldWidth > 0 ? 2 : 0;
                toWidths[i] = newWidth;
                toGaps[i] = newWidth > 0 ? 2 : 0;
                changed |= fromWidths[i] != newWidth || fromGaps[i] != toGaps[i];
                if (fromWidths[i] > 0 || newWidth > 0) colors.Add(color);
            }
            if (!changed) { Reset(); return; }
            elapsed = 0;
            duration = Mathf.Max(.0001f, seconds);
        }

        private static float Share(IReadOnlyList<EnemyColor> palette, EnemyColor color)
        {
            foreach (var entry in palette)
                if (entry == color) return 1f / palette.Count;
            return 0;
        }

        public void Tick(float seconds) => elapsed = Mathf.Min(duration, elapsed + Mathf.Max(0, seconds));

        public Rect Present(Rect row, EnemyColor color)
        {
            float progress = Progress;
            float x = row.x;
            for (int i = 0; i < AllColors.Length; i++)
            {
                float span = row.width * Mathf.Lerp(fromWidths[i], toWidths[i], progress);
                if (AllColors[i] == color)
                {
                    float gap = Mathf.Lerp(fromGaps[i], toGaps[i], progress);
                    return new Rect(x, row.y, Mathf.Max(0, span - gap), 5);
                }
                x += span;
            }
            return new Rect(row.x, row.y, 0, 5);
        }
    }

    public sealed class ColorClearBarAnimation
    {
        public const float Duration = .65f;
        public event System.Action<EnemyColor, float> BarSpiked;
        private readonly Dictionary<EnemyColor, float> ages = new Dictionary<EnemyColor, float>();
        public void Reset() => ages.Clear();
        public void Begin(EnemyColor color) => ages[color] = 0;
        public bool IsActive(EnemyColor color) => ages.TryGetValue(color, out float age) && age < Duration;
        public void Tick(float seconds)
        {
            foreach (EnemyColor color in System.Enum.GetValues(typeof(EnemyColor)))
                if (ages.TryGetValue(color, out float previous))
                {
                    float age = Mathf.Min(Duration, previous + Mathf.Max(0, seconds));
                    ages[color] = age;
                    float spikeTime = Duration * FullSetCelebration.SpikePhase;
                    if (previous < spikeTime && age >= spikeTime) BarSpiked?.Invoke(color, Duration);
                }
        }
        public float IlluminationFor(EnemyColor color)
        {
            if (!IsActive(color)) return 0;
            float phase = ages[color] / Duration;
            return Mathf.SmoothStep(0, 1, 1 - Mathf.Abs(2 * phase - 1));
        }
        private static readonly int[] MajorScale = { 0, 2, 4, 5, 7, 9 };
        public static float TonePitch(int bars) => Mathf.Pow(2, MajorScale[Mathf.Clamp(bars - 1, 0, 5)] / 12f);
        public Rect Present(EnemyColor color, Rect resting, float peakScale = FullSetCelebration.DefaultPeakScale)
        {
            if (!ages.TryGetValue(color, out float age) || age >= Duration) return resting;
            float t = age / Duration;
            float height = resting.height * FullSetCelebration.WaveScale(t, false, peakScale);
            return new Rect(resting.x, resting.yMax - height, resting.width, height);
        }
    }
}
