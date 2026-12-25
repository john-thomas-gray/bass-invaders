using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class LifeSlimeRuntimeChecks
    {
        private const string Pending = "CandyCruisers.LifeSlimeChecks";
        private static int stage;
        private static bool capturedTakeoff, capturedReplacement, capturedEdge;
        private static double began, changed;
        static LifeSlimeRuntimeChecks() => EditorApplication.update += Poll;
        public static void Run()
        {
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            // The reward fixtures step through a whole refill without waiting for Play mode frames.
            if (!SessionState.GetBool(Pending + ".HandoffOnly", false) && !SessionState.GetBool(Pending + ".TutorialOnly", false))
            {
                using var palette = new PaletteCheckSettings();
                RewardWaveChecks.Run();
            }
            var window = EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView"));
            window.Show(); window.Focus();
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        public static void RunPortrait()
        { RunSized(440, 820); }
        public static void RunLandscape()
        { RunSized(960, 540); }
        public static void RunHandoffLandscape()
        {
            SessionState.SetBool(Pending + ".HandoffOnly", true);
            RunSized(960, 540);
        }
        public static void RunHandoffPortrait()
        {
            SessionState.SetBool(Pending + ".HandoffOnly", true);
            RunSized(440, 820);
        }
        public static void RunTutorialLandscape()
        {
            SessionState.SetBool(Pending + ".TutorialOnly", true);
            RunSized(960, 540);
        }
        public static void RunTutorialPortrait()
        {
            SessionState.SetBool(Pending + ".TutorialOnly", true);
            RunSized(440, 820);
        }

        private static void RunSized(int width, int height)
        {
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            foreach (var existing in Resources.FindObjectsOfTypeAll(type)) ((EditorWindow)existing).Close();
            var window = (EditorWindow)ScriptableObject.CreateInstance(type);
            window.ShowUtility(); window.position = new Rect(40, 40, width, height);
            type.GetProperty("selectedSizeIndex", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic).SetValue(window, 0);
            SessionState.SetBool(Pending + ".Phone", height > width);
            Run();
        }
        private static void Poll()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying) return;
            try
            {
                Application.runInBackground = true;
                bool phone = SessionState.GetBool(Pending + ".Phone", false);
                GameSession.ForceMobileMenuForTests = phone;
                GameplayFraming.ForceIphoneNotchOffsetForTests = phone;
                Application.targetFrameRate = phone ? 30 : 60;
                if (began == 0) began = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - began > 45) throw new Exception("Life slime preview timed out at stage " + stage);
                var session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
                var player = GameObject.Find("Player")?.GetComponent<PlayerMovement>();
                if (session == null || player == null) return;
                if (session.IsPaused) session.Resume();
                if (SessionState.GetBool(Pending + ".TutorialOnly", false))
                {
                    PollTutorial(session, player);
                    return;
                }
                if (stage == 0)
                {
                    if (!SessionState.GetBool(Pending + ".HandoffOnly", false))
                    {
                        // The fixture assertions use the original colors. Restore the live palette for captures.
                        using var palette = new PaletteCheckSettings();
                        PlayerLifeIconChecks.Run();
                        PlayerSlimeChecks.Run();
                        SafeRespawnChecks.Run();
                        PlayerDeathChecks.Run();
                    }
                    if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                    // This exercise covers regular-life handoffs, not tutorial respawns.
                    session.StartLevel = RunProgress.FirstRegularLevel;
                    session.StartRun();
                    stage++;
                }
                else if (stage == 1 && session.State == GameSession.RunState.Playing && session.GetComponent<EnemyGrid>().Model.Count > 0)
                {
                    player.Survival.Hit();
                    player.Survival.LifeIcons.BeginLoss(player.Survival.LifeIcons.ConsumedSlot, true);
                    changed = EditorApplication.timeSinceStartup; stage++;
                }
                else if (stage == 2 && !capturedTakeoff && EditorApplication.timeSinceStartup - changed > .4f)
                {
                    ScreenCapture.CaptureScreenshot("TestResults/life-slime-takeoff.png");
                    capturedTakeoff = true;
                }
                else if (stage == 2 && EditorApplication.timeSinceStartup - changed > .65f)
                {
                    Require(player.Survival.LifeIcons.Active, "Recoverable death has a jumping spare");
                    Require(player.Survival.Alive && player.Survival.ReplacementFalling && player.Survival.Invulnerable && !player.Survival.RespawnProtectionActive,
                        "The real falling player takes over invincible without starting the landing timer early");
                    ScreenCapture.CaptureScreenshot("TestResults/life-slime-drop.png");
                    stage++;
                }
                else if (stage == 3 && player.Survival.Alive && !player.Survival.LifeIcons.Active)
                {
                    var grid = session.GetComponent<EnemyGrid>();
                    RewardWaveChecks.FollowCelebrationBars(session, player);
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) grid.Combat.ClearMagicChain(enemy.Id, 0);
                    Require(!player.Survival.LifeIcons.Gain.Active, "The handoff waits for a successful final bounce");
                    stage++;
                }
                else if (stage == 4 && player.Survival.LifeIcons.Gain.Outgoing && player.Survival.LifeIcons.Gain.TravelProgress > .2f)
                {
                    ScreenCapture.CaptureScreenshot("TestResults/life-slime-trampoline.png"); stage++;
                }
                else if (stage == 5 && !capturedEdge && player.Survival.LifeIcons.Gain.Entering && player.Survival.LifeIcons.Gain.EntranceProgress > .17f)
                {
                    ScreenCapture.CaptureScreenshot("TestResults/life-slime-reward-entry-edge.png");
                    capturedEdge = true;
                }
                else if (stage == 5 && !capturedReplacement && player.Survival.LifeIcons.Gain.Active &&
                    !player.Survival.LifeIcons.Gain.Outgoing && player.Survival.LifeIcons.Gain.EntranceProgress > .35f)
                {
                    Require(player.Survival.ControlsLocked && CharacterVisuals.Ensure(player.gameObject).Body.enabled,
                        "The outgoing player has become an icon while the real replacement is still flipping in");
                    ScreenCapture.CaptureScreenshot("TestResults/life-slime-reward-replacement.png");
                    capturedReplacement = true;
                }
                else if (stage == 5 && !player.Survival.LifeIcons.Gain.Active && session.State == GameSession.RunState.Playing &&
                    session.GetComponent<EnemyGrid>().Model.Count > 0)
                {
                    Require(capturedReplacement && !player.Survival.ControlsLocked && CharacterVisuals.Ensure(player.gameObject).Body.enabled,
                        "The replacement lands before control and the next fleet return");
                    var grid = session.GetComponent<EnemyGrid>();
                    SpecialEnemyChecks.FillExtraLives(player);
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) grid.Combat.ClearMagicChain(enemy.Id, 0);
                    stage++;
                }
                else if (stage == 6 && player.Survival.LifeIcons.Choreography.FlipAngle > 100)
                {
                    ScreenCapture.CaptureScreenshot("TestResults/life-slime-cap-flip.png");
                    changed = EditorApplication.timeSinceStartup; stage++;
                }
                else if (stage == 7 && EditorApplication.timeSinceStartup - changed > .3)
                {
                    Debug.Log("Life slime runtime checks passed: music clocks, real death drop, final-bounce handoff, replacement flip and full-cap group flip.");
                    SessionState.SetBool(Pending, false); SessionState.SetBool(Pending + ".HandoffOnly", false); EditorApplication.Exit(0);
                }
            }
            catch (Exception error)
            {
                Debug.LogException(error); SessionState.SetBool(Pending, false); SessionState.SetBool(Pending + ".HandoffOnly", false); SessionState.SetBool(Pending + ".TutorialOnly", false); EditorApplication.Exit(1);
            }
        }
        private static void PollTutorial(GameSession session, PlayerMovement player)
        {
            var grid = session.GetComponent<EnemyGrid>();
            var gain = player.Survival.LifeIcons.Gain;
            if (stage == 0)
            {
                if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                session.StartLevel = RunProgress.TutorialCount;
                session.StartRun();
                stage++;
            }
            else if (stage == 1 && session.State == GameSession.RunState.Playing && grid.Model.Count > 0)
            {
                Require(player.Survival.TutorialMode && player.Survival.ExtraLives == PlayerSurvival.StartingExtraLives,
                    "Tutorial starts with two spare lives");
                for (int i = 0; i < PlayerSurvival.StartingExtraLives; i++)
                {
                    Require(player.Survival.Hit(true) && player.Survival.ExtraLives == PlayerSurvival.StartingExtraLives - i - 1,
                        "Tutorial hits spend the available spare lives");
                    player.Survival.TickSurvival(4);
                }
                Require(player.Survival.Hit(true) && player.Survival.ExtraLives == 0, "The next death starts an unlimited replacement");
                stage++;
            }
            else if (stage == 2 && !capturedEdge && gain.Entering && gain.EntranceProgress > .17f)
            {
                ScreenCapture.CaptureScreenshot("TestResults/tutorial-respawn-edge.png");
                capturedEdge = true;
            }
            else if (stage == 2 && gain.Entering && gain.EntranceProgress > .35f)
            {
                Require(player.Survival.ControlsLocked && player.Survival.ExtraLives == 0 && !player.Survival.FatallyDefeated,
                    "Tutorial death flips in a replacement without spending a spare");
                ScreenCapture.CaptureScreenshot("TestResults/tutorial-respawn.png");
                stage++;
            }
            else if (stage == 3 && !gain.Active && !player.Survival.Invulnerable && session.State == GameSession.RunState.Playing)
            {
                Require(!player.Survival.ControlsLocked && player.Survival.ExtraLives == 0, "Tutorial respawn returns control");
                for (int i = session.Progress.ClearedFleets + 1; i < session.Progress.FleetsToClear; i++)
                    session.Progress.RegisterClear(1, true);
                grid.Combat.MatchCleared += (_, empty, _) => { if (empty) grid.ResetColorClearStreak(); };
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) grid.Combat.ClearMagicChain(enemy.Id, 0);
                stage++;
            }
            else if (stage == 4 && gain.Outgoing && gain.TravelProgress > .3f)
            {
                Require(!player.Survival.TutorialMode && player.Survival.ExtraLives == 2 && gain.Count == 2 && player.Survival.ControlsLocked,
                    "Graduation bounces two characters into the life tally");
                ScreenCapture.CaptureScreenshot("TestResults/tutorial-graduation-spares.png");
                stage++;
            }
            else if (stage == 5 && gain.Entering && gain.EntranceProgress > .35f)
            {
                Require(!gain.PendingSlot(0) && !gain.PendingSlot(1) && player.Survival.ControlsLocked,
                    "Both spare characters settle before the active replacement enters");
                ScreenCapture.CaptureScreenshot("TestResults/tutorial-graduation-player.png");
                stage++;
            }
            else if (stage == 6 && !gain.Active && session.State == GameSession.RunState.Playing)
            {
                Require(!player.Survival.ControlsLocked && player.Survival.ExtraLives == 2 && session.Progress.Level == RunProgress.FirstRegularLevel,
                    "Level one begins with two spares and the new controllable character");
                Debug.Log("Tutorial life runtime checks passed: unlimited replacements, two graduating spares and the third player entrance.");
                SessionState.SetBool(Pending, false);
                SessionState.SetBool(Pending + ".TutorialOnly", false);
                EditorApplication.Exit(0);
            }
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new Exception("Life slime runtime check failed: " + message); }
    }
}
