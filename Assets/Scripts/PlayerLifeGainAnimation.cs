using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerLifeGainAnimation
    {
        public int Slot { get; private set; } = -1;
        public int BarIndex { get; private set; }
        public int BarCount { get; private set; } = 1;
        public float Age { get; private set; }
        public float LaunchAt { get; private set; }
        public float FinishAt { get; private set; }
        public float EnterAt { get; private set; }
        private AudioClip musicClip;
        private float musicSeconds;
        private bool overlappingWave;
        private float entranceScreenSpeed;
        public bool Active => Slot >= 0 && Age < FinishAt;
        public bool Visible => Active && Age >= EnterAt;
        public float EntranceProgress => Mathf.Clamp01((Age - EnterAt) / Mathf.Max(.0001f, LaunchAt - EnterAt));
        public float TravelProgress => Mathf.Clamp01((Age - LaunchAt) / Mathf.Max(.0001f, FinishAt - LaunchAt));
        public float Rotation => 0;
        public static Rect StageClip(Rect bars, float screenHeight) => new Rect(bars.x - 8, 0, bars.width + 16, screenHeight);

        public void Begin(int slot, GameplayMusicPlayer music = null, float launchDelay = -1,
            int barIndex = 0, int barCount = 1, bool overlappingWave = false, float entranceDuration = -1, float screenWidthsPerSecond = 0)
        {
            Reset();
            if (slot < 0 || slot >= PlayerMovement.MaxExtraLives) return;
            Slot = slot; BarCount = Mathf.Max(1, barCount); BarIndex = Mathf.Clamp(barIndex, 0, BarCount - 1);
            this.overlappingWave = overlappingWave;
            entranceScreenSpeed = Mathf.Max(0, screenWidthsPerSecond);
            float beat = music != null ? music.BeatDuration : FullSetCelebration.StepDuration;
            LaunchAt = launchDelay >= 0 ? launchDelay : beat;
            EnterAt = Mathf.Max(0, LaunchAt - (entranceDuration >= 0 ? entranceDuration : LaunchAt));
            FinishAt = LaunchAt + 2 * beat;
            if (music == null || !music.BeatClockRunning || music.Source.clip == null) return;
            musicClip = music.Source.clip;
            musicSeconds = music.PlaybackSeconds;
            float launchSeconds = musicSeconds + LaunchAt;
            float launchBeat = music.BeatPositionAtTime(launchSeconds);
            FinishAt = music.SecondsAtBeat(launchBeat + 2) - musicSeconds;
        }

        public void Reset() { Slot = -1; Age = 0; musicClip = null; overlappingWave = false; }
        public void Tick(float seconds, GameplayMusicPlayer music = null)
        {
            if (!Active) return;
            seconds = Mathf.Max(0, seconds);
            if (musicClip != null)
            {
                if (music != null && music.TryAdvancePlayback(musicClip, ref musicSeconds, out float elapsed))
                {
                    seconds = elapsed;
                }
                else musicClip = null;
            }
            Age = Mathf.Min(FinishAt, Age + seconds);
        }

        public static float EntranceDurationFor(Rect bars, Vector2 size, float screenWidth,
            float pixelsPerSecond, int barIndex, int barCount)
        {
            var tile = GameSession.ColorClearBarSlotRect(bars.x, bars.y, bars.width, barCount, barIndex);
            return Mathf.Max(.0001f, (screenWidth + size.x / 2 + 1 - tile.center.x) / Mathf.Max(.0001f, pixelsPerSecond));
        }

        public Rect DisplayRect(Rect resting, Rect bars, Vector2 incomingSize, float screenWidth,
            Rect? fieldBounds = null, float growth = 1, float peakScale = FullSetCelebration.DefaultPeakScale)
        {
            var tile = GameSession.ColorClearBarSlotRect(bars.x, bars.y, bars.width, BarCount, BarIndex);
            float tileTop = tile.yMax - tile.height * FullSetCelebration.WaveScale(FullSetCelebration.SpikePhase, overlappingWave, peakScale);
            var takeoff = new Vector2(tile.center.x, tileTop - incomingSize.y * growth / 2);
            if (Age < LaunchAt)
            {
                // Constant horizontal speed, with no easing or spin on the approach.
                var start = new Vector2(screenWidth + incomingSize.x / 2 + 1, tile.yMin - incomingSize.y * growth / 2);
                var center = Vector2.Lerp(start, takeoff, EntranceProgress);
                if (entranceScreenSpeed > 0)
                    center.x = takeoff.x + (LaunchAt - Age) * screenWidth * entranceScreenSpeed;
                return new Rect(center - incomingSize / 2, incomingSize);
            }

            var landing = fieldBounds.HasValue
                ? PlayerLifeIcons.ConstrainLossRect(resting, fieldBounds.Value, growth: growth) : resting;
            float t = TravelProgress;
            // One ballistic arc: pass above the tally, then fall into the reserved blank slot.
            float apex = landing.yMin - landing.height * Mathf.Max(1.25f, growth);
            if (fieldBounds.HasValue)
                apex = Mathf.Max(apex, fieldBounds.Value.yMin + landing.height * Mathf.Max(1.25f, growth) / 2);
            float up = Mathf.Sqrt(Mathf.Max(.0001f, takeoff.y - apex));
            float down = Mathf.Sqrt(Mathf.Max(.0001f, landing.center.y - apex));
            float vertical = (up + down) * t - up;
            var position = new Vector2(Mathf.Lerp(takeoff.x, landing.center.x, t), apex + vertical * vertical);
            // Reach tally size before the apex so the whole character can clear the tally ledge.
            var size = Vector2.Lerp(incomingSize, landing.size, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .7f)));
            var rect = new Rect(position - size / 2, size);
            return fieldBounds.HasValue
                ? PlayerLifeIcons.ConstrainLossRect(rect, fieldBounds.Value, growth: growth) : rect;
        }
    }
}
