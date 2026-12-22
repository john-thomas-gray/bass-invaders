using System;
using System.Reflection;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayerLifeRewardChecks
    {
        public static void Run()
        {
            CheckTrajectory(); CheckEntranceSpeed(); CheckFlipContainment(); CheckFinalBarContact(); CheckCancellation();
            foreach (bool full in new[] { false, true })
            foreach (bool room in new[] { false, true }) CheckSession(full, room);
            if (Application.isPlaying) CheckMusicClock();
            Debug.Log("Life reward checks passed: offscreen entrance, final-spike launch, slot arrival, full-cap flip, partial sets, queues, cancellation and soundtrack clock.");
        }

        private static void CheckTrajectory()
        {
            foreach (var screen in new[] { new Vector2(390, 844), new Vector2(960, 540) })
            foreach (bool overlap in new[] { false, true })
            for (int barIndex = 0; barIndex < 3; barIndex++)
            {
                var gain = new PlayerLifeGainAnimation();
                gain.Begin(1, launchDelay: 1, barIndex: barIndex, barCount: 3, overlappingWave: overlap);
                var resting = PlayerLifeIcons.IconRect(PlayerLifeIcons.RowRect(12, 0, (int)screen.y), 1);
                var bars = new Rect(20, screen.y - 20, screen.x - 40, 5);
                var size = new Vector2(40, 32);
                gain.Tick(gain.EnterAt);
                var stage = PlayerLifeGainAnimation.StageClip(bars, screen.y);
                var entrance = gain.DisplayRect(resting, bars, size, screen.x);
                Check(gain.Visible && entrance.xMin > screen.x,
                    "New life starts completely off screen");
                gain.Tick(gain.LaunchAt - gain.Age);
                var contact = gain.DisplayRect(resting, bars, size, screen.x);
                var bar = GameSession.ColorClearBarSlotRect(bars.x, bars.y, bars.width, 3, barIndex);
                Check(bar.Contains(new Vector2(contact.center.x, bar.center.y)) && entrance.center.x > contact.center.x,
                    "Reward enters from the right and reaches the final bar in every display slot");
                Near(contact.yMax, bar.yMax - bar.height * FullSetCelebration.WaveScale(FullSetCelebration.SpikePhase, overlap),
                    "Feet touch the rising bar for both single-bar and overlapping waves, independent of the display slot");
                gain.Tick((gain.FinishAt - gain.Age) / 2);
                Check(gain.DisplayRect(resting, bars, size, screen.x).center.y < contact.center.y,
                    "Final spike launches the new life upward");
                Check(gain.Rotation == 0, "The rebuilt bounce stays upright without the old spin");
                gain.Tick((gain.FinishAt - gain.Age) * .8f);
                Check(gain.DisplayRect(resting, bars, size, screen.x).center.y < resting.center.y,
                    "Incoming life clears the tally ledge before descending onto it");
                gain.Tick(100);
                Check(!gain.Active && Vector2.Distance(gain.DisplayRect(resting, bars, size, screen.x).center, resting.center) < .001f,
                    "Reward lands exactly in the life tally");
            }
        }

        private static void CheckEntranceSpeed()
        {
            foreach (float width in new[] { 390f, 960f, 2622f })
            foreach (float playerSpeed in new[] { 5f, 12f })
            for (int count = 1; count <= FullSetCelebration.MaxRewardBars; count++)
            for (int index = 0; index < count; index++)
            {
                var bars = new Rect(20, 500, width - 40, 5);
                var size = new Vector2(40, 32);
                float pixelsPerSecond = playerSpeed * width / 6;
                float entrance = PlayerLifeGainAnimation.EntranceDurationFor(bars, size, width, pixelsPerSecond, index, count);
                var gain = new PlayerLifeGainAnimation();
                gain.Begin(0, launchDelay: entrance + .5f, barIndex: index, barCount: count, entranceDuration: entrance,
                    screenWidthsPerSecond: pixelsPerSecond / width);
                var resting = new Rect(30, 50, 20, 20);
                gain.Tick(gain.EnterAt);
                var start = gain.DisplayRect(resting, bars, size, width);
                Check(start.xMin > width, "The entrance begins outside the screen");
                gain.Tick(entrance * .25f);
                var quarter = gain.DisplayRect(resting, bars, size, width);
                gain.Tick(entrance * .25f);
                // A live player pulse must not alter the incoming character's horizontal speed.
                var half = gain.DisplayRect(resting, bars, size * 1.1f, width);
                Near(start.center.x - quarter.center.x, pixelsPerSecond * entrance * .25f,
                    "Entrance matches the configured player movement speed");
                Near(quarter.center.x - half.center.x, pixelsPerSecond * entrance * .25f,
                    "Entrance does not ease or accelerate");
            }
        }

        private static void CheckFlipContainment()
        {
            var cameraObject = new GameObject("One-up border camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.enabled = false; camera.orthographic = true;
            try
            {
                foreach (var screen in new[] { new Vector2(320, 320), new Vector2(390, 844),
                    new Vector2(1280, 720), new Vector2(1206, 2622), new Vector2(2622, 1206) })
                foreach (bool mobile in new[] { false, true })
                {
                    camera.aspect = screen.x / screen.y;
                    camera.orthographicSize = Mathf.Max(6, 3.3f / camera.aspect);
                    camera.transform.position = new Vector3(0, mobile ? .35f : 0, -10);
                    float scale = GameSession.GuiScaleFor(mobile, screen.x, screen.y);
                    float width = screen.x / scale, height = screen.y / scale;
                    var field = PlayerLifeIcons.LossPlayfieldRect(camera, width, height);
                    var header = camera.WorldToViewportPoint(new Vector3(-3, 5.3f));
                    var row = PlayerLifeIcons.RowRect(header.x * width + 10, (1 - header.y) * height, (int)height);
                    var left = camera.WorldToViewportPoint(new Vector3(-3, -5.25f));
                    var right = camera.WorldToViewportPoint(new Vector3(3, -5.25f));
                    var bars = new Rect(left.x * width + 10, (1 - left.y) * height, (right.x - left.x) * width - 20, 5);
                    var size = new Vector2(width, height) * (.8f / (camera.orthographicSize * 2));
                    size.x /= camera.aspect;
                    foreach (int frameRate in new[] { 30, 60, 120 })
                    for (int slot = 0; slot < PlayerMovement.MaxExtraLives; slot++)
                    for (int barIndex = 0; barIndex < FullSetCelebration.MaxRewardBars; barIndex++)
                    {
                        var gain = new PlayerLifeGainAnimation();
                        gain.Begin(slot, launchDelay: 1, barIndex: barIndex, barCount: FullSetCelebration.MaxRewardBars);
                        gain.Tick(gain.LaunchAt);
                        var resting = PlayerLifeIcons.IconRect(row, slot);
                        const float growth = 1.35f;
                        bool clearedTally = false;
                        while (true)
                        {
                            var rect = gain.DisplayRect(resting, bars, size, width, field, growth);
                            CheckInside(rect, field, gain.Rotation, 1, growth);
                            clearedTally |= rect.center.y + rect.height * growth / 2 < resting.yMin;
                            float t = gain.TravelProgress;
                            var flipRect = PlayerLifeIcons.CapFlipDisplayRect(resting, t, field, growth);
                            CheckInside(flipRect, field, 360 * Mathf.SmoothStep(0, 1, t), PlayerLifeIcons.LossVerticalScale(t), growth);
                            if (!gain.Active) break;
                            gain.Tick(1f / frameRate);
                        }
                        Check(clearedTally, "The complete character arcs above the extra-life area before landing");
                        var arrived = gain.DisplayRect(resting, bars, size, width, field, growth);
                        Check(Vector2.Distance(arrived.center, PlayerLifeIcons.ConstrainLossRect(resting, field, growth: growth).center) < .001f,
                            "Bounded reward still lands in its reserved tally slot: " + screen + ", mobile=" + mobile +
                            ", slot=" + slot + ", expected=" + resting + ", actual=" + arrived + ", field=" + field);
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(cameraObject); }
        }

        private static void CheckInside(Rect rect, Rect field, float rotation, float stretch, float growth)
        {
            var matrix = LifeSlimeArtwork.AnimatedGuiMatrix(
                MagicPowerPresentation.ElementMatrix(Matrix4x4.identity, rect, growth), rect, rotation, stretch);
            for (int corner = 0; corner < 4; corner++)
            {
                var point = matrix.MultiplyPoint3x4(new Vector3((corner & 1) == 0 ? rect.xMin : rect.xMax,
                    (corner & 2) == 0 ? rect.yMin : rect.yMax));
                Check(point.x >= field.xMin - .002f && point.x <= field.xMax + .002f &&
                    point.y >= field.yMin - .002f && point.y <= field.yMax + .002f,
                    "Every rotated one-up corner stays inside the play border");
            }
        }

        private static void CheckCancellation()
        {
            var icons = new PlayerLifeIcons();
            icons.ScheduleWaveGain(1, null, 2, 1, 2); icons.BeginLoss(1);
            Check(!icons.Gain.Active, "An earned life spent before arrival cannot reappear");
            icons.Reset(); icons.ScheduleWaveGain(0, null, 2, 1, 2); icons.BeginLoss(1);
            Check(icons.Gain.Active, "Losing a different spare does not erase a still-owned incoming life");
            icons.Reset(); icons.BeginLoss(0); icons.BeginGain(0); icons.Tick(2); icons.Tick(3);
            Check(!icons.Animating, "A direct gain queued during loss eventually arrives");
            icons.ScheduleWaveGain(0, null, 2, 0, 1); icons.Reset();
            Check(!icons.Animating, "Restart clears gain, loss and reservations");
        }

        private static void CheckFinalBarContact()
        {
            foreach (var screen in new[] { new Vector2(390, 844), new Vector2(960, 540), new Vector2(1206, 2622) })
            foreach (var order in new[] { FullSetCelebration.BarOrder.Wave, FullSetCelebration.BarOrder.Random, FullSetCelebration.BarOrder.ClearOrder })
            for (int count = 1; count <= FullSetCelebration.MaxRewardBars; count++)
            {
                var colors = new System.Collections.Generic.List<EnemyColor>();
                for (int i = count - 1; i >= 0; i--) colors.Add((EnemyColor)i);
                var wave = new FullSetCelebration();
                var durations = new float[count];
                for (int i = 0; i < count; i++) durations[i] = i == count - 1 ? .25f : .5f;
                wave.Begin(colors, beatDurations: durations, holdDuration: .35f, order: order);
                var slots = new System.Collections.Generic.List<EnemyColor>(colors); slots.Sort();
                int finalIndex = slots.IndexOf(wave.LastColor.Value);
                var gain = new PlayerLifeGainAnimation();
                gain.Begin(1, launchDelay: wave.FinalSpikeTime, barIndex: finalIndex, barCount: count,
                    overlappingWave: wave.FinalBarOverlaps);
                var bars = new Rect(20, screen.y - 20, screen.x - 40, 5);
                var resting = PlayerLifeIcons.IconRect(PlayerLifeIcons.RowRect(12, 0, (int)screen.y), 1);
                var slot = GameSession.ColorClearBarSlotRect(bars.x, bars.y, bars.width, count, finalIndex);
                gain.Tick(gain.EnterAt);
                var entrance = gain.DisplayRect(resting, bars, new Vector2(40, 32), screen.x);
                Check(entrance.xMin >= PlayerLifeGainAnimation.StageClip(bars, screen.y).xMax,
                    "Every final bar enters from behind the right border, including shuffled bars on the left");
                wave.Tick(wave.FinalSpikeTime - .001f);
                var before = wave.Present(wave.LastColor.Value, slot);
                wave.Tick(.001f); gain.Tick(gain.LaunchAt - gain.Age);
                var contact = gain.DisplayRect(resting, bars, new Vector2(40, 32), screen.x);
                var rising = wave.Present(wave.LastColor.Value, slot);
                Check(rising.yMin < before.yMin && rising.height >= slot.height * 9.99f && wave.Visible(wave.LastColor.Value),
                    "The final reward bar is at its apex at launch in both wave and random order");
                Near(contact.yMax, rising.yMin, "The extra life's feet contact the actual final bar at takeoff");
                Check(contact.center.x >= slot.xMin && contact.center.x <= slot.xMax,
                    "Shuffling cannot move the reward onto a different bar's display slot");
                Near(contact.center.x, slot.center.x, "The reward bounces from the center of the final tile");
                gain.Tick(.01f);
                Check(gain.DisplayRect(resting, bars, new Vector2(40, 32), screen.x).center.y < contact.center.y,
                    "Contact with the rising bar sends the extra life upward");
            }
        }

        private static void CheckSession(bool full, bool room)
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player);
                player.Music.StopPlayback();
                if (room) { player.Hit(); player.TickSurvival(4); }
                int lives = player.Lives, arrivals = 0;
                session.WaveSpawned += () => arrivals++;
                Clear(grid, full);
                bool rewarded = full && room;
                Check(player.Lives == lives + (rewarded ? 1 : 0) && player.LifeIcons.Gain.Active == rewarded,
                    "Only a full set with room earns and schedules an incoming life");
                Check(!full || session.ClearCelebration.LastColor == EnemyColor.Red,
                    "Session playback ends on the last destroyed color even when its slot is on the left");
                float spike = session.ClearCelebration.FinalSpikeTime;
                if (rewarded)
                {
                    Near(player.LifeIcons.Gain.LaunchAt, spike, "Earned life shares the final bar's spike time");
                    Near(player.LifeIcons.Gain.LaunchAt - player.LifeIcons.Gain.EnterAt,
                        Mathf.Min(spike, player.LifeIcons.RewardEntranceDuration(player,
                            player.LifeIcons.Gain.BarIndex, player.LifeIcons.Gain.BarCount)),
                        "The life entrance fits the fixed four-beat countdown without extending it");
                    Check(player.LifeIcons.RewardColor == session.ClearCelebration.LastColor &&
                        session.ProgressBarColor == session.ClearCelebration.Color,
                        "The incoming life reserves its final-bar color while the frame follows the upcoming bar");
                }
                session.Tick(Mathf.Max(0, spike - .001f)); player.TickSurvival(Mathf.Max(0, spike - .001f));
                Check(!player.LifeIcons.Choreography.Flipping, "Full-cap flip does not occur before the last spike");
                if (rewarded) Check(player.LifeIcons.Gain.TravelProgress == 0, "New life cannot launch early");
                session.Tick(.002f);
                Check(player.LifeIcons.Choreography.Flipping == (full && !room),
                    "Only a full set at the existing life cap flips the spare group");
                player.TickSurvival(.002f);
                if (rewarded) Check(player.LifeIcons.Gain.TravelProgress > 0, "Reward bounces on the final spike");
                session.Pause();
                float gainAge = player.LifeIcons.Gain.Age;
                session.Tick(10); player.TickSurvival(10);
                Check(player.LifeIcons.Gain.Age == gainAge && arrivals == 0, "Pause freezes the reward and refill");
                session.Resume(); player.Music.StopPlayback();
                session.Tick(10); player.TickSurvival(10); session.Tick(10); player.TickSurvival(10);
                Check(arrivals == 1 && !player.LifeIcons.Animating && player.Lives == lives + (rewarded ? 1 : 0),
                    "Reward and wave complete once without changing gameplay life counts");
                if (rewarded) Check(player.LifeIcons.RewardColor == null,
                    "The adopted next-wave color releases its temporary reward preview");
            });
        }

        private static void CheckMusicClock()
        {
            foreach (bool mapped in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player); var music = player.Music;
                music.StopPlayback(); player.Hit(); player.TickSurvival(4);
                var clip = AudioClip.Create("DiscoDescent", 44100 * 20, 1, 44100, false);
                try
                {
                    music.Source.clip = clip;
                    var cache = (System.Collections.Generic.Dictionary<AudioClip, SongBeatMap>)typeof(GameplayMusicPlayer)
                        .GetField("beatMaps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(music);
                    cache[clip] = mapped ? new SongBeatMap { durationSeconds = 20,
                        beatTimes = new[] { .1f, .6f, 1.1f, 1.6f, 1.85f, 2.1f, 2.35f, 3.1f, 3.85f, 4.6f, 5.35f, 6.1f } } : null;
                    music.Source.pitch = 0;
                    music.Source.Play(); Seek(music, 1.1f);
                    float began = music.PlaybackSeconds;
                    Clear(grid, true);
                    float launch = began + session.ClearCelebration.FinalSpikeTime;
                    var gain = player.LifeIcons.Gain;
                    Seek(music, launch - .01f); session.Tick(100); player.TickSurvival(100);
                    Check(gain.TravelProgress == 0 && gain.Visible, "Frame time cannot launch a reward before the music spike");
                    Seek(music, launch + .01f); session.Tick(.001f); player.TickSurvival(.001f);
                    Check(gain.TravelProgress > 0 && gain.TravelProgress < .1f, "Soundtrack sample clock launches the reward with the spike");
                    Seek(music, began + gain.FinishAt + .01f); player.TickSurvival(.001f);
                    Check(!gain.Active, "Reward completes across tempo changes without extra frames adding delay");
                }
                finally { music.StopPlayback(); UnityEngine.Object.DestroyImmediate(clip); }
            });
        }

        private static GameSession Session(EnemyGrid grid, PlayerMovement player)
        {
            var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
            if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            if (session.OpeningWarningActive) session.HandleMenuKey(KeyCode.Space);
            return session;
        }
        private static void Clear(EnemyGrid grid, bool full)
        {
            var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
            var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
            grid.ClearMatchingChain(blue.Id, EnemyColor.Blue);
            if (!full) grid.ResetColorClearStreak();
            grid.ClearMatchingChain(red.Id, EnemyColor.Red);
        }
        private static void Seek(GameplayMusicPlayer music, float seconds) =>
            music.Source.timeSamples = Mathf.RoundToInt(seconds * music.Source.clip.frequency);
        private static void Near(float a, float b, string message) => Check(Mathf.Abs(a - b) < .001f, message);
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Life reward check failed: " + message); }
    }
}
