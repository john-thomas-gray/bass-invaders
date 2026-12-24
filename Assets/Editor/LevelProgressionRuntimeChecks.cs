using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class LevelProgressionRuntimeChecks
    {
        private const string Pending = "CandyCruisers.LevelProgressionRuntimeChecks";
        private static int stage;
        private static double began, spawned;
        private static bool previousInvincibility;
        private static bool previousOverride;
        private static EnemyColor[] outgoingColors;
        private static double finished;
        private static bool sawBars, sawBackground;
        static LevelProgressionRuntimeChecks() => EditorApplication.update += Poll;

        public static void RunDesktop() => RunSized(1100, 740, "desktop");
        public static void RunPhone() => RunSized(440, 900, "phone");
        private static void RunSized(int width, int height, string name)
        {
            MetronomeCheckSettings.BeginRuntime(Pending);
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            foreach (var existing in Resources.FindObjectsOfTypeAll(type)) ((EditorWindow)existing).Close();
            var window = (EditorWindow)ScriptableObject.CreateInstance(type);
            window.ShowUtility(); window.position = new Rect(40, 40, width, height); window.Focus();
            SessionState.SetString(Pending + ".Size", name);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }

        public static void RunAdditionalChecks()
        {
            GameplayFramingChecks.Run();
            MusicLoudnessChecks.Run();
            CountingMetronomeChecks.Run();
        }

        private static void Poll()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying) return;
            try
            {
                Application.runInBackground = true;
                bool phone = SessionState.GetString(Pending + ".Size", "desktop") == "phone";
                Application.targetFrameRate = phone ? 30 : 60;
                GameSession.ForceMobileMenuForTests = phone;
                GameplayFraming.ForceIphoneNotchOffsetForTests = phone;
                if (began == 0) began = EditorApplication.timeSinceStartup;
                if (EditorApplication.timeSinceStartup - began > 60) throw new Exception("Level runtime check timed out at stage " + stage);
                var session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
                if (session == null || Time.timeSinceLevelLoad < .2f) return;
                if (session.IsPaused) session.Resume();
                var grid = session.GetComponent<EnemyGrid>();
                var music = session.GetComponent<GameplayMusicPlayer>();
                var background = GameObject.Find("Star Background").GetComponent<SpriteRenderer>();
                if (stage == 0)
                {
                    Check(session.State == GameSession.RunState.MainMenu, "Runtime starts at the menu");
                    Check(session.LevelCatalog != null && session.LevelCatalog.ForLevel(1) != null,
                        "The gameplay scene loads its JSON map before Play without Unity level assets");
                    previousInvincibility = DeveloperOptions.PlayerInvincible;
                    DeveloperOptions.PlayerInvincible = true;
                    previousOverride = SpawnOverride.Enabled; SpawnOverride.Enabled = false;
                    var catalog = LevelCatalog.Parse(LevelProgressionChecks.FixtureJson);
                    var first = catalog.levels[0];
                    first.backgroundImage = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/galaxy.jpeg");
                    catalog.levels[1].backgroundImage = Resources.Load<Sprite>("bg-level-2");
                    sawBars = sawBackground = false;
                    catalog.levels[1].fleets[0].initialFleet[0] = "0b*b*b";
                    catalog.levels[1].fleets[0].lineSpawns = new[] { "******" };
                    session.LevelCatalog = catalog; session.PresentationPreview = true; session.StartLevel = 1;
                    session.StartRun();
                    Check(session.Progress.ClearedFleets == 0 && session.Progress.FleetsToClear == 2 && session.Progress.EnemiesCleared == 0,
                        "Live run starts with zero completed fleets out of the two scripted entries");
                    Check(session.Hud.DisplayedColorClearBarColors.SequenceEqual(session.Fleet.PendingPlan.Colors) &&
                        session.Hud.DisplayedColorClearBarColors.Count == 3, "Opening bars show the reserved three colors before any enemy arrives");
                    stage = 1;
                }
                else if (stage == 1 && session.State == GameSession.RunState.Playing && !grid.Formation.FormationMoving)
                {
                    if (spawned == 0) spawned = EditorApplication.timeSinceStartup;
                    if (EditorApplication.timeSinceStartup - spawned < .9f) return;
                    Check(grid.Model.Count == 20 && grid.GetComponentsInChildren<GridEnemy>().Select(enemy => enemy.Color).Distinct().Count() == 3 &&
                        grid.Model.ColorCount(EnemyColor.Green) > 0 && grid.Model.ColorCount(EnemyColor.Purple) > 0,
                        "Live opening uses four lines, exactly three colors and both required colors");
                    CheckNarrowRows(grid, 4);
                    var planned = session.Fleet.ActivePlan.CopyCells();
                    for (int i = 0; i < planned.Length; i++)
                        Check(grid.Model.At(i % 6, i / 6)?.Color == planned[i], "Live sparse fleet preserves every scripted gap and color assignment");
                    Check(background.enabled && background.sprite == session.CurrentLevelDefinition.backgroundImage,
                        "Live level displays its assigned image");
                    Check(music.Source.clip == null || music.Source.clip.name == "AnotherJoe", "Live level restricts menu carryover and soundtrack selection");
                    outgoingColors = session.Fleet.PresentColors().ToArray();
                    Check(session.Hud.DisplayedColorClearBarColors.SequenceEqual(outgoingColors), "Live bars match the exact active palette");
                    Directory.CreateDirectory("TestResults");
                    ScreenCapture.CaptureScreenshot("TestResults/level-progression-" + SessionState.GetString(Pending + ".Size", "desktop") + ".png");
                    stage = 2;
                }
                else if (stage == 2)
                {
                    Check(grid.GetComponent<EnemyRowSpawner>().TryAdvanceAndLand(), "Live configured fleet adds a new top row");
                    var round = session.Fleet.ActivePlan;
                    var line = SpawnScript.Decode(round.LineSpawns[0], round.Bindings);
                    for (int column = 0; column < line.Length; column++)
                        Check(grid.Model.At(column, 0)?.Color == line[column], "Live incoming line shares the opening's numbered assignments");
                    CheckNarrowRows(grid, 5);
                    var partial = grid.GetComponentsInChildren<GridEnemy>().First();
                    grid.Combat.ClearMatchingChain(partial.Id, partial.Color);
                    Check(grid.Model.Count > 0 && session.Progress.Level == 1 && session.Progress.ClearedFleets == 0 &&
                        session.Progress.ActiveLevelProgressFraction == 0, "A live partial clear cannot complete a fleet");
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                        if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                    Check(session.Progress.Level == 1 && session.Progress.ClearedFleets == 1 && session.State == GameSession.RunState.Refilling &&
                        session.Progress.ActiveLevelProgressFraction == .5f && session.Fleet.PendingPlan.Rows == 2,
                        "The first live full clear stays in level one and reserves its second scripted fleet");
                    spawned = 0;
                    stage = 3;
                }
                else if (stage == 3 && session.State == GameSession.RunState.Refilling)
                {
                    Check(session.Fleet.Count == 0 && session.Fleet.PendingPlan.Colors.Count == 3 &&
                        session.Hud.DisplayedColorClearBarColors.SequenceEqual(outgoingColors),
                        "A same-level refill keeps its outgoing bars until the next scripted fleet arrives");
                }
                else if (stage == 3 && session.State == GameSession.RunState.Playing && !grid.Formation.FormationMoving)
                {
                    if (spawned == 0) spawned = EditorApplication.timeSinceStartup;
                    if (EditorApplication.timeSinceStartup - spawned < .9f) return;
                    Check(grid.Model.Count == 10 && session.Progress.Level == 1 && session.Progress.ActiveLevelProgressFraction == .5f &&
                        session.Fleet.ActivePlan.Rows == 2 && background.enabled,
                        "The second scripted fleet plays in the same level with half the progress bar filled");
                    ScreenCapture.CaptureScreenshot("TestResults/fleet-progress-half-" + SessionState.GetString(Pending + ".Size", "desktop") + ".png");
                    stage = 4;
                }
                else if (stage == 4)
                {
                    outgoingColors = session.Fleet.PresentColors().ToArray();
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                        if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                    Check(session.Progress.Level == 2 && session.Progress.ClearedFleets == 0 && session.Progress.FleetsToClear == 1 &&
                        session.State == GameSession.RunState.Refilling && session.Fleet.PendingPlan.Colors.SequenceEqual(new[] { EnemyColor.Blue }),
                        "Clearing the final scripted fleet advances exactly once and reserves the new level's first fleet");
                    stage = 5;
                }
                else if (stage == 5 && session.State == GameSession.RunState.Refilling)
                {
                    Check(session.Fleet.Count == 0 && session.Hud.DisplayedColorClearBarColors.SequenceEqual(outgoingColors),
                        "The level transition keeps its outgoing colors until arrival");
                    var framing = Camera.main.GetComponent<GameplayFraming>();
                    if (!session.Transition.Celebration.Finished)
                    {
                        Check(background.sprite == session.LevelCatalog.ForLevel(1).backgroundImage &&
                            framing.Background.LevelTransitionRemaining == 0, "Outgoing art stays still during bar removal");
                        sawBars = true;
                    }
                    else if (framing.Background.LevelTransitionRemaining > 0)
                    {
                        Check(sawBars && background.sprite == session.CurrentLevelDefinition.backgroundImage,
                            "Background scroll follows bar removal while the grid is empty");
                        sawBackground = true;
                    }
                }
                else if (stage == 5 && session.State == GameSession.RunState.Playing && !grid.Formation.FormationMoving)
                {
                    Check(grid.Model.Count == 15 && grid.Model.ColorCount(EnemyColor.Blue) == 15,
                        "Live refill resolves opening stars within the next level's Blue-only palette");
                    Check(sawBackground && Camera.main.GetComponent<GameplayFraming>().Background.LevelTransitionRemaining == 0 && background.enabled &&
                        (music.Source.clip == null || music.Source.clip.name == "Contact"),
                        "Enemies arrive after the scroll with the new soundtrack");
                    Check(session.Hud.DisplayedColorClearBarColors.SequenceEqual(new[] { EnemyColor.Blue }) &&
                        session.Fleet.ClearedColorCount == 0 && session.Fleet.ActivePlan.Columns == grid.GetComponent<EnemyRowSpawner>().CurrentRowWidth,
                        "Arrival changes slots, color counts, dimensions and reward flags together");
                    Check(grid.GetComponent<EnemyRowSpawner>().TryAdvanceAndLand() && grid.Model.Count == 21,
                        "A live incoming wildcard line adds six cells to the existing fleet");
                    for (int column = 0; column < 6; column++)
                        Check(grid.Model.At(column, 0)?.Color == EnemyColor.Blue, "Live incoming stars use only the captured opening palette");
                    finished = EditorApplication.timeSinceStartup; stage = 6;
                }
                else if (stage == 6 && EditorApplication.timeSinceStartup - finished > 1f)
                {
                    Check(grid.GetComponentsInChildren<GridEnemy>().All(enemy => enemy.Visuals.Body.transform.lossyScale.x > .01f),
                        "Opening and incoming wildcard enemies finish their arrival animation");
                    ScreenCapture.CaptureScreenshot("TestResults/fleet-bars-next-" + SessionState.GetString(Pending + ".Size", "desktop") + ".png");
                    finished = EditorApplication.timeSinceStartup; stage = 7;
                }
                else if (stage == 7 && EditorApplication.timeSinceStartup - finished > .25f)
                {
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                        if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                    session.LevelCatalog = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
                    session.StartLevel = RunProgress.SpecialLoopLevel;
                    typeof(GameSession).GetProperty("State").SetValue(session, GameSession.RunState.MainMenu);
                    session.Transition.Celebration.Reset();
                    session.StartRun();
                    stage = 8;
                }
                else if ((stage == 8 || stage == 9) && session.State == GameSession.RunState.Playing && !grid.Formation.FormationMoving)
                {
                    Check(session.Progress.IsSpecialLoopLevel && session.Progress.ClearedFleets == 0 &&
                        session.Progress.ActiveLevelProgressFraction == 0 &&
                        grid.Model.Count == grid.Fleet.ActivePlan.CellCount,
                        "Level S cycles special maps without progression: level=" + session.Progress.Level +
                        ", cleared=" + session.Progress.ClearedFleets + ", enemies=" + grid.Model.Count);
                    if (stage == 8)
                    {
                        foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                            if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                        Check(session.State == GameSession.RunState.Refilling && session.Progress.IsSpecialLoopLevel &&
                            session.Progress.ActiveLevelProgressFraction == 0, "A live level S clear refills without entering level one");
                        stage = 9;
                        return;
                    }
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                        if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                    session.LevelCatalog = LevelProgressionChecks.RegularFleetCatalog();
                    session.StartLevel = 5;
                    typeof(GameSession).GetProperty("State").SetValue(session, GameSession.RunState.MainMenu);
                    session.Transition.Celebration.Reset();
                    session.StartRun();
                    stage = 10;
                }
                else if (stage >= 10 && stage <= 16 && session.State == GameSession.RunState.Playing && !grid.Formation.FormationMoving)
                {
                    int rowLevel = stage < 12 ? 5 : stage == 12 ? 7 : stage == 13 ? 8 : stage == 14 ? 9 : stage == 15 ? 10 : 6;
                    int width = rowLevel <= 6 ? 5 : 6;
                    int rows = rowLevel == 5 || rowLevel == 7 ? 5 : 6;
                    Check(session.Progress.Level == rowLevel &&
                        session.Progress.ClearedFleets == (stage == 11 ? 1 : 0) && grid.Model.Count == rows * width &&
                        grid.Fleet.ActivePlan.Columns == width && grid.Fleet.ActivePlan.Rows == rows,
                        "Numbered levels open and refill their configured number of full shaped rows");
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                    {
                        var bounds = enemy.HitBounds;
                        var minimum = Camera.main.WorldToViewportPoint(bounds.min);
                        var maximum = Camera.main.WorldToViewportPoint(bounds.max);
                        Check(minimum.x >= 0 && minimum.y >= 0 && maximum.x <= 1 && maximum.y <= 1,
                            "Configured fleets fit the active desktop or phone camera");
                    }
                    int colorCount = rowLevel >= 9 ? 6 : 5;
                    Check(grid.Fleet.ActivePlan.Colors.Count == colorCount &&
                        grid.Model.AvailableColors().Count == colorCount && grid.Model.ColorCount(EnemyColor.Orange) == (rowLevel >= 9 ? 1 : 0),
                        "Live shaped fleets first add one Orange at level nine and keep it on later refills");
                    Check(grid.Fleet.ActivePlan.RowShapes.Count == (rowLevel <= 6 ? 7 : 10), "Live fleet retains all unique shapes and mirrors");
                    if (stage == 10 || stage == 12 || stage == 14)
                    {
                        if (stage != 10)
                        {
                            int target = session.Progress.FleetsToClear;
                            for (int i = 1; i < target; i++) session.Progress.RegisterClear(1, true);
                            Check(grid.GetComponent<EnemyRowSpawner>().TryAdvanceAndLand() &&
                                session.Progress.ClearedFleets == target - 1 && session.Progress.Level == rowLevel,
                                "An incoming edge row leaves fleet progress unchanged");
                        }
                        foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                            if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                        Check(session.State == GameSession.RunState.Refilling && session.Progress.Level == (rowLevel >= 7 ? rowLevel + 1 : rowLevel),
                            "The final required fleet clear advances the level");
                        stage++;
                        return;
                    }
                    if (stage == 11 || stage == 13)
                    {
                        foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                            if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                        session.StartLevel = stage == 11 ? 7 : 9;
                        typeof(GameSession).GetProperty("State").SetValue(session, GameSession.RunState.MainMenu);
                        session.Transition.Celebration.Reset(); session.StartRun(); stage = stage == 11 ? 12 : 14;
                        return;
                    }
                    if (stage == 15)
                    {
                        foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                            if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                        session.StartLevel = 6;
                        typeof(GameSession).GetProperty("State").SetValue(session, GameSession.RunState.MainMenu);
                        session.Transition.Celebration.Reset(); session.StartRun(); stage = 16;
                        return;
                    }
                    DeveloperOptions.PlayerInvincible = previousInvincibility;
                    SpawnOverride.Enabled = previousOverride;
                    SessionState.SetBool(Pending, false);
                    GameSession.ForceMobileMenuForTests = false;
                    GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                    MetronomeCheckSettings.EndRuntime(Pending);
                    Debug.Log("Level progression runtime checks passed: " + SessionState.GetString(Pending + ".Size", "desktop") +
                        ", JSON source, sparse opening, round-wide assignments, opening and incoming wildcards, required colors, partial clears, every scripted fleet, progress bar, level change, refill, bars, background, soundtrack selection and numbered shaped fleets.");
                    EditorApplication.Exit(0);
                }
            }
            catch (Exception error)
            {
                SessionState.SetBool(Pending, false);
                GameSession.ForceMobileMenuForTests = false;
                GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                DeveloperOptions.PlayerInvincible = previousInvincibility;
                SpawnOverride.Enabled = previousOverride;
                MetronomeCheckSettings.EndRuntime(Pending);
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }
        private static void CheckNarrowRows(EnemyGrid grid, int rows)
        {
            for (int row = 0; row < rows; row++)
            for (int column = 2; column < GridModel.Columns; column++)
                Check(grid.Model.At(column, row) == null || grid.Model.At(column - 1, row) == null || grid.Model.At(column - 2, row) == null ||
                    grid.Model.At(column, row).Color != grid.Model.At(column - 1, row).Color ||
                    grid.Model.At(column, row).Color != grid.Model.At(column - 2, row).Color,
                    "Live scripted opening and top rows never contain three matching neighbors");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Level progression runtime check failed: " + message); }
    }
}
