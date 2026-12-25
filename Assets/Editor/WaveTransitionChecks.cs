using System.Linq;
using System;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class WaveTransitionChecks
    {
        public static void RunRefillInPlayMode()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            SessionState.SetBool("CandyCruisers.RefillBeatChecks", true);
            EditorApplication.playModeStateChanged += OnRefillPlayMode;
            EditorApplication.isPlaying = true;
        }
        [InitializeOnLoadMethod]
        private static void RestoreRefillChecks()
        {
            if (SessionState.GetBool("CandyCruisers.RefillBeatChecks", false))
                EditorApplication.playModeStateChanged += OnRefillPlayMode;
        }
        private static void OnRefillPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnRefillPlayMode;
            SessionState.SetBool("CandyCruisers.RefillBeatChecks", false);
            int exitCode = 0;
            try { RunRefillDelayEnvelope(); }
            catch (Exception error) { Debug.LogException(error); exitCode = 1; }
            finally { MetronomeCheckSettings.EndRuntime("CandyCruisers.RefillBeatChecks"); }
            EditorApplication.Exit(exitCode);
        }
        // LineRenderer gradients can quantize channel values when read back.
        private static bool TintMatches(Color a, Color b) =>
            Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b), Mathf.Abs(a.a - b.a)) < .0041f;

        private static void CheckFinalReturnCelebrationTint()
        {
            foreach (bool magic in new[] { false, true })
            foreach (float frame in new[] { 1f / 30, 1f / 60, 1f / 120, .1f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                session.GetComponent<GameplayMusicPlayer>().StopPlayback();
                player.Survival.Hit(); player.Survival.TickSurvival(4);
                RewardWaveChecks.FollowCelebrationBars(session, player);
                var first = ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 0);
                var last = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                grid.Combat.ClearMatchingChain(first.Id, EnemyColor.Blue);
                player.transform.position = new Vector3(last.transform.position.x, -4.6f, 0);
                tongue.TryFire(EnemyColor.Red, 20, magic);
                for (int count = 0; session.State == GameSession.RunState.Playing && count < 1000; count++) tongue.Tick(frame, grid);
                Check(session.State == GameSession.RunState.Refilling && tongue.Active && session.Transition.Celebration.NextBarColor == EnemyColor.Blue,
                    "A final normal or magic hit starts with the first earned bar color while its tongue remains visible");
                // Force a different next-wave preview, including a newly available magic preview.
                player.Combat.Colors.PrepareNextWave(new[] { EnemyColor.Red });
                tongue.SetReturnColor(EnemyColor.Red, true);
                void CheckTint(Color expected)
                {
                    var line = tongue.GetComponent<LineRenderer>();
                    Check(TintMatches(player.Combat.DisplayColor, expected) && TintMatches(player.Combat.AccentColor, expected) &&
                        line.colorGradient.colorKeys.All(key => TintMatches(key.color, expected)) && TintMatches(tongue.TipBulb.color, expected),
                        "Player, border accent, entire returning tongue and tip share the same celebration tint");
                }
                CheckTint(GamePalette.Get(EnemyColor.Blue));
                float remaining = tongue.RemainingReturnSeconds;
                tongue.Tick(remaining * .375f, grid); CheckTint(GamePalette.Get(EnemyColor.Blue));
                tongue.Tick(remaining * .375f, grid); CheckTint(GamePalette.Get(EnemyColor.Blue));
                session.Transition.Celebration.Tick(FullSetCelebration.FirstJumpDelayBeats * session.GetComponent<GameplayMusicPlayer>().BeatDuration + .1f);
                player.Combat.SetCelebrationColor(session.Transition.Celebration.Color);
                CheckTint(session.Transition.Celebration.Color);
                tongue.Draw(); CheckTint(session.Transition.Celebration.Color);
                tongue.Tick(remaining, grid);
                Check(!tongue.Active && player.Combat.ReturnColorPreview != EnemyColor.Blue,
                    "The next-shot reservation remains independent of the celebration display");
                player.Combat.SetCelebrationColor(null);
                Check(tongue.TryFire(EnemyColor.Red, 3), "The fresh shot is accepted after the final return");
                Check(TintMatches(tongue.GetComponent<LineRenderer>().startColor, GamePalette.Get(EnemyColor.Red)) &&
                    TintMatches(tongue.TipBulb.color, GamePalette.Get(EnemyColor.Red)),
                    $"A fresh shot cannot inherit a stale celebration tint (line={tongue.GetComponent<LineRenderer>().startColor}, tip={tongue.TipBulb.color}, expected={GamePalette.Get(EnemyColor.Red)})");
            });
        }

        public static void Run()
        {
            CheckFinalReturnCelebrationTint();
            var root = new GameObject("Transition fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            var playerObject = new GameObject("Transition player", typeof(PlayerMovement), typeof(SpriteRenderer));
            var mouth = new GameObject("Transition tongue", typeof(LineRenderer), typeof(TongueShot));
            bool enabled = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            var random = UnityEngine.Random.state;
            try
            {
                var line = mouth.GetComponent<LineRenderer>();
                line.startWidth = .075f; line.endWidth = .11f;
                var tongue = mouth.GetComponent<TongueShot>();
                tongue.TryFire(EnemyColor.Red, 10);
                tongue.Tick(.1f);
                Near(tongue.Length, 1.4f, "Normal extension speed");
                tongue.Cancel();
                tongue.TryFire(EnemyColor.Red, 10, true);
                tongue.Tick(.1f);
                Check(line.enabled && !tongue.TryFire(EnemyColor.Blue, 10), "Magic fires immediately and blocks repeated fire");
                Near(tongue.Length, 5.6f, "Magic extension is immediately four times normal speed");
                Near(line.startWidth, .09f, "Magic base is twenty percent thicker");
                Near(line.endWidth, .132f, "Magic tip is twenty percent thicker");
                tongue.Cancel();
                tongue.TryFire(EnemyColor.Red, 2, true);
                tongue.Tick(2f / 56);
                tongue.Tick(.02f);
                Near(tongue.Length, 1.6f, "Missed magic retracts at normal tongue speed");
                tongue.Cancel();
                tongue.TryFire(EnemyColor.Red, 2);
                Near(line.endWidth, .11f, "Normal width restored after magic");
                tongue.Cancel();

                var grid = root.GetComponent<EnemyGrid>();
                var spawner = root.GetComponent<EnemyRowSpawner>();
                spawner.Configure(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Blue Enemy.prefab"),
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Enemy.prefab"));
                var player = playerObject.GetComponent<PlayerMovement>();
                playerObject.GetComponentInChildren<SpriteRenderer>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/PlayerPlaceholder.png");
                mouth.transform.SetParent(playerObject.transform, false);
                player.Configure(grid, tongue, playerObject.GetComponentInChildren<SpriteRenderer>());
                var session = root.AddComponent<GameSession>();
                session.Configure(player);
                RewardWaveChecks.FollowCelebrationBars(session, player);
                typeof(GameSession).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                var music = root.GetComponent<GameplayMusicPlayer>();
                music.StopPlayback();
                player.Survival.Hit(); player.Survival.TickSurvival(4);
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = 1 << (int)EnemyColor.Blue;
                var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                playerObject.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
                Check(player.Combat.Fire(), "Fire at last enemy");
                tongue.Tick(.33f, grid);
                Check(session.State == GameSession.RunState.Refilling && tongue.Active && tongue.PullingEnemy,
                    "Last normal hit keeps the captured enemy through its push and return");
                tongue.Tick(.06f, grid);
                Check(tongue.Retracting, "The last enemy starts returning after its contact push");
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red, "Outgoing color stays until return");
                float length = tongue.Length;
                float firstWhitePhase = session.Transition.Celebration.PlaybackDuration * .25f;
                session.Tick(firstWhitePhase);
                Check(grid.Model.Count == 0 && tongue.Active, "Refill waits for returning tongue");
                tongue.Tick(.01f, grid);
                Check(tongue.Length < length && tongue.Length > 0, "Retraction remains animated during refill");
                SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                tongue.Tick(10, grid);
                player.Combat.RefreshColor(true);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue && player.Combat.DisplayColor == GamePalette.Get(EnemyColor.Red) &&
                    player.Combat.CelebrationColor == session.Transition.Celebration.Color && !player.Combat.Fire(),
                    "The player reserves the next fleet color while the celebration displays the outgoing color");
                session.Tick(session.Transition.Celebration.PlaybackDuration - firstWhitePhase - FullSetCelebration.ColorTransitionSeconds / 2);
                Check(grid.Model.Count == 0 && TintMatches(player.Combat.DisplayColor,
                    Color.Lerp(GamePalette.Get(EnemyColor.Red), GamePalette.Get(EnemyColor.Blue), .5f)),
                    "The removed color eases into the incoming color before the next fleet spawns");
                session.Tick(FullSetCelebration.ColorTransitionSeconds / 2 - .001f);
                session.Tick(.002f);
                Check(grid.Model.Count == 0 && session.Transition.Celebration.Finished,
                    "Last bar disappears before the following-beat spawn");
                session.Tick(player.Survival.LifeIcons.Gain.Duration + music.BeatDuration + .001f);
                Check(grid.Fleet.RemainingColorCount(EnemyColor.Blue) == SpawnScript.DevelopmentBatchSize(session.Progress.Level) && player.Combat.Colors.ReadyColor == EnemyColor.Blue,
                    "The reserved fleet and player use the same planned color");
                Check(player.Combat.DisplayColor == GamePalette.Get(EnemyColor.Blue) && !player.Combat.CelebrationColor.HasValue,
                    "Removing the celebration tint cannot recolor the player on the spawn frame");

                grid.Formation.FinishFormationMotion();
                player.Survival.Hit(); player.Survival.TickSurvival(4);
                tongue.TryFire(EnemyColor.Blue, 10, true);
                var bottom = grid.View(grid.Model.At(2, SpawnScript.DevelopmentBatchRows(session.Progress.Level) - 1).Id).GetComponentInChildren<SpriteRenderer>().bounds.min.y;
                tongue.Tick((bottom - tongue.transform.position.y) / 56 + .001f, grid);
                Check(grid.Model.Count == 0 && tongue.Active && tongue.Retracting, "Last magic hit also returns visibly");
                session.Tick(.1f);
                Check(grid.Model.Count == 0, "Magic return cannot hit the next batch");
                tongue.Tick(10, grid);
                player.Combat.RefreshColor();
                session.Tick(session.Transition.Celebration.PlaybackDuration);
                Check(grid.Model.Count == 0, "Magic refill also keeps the last bar-removal frame empty");
                session.Tick(player.Survival.LifeIcons.Gain.Duration + music.BeatDuration + .001f);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red && player.Combat.DisplayColor == GamePalette.Get(EnemyColor.Red) &&
                    grid.Fleet.RemainingColorCount(EnemyColor.Red) > 0,
                    "The next celebration ends on a color in the new reserved fleet");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(playerObject);
                SpawnOverride.Enabled = enabled;
                SpawnOverride.Types = types;
                UnityEngine.Random.state = random;
            }
            Debug.Log("Wave transition checks passed: magic width/speed, visible final-hit returns, non-grey player and retained final celebration color.");
            RunRefillDelayEnvelope();
        }
        public static void RunRefillDelayEnvelope()
        {
            CheckDownbeatPlanning();
            CheckArrivalPlanning();
            if (Application.isPlaying) CheckPlayingDownbeatSequence();
            foreach (float tempo in new[] { 115.03f, 125, 140, 142 })
            {
                float beat = 60 / tempo;
                Near(FleetTransition.SecondsToNextBeat(3, beat), beat, "A bar removed on a beat waits for the next one");
                Near(FleetTransition.SecondsToNextBeat(3.25f, beat), beat * .75f, "Quarter-beat removal aligns with the following beat");
                Near(FleetTransition.SecondsToNextBeat(3.75f, beat), beat * .25f, "Late-beat removal uses the remaining quarter beat");
                Near(FleetTransition.SecondsToNextBeat(-.25f, beat), beat * .25f, "Music's opening offset aligns with beat zero");
            }
            foreach (bool partial in new[] { false, true })
            foreach (bool longFrame in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                RewardWaveChecks.FollowCelebrationBars(session, player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                var music = grid.GetComponent<GameplayMusicPlayer>();
                music.StopPlayback();
                player.Survival.Hit(); player.Survival.TickSurvival(4);
                float beat = music.BeatDuration;
                int arrivals = 0, removals = 0;
                session.WaveSpawned += () => arrivals++;
                session.Transition.Celebration.ColorRemoved += color => removals++;
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(session.State == GameSession.RunState.Playing && !session.Transition.Celebration.Active,
                    "A non-final earned bar does not begin refill");
                if (partial) grid.ResetColorClearStreak();
                grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                int bars = partial ? 1 : 2;
                float barBeats = partial ? 1 : FleetTransition.MinimumColorClearBarSequenceBeats(bars);
                float barStep = FleetTransition.ColorClearBarStepBeats(barBeats, bars);
                float duration = (barBeats + (partial ? 0 : FullSetCelebration.FirstJumpDelayBeats)) * beat;
                Check(session.State == GameSession.RunState.Refilling &&
                    Mathf.Abs(session.Transition.Celebration.PlaybackDuration - duration) < .0001f,
                    $"Silent full-set celebration gives every earned bar a complete fallback beat (partial={partial}, bars={bars}, actual={session.Transition.Celebration.PlaybackDuration}, expected={duration}, state={session.State})");
                session.Tick(barStep * beat * .75f);
                Check(removals == 0 && grid.Model.Count == 0 && !session.Transition.Celebration.Finished,
                    "The first earned bar gets a visible color flash before powering down");
                session.Tick(duration - barStep * beat * .75f - .001f);
                Check(grid.Model.Count == 0 && session.State == GameSession.RunState.Refilling,
                    "Next fleet waits until the earned bars have run out");
                session.Tick(longFrame ? 100 : .002f);
                if (partial)
                {
                    Check(removals == bars && grid.Fleet.RemainingCount == SpawnScript.DevelopmentBatchSize(session.Progress.Level) &&
                        session.State == GameSession.RunState.Playing && arrivals == 1,
                        "Partial bars power down together and the next fleet begins on the fallback downbeat");
                    session.Tick(1);
                    Check(arrivals == 1 && !session.Transition.Celebration.Active && !player.Combat.CelebrationColor.HasValue,
                        "The partial refill completes once without a post-bar hold");
                    return;
                }
                Check(session.Transition.Celebration.Finished && removals == bars && grid.Model.Count == 0 && arrivals == 0 &&
                    !session.Transition.Celebration.Visible(session.Transition.Celebration.LastColor.Value),
                    "Removing the final bar never spawns the next fleet in the same update, even after a long frame");
                var heldColor = player.Combat.DisplayColor;
                session.Pause(); session.Tick(100);
                Check(grid.Model.Count == 0 && player.Combat.DisplayColor == heldColor, "Pause freezes the post-bar beat wait and final player color");
                session.Resume(); music.StopPlayback();
                session.Tick(0); session.Tick(-1); session.Tick(beat - .001f);
                Check(grid.Model.Count == 0 && arrivals == 0 && !player.Combat.Fire() && player.Survival.ControlsLocked == player.Survival.LifeIcons.Gain.Active &&
                    player.Combat.DisplayColor == heldColor && removals == bars,
                    "The empty field and final color hold until the next beat, without replaying bar removals");
                session.Tick(.002f);
                if (player.Survival.LifeIcons.Gain.Active)
                {
                    Check(arrivals == 0 && player.Survival.ControlsLocked, "The next fleet waits for the replacement entrance");
                    session.Tick(player.Survival.LifeIcons.Gain.Duration);
                }
                Check(grid.Fleet.RemainingCount == SpawnScript.DevelopmentBatchSize(session.Progress.Level) && session.State == GameSession.RunState.Playing && arrivals == 1,
                    "Next fleet begins spawning after the handoff");
                session.Tick(1);
                Check(arrivals == 1 && !session.Transition.Celebration.Active && !player.Combat.CelebrationColor.HasValue,
                    "The next beat spawns one batch and ends the held celebration");
            });
            Debug.Log("Refill delay envelope checks passed: unrounded arrival planning, four-beat overlapping buildups, two beats per full-set bar, partial bars, silent fallback, pause, negative/long frames and exactly-once arrival.");
        }

        private static void CheckDownbeatPlanning()
        {
            foreach (bool full in new[] { false, true })
            for (int bars = 1; bars <= FullSetCelebration.MaxRewardBars; bars++)
            for (float clearBeat = -.25f; clearBeat <= 8; clearBeat += .125f)
            {
                float sequence = full ? FleetTransition.MinimumColorClearBarSequenceBeats(bars) : 1;
                float arrival = FleetTransition.RefillArrivalBeat(clearBeat, sequence, full);
                Near(arrival, clearBeat + sequence + (full ? 3 : 1),
                    "Arrival follows the clear phase without rounding to a downbeat");
                if (full)
                {
                    Near(arrival - sequence, clearBeat + 3, "Full bars start exactly three beats after every clear");
                    Near(FleetTransition.ColorClearBarStepBeats(sequence, bars), 2, "Celebration jumps start two beats apart");
                }
            }
            Near(FleetTransition.RefillArrivalBeat(7.01f, FleetTransition.MinimumColorClearBarSequenceBeats(6), true), 22.01f,
                "A fractional-beat clear retains its phase through the three-beat hold and six bars");
        }

        private static void CheckPlayingDownbeatSequence()
        {
            foreach (bool single in new[] { false, true })
            foreach (bool partial in new[] { false, true })
            foreach (bool mapped in new[] { false, true })
            foreach (bool longFrame in new[] { false, true })
            foreach (bool lifeAwarded in new[] { false, true })
            foreach (bool orangeIntroduced in single ? new[] { false } : new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                RewardWaveChecks.FollowCelebrationBars(session, player);
                if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                if (!single) session.Progress.Reset(2);
                var music = grid.GetComponent<GameplayMusicPlayer>();
                music.StopPlayback();
                if (lifeAwarded) { player.Survival.Hit(); player.Survival.TickSurvival(4); }
                else SpecialEnemyChecks.FillExtraLives(player);
                var clip = AudioClip.Create(single ? GameplayMusicPlayer.CountingResourceName : "DiscoDescent", 44100 * 20, 1, 44100, false);
                try
                {
                    music.Source.clip = clip;
                    var cache = (System.Collections.Generic.Dictionary<AudioClip, SongBeatMap>)typeof(GameplayMusicPlayer)
                        .GetField("beatMaps", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(music);
                    cache[clip] = mapped ? new SongBeatMap
                    {
                        durationSeconds = 20,
                        beatTimes = new[] { .1f, .6f, 1.1f, 1.6f, 1.85f, 2.1f, 2.35f, 3.1f, 3.85f, 4.6f, 5.35f, 6.1f, 6.85f }
                    } : null;
                    music.Source.pitch = 0; // Keep the controlled sample clock fixed between explicit seeks.
                    music.Source.Play();
                    SeekBeat(music, single ? .02f : 2.125f);
                    Check(music.Source.isPlaying, "Fixture runs against a playing music clock");
                    int removals = 0, arrivals = 0;
                    session.Transition.Celebration.ColorRemoved += _ => removals++;
                    session.WaveSpawned += () => arrivals++;
                    var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                    var blue = ProgressionChecks.Add(grid, single ? EnemyColor.Red : EnemyColor.Blue, 2, 0);
                    var lastColor = single ? EnemyColor.Red : orangeIntroduced ? EnemyColor.Orange : EnemyColor.Green;
                    var lastEnemy = ProgressionChecks.Add(grid, lastColor, 4, 0);
                    grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                    if (partial && !single) grid.ResetColorClearStreak();
                    grid.Combat.ClearMatchingChain(blue.Id, blue.Color);
                    grid.Combat.ClearMatchingChain(lastEnemy.Id, lastEnemy.Color);
                    float began = music.PlaybackSeconds;
                    float clearBeat = music.BeatPosition;
                    bool partialSet = partial && !single;
                    int bars = single ? 1 : partial ? 2 : 3;
                    bool rewarded = lifeAwarded && !partialSet;
                    bool automatic = !partialSet && !lifeAwarded;
                    float minimumBarBeats = partialSet ? 1 : bars * (automatic ? .5f : orangeIntroduced ? 1.5f : 2);
                    float downbeat = FleetTransition.RefillArrivalBeat(music, clearBeat, minimumBarBeats, rewarded);
                    if (rewarded)
                        Near(music.BeatPositionAtTime(began + session.Transition.Celebration.PlaybackDuration) +
                            FleetTransition.FullSetFleetArrivalBeats, downbeat,
                            "An incoming life does not add measures to the three-beat hold");
                    float spawnBeat = automatic ? clearBeat + minimumBarBeats : downbeat - (partialSet ? 1 : FleetTransition.FullSetFleetArrivalBeats);
                    float barBeats = partialSet ? FleetTransition.ColorClearBarSequenceBeats(clearBeat, spawnBeat, 0) : minimumBarBeats;
                    float barStep = FleetTransition.ColorClearBarStepBeats(barBeats, bars);
                    float startBeat = (rewarded ? downbeat : spawnBeat) - barBeats;
                    Near(session.Transition.Celebration.PlaybackDuration, music.SecondsAtBeat(spawnBeat) - began,
                        "Alignment time is included before the removals, including through tempo changes");
                    Check(startBeat + .0001f >= clearBeat, "Bar animation never starts before the clear");
                    var resting = new Rect(0, 100, 40, 5);
                    Check(removals == 0 && arrivals == 0 && (partialSet ? session.Transition.Celebration.Color == Color.white : session.Transition.Celebration.NextBarColor.HasValue),
                        "Full sets accent their first bar immediately; partial power-down keeps its shared tint");
                    foreach (var color in new[] { EnemyColor.Red, EnemyColor.Blue, lastColor })
                        Check(session.Transition.Celebration.Present(color, resting) == resting,
                            "No bar growth begins before music advances into the first slot");
                    if (!partialSet && startBeat - clearBeat > .02f)
                    {
                        SeekBeat(music, startBeat - .1f); session.Tick(100);
                        Check(removals == 0 && session.Transition.Celebration.Waiting && session.Transition.Celebration.NextBarColor.HasValue,
                            "Full sets hold until the planned beat, regardless of frame time");
                        foreach (var color in new[] { EnemyColor.Red, EnemyColor.Blue, lastColor })
                            Check(session.Transition.Celebration.Present(color, resting) == resting,
                                $"Every full bar stays at rest throughout the alignment hold (color={color}, height={session.Transition.Celebration.Present(color, resting).height}, start={startBeat}, beat={music.BeatPosition})");
                        session.Tick(ColorClearBarAnimation.Duration + .001f);
                        var slot = session.Hud.DisplayedColorClearBarColors[0];
                        Check(session.Hud.DisplayedColorClearBarRect(slot, resting, 0, 0) !=
                            session.Hud.DisplayedColorClearBarRect(slot, resting, .25f, 0),
                            "Waiting bars resume soundtrack pulsing after the activation bounce");
                    }
                    SeekBeat(music, startBeat + Mathf.Min(barStep, spawnBeat - startBeat) * .75f);
                    session.Tick(.001f);
                    if (partialSet)
                    {
                        var blueSpike = session.Transition.Celebration.Present(EnemyColor.Blue, resting);
                        var greenSpike = session.Transition.Celebration.Present(lastColor, resting);
                        Check(removals == 0 && session.Transition.Celebration.Color == Color.white &&
                            blueSpike.height > resting.height && blueSpike == greenSpike &&
                            blueSpike.x == resting.x && blueSpike.width == resting.width,
                            "Partial clears spike all earned bars vertically while waiting for the downbeat");
                    }
                    else Check(removals == 0 && session.Transition.Celebration.Color != Color.white,
                        $"The first bar gets its full color-flash animation before disappearing (single={single}, mapped={mapped}, long={longFrame}, removals={removals}, beat={music.BeatPosition}, start={startBeat}, color={session.Transition.Celebration.Color}, finished={session.Transition.Celebration.Finished}, state={session.State}, playing={music.BeatClockRunning})");
                    session.Pause();
                    var held = player.Combat.DisplayColor;
                    session.Tick(100);
                    Check(removals == 0 && player.Combat.DisplayColor == held, "Pause freezes the planned removal sequence");
                    session.Resume();
                    // Resume may restore the configured soundtrack; continue the same controlled clock.
                    music.Source.clip = clip;
                    music.Source.pitch = 0;
                    music.Source.Play();
                    if (longFrame)
                    {
                        SeekBeat(music, downbeat + .1f); session.Tick(.001f);
                        if (rewarded)
                        {
                            Check(removals == bars && arrivals == 0 && player.Survival.LifeIcons.Gain.Active && player.Survival.ControlsLocked,
                                "Crossing the final bounce starts the handoff before spawning");
                            SeekBeat(music, music.BeatPositionAtTime(music.PlaybackSeconds + player.Survival.LifeIcons.Gain.Duration + .01f));
                            session.Tick(.001f);
                        }
                        Check(removals == bars && arrivals == 1 && session.State == GameSession.RunState.Playing,
                            "The next wave starts once the removal and any player handoff finish");
                        Check(grid.Model.Count == 0 && grid.Fleet.PendingSpawnCount > 0, "A crossing frame starts the one-beat warp without creating enemies early");
                        session.Tick(100); Check(arrivals == 1, "Long-frame arrival occurs once");
                        return;
                    }
                    if (partialSet)
                    {
                        SeekBeat(music, spawnBeat - .1f);
                        session.Tick(.001f);
                        Check(removals == 0 && arrivals == 0 && !session.Transition.Celebration.Finished,
                            "Partial bars stay powered until the fleet's arrival animation can begin");
                        SeekBeat(music, spawnBeat + .1f);
                        session.Tick(.001f);
                        Check(removals == bars && arrivals == 1 && session.State == GameSession.RunState.Playing &&
                            grid.Fleet.RemainingCount == SpawnScript.DevelopmentBatchSize(session.Progress.Level),
                            "All partial bars power down together before the fleet finishes on the planned downbeat");
                        CheckArrivalFinish(session, grid, music, clip);
                        session.Tick(100);
                        Check(arrivals == 1, "The planned arrival fires exactly once");
                        return;
                    }
                    for (int i = 0; i < bars; i++)
                    {
                        float removalBeat = Mathf.Min(startBeat + (i + 1) * barStep, spawnBeat);
                        SeekBeat(music, removalBeat - .1f);
                        session.Tick(.001f);
                        Check(removals == i && arrivals == 0, "Each bar remains until its scheduled removal beat");
                        SeekBeat(music, removalBeat + .1f);
                        session.Tick(.001f);
                        Check(removals == i + 1 && arrivals == (i == bars - 1 && !rewarded ? 1 : 0),
                            "Each full bar follows its scheduled interval");
                    }
                    player.Survival.TickSurvival(0);
                    if (rewarded)
                    {
                        Check(player.Survival.LifeIcons.Gain.Active && player.Survival.ControlsLocked && arrivals == 0,
                            "The final bounce starts the outgoing player handoff");
                        SeekBeat(music, music.BeatPositionAtTime(music.PlaybackSeconds + player.Survival.LifeIcons.Gain.Duration + .01f));
                        session.Tick(.001f);
                    }
                    Check(arrivals == 1 && session.State == GameSession.RunState.Playing &&
                        grid.Fleet.RemainingCount == SpawnScript.DevelopmentBatchSize(session.Progress.Level) && !session.Transition.Celebration.Active,
                        "The final bar clears on beat four and the fleet finishes growing on the next beat one");
                    CheckArrivalFinish(session, grid, music, clip);
                    session.Tick(100);
                    Check(arrivals == 1, "The planned arrival fires exactly once");
                }
                finally
                {
                    music.StopPlayback();
                    UnityEngine.Object.DestroyImmediate(clip);
                }
            });
        }

        private static void CheckArrivalPlanning()
        {
            var root = new GameObject("Arrival planning clock", typeof(GameplayMusicPlayer));
            var clip = AudioClip.Create("DiscoDescent", 44100 * 20, 1, 44100, false);
            try
            {
                var music = root.GetComponent<GameplayMusicPlayer>();
                music.Source.clip = clip;
                var cache = (System.Collections.Generic.Dictionary<AudioClip, SongBeatMap>)typeof(GameplayMusicPlayer)
                    .GetField("beatMaps", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(music);
                cache[clip] = new SongBeatMap { durationSeconds = 20,
                    beatTimes = new[] { .1f, .6f, 1.1f, 1.6f, 1.85f, 2.1f, 2.35f, 3.1f, 3.85f, 4.6f, 5.35f, 6.1f } };
                foreach (bool mapped in new[] { false, true })
                foreach (float tempo in new[] { 60f, 75, 115.03f, 125, 140, 150, 155, 180 })
                foreach (bool full in new[] { false, true })
                for (int bars = 1; bars <= FullSetCelebration.MaxRewardBars; bars++)
                for (float clearBeat = -.25f; clearBeat < 8; clearBeat += .125f)
                {
                    music.PreviewTime = mapped ? (float?)null : 0;
                    music.PreviewTempo = tempo;
                    float minimum = full ? FleetTransition.MinimumColorClearBarSequenceBeats(bars) : 1;
                    float downbeat = FleetTransition.RefillArrivalBeat(music, clearBeat, minimum, full);
                    float startBeat = downbeat - (full ? FleetTransition.FullSetFleetArrivalBeats : 1);
                    float countOffStart = full ? downbeat - minimum : clearBeat;
                    Near(downbeat, clearBeat + minimum + (full ? 3 : 1),
                        "Arrival is relative to the clear, independently of tempo and measure phase");
                    if (full) Near(countOffStart, clearBeat + 3, "Every full-set count-off begins three beats after the clear");
                    Check(music.SecondsAtBeat(downbeat) > music.SecondsAtBeat(startBeat),
                        "The fleet has a positive mapped growth interval before arrival");
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(clip); }
        }

        private static void CheckArrivalFinish(GameSession session, EnemyGrid grid, GameplayMusicPlayer music,
            AudioClip clip)
        {
            var portals = Array.FindAll(grid.GetComponentsInChildren<SummonPortal>(), portal => !portal.Dispersing);
            float startBeat = music.BeatPosition;
            float landingBeat = startBeat + EnemyGridFormation.FleetEntranceBeats;
            Check(grid.Formation.FormationMoving && grid.Model.Count == 0 && portals.Length > 0, "Every fleet holds movement during its one-beat warp");
            SeekBeat(music, startBeat + EnemyGridFormation.FleetEntranceBeats / 2f);
            grid.Formation.TickFormationMotion(0);
            foreach (var portal in portals)
                Check(portal.Progress > 0 && portal.Progress < 1, "Summoning portals are active halfway through the entrance");
            float progress = portals[0].Progress;
            session.Pause(); session.Tick(100);
            Check(portals[0].Progress == progress && grid.Model.Count == 0, "Pause freezes the clock-aligned portals");
            session.Resume(); music.Source.clip = clip; music.Source.pitch = 0; music.Source.Play();
            SeekBeat(music, landingBeat + .01f);
            grid.Formation.TickFormationMotion(0);
            var presentations = grid.GetComponentsInChildren<EnemyPresentation>();
            Check(presentations.Length == portals.Length && !grid.Formation.FormationMoving, "Enemies materialize after one soundtrack beat");
            foreach (var presentation in presentations)
                Check(!presentation.IsPhasing && presentation.SpawnOpacity == 1, "Every enemy materializes fully visible");
            foreach (var ability in grid.GetComponentsInChildren<EnemyAbilities>())
            {
                ability.BeginSpawnEffect();
                ability.GetComponent<EnemyPresentation>().SynchronizeArrival(music, music.PlaybackSeconds + EnemyPresentation.SpawnSeconds);
            }
            music.StopPlayback();
            foreach (var ability in grid.GetComponentsInChildren<EnemyAbilities>()) ability.Tick(EnemyPresentation.SpawnSeconds);
            foreach (var presentation in presentations)
                Check(!presentation.IsPhasing && presentation.SpawnOpacity == 1,
                    "An interrupted soundtrack completes the remaining arrival without stalling");
        }

        private static void SeekBeat(GameplayMusicPlayer music, float beat) =>
            music.Source.timeSamples = Mathf.RoundToInt(music.SecondsAtBeat(beat) * music.Source.clip.frequency);
        private static void Near(float actual, float expected, string message) => Check(Mathf.Abs(actual - expected) < .001f, message);
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Wave transition check failed: " + message); }
    }
}
