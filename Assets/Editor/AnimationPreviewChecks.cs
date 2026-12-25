using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class AnimationPreviewChecks
    {
        private const string Pending = "CandyCruisers.AnimationPreviewChecks";
        private static int index;
        private static bool preparing;
        private static int shieldScenarios;
        private static double started;
        private static string leaderboard;
        private static string runtimeError;
        private static bool triggerChecked;
        private static int transportPhase;
        private static double transportSince;
        private static float heldElapsed, unscaledStart;
        private static GameSession loopSession;
        private static PaletteCheckSettings tonguePalette;
        private static int tongueTurns;
        private static bool observing;
        private static int magicShots, deflections, clears, returns;
        private static Color? returnTint;
        private static bool sawGreenTempo, sawWaveGain, sawDisguiseHold, performanceCaptured;
        private static int greenPulses, greenEdgeBeat, greenEdgeEnemy;
        private static string fleetBefore;
        private static int introPreference;
        private static bool hadIntroPreference;
        private static readonly System.Collections.Generic.HashSet<MenuIntroAnimation.Entrance> menuEntrances = new();
        private static readonly AnimationPreviewStage.Animation[] AllAnimations =
            (AnimationPreviewStage.Animation[])Enum.GetValues(typeof(AnimationPreviewStage.Animation));
        private static readonly AnimationPreviewStage.Animation[] PerformanceAnimations = AllAnimations
            .Where(AnimationPreviewStage.IsPerformanceAnimation).ToArray();
        private static AnimationPreviewStage.Animation[] Animations => SessionState.GetBool(Pending + ".TongueOnly", false) ?
            new[] { AnimationPreviewStage.Animation.TongueLoop } : SessionState.GetBool(Pending + ".GreenOnly", false) ?
            new[] { AnimationPreviewStage.Animation.GreenTempo } : SessionState.GetBool(Pending + ".ShieldOnly", false) ?
            new[] { AnimationPreviewStage.Animation.ShieldSpawn } : SessionState.GetBool(Pending + ".PurpleOnly", false) ?
            new[] { AnimationPreviewStage.Animation.PurpleSummon } : SessionState.GetBool(Pending + ".PerformanceOnly", false) ?
            PerformanceAnimations : AllAnimations;

        static AnimationPreviewChecks()
        {
            EditorApplication.update += Poll;
            Application.logMessageReceived += (message, trace, type) =>
            {
                if (SessionState.GetBool(Pending, false) && (type == LogType.Exception || type == LogType.Error))
                    runtimeError = message;
            };
        }

        [MenuItem("Candy Cruisers/Run Animation Preview Checks")]
        public static void Run() => Begin(false);

        [MenuItem("Candy Cruisers/Run Performance Preview Checks")]
        public static void RunPerformance() => Begin(true);

        public static void RunPurpleSummon() => Begin(false, true);

        public static void RunShieldSpawn() => Begin(false, shieldOnly: true);

        public static void RunGreenTempo() => Begin(false, greenOnly: true);

        public static void RunTongueLoop() => Begin(false, tongueOnly: true);

        private static void Begin(bool performanceOnly, bool purpleOnly = false, bool shieldOnly = false,
            bool greenOnly = false, bool tongueOnly = false)
        {
            SessionState.SetBool(Pending + ".TongueOnly", tongueOnly);
            SessionState.SetBool(Pending + ".GreenOnly", greenOnly);
            SessionState.SetBool(Pending + ".ShieldOnly", shieldOnly);
            SessionState.SetBool(Pending + ".PurpleOnly", purpleOnly);
            SessionState.SetBool(Pending + ".PerformanceOnly", performanceOnly);
            AnimationPreviewWindow.CreateScene();
            Check(!EditorBuildSettings.scenes.Any(scene => scene.path == AnimationPreviewStage.ScenePath),
                "Preview scene stays out of player builds");
            EditorSceneManager.OpenScene(AnimationPreviewStage.ScenePath);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Poll()
        {
            if (!SessionState.GetBool(Pending, false) || !Application.isPlaying) return;
            try
            {
                Application.runInBackground = true;
                if (runtimeError != null) throw new Exception(runtimeError);
                if (started == 0) started = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - started > 900) throw new Exception("Preview checks timed out");
                var stage = AnimationPreviewStage.Instance;
                if (stage == null || !stage.Ready) return;
                if (index >= Animations.Length)
                {
                    if (SessionState.GetBool(Pending + ".TongueOnly", false))
                    {
                        SessionState.SetBool(Pending, false);
                        SessionState.SetBool(Pending + ".TongueOnly", false);
                        EditorApplication.isPaused = false;
                        EditorApplication.Exit(0);
                        return;
                    }
                    if (SessionState.GetBool(Pending + ".GreenOnly", false))
                    {
                        SessionState.SetBool(Pending, false);
                        SessionState.SetBool(Pending + ".GreenOnly", false);
                        Debug.Log("Eight-beat Green Tempo preview passed.");
                        EditorApplication.Exit(0);
                        return;
                    }
                    if (SessionState.GetBool(Pending + ".ShieldOnly", false))
                    {
                        SessionState.SetBool(Pending, false);
                        SessionState.SetBool(Pending + ".ShieldOnly", false);
                        Debug.Log("All six shield spawn preview scenarios passed.");
                        EditorApplication.Exit(0);
                        return;
                    }
                    if (SessionState.GetBool(Pending + ".PurpleOnly", false))
                    {
                        Check(LeaderboardSnapshot() == leaderboard, "Purple preview preserves leaderboard entries");
                        SessionState.SetBool(Pending, false);
                        SessionState.SetBool(Pending + ".PurpleOnly", false);
                        Debug.Log("Purple summon animation preview passed: all six colors through the three-beat portal channel.");
                        EditorApplication.Exit(0);
                        return;
                    }
                    if (SessionState.GetBool(Pending + ".PerformanceOnly", false))
                    { SessionState.SetBool(Pending, false); Debug.Log("All five performance previews and their combined sequence passed."); EditorApplication.Exit(0); }
                    else CheckTransport(stage);
                    return;
                }
                if (EditorApplication.isPaused && (!preparing || stage.Selected != AnimationPreviewStage.Animation.TongueLoop))
                    EditorApplication.isPaused = false;
                if (!preparing)
                {
                    if (index == 0)
                    {
                        leaderboard = LeaderboardSnapshot();
                        hadIntroPreference = PlayerPrefs.HasKey(MainMenu.MenuIntroSeenKey);
                        introPreference = PlayerPrefs.GetInt(MainMenu.MenuIntroSeenKey, 0);
                    }
                    stage.Selected = Animations[index];
                    // Idle's progress assertion needs an authored level with multiple fleets.
                    stage.Level = stage.Selected == AnimationPreviewStage.Animation.Idle ? 1 : 19;
                    stage.Speed = 2;
                    stage.Tempo = 120;
                    stage.CycleSeconds = 30;
                    stage.Loop = stage.Selected == AnimationPreviewStage.Animation.TongueLoop;
                    if (stage.Loop) tonguePalette = new PaletteCheckSettings();
                    stage.Sound = false;
                    stage.MenuEntrance = MenuIntroAnimation.Entrance.AllVariants;
                    stage.Replay();
                    preparing = true;
                    triggerChecked = false;
                    observing = false;
                    return;
                }
                if (stage.Selected == AnimationPreviewStage.Animation.TongueLoop)
                {
                    if (!CheckTongueLoop(stage)) return;
                    tonguePalette.Dispose();
                    tonguePalette = null;
                    EditorApplication.isPaused = false;
                }
                if (!observing)
                {
                    observing = true; shieldScenarios = 0; magicShots = deflections = clears = returns = 0; returnTint = null;
                    sawGreenTempo = sawWaveGain = sawDisguiseHold = performanceCaptured = false;
                    if (stage.Selected == AnimationPreviewStage.Animation.GreenTempo)
                    {
                        var grid = stage.Grid;
                        Check(grid.SpecialGreenCount == 3 && grid.RegularGreenCount == 1 && grid.ActiveGreenTempoCount == 2,
                            "Green preview starts with two active tempo specials, one idle special and one separate regular");
                        var movement = grid.GetComponent<EnemyGridMovement>();
                        greenPulses = greenEdgeBeat = greenEdgeEnemy = 0;
                        int lastGreen = 0;
                        movement.GreenPulsed += id =>
                        {
                            greenPulses++;
                            lastGreen = id;
                            if (greenPulses == 6)
                                Check(movement.Direction == -1 && id != greenEdgeEnemy &&
                                    grid.View(id).GetComponent<EnemyAbilities>().GreenTempoActive,
                                    "A different active special pulses first after the edge");
                        };
                        movement.SweepEnded += () =>
                        {
                            Check(greenEdgeBeat == 0 && grid.View(lastGreen).GetComponent<EnemyAbilities>().GreenTempoActive,
                                "An active tempo special reaches the edge once");
                            greenEdgeBeat = greenPulses;
                            greenEdgeEnemy = lastGreen;
                        };
                    }
                    menuEntrances.Clear();
                    if (stage.Selected == AnimationPreviewStage.Animation.LifeGain)
                    {
                        var previewClock = stage.Grid.GetComponent<GameplayMusicPlayer>();
                        previewClock.Source.Stop();
                        Check(previewClock.BeatClockRunning, "Preview beats do not depend on a hardware audio voice staying active");
                    }
                    stage.Player.Combat.ShotAccepted += () => { if (stage.Player.Tongue.IsMagic) magicShots++; };
                    stage.Player.Tongue.Deflected += () => deflections++;
                    stage.Grid.Combat.ColorCleared += _ => clears++;
                    stage.Player.Tongue.RetractionStarted += () =>
                    {
                        returnTint = !stage.Player.Tongue.IsDeflected && stage.Player.Combat.MagicCharges == 0 ?
                            stage.Player.Tongue.GetComponent<LineRenderer>().startColor : (Color?)null;
                    };
                    stage.Player.Combat.ShotCompleted += _ =>
                    {
                        if (returnTint.HasValue && stage.Player.Combat.Colors.ReadyColor.HasValue)
                        {
                            Check(Vector4.Distance(returnTint.Value, GamePalette.Get(stage.Player.Combat.Colors.ReadyColor.Value)) < .01f,
                                "Retracting tongue previews the actual next player color");
                            returns++;
                        }
                    };
                    if (stage.Selected == AnimationPreviewStage.Animation.EnemySpawn || stage.Selected == AnimationPreviewStage.Animation.EnemyDeath)
                    {
                        var enemies = stage.Grid.GetComponentsInChildren<GridEnemy>();
                        foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                        {
                            Check(enemies.Any(e => e.Color == color), "Fleet includes every enemy color");
                            if (color == EnemyColor.Orange) continue;
                            Check(enemies.Count(e => e.Color == color && e.IsSpecial) == 3 &&
                                enemies.Any(e => e.Color == color && !e.IsSpecial),
                                "Fleet includes basics and complete special trios: " + color);
                        }
                    }
                    if (stage.Selected == AnimationPreviewStage.Animation.StartGame)
                        Check(stage.Session.State == GameSession.RunState.MainMenu &&
                            stage.Session.Menu.TitleIntroElapsed >= MainMenu.MenuWordIntroDuration,
                            "Start Game starts from the fully arrived idle menu");
                }
                if (stage.IsPerformancePreview && stage.Selected != AnimationPreviewStage.Animation.PerformanceSuite && !performanceCaptured)
                {
                    float captureAt = stage.Selected == AnimationPreviewStage.Animation.PerformanceDeathPool ? 9 :
                        stage.Selected == AnimationPreviewStage.Animation.PerformanceMimicConnectivity ? 5 : 4;
                    if (stage.Elapsed >= captureAt)
                    {
                        performanceCaptured = true;
                        System.IO.Directory.CreateDirectory("TestResults/PerformancePreviews");
                        GameplayChecks.Capture(1280, 720, "PerformancePreviews/" + stage.Selected + "-desktop");
                        GameplayChecks.Capture(390, 844, "PerformancePreviews/" + stage.Selected + "-phone");
                    }
                }
                if (stage.Selected == AnimationPreviewStage.Animation.ShieldSpawn)
                    CheckShieldScenario(stage);
                if (stage.Elapsed < .8f) return;
                if (stage.Selected == AnimationPreviewStage.Animation.MenuArrival &&
                    stage.Session.Menu.TitleIntroElapsed >= MenuIntroAnimation.CharacterStart &&
                    stage.Session.Menu.TitleIntroElapsed < MenuIntroAnimation.Duration)
                    menuEntrances.Add(stage.Session.Menu.Entrance);
                if (stage.Selected == AnimationPreviewStage.Animation.GreenTempo)
                    foreach (var enemy in stage.Grid.GetComponentsInChildren<GridEnemy>())
                    {
                        sawGreenTempo |= enemy.GetComponent<EnemyAbilities>()?.GreenTempoActive == true &&
                            enemy.GetComponentsInChildren<MeshRenderer>().Any(renderer => renderer.enabled &&
                                Vector3.Dot(renderer.transform.parent.right, Vector3.up) > .99f);
                    }
                sawWaveGain |= stage.Player.Survival.LifeIcons.Gain.Active && stage.Session.Transition.Celebration.Active;
                if (stage.Selected == AnimationPreviewStage.Animation.YellowImitation)
                    sawDisguiseHold |= stage.Grid.GetComponentsInChildren<EnemyAbilities>().Any(ability =>
                        ability.IsDisguised && !ability.IsTransforming && Vector4.Distance(
                            ability.GetComponent<GridEnemy>().Visuals.Body.color, GamePalette.Get(EnemyColor.Yellow)) > .1f);
                Check(stage.Session.PresentationPreview && stage.Session.BlocksGameplayInput, "Preview does not accept gameplay input");
                var music = stage.Grid.GetComponent<GameplayMusicPlayer>();
                Check(music.PreviewTime.HasValue && Mathf.Abs(music.BeatPosition - stage.Elapsed * 2) < .001f &&
                    music.Source.clip.name == "Animation Preview Clock" && music.BeatClockRunning && music.Source.volume == 0,
                    $"Preview clock follows scaled time without playing a real track: {stage.Selected}, elapsed={stage.Elapsed}, beat={music.BeatPosition}, playing={music.Source.isPlaying}, clip={music.Source.clip?.name}, volume={music.Source.volume}");
                if (!triggerChecked && stage.Selected == AnimationPreviewStage.Animation.LifeLoss)
                    Check(stage.Player.Survival.ExtraLives == PlayerSurvival.StartingExtraLives - 1 && stage.Player.Survival.LifeIcons.Active,
                        "Life loss begins without playing through a run");
                if (!triggerChecked && stage.Selected == AnimationPreviewStage.Animation.ComboBreak)
                    Check(stage.Session.Hud.ComboBreak.Active, "Combo break uses the live animation");
                if (stage.Selected == AnimationPreviewStage.Animation.GameOver)
                {
                    if (stage.Elapsed < .6f + stage.Session.GameOver.BlackoutSeconds +
                        PlayerMeltDeath.Duration + GameOverPresentation.TitleFadeSeconds) return;
                    Check(stage.Session.GameOver.TitleReady && stage.Session.LastLeaderboardRank == 0,
                        "Full death sequence completes without recording a score");
                    Check(LeaderboardSnapshot() == leaderboard, "Preview leaves leaderboard entries unchanged");
                }
                if (stage.Selected == AnimationPreviewStage.Animation.ColorClear)
                    Check(stage.Grid.IsColorCleared(stage.Color), "Color-clear preview actually clears its enemy group");
                if (!triggerChecked && stage.Selected == AnimationPreviewStage.Animation.YellowImitation)
                    Check(stage.Grid.GetComponentsInChildren<EnemyAbilities>().Any(ability => ability.IsTransforming),
                        "Yellow preview starts a live transformation");
                if (!triggerChecked && stage.Selected == AnimationPreviewStage.Animation.RedShot)
                    Check(UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Any(missile => missile.Aimed),
                        "Red preview launches an aimed missile");
                triggerChecked = true;
                if (stage.Elapsed < stage.ScenarioSeconds - .1f) return;
                if (stage.Selected == AnimationPreviewStage.Animation.Tongue)
                    Check(stage.ShotsFired == 5 && returns == 5 && magicShots == 0,
                        "All five ordinary shot contexts finish through the real next-color path");
                if (stage.Selected == AnimationPreviewStage.Animation.MagicTongue)
                    Check(stage.ShotsFired == 5 && magicShots == 5 && clears >= 5 && stage.Player.Combat.MagicCharges == 0,
                        "Magic shots clear singles and multiple groups, then the final miss depowers magic");
                if (stage.Selected == AnimationPreviewStage.Animation.ShieldDeflection)
                    Check(stage.ShotsFired == 5 && deflections == 5, "All five shot contexts hit the live shield");
                if (stage.Selected == AnimationPreviewStage.Animation.ShieldSpawn)
                    Check(shieldScenarios == 6, "All six shield scenarios reached the expected protection and topology");
                if (stage.Selected == AnimationPreviewStage.Animation.PurpleSummon)
                    Check(stage.SummonsShown == 6, "Purple summons all six colors through the real spawner; observed " + stage.SummonsShown);
                if (stage.Selected == AnimationPreviewStage.Animation.GreenTempo)
                    Check(sawGreenTempo && greenPulses == 8 && greenEdgeBeat == 5,
                        "Green preview shows eight pulses, a persistent tempo arrow and a reversal on beat five");
                if (stage.Selected == AnimationPreviewStage.Animation.YellowImitation)
                    Check(stage.ImitationsShown == 18 && sawDisguiseHold,
                        "Regular and special Yellows repeat across all eligible target variants and retain their finished disguises");
                if (stage.Selected == AnimationPreviewStage.Animation.MissileGaze)
                    Check(stage.MissileHits == 4, "Four angled missiles actually collide with the player");
                if (stage.Selected == AnimationPreviewStage.Animation.MenuArrival)
                    Check(stage.Session.State == GameSession.RunState.MainMenu && !stage.Session.Menu.Arriving &&
                        menuEntrances.Count == 3 && !stage.Session.Menu.FirstLaunchIntro,
                        "Menu Arrival visibly plays all three entrances in one preview and never starts gameplay");
                if (stage.Selected == AnimationPreviewStage.Animation.StartGame)
                    Check(stage.Session.State == GameSession.RunState.Playing && stage.Grid.Model.Count > 0,
                        "Start Game reaches a real playing fleet");
                if (stage.Selected == AnimationPreviewStage.Animation.Idle)
                    Check(stage.Session.Progress.LevelCatalog != null &&
                        stage.Session.Progress.ActiveLevelProgressFraction > 0 && stage.Session.Progress.ActiveLevelProgressFraction < 1 &&
                        Enum.GetValues(typeof(EnemyColor)).Cast<EnemyColor>().Count(stage.Grid.HasColorClearBar) >= 2 &&
                        !stage.Player.Combat.CelebrationColor.HasValue, "Idle includes completed-fleet progress, powered bars and unmasked beat colors");
                if (stage.Selected == AnimationPreviewStage.Animation.WaveTransition || stage.Selected == AnimationPreviewStage.Animation.LifeGain)
                {
                    Check(stage.Session.State == GameSession.RunState.Playing && stage.Grid.Model.Count > 0,
                        "Wave preview completes its bars and spawns the next fleet");
                    Check(stage.Player.Survival.ExtraLives == PlayerSurvival.MaxExtraLives && !stage.Player.Survival.LifeIcons.Gain.Active,
                        "Wave reward travels to the tally as part of the actual clear sequence");
                    Check(sawWaveGain == (stage.Selected == AnimationPreviewStage.Animation.LifeGain),
                        "Only the life-gain preview includes the bounce mini-game reward");
                }
                if (stage.IsPerformancePreview) CheckPerformance(stage);
                Debug.Log("Animation preview passed: " + stage.Selected);
                index++; preparing = false;
                if (index < Animations.Length) return;
                Check(UnityEngine.Object.FindObjectsByType<GameSession>(FindObjectsSortMode.None).Length == 1 &&
                    UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Length == 1,
                    "Replaying scenarios does not accumulate rigs or cameras");
            }
            catch (Exception error)
            {
                tonguePalette?.Dispose();
                tonguePalette = null;
                SessionState.SetBool(Pending, false);
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static bool CheckTongueLoop(AnimationPreviewStage stage)
        {
            var tongue = stage.Player.Tongue;
            if (!observing)
            {
                observing = true;
                loopSession = stage.Session;
                tongueTurns = 0;
                tongue.RetractionStarted += () =>
                {
                    tongueTurns++;
                    Check(Mathf.Abs(tongue.Length - GamePalette.TongueMaxLength) < .001f,
                        "Solo tongue reaches its live length before returning");
                };
            }
            Check(stage.Session == loopSession && stage.Grid.Model.Count == 0 && !stage.Grid.enabled &&
                stage.Player.Survival.ControlsLocked && stage.Player.Combat.Colors.ReadyColor == stage.Color,
                "Solo player stays still and repeats without a fleet or a scene reload");
            Check(stage.ShotsFired <= 2 && stage.Elapsed < 10, "Tongue loop respects Loop being turned off");
            if (!triggerChecked && tongue.Length > 3)
            {
                CheckTongueRender(stage, 1280, 720);
                CheckTongueRender(stage, 390, 844);
                triggerChecked = true;
            }
            if (stage.ShotsFired == 1 && tongueTurns == 1 && !tongue.Active &&
                GamePalette.TongueMaxLength == GamePaletteSettings.DefaultTongueMaxLength)
            {
                using var data = new SerializedObject(GamePalette.EditorSettings);
                data.FindProperty("tongueMaxLength").floatValue = 5;
                data.ApplyModifiedPropertiesWithoutUndo();
                stage.RefreshPlayerShot();
            }
            if (stage.ShotsFired == 2) stage.Loop = false;
            if (!EditorApplication.isPaused) return false;
            Check(triggerChecked && tongueTurns == 2 && !tongue.Active && !tongue.TipBulb.enabled &&
                GamePalette.TongueMaxLength == 5 && stage.PlaybackElapsed >= stage.PlaybackSeconds,
                "Two complete launch and return cycles follow Inspector edits and end at rest");
            return true;
        }

        private static void CheckTongueRender(AnimationPreviewStage stage, int width, int height)
        {
            var camera = Camera.main;
            var previous = RenderTexture.active;
            var original = camera.targetTexture;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.aspect = (float)width / height;
                stage.RefreshPlayerShot();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                foreach (var sprite in new[] { stage.Player.GetComponent<CharacterVisuals>().Body, stage.Player.Tongue.TipBulb })
                {
                    var min = camera.WorldToViewportPoint(sprite.bounds.min);
                    var max = camera.WorldToViewportPoint(sprite.bounds.max);
                    var center = (min + max) * .5f;
                    Check(min.x > 0 && min.y > 0 && max.x < 1 && max.y < 1 &&
                        pixels.GetPixelBilinear(center.x, center.y).maxColorComponent > .3f,
                        $"Player and tongue are visible at {width} by {height}");
                }
            }
            finally
            {
                camera.targetTexture = original;
                camera.ResetAspect();
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                stage.RefreshPlayerShot();
            }
        }

        private static void CheckShieldScenario(AnimationPreviewStage stage)
        {
            if (stage.ShieldSpawnScenario != shieldScenarios ||
                stage.Elapsed < stage.ScenarioSeconds * (shieldScenarios + .87f) / 6) return;
            var grid = stage.Grid;
            int x = shieldScenarios == 2 ? 1 : 2;
            int y = shieldScenarios == 2 ? 2 : 4;
            var cell = grid.Model.At(x, y);
            if (cell == null || !grid.GroupShield.Protects(cell.Id)) return;

            bool mimic = shieldScenarios == 0 || shieldScenarios == 1 || shieldScenarios == 5;
            var enemy = grid.View(cell.Id);
            Check(enemy.IsSpecial && enemy.Color == (mimic ? EnemyColor.Yellow : EnemyColor.Blue),
                "The preview shields the expected special enemy for " + stage.ShieldSpawnTitle);
            Check(grid.GroupShield.ContourCount == 1, "The finished shield has one connected perimeter");
            if (mimic)
            {
                var host = grid.View(grid.Model.At(3, 4).Id);
                Check(enemy.GetComponent<EnemyAbilities>().YellowBlueShield && host.IsSpecial == (shieldScenarios != 0),
                    "Special Yellow copies the intended regular or special Blue");
                if (shieldScenarios == 5)
                    Check(grid.Model.HostGroup(enemy.Id).Count == 6, "One Yellow junction links both Blue groups");
            }
            else if (shieldScenarios == 4)
                Check(grid.Model.ColorGroup(enemy.Id).Count == 7, "The summoned Blue joins both Blue groups");
            else
                Check(grid.Model.ColorGroup(enemy.Id).Count == 4, "One Blue joined the special group");
            shieldScenarios++;
        }

        private static void CheckPerformance(AnimationPreviewStage stage)
        {
            int expected = stage.Selected == AnimationPreviewStage.Animation.PerformanceSuite ? 31 :
                1 << ((int)stage.Selected - (int)AnimationPreviewStage.Animation.PerformanceShieldMesh);
            Check(stage.PerformanceCompletedMask == expected && stage.PerformanceFrameCount > 0,
                "Every scheduled performance phase finishes with live frame samples");
            if ((expected & 1) != 0)
                Check(stage.PerformanceShieldDeflections == 4 && stage.PerformanceShieldChanges >= 3,
                    "Shield scenario performs four real deflections and three geometry changes");
            if ((expected & 2) != 0)
                Check(stage.PerformanceSoundCues >= 240 && stage.PerformanceClipGrowth == 0,
                    "Sound scenario plays all keys and built-in note variants without generating clips");
            if ((expected & 4) != 0)
            {
                var pool = stage.Grid.GetComponent<EnemyDeathBurstPool>();
                Check(stage.PerformancePoolClears == 3 && stage.PerformanceBurstGrowth == 0 && pool.AvailableCount == pool.AllocationCount,
                    "Death scenario returns ordinary and repeated large-clear bursts without pool growth");
            }
            if ((expected & 8) != 0)
                Check(stage.PerformanceDetachedMimics == 15 && stage.PerformanceConvertedMimics == 10 && stage.ImitationsShown == 40,
                    $"Mimic scenario copies, disconnects, reconnects and converts real actors: detached={stage.PerformanceDetachedMimics}, converted={stage.PerformanceConvertedMimics}, copies={stage.ImitationsShown}");
            if ((expected & 16) != 0)
                Check(stage.PerformanceReachabilityEvents == 6 && stage.Player.Combat.Colors.ReadyColor == EnemyColor.Red,
                    "Reachability scenario moves actors, opens lanes, promotes shields and restores the exposed color");
            foreach (AnimationPreviewStage.PerformanceIssue issue in Enum.GetValues(typeof(AnimationPreviewStage.PerformanceIssue)))
                if (issue != AnimationPreviewStage.PerformanceIssue.None && (expected & 1 << ((int)issue - 1)) != 0)
                    Check(stage.PerformancePeak(issue) > 0, "Each issue records real unscaled frame time");
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Animation preview check failed: " + message); }

        private static string LeaderboardSnapshot() => string.Join(";", LocalLeaderboard.Entries()
            .Select(entry => entry.Score + ":" + entry.Level + ":" + entry.Date));

        private static void CheckTransport(AnimationPreviewStage stage)
        {
            double now = EditorApplication.timeSinceStartup;
            if (transportPhase == 0)
            {
                stage.Selected = AnimationPreviewStage.Animation.Idle;
                stage.Speed = 1; stage.Replay(); transportPhase = 1;
            }
            else if (transportPhase == 1 && stage.Elapsed > .5f)
            {
                EditorApplication.isPaused = true;
                heldElapsed = stage.Elapsed; transportSince = now; transportPhase = 2;
            }
            else if (transportPhase == 2 && now - transportSince > .2)
            {
                Check(stage.Elapsed == heldElapsed, "Pause freezes the animation and beat clock");
                EditorApplication.Step(); transportPhase = 3;
            }
            else if (transportPhase == 3 && stage.Elapsed > heldElapsed)
            {
                Check(EditorApplication.isPaused && stage.Elapsed - heldElapsed < .2f, "Step advances one frame while paused");
                stage.Speed = .25f; EditorApplication.isPaused = false; transportSince = now; transportPhase = 4;
            }
            else if (transportPhase == 4 && now - transportSince > .2)
            {
                heldElapsed = stage.Elapsed; unscaledStart = Time.unscaledTime;
                transportSince = now; transportPhase = 5;
            }
            else if (transportPhase == 5 && now - transportSince > .5)
            {
                Check(Mathf.Abs((stage.Elapsed - heldElapsed) / (Time.unscaledTime - unscaledStart) - .25f) < .025f,
                    "Quarter-speed playback keeps the animation clock synchronized");
                stage.Speed = 2; stage.CycleSeconds = 2; stage.Loop = true;
                loopSession = stage.Session; transportPhase = 6;
            }
            else if (transportPhase == 6 && stage.Session != loopSession && stage.Elapsed > .2f)
            {
                Check(UnityEngine.Object.FindObjectsByType<GameSession>(FindObjectsSortMode.None).Length == 1,
                    "Looping resets the world instead of accumulating actors");
                stage.Selected = AnimationPreviewStage.Animation.EnemySpawn; stage.Loop = false;
                stage.Replay(); transportPhase = 7;
            }
            else if (transportPhase == 7 && stage.Elapsed > .8f)
            {
                fleetBefore = stage.FleetSignature;
                stage.Replay(); transportPhase = 8;
            }
            else if (transportPhase == 8 && stage.Elapsed > .8f)
            {
                Check(stage.FleetSignature != fleetBefore, "Fleet replays vary configurations while preserving every variant");
                Check(PlayerPrefs.HasKey(MainMenu.MenuIntroSeenKey) == hadIntroPreference &&
                    PlayerPrefs.GetInt(MainMenu.MenuIntroSeenKey, 0) == introPreference,
                    "No preview consumes or changes first-launch intro history");
                SessionState.SetBool(Pending, false);
                Debug.Log("All " + Animations.Length + " animation previews and transport checks passed: complete scenarios, pause, step, slow motion, looping, isolated clocks and protected scores.");
                EditorApplication.Exit(0);
            }
        }
    }
}
