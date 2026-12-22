using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class FleetLibraryChecks
    {
        private static JObject Fixture()
        {
            JObject Fleet(string row) => new JObject {
                ["possibleColors"] = new JArray("Red", "Blue", "Green"),
                ["initialFleet"] = new JArray(row), ["lineSpawns"] = new JArray(row)
            };
            return new JObject {
                ["schemaVersion"] = 4,
                ["fleetLibrary"] = new JObject { ["red"] = Fleet("r"), ["blue"] = Fleet("bb"), ["green"] = Fleet("ggg") },
                ["fleetSubsets"] = new JObject { ["first"] = new JArray("red", "blue"), ["second"] = new JArray("blue", "green") },
                ["levels"] = new JObject { ["1"] = new JObject {
                    ["backgroundImage"] = "", ["possibleSoundtrackTracks"] = new JArray(),
                    ["fleets"] = new JArray(new JObject { ["fleet"] = "red" },
                        new JObject { ["random"] = new JObject { ["count"] = 3,
                            ["fromSubsets"] = new JArray("first", "second"), ["allowRepeats"] = false } }, Fleet("rrrr"))
                } }
            };
        }

        [MenuItem("Candy Cruisers/Run Fleet Library Checks")]
        public static void Run()
        {
            var state = UnityEngine.Random.state;
            bool previousOverride = SpawnOverride.Enabled;
            try
            {
                SpawnOverride.Enabled = false;
                UnityEngine.Random.InitState(78436);
                float expectedNext = UnityEngine.Random.value;
                UnityEngine.Random.InitState(78436);
                var catalog = LevelCatalog.Parse(Fixture().ToString());
                catalog.ValidationErrors();
                Check(UnityEngine.Random.value == expectedNext, "Parsing and validation must not consume randomness");
                var level = catalog.levels[0];
                var orders = new HashSet<string>();
                for (int i = 0; i < 100; i++)
                {
                    var sequence = level.ResolveFleets();
                    Check(sequence.Length == 5 && sequence[0] == catalog.fleetLibrary["red"] && sequence[4].initialFleet[0] == "rrrr",
                        "Mixed references, random blocks and inline fleets preserve positions");
                    Check(sequence.Skip(1).Take(3).Distinct().Count() == 3, "Overlapping subsets are deduplicated before drawing without replacement");
                    orders.Add(string.Join(",", sequence.Select(f => f.initialFleet[0])));
                }
                Check(orders.Count == 6, "All permutations of the combined pool are reachable");
                Check(level.fleets[1] == catalog.fleetLibrary["red"], "Draws do not mutate the catalog");
                var repeated = Fixture();
                RandomBlock(repeated)["count"] = 8;
                RandomBlock(repeated).Property("allowRepeats").Remove();
                var repeatedLevel = LevelCatalog.Parse(repeated.ToString()).levels[0];
                Check(repeatedLevel.ResolveFleets().Length == 10, "Repeats default to enabled and allow counts larger than the pool");
                var progress = new RunProgress { LevelCatalog = catalog };
                progress.Reset();
                Check(progress.FleetsToClear == 5, "Random count expands into completion slots");
                for (int i = 0; i < 4; i++) progress.RegisterClear(1, true);
                Check(progress.Level == 1 && Mathf.Approximately(progress.ActiveLevelProgressFraction, .8f), "Progress counts each selected fleet");
                progress.RegisterClear(1, true);
                Check(progress.Level == 2 && progress.ClearedFleets == 0, "Last selected fleet advances exactly one level");
                CheckSpawner(catalog);
                CheckSpecialFleets();
                CheckSpecialLoop();
                CheckRandomSlots();
                CheckValidation();
                CheckSavedMap();
                Debug.Log("Fleet library checks passed: mixed exact/random sequences, subset unions, repeat policy, rerolls, reservations, progress, migration and validation.");
            }
            finally { SpawnOverride.Enabled = previousOverride; UnityEngine.Random.state = state; }
        }

        private static void CheckSpawner(LevelCatalog catalog)
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player); session.LevelCatalog = catalog;
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                void VerifyVisit(int seed)
                {
                    UnityEngine.Random.InitState(seed);
                    var expected = catalog.ForLevel(session.Progress.Level).ResolveFleets();
                    UnityEngine.Random.InitState(seed);
                    var plans = expected.Select(_ => spawner.PlanNextFleet()).ToArray();
                    Check(plans.All(p => p != null), "Every selected fleet produces a plan");
                    Check(plans.Select(p => p.Columns).SequenceEqual(expected.Select(f => f.initialFleet[0].Length)),
                        "Spawner retains the selected order despite per-fleet color randomness");
                    Check(plans[1].LineSpawns[0].Length == plans[1].Columns, "Selected fleet owns its incoming script");
                    var pending = plans[1].CopyCells();
                    spawner.ResetSequences();
                    Check(plans[1].CopyCells().SequenceEqual(pending), "Run resets cannot mutate an existing reservation");
                }
                VerifyVisit(91);
                VerifyVisit(139);
                session.Progress.Reset(2);
                VerifyVisit(701);
                session.Progress.Reset(99);
                VerifyVisit(812);

                var extended = Fixture();
                extended["additionalFleetEveryLevels"] = 1;
                extended["specialFleets"] = new JArray(new JObject {
                    ["relativeLevel"] = 1, ["slot"] = 5, ["fromSubset"] = "second", ["chancePercent"] = 100
                });
                session.LevelCatalog = LevelCatalog.Parse(extended.ToString());
                session.Progress.Reset(9);
                var visit = Enumerable.Range(1, 10).Select(_ => spawner.PlanNextFleet()).ToArray();
                Check(visit[4].Columns < 4 && visit[9].Columns == 4,
                    "A special replaces only its selected slot when the base sequence cycles");
            });
        }

        private static void CheckRandomSlots()
        {
            var root = Fixture();
            var rules = new JArray();
            root["specialFleets"] = rules;
            foreach (int level in new[] { 1, 2 })
            {
                rules.Add(new JObject { ["relativeLevel"] = level, ["slot"] = "random",
                    ["fromSubset"] = "second", ["chancePercent"] = 100 });
                rules.Add(new JObject { ["relativeLevel"] = level, ["slot"] = 2,
                    ["fromSubset"] = "first", ["chancePercent"] = 100 });
            }
            var catalog = LevelCatalog.Parse(root.ToString());
            var run = new RunProgress { LevelCatalog = catalog };
            run.Reset(9);
            var replacements = new Dictionary<int, FleetDefinition>();
            UnityEngine.Random.InitState(421);
            for (int level = 1; level <= 2; level++)
            {
                int count = run.FleetsToClear;
                var seen = new HashSet<int>();
                for (int visit = 0; visit < 500; visit++)
                {
                    catalog.ResolveSpecialFleets(run, replacements);
                    Check(replacements.Count == 2 && replacements.ContainsKey(2), "Random slots preserve fixed reservations");
                    seen.UnionWith(replacements.Keys);
                }
                Check(seen.SetEquals(Enumerable.Range(1, count)), "Random slots span the full current target");
                for (int i = 0; i < count; i++) run.RegisterClear(1, true);
            }
        }

        private static void CheckSpecialLoop()
        {
            var root = Fixture();
            root["levels"]["S"] = new JObject {
                ["backgroundImage"] = "", ["possibleSoundtrackTracks"] = new JArray()
            };
            root["specialFleets"] = new JArray(
                new JObject { ["relativeLevel"] = 1, ["slot"] = 1, ["fromSubset"] = "first", ["chancePercent"] = 0 },
                new JObject { ["relativeLevel"] = 3, ["slot"] = 1, ["fromSubset"] = "second", ["chancePercent"] = 1,
                    ["minScore"] = 50000 });
            var catalog = LevelCatalog.Parse(root.ToString());
            Check(catalog.specialLoopLevel.fleets.Length == 3, "Level S merges overlapping pools without duplicates");
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                session.LevelCatalog = catalog;
                session.Progress.Reset(RunProgress.SpecialLoopLevel);
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var orders = new HashSet<string>();
                UnityEngine.Random.InitState(221);
                for (int loop = 0; loop < 20; loop++)
                {
                    var widths = Enumerable.Range(0, 3).Select(_ => spawner.PlanNextFleet().Columns).ToArray();
                    Check(widths.OrderBy(w => w).SequenceEqual(new[] { 1, 2, 3 }),
                        "Level S reserves each special once per loop regardless of entry conditions");
                    orders.Add(string.Join(",", widths));
                }
                Check(orders.Count > 1, "Level S reshuffles after completing a loop");
            });
        }

        private static void CheckSpecialFleets()
        {
            var root = Fixture();
            var rule = new JObject {
                ["relativeLevel"] = 1, ["slot"] = 5, ["fromSubset"] = "second",
                ["chancePercent"] = 100, ["beforeSeconds"] = 180
            };
            root["specialFleets"] = new JArray(rule);
            var replacements = new Dictionary<int, FleetDefinition>();

            bool Selected(int start, int destination, double seconds = 0)
            {
                var catalog = LevelCatalog.Parse(root.ToString());
                var run = new RunProgress { LevelCatalog = catalog };
                run.Reset(start);
                while (run.Level < destination)
                {
                    run.RegisterClear(1, true, roundSeconds: seconds);
                }
                run.RegisterClear(1, false, roundSeconds: 200);
                catalog.ResolveSpecialFleets(run, replacements);
                Check(catalog.ForLevel(destination).fleets[4].initialFleet[0] == "rrrr", "Special preserves catalog");
                return replacements.TryGetValue((int)rule["slot"], out var fleet) &&
                    (fleet == catalog.fleetLibrary["blue"] || fleet == catalog.fleetLibrary["green"]);
            }

            for (int start = 1; start <= 4; start++)
            {
                Check(!Selected(start, 4) && Selected(start, 5) && !Selected(start, 6),
                    "Tutorial levels neither receive specials nor consume relative levels");
            }
            Check(Selected(5, 5) && Selected(9, 9) && Selected(99, 99), "Direct starts use relative level one");
            Check(Selected(3, 5, 179.99) && !Selected(3, 5, 180), "Strict run clock cutoff at entry");
            rule["relativeLevel"] = 2;
            rule["slot"] = 4;
            Check(!Selected(9, 9) && Selected(9, 10) && Selected(1, 6), "Second eligible level follows the first");
            rule["minScore"] = 19280;
            Check(Selected(5, 6), "Entry score includes the last clear bonus");
            rule["minScore"] = 19281;
            Check(!Selected(5, 6), "Later points cannot change eligibility");
            rule.Remove("minScore");
            rule["chancePercent"] = 0;
            Check(!Selected(9, 10), "Zero chance disables a rule");
        }

        private static JObject RandomBlock(JObject root) => (JObject)root["levels"]["1"]["fleets"][1]["random"];
        private static void CheckValidation()
        {
            void InvalidSpecial(string field, JToken value, string expected)
            {
                Invalid(r => {
                    var rule = new JObject { ["relativeLevel"] = 1, ["slot"] = 1, ["fromSubset"] = "first", ["chancePercent"] = 50 };
                    rule[field] = value;
                    r["specialFleets"] = new JArray(rule);
                }, expected);
            }
            Invalid(r => r["levels"]["S"] = new JObject {
                ["backgroundImage"] = "", ["possibleSoundtrackTracks"] = new JArray()
            }, "Level S needs at least one map");
            InvalidSpecial("chancePercent", 101, "between 0 and 100");
            InvalidSpecial("slot", "middle", "must be an integer");
            InvalidSpecial("slot", 9, "exceeds the fleet count");
            InvalidSpecial("fromSubset", "absent", "existing subset");
            InvalidSpecial("beforeSeconds", 0, "must be positive");
            InvalidSpecial("minScore", -1, "nonnegative");
            InvalidSpecial("relativeLevel", 0, "positive level");
            InvalidSpecial("typo", 1, "Unknown setting");
            Invalid(r => r["additionalFleetEveryLevels"] = 0, "must be positive");
            Invalid(r => r["additionalFleetEveryLevels"] = -1, "must be positive");
            Invalid(r => r["additionalFleetEveryLevels"] = 1.5, "must be an integer");
            Invalid(r => r["fleetLibrary"] = JValue.CreateNull(), "fleetLibrary must be an object");
            Invalid(r => r["fleetSubsets"] = JValue.CreateNull(), "fleetSubsets must be an object");
            Invalid(r => r["fleetLibrary"]["red"]["initialFleet"] = new JArray("q"), "unknown character");
            Invalid(r => ((JObject)r["fleetLibrary"]).Add("unused", new JObject()), "possibleColors");
            Invalid(r => r["fleetSubsets"]["first"] = new JArray(), "nonempty");
            Invalid(r => r["fleetSubsets"]["first"] = new JArray("missing"), "unknown fleet");
            Invalid(r => r["fleetSubsets"]["first"] = new JArray("red", "red"), "duplicate fleet");
            Invalid(r => r["levels"]["1"]["fleets"][0]["fleet"] = "missing", "unknown fleet");
            Invalid(r => r["levels"]["1"]["fleets"][0]["fleet"] = 2, "must be a string");
            Invalid(r => r["levels"]["1"]["fleets"][0]["extra"] = true, "Unknown setting");
            Invalid(r => RandomBlock(r)["fromSubsets"] = new JArray("missing"), "unknown subset");
            Invalid(r => RandomBlock(r)["fromSubsets"] = new JArray(), "at least one candidate");
            Invalid(r => RandomBlock(r)["count"] = 0, "must be positive");
            Invalid(r => RandomBlock(r)["count"] = -1, "must be positive");
            Invalid(r => RandomBlock(r)["count"] = 1.5, "must be an integer");
            Invalid(r => RandomBlock(r)["count"] = 4, "exceeds available");
            Invalid(r => RandomBlock(r)["allowRepeats"] = "false", "must be a boolean");
            Invalid(r => RandomBlock(r)["extra"] = true, "Unknown setting");
            Invalid(r => r["levels"]["1"]["fleets"][1]["random"] = JValue.CreateNull(), "must be an object");
            Invalid(r => r["schemaVersion"] = 3, "Unknown setting");
            try
            {
                LevelCatalog.Parse(Fixture().ToString().Replace("\"red\": {", "\"red\": {}, \"red\": {"));
                throw new Exception("Duplicate library keys accepted");
            }
            catch (FormatException) { }
            Check(LevelCatalog.Parse(LevelProgressionChecks.FixtureJson).levels[0].fleets.Length == 2, "Version 3 remains supported");
        }

        private static void CheckSavedMap()
        {
            var root = JObject.Parse(File.ReadAllText(LevelCatalog.FilePath));
            var saved = LevelCatalog.Parse(root.ToString());
            Check(saved.fleetLibrary.Count > 0, "The shipped map has a shared fleet library");
            foreach (var entry in ((JObject)root["levels"]).Properties())
            {
                if (entry.Name == "S")
                {
                    var maps = ((JArray)root["specialFleets"]).SelectMany(rule =>
                        saved.fleetSubsets[rule["fromSubset"].Value<string>()]).Distinct().Select(id => saved.fleetLibrary[id]);
                    var loop = saved.specialLoopLevel.ResolveFleets();
                    Check(loop.Length == maps.Count() && new HashSet<FleetDefinition>(loop).SetEquals(maps),
                        "The saved S loop contains every distinct special map once");
                    continue;
                }
                int number = int.Parse(entry.Name);
                var level = saved.ForLevel(number);
                string subset = number > 10 ? "level-10" : "level-" + entry.Name.ToLowerInvariant();
                var ids = saved.fleetSubsets[subset];
                bool random = number >= 5;
                Check(level.fleets.Length == 5 + (number - 1) / 2,
                    "The saved level uses the requested paired fleet count for " + entry.Name);
                var sequence = level.ResolveFleets();
                if (random)
                {
                    bool repeats = RandomEntry(entry.Value)["allowRepeats"].Value<bool>();
                    Check(sequence.All(fleet => ids.Any(id => saved.fleetLibrary[id] == fleet)) &&
                        (repeats || sequence.Distinct().Count() == sequence.Length) && repeats == (sequence.Length > ids.Length),
                        "Later levels use their existing pools, allowing repeats when the required count exceeds the pool");
                }
                else Check(sequence.SequenceEqual(ids.Select(id => saved.fleetLibrary[id])), "Exact authored order through level 4");
            }
        }
        private static JToken RandomEntry(JToken level) => level["fleets"][0]["random"];
        private static void Invalid(Action<JObject> change, string expected)
        {
            var root = Fixture(); change(root);
            try { LevelCatalog.Parse(root.ToString()); throw new Exception("Invalid fleet library accepted: " + expected); }
            catch (FormatException error) { Check(error.Message.Contains(expected), "Expected " + expected + ", got " + error.Message); }
        }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Fleet library: " + message); }
    }
}
