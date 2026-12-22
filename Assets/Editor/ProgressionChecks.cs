using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class ProgressionChecks
    {
        public static void Run()
        {
            var totals = new RunProgress();
            foreach (int start in new[] { 0, 1, 8, 9 })
            {
                totals.Reset(start);
                Check(totals.EnemiesCleared == 0 && totals.TotalFleetsCleared == 0, "Run counters start at zero even when progression starts above level one");
                totals.RegisterClear(4, false);
                totals.RegisterClear(3, true, 15, false);
                totals.RegisterClear(2, true);
                totals.RegisterClear(0, true);
                Check(totals.EnemiesCleared == 9 && totals.TotalFleetsCleared == 2, "Run counters include ordinary and Orange clears exactly once and survive level advances");
            }
            totals.Reset();
            Check(totals.EnemiesCleared == 0 && totals.TotalFleetsCleared == 0, "Restart resets both run counters");
            var progress = new RunProgress();
            Check(progress.Level == 1 && progress.Score == 0, "Fresh run");
            Check(progress.RegisterClear(19, false) == 190 && progress.Level == 1 && progress.EarnedLevel == 1,
                "Nineteen defeats remain below the level-two threshold");
            progress.RegisterClear(1, false);
            Check(progress.Level == 1 && progress.EarnedLevel == 2 && progress.LevelUpPending &&
                progress.ActiveLevelProgressFraction == 1 && progress.BankedLevelProgressFraction == 0,
                "First threshold fills the bar but waits for fleet clear");
            progress.RegisterClear(100, false);
            Check(progress.Level == 1 && progress.EarnedLevel == 4 && progress.Defeated == 120,
                "Multiple thresholds can bank during one wave without changing the active level");
            Check(progress.RegisterClear(1, true) == 1210 && progress.Level == 4 && progress.NextThreshold == 200,
                "Fleet clear jumps to the furthest earned level");
            progress.RegisterClear(179, false);
            Check(progress.Level == 4 && progress.EarnedLevel == 6 && progress.BatchRows == 5 &&
                progress.RowWidth == RunProgress.StandardRowWidth, "Purple level banks without changing current-row tuning");
            progress.RegisterClear(1, true);
            Check(progress.Level == 6 && progress.BatchRows == 6 && progress.RowWidth == RunProgress.StandardRowWidth,
                "Fleet clear commits the banked Purple level");
            var wideProgress = new RunProgress();
            while (wideProgress.Level < RunProgress.WideRowsStartLevel)
                wideProgress.RegisterClear(wideProgress.NextThreshold - wideProgress.Defeated, true);
            Check(wideProgress.Level == 7 && wideProgress.BatchRows == 5 && wideProgress.RowWidth == RunProgress.WideRowWidth &&
                wideProgress.BatchEnemies == 30, "Level seven expands refill rows to six wide");
            long before = wideProgress.Score;
            Check(wideProgress.RegisterClear(0, true) == 0 && wideProgress.Score == before, "No duplicate empty-clear bonus");
            var bonusProgress = new RunProgress();
            while (bonusProgress.Level < 6)
                bonusProgress.RegisterClear(bonusProgress.NextThreshold - bonusProgress.Defeated, true);
            Check(bonusProgress.RegisterClear(2, true) == 3640, "Per-enemy scaling and fleet bonus");
            var late = new RunProgress();
            late.Reset(5);
            late.BeginShot();
            late.RegisterShotColor(EnemyColor.Red);
            Check(late.RegisterClear(100, true, 100) == 4400 && late.Level == 6 &&
                late.LevelEntryScore == 4400 && late.Score == 4400 && late.ComboMultiplier == 2,
                "Regular level one awards base points and preserves the score and combo");
            late.FinishShot(true);
            late.BeginShot();
            Check(late.RegisterClear(1, false) == 40 && late.Score == 4440 && late.LevelEntryScore == 4400,
                "Regular level two doubles base points with the existing combo");
            late.Reset(99);
            Check(late.Score == 0 && late.RegisterClear(1, true, 5, false) == 119950,
                "Direct starts begin at zero and scale weighted hits and fleet bonuses");
            var weighted = new RunProgress();
            Check(weighted.RegisterClear(5, false, 11) == 110 && weighted.Defeated == 5,
                "Branch digits 1,2,2,3,3 multiply score without multiplying defeats");
            weighted.RegisterClear(13, false);
            Check(weighted.RegisterClear(2, true, 3) == 1230 && weighted.Level == 2 && weighted.Defeated == 20,
                "Weighted clear uses pre-clear level and leaves fleet bonus unmultiplied");
            var fullBars = new RunProgress();
            fullBars.Reset(RunProgress.FirstRegularLevel);
            fullBars.BeginShot();
            fullBars.RegisterShotColor(EnemyColor.Red);
            Check(fullBars.RegisterClear(1, false, 3, allBarsFilled: true) == 60,
                "Only completing a fleet can earn its doubled bonus");
            Check(fullBars.RegisterClear(2, true, 3, allBarsFilled: true) == 4860 &&
                fullBars.Score == 4920 && fullBars.EnemiesCleared == 3 && fullBars.TotalFleetsCleared == 1,
                "Full bars double the outgoing fleet bonus while preserving weighted enemy and combo points");
            var progressBar = new Rect(10, 20, 100, 9);
            Check(Mathf.Abs(GameSession.LevelProgressBaseHeight - 9f * 1.5f) < .001f,
                "Level progress bar is 50 percent taller than the old nine-pixel bar");
            foreach (var screen in new[] { new Vector3(960, 540, 0), new Vector3(1179, 2556, 1) })
            {
                float scale = GameSession.GuiScaleFor(screen.z > 0, screen.x, screen.y);
                float oldPixels = 9f * scale;
                float newPixels = GameSession.LevelProgressBaseHeight * scale;
                Check(Mathf.Abs(newPixels / oldPixels - 1.5f) < .001f,
                    "Level progress bar keeps the 50 percent height increase on desktop and iPhone-sized canvases");
            }
            Check(Mathf.Abs(GameSession.LevelProgressFillRect(progressBar, 2).width - progressBar.width) < .001f &&
                Mathf.Abs(GameSession.LevelProgressBankedRect(progressBar, .35f).width - 35) < .001f,
                "Level progress bar clamps the filled current bar and tracks banked next-bar progress");
            Check(GameSession.LevelProgressGlowRect(progressBar, 1).height > GameSession.LevelProgressGlowRect(progressBar, 0).height &&
                GameSession.LevelProgressGlowRect(progressBar, 1).width == progressBar.width,
                "Pending level progress glow swells only vertically on the beat");
            var swollen = GameSession.LevelProgressSolidRect(progressBar, true, 1);
            Check(swollen.width == progressBar.width && swollen.height == progressBar.height + 6 &&
                swollen.center == progressBar.center, "The pending solid fill expands vertically around its center on the beat");
            Check(GameSession.LevelProgressSolidRect(progressBar, true, 0) == progressBar &&
                GameSession.LevelProgressSolidRect(progressBar, false, 0) == progressBar,
                "Normal and pending progress return to resting size between beats");
            var normalPulse = GameSession.LevelProgressSolidRect(progressBar, false, 1);
            Check(normalPulse.width == progressBar.width && normalPulse.height > progressBar.height &&
                normalPulse.height < swollen.height && normalPulse.center == progressBar.center,
                "Normal progress also pulses on the beat, with a stronger pulse while a level is pending");
            foreach (float fraction in new[] { 0f, .25f, .75f, 1f })
                Check(Mathf.Abs(GameSession.LevelProgressFillRect(normalPulse, fraction).width / normalPulse.width - fraction) < .0001f,
                    "Pulsing changes presentation without changing the displayed completion fraction");
            var bankedRect = GameSession.LevelProgressBankedRect(swollen, .35f);
            Check(swollen.Contains(bankedRect.min) && swollen.Contains(bankedRect.max - Vector2.one * .001f),
                "Banked progress stays inside the expanded solid fill");
            for (int level = 1; level <= 7; level++)
            foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                Check(RunProgress.IsUnlocked(color, level) == (level >=
                    (color == EnemyColor.Green ? 2 : color == EnemyColor.Yellow ? 4 : color == EnemyColor.Purple ? 6 : color == EnemyColor.Orange ? 9 : 1)), "Exact unlock schedule");

            var random = UnityEngine.Random.state;
            UnityEngine.Random.InitState(8301);
            var root = new GameObject("Progression fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                var movement = root.GetComponent<EnemyGridMovement>();
                movement.UseLegacyMovement = true;
                var spawner = root.GetComponent<EnemyRowSpawner>();
                spawner.Configure(Prefab(EnemyColor.Blue), Prefab(EnemyColor.Red));
                spawner.ConfigureNewTypes(Prefab(EnemyColor.Green), Prefab(EnemyColor.Purple), Prefab(EnemyColor.Yellow), Prefab(EnemyColor.Orange));
                grid.ConfigureAbilities(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Missile.prefab"),
                    AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ShieldArc.png"));
                var session = root.AddComponent<GameSession>();
                var scenePlayer = GameObject.Find("Player");
                session.Configure(scenePlayer != null ? scenePlayer.GetComponent<PlayerMovement>() : null);
                for (int level = 1; level <= 6; level++)
                {
                    if (level > 1) session.Progress.RegisterClear(session.Progress.NextThreshold - session.Progress.Defeated, true);
                    Check(spawner.SpawnBatchAndLand(10), "Spawn unlocked fleet");
                    foreach (var enemy in root.GetComponentsInChildren<GridEnemy>())
                        Check(RunProgress.IsUnlocked(enemy.Color, level), "No premature row unlock");
                    Check(grid.Model.ColorCount(level >= 6 ? EnemyColor.Purple : level >= 4 ? EnemyColor.Yellow : level >= 2 ? EnemyColor.Green : EnemyColor.Red) > 0,
                        "Newly unlocked type enters random pool");
                    Empty(grid);
                }

                var green = Add(grid, EnemyColor.Green, 2, 0);
                var green2 = Add(grid, EnemyColor.Green, 3, 0);
                var ability = green.GetComponent<EnemyAbilities>();
                ability.Tick(100);
                green2.GetComponent<EnemyAbilities>().Tick(100);
                Check(!ability.IsCasting && !ability.Warning && root.transform.position == Vector3.zero,
                    "Regular Greens have no dash ability even with legacy fleet travel enabled");
                Empty(grid); movement.ResetSweep();

                var yellow = Add(grid, EnemyColor.Yellow, 2, 0);
                var blue = Add(grid, EnemyColor.Blue, 3, 0);
                yellow.GetComponent<EnemyAbilities>().Tick(41);
                Check(yellow.Color == EnemyColor.Yellow && yellow.GetComponent<EnemyAbilities>().IsTransforming,
                    "Yellow remains matchable during transformation");
                yellow.GetComponent<EnemyAbilities>().Tick(EnemyAbilities.DefaultImitationSeconds);
                Check(yellow.Color == EnemyColor.Yellow && grid.Model.ColorCount(EnemyColor.Yellow) == 1 &&
                    grid.Model.ColorCount(EnemyColor.Blue) == 1, "Ordinary Yellow keeps Yellow identity while copying its host");
                var copiedBlue = yellow.GetComponent<EnemyAbilities>();
                Check(!copiedBlue.ShieldActive && copiedBlue.CooldownRemaining > 0, "Imitation becomes an ordinary Blue with an initial cooldown");
                copiedBlue.Tick(copiedBlue.CooldownRemaining + EnemyAbilities.DefaultShieldTraceSeconds);
                Check(copiedBlue.ShieldActive, "Copied Blue powers up after its cooldown");
                int yellowId = yellow.Id;
                grid.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                Check(grid.View(yellowId) == yellow && !grid.Model.IsAttached(yellowId), "Host death detaches its surviving Yellow");
                Empty(grid);
                yellow = Add(grid, EnemyColor.Yellow, 2, 0);
                Add(grid, EnemyColor.Yellow, 3, 0);
                yellow.GetComponent<EnemyAbilities>().Tick(41);
                Check(yellow.Color == EnemyColor.Yellow, "Yellow cannot imitate Yellow");
                Empty(grid);

                // Keep the distant caster and target within the wave's five-column limit.
                var purple = Add(grid, EnemyColor.Purple, 1, 0);
                Add(grid, EnemyColor.Red, GridModel.Columns - 1, 4);
                var candidates = spawner.SummonCandidates(grid.Model);
                Check(candidates.ContainsKey(5 * GridModel.Columns - 1) && candidates[5 * GridModel.Columns - 1].Any(c => c == new Vector2Int(GridModel.Columns - 2, 4)),
                    "Purple can fill gaps far from caller");
                Check(candidates.Values.SelectMany(c => c).All(c => c.y <= 4), "Ordinary Purple cannot extend deepest row");
                int count = grid.Model.Count;
                purple.GetComponent<EnemyAbilities>().Tick(51);
                purple.GetComponent<EnemyAbilities>().Tick(3 * AbilityBeatClock.DefaultBeatSeconds);
                Check(grid.Model.Count == count + 1, "Purple summons one ordinary enemy");
                foreach (var enemy in root.GetComponentsInChildren<GridEnemy>())
                    Check(grid.Model.At(enemy.Column, enemy.Row).Id == enemy.Id, "Summon preserves model/view agreement");
                Empty(grid);
                Check(spawner.SpawnBatchAndLand(GridModel.Rows), "Fill capacity");
                for (int row = 0; row < GridModel.Rows; row++)
                    Add(grid, EnemyColor.Blue, GridModel.Columns - 1, row);
                purple = root.GetComponentsInChildren<GridEnemy>()[0];
                Check(spawner.TrySummon(purple) == null && grid.Model.Count == GridModel.Columns * GridModel.Rows, "Full fleet cannot be overwritten");
                Empty(grid);
                UnityEngine.Object.DestroyImmediate(session);
                purple = Add(grid, EnemyColor.Purple, 3, 3);
                for (int i = 0; i < 12; i++)
                {
                    var summoned = spawner.TrySummon(purple);
                    Check(summoned != null && RunProgress.IsUnlocked(summoned.Color, 1), "Summons obey the same unlock gate");
                    grid.Unregister(summoned); UnityEngine.Object.DestroyImmediate(summoned.gameObject);
                }
                Empty(grid);
                int events = 0, removed = 0;
                grid.MatchCleared += (n, complete, weight) => { events++; removed += n; };
                var red = Add(grid, EnemyColor.Red, 2, 0);
                int id = red.Id;
                grid.ClearMatchingChain(id, EnemyColor.Blue);
                Check(events == 0, "Mismatch awards nothing");
                grid.ClearMatchingChain(id, EnemyColor.Red);
                grid.ClearMatchingChain(id, EnemyColor.Red);
                Check(events == 1 && removed == 1, "Scoring event exactly once per real removal");
                red = Add(grid, EnemyColor.Red, 2, 1);
                Add(grid, EnemyColor.Red, 1, 1);
                Add(grid, EnemyColor.Red, 3, 1);
                Add(grid, EnemyColor.Red, 1, 0);
                Add(grid, EnemyColor.Red, 3, 0);
                int emittedWeight = 0;
                grid.MatchCleared += (n, complete, weight) => emittedWeight = weight;
                grid.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(emittedWeight == 11 && removed == 6 && events == 2,
                    "Real branching clear emits the sum of displayed death digits once");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Random.state = random;
            }
            Debug.Log("Progression checks passed: scoring, thresholds, unlocks, passive regular Greens, original imitation and fleet-wide summons.");
        }

        private static GameObject Prefab(EnemyColor color) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + color + " Enemy.prefab");
        public static GridEnemy Add(EnemyGrid grid, EnemyColor color, int column, int row)
        {
            var instance = UnityEngine.Object.Instantiate(Prefab(color));
            instance.SetActive(false);
            var enemy = instance.AddComponent<GridEnemy>();
            enemy.Configure(color, column, row);
            instance.transform.SetParent(grid.transform, false);
            instance.SetActive(true);
            grid.Register(enemy);
            return enemy;
        }
        private static void Empty(EnemyGrid grid)
        {
            foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
            { grid.Unregister(enemy); UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Progression check failed: " + message); }
    }
}
