using System;
using System.Reflection;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayerLifeRewardChecks
    {
        public static void Run()
        {
            CheckTrajectory();
            CheckCapFlipContainment();
            CheckTutorialLives();
            foreach (bool full in new[] { false, true })
            foreach (bool room in new[] { false, true })
                CheckSession(full, room);
            if (Application.isPlaying) CheckMusicClock();
            Debug.Log("Life reward checks passed: final-bounce handoff, tally flight, offscreen replacement flip, controls, pause and music clock.");
        }

        private static void CheckTrajectory()
        {
            foreach (var screen in new[] { new Vector2(390, 844), new Vector2(960, 540), new Vector2(1206, 2622) })
            foreach (int rate in new[] { 30, 60, 120 })
            for (int slot = 0; slot < PlayerSurvival.MaxExtraLives; slot++)
            {
                var field = new Rect(0, 0, screen.x, screen.y);
                var takeoff = new Rect(screen.x * .6f, screen.y * .84f, 40, 32);
                var header = new GameplayHud.HeaderLayout(10, 0, screen.x - 20, (int)screen.y, slot + 1);
                var gain = new PlayerLifeGainAnimation();
                gain.Begin(slot, new Bounds(Vector3.zero, Vector3.one), Color.red, 1, 1);
                var tally = PlayerLifeIcons.IconRect(header.Lives, gain.Slot);
                float leftmostX = header.Lives.xMin + header.Lives.width / (2 * (slot + 1));
                Check(Mathf.Abs(tally.center.x - leftmostX) < .001f,
                    "A new spare fills the leftmost slot of the right-aligned row");
                Check(gain.Outgoing && gain.FlightRect(takeoff, tally, field) == takeoff,
                    "The outgoing character starts in its actual playing position");
                float previousY = takeoff.center.y;
                bool roseAboveTally = false;
                while (gain.Outgoing)
                {
                    var rect = gain.FlightRect(takeoff, tally, field);
                    Check(field.Contains(rect.min) && rect.xMax <= field.xMax && rect.yMax <= field.yMax,
                        "The outgoing character stays within the playfield");
                    roseAboveTally |= rect.center.y < tally.center.y;
                    gain.Tick(1f / rate);
                }
                Check(roseAboveTally && gain.FlightRect(takeoff, tally, field) == tally,
                    "The bounce arcs into the exact extra-life slot");
                var pose = gain.ReplacementPose(takeoff, screen.x);
                Check(pose.Body.xMin > screen.x && gain.Active, "The replacement begins beyond the screen after the tally arrives");
                gain.Tick(.5f);
                pose = gain.ReplacementPose(takeoff, screen.x);
                Check(pose.Body.center.y < previousY && Mathf.Abs(pose.Rotation) > 1,
                    "The incoming character flips through the air");
                gain.Tick(2);
                pose = gain.ReplacementPose(takeoff, screen.x);
                Check(!gain.Active && pose.Body == takeoff && pose.Rotation == 0, "The new character lands upright in the playing position");
                gain.Reset();
                Check(!gain.Active && gain.Slot == -1, "Restart clears the handoff");
            }
        }

        private static void CheckCapFlipContainment()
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
                    var header = GameplayHud.HeaderLayout.FromViewport(camera, width, height, PlayerSurvival.MaxExtraLives, mobile);
                    for (int slot = 0; slot < PlayerSurvival.MaxExtraLives; slot++)
                    for (int frame = 0; frame <= 120; frame++)
                    {
                        float t = frame / 120f;
                        const float growth = 1.35f;
                        var flip = PlayerLifeIcons.CapFlipDisplayRect(PlayerLifeIcons.IconRect(header.Lives, slot), t, field, growth);
                        var bounds = PlayerLifeIcons.LossArtworkBounds(flip, 360 * Mathf.SmoothStep(0, 1, t),
                            PlayerLifeIcons.LossVerticalScale(t), growth);
                        Check(bounds.xMin >= field.xMin - .002f && bounds.xMax <= field.xMax + .002f &&
                            bounds.yMin >= field.yMin - .002f && bounds.yMax <= field.yMax + .002f,
                            "The full-cap group flip stays inside the playfield");
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(cameraObject); }
        }

        private static void CheckTutorialLives()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player);
                session.PresentationPreview = true;
                int originalStart = session.StartLevel;
                session.LevelCatalog = LevelCatalog.Load(Resources.Load<TextAsset>("LevelMap"));
                var prepare = typeof(GameSession).GetMethod("PrepareRun", BindingFlags.Instance | BindingFlags.NonPublic);
                foreach (int level in new[] { 1, 2, 3, 4, RunProgress.FirstRegularLevel, 12, RunProgress.SpecialLoopLevel })
                {
                    session.StartLevel = level;
                    Check((bool)prepare.Invoke(session, null), "Each starting level can initialize its life rules");
                    bool tutorial = level >= RunProgress.MinLevel && level <= RunProgress.TutorialCount;
                    Check(player.Survival.TutorialMode == tutorial && player.Survival.Lives == PlayerSurvival.StartingLives,
                        "Every start has two extra lives, with unlimited respawns only in tutorials");
                }
                session.StartLevel = RunProgress.MinLevel;
                Check((bool)prepare.Invoke(session, null), "Tutorial respawn fixture starts");
                player.Music.StopPlayback();
                for (int spare = PlayerSurvival.StartingExtraLives; spare > 0; spare--)
                {
                    Check(player.Survival.Hit(true) && player.Survival.ExtraLives == spare - 1 && player.Survival.LifeIcons.Active &&
                        !player.Survival.LifeIcons.Gain.Active, "Available tutorial spares use the normal life-loss animation");
                    player.Survival.TickSurvival(4);
                }
                for (int death = 0; death < PlayerSurvival.MaxLives + 2; death++)
                {
                    Check(player.Survival.Hit(true) && player.Survival.Lives == 1 && !player.Survival.FatallyDefeated && player.Survival.ControlsLocked,
                        "Tutorial deaths without spares never cause game over");
                    Check(player.Survival.LifeIcons.Gain.Active && player.Survival.LifeIcons.Gain.Count == 0 && !player.Combat.Fire(),
                        "Tutorial respawn reuses the offscreen replacement entrance");
                    session.Tick(10);
                    player.Survival.TickSurvival(4);
                    Check(!player.Survival.LifeIcons.Gain.Active && !player.Survival.ControlsLocked && player.Survival.ExtraLives == 0,
                        "Each replacement returns control without adding spare lives");
                }
                Clear(grid, true);
                player.Music.StopPlayback();
                Check(session.Progress.IsTutorialLevel && player.Survival.ExtraLives == 0 &&
                    !session.Transition.Celebration.SimultaneousPowerDown, "Full tutorial bars start the life-reward mini-game");
                session.Tick(session.Transition.Celebration.FinalSpikeTime + .001f);
                Check(player.Survival.ExtraLives == 1 && player.Survival.LifeIcons.Gain.Outgoing && player.Survival.ControlsLocked,
                    "Completing the tutorial mini-game earns a spare life");
                session.Tick(100);
                session.Tick(100);
                Check(player.Survival.TutorialMode && player.Survival.ExtraLives == 1 && !player.Survival.ControlsLocked,
                    "The earned life carries into the next tutorial fleet");
                SpecialEnemyChecks.FillExtraLives(player);
                Check(player.Survival.ExtraLives == PlayerSurvival.MaxExtraLives && !player.Survival.GrantLife(),
                    "Tutorials and numbered levels share the same four-spare cap");
                session.StartLevel = originalStart;
            });
            for (int spares = 0; spares <= PlayerSurvival.MaxExtraLives; spares++)
                CheckTutorialGraduation(spares);
            CheckFinalTutorialMiniGame();
        }

        private static void CheckTutorialGraduation(int spares)
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player);
                session.LevelCatalog = LevelCatalog.Load(Resources.Load<TextAsset>("LevelMap"));
                session.Progress.Reset(RunProgress.TutorialCount);
                player.ResetForRun(true);
                player.Music.StopPlayback();
                while (player.Survival.ExtraLives > spares)
                {
                    Check(player.Survival.Hit(true), "Spend a tutorial spare");
                    player.Survival.TickSurvival(4);
                }
                while (player.Survival.ExtraLives < spares)
                    Check(player.Survival.GrantLife(), "Earn a tutorial spare");
                for (int i = 1; i < session.Progress.FleetsToClear; i++)
                    session.Progress.RegisterClear(1, true);
                Clear(grid, false);
                // The new level soundtrack can restart playback at the clear.
                player.Music.StopPlayback();
                Check(session.Progress.Level == RunProgress.FirstRegularLevel && player.Survival.ExtraLives == spares,
                    "Completing the tutorial advances to level one with the spares earned so far");
                session.Tick(100);
                int missing = Mathf.Max(0, PlayerSurvival.StartingExtraLives - spares);
                var gain = player.Survival.LifeIcons.Gain;
                if (missing > 0)
                {
                    Check(gain.Outgoing && gain.Count == missing && gain.Slot == spares && player.Survival.ControlsLocked &&
                        !player.Survival.TutorialMode, "Graduation only launches the missing spares into empty tally slots");
                    for (int slot = 0; slot < PlayerSurvival.StartingExtraLives; slot++)
                        Check(gain.PendingSlot(slot) == (slot >= spares), "Existing spares stay visible during the top-up");
                    session.Tick(gain.FlightDuration + .001f);
                    Check(gain.Entering && player.Survival.ControlsLocked, "The added spares settle before the replacement enters");
                    session.Tick(gain.EntranceDuration + .01f);
                }
                else
                    Check(!gain.Active, "Already having two or more spares skips the graduation reward animation");
                session.Tick(100);
                Check(!player.Survival.ControlsLocked && !player.Survival.TutorialMode && session.State == GameSession.RunState.Playing &&
                    player.Survival.ExtraLives == Mathf.Max(spares, PlayerSurvival.StartingExtraLives),
                    "Level one keeps all earned spares and guarantees a minimum of two");
            });
        }

        private static void CheckFinalTutorialMiniGame()
        {
            foreach (int spares in new[] { 0, 1, 2 })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player);
                session.LevelCatalog = LevelCatalog.Load(Resources.Load<TextAsset>("LevelMap"));
                session.Progress.Reset(RunProgress.TutorialCount);
                player.ResetForRun(true);
                player.Music.StopPlayback();
                while (player.Survival.ExtraLives > spares)
                {
                    Check(player.Survival.Hit(true), "Spend a spare before the final tutorial mini-game");
                    player.Survival.TickSurvival(4);
                }
                for (int i = 1; i < session.Progress.FleetsToClear; i++)
                    session.Progress.RegisterClear(1, true);
                Clear(grid, true);
                player.Music.StopPlayback();
                session.Tick(session.Transition.Celebration.FinalSpikeTime + .001f);
                Check(player.Survival.ExtraLives == spares + 1 && player.Survival.LifeIcons.Gain.Outgoing && player.Survival.TutorialMode,
                    "The final tutorial fleet can still award a mini-game spare");
                for (int i = 0; i < 5 && session.State == GameSession.RunState.Refilling; i++)
                    session.Tick(100);
                Check(session.State == GameSession.RunState.Playing && !player.Survival.TutorialMode &&
                    player.Survival.ExtraLives == Mathf.Max(spares + 1, PlayerSurvival.StartingExtraLives) &&
                    !player.Survival.LifeIcons.Gain.Active,
                    "Graduation preserves the final mini-game reward and tops up only if necessary");
            });
        }

        private static void CheckSession(bool full, bool room)
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player);
                player.Music.StopPlayback();
                if (room) { player.Survival.Hit(); player.Survival.TickSurvival(4); }
                else SpecialEnemyChecks.FillExtraLives(player);
                int lives = player.Survival.Lives, arrivals = 0;
                session.WaveSpawned += () => arrivals++;
                Clear(grid, full);
                player.Music.StopPlayback();
                bool rewarded = full && room;
                Check(player.Survival.Lives == lives && !player.Survival.LifeIcons.Gain.Active, "The tally handoff waits for the final successful bounce");
                float spike = session.Transition.Celebration.FinalSpikeTime;
                session.Tick(Mathf.Max(0, spike - .001f));
                Check(!player.Survival.LifeIcons.Gain.Active, "No character leaves the field before the final bounce");
                session.Tick(.002f);
                var gain = player.Survival.LifeIcons.Gain;
                int rewardSlot = gain.Slot;
                Check(gain.Active == rewarded && player.Survival.Lives == lives + (rewarded ? 1 : 0),
                    "Only the successful mini-game starts the extra-life handoff");
                if (rewarded)
                {
                    Check(gain.Outgoing && player.Survival.ControlsLocked && !player.Combat.Fire() && Mathf.Abs(player.transform.position.x) < .001f &&
                        !CharacterVisuals.Ensure(player.gameObject).Body.enabled,
                        "The outgoing player is hidden and the handoff locks gameplay input");
                    var position = player.transform.position;
                    player.Move(1, 1);
                    Check(player.transform.position == position, "Movement cannot interrupt the reward");
                    session.Pause();
                    session.Tick(10);
                    Check(gain.Age == 0 && player.Survival.ControlsLocked, "Pause freezes the handoff");
                    session.Resume();
                    player.Music.StopPlayback();
                    session.Tick(gain.FlightDuration + .001f);
                    Check(gain.Active && !gain.Outgoing && player.Survival.ControlsLocked && arrivals == 0,
                        "The tally settles before the replacement flips in");
                    session.Tick(gain.EntranceDuration + .001f);
                    Check(!gain.Active && !player.Survival.ControlsLocked && CharacterVisuals.Ensure(player.gameObject).Body.enabled,
                        "The new character becomes visible and controllable only after landing");
                }
                session.Tick(10); player.Survival.TickSurvival(10); session.Tick(10);
                Check(arrivals == 1 && player.Survival.Lives == lives + (rewarded ? 1 : 0), "The next wave and life award complete exactly once");
                if (rewarded)
                    Check(player.Survival.Hit(true) && player.Survival.LifeIcons.ConsumedSlot == rewardSlot,
                        "The next jump spends the same leftmost slot the reward filled");
            });
        }

        private static void CheckMusicClock()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = Session(grid, player);
                var music = player.Music;
                music.StopPlayback(); player.Survival.Hit(); player.Survival.TickSurvival(4);
                var clip = AudioClip.Create("Reward clock", 44100 * 30, 1, 44100, false);
                try
                {
                    music.Source.clip = clip;
                    music.Source.pitch = 0;
                    music.Source.Play();
                    Seek(music, 1.1f);
                    float began = music.PlaybackSeconds;
                    Clear(grid, true);
                    float launch = began + session.Transition.Celebration.FinalSpikeTime;
                    Seek(music, launch - .01f); session.Tick(100);
                    Check(!player.Survival.LifeIcons.Gain.Active, "Frame time cannot start the handoff before the soundtrack spike");
                    Seek(music, launch + .01f); session.Tick(.001f);
                    var gain = player.Survival.LifeIcons.Gain;
                    Check(gain.Outgoing && gain.Age == 0, "The soundtrack spike starts the handoff");
                    session.Tick(10);
                    Check(gain.Age == 0, "A stationary soundtrack does not advance the handoff");
                    Seek(music, launch + gain.Duration + .1f); session.Tick(.001f);
                    Check(!gain.Active && !player.Survival.ControlsLocked, "The soundtrack completes the replacement and unlocks control");
                }
                finally { music.StopPlayback(); UnityEngine.Object.DestroyImmediate(clip); }
            });
        }

        private static GameSession Session(EnemyGrid grid, PlayerMovement player)
        {
            var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
            RewardWaveChecks.FollowCelebrationBars(session, player);
            if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(session, null);
            if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
            return session;
        }

        private static void Clear(EnemyGrid grid, bool full)
        {
            var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
            var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
            grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
            if (!full) grid.ResetColorClearStreak();
            grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
        }

        private static void Seek(GameplayMusicPlayer music, float seconds) =>
            music.Source.timeSamples = Mathf.RoundToInt(seconds * music.Source.clip.frequency);
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Life reward check failed: " + message); }
    }
}
