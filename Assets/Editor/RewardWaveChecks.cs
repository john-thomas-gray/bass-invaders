using System;
using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class RewardWaveChecks
    {
        public static void Run()
        {
            using var soundSettings = new MetronomeCheckSettings();
            CheckMissedBounce();
            CelebrationFleetChecks.Run();
            CheckPeakContact();
            CheckClearOrder();
            CheckFullSetDrain();
            CheckRandomOrder();
            var wave = new FullSetCelebration();
            var colors = new List<EnemyColor> { EnemyColor.Green, EnemyColor.Blue, EnemyColor.Red };
            var order = new List<EnemyColor>(colors);
            order.Sort();
            var spikes = new List<EnemyColor>();
            wave.BarSpiked += (color, seconds) => spikes.Add(color);
            wave.Begin(colors, duration: 3.5f, holdDuration: .5f);
            var resting = new Rect(10, 100, 50, 5);
            wave.Tick(.5f);
            Check(spikes.Count == 0 && wave.Present(order[0], resting) == resting, "Hold does not spike or launch");
            for (int i = 0; i < order.Count; i++)
            {
                wave.Tick(.4f);
                Check(spikes.Count == i, "A rising bar cannot launch the player before its apex");
                wave.Tick(.1f);
                var peak = wave.Present(order[i], resting);
                Check(spikes.Count == i + 1 && spikes[i] == order[i], "Spike events travel left to right once each");
                Check(peak.height > resting.height * 9 && peak.x == resting.x && peak.width == resting.width &&
                    peak.yMax == resting.yMax, "Spikes grow upward in their own slots");
                for (int j = i + 1; j < order.Count; j++)
                    Check(wave.Present(order[j], resting) == resting, "Upcoming bars wait for their turn");
                wave.Tick(.5f);
            }
            Check(wave.Finished, "The wave keeps its original refill deadline");
            spikes.Clear();
            wave.Begin(colors, duration: 3);
            wave.Tick(20);
            Check(spikes.Count == 3 && spikes[0] == order[0] && spikes[2] == order[2],
                "Long frames deliver spike events in chronological order");
            wave.Tick(20);
            Check(spikes.Count == 3, "Finished waves cannot retrigger a flip");
            spikes.Clear();
            wave.Begin(colors, duration: 1, simultaneousPowerDown: true);
            wave.Tick(2);
            Check(spikes.Count == 0, "Partial-set power-down never launches the player");
            CheckOverlap();
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                VisualUpgrade.Upgrade(player.gameObject);
                var art = CharacterVisuals.Ensure(player.gameObject);
                var hitbox = art.HitBounds;
                var position = player.transform.position;
                var restingPose = art.Root.position;
                var rotation = art.Root.rotation;
                var flip = player.gameObject.AddComponent<PlayerCelebrationFlip>();
                var restingSize = art.Body.bounds.size;
                float floor = art.Body.bounds.min.y;
                float restingHeight = art.Root.lossyScale.y;
                flip.Begin(.5f);
                flip.Tick(.052f);
                Check(art.Body.bounds.size.y < restingSize.y * .75f &&
                    art.Body.bounds.size.x > restingSize.x && Mathf.Abs(art.Body.bounds.min.y - floor) < .0001f,
                    "Standing on the bonus bar compresses the body with its feet planted");
                var compressed = art.Body.bounds;
                flip.Tick(0); flip.Tick(-1);
                Check(art.Body.bounds == compressed, "Paused or negative ticks preserve the stored compression");
                flip.Tick(.07f);
                Check(art.Root.lossyScale.y > restingHeight * 1.25f && art.Body.bounds.min.y > floor,
                    "Leaving the bonus bar stretches the airborne body upward");
                flip.Cancel();
                Check(!flip.Active && !art.LandingActive && Vector3.Distance(art.Body.bounds.size, restingSize) < .0001f &&
                    Vector3.Distance(art.Root.position, restingPose) < .0001f,
                    "Cancelling a bonus bounce clears its stretch and restores the resting pose");
                flip.Begin(.5f);
                flip.Tick(.29f);
                Check(!art.LandingActive, "Airborne trampoline flip does not start its landing early");
                Check(flip.Active && art.Root.position.y > restingPose.y + .7f &&
                    Quaternion.Angle(art.Root.rotation, rotation) > 170, "Trampoline hop includes a full airborne flip");
                Check(player.transform.position == position && art.HitBounds == hitbox,
                    "Trampoline animation leaves player position and collision bounds untouched");
                flip.Tick(0);
                Check(flip.Active, "Paused animation retains its pose");
                flip.Tick(.21f);
                Check(!flip.Active && Vector3.Distance(art.Root.position, restingPose) < .0001f &&
                    Quaternion.Angle(art.Root.rotation, rotation) < .001f, "Flip lands exactly upright at its starting pose");
                Check(art.LandingActive, "A completed trampoline flip starts the shared landing squash");
                art.TickLanding(CharacterVisuals.LandingSeconds * .2f);
                Check(art.Body.bounds.size.y < restingSize.y * .8f &&
                    Mathf.Abs(art.Body.bounds.min.y - floor) < .0001f && art.HitBounds == hitbox,
                    "The bonus landing squashes again at the original floor without changing collisions");
                art.TickLanding(1);

                foreach (int rate in new[] { 30, 60, 120 })
                foreach (float seconds in new[] { .2f, .5f, .7f, 1.1f })
                {
                    bool squashed = false, stretched = false;
                    flip.Begin(seconds);
                    for (int frame = 0; frame < Mathf.CeilToInt(seconds * rate) + 1; frame++)
                    {
                        art.TickLanding(1f / rate);
                        flip.Tick(1f / rate);
                        if (flip.Active)
                        {
                            squashed |= art.Root.lossyScale.y < restingHeight * .95f;
                            stretched |= art.Root.lossyScale.y > restingHeight * 1.1f;
                        }
                        Check(art.HitBounds == hitbox && player.transform.position == position,
                            "Bonus deformation preserves movement and collision bounds at every frame rate");
                    }
                    Check(!flip.Active && squashed && stretched,
                        "Short and long bonus bounces compress, stretch and land at " + rate + " frames per second");
                    art.TickLanding(1);
                    Check(Vector3.Distance(art.Body.bounds.size, restingSize) < .0001f,
                        "Every bonus duration settles back to the original proportions");
                }
                foreach (bool clockwise in new[] { false, true })
                {
                    flip.Begin(.5f, clockwise); flip.Tick(.125f);
                    float angle = Mathf.DeltaAngle(rotation.eulerAngles.z, art.Root.rotation.eulerAngles.z);
                    Check(clockwise ? angle < 0 : angle > 0, "Requested flip direction rotates the actual art correctly");
                    flip.Tick(.375f);
                    Check(!flip.Active && art.HitBounds == hitbox, "Both flip directions restore the pose without moving hitboxes");
                }
                player.Move(-1, .01f);
                Check(player.HorizontalDirection == -1, "Left input supplies counterclockwise broad-support direction");
                player.transform.position = new Vector3(2.99f, player.transform.position.y, 0);
                player.Move(1, .01f);
                Check(player.transform.position.x < 0 && player.HorizontalDirection == 1,
                    "Wrapping right still reports rightward travel");
                player.Move(0, .01f);
                Check(player.HorizontalDirection == 0, "Stopping clears movement direction");
                player.Move(-1, .01f); player.ResetForRun();
                Check(player.HorizontalDirection == 0, "Restart cannot inherit a previous movement direction");
            });
            JackpotChecks.Run();
            Debug.Log("Reward wave checks passed: ordered spikes, fixed-width slots, holds, long frames, partial sets and collision-safe trampoline flips.");
        }
        internal static void FollowCelebrationBars(GameSession session, PlayerMovement player)
        {
            session.Transition.Celebration.BarStarted += color => PositionOnBar(session, player, color);
        }

        private static void PositionOnBar(GameSession session, PlayerMovement player, EnemyColor color)
        {
            var camera = Camera.main;
            if (camera == null) return;
            var colors = session.Hud.DisplayedColorClearBarColors;
            int index = colors.IndexOf(color);
            if (index < 0) return;
            float x = Mathf.Lerp(-3, 3, (index + .5f) / colors.Count);
            player.transform.position = new Vector3(x, player.transform.position.y, player.transform.position.z);
        }

        private static void CheckMissedBounce()
        {
            var camera = Camera.main;
            bool createdCamera = camera == null;
            if (createdCamera)
            {
                camera = new GameObject("Celebration check camera", typeof(Camera)).GetComponent<Camera>();
                camera.tag = "MainCamera";
                camera.orthographic = true;
                camera.orthographicSize = 6;
                camera.transform.position = Vector3.back * 10;
            }
            bool previousMobile = GameSession.ForceMobileMenuForTests;
            float previousAspect = camera.aspect;
            float previousSize = camera.orthographicSize;
            var dilationObject = new GameObject("Reward dilation check", typeof(Camera), typeof(MagicPowerPresentation));
            dilationObject.GetComponent<Camera>().enabled = false;
            var dilation = dilationObject.GetComponent<MagicPowerPresentation>();
            try
            {
                foreach (bool mobile in new[] { false, true })
                foreach (int rate in new[] { 30, 60, 120 })
                foreach (int missIndex in new[] { -1, 0, 1, 2 })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    GameSession.ForceMobileMenuForTests = mobile;
                    camera.aspect = mobile ? 390f / 844 : 960f / 540;
                    camera.orthographicSize = Mathf.Max(6, 3.2f / camera.aspect);
                    VisualUpgrade.Upgrade(player.gameObject);
                    var session = grid.gameObject.AddComponent<GameSession>();
                    session.Configure(player);
                    if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                    var music = session.GetComponent<GameplayMusicPlayer>();
                    music.StopPlayback();
                    player.Survival.Hit();
                    player.Survival.TickSurvival(4);
                    int lives = player.Survival.Lives;
                    int powerDowns = 0, spikes = 0;
                    grid.GetComponent<SoundEffects>().CuePlayed += (cue, pitch) =>
                    { if (cue == SoundEffect.BarPowerDown) powerDowns++; };
                    var order = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green };
                    long fullBarScore = order.Length * session.Progress.EnemyPoints + 2 * session.Progress.FleetBonus;
                    for (int i = 0; i < order.Length; i++) ProgressionChecks.Add(grid, order[i], i * 2, 0);
                    foreach (var color in order)
                    {
                        var enemy = grid.GetComponentsInChildren<GridEnemy>();
                        foreach (var view in enemy)
                            if (view.Color == color) { grid.Combat.ClearMatchingChain(view.Id, color); break; }
                    }
                    Check(session.Progress.Score == fullBarScore, "The doubled fleet award arrives before the mini-game");
                    // Spend the magic independently of the reward so only the mini-game can hold dilation.
                    typeof(PlayerCombat).GetMethod("ResetMagic", System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.NonPublic).Invoke(player.Combat, null);
                    tongue.Cancel();
                    dilation.Configure(session, player);
                    dilation.Tick(.2f);
                    Check(!player.Combat.MagicPowerActive && dilation.PupilScale == MagicPowerPresentation.PoweredPupilScale,
                        "The extra-life countdown keeps pupils dilated after magic is spent");
                    session.Transition.Celebration.BarStarted += color =>
                        PositionOnBar(session, player, missIndex >= 0 && color == order[missIndex] ? order[(missIndex + 1) % order.Length] : color);
                    session.Transition.Celebration.BarSpiked += (color, _) =>
                    {
                        spikes++;
                        if (missIndex < 0 && color == order[order.Length - 1])
                            Check(player.Survival.LifeIcons.Gain.Outgoing && player.Survival.ControlsLocked,
                                "The final supported bar starts the player handoff");
                        else if (missIndex < 0 || color != order[missIndex])
                            Check(player.GetComponent<PlayerCelebrationFlip>()?.Active == true,
                                "A supported bar actually bounces the player");
                    };
                    float dt = 1f / rate;
                    for (int i = 0; i < rate * 15 && session.State == GameSession.RunState.Refilling &&
                        !session.Transition.Celebration.SimultaneousPowerDown; i++)
                    {
                        session.Tick(dt);
                        dilation.Tick(dt);
                        if (session.Transition.LifeRewardActive)
                            Check(dilation.PupilScale == MagicPowerPresentation.PoweredPupilScale,
                                "Dilation lasts through every bounce and the reward replacement entrance");
                    }
                    if (missIndex < 0)
                    {
                        Check(spikes == order.Length && powerDowns == 0 && player.Survival.Lives == lives + 1 &&
                            session.State == GameSession.RunState.Playing, "Bouncing on every bar earns exactly one extra life");
                        Check(session.Progress.Score == fullBarScore, "Winning the mini-game cannot award the fleet bonus again");
                        dilation.Tick(.2f);
                        Check(!session.Transition.LifeRewardActive && dilation.PupilScale == 1,
                            "Pupils return to normal after the earned-life handoff ends");
                        return;
                    }
                    Check(spikes == missIndex + 1 && powerDowns == 1 && session.Transition.Celebration.SimultaneousPowerDown,
                        "Missing any celebration bounce starts only one power-down");
                    for (int i = 0; i < order.Length; i++)
                        Check(session.Transition.Celebration.Visible(order[i]) == (i >= missIndex),
                            "Only the missed and remaining bars power down");
                    Check(!session.Transition.Celebration.NextBarColor.HasValue && player.Survival.Lives == lives &&
                        !player.Survival.LifeIcons.Gain.Active, "Missing a bar forfeits the mini-game reward");
                    session.Pause();
                    session.Tick(10);
                    dilation.Tick(10);
                    Check(dilation.PupilScale == MagicPowerPresentation.PoweredPupilScale,
                        "Pausing a missed bounce holds dilation through the power-down");
                    Check(session.Transition.Celebration.PowerDownProgress == 0, "Pause freezes the interrupted celebration");
                    session.Resume();
                    for (int i = 0; i < rate * 5 && session.State == GameSession.RunState.Refilling; i++)
                    {
                        session.Tick(dt);
                        dilation.Tick(dt);
                        if (session.Transition.LifeRewardActive)
                            Check(dilation.PupilScale == MagicPowerPresentation.PoweredPupilScale,
                                "Pupils stay dilated until missed bars finish powering down");
                    }
                    Check(session.State == GameSession.RunState.Playing && spikes == missIndex + 1 && powerDowns == 1,
                        "The next fleet spawns without another jump or power-down sound");
                    Check(session.Progress.Score == fullBarScore, "Missing a bounce cannot reduce the earned fleet bonus");
                    float endScale = dilation.PupilScale;
                    dilation.Tick(.05f);
                    Check(dilation.PupilScale < endScale && dilation.PupilScale > 1,
                        "Dilation eases out when the interrupted mini-game ends");
                    dilation.Tick(.2f);
                    Check(!session.Transition.LifeRewardActive && dilation.PupilScale == 1,
                        "The next fleet releases mini-game dilation");
                });
                foreach (bool mobile in new[] { false, true })
                foreach (int rate in new[] { 30, 60, 120 })
                foreach (int missIndex in new[] { -1, 0, 1, 2 })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    GameSession.ForceMobileMenuForTests = mobile;
                    camera.aspect = mobile ? 390f / 844 : 960f / 540;
                    camera.orthographicSize = Mathf.Max(6, 3.2f / camera.aspect);
                    VisualUpgrade.Upgrade(player.gameObject);
                    var session = grid.gameObject.AddComponent<GameSession>();
                    session.Configure(player);
                    if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                    var music = session.GetComponent<GameplayMusicPlayer>();
                    music.StopPlayback();
                    SpecialEnemyChecks.FillExtraLives(player);
                    int jackpots = 0, otherCues = 0, spikes = 0;
                    grid.GetComponent<SoundEffects>().CuePlayed += (cue, pitch) =>
                    {
                        if (cue == SoundEffect.Jackpot) jackpots++;
                        if (cue == SoundEffect.BarPowerUp || cue == SoundEffect.BarPowerDown) otherCues++;
                    };
                    var order = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green };
                    for (int i = 0; i < order.Length; i++) ProgressionChecks.Add(grid, order[i], i * 2, 0);
                    foreach (var color in order)
                        foreach (var view in grid.GetComponentsInChildren<GridEnemy>())
                            if (view.Color == color) { grid.Combat.ClearMatchingChain(view.Id, color); break; }
                    Check(jackpots == 1 && !session.Transition.Celebration.Waiting &&
                        Mathf.Abs(session.Transition.Celebration.PlaybackDuration - order.Length * .5f * music.BeatDuration) < .001f,
                        "At the life cap, the jackpot starts an immediate half-beat-per-bar cascade");
                    session.Transition.Celebration.BarStarted += color =>
                        PositionOnBar(session, player, missIndex >= 0 && color == order[missIndex]
                            ? order[(missIndex + 1) % order.Length] : color);
                    int bounces = 0;
                    session.Transition.Celebration.BarSpiked += (color, duration) =>
                    {
                        spikes++;
                        Check(Mathf.Abs(duration - .5f * music.BeatDuration) < .001f, "Every automatic jump lasts half a beat");
                        Check(session.Transition.Celebration.IlluminationFor(color) > 0,
                            "Automatic jumps flash their bar highlights");
                        var flip = player.GetComponent<PlayerCelebrationFlip>();
                        if (missIndex >= 0 && color == order[missIndex])
                        {
                            Check(flip == null || !flip.Active, "An unsupported automatic jump does not bounce the player");
                            return;
                        }
                        Check(flip != null && flip.Active, "A supported automatic jump bounces the player");
                        bounces++;
                        flip.Tick(duration * .5f);
                        Check(flip.Active, "The automatic bounce is still active halfway through its beat");
                        flip.Tick(duration * .5f + .0001f);
                        Check(!flip.Active, "The automatic bounce finishes within its half-beat interval");
                    };
                    for (int i = 0; i < rate * 5 && session.State == GameSession.RunState.Refilling; i++)
                        session.Tick(1f / rate);
                    Check(spikes == order.Length && jackpots == 1 && otherCues == 0 &&
                        session.State == GameSession.RunState.Playing && player.Survival.Lives == PlayerSurvival.MaxLives &&
                        bounces == order.Length - (missIndex >= 0 ? 1 : 0) && !player.Survival.LifeIcons.Gain.Active,
                        "The automatic sequence completes after hits and misses without awarding another life");
                });
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(dilationObject);
                GameSession.ForceMobileMenuForTests = previousMobile;
                if (createdCamera) UnityEngine.Object.DestroyImmediate(camera.gameObject);
                else { camera.aspect = previousAspect; camera.orthographicSize = previousSize; }
            }
        }

        private static void CheckPeakContact()
        {
            var cameraObject = new GameObject("Bar contact camera", typeof(Camera));
            try
            {
                var camera = cameraObject.GetComponent<Camera>();
                camera.orthographic = true;
                const float feetY = -4.83f;
                foreach (var screen in new[] { new Vector2(960, 540), new Vector2(3840, 2160),
                    new Vector2(390, 844), new Vector2(1206, 2622) })
                {
                    bool mobile = screen.y > screen.x;
                    camera.aspect = screen.x / screen.y;
                    camera.orthographicSize = Mathf.Max(6, 3.2f / camera.aspect);
                    float scale = GameSession.GuiScaleFor(mobile, screen.x, screen.y);
                    float height = screen.y / scale;
                    var slot = new Rect(20, (1 - camera.WorldToViewportPoint(new Vector3(0, -5.25f, 0)).y) * height, 50, 5);
                    float feet = (1 - camera.WorldToViewportPoint(new Vector3(0, feetY, 0)).y) * height;
                    float peak = GameplayHud.ColorClearBarPeakScale(camera, feetY, height);
                    var wave = new FullSetCelebration();
                    wave.Begin(new List<EnemyColor> { EnemyColor.Red }, duration: 1);
                    wave.Tick(.5f);
                    var acquisition = new ColorClearBarAnimation();
                    acquisition.Begin(EnemyColor.Red);
                    acquisition.Tick(ColorClearBarAnimation.Duration / 2);
                    var bar = wave.Present(EnemyColor.Red, slot, peak);
                    Check(bar.yMin <= feet && feet - bar.yMin < .07f * height / (2 * camera.orthographicSize),
                        "Bar apex reaches a little above the resting feet on desktop and phone screens");
                    Check(bar == acquisition.Present(EnemyColor.Red, slot, peak) && Mathf.Abs(bar.yMax - slot.yMax) < .001f,
                        "Acquisition and full-set jumps reach the same height and stay anchored to their slots");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(cameraObject); }
        }
        private static void CheckClearOrder()
        {
            foreach (int frameRate in new[] { 30, 60, 120 })
            foreach (var order in new[] {
                new[] { EnemyColor.Green, EnemyColor.Red, EnemyColor.Blue },
                new[] { EnemyColor.Blue, EnemyColor.Green, EnemyColor.Red } })
            {
                var earned = new List<EnemyColor>(order);
                var spikes = new List<EnemyColor>();
                var removed = new List<EnemyColor>();
                var wave = new FullSetCelebration();
                wave.BarSpiked += (color, duration) => spikes.Add(color);
                wave.ColorRemoved += removed.Add;
                wave.Begin(earned, new[] { order[0] }, duration: 1.8f, holdDuration: .3f,
                    order: FullSetCelebration.BarOrder.ClearOrder);
                Check(wave.LastColor == order[2], "The last cleared color stays last regardless of the next fleet");
                for (int frame = 0; frame < frameRate * 2; frame++) wave.Tick(1f / frameRate);
                for (int i = 0; i < order.Length; i++)
                    Check(spikes[i] == order[i] && removed[i] == order[i] && earned[i] == order[i],
                        "Bars spike and disappear in clear order without changing the caller's history");
                Check(spikes.Count == order.Length && removed.Count == order.Length && wave.Finished,
                    "Clear-order playback finishes once at desktop and phone frame rates");
            }
        }

        private static void CheckOverlap()
        {
            bool clockwise;
            Check(!PlayerCelebrationFlip.TryDirection(0, 10, 9.01f, 20, 1, out clockwise), "Less than ten percent cannot launch");
            Check(!PlayerCelebrationFlip.TryDirection(0, 10, 10, 20, 1, out clockwise), "Touching edges alone cannot launch");
            Check(!PlayerCelebrationFlip.TryDirection(0, 0, -1, 1, 1, out clockwise), "Zero-width body cannot launch");
            foreach (float movement in new[] { -1f, 0, 1 })
            {
                Check(PlayerCelebrationFlip.TryDirection(0, 10, 9, 20, movement, out clockwise) && !clockwise,
                    "Exactly ten percent on the right lifts into a counterclockwise flip");
                Check(PlayerCelebrationFlip.TryDirection(0, 10, -10, 1, movement, out clockwise) && clockwise,
                    "Exactly ten percent on the left lifts into a clockwise flip");
                Check(PlayerCelebrationFlip.TryDirection(0, 10, 5, 20, movement, out clockwise) && !clockwise,
                    "Exactly half-supported still follows the lifted side");
            }
            Check(PlayerCelebrationFlip.TryDirection(0, 10, 4.99f, 20, 1, out clockwise) && clockwise,
                "More than half-supported follows rightward motion despite right-side lift");
            Check(PlayerCelebrationFlip.TryDirection(0, 10, -10, 5.01f, -1, out clockwise) && !clockwise,
                "More than half-supported follows leftward motion despite left-side lift");
            Check(PlayerCelebrationFlip.TryDirection(0, 10, -10, 20, 0, out clockwise) && clockwise,
                "Centered stationary player uses a deterministic clockwise fallback");
            foreach (float scale in new[] { 1f, 1.6f, 2f, 3f })
            {
                var visible = new Rect(100 * scale, 0, 100 * scale, 5 * scale);
                var support = PlayerCelebrationFlip.BounceSupportRect(visible);
                Check(!PlayerCelebrationFlip.TryDirection(204 * scale, 214 * scale, visible.xMin, visible.xMax, 0, out clockwise) &&
                    PlayerCelebrationFlip.TryDirection(204 * scale, 214 * scale, support.xMin, support.xMax, 0, out clockwise),
                    "The extra right-side range launches players who were outside the original support");
                Check(PlayerCelebrationFlip.TryDirection(86 * scale, 96 * scale, support.xMin, support.xMax, 0, out clockwise),
                    "The extra left-side range matches the right side at desktop and phone scales");
                Check(!PlayerCelebrationFlip.TryDirection(204.01f * scale, 214.01f * scale, support.xMin, support.xMax, 0, out clockwise) &&
                    !PlayerCelebrationFlip.TryDirection(85.99f * scale, 95.99f * scale, support.xMin, support.xMax, 0, out clockwise),
                    "Players beyond the extended range still cannot launch");
            }
            var bar = GameplayHud.ColorClearBarSlotRect(0, 0, 100, 4, 0);
            Check(!PlayerCelebrationFlip.TryDirection(23, 33, bar.xMin, bar.xMax, 0, out clockwise),
                "Unpadded overlap excludes the visual gutter");
        }

        private static void CheckRandomOrder()
        {
            var gameplayRandom = UnityEngine.Random.state;
            var expectedRandom = UnityEngine.Random.value;
            UnityEngine.Random.state = gameplayRandom;
            for (int count = 2; count <= FullSetCelebration.MaxRewardBars; count++)
            foreach (int frameRate in new[] { 30, 60, 120 })
            {
                var colors = new List<EnemyColor>();
                for (int i = 0; i < count; i++) colors.Add((EnemyColor)i);
                var original = new List<EnemyColor>(colors);
                var removed = new List<EnemyColor>();
                var spiked = new List<EnemyColor>();
                var wave = new FullSetCelebration();
                wave.ColorRemoved += removed.Add;
                wave.BarSpiked += (color, duration) => spiked.Add(color);
                wave.Begin(colors, duration: .4f + count * .5f, holdDuration: .4f,
                    order: FullSetCelebration.BarOrder.Random);
                var resting = new Rect(20, 100, 40, 5);
                wave.Tick(.399f);
                foreach (var color in colors)
                    Check(wave.Visible(color) && wave.Present(color, resting) == resting,
                        "Random order keeps every bar still and lit during the hold");
                for (int frame = 0; frame < (count * .5f + .1f) * frameRate; frame++) wave.Tick(1f / frameRate);
                Check(wave.Finished && removed.Count == count && new HashSet<EnemyColor>(removed).Count == count &&
                    spiked.Count == count && spiked.TrueForAll(color => removed.Contains(color)),
                    "Shuffled bars spike and clear exactly once at desktop and phone frame rates");
                bool ordered = true;
                for (int i = 0; i < count; i++) if (removed[i] != colors[i]) ordered = false;
                Check(!ordered && wave.LastColor == removed[count - 1],
                    "The shuffled variation differs from the wave and exposes its actual final bar");
                Check(colors.TrueForAll(color => original[colors.IndexOf(color)] == color),
                    "Choosing presentation order preserves the caller's fixed display slots");
                wave.Tick(100); Check(removed.Count == count && spiked.Count == count,
                    "A completed shuffled sequence cannot repeat rewards or removals");
            }
            Check(UnityEngine.Random.value == expectedRandom, "Animation variation does not consume gameplay randomness");
            UnityEngine.Random.state = gameplayRandom;
        }

        private static void CheckFullSetDrain()
        {
            var wave = new FullSetCelebration();
            var colors = new List<EnemyColor> { EnemyColor.Red, EnemyColor.Blue };
            colors.Sort();
            wave.Begin(colors, duration: 2.5f, holdDuration: .5f);
            wave.Tick(1);
            Check(wave.PowerDownProgressFor(colors[0]) == 0 && wave.PowerDownProgressFor(colors[1]) == 0,
                "Full bars stay fully lit through the hold, rise and peak");
            wave.Tick(.25f);
            Check(Mathf.Abs(wave.PowerDownProgressFor(colors[0]) - .5f) < .0001f &&
                wave.PowerDownProgressFor(colors[1]) == 0 && wave.Visible(colors[0]),
                "Only the falling bar drains, before its scheduled removal");
            wave.Tick(0); wave.Tick(-1);
            Check(Mathf.Abs(wave.PowerDownProgressFor(colors[0]) - .5f) < .0001f,
                "Pause and negative ticks cannot advance the drain");
            wave.Tick(.25f);
            Check(wave.PowerDownProgressFor(colors[0]) == 1 && !wave.Visible(colors[0]) &&
                wave.PowerDownProgressFor(colors[1]) == 0, "Drain completes at the existing removal boundary");
            wave.Tick(.75f);
            Check(Mathf.Abs(wave.PowerDownProgressFor(colors[1]) - .5f) < .0001f,
                "The next full-set bar uses the same falling-half drain");
            wave.Begin(colors, duration: 2, simultaneousPowerDown: true);
            wave.Tick(1);
            foreach (var color in colors)
                Check(wave.PowerDownProgressFor(color) == wave.PowerDownProgress,
                    "Partial-set bars retain their shared drain timing");
            wave.Reset();
            Check(wave.PowerDownProgressFor(colors[0]) == 0, "Reset removes all drain state");
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Reward wave check failed: " + message); }
    }
}
