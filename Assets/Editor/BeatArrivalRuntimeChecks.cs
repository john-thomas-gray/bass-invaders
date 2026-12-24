using System;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class BeatArrivalRuntimeChecks
    {
        private const string Pending = "CandyCruisers.BeatArrivalChecks";
        private static readonly FieldInfo RestingScale = typeof(EnemyPresentation).GetField("restingBodyScale",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static int stage;
        private static float clearBeat, plannedArrivalBeat, landingBeat, startedBeat, firstFullBeat = float.NaN;
        private static float openingStartedBeat = float.NaN, openingLandingBeat;
        private static double began;
        private static bool capturedBefore, capturedLanding;
        private static int barSpikes, barCues;
        static BeatArrivalRuntimeChecks() => EditorApplication.update += Poll;

        public static void Run() => RunSized(960, 540);
        public static void RunPortrait() => RunSized(440, 820);
        private static void RunSized(int width, int height)
        {
            MetronomeCheckSettings.BeginRuntime(Pending, voice: true, visual: true);
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            foreach (var existing in Resources.FindObjectsOfTypeAll(type)) ((EditorWindow)existing).Close();
            var window = (EditorWindow)ScriptableObject.CreateInstance(type);
            window.ShowUtility(); window.position = new Rect(40, 40, width, height); window.Focus();
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Poll()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying) return;
            try
            {
                Application.runInBackground = true;
                if (began == 0) began = EditorApplication.timeSinceStartup;
                Require(EditorApplication.timeSinceStartup - began < 45, "Real playback timed out at stage " + stage);
                var session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
                if (session == null) return;
                if (session.IsPaused) session.Resume();
                var grid = session.GetComponent<EnemyGrid>();
                var music = session.GetComponent<GameplayMusicPlayer>();
                if (stage == 0)
                {
                    if (session.State != GameSession.RunState.MainMenu) return;
                    session.LevelCatalog = null;
                    session.StartLevel = RunProgress.MinLevel;
                    if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                    if (!music.Source.isPlaying) return;
                    DeveloperOptions.PlayerInvincible = true;
                    session.WaveSpawned += () => { if (stage == 1) openingStartedBeat = music.BeatPosition; };
                    session.StartRun();
                    stage = 1;
                }
                else if (stage == 1 && session.State == GameSession.RunState.Playing && grid.Model.Count > 0)
                {
                    if (grid.Formation.FormationMoving) return;
                    foreach (var presentation in grid.GetComponentsInChildren<EnemyPresentation>())
                        if (presentation.IsPhasing) return;
                    openingLandingBeat = openingStartedBeat + EnemyGridFormation.FleetEntranceBeats;
                    Require(Mathf.Abs(music.BeatPosition - openingLandingBeat) < .12f,
                        "The opening fleet finishes after one beat");
                    Debug.Log($"Real opening arrival: warp started at {openingStartedBeat:F3}; full fleet at {music.BeatPosition:F3}; landing beat {openingLandingBeat:F3}.");
                    Require(music.Source.clip.name == GameplayMusicPlayer.CountingResourceName || music.PlayCountingMetronome(),
                        "Real playback uses the spoken 1-2-3-4 track");
                    stage = 2;
                }
                else if (stage == 2 && music.BeatPosition > 2.25f && Mathf.Repeat(music.BeatPosition, 1) < .65f)
                {
                    int bars = grid.SeenColors().Count;
                    Require(bars == 2, "The reported regression uses two filled bar colors");
                    var player = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
                    DeveloperOptions.PlayerInvincible = false;
                    player.ResetForRun();
                    player.Survival.Hit(true); player.Survival.TickSurvival(4);
                    DeveloperOptions.PlayerInvincible = true;
                    RewardWaveChecks.FollowCelebrationBars(session, player);
                    clearBeat = music.BeatPosition;
                    plannedArrivalBeat = FleetTransition.RefillArrivalBeat(music, clearBeat, FleetTransition.MinimumColorClearBarSequenceBeats(bars), true);
                    grid.GetComponent<SoundEffects>().CuePlayed += (cue, pitch) =>
                    {
                        if (cue != SoundEffect.BarPowerUp) return;
                        Require(Mathf.Abs(music.BeatPosition - (clearBeat + 3 + 2 * barCues +
                            FullSetCelebration.SpikePhase * (barCues == 1 ? 1.5f : 2))) < .15f,
                            "Bar cues play at the soundtrack-timed apex of each jump");
                        Debug.Log($"Real bar cue {barCues + 1}: count {music.CurrentBeatInMeasure}, beat {music.BeatPosition:F3}.");
                        barCues++;
                    };
                    session.Transition.Celebration.BarSpiked += (color, duration) =>
                    {
                        int count = music.CurrentBeatInMeasure;
                        Require(barCues == barSpikes + 1, "The bar cue and apex occur in the same update");
                        Require(Mathf.Abs(music.BeatPosition - (clearBeat + 3 + 2 * barSpikes +
                            FullSetCelebration.SpikePhase * (barSpikes == 1 ? 1.5f : 2))) < .15f,
                            "Visible spikes follow the scheduled jumps without downbeat rounding");
                        var resting = new Rect(0, 100, 40, 5);
                        Require(session.Transition.Celebration.Present(color, resting).height > resting.height,
                            "The counted bar is visibly rising on its spoken beat");
                        Debug.Log($"Real bar pulse {barSpikes + 1}: count {count}, beat {music.BeatPosition:F3}.");
                        ScreenCapture.CaptureScreenshot($"TestResults/beat-countoff-bar-{barSpikes + 1}.png");
                        barSpikes++;
                    };
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) grid.Combat.ClearMagicChain(enemy.Id, 0);
                    Require(session.State == GameSession.RunState.Refilling, "Clearing the fleet starts the countdown");
                    session.WaveSpawned += () => { startedBeat = music.BeatPosition; landingBeat = startedBeat + EnemyGridFormation.FleetEntranceBeats; };
                    stage = 3;
                }
                else if (stage == 3)
                {
                    Require(music.Source.clip != null && music.Source.clip.name == GameplayMusicPlayer.CountingResourceName &&
                        music.Source.isPlaying, "The actual audio clock keeps playing through the transition");
                    float beat = music.BeatPosition;
                    if (session.State != GameSession.RunState.Playing) return;
                    Require(barSpikes == 2 && barCues == 2, "Both bars visibly pulse and sound on three and four before the fleet grows in");
                    var player = UnityEngine.Object.FindFirstObjectByType<PlayerMovement>();
                    Require(startedBeat >= plannedArrivalBeat && !player.Survival.LifeIcons.Gain.Active && !player.Survival.ControlsLocked,
                        $"Fleet grows in after the replacement has landed (start={startedBeat}, one={landingBeat})");
                    var presentations = grid.GetComponentsInChildren<EnemyPresentation>();
                    bool complete = grid.Model.Count > 0 && !grid.Formation.FormationMoving && Array.TrueForAll(presentations, presentation => !presentation.IsPhasing && AtFullSize(presentation));
                    if (complete && float.IsNaN(firstFullBeat))
                    {
                        firstFullBeat = beat;
                        Require(firstFullBeat >= landingBeat - .02f && firstFullBeat <= landingBeat + .12f,
                            $"The first complete pose is on the one-beat landing frame (first={firstFullBeat}, one={landingBeat})");
                    }
                    if (beat < landingBeat - .08f)
                    {
                        Require(grid.Formation.FormationMoving, "The fleet cannot sweep before the full beat finishes");
                        Require(grid.Model.Count == 0 && presentations.Length == 0 && grid.Fleet.PendingSpawnCount > 0, "Only portals exist during the fleet entrance");
                        if (!capturedBefore && beat >= landingBeat - .45f)
                        {
                            Require(music.BeatPosition < landingBeat, "Fleet warp precedes its one-beat arrival");
                            ScreenCapture.CaptureScreenshot("TestResults/beat-arrival-before-one.png");
                            capturedBefore = true;
                        }
                    }
                    if (beat >= landingBeat + .08f && !capturedLanding)
                    {
                        Require(beat < landingBeat + .3f,
                            "The warp finishes at its scheduled landing beat");
                        foreach (var presentation in presentations)
                            Require(!presentation.IsPhasing && AtFullSize(presentation), "The whole fleet has landed after one beat");
                        Require(capturedBefore, "Real frames show the build-up before landing");
                        ScreenCapture.CaptureScreenshot("TestResults/beat-arrival-on-one.png");
                        Debug.Log($"Real beat arrival: warp started at {startedBeat:F3}; first full fleet at {firstFullBeat:F3}; landing beat {landingBeat:F3}.");
                        capturedLanding = true;
                    }
                    if (capturedLanding && beat >= landingBeat + .6f)
                    {
                        foreach (var presentation in presentations)
                            Require(AtFullSize(presentation), "The fleet stays at full size after the impact, without settling");
                        Debug.Log("Beat arrival runtime checks passed: three-beat hold, consecutive bar pulses, one-beat arrivals and stable final pose.");
                        SessionState.SetBool(Pending, false);
                        MetronomeCheckSettings.EndRuntime(Pending);
                        EditorApplication.Exit(0);
                    }
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error);
                SessionState.SetBool(Pending, false);
                MetronomeCheckSettings.EndRuntime(Pending);
                EditorApplication.Exit(1);
            }
        }

        private static bool AtFullSize(EnemyPresentation presentation)
        {
            var body = presentation.GetComponent<GridEnemy>().Visuals.Body;
            return Vector3.Distance(body.transform.localScale, (Vector3)RestingScale.GetValue(presentation)) < .0001f && body.color.a == 1;
        }
        private static void Require(bool condition, string message)
        { if (!condition) throw new Exception("Beat arrival runtime check failed: " + message); }
    }
}
