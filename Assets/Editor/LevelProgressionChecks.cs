using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class LevelProgressionChecks
    {
        public const string FixtureJson = @"{
  ""schemaVersion"": 3,
  ""levels"": {
    ""1"": {
      ""backgroundImage"": """",
      ""possibleSoundtrackTracks"": [
        ""AnotherJoe""
      ],
      ""fleets"": [
        {
          ""possibleColors"": [
            ""Red"",
            ""Blue"",
            ""Green"",
            ""Purple"",
            ""Yellow""
          ],
          ""requiredColors"": [
            ""Green"",
            ""Purple""
          ],
          ""initialFleet"": [
            ""011223"",
            ""331120"",
            ""022331"",
            ""113320""
          ],
          ""lineSpawns"": [
            ""022113"",
            ""011332""
          ]
        },
        {
          ""possibleColors"": [
            ""Red"",
            ""Blue"",
            ""Green"",
            ""Purple"",
            ""Yellow""
          ],
          ""requiredColors"": [
            ""Green"",
            ""Purple""
          ],
          ""initialFleet"": [
            ""031122"",
            ""223310""
          ],
          ""lineSpawns"": [
            ""022113"",
            ""011332""
          ]
        }
      ]
    },
    ""2"": {
      ""backgroundImage"": """",
      ""possibleSoundtrackTracks"": [
        ""Contact""
      ],
      ""fleets"": [
        {
          ""possibleColors"": [
            ""Blue""
          ],
          ""requiredColors"": [
            ""Blue""
          ],
          ""initialFleet"": [
            ""0bbbbb"",
            ""0bbbbb"",
            ""0bbbbb""
          ],
          ""lineSpawns"": [
            ""0bbbbb""
          ]
        }
      ]
    }
  }
}";
        [MenuItem("Candy Cruisers/Run Level Map Checks")]
        private static void CheckLevelTargets()
        {
            var catalog = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
            foreach (int level in Enumerable.Range(1, 30).Concat(new[] { 99 }))
            {
                int expected = 5 + (level - 1) / 2;
                var progress = new RunProgress { LevelCatalog = catalog }; progress.Reset(level);
                if (level >= RunProgress.FirstRegularLevel)
                {
                    int number = level - RunProgress.TutorialCount;
                    int target = (number + 1) * 4;
                    Check(progress.FleetsToClear == target && progress.EnemyPoints == 10L * number &&
                        progress.FleetBonus == 1200L * (number + 1), "Starting level controls the opening target and points");
                    for (int i = 0; i < target - 1; i++) progress.RegisterClear(1, true);
                    progress.RegisterClear(1000, false);
                    Check(progress.Level == level && progress.ClearedFleets == target - 1 &&
                        Mathf.Approximately(progress.ActiveLevelProgressFraction, (target - 1) / (float)target),
                        "Partial clears leave fleet progress unchanged");
                    Check(progress.RegisterClear(1, true) == 10L * number + 1200L * (number + 1) && progress.Level == level + 1 &&
                        progress.FleetsToClear == 4 && progress.ClearedFleets == 0 && progress.LevelEntryScore == progress.Score,
                        "The last fleet scores at the outgoing level and starts a four-fleet level");
                    for (int i = 0; i < 3; i++) progress.RegisterClear(1, true);
                    Check(progress.Level == level + 1 && progress.ActiveLevelProgressFraction == .75f,
                        "Three clears fill three quarters of the next level");
                    progress.RegisterClear(1, true);
                    Check(progress.Level == level + 2 && progress.FleetsToClear == 4 && progress.ClearedFleets == 0,
                        "Subsequent levels continue to require four fleets");
                    continue;
                }
                Check(progress.FleetsToClear == expected && progress.EnemyPoints == 10 && progress.FleetBonus == 1200,
                    "Tutorials use base scores and authored fleet counts");
                for (int fleet = 0; fleet < expected - 1; fleet++) progress.RegisterClear(1, true);
                Check(progress.Level == level && progress.ClearedFleets == expected - 1,
                    "The penultimate fleet does not advance the level");
                progress.RegisterClear(1, true);
                Check(progress.Level == level + 1 && progress.ClearedFleets == 0 && progress.ActiveLevelProgressFraction == 0,
                    "Exactly the requested fleet count advances and resets level progress");
                if (level == RunProgress.TutorialCount)
                    Check(progress.FleetsToClear == 8, "T4 leads into the full level one opening target");
            }
            Check(LevelCatalog.Parse(FixtureJson).FleetCountForLevel(99) == 1,
                "Maps without inherited fleet growth retain their authored completion counts");
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                session.LevelCatalog = catalog; session.Progress.Reset(15);
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                Check(session.Progress.FleetsToClear == 48, "Starting at displayed level eleven requires 48 clears");
                for (int fleet = 0; fleet < session.Progress.FleetsToClear; fleet++)
                {
                    var plan = spawner.PlanNextFleet();
                    Check(plan != null && plan.Rows == 6 && plan.Columns == 6,
                        "Inherited fleet generators keep producing full-sized fleets through the extra progress slots");
                }
            });
        }

        public static void Run()
        {
            var random = UnityEngine.Random.state;
            bool previousOverride = SpawnOverride.Enabled;
            try
            {
                SpawnOverride.Enabled = false;
                UnityEngine.Random.InitState(673091);
                var catalog = LevelCatalog.Parse(FixtureJson);
                Check(catalog.ForLevel(1) == catalog.levels[0] && catalog.ForLevel(99) == catalog.levels[1], "Numbered map and final-level inheritance");
                RunBackgroundArtworkChecks();
                CheckLevelTargets();
                CheckSpecialLoopLevel();
                CheckFleetRows(catalog);
                CheckValidation();
                FleetLibraryChecks.Run();
                CheckArchivedProgression();
                RunIncomingSpawnChecks();
                RunOrangeRowChecks();
                CheckShapeLevel(6, 5, new[] { "12233", "33221", "12221", "11222", "22211", "11211", "12121" });
                CheckShapeLevel(8, 6, new[] { "111222", "222111", "112233", "332211", "122221", "122333", "333221", "121121", "212322", "223212" });
                CheckShapeLevel(9, 6, new[] { "111222", "222111", "112233", "332211", "122221", "122333", "333221", "121121", "212322", "223212" });
                CheckShapeLevel(10, 6, new[] { "111222", "222111", "112233", "332211", "122221", "122333", "333221", "121121", "212322", "223212" });
                CheckShapeLevel(99, 6, new[] { "111222", "222111", "112233", "332211", "122221", "122333", "333221", "121121", "212322", "223212" });
                CheckShapeLevel(5, 5, new[] { "12233", "33221", "12221", "11222", "22211", "11211", "12121" });
                CheckShapeLevel(7, 6, new[] { "111222", "222111", "112233", "332211", "122221", "122333", "333221", "121121", "212322", "223212" });
                CheckFleetProgression(catalog);
                CheckScripts();
                CheckWildcards();
                CheckWildcardLines();
                CheckSequences();
                CheckOpeningPalette();
                CheckFullClearSequence();
                CheckBackground(catalog, catalog.levels[0], catalog.levels[1]);
                var saved = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
                Check(saved.ValidationErrors().Count == 0, "The actual saved level map validates");
                CheckSoundtrackPools(saved);
                Debug.Log("Level map checks passed: JSON parsing, invalid settings, sparse fleets, exact letters, random palettes, required colors, round bindings, independent fleet palettes and line loops, cleared locks, restart/level resets, immutable plans, full-clear level advancement, progress bars and desktop/phone backgrounds.");
            }
            finally { SpawnOverride.Enabled = previousOverride; UnityEngine.Random.state = random; }
        }

        private static void CheckArchivedProgression()
        {
            var current = JObject.Parse(File.ReadAllText(LevelCatalog.FilePath));
            var archived = JObject.Parse(File.ReadAllText("Archive/previous-level-progression/Assets/Resources/LevelMap.json"));
            Check(current["levels"]["t"] == null && current["levels"]["T2"] == null &&
                archived["levels"]["t"] != null && archived["levels"]["T2"] != null,
                "Retired test levels exist only in the preserved map");
            foreach (string key in new[] { "1", "2", "3", "4" })
            {
                Check(JToken.DeepEquals(current["levels"][key]["backgroundImage"], archived["levels"][key]["backgroundImage"]) &&
                    JToken.DeepEquals(current["levels"][key]["fleets"], archived["levels"][key]["fleets"]),
                    "Levels one through four retain their authored sequences");
                foreach (var id in archived["fleetSubsets"]["level-" + key.ToLowerInvariant()])
                {
                    string fleet = id.Value<string>();
                    var expected = archived["fleetLibrary"][fleet].DeepClone();
                    // Preserve the current authored palette and row revisions alongside the archived layouts.
                    if (fleet == "level-3-fleet-05") expected["initialFleet"][0] = "byyyyb";
                    if (fleet == "level-4-fleet-05") expected["possibleColors"] = new JArray("Red", "Blue", "Green");
                    // These two level-four fleets received single-color incoming rows after the archive was created.
                    if (fleet == "level-4-fleet-02") expected["lineSpawns"] = new JArray("bbbbbb", "gggggg");
                    if (fleet == "level-4-fleet-03") expected["lineSpawns"] = new JArray("rrrrrr", "gggggg");
                    Check(JToken.DeepEquals(current["fleetLibrary"][fleet], expected),
                        "Earlier spawn maps match their authored layouts for " + fleet);
                }
            }
            for (int number = 5; number <= 8; number++)
            {
                var currentLevel = current["levels"][number.ToString()];
                var archivedLevel = archived["levels"][number.ToString()];
                var expectedFleets = archivedLevel["fleets"].DeepClone();
                expectedFleets[0]["random"]["count"] = 5 + (number - 1) / 2;
                expectedFleets[0]["random"]["allowRepeats"] = number >= 7;
                var expectedBackground = number == 6 ? new JValue("bg-level-6") : archivedLevel["backgroundImage"];
                Check(JToken.DeepEquals(currentLevel["backgroundImage"], expectedBackground) &&
                    JToken.DeepEquals(currentLevel["fleets"], expectedFleets),
                    "Later level backgrounds and fleet pools match the current authored progression");
            }
            // The previous authored mappings remain independently readable with the existing format.
            ((JObject)archived["levels"]).Remove("D");
            ((JObject)archived["levels"]).Remove("t");
            ((JObject)archived["levels"]).Remove("T2");
            var previous = LevelCatalog.Parse(archived.ToString());
            Check(previous.ValidationErrors().Count == 0 && previous.ForLevel(5).fleets.All(fleet => fleet.rowShapes.Length == 0),
                "The archived authored map remains valid and retains its previous spawn system");
        }

        private static void CheckSoundtrackPools(LevelCatalog catalog)
        {
            var pools = new[] {
                new { First = 1, Last = 4, Tracks = new[] { "DiscoDescent", "Contact" } },
                new { First = 5, Last = 5, Tracks = new[] { "Skanska", "ShootingRobotsInSpace", "StyxAndStones", "VSix" } },
                new { First = 6, Last = 8, Tracks = new[] { "TheThirdKind", "UntilICollapse", "AnotherJoe", "ForWhomTheKnellTolls", "GameplayMusic", "LeaveHomeUnderworldMix1" } },
                new { First = 9, Last = 12, Tracks = new[] { "IntergalacticEmotionalBreakdown", "VertexStage1", "WarOnActivism" } },
                new { First = 13, Last = 14, Tracks = new[] { "HeartOfTheCrypt", "AColdSweat", "TinThere" } }
            };
            var soundtrack = GameplayMusicPlayer.DefaultSoundtrackNames;
            foreach (var pool in pools)
            {
                Check(pool.Tracks.All(soundtrack.Contains), "Level soundtrack names resolve in the soundtrack registry");
                for (int level = pool.First; level <= pool.Last; level++)
                    Check(catalog.ForLevel(level).possibleSoundtrackTracks.SequenceEqual(pool.Tracks),
                        "Level " + level + " uses its configured soundtrack pool");
            }
            var progress = new RunProgress { LevelCatalog = catalog };
            progress.Reset(RunProgress.SpecialLoopLevel);
            Check(progress.SoundtrackLevel == RunProgress.SpecialLoopLevel, "S keeps its own soundtrack");
            foreach (int start in new[] { 1, 4, RunProgress.FirstRegularLevel, RunProgress.MenuLevelFromNumber(10) })
            {
                progress.Reset(start);
                for (int offset = 0; offset < 11 + Math.Max(0, RunProgress.FirstRegularLevel - start); offset++)
                {
                    int numbered = progress.Level - Math.Max(start, RunProgress.FirstRegularLevel) + 1;
                    int pool = numbered <= 0 ? 0 : numbered == 1 ? 1 : numbered <= 4 ? 2 : numbered <= 8 ? 3 : 4;
                    Check(catalog.ForLevel(progress.SoundtrackLevel).possibleSoundtrackTracks.SequenceEqual(pools[pool].Tracks),
                        $"Start {RunProgress.LevelLabel(start)} uses pool {pool} at {RunProgress.LevelLabel(progress.Level)}");
                    int fleets = progress.FleetsToClear;
                    for (int i = 0; i < fleets; i++) progress.RegisterClear(1, true);
                }
            }
            Check(catalog.ForLevel(99) == catalog.ForLevel(13), "Later levels inherit level thirteen's soundtrack and fleet");
            for (int level = 11; level <= 13; level++)
                Check(catalog.ForLevel(level).fleets.All(fleet => catalog.ForLevel(10).fleets.Contains(fleet)) &&
                    catalog.ForLevel(level).backgroundImage == catalog.ForLevel(10).backgroundImage,
                    "Levels eleven through thirteen reuse level ten's fleet generator and background");
        }

        public static void RunIncomingSpawnChecks()
        {
            bool previous = SpawnOverride.Enabled;
            var random = UnityEngine.Random.state;
            try
            {
                SpawnOverride.Enabled = false;
                CheckIncomingShapeRows();
                Debug.Log("Incoming spawn checks passed: one-color full rows, compatible two-color shapes, clear locks, repeated descents and Orange limits.");
            }
            finally { SpawnOverride.Enabled = previous; UnityEngine.Random.state = random; }
        }

        public static void RunOrangeRowChecks()
        {
            var random = UnityEngine.Random.state;
            try
            {
                var catalog = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
                UnityEngine.Random.InitState(7201);
                foreach (int level in new[] { 9, 10 })
                {
                    var definition = catalog.ForLevel(level).fleets[0];
                    var deterministic = SpawnScript.Plan(definition, false).CopyCells();
                    Check(deterministic.Count(color => color == EnemyColor.Orange) == 1 &&
                        deterministic.SequenceEqual(SpawnScript.Plan(definition, false).CopyCells()),
                        "Deterministic planning guarantees exactly one Orange");
                    var positions = new System.Collections.Generic.HashSet<int>();
                    for (int sample = 0; sample < 1000; sample++)
                    {
                        var plan = SpawnScript.Plan(definition);
                        var cells = plan.CopyCells();
                        Check(cells.Count(color => color == EnemyColor.Orange) == 1 &&
                            definition.requiredColors.All(plan.Contains),
                            "Every fleet guarantees one Orange and all required colors");
                        positions.Add(Array.IndexOf(cells, (EnemyColor?)EnemyColor.Orange));
                    }
                    Check(positions.SetEquals(Enumerable.Range(0, deterministic.Length)),
                        "Orange can start in every cell of the opening fleet");
                }
                Debug.Log("Orange row checks passed: exactly one Orange, complete palettes, deterministic planning and every opening cell.");
            }
            finally { UnityEngine.Random.state = random; }
        }

        private static void CheckIncomingShapeRows()
        {
            var mixed = new[] { "112233", "111222" };
            var two = new[] { EnemyColor.Green, EnemyColor.Purple };
            for (int sample = 0; sample < 100; sample++)
            {
                var row = SpawnScript.IncomingShapeRow(mixed, two);
                Check(row != null && row.Length == 6 && row.All(color => color.HasValue) &&
                    row[0] == row[1] && row[1] == row[2] && row[3] == row[4] && row[4] == row[5] && row[0] != row[3],
                    "Two available colors select 111222 and never consume a row on incompatible 112233");
            }
            Check(SpawnScript.IncomingShapeRow(mixed, new[] { EnemyColor.Green }).All(color => color == EnemyColor.Green),
                "A single available Green fills an entire six-wide incoming row");
            Check(SpawnScript.IncomingShapeRow(mixed, new[] { EnemyColor.Green, EnemyColor.Orange }).All(color => color == EnemyColor.Green),
                "A remaining ordinary color can fill a row without duplicating singleton-only Orange");
            Check(SpawnScript.IncomingShapeRow(mixed, new[] { EnemyColor.Orange }) == null &&
                SpawnScript.IncomingShapeRow(mixed, Array.Empty<EnemyColor>()) == null,
                "An empty palette or Orange alone cannot violate the one-Orange rule");

            foreach (int level in new[] { 6, 7 })
            foreach (bool single in new[] { true, false })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                session.LevelCatalog = RegularFleetCatalog();
                session.Progress.Reset(level);
                player.transform.position = Vector3.down * 12;
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                Check(spawner.SpawnBatchAndLand(spawner.PlanNextFleet()), "Start a real shaped fleet for incoming-row coverage");
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                    if (grid.View(enemy.Id) != null && enemy.Color != EnemyColor.Green && (single || enemy.Color != EnemyColor.Purple))
                        grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                Check(grid.IsColorCleared(EnemyColor.Red) && grid.IsColorCleared(EnemyColor.Blue) && grid.IsColorCleared(EnemyColor.Yellow),
                    "Removed colors are spawn-locked before the next edge descent");
                int width = SpawnScript.DevelopmentRowWidth(level);
                for (int sweep = 0; sweep < 3; sweep++)
                {
                    Check(spawner.TryAdvanceAndLand(), "The edge-descent spawn path remains available after color clears");
                    var incoming = Enumerable.Range(0, width).Select(column => grid.Model.At(column, 0)).ToArray();
                    Check(incoming.All(enemy => enemy != null && (enemy.Color == EnemyColor.Green || !single && enemy.Color == EnemyColor.Purple)),
                        "Every incoming slot is filled using only colors that remain spawnable");
                    Check(incoming.Select(enemy => enemy.Color).Distinct().Count() == (single ? 1 : 2),
                        "Repeated row spawns use one-color fallback or eligible two-color patterns");
                }
            });
        }

        internal static LevelCatalog RegularFleetCatalog()
        {
            // Direct starts can roll a special instead of the row generator under test.
            var map = JObject.Parse(File.ReadAllText(LevelCatalog.FilePath));
            map.Remove("specialFleets");
            ((JObject)map["levels"]).Remove("S");
            return LevelCatalog.Parse(map.ToString());
        }

        private static void CheckShapeLevel(int number, int width, string[] expected)
        {
            var state = UnityEngine.Random.state;
            try
            {
                var catalog = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
                var level = catalog.ForLevel(number);
                Check(level != null && RunProgress.LevelLabel(number) == (number - 4).ToString(), "Numbered shape level loads and labels correctly");
                var progress = new RunProgress { LevelCatalog = catalog };
                progress.Reset(number);
                int rows = number == 5 || number == 7 ? 5 : 6;
                Check(level.fleets.All(fleet => fleet.initialFleet.Length == rows),
                    "Every fleet in the level pool uses the requested row count");
                int fleets = progress.FleetsToClear;
                for (int i = 0; i < fleets; i++)
                {
                    Check(progress.Level == number && progress.ClearedFleets == i,
                        "Each shaped fleet counts once regardless of row count");
                    progress.RegisterClear(rows * width, true);
                }
                Check(progress.Level == number + 1 && progress.ClearedFleets == 0 && progress.Score > 0,
                    "Clearing the final shaped fleet advances normal numbered progression");
                progress.Reset(number);
                bool orange = number >= 9;
                int colorCount = orange ? 6 : 5;
                Check(level.fleets[0].possibleColors.Length == colorCount &&
                    level.fleets[0].possibleColors.Contains(EnemyColor.Orange) == orange &&
                    new System.Collections.Generic.HashSet<EnemyColor>(level.fleets[0].requiredColors).SetEquals(level.fleets[0].possibleColors),
                    "Orange joins the required fleet palette at level nine");
                Check(SpawnScript.DevelopmentRowWidth(progress.Level) == width && SpawnScript.DevelopmentBatchRows(progress.Level) == rows, "Procedural dimensions match the row-based fleet");
                var deterministic = SpawnScript.Plan(level.fleets[0], false);
                Check(deterministic != null && deterministic.Colors.Count == colorCount, "Deterministic validation also guarantees all colors");
                var impossible = new FleetDefinition {
                    possibleColors = level.fleets[0].possibleColors,
                    requiredColors = level.fleets[0].requiredColors,
                    initialFleet = new[] { "*****" }, lineSpawns = Array.Empty<string>(), rowShapes = new[] { "12121" }
                };
                Check(SpawnScript.Plan(impossible) == null && impossible.ValidationErrors().Count > 0,
                    "Insufficient row groups cannot produce a valid all-color fleet");
                Check(new System.Collections.Generic.HashSet<string>(level.fleets[0].rowShapes).SetEquals(expected), "Row-based level has all shapes and mirrors");
                string Canonical(EnemyColor?[] cells)
                {
                    var colors = new System.Collections.Generic.List<EnemyColor?>();
                    string result = "";
                    foreach (var cell in cells)
                    {
                        Check(cell.HasValue, "Every shape cell is filled");
                        if (!colors.Contains(cell)) colors.Add(cell);
                        result += (colors.IndexOf(cell) + 1).ToString();
                    }
                    return result;
                }
                var allowed = new System.Collections.Generic.HashSet<string>();
                foreach (string shape in expected)
                {
                    var mapping = new System.Collections.Generic.Dictionary<char, EnemyColor>();
                    foreach (char digit in shape) if (!mapping.ContainsKey(digit)) mapping[digit] = (EnemyColor)mapping.Count;
                    allowed.Add(Canonical(SpawnScript.Decode(shape, mapping)));
                }
                var seen = new System.Collections.Generic.HashSet<string>();
                var firstColors = new System.Collections.Generic.HashSet<EnemyColor?>();
                UnityEngine.Random.InitState(7201);
                for (int i = 0; i < 200; i++)
                {
                    var plan = SpawnScript.Plan(level.fleets[0]);
                    Check(plan.Rows == rows && plan.Columns == width && plan.CellCount == rows * width, "Every replacement fleet uses the level row count");
                    var cells = plan.CopyCells();
                    Check(cells.Count(color => color == EnemyColor.Orange) == (orange ? 1 : 0),
                        "Orange is absent before level nine and appears exactly once from level nine onward");
                    Check(new System.Collections.Generic.HashSet<EnemyColor>(plan.Colors).SetEquals(level.fleets[0].possibleColors),
                        "Every row-based fleet represents every possible color");
                    for (int row = 0; row < rows; row++)
                    {
                        string shape = Canonical(cells.Skip(row * width).Take(width).ToArray());
                        Check(allowed.Contains(shape), "Every generated row matches an authored shape");
                        seen.Add(shape); firstColors.Add(cells[row * width]);
                    }
                }
                Check(seen.SetEquals(allowed) && firstColors.Count > 1, "All shapes occur and row colors vary independently");
                var two = new[] { EnemyColor.Red, EnemyColor.Blue };
                for (int i = 0; i < 50; i++)
                    Check(SpawnScript.ShapeRow(expected, two).All(c => c == EnemyColor.Red || c == EnemyColor.Blue),
                        "Incoming rows use only unlocked fleet colors");
                Check(SpawnScript.ShapeRow(expected, new[] { EnemyColor.Red }) == null,
                    "Insufficient unlocked colors skip the row without collapsing distinct groups");
            }
            finally { UnityEngine.Random.state = state; }
        }

        private static void CheckSpecialLoopLevel()
        {
            var catalog = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
            Check(catalog.specialLoopLevel != null && catalog.ForLevel(0) == catalog.specialLoopLevel &&
                catalog.ForLevel(1) == catalog.levels[0] && catalog.ForLevel(99) == catalog.levels.Last(),
                "Level S preserves numbered levels and final-level inheritance");
            var progress = new RunProgress { LevelCatalog = catalog };
            progress.Reset(RunProgress.SpecialLoopLevel);
            for (int i = 0; i < 20; i++) progress.RegisterClear(100, true);
            Check(progress.IsSpecialLoopLevel && progress.EnemiesCleared == 2000 && progress.ClearedFleets == 0 &&
                progress.ActiveLevelProgressFraction == 0,
                "Level S never advances after kills or repeated full clears");
            progress.LevelCatalog = null;
            progress.RegisterClear(100, true);
            Check(progress.IsSpecialLoopLevel, "Procedural overrides cannot advance level S");
            progress.LevelCatalog = catalog;
            progress.Reset();
            Check(progress.Level == 1, "Normal runs still start at one");
            for (int level = 1; level <= 4; level++)
                Check(RunProgress.LevelLabel(level) == "T" + level, "Tutorial labels run from T1 through T4");
            Check(RunProgress.LevelLabel(0) == "S" && GameOverPresentation.SummaryText(0, 0).StartsWith("LEVEL S"),
                "Level S uses S in level labels");
        }

        private static void CheckValidation()
        {
            Invalid(root => root["schemaVersion"] = 2, "schemaVersion must be 3");
            Invalid(root => root["levels"]["1"]["initialWaveLines"] = 2, "Unknown setting");
            Invalid(root => root["levels"]["1"]["enemiesToDefeat"] = 20, "Unknown setting");
            Invalid(root => root["levels"]["1"]["possibleColors"] = new JArray("Red"), "Unknown setting");
            Invalid(root => root["levels"]["1"]["fleets"] = JValue.CreateNull(), "list of fleet objects");
            Invalid(root => root["levels"]["1"]["fleets"] = new JArray(), "at least one fleet");
            Invalid(root => root["levels"]["1"]["fleets"][0] = new JArray("rrr"), "fleet object");
            Invalid(root => root["levels"]["1"]["fleets"][0] = JValue.CreateNull(), "fleet object");
            Invalid(root => FirstFleet(root)["spawnPaletteSource"] = "InitialFleet", "Unknown setting");
            Invalid(root => FirstFleet(root)["initialFleet"] = new JArray(), "nonempty list");
            Invalid(root => FirstFleet(root)["initialFleet"] = JValue.CreateNull(), "list of strings");
            Invalid(root => FirstFleet(root)["initialFleet"][0] = 123, "must be a string");
            Invalid(root => FirstFleet(root)["initialFleet"][0] = JValue.CreateNull(), "must be a string");
            Invalid(root => FirstFleet(root)["initialFleet"][0] = "011223/331120", "put each row in its own string");
            Invalid(root => FirstFleet(root)["initialFleet"] = new JArray("000000"), "at least one enemy");
            Invalid(root => FirstFleet(root)["initialFleet"] = new JArray("00000q"), "unknown character");
            Invalid(root => FirstFleet(root)["initialFleet"] = new JArray("12345", "123456"), "same row width");
            Invalid(root => FirstFleet(root)["initialFleet"][0] = "", "1–6 positions");
            Invalid(root => FirstFleet(root)["initialFleet"][0] = "rbrrbrr", "1–6 positions");
            Invalid(root => FirstFleet(root)["initialFleet"] = new JArray(Enumerable.Repeat("011223", 12)), "row count");
            Invalid(root => FirstFleet(root)["lineSpawns"] = new JArray("123123/123123"), "one row");
            Invalid(root => FirstFleet(root)["lineSpawns"] = new JArray("123"), "same row width");
            Invalid(root => FirstFleet(root)["possibleColors"] = new JArray("Red", "beige"), "unknown color");
            Invalid(root => FirstFleet(root)["possibleColors"] = new JArray(), "at least one valid color");
            Invalid(root => FirstFleet(root)["possibleColors"] = new JArray("Red", "Red"), "no duplicates");
            Invalid(root => FirstFleet(root)["requiredColors"] = new JArray("Orange"), "missing from possibleColors");
            Invalid(root => FirstFleet(root)["requiredColors"] = JValue.CreateNull(), "list of strings");
            Invalid(root => FirstFleet(root)["requiredColors"] = new JArray("Green", "Green"), "unique colors");
            Invalid(root => ((JObject)FirstFleet(root)).Property("initialFleet").Remove(), "initialFleet must be a list");
            Invalid(root => ((JObject)FirstFleet(root)).Property("lineSpawns").Remove(), "lineSpawns must be a list");
            Invalid(root => ((JObject)FirstFleet(root)).Property("possibleColors").Remove(), "possibleColors must be a list");
            Invalid(root => root["levels"]["2"]["fleets"][0]["initialFleet"] = new JArray("123123"), "numbered groups");
            Invalid(root => ((JObject)root["levels"]).Property("1").Remove(), "starting at 1");
            var optional = JObject.Parse(FixtureJson);
            ((JObject)FirstFleet(optional)).Property("requiredColors").Remove();
            Check(LevelCatalog.Parse(optional.ToString()).levels[0].fleets[0].requiredColors.Length == 0,
                "Omitted requiredColors defaults to an empty list");
            FirstFleet(optional)["requiredColors"] = new JArray();
            Check(LevelCatalog.Parse(optional.ToString()).levels[0].fleets[0].requiredColors.Length == 0,
                "Explicit empty requiredColors is also valid");
            try { LevelCatalog.Parse(FixtureJson.Replace("\"schemaVersion\": 3", "\"schemaVersion\": 3, \"schemaVersion\": 3")); throw new Exception("Duplicate keys accepted"); }
            catch (FormatException) { }
        }
        private static JToken FirstFleet(JObject root) => root["levels"]["1"]["fleets"][0];

        private static void CheckFleetRows(LevelCatalog catalog)
        {
            var level = catalog.levels[0];
            var plan = SpawnScript.Plan(level.fleets[0]);
            Check(plan.Rows == 4 && plan.Columns == 6 && plan.CellCount == 20, "Row arrays preserve fleet dimensions and occupied counts");
            var cells = plan.CopyCells();
            string[] rows = { "011223", "331120", "022331", "113320" };
            for (int row = 0; row < rows.Length; row++)
            {
                var expected = SpawnScript.Decode(rows[row], plan.Bindings);
                for (int column = 0; column < expected.Length; column++)
                    Check(cells[row * plan.Columns + column] == expected[column], "Row arrays preserve top-to-bottom order, gaps and round-wide color bindings");
            }
            var single = SpawnScript.Plan(catalog.levels[1].fleets[0]);
            Check(single.Rows == 3 && single.CellCount == 15 && single.OccupiedColors().All(color => color == EnemyColor.Blue),
                "Literal rows load without changing colors");
        }
        private static void Invalid(Action<JObject> change, string expected)
        {
            var root = JObject.Parse(FixtureJson); change(root);
            try { LevelCatalog.Parse(root.ToString()); throw new Exception("Invalid map accepted: " + expected); }
            catch (FormatException error) { Check(error.Message.Contains(expected), "Actionable validation: " + expected + " got " + error.Message); }
        }

        private static void CheckScripts()
        {
            CheckNumberedColorRules();
            var fleet = new FleetDefinition {
                possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple, EnemyColor.Yellow },
                requiredColors = new[] { EnemyColor.Purple }, initialFleet = new[] { "312213" }, lineSpawns = new[] { "123123" } };
            Check(fleet.ValidationErrors().Count == 0, "Random script is valid");
            var assignments = new System.Collections.Generic.HashSet<string>();
            for (int sample = 0; sample < 80; sample++)
            {
                var plan = SpawnScript.Plan(fleet); var cells = plan.CopyCells();
                Check(cells[0] == cells[5] && cells[1] == cells[4] && cells[2] == cells[3] && plan.Colors.Count == 3 &&
                    plan.Colors.Contains(EnemyColor.Purple), "Equal digits agree, different digits differ, and required colors appear");
                Check(plan.SpawnPalette.SequenceEqual(plan.Colors) && plan.SpawnPalette.Count == 3,
                    "The spawn palette captures the actual opening rather than all possible colors");
                var line = SpawnScript.Decode("123123", plan.Bindings);
                Check(line[0] == cells[1] && line[1] == cells[2] && line[2] == cells[0], "Incoming lines reuse the fleet mapping");
                assignments.Add(string.Join(",", cells));
            }
            Check(assignments.Count > 1, "New fleets reroll their assignments");
            fleet.possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Purple };
            fleet.requiredColors = Array.Empty<EnemyColor>();
            fleet.initialFleet = new[] { "rrpprr" }; fleet.lineSpawns = new[] { "667766" };
            var literal = SpawnScript.Plan(fleet);
            Check(fleet.ValidationErrors().Count == 0 && literal.SpawnPalette.Count == 2 &&
                !literal.SpawnPalette.Contains(EnemyColor.Blue) && SpawnScript.Decode("667766", literal.Bindings).All(c => literal.Contains(c.Value)),
                "Line-only numbered groups stay within the literal opening's palette");
            fleet.lineSpawns = new[] { "678678" };
            Check(SpawnScript.Plan(fleet) == null && fleet.ValidationErrors().Any(e => e.Contains("initial fleet palette")),
                "A third line-only numbered group cannot introduce an absent color");
            fleet.lineSpawns = new[] { "bbbbbb" };
            Check(SpawnScript.Plan(fleet) == null, "Literal incoming colors also cannot introduce Blue after rrpprr");
            fleet.lineSpawns = Array.Empty<string>();
            fleet.requiredColors = new[] { EnemyColor.Blue };
            Check(SpawnScript.Plan(fleet) == null, "Required colors must actually appear in the opening");
            fleet.requiredColors = Array.Empty<EnemyColor>();
            fleet.initialFleet = new[] { "666666" }; fleet.lineSpawns = new[] { "pppppp" };
            for (int sample = 0; sample < 20; sample++)
                Check(SpawnScript.Plan(fleet).Colors.SequenceEqual(new[] { EnemyColor.Purple }),
                    "Planning selects compatible randomized openings instead of sometimes failing on literal lines");
            fleet.possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue };
            fleet.initialFleet = new[] { "0R0r0R", "b0B0b0" }; fleet.lineSpawns = new[] { "000000" };
            var sparse = SpawnScript.Plan(fleet);
            Check(sparse.Columns == 6 && sparse.Rows == 2 && sparse.CellCount == 6 && sparse.CopyCells()[0] == null &&
                sparse.CopyCells()[7] == null && sparse.PlayerColorWeights().Count == 2 &&
                sparse.PlayerColorWeights()[EnemyColor.Blue] == 6, "Blanks preserve positions, row depth, occupied counts and player weights");
            var copied = sparse.CopyCells(); copied[0] = EnemyColor.Green;
            Check(sparse.CopyCells()[0] == null, "A copied cell array cannot mutate a reserved fleet");
            fleet.possibleColors = EnemyPalette.Colors.ToArray();
            fleet.initialFleet = new[] { "o11223", "334455" }; fleet.lineSpawns = new[] { "112233" };
            var orange = SpawnScript.Plan(fleet);
            Check(orange != null && orange.OccupiedColors().Count(c => c == EnemyColor.Orange) == 1 &&
                !orange.Bindings.Values.Contains(EnemyColor.Orange), "A literal Orange stays unique across random color groups");
        }

        private static void CheckNumberedColorRules()
        {
            var fleet = new FleetDefinition {
                possibleColors = new[] { EnemyColor.Green, EnemyColor.Red, EnemyColor.Blue },
                initialFleet = new[] { "1g2g1" }, lineSpawns = new[] { "21g12" } };
            var assignments = new System.Collections.Generic.HashSet<string>();
            for (int sample = 0; sample < 80; sample++)
            {
                var plan = SpawnScript.Plan(fleet);
                Check(plan != null && plan.Bindings['1'] != EnemyColor.Green && plan.Bindings['2'] != EnemyColor.Green &&
                    plan.Bindings['1'] != plan.Bindings['2'], "Strict groups avoid literal Green and each other");
                var line = SpawnScript.Decode(fleet.lineSpawns[0], plan.Bindings);
                Check(line[0] == plan.Bindings['2'] && line[1] == plan.CopyCells()[0], "Numbered colors persist into incoming rows");
                assignments.Add(string.Join(",", plan.CopyCells()));
            }
            Check(assignments.Count > 1, "Strict groups reroll between fleets");
            fleet.initialFleet = new[] { "11111", "ggggg" }; fleet.lineSpawns = Array.Empty<string>();
            Check(SpawnScript.Plan(fleet, false).Bindings['1'] != EnemyColor.Green, "Letters on other rows constrain strict groups");
            fleet.initialFleet = new[] { "11*11" }; fleet.lineSpawns = new[] { "ggggg" };
            Check(SpawnScript.Plan(fleet, false).Bindings['1'] != EnemyColor.Green, "Letters only on incoming lines constrain strict groups");
            fleet.possibleColors = new[] { EnemyColor.Green };
            fleet.initialFleet = new[] { "1g1g1" }; fleet.lineSpawns = Array.Empty<string>();
            Check(SpawnScript.Plan(fleet) == null && fleet.ValidationErrors().Count > 0, "Impossible strict assignments fail validation");
            fleet.initialFleet = new[] { "6g6g6" };
            Check(fleet.ValidationErrors().Count == 0 && SpawnScript.Plan(fleet).Bindings['6'] == EnemyColor.Green,
                "Relaxed groups may match literal colors");
            fleet.possibleColors = new[] { EnemyColor.Green, EnemyColor.Red, EnemyColor.Blue, EnemyColor.Purple };
            fleet.initialFleet = new[] { "678967", "g00000" }; fleet.lineSpawns = new[] { "987698" };
            Check(fleet.ValidationErrors().Count == 0, "All relaxed digits parse in opening and incoming rows");
            var relaxed = SpawnScript.Plan(fleet, false);
            Check(relaxed.Bindings.Count == 4 && relaxed.Bindings.Values.Distinct().Count() == 4 &&
                relaxed.Bindings.Values.Contains(EnemyColor.Green), "Relaxed groups remain mutually distinct while sharing a literal color");
            fleet.possibleColors = new[] { EnemyColor.Green, EnemyColor.Red, EnemyColor.Blue };
            fleet.initialFleet = new[] { "1g6g1" }; fleet.lineSpawns = new[] { "66g11" };
            var mixed = SpawnScript.Plan(fleet, false);
            Check(mixed.Bindings['1'] != EnemyColor.Green && mixed.Bindings['1'] != mixed.Bindings['6'],
                "Strict and relaxed groups must also differ from each other");
            fleet.possibleColors = new[] { EnemyColor.Red };
            fleet.initialFleet = new[] { "1*1*1" }; fleet.lineSpawns = new[] { "*11**" };
            var stars = SpawnScript.Plan(fleet);
            Check(stars != null && stars.OccupiedColors().All(c => c == EnemyColor.Red), "Stars may freely match strict numbered colors");
            fleet.possibleColors = EnemyPalette.Colors.ToArray();
            fleet.initialFleet = new[] { "123456", "700000" }; fleet.lineSpawns = Array.Empty<string>();
            Check(SpawnScript.Plan(fleet) == null && fleet.ValidationErrors().Count > 0, "Too many distinct numbered groups are rejected");
        }

        private static void CheckWildcards()
        {
            var json = JObject.Parse(FixtureJson);
            FirstFleet(json)["initialFleet"] = new JArray("1**001");
            FirstFleet(json)["lineSpawns"] = new JArray("**1**1");
            Check(LevelCatalog.Parse(json.ToString()).levels[0].fleets[0].initialFleet[0] == "1**001",
                "The authored map accepts stars alongside numbered groups and gaps");
            var fleet = new FleetDefinition { possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green },
                initialFleet = new[] { "1**001" }, lineSpawns = new[] { "*11***" } };
            var random = UnityEngine.Random.state;
            Check(fleet.ValidationErrors().Count == 0 && UnityEngine.Random.state.Equals(random),
                "Wildcard validation is deterministic and does not consume gameplay randomness");
            bool matched = false, differed = false;
            var variations = new System.Collections.Generic.HashSet<string>();
            for (int sample = 0; sample < 100; sample++)
            {
                var plan = SpawnScript.Plan(fleet); var cells = plan.CopyCells();
                Check(cells[0] == cells[5] && cells[1].HasValue && cells[2].HasValue && cells[3] == null && cells[4] == null &&
                    plan.Bindings.Count == 1 && !plan.Bindings.ContainsKey('*'),
                    "Each star resolves to its own cell without binding stars together or changing digits and gaps");
                matched |= cells[1] == cells[2]; differed |= cells[1] != cells[2];
                variations.Add(string.Join(",", cells));
                Check(cells.Where(c => c.HasValue).All(c => fleet.possibleColors.Contains(c.Value)) &&
                    plan.SpawnPalette.All(color => cells.Contains((EnemyColor?)color)), "Opening stars use only candidates and capture actual colors");
            }
            Check(matched && differed && variations.Count > 1, "Independent stars can agree or differ across randomized openings");

            fleet.possibleColors = fleet.requiredColors = EnemyPalette.Colors.ToArray();
            fleet.initialFleet = Enumerable.Repeat("******", GridModel.Rows).ToArray(); fleet.lineSpawns = new[] { "******" };
            for (int sample = 0; sample < 20; sample++)
            {
                var plan = SpawnScript.Plan(fleet);
                Check(plan != null && plan.CellCount == GridModel.Rows * GridModel.Columns && plan.Colors.Count == 6 &&
                    plan.OccupiedColors().Count(c => c == EnemyColor.Orange) == 1,
                    "A full grid of stars always satisfies required colors without duplicate Oranges or random retry failures");
            }
            fleet.possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green };
            fleet.requiredColors = new[] { EnemyColor.Blue, EnemyColor.Green }; fleet.initialFleet = new[] { "r*0000" };
            fleet.lineSpawns = Array.Empty<string>();
            Check(SpawnScript.Plan(fleet) == null, "One star cannot supply two missing required colors");
            fleet.requiredColors = Array.Empty<EnemyColor>(); fleet.initialFleet = new[] { "**0000" };
            fleet.lineSpawns = new[] { "112211" };
            var numbered = SpawnScript.Plan(fleet);
            Check(numbered != null && numbered.Colors.Count == 2 && numbered.Bindings.Values.All(numbered.Contains),
                "Opening stars can supply colors for line-only numbered groups without expanding the opening palette later");
            fleet.lineSpawns = new[] { "rrbbrr" };
            var constrained = SpawnScript.Plan(fleet);
            Check(constrained != null && constrained.Colors.Count == 2 && constrained.Contains(EnemyColor.Red) && constrained.Contains(EnemyColor.Blue),
                "Fixed incoming colors constrain stars in the opening so every line remains possible");
            fleet.possibleColors = new[] { EnemyColor.Orange }; fleet.initialFleet = new[] { "**" }; fleet.lineSpawns = Array.Empty<string>();
            Check(SpawnScript.Plan(fleet) == null, "An Orange-only pool cannot fill two opening stars within the one-Orange limit");

            fleet.possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Purple };
            fleet.initialFleet = new[] { "rrpprr" }; fleet.lineSpawns = new[] { "******" };
            var literal = SpawnScript.Plan(fleet);
            variations.Clear();
            var empty = new System.Collections.Generic.Dictionary<char, EnemyColor>();
            var orangePool = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Orange };
            for (int sample = 0; sample < 60; sample++)
            {
                var line = SpawnScript.Decode("******", literal.Bindings, literal.SpawnPalette);
                Check(line.All(c => c.HasValue && literal.Contains(c.Value) && c != EnemyColor.Blue),
                    "Incoming stars never introduce a candidate absent from the opening");
                variations.Add(string.Join(",", line));
                var orange = SpawnScript.Decode("***o**", empty, orangePool);
                Check(orange[3] == EnemyColor.Orange && orange.Count(c => c == EnemyColor.Orange) == 1 && orange.All(c => c.HasValue),
                    "A fixed Orange reserves its slot before independent stars are rolled");
            }
            Check(variations.Count > 1, "A repeated incoming wildcard script rerolls its cells on each use");
            var boundOrange = SpawnScript.Decode("*****1", new System.Collections.Generic.Dictionary<char, EnemyColor> { ['1'] = EnemyColor.Orange }, orangePool);
            Check(boundOrange[5] == EnemyColor.Orange && boundOrange.Count(c => c == EnemyColor.Orange) == 1,
                "A numbered Orange also reserves its slot before stars roll");
            var limited = SpawnScript.Decode("******", empty, new[] { EnemyColor.Orange });
            Check(limited.Count(c => c == EnemyColor.Orange) == 1 && limited.Count(c => c.HasValue) == 1 &&
                SpawnScript.Decode("******", empty, Array.Empty<EnemyColor>()).All(c => c == null),
                "Incoming stars leave gaps when the Orange cap or cleared-color locks exhaust their eligible pool");
        }

        private static void CheckWildcardLines()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var fleet = new FleetDefinition { possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Orange },
                    initialFleet = new[] { "rborbb" }, lineSpawns = new[] { "******", "*6***6" } };
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                session.LevelCatalog = new LevelCatalog { levels = new[] { new LevelDefinition { fleets = new[] { fleet } } } };
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var plan = spawner.PlanNextFleet();
                Check(spawner.SpawnBatchAndLand(plan), "Wildcard-line fixture activates its opening palette");
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().Where(e => e.Color == EnemyColor.Red).ToArray())
                    grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                Check(grid.IsColorCleared(EnemyColor.Red) && grid.Fleet.ColorCount(EnemyColor.Orange) == 1 && spawner.TryAdvanceAndLand(),
                    "The wildcard line uses the live cleared-color locks and Orange count");
                for (int column = 0; column < 6; column++)
                    Check(grid.Model.At(column, 0)?.Color == EnemyColor.Blue, "Every wildcard chooses the remaining eligible Blue instead of leaving random holes");
                Check(spawner.TryAdvanceAndLand(), "A mixed wildcard and numbered incoming line spawns");
                for (int column = 0; column < 6; column++)
                {
                    EnemyColor? expected = (column == 1 || column == 5) && plan.Bindings['6'] == EnemyColor.Red ? (EnemyColor?)null : EnemyColor.Blue;
                    Check(grid.Model.At(column, 0)?.Color == expected, "Stars reroll legally while fixed numbered cells keep their original assignment and clear locks");
                }
                Check(grid.Fleet.ColorCount(EnemyColor.Orange) == 1 && grid.Fleet.ColorCount(EnemyColor.Red) == 0,
                    "Incoming wildcards cannot duplicate Orange or revive a cleared color");
            });
        }

        private static void CheckSequences()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                var first = new LevelDefinition { fleets = new[] {
                    new FleetDefinition { possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green },
                        initialFleet = new[] { "101020", "200010" }, lineSpawns = new[] { "100002", "020010" } },
                    new FleetDefinition { possibleColors = new[] { EnemyColor.Purple, EnemyColor.Yellow },
                        initialFleet = new[] { "212" }, lineSpawns = new[] { "121", "202" } }
                } };
                var second = new LevelDefinition { fleets = new[] {
                    new FleetDefinition { initialFleet = new[] { "0r0b00" }, lineSpawns = new[] { "b0000r" } } } };
                session.LevelCatalog = new LevelCatalog { levels = new[] { first, second } };
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var opening = spawner.PlanNextFleet();
                Check(opening.Rows == 2 && opening.CellCount == 5 && spawner.SpawnBatchAndLand(opening), "First fleet uses entry zero with exact gaps");
                for (int i = 0; i < 3; i++)
                {
                    Check(spawner.TryAdvanceAndLand(), "Scripted top row advances");
                    VerifyRow(grid, first.fleets[0].lineSpawns[i % 2], opening);
                }
                Empty(grid);
                var next = spawner.PlanNextFleet();
                Check(next.Rows == 1 && next.Columns == 3 && next.CellCount == 3 && spawner.SpawnBatchAndLand(next) &&
                    next.Colors.All(c => c == EnemyColor.Purple || c == EnemyColor.Yellow),
                    "The next fleet owns independent width, palette, row count and incoming scripts");
                Check(spawner.TryAdvanceAndLand(), "Next fleet has an incoming line");
                VerifyRow(grid, first.fleets[1].lineSpawns[0], next);
                Check(grid.Model.At(3, 0) == null, "The narrower fleet does not inherit the previous width");
                Empty(grid);
                var wrapped = spawner.PlanNextFleet();
                Check(wrapped.Rows == 2 && wrapped.CellCount == 5, "Manual fleet list lookup wraps to its first entry");
                var copiedBindings = wrapped.Bindings.ToDictionary(pair => pair.Key, pair => pair.Value);
                first.fleets[0].lineSpawns[0] = "000000";
                Check(wrapped.LineSpawns[0] == "100002" && wrapped.Bindings.All(pair => copiedBindings[pair.Key] == pair.Value),
                    "Pending line scripts and mappings survive edits");
                session.Progress.Reset(2);
                var levelTwo = spawner.PlanNextFleet();
                Check(spawner.SpawnBatchAndLand(levelTwo) && spawner.TryAdvanceAndLand(), "Entering a level resets both cursors");
                VerifyRow(grid, "b0000r", levelTwo);
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().Where(e => e.Color == EnemyColor.Red).ToArray())
                    if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                Check(grid.IsColorCleared(EnemyColor.Red) && spawner.TryAdvanceAndLand() && grid.Fleet.ColorCount(EnemyColor.Red) == 0 &&
                    grid.Model.At(5, 0) == null, "Cleared colors leave holes instead of changing their assignments or respawning");
                Empty(grid); session.Progress.Reset(1); spawner.ResetSequences();
                Check(spawner.PlanNextFleet().Rows == 2, "A run reset restarts the fleet sequence");
            });
        }

        private static void CheckOpeningPalette()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                session.LevelCatalog = new LevelCatalog { levels = new[] { new LevelDefinition { fleets = new[] {
                    new FleetDefinition { possibleColors = new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Purple },
                        initialFleet = new[] { "rrpprr" }, lineSpawns = new[] { "667766" } }
                } } } };
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                Check(spawner.SpawnBatchAndLand(spawner.PlanNextFleet()), "Literal opening fixture spawns");
                Check(grid.Formation.TryDescend(), "Expose legal summon gaps above the full opening row");
                var source = grid.GetComponentsInChildren<GridEnemy>().First(e => e.Color == EnemyColor.Purple);
                for (int i = 0; i < 40; i++)
                {
                    var summoned = spawner.TrySummon(source);
                    Check(summoned != null && summoned.Color != EnemyColor.Blue,
                        "Purple summons only colors captured in the opening despite a broader candidate pool");
                    grid.Unregister(summoned); UnityEngine.Object.DestroyImmediate(summoned.gameObject);
                }
                Check(spawner.TryAdvanceAndLand() && !grid.Fleet.Colors.Contains(EnemyColor.Blue),
                    "Incoming numbered lines cannot expand the opening palette either");
            });
        }

        private static void VerifyRow(EnemyGrid grid, string pattern, FleetPlan round)
        {
            var expected = SpawnScript.Decode(pattern, round.Bindings);
            for (int column = 0; column < expected.Length; column++)
                Check(grid.Model.At(column, 0)?.Color == expected[column], "Exact top-row positions and round bindings");
        }
        private static void CheckFullClearSequence()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var first = new LevelDefinition { fleets = new[] {
                    new FleetDefinition { initialFleet = new[] { "r0b000" }, lineSpawns = new[] { "00000b", "0b0000" } },
                    new FleetDefinition { initialFleet = new[] { "bb0rr0", "00b000" }, lineSpawns = new[] { "0b0000", "00000b" } }
                } };
                var second = new LevelDefinition { fleets = new[] {
                    new FleetDefinition { possibleColors = new[] { EnemyColor.Green },
                        initialFleet = new[] { "0g0g00" }, lineSpawns = Array.Empty<string>() } } };
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                session.LevelCatalog = new LevelCatalog { levels = new[] { first, second } }; session.PresentationPreview = true;
                var lifecycle = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable", lifecycle).Invoke(session, null);
                typeof(GameSession).GetMethod("Start", lifecycle).Invoke(session, null);
                var music = grid.GetComponent<GameplayMusicPlayer>(); music.StopPlayback();
                session.StartLevel = 1;
                session.StartRun(); session.Tick(20); grid.Formation.FinishFormationMotion();
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                Check(grid.Model.Count == 2 && session.Progress.ClearedFleets == 0, "Starting the first scripted fleet does not complete it");
                grid.Combat.ClearMatchingChain(grid.Model.At(0, 0).Id, EnemyColor.Red);
                Check(session.Progress.Level == 1 && session.Progress.ClearedFleets == 0 && spawner.TryAdvanceAndLand(),
                    "A partial clear keeps the same fleet and can still add incoming enemies");
                grid.Combat.ClearMatchingChain(grid.Model.At(2, 1).Id, EnemyColor.Blue);
                Check(grid.Model.Count == 1 && session.Progress.ClearedFleets == 0 && session.State == GameSession.RunState.Playing,
                    "Clearing the original enemies does not finish the fleet while an incoming-line enemy survives");
                grid.Combat.ClearMatchingChain(grid.Model.At(5, 0).Id, EnemyColor.Blue);
                Check(session.Progress.Level == 1 && session.Progress.ClearedFleets == 1 && session.Progress.ActiveLevelProgressFraction == .5f &&
                    session.State == GameSession.RunState.Refilling && session.Fleet.PendingPlan.Rows == 2,
                    "The first full clear reserves the second scripted fleet and shows half level progress");
                session.Tick(100); session.Tick(100); grid.Formation.FinishFormationMotion();
                Check(session.State == GameSession.RunState.Playing && grid.Model.Count == 5 && grid.Model.At(2, 1)?.Color == EnemyColor.Blue,
                    "The next spawn uses the next fleet entry instead of wrapping or changing levels early");
                Check(spawner.TryAdvanceAndLand() && grid.Model.At(1, 0)?.Color == EnemyColor.Blue && grid.Model.At(5, 0) == null,
                    "Each incoming-line cursor starts at zero for its own fleet");
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                    if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                Check(session.Progress.Level == 2 && session.Progress.ClearedFleets == 0 && session.Fleet.PendingPlan.CellCount == 2 &&
                    session.Fleet.PendingPlan.Colors.SequenceEqual(new[] { EnemyColor.Green }),
                    "Clearing the last scripted fleet advances once and reserves entry zero of the new level");
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Green && player.Combat.DisplayColor == session.Transition.Celebration.Color &&
                    player.Combat.CelebrationColor.HasValue, "A refill reserves the newly introduced color while displaying the upcoming celebration bar color");
                session.Tick(session.Transition.Celebration.PlaybackDuration * .25f);
                Check(player.Combat.DisplayColor == session.Transition.Celebration.Color, "Celebration colors follow the upcoming bar during the refill");
                session.Tick(100); session.Tick(100); grid.Formation.FinishFormationMotion();
                Check(grid.Model.Count == 2 && grid.Model.ColorCount(EnemyColor.Green) == 2 &&
                    !player.Combat.CelebrationColor.HasValue && player.Combat.Colors.ReadyColor == EnemyColor.Green,
                    "The next level starts with its first fleet and matching loaded color");
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnDisable", lifecycle).Invoke(session, null);
            });
        }
        private static void Empty(EnemyGrid grid)
        {
            foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
            { grid.Unregister(enemy); UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
        }
        private static void CheckFleetProgression(LevelCatalog catalog)
        {
            var progress = new RunProgress { LevelCatalog = catalog };
            progress.Reset();
            Check(progress.LevelCatalog != null && progress.FleetsToClear == 2 && progress.ClearedFleets == 0 &&
                progress.ActiveLevelProgressFraction == 0, "Level progress starts at zero of its scripted fleet count");
            progress.RegisterClear(1000, false, 6000);
            Check(progress.Level == 1 && progress.EnemiesCleared == 1000 && progress.ClearedFleets == 0 &&
                progress.ActiveLevelProgressFraction == 0,
                "Enemy defeats and score multipliers cannot advance or bank a scripted level");
            Check(progress.RegisterClear(1, true) == 1210 && progress.Level == 1 && progress.ClearedFleets == 1 &&
                progress.ActiveLevelProgressFraction == .5f, "The first full clear completes one fleet and keeps the current level");
            progress.RegisterClear(1000, false);
            Check(progress.Level == 1 && progress.ClearedFleets == 1 && progress.ActiveLevelProgressFraction == .5f,
                "Additional enemies within the next round do not consume another scripted fleet");
            long score = progress.Score;
            Check(progress.RegisterClear(0, true) == 0 && progress.Score == score && progress.ClearedFleets == 1,
                "Duplicate empty clears cannot advance the sequence or award another bonus");
            Check(progress.RegisterClear(1, true) == 1210 && progress.Level == 2 && progress.ClearedFleets == 0 &&
                progress.FleetsToClear == 1 && progress.ActiveLevelProgressFraction == 0 && progress.EnemiesCleared == 2002,
                "The last fleet advances exactly one level, resets fleet progress and preserves actual defeats");
            Check(progress.RegisterClear(1, true) == 1210 && progress.Level == 3 && progress.ClearedFleets == 0,
                "A one-fleet level advances on its first full clear and scores at the outgoing level");
            progress.RegisterClear(1, true);
            Check(progress.Level == 4 && progress.FleetsToClear == 1, "Levels beyond the map repeat the final fleet sequence");
            progress.Reset(1);
            progress.RegisterClear(1, true);
            progress.Reset(1);
            Check(progress.ClearedFleets == 0 && progress.FleetsToClear == 2 && progress.EnemiesCleared == 0 && progress.Score == 0,
                "Restart clears fleet completion, defeats and score");
            progress.Reset(99);
            Check(progress.Level == 99 && progress.FleetsToClear == 384 && progress.ClearedFleets == 0 && progress.EnemiesCleared == 0,
                "Starting at a later level begins with its first fleet and no fabricated defeats");
            progress.LevelCatalog = null; progress.Reset(2);
            Check(progress.LevelCatalog == null && progress.EnemiesCleared == 0 && progress.FleetsToClear == RunProgress.FleetsPerLevel,
                "Development fixtures also start with completed-fleet progression");
        }

        public static void RunBackgroundArtworkChecks()
        {
            var catalog = LevelCatalog.Parse(File.ReadAllText(LevelCatalog.FilePath));
            for (int level = 1; level <= 6; level++)
            {
                var image = catalog.ForLevel(level).backgroundImage;
                Check(image != null && image.name == $"bg-level-{level}" && image.rect.size == new Vector2(1080, 1920),
                    $"Background {level} uses the centered portrait screen");
                if (level < 3 || level > 5) continue;
                var zoom = Resources.Load<Sprite>(image.name + "-transition");
                Check(zoom != null && zoom.rect.size == new Vector2(2160, 3000) &&
                    zoom.pivot == zoom.rect.size * .5f && zoom.pixelsPerUnit == image.pixelsPerUnit,
                    $"Background {level} has aligned transition margins");
            }
            foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(1206, 2622) })
            {
                var root = new GameObject("Authored background camera", typeof(Camera), typeof(GameplayFraming));
                var sessionRoot = new GameObject("Authored background session", typeof(EnemyGrid),
                    typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
                var background = new GameObject("Authored background screen", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                try
                {
                    var camera = root.GetComponent<Camera>();
                    camera.orthographic = true;
                    camera.aspect = screen.x / screen.y;
                    GameplayFraming.ForceIphoneNotchOffsetForTests = screen.x == 1206;
                    var session = sessionRoot.AddComponent<GameSession>();
                    session.LevelCatalog = catalog;
                    typeof(GameSession).GetProperty("State").SetValue(session, GameSession.RunState.Playing);
                    session.Progress.Reset(1);
                    var framing = root.GetComponent<GameplayFraming>();
                    framing.SetSession(session);
                    framing.Background.SetBackground(background);
                    for (int runLevel = 1; runLevel <= 13; runLevel++)
                    {
                        int level = (runLevel - 1) % 6 + 1;
                        framing.Background.Tick(0);
                        Check(framing.Background.DisplayedBackgroundIndex == level - 1 &&
                            (runLevel == 1 || framing.Background.LevelTransitionRemaining > 0),
                            "Each background change, including the wrap, starts its transition");
                        if (level == 4 || level == 5)
                        {
                            framing.Background.Tick(GameplayBackground.BackgroundScrollSeconds * .5f);
                            Check(background.sprite.name == $"bg-level-{level}-transition" && background.enabled,
                                "Planet zoom uses the expanded artwork");
                        }
                        framing.Background.Tick(GameplayBackground.BackgroundScrollSeconds);
                        var image = catalog.ForLevel(level).backgroundImage;
                        Check(background.enabled && background.sprite == image &&
                            Vector2.Distance(background.bounds.center, camera.transform.position) < .0001f,
                            $"Background {level} settles on the centered portrait screen");
                        Check(background.bounds.size.x <= 2 * PlayerMovement.HalfWidth &&
                            background.bounds.size.y <= 2 * PlayfieldFrame.OuterTopY,
                            "Resting art retains the gameplay frame dimensions");
                        for (int remaining = session.Progress.FleetsToClear; remaining > 0; remaining--)
                            session.Progress.RegisterClear(1, true);
                    }
                    session.Progress.Reset(99);
                    framing.Background.Tick(0);
                    Check(background.sprite == catalog.ForLevel(1).backgroundImage &&
                        framing.Background.DisplayedBackgroundIndex == 0 && framing.Background.LevelTransitionRemaining == 0,
                        "Restarting at a later gameplay level begins with the first background");
                }
                finally
                {
                    GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                    UnityEngine.Object.DestroyImmediate(root);
                    UnityEngine.Object.DestroyImmediate(background.gameObject);
                    UnityEngine.Object.DestroyImmediate(sessionRoot);
                }
            }
            Debug.Log("Looping authored screens and planet zoom margins passed desktop and simulated phone framing checks.");
        }

        private static void CheckBackground(LevelCatalog catalog, LevelDefinition first, LevelDefinition second)
        {
            var root = new GameObject("Level background camera", typeof(Camera), typeof(GameplayFraming));
            var background = new GameObject("Level background", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            var sessionRoot = new GameObject("Level background session", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            var texture = new Texture2D(16, 8);
            var image = Sprite.Create(texture, new Rect(0, 0, 16, 8), new Vector2(.1f, .8f), 8);
            try
            {
                var session = sessionRoot.AddComponent<GameSession>(); session.LevelCatalog = catalog;
                // This fixture validates gameplay art; a new session now starts in the main menu.
                typeof(GameSession).GetProperty("State").SetValue(session, GameSession.RunState.Playing);
                session.Progress.Reset(7);
                var framing = root.GetComponent<GameplayFraming>();
                var camera = root.GetComponent<Camera>(); camera.orthographic = true;
                framing.SetSession(session); framing.Background.SetBackground(background);
                first.backgroundImage = image;
                foreach (var screen in new[] { new Vector2(1920, 1080), new Vector2(540, 960), new Vector2(1206, 2622) })
                {
                    camera.aspect = screen.x / screen.y;
                    GameplayFraming.ForceIphoneNotchOffsetForTests = screen.x == 1206;
                    framing.Refresh();
                    framing.Background.Tick(5);
                    Check(background.enabled && background.sprite == image && background.color.a >= .72f &&
                        background.color.a <= 1 && background.sharedMaterial.shader.name == "CandyCruisers/StarColors",
                        "Configured gameplay image uses the current beat tint and star material");
                    var bounds = background.bounds;
                    Check(bounds.size.x <= 2 * PlayerMovement.HalfWidth + .0001f &&
                        bounds.size.y <= 2 * PlayfieldFrame.OuterTopY + .0001f &&
                        Vector2.Distance(bounds.center, camera.transform.position) < .0001f,
                        "Complete authored image fits inside the fixed gameplay frame with a custom pivot on desktop and phone");
                    var position = background.transform.position;
                    framing.Background.Tick(5);
                    Check(background.transform.position == position && background.transform.rotation == Quaternion.identity,
                        "Repeated updates do not drift or rotate configured art");
                }
                second.backgroundImage = Resources.Load<Sprite>("bg-level-2");
                for (int remaining = session.Progress.FleetsToClear; remaining > 0; remaining--)
                    session.Progress.RegisterClear(1, true);
                framing.Background.Tick(GameplayBackground.BackgroundScrollSeconds);
                Check(session.Progress.Level == 8 && framing.Background.DisplayedBackgroundIndex == 1 &&
                    background.sprite == second.backgroundImage, "Clearing a later starting level advances to the second background");
                var properties = new MaterialPropertyBlock();
                background.GetPropertyBlock(properties);
                var mask = Resources.Load<Texture2D>("bg-level-2-flash-mask");
                Check(mask != null && mask.width == 1080 && mask.height == 1920 && properties.GetTexture("_CloudFlashMask") == mask,
                    "Second background uses its cloud highlight mask even when the gameplay level is eight");
                session.Progress.Reset(99); framing.Background.Tick(0);
                Check(framing.Background.DisplayedBackgroundIndex == 0 && background.sprite == image,
                    "A new run at level 99 resets to the first background");
                second.backgroundImage = null;
                for (int remaining = session.Progress.FleetsToClear; remaining > 0; remaining--)
                    session.Progress.RegisterClear(1, true);
                framing.Background.Tick(0);
                Check(!background.enabled && camera.backgroundColor == Color.black, "An unassigned background restores black");
            }
            finally
            {
                first.backgroundImage = null;
                second.backgroundImage = null;
                GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(background.gameObject);
                UnityEngine.Object.DestroyImmediate(sessionRoot); UnityEngine.Object.DestroyImmediate(image); UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Level map check failed: " + message); }
    }
}
