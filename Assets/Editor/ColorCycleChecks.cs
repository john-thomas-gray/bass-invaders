using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class ColorCycleChecks
    {
        public static void Run()
        {
            using var palette = new PaletteCheckSettings();
            CheckPaletteAdjustments();
            CheckPaletteSettings();
            CheckShotAndParticlePalette();
            CheckLifeReward();
            CheckHitLosesBars();
            bool previous = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            var random = UnityEngine.Random.state;
            var root = new GameObject("Color cycle fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                var spawner = root.GetComponent<EnemyRowSpawner>();
                spawner.Configure(Prefab(EnemyColor.Blue), Prefab(EnemyColor.Red));
                spawner.ConfigureNewTypes(Prefab(EnemyColor.Green), Prefab(EnemyColor.Purple), Prefab(EnemyColor.Yellow), Prefab(EnemyColor.Orange));
                SpawnOverride.Enabled = false;
                Check(spawner.UnlockedColors().Count == 2 && grid.SeenColors().Count == 0, "Unlocks alone do not create indicator slots");
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = (1 << (int)EnemyColor.Red) | (1 << (int)EnemyColor.Blue) | (1 << (int)EnemyColor.Purple);
                UnityEngine.Random.InitState(500);
                Check(spawner.UnlockedColors().Count == 3 && grid.SeenColors().Count == 0, "Override selection alone does not create indicator slots");
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                Check(grid.SeenColors().SequenceEqual(new[] { EnemyColor.Red }), "First actual color gives one full-width slot");
                ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                Check(grid.SeenColors().Count == 2, "Second actual color gives two half-width slots");
                var purple = ProgressionChecks.Add(grid, EnemyColor.Purple, 4, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(grid.IsColorCleared(EnemyColor.Red) && grid.SeenColors().Count == 3,
                    "Clear locks color without shrinking indicator denominator");
                Check(spawner.TryAdvanceAndLand() && grid.Model.ColorCount(EnemyColor.Red) == 0, "Rows cannot restore a cleared color");
                var summon = spawner.TrySummon(purple);
                Check(summon != null && summon.Color != EnemyColor.Red, "Purple cannot restore a cleared color");
                SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                int count = grid.Model.Count, row = purple.Row;
                Check(spawner.TryAdvanceAndLand() && grid.Model.Count == count && purple.Row == row + 1,
                    "All-locked override descends without adding forbidden enemies");
                Check(spawner.TrySummon(purple) == null && grid.IsColorCleared(EnemyColor.Red), "Override cannot bypass lock");
                SpawnOverride.Types = SpawnOverride.AllTypes;
                Check(spawner.UnlockedColors().Count == 6 && grid.SeenColors().Count == 3 && grid.IsColorCleared(EnemyColor.Red),
                    "Unseen override colors cannot shrink earned segments");
                foreach (var color in new[] { EnemyColor.Blue, EnemyColor.Purple })
                    while (grid.Model.ColorCount(color) > 0)
                        grid.Combat.ClearMatchingChain(grid.GetComponentsInChildren<GridEnemy>().First(e => e.Color == color).Id, color);
                Check(grid.Model.Count == 0 && grid.IsColorCleared(EnemyColor.Red) && grid.IsColorCleared(EnemyColor.Blue) &&
                    grid.IsColorCleared(EnemyColor.Purple) && grid.AllColorClearBarsFilled,
                    "Locks persist through the empty-fleet pause and all bars report filled");
                Check(!spawner.SpawnBatchAndLand(0) && grid.IsColorCleared(EnemyColor.Red), "Rejected batch cannot reset the cycle");
                Check(spawner.SpawnBatchAndLand(3), "Next batch starts a fresh cycle");
                foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                    Check(!grid.IsColorCleared(color), "Successful refill restores every color");
                Check(grid.SeenColors().SequenceEqual(grid.Model.AvailableColors()), "New batch remembers only colors actually spawned");
                while (grid.Model.Count > 0)
                {
                    var enemy = grid.GetComponentsInChildren<GridEnemy>()[0];
                    grid.Unregister(enemy);
                    UnityEngine.Object.DestroyImmediate(enemy.gameObject);
                }
                grid.BeginColorCycle();
                var converted = ProgressionChecks.Add(grid, EnemyColor.Yellow, 0, 0);
                grid.SetColor(converted.Id, EnemyColor.Green);
                Check(grid.SeenColors().SequenceEqual(new[] { EnemyColor.Green, EnemyColor.Yellow }),
                    "Conversion records its displayed color without forgetting the previous one");
                grid.Combat.ClearMatchingChain(converted.Id, EnemyColor.Green);
                Check(grid.SeenColors().Count == 2, "Seen history survives clearing and the refill pause");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                SpawnOverride.Enabled = previous;
                SpawnOverride.Types = types;
                UnityEngine.Random.state = random;
            }
            Debug.Log("Color cycle checks passed: row/summon exclusion, override locks, stable eligibility counts and refill reset.");
        }

        private static void CheckPaletteAdjustments()
        {
            var source = new Color(.8f, .4f, .4f, .3f);
            Check(GamePalette.AdjustColor(source) == source, "Neutral adjustments preserve the original tint and opacity");
            Check(GamePalette.AdjustColor(source, hueShift: -120) == new Color(.4f, .4f, .8f, .3f) &&
                GamePalette.AdjustColor(source, hueShift: 480) == new Color(.4f, .8f, .4f, .3f),
                "Hue wraps in both directions in degrees");
            Check(GamePalette.AdjustColor(source, saturation: .5f) == new Color(.8f, .6f, .6f, .3f),
                "Scaling saturation preserves hue and value");
            Check(GamePalette.AdjustColor(source, value: .5f) == new Color(.4f, .2f, .2f, .3f),
                "Scaling value preserves hue and saturation");
            Check(GamePalette.AdjustColor(source, saturation: 3, value: 2) == new Color(1, 0, 0, .3f) &&
                GamePalette.AdjustColor(source, saturation: -1) == new Color(.8f, .8f, .8f, .3f),
                "Saturation and value stay within the display range");
        }

        private static void CheckPaletteSettings()
        {
            var settings = GamePalette.EditorSettings;
            Check(settings != null, "Shared palette settings are available at runtime");
            using var serialized = new SerializedObject(settings);
            var value = serialized.FindProperty("valueMultiplier");
            float previous = value.floatValue;
            var original = GamePalette.Colors.Select(GamePalette.Get).ToArray();
            try
            {
                value.floatValue = 0;
                serialized.ApplyModifiedPropertiesWithoutUndo();
                Check(GamePalette.Colors.All(color => GamePalette.Get(color) == Color.black),
                    "Inspector changes refresh every cached tint");
            }
            finally
            {
                value.floatValue = previous;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            Check(GamePalette.Colors.Select(GamePalette.Get).SequenceEqual(original),
                "Restoring the slider rebuilds colors from their original values");
        }

        public static void CheckShotAndParticlePalette()
        {
            using var palette = new PaletteCheckSettings();
            var settings = GamePalette.EditorSettings;
            using var serialized = new SerializedObject(settings);
            var groups = serialized.FindProperty("categories");
            SerializedProperty Value(PaletteCategory category) =>
                groups.GetArrayElementAtIndex((int)category).FindPropertyRelative("valueMultiplier");
            var shot = Value(PaletteCategory.PlayerShot);
            var particles = Value(PaletteCategory.Particles);
            shot.floatValue = .6f;
            particles.floatValue = .25f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                var line = tongue.GetComponent<LineRenderer>();
                bool Matches(Color actual, EnemyColor key, PaletteCategory category = PaletteCategory.PlayerShot) =>
                    Vector4.Distance(actual, GamePalette.Get(key, category)) < .01f;
                Check(tongue.TryFire(EnemyColor.Red, 4) && Matches(line.startColor, EnemyColor.Red) &&
                    Matches(tongue.TipBulb.color, EnemyColor.Red), "The shot and tip use their own palette");
                tongue.Tick(4f / 14f);
                tongue.Tick(tongue.RemainingReturnSeconds * .8f);
                player.Combat.RefreshPresentation(0);
                Check(tongue.Retracting && Matches(line.startColor, EnemyColor.Blue) &&
                    Matches(tongue.TipBulb.color, EnemyColor.Blue) &&
                    Matches(player.Combat.DisplayColor, EnemyColor.Blue, PaletteCategory.Player),
                    "The returning shot and player independently display the next color");
                tongue.Cancel();
                Check(tongue.TryFire(EnemyColor.Red, 4, true) && Matches(line.colorGradient.Evaluate(.5f), EnemyColor.Green) &&
                    Matches(tongue.TipBulb.color, EnemyColor.Purple), "Magic uses shot colors along the entire gradient");

                grid.gameObject.AddComponent<EnemyDeathBurstPool>().Prepare(1);
                var burst = EnemyDeathBurst.Create(blue.Visuals.Body, EnemyColor.Blue, 1, 2);
                try
                {
                    var shard = burst.transform.Find("Shard").GetComponent<SpriteRenderer>();
                    Check(Matches(shard.color, EnemyColor.Blue, PaletteCategory.Particles) &&
                        Matches(burst.GetComponentInChildren<TextMesh>().color, EnemyColor.Blue, PaletteCategory.Text),
                        "The shard and multiplier use independent palettes");
                    particles.floatValue = .75f;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    burst.Tick(0);
                    Check(Matches(shard.color, EnemyColor.Blue, PaletteCategory.Particles),
                        "A frozen particle picks up slider edits");
                    burst.Release();
                    Check(EnemyDeathBurst.Create(blue.Visuals.Body, EnemyColor.Red, 1) == burst &&
                        Matches(shard.color, EnemyColor.Red, PaletteCategory.Particles),
                        "A reused particle takes the new enemy color");
                }
                finally { burst.Release(); }
            });
        }

        private static void CheckHitLosesBars()
        {
            foreach (bool fatal in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                if (fatal)
                    for (int i = 0; i < PlayerSurvival.StartingExtraLives; i++)
                    { player.Survival.Hit(); player.Survival.TickSurvival(4); }
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                ProgressionChecks.Add(grid, EnemyColor.Green, 4, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                Check(grid.HasColorClearBar(EnemyColor.Red) && grid.HasColorClearBar(EnemyColor.Blue), "Fixture earns multiple bars");
                player.Survival.ControlsLocked = true;
                Check(!player.Survival.Hit() && grid.HasColorClearBar(EnemyColor.Red), "Rejected hit preserves bars");
                player.Survival.ControlsLocked = false;
                Check(player.Survival.Hit() && grid.SeenColors().All(c => !grid.HasColorClearBar(c)), "Accepted hit clears every earned bar, including fatal hits");
                Check(grid.SeenColors().Count == 3 && !grid.IsColorCleared(EnemyColor.Red) && !grid.IsColorCleared(EnemyColor.Blue),
                    "Hit removes spawn locks without resetting seen-color history");
                if (fatal) return;
                player.Survival.TickSurvival(2);
                red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(player.Survival.Invulnerable && !player.Survival.Hit() && grid.HasColorClearBar(EnemyColor.Red), "Invulnerability rejection preserves newly earned bars");
                player.Survival.BeginFatalDefeat();
                Check(!grid.HasColorClearBar(EnemyColor.Red), "Direct fatal contact also removes bars");
            });
        }

        private static void CheckLifeReward()
        {
            foreach (bool damaged in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session, null);
                SpecialEnemyChecks.FillExtraLives(player);
                if (damaged)
                {
                    Check(player.Survival.Hit() && player.Survival.Lives == PlayerSurvival.MaxLives - 1, "Fixture spends one life");
                    player.Survival.TickSurvival(3.1f);
                }
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(player.Survival.Lives == (damaged ? PlayerSurvival.MaxLives - 1 : PlayerSurvival.MaxLives),
                    "Partial bar set does not grant a life");
                grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                Check(grid.AllColorClearBarsFilled && player.Survival.Lives == (damaged ? PlayerSurvival.MaxLives - 1 : PlayerSurvival.MaxLives),
                    "Completing every color bar starts the appropriate celebration without awarding a life early");
                session.GetComponent<GameplayMusicPlayer>().StopPlayback();
                RewardWaveChecks.FollowCelebrationBars(session, player);
                session.Tick(session.Transition.Celebration.FinalSpikeTime + .001f);
                Check(player.Survival.Lives == PlayerSurvival.MaxLives,
                    damaged ? "Completing the bounce mini-game restores one life" : "The automatic celebration respects the life cap");
            });
        }

        private static GameObject Prefab(EnemyColor color) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + color + " Enemy.prefab");
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Color cycle check failed: " + message); }
    }
}
