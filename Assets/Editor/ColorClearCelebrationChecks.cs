using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class ColorClearCelebrationChecks
    {
        public static void Run()
        {
            using var soundSettings = new MetronomeCheckSettings();
            CheckOverlappingWave();
            CheckBarShake();
            CheckCelebrationIllumination();
            CheckCelebrationColorEasing();
            CheckShaftExtension();
            CheckBarUnlockTransition();
            CheckBarLayoutAnimation();
            CheckLostBars();
            var random = UnityEngine.Random.state;
            var sizes = Enumerable.Range(0, 4096).Select(_ => EnemyPlaceholderArt.RandomDustSize(.55f)).ToArray();
            Check(sizes.All(size => size >= .055f && size <= .16f) && sizes.Count(size => size >= .11f) > sizes.Length * .6f,
                "Most stream particles use the larger half of the dust size range");
            Check(sizes.Any(size => size < .07f) && UnityEngine.Random.state.Equals(random),
                "Larger dust retains fine glints without consuming gameplay randomness");
            var animation = new ColorClearBarAnimation();
            var slot = new Rect(20, 500, 80, 5);
            int acquisitionSpikes = 0;
            animation.BarSpiked += (color, duration) =>
            {
                Check(color == EnemyColor.Blue && duration == ColorClearBarAnimation.Duration,
                    "Acquisition launches carry their own bar color and duration");
                acquisitionSpikes++;
            };
            animation.Begin(EnemyColor.Blue);
            Check(animation.IlluminationFor(EnemyColor.Blue) == 0 && animation.IlluminationFor(EnemyColor.Red) == 0,
                "Acquisition starts at base brightness without lighting other bars");
            Check(animation.IsActive(EnemyColor.Blue) && animation.Present(EnemyColor.Blue, slot) == slot,
                "A newly earned bar starts its bounce at its own slot");
            Check(!animation.IsActive(EnemyColor.Red) && animation.Present(EnemyColor.Red, slot) == slot,
                "Earning one bar leaves other colors still");
            var celebration = new FullSetCelebration();
            celebration.Begin(new List<EnemyColor> { EnemyColor.Blue }, duration: ColorClearBarAnimation.Duration);
            float previousLight = 0;
            for (int frame = 0; frame < 8; frame++)
            {
                animation.Tick(ColorClearBarAnimation.Duration / 8);
                celebration.Tick(ColorClearBarAnimation.Duration / 8);
                var bounce = animation.Present(EnemyColor.Blue, slot);
                Check(Mathf.Abs(bounce.height - celebration.Present(EnemyColor.Blue, slot).height) < .001f &&
                    Mathf.Abs(bounce.yMax - slot.yMax) < .001f && bounce.width == slot.width,
                    "Earned bar follows the celebration rise and fall while anchored to its slot");
                float light = animation.IlluminationFor(EnemyColor.Blue);
                Check(acquisitionSpikes == (frame < 3 ? 0 : 1),
                    "Acquisition launches exactly at the bar apex, once per jump");
                Check(frame < 4 ? light >= previousLight : light <= previousLight,
                    "Acquisition brightness eases upward on the rise and back down on the fall");
                previousLight = light;
                if (frame == 3) Check(bounce.height >= slot.height * 9.99f && light == 1,
                    "Color-clear bounce reaches full illumination at the celebration apex");
            }
            animation.Tick(1);
            Check(!animation.IsActive(EnemyColor.Blue) && animation.Present(EnemyColor.Blue, slot) == slot,
                "Bar settles exactly into the resting slot even across a long frame");
            Check(acquisitionSpikes == 1 && animation.IlluminationFor(EnemyColor.Blue) == 0,
                "Acquisition launches only once and restores base brightness after landing");
            animation.Begin(EnemyColor.Blue);
            animation.Tick(10);
            Check(acquisitionSpikes == 2, "A re-earned bar launches once even when a long frame crosses its whole jump");
            for (int i = 1; i < 6; i++)
                Check(ColorClearBarAnimation.TonePitch(i + 1) > ColorClearBarAnimation.TonePitch(i), "Every additional bar raises tone pitch");
            int[] majorScale = { 0, 2, 4, 5, 7, 9 };
            for (int i = 0; i < majorScale.Length; i++)
                Check(Mathf.Abs(ColorClearBarAnimation.TonePitch(i + 1) - Mathf.Pow(2, majorScale[i] / 12f)) < .00001f,
                    "Bar notes follow the first six degrees of the major scale");
            var dim = GameplayHud.ColorClearBarTint(EnemyColor.Red, false);
            var powered = GameplayHud.ColorClearBarTint(EnemyColor.Red, true);
            Check(dim.a < powered.a && dim.r < powered.r, "Powered-down bars are dimmer and more transparent than lit bars");
            var high = GameplayHud.ColorClearBarLevelRect(slot, 0, 0);
            var low = GameplayHud.ColorClearBarLevelRect(slot, .25f, 0);
            var offset = GameplayHud.ColorClearBarLevelRect(slot, 0, 1);
            Check(high.height > low.height && Mathf.Abs(high.height - offset.height) > .01f,
                "Powered bars visualize the beat with staggered level heights");

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                Check(GameplayHud.ColorClearBarColors(spawner, grid).Count == 0,
                    "An empty unplanned fleet has no invented unlocked-color slots");
                ProgressionChecks.Add(grid, EnemyColor.Green, 0, 0);
                Check(GameplayHud.ColorClearBarColors(spawner, grid).SequenceEqual(new[] { EnemyColor.Green }),
                    "Actual enemy colors create slots regardless of legacy unlock gates");
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                session.Progress.Reset(6);
                Check(GameplayHud.ColorClearBarColors(spawner, grid)
                    .SequenceEqual(new[] { EnemyColor.Green }),
                    "Changing the level cannot invent colors in the active fleet");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session, null);
                var pitches = new List<float>();
                grid.GetComponent<SoundEffects>().CuePlayed += (cue, pitch) => { if (cue == SoundEffect.ColorClear) pitches.Add(pitch); };
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var redLast = ProgressionChecks.Add(grid, EnemyColor.Red, 3, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 1, 1);
                var green = ProgressionChecks.Add(grid, EnemyColor.Green, 4, 2);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(pitches.Count == 0, "Partial color clear has no reward tone");
                grid.Combat.ClearMatchingChain(redLast.Id, EnemyColor.Red);
                Check(pitches.Count == 1 && pitches[0] == 1, "First bar sounds at base pitch");
                grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                Check(pitches.Count == 2 && pitches[1] > pitches[0], "Second color-clear event sounds higher");
                if (Application.isPlaying)
                {
                    var bursts = UnityEngine.Object.FindObjectsByType<EnemyDeathBurst>(FindObjectsSortMode.None);
                    Check(bursts.Count(b => b.ColorClear) >= 2, "Actual final-color kills create spacedust bursts");
                }
                grid.ResetColorClearStreak();
                var yellow = ProgressionChecks.Add(grid, EnemyColor.Yellow, 0, 3);
                grid.SetColor(yellow.Id, EnemyColor.Purple);
                Check(pitches.Count == 3 && pitches[2] == 1 && grid.HasColorClearBar(EnemyColor.Yellow),
                    "Converting the last Yellow awards its bar at base pitch after a streak reset");
                grid.Combat.ClearMatchingChain(green.Id, EnemyColor.Green);
                Check(pitches.Count == 4 && pitches.Last() > pitches[2], "The next earned bar raises pitch in the new sequence");
                var source = yellow.Visuals.Body;
                var dust = EnemyDeathBurst.Create(source, EnemyColor.Purple, 2, 4, true);
                try
                {
                    var grains = dust.GetComponentsInChildren<SpriteRenderer>().Where(s => s.name == "Color-clear spacedust").ToArray();
                    Check(grains.Length == 32 && grains.All(s => !s.enabled && s.sortingOrder < source.sortingOrder),
                        "Spacedust waits for cascade and renders behind enemies");
                    Check(grains.All(s => s.sprite == EnemyPlaceholderArt.SpaceDust), "Dust uses soft glints instead of confetti triangles");
                    dust.Tick(EnemyDeathBurst.RingDelay + .2f);
                    Check(grains.All(s => s.enabled) && grains.Select(s => new Vector3(s.color.r, s.color.g, s.color.b)).Distinct().Count() == 6,
                        "Scattering dust contains all six enemy colors");
                    var before = grains[0].transform.localPosition.magnitude;
                    dust.Tick(.2f);
                    Check(grains[0].transform.localPosition.magnitude > before, "Dust scatters outward");
                    Check(dust.GetComponentInChildren<TextMesh>().text == "4", "Dust preserves the combo multiplier label");
                    dust.Tick(2);
                    Check(dust.Finished, "Dust cleans up after its individual arrivals");
                }
                finally { UnityEngine.Object.DestroyImmediate(dust.gameObject); }

                tongue.Cancel();
                Check(tongue.TryFire(EnemyColor.Purple, 4), "Fixture starts a timed return shot");
                tongue.Tick(4f / 14f);
                Check(tongue.Retracting && Mathf.Abs(tongue.RemainingReturnSeconds - .2f) < .001f,
                    "Tongue exposes its remaining return time");
                player.transform.position = new Vector3(0, -4.6f, 0);
                source.transform.position = new Vector3(0, 3, 0);
                var timedDust = EnemyDeathBurst.Create(source, EnemyColor.Purple, 1, 1, true);
                try
                {
                    var grains = Grains(timedDust);
                    tongue.Tick(1);
                    timedDust.Tick(EnemyDeathBurst.ColorClearScatterSeconds);
                    Check(!tongue.Active && !timedDust.Finished, "Tongue arrival does not finish dust return");
                    timedDust.Tick(EnemyDeathBurst.ColorClearStreamStaggerSeconds);
                    var before = grains.Select(grain => grain.transform.position).ToArray();
                    timedDust.Tick(0);
                    timedDust.Tick(-1);
                    Check(grains.Select(grain => grain.transform.position).SequenceEqual(before), "Paused or negative-time dust does not advance");
                    timedDust.Tick(.1f);
                    Check(grains.Select((grain, i) => Mathf.Abs(Vector3.Distance(grain.transform.position, before[i]) -
                        EnemyDeathBurst.ColorClearReturnSpeed * .1f)).All(error => error < .0001f),
                        "Every returning particle travels at the same constant world speed");
                    Check(grains.Select(s => new Vector3(s.color.r, s.color.g, s.color.b)).Distinct().Count() == 6,
                        "Returning dust retains all six colors");
                    before = grains.Select(grain => grain.transform.position).ToArray();
                    player.transform.position += Vector3.right * .3f;
                    timedDust.Tick(.1f);
                    Check(grains.Select((grain, i) => Mathf.Abs(Vector3.Distance(grain.transform.position, before[i]) -
                        EnemyDeathBurst.ColorClearReturnSpeed * .1f)).All(error => error < .0001f),
                        "Moving the player redirects the stream without accelerating or teleporting particles");
                    Check(grains.All(s => s.enabled && s.color.a >= .7f && s.transform.localScale.x >= .049f &&
                        s.transform.localScale.x == s.transform.localScale.y),
                        "Round dust glints retain their size and shimmer in flight");
                    var arrivals = new List<float>();
                    int remaining = grains.Length;
                    const float step = 1f / 120;
                    for (float time = 0; !timedDust.Finished && time < EnemyDeathBurst.ColorClearMaxSeconds; time += step)
                    {
                        timedDust.Tick(step);
                        int visible = grains.Count(grain => grain.enabled);
                        Check(visible <= remaining, "Absorbed particles never reappear");
                        for (int i = visible; i < remaining; i++) arrivals.Add(time);
                        remaining = visible;
                        var target = player.Combat.MagicAbsorptionTarget.position;
                        Check(grains.All(grain => grain.enabled || Vector3.Distance(grain.transform.position, target) < .001f),
                            "Each particle disappears at the player's current position");
                        Check(grains.Count(grain => grain.enabled && Vector3.Distance(grain.transform.position, target) < .18f) <= 8,
                            "Particles do not accumulate into a ball at the player");
                    }
                    Check(timedDust.Finished && remaining == 0 && arrivals.Count == grains.Length && arrivals.Last() - arrivals.First() > .25f,
                        "Particles arrive and vanish over a stream, not at one synchronized deadline");
                }
                finally
                {
                    tongue.Cancel();
                    UnityEngine.Object.DestroyImmediate(timedDust.gameObject);
                }
                CheckStreamTiming(source, player);
            });
            Debug.Log("Color-clear celebration checks passed: constant-speed dust streams, staggered absorption, larger grains, frame timing, final-color triggers, bars and tones.");
        }

        private static void CheckLostBars()
        {
            foreach (bool damage in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session, null);
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                int cues = 0;
                grid.GetComponent<SoundEffects>().CuePlayed += (cue, pitch) =>
                { if (cue == SoundEffect.BarPowerDown) cues++; };
                bool invincible = DeveloperOptions.PlayerInvincible;
                try
                {
                    DeveloperOptions.PlayerInvincible = false;
                    if (damage) Check(player.Survival.Hit(true), "Damage fixture accepts a player hit");
                    else
                    {
                        player.transform.position = new Vector3(-2.9f, -4.6f, 0);
                        Check(player.Combat.Fire() && tongue.IsMagic && cues == 0,
                            "Spending magic waits for the shot outcome before powering down bars");
                        tongue.Tick(10, grid);
                    }
                    Check(cues == 1 && session.Hud.LostBarAnimation.SimultaneousPowerDown && !grid.HasColorClearBar(EnemyColor.Red),
                        "A missed magic shot or player hit powers down the lost bars exactly once");
                }
                finally { DeveloperOptions.PlayerInvincible = invincible; }
            });
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120, .5f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session, null);
                grid.GetComponent<GameplayMusicPlayer>().StopPlayback();
                int powerDownCues = 0;
                grid.GetComponent<SoundEffects>().CuePlayed += (cue, pitch) =>
                { if (cue == SoundEffect.BarPowerDown) powerDownCues++; };
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var green = ProgressionChecks.Add(grid, EnemyColor.Green, 2, 0);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                grid.Combat.ClearMatchingChain(green.Id, EnemyColor.Green);
                grid.ResetColorClearStreak();
                Check(powerDownCues == 1 && session.Hud.LostBarAnimation.SimultaneousPowerDown &&
                    session.Hud.LostBarAnimation.Visible(EnemyColor.Red) && session.Hud.LostBarAnimation.Visible(EnemyColor.Green) &&
                    !session.Hud.LostBarAnimation.Visible(EnemyColor.Blue),
                    "Losing the streak powers down exactly the earned bars with the partial-stage sound");
                Check(grid.Fleet.ClearedColorCount == 0 && session.State == GameSession.RunState.Playing && !session.Transition.Celebration.Active,
                    "Power-down releases spawn locks immediately and keeps gameplay running");
                grid.ResetColorClearStreak();
                Check(powerDownCues == 1, "Resetting an empty streak cannot repeat its sound");
                var slot = new Rect(20, 500, 80, 5);
                session.Tick(step);
                Check(session.Hud.DisplayedColorClearBarRect(EnemyColor.Red, slot, 0, 0).height > slot.height,
                    "Lost bars retain the shared partial-stage rise and fall while no longer logically powered");
                var progress = session.Hud.LostBarAnimation.PowerDownProgress;
                session.Pause(); session.Tick(10);
                Check(session.Hud.LostBarAnimation.PowerDownProgress == progress, "Pause freezes lost-bar power-down");
                session.Resume();
                // Re-earning a bar during the fade takes precedence over the old loss snapshot.
                var returningRed = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 1);
                grid.Combat.ClearMatchingChain(returningRed.Id, EnemyColor.Red);
                Check(grid.HasColorClearBar(EnemyColor.Red) &&
                    session.Hud.DisplayedColorClearBarRect(EnemyColor.Red, slot, 0, 0) == slot,
                    "A newly earned bar immediately restarts from its slot instead of its previous power-down");
                session.Tick(ColorClearBarAnimation.Duration * .5f);
                Check(Mathf.Abs(session.Hud.DisplayedColorClearBarRect(EnemyColor.Red, slot, 0, 0).height - slot.height * 10) < .001f,
                    "Re-earning a bar triggers the full celebration bounce during gameplay");
                for (float time = 0; time < 3; time += step) session.Tick(step);
                Check(!session.Hud.LostBarAnimation.Active && grid.HasColorClearBar(EnemyColor.Red),
                    "Power-down finishes at every frame rate without removing newly earned progress");
            });
        }

        private static void CheckBarShake()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session, null);
                var slot = new Rect(20, 500, 80, 5);
                float Shake(EnemyColor color, float peak = FullSetCelebration.DefaultPeakScale)
                {
                    session.Hud.DisplayedColorClearBarRect(color, slot, 0, 0, out float strength, peak);
                    return strength;
                }

                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(Shake(EnemyColor.Red) == 0, "Shake starts at rest");
                session.Tick(ColorClearBarAnimation.Duration / 4);
                Check(Mathf.Approximately(Shake(EnemyColor.Red), .5f), "Shake builds with the acquisition jump");
                session.Tick(ColorClearBarAnimation.Duration / 4);
                Check(Shake(EnemyColor.Red) == 1 && Shake(EnemyColor.Red, 4) == 1,
                    "Different screen heights reach the same full shake at the apex");
                session.Tick(ColorClearBarAnimation.Duration);
                Check(Shake(EnemyColor.Red) == 0, "Idle beat pulses do not shake a landed bar");

                var wave = session.Transition.Celebration;
                wave.Begin(new List<EnemyColor> { EnemyColor.Red, EnemyColor.Blue }, duration: 2,
                    order: FullSetCelebration.BarOrder.ClearOrder);
                wave.Tick(.5f);
                Check(Shake(EnemyColor.Red) == 1 && Shake(EnemyColor.Blue) == 0,
                    "Only the bar at its apex has full shake");
                wave.Tick(.3f);
                float falling = Shake(EnemyColor.Red), rising = Shake(EnemyColor.Blue);
                Check(falling < 1 && falling > rising && rising > 0, "Overlapping bars shake independently");
                wave.Tick(.7f);
                Check(Shake(EnemyColor.Red) == 0 && Shake(EnemyColor.Blue) == 1,
                    "The next bar reaches full shake after the first settles");

                wave.Begin(new List<EnemyColor> { EnemyColor.Red }, duration: 1, simultaneousPowerDown: true);
                wave.Tick(.18f);
                Check(Shake(EnemyColor.Red) == 1, "The shorter power-down jump peaks at its own height");
                wave.Tick(1);
                Check(Shake(EnemyColor.Red) == 0, "A long frame settles shake after power-down");
            });
        }

        private static void CheckCelebrationIllumination()
        {
            foreach (float frame in new[] { 1f / 30, 1f / 60, 1f / 120 })
            {
                var wave = new FullSetCelebration();
                var order = new List<EnemyColor> { EnemyColor.Blue, EnemyColor.Red, EnemyColor.Green };
                wave.Begin(order, holdDuration: 2, beatDurations: new[] { .5f, .5f, .5f },
                    order: FullSetCelebration.BarOrder.ClearOrder, buildupDurations: new[] { 2f, 2f, 2f });
                Check(order.All(color => wave.IlluminationFor(color) == 0) && wave.Color == GamePalette.Get(EnemyColor.Blue),
                    "Four-beat buildup starts from normal bar brightness and accents the first bar");
                for (int i = 0; i < Mathf.RoundToInt(1.25f / frame); i++) wave.Tick(frame);
                float first = wave.IlluminationFor(EnemyColor.Blue), second = wave.IlluminationFor(EnemyColor.Red),
                    third = wave.IlluminationFor(EnemyColor.Green);
                Check(wave.Waiting && first > second && second > third && third > 0,
                    "Three four-beat buildups overlap before any jump at every frame rate");
                var resting = new Rect(0, 100, 30, 5);
                Check(order.All(color => wave.Present(color, resting) == resting), "Brightness builds without starting the jump early");
                wave.Tick(2 - Mathf.RoundToInt(1.25f / frame) * frame + .001f);
                Check(!wave.Waiting && wave.IlluminationFor(EnemyColor.Blue) == 1 &&
                    wave.IlluminationFor(EnemyColor.Red) > second && wave.IlluminationFor(EnemyColor.Green) > third &&
                    wave.NextBarColor == EnemyColor.Red && wave.Color != GamePalette.Get(EnemyColor.Red),
                    "First bar jumps while later buildups continue and the accent begins easing to the next color");
                wave.Tick(10);
                Check(order.All(color => !wave.IsNextBar(color) && wave.IlluminationFor(color) == 0),
                    "Finished bars have no added light or outline");
                wave.Reset();
                Check(wave.IlluminationFor(EnemyColor.Blue) == 0, "Reset clears the buildup");
                wave.Begin(order, simultaneousPowerDown: true, holdDuration: 1);
                wave.Tick(.1f);
                Check(order.All(color => wave.IlluminationFor(color) == 0), "Partial power-down does not build up jumps");
            }
            var mapped = new FullSetCelebration();
            mapped.Begin(new List<EnemyColor> { EnemyColor.Blue, EnemyColor.Red, EnemyColor.Green }, holdDuration: 2,
                beatDurations: new[] { .25f, .75f, .5f }, order: FullSetCelebration.BarOrder.ClearOrder,
                buildupDurations: new[] { 2f, 1.75f, 1.5f });
            mapped.Tick(.5f);
            Check(mapped.IlluminationFor(EnemyColor.Red) == 0, "Mapped second buildup starts exactly four mapped beats before its jump");
            mapped.Tick(.1f);
            Check(mapped.IlluminationFor(EnemyColor.Red) > 0 && mapped.IlluminationFor(EnemyColor.Green) == 0,
                "Each mapped buildup uses its own duration across tempo changes");
            float held = mapped.IlluminationFor(EnemyColor.Red);
            mapped.Tick(0); mapped.Tick(-1);
            Check(mapped.IlluminationFor(EnemyColor.Red) == held, "Paused and negative time freeze every buildup");
        }

        private static void CheckCelebrationColorEasing()
        {
            var order = new List<EnemyColor> { EnemyColor.Blue, EnemyColor.Red, EnemyColor.Green };
            foreach (float frame in new[] { 1f / 30, 1f / 60, 1f / 120 })
            {
                var wave = new FullSetCelebration();
                wave.Begin(order, holdDuration: 1.5f, beatDurations: new[] { 1f, 1f, 1f }, order: FullSetCelebration.BarOrder.ClearOrder);
                wave.Tick(1.5f);
                Check(wave.NextBarColor == EnemyColor.Red && wave.Color == GamePalette.Get(EnemyColor.Blue),
                    "The cue changes immediately but the displayed color stays continuous at the jump boundary");
                float elapsed = 0;
                while (elapsed < .1f - .000001f)
                {
                    float step = Mathf.Min(frame, .1f - elapsed); wave.Tick(step); elapsed += step;
                }
                var expected = Color.Lerp(GamePalette.Get(EnemyColor.Blue), GamePalette.Get(EnemyColor.Red), .5f);
                Check(ColorDistance(wave.Color, expected) < .0001f, "Celebration accents ease through the midpoint at every frame rate");
                var held = wave.Color; wave.Tick(0); wave.Tick(-1);
                Check(wave.Color == held, "Pause freezes the shared celebration tint");
                wave.Tick(.1f);
                Check(ColorDistance(wave.Color, GamePalette.Get(EnemyColor.Red)) < .0001f,
                    "The short ease reaches the exact next-bar color");
                wave.Tick(10);
                Check(wave.Color == GamePalette.Get(EnemyColor.Green), "Long frames settle on the correct final color");
                wave.Reset(); Check(wave.Color == Color.white, "Reset clears the celebration tint");
            }
            var fast = new FullSetCelebration();
            fast.Begin(order, holdDuration: .5f, beatDurations: new[] { .05f, .05f, .05f }, order: FullSetCelebration.BarOrder.ClearOrder);
            fast.Tick(.55f);
            Check(ColorDistance(fast.Color, GamePalette.Get(EnemyColor.Red)) < .0001f,
                "An unusually short bar interval finishes its ease before the following color starts");
        }

        private static float ColorDistance(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a);

        private static void CheckShaftExtension()
        {
            foreach (float frame in new[] { 1f / 30, 1f / 60, 1f / 120 })
            {
                var wave = new FullSetCelebration();
                wave.Begin(new List<EnemyColor> { EnemyColor.Blue, EnemyColor.Red, EnemyColor.Green },
                    holdDuration: 1.5f, beatDurations: new[] { 1f, 1f, 1f }, order: FullSetCelebration.BarOrder.ClearOrder);
                Check(wave.ShaftExtensionFor(EnemyColor.Blue) == 0 && wave.ShaftExtensionFor(EnemyColor.Red) == 0,
                    "First shaft starts collapsed and future shafts remain hidden");
                float elapsed = 0, previous = 0;
                while (elapsed < FullSetCelebration.ShaftExtensionSeconds)
                {
                    wave.Tick(frame); elapsed += frame;
                    float extension = wave.ShaftExtensionFor(EnemyColor.Blue);
                    Check(extension > previous && extension <= 1,
                        "Shaft quickly extends upward without overshooting at every frame rate");
                    previous = extension;
                }
                Check(previous == 1, "Shaft reaches its full fixed height after the short extension");
                wave.Tick(1.5f - elapsed + .00001f);
                Check(wave.ShaftExtensionFor(EnemyColor.Blue) == 0 && wave.ShaftExtensionFor(EnemyColor.Red) < .001f,
                    "The next shaft starts its own extension when the preceding bar begins jumping");
                wave.Tick(FullSetCelebration.ShaftExtensionSeconds * .5f);
                float middle = wave.ShaftExtensionFor(EnemyColor.Red);
                Check(middle > .8f && middle < 1, "Extension moves quickly then eases into full height");
                wave.Tick(0); wave.Tick(-1);
                Check(wave.ShaftExtensionFor(EnemyColor.Red) == middle, "Pausing freezes the shaft extension");
                wave.Tick(10);
                Check(wave.ShaftExtensionFor(EnemyColor.Green) == 0, "Finished celebrations leave no shaft");
                wave.Reset();
                Check(wave.ShaftExtensionFor(EnemyColor.Red) == 0, "Reset removes an extending shaft");
            }
        }

        private static void CheckOverlappingWave()
        {
            var wave = new FullSetCelebration();
            var removed = new List<EnemyColor>();
            wave.ColorRemoved += removed.Add;
            wave.Begin(new List<EnemyColor> { EnemyColor.Blue, EnemyColor.Red, EnemyColor.Green }, duration: 1.5f);
            var resting = new Rect(0, 100, 30, 5);
            wave.Tick(.4f);
            Check(wave.Present(EnemyColor.Blue, resting).height > resting.height &&
                wave.Present(EnemyColor.Red, resting).height > resting.height && removed.Count == 0,
                "The next bar rises while the preceding bar is still falling");
            Check(wave.Present(EnemyColor.Green, resting) == resting,
                "The overlap remains local to neighboring wave bars");
            wave.Tick(.1f);
            Check(removed.SequenceEqual(new[] { EnemyColor.Red }) && !wave.Visible(EnemyColor.Red),
                "Overlapping motion preserves the exact beat-counted removal");
            wave.Tick(1);
            Check(wave.Finished && removed.Count == 3 && Mathf.Abs(wave.PlaybackDuration - 1.5f) < .0001f,
                "Overlap does not add delay to the next fleet");
        }

        private static void CheckBarUnlockTransition()
        {
            var row = new Rect(20, 500, 320, 5);
            foreach (int level in new[] { 1, 3, 5, 8 })
            foreach (bool partial in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                // Keep the seven-row fixture above the player even when ResetSweep
                // restores the grid's origin captured by Awake in Play mode.
                player.transform.position = Vector3.down * 8;
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                RewardWaveChecks.FollowCelebrationBars(session, player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session, null);
                var music = grid.GetComponent<GameplayMusicPlayer>(); music.StopPlayback();
                session.Progress.Reset(level);
                ProgressionChecks.PrepareFinalFleet(session.Progress);
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                var before = session.Hud.DisplayedColorClearBarColors;
                var original = session.Hud.DisplayedColorClearBarSlotRect(row, 0);
                int arrivals = 0; session.WaveSpawned += () => arrivals++;
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                if (partial) grid.ResetColorClearStreak();
                grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                Check(session.Progress.Level == level + 1 && session.Hud.DisplayedColorClearBarColors.SequenceEqual(before),
                    "Level changes and reservations keep the outgoing fleet's exact bars");
                session.Tick(session.Transition.Celebration.PlaybackDuration - .001f);
                Check(!session.Transition.Celebration.Finished && session.Hud.DisplayedColorClearBarColors.SequenceEqual(before) &&
                    session.Hud.DisplayedColorClearBarSlotRect(row, 0) == original,
                    "Old colors and widths stay fixed through the last celebration frame");
                session.Pause(); session.Tick(10);
                Check(session.Hud.DisplayedColorClearBarSlotRect(row, 0) == original, "Pause preserves the current fleet slots");
                session.Resume(); music.StopPlayback();
                session.Tick(.002f); session.Tick(10); session.Tick(10);
                grid.Formation.FinishFormationMotion();
                var target = grid.Fleet.PresentColors();
                Check(arrivals == 1 && session.State == GameSession.RunState.Playing &&
                    session.Hud.DisplayedColorClearBarColors.SequenceEqual(target),
                    "The logical palette switches once to actual spawned colors: level=" + level + ", partial=" + partial + ", arrivals=" + arrivals + ", state=" + session.State);
                for (int i = 0; i < target.Count; i++)
                    Check(session.Hud.DisplayedColorClearBarSlotRect(row, i) ==
                        GameplayHud.ColorClearBarSlotRect(row.x, row.y, row.width, target.Count, i),
                        "The incoming fleet immediately reserves its final equal-width slots");
            });
        }

        private static void CheckBarLayoutAnimation()
        {
            var red = EnemyColor.Red;
            var blue = EnemyColor.Blue;
            var purple = EnemyColor.Purple;
            var yellow = EnemyColor.Yellow;
            foreach (int width in new[] { 320, 540, 1206, 1920 })
            foreach (int rate in new[] { 30, 60, 120 })
            {
                var row = new Rect(10, 500, width - 20, 5);
                var layout = new ColorClearBarLayoutAnimation();
                var from = new[] { red, blue };
                var to = new[] { blue, purple, yellow };
                const float duration = .4f;
                layout.Begin(from, to, duration);
                Check(layout.Active && layout.Colors.SequenceEqual(new[] { red, blue, purple, yellow }) &&
                    layout.Present(row, red) == GameplayHud.ColorClearBarSlotRect(row.x, row.y, row.width, 2, 0) &&
                    layout.Present(row, purple).width == 0, "A new palette starts from the outgoing geometry and introduces zero-width bars");
                layout.Tick(duration * .25f);
                var first = layout.Present(row, red);
                Check(Mathf.Abs(first.width - (row.width / 2 - 2) * .84375f) < .001f,
                    "A leaving bar compresses with eased, rather than linear, progress");
                layout.Tick(-1);
                Check(layout.Present(row, red) == first, "Negative frame time cannot reverse bar layout animation");
                float previousRedWidth = first.width;
                float previousPurpleWidth = layout.Present(row, purple).width;
                while (layout.Active)
                {
                    layout.Tick(1f / rate);
                    float end = row.x;
                    foreach (var color in layout.Colors)
                    {
                        var rect = layout.Present(row, color);
                        Check(rect.width >= 0 && rect.x >= end - .001f && rect.xMax <= row.xMax + .001f,
                            "Animated slots remain contained and never overlap on desktop or phone");
                        end = rect.xMax;
                    }
                    Check(layout.Present(row, red).width <= previousRedWidth && layout.Present(row, purple).width >= previousPurpleWidth,
                        "Leaving bars shrink monotonically while new bars expand");
                    previousRedWidth = layout.Present(row, red).width;
                    previousPurpleWidth = layout.Present(row, purple).width;
                }
                for (int i = 0; i < to.Length; i++)
                    Check(Vector2.Distance(layout.Present(row, to[i]).position, GameplayHud.ColorClearBarSlotRect(row.x, row.y, row.width, to.Length, i).position) < .001f &&
                        Mathf.Abs(layout.Present(row, to[i]).width - GameplayHud.ColorClearBarSlotRect(row.x, row.y, row.width, to.Length, i).width) < .001f,
                        "Animation finishes at the incoming equal-width slots");
                layout.Begin(to, new[] { purple }, duration);
                layout.Tick(duration / 2);
                float expanding = layout.Present(row, purple).width;
                Check(expanding > row.width / 3 - 2 && expanding < row.width - 2, "Surviving bars stretch as the number of slots decreases");
                var before = layout.Present(row, purple);
                layout.Begin(new[] { purple }, new[] { blue }, duration);
                Check(layout.Present(row, purple) == before, "A rapid second palette change starts from its current geometry");
                layout.Tick(10);
                Check(!layout.Active && layout.Present(row, blue).width == row.width - 2 && layout.Present(row, purple).width == 0,
                    "A same-count replacement and long frame settle on the new color");
                layout.Begin(new[] { blue }, new[] { blue }, duration);
                Check(!layout.Active, "An unchanged palette needs no animation");
            }
        }

        private static SpriteRenderer[] Grains(EnemyDeathBurst dust) => dust.GetComponentsInChildren<SpriteRenderer>(true)
            .Where(sprite => sprite.name == "Color-clear spacedust").ToArray();

        private static void CheckStreamTiming(SpriteRenderer source, PlayerMovement player)
        {
            var coarse = EnemyDeathBurst.Create(source, EnemyColor.Purple, 3, 3, true);
            var fine = EnemyDeathBurst.Create(source, EnemyColor.Purple, 3, 3, true);
            try
            {
                coarse.Tick(1.1f);
                for (int i = 0; i < 110; i++) fine.Tick(.01f);
                var a = Grains(coarse);
                var b = Grains(fine);
                Check(a.Select((grain, i) => Vector3.Distance(grain.transform.position, b[i].transform.position)).All(error => error < .001f),
                    "Large frames and small frames agree across cascade, scatter and staggered launch boundaries");
                coarse.Tick(10);
                Check(coarse.Finished && a.All(grain => !grain.enabled), "A long frame absorbs all remaining particles exactly once");
                coarse.Tick(10);
                fine.Tick(EnemyDeathBurst.ColorClearMaxSeconds);
                Check(fine.Finished, "Fine-step stream also finishes cleanly");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(coarse.gameObject);
                UnityEngine.Object.DestroyImmediate(fine.gameObject);
            }

            var far = EnemyDeathBurst.Create(source, EnemyColor.Purple, 1, 1, true);
            var saved = source.transform.position;
            source.transform.position = player.Combat.MagicAbsorptionTarget.position + Vector3.up * 2;
            var near = EnemyDeathBurst.Create(source, EnemyColor.Purple, 1, 1, true);
            source.transform.position = saved;
            try
            {
                float nearFinish = 0, farFinish = 0;
                for (float time = .01f; time < EnemyDeathBurst.ColorClearMaxSeconds; time += .01f)
                {
                    if (!near.Finished) { near.Tick(.01f); if (near.Finished) nearFinish = time; }
                    if (!far.Finished) { far.Tick(.01f); if (far.Finished) farFinish = time; }
                    if (near.Finished && far.Finished) break;
                }
                Check(nearFinish > 0 && farFinish > nearFinish + .5f,
                    "Distant enemies produce longer streams instead of faster particles with the same arrival time");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(near.gameObject);
                UnityEngine.Object.DestroyImmediate(far.gameObject);
            }
        }

        public static void CapturePreview()
        {
            Run();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var grid = GameObject.Find("Enemy Grid").GetComponent<EnemyGrid>();
            var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 2);
            ProgressionChecks.Add(grid, EnemyColor.Red, 1, 2);
            ProgressionChecks.Add(grid, EnemyColor.Red, 3, 2);
            var dust = EnemyDeathBurst.Create(blue.Visuals.Body, EnemyColor.Blue, 1, 3, true);
            blue.Visuals.Body.enabled = false;
            dust.Tick(.4f);
            GameplayChecks.Capture(540, 960, "color-clear-spacedust");
            GameplayChecks.Capture(960, 540, "color-clear-spacedust-landscape");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Color-clear celebration check failed: " + message); }
    }
}
