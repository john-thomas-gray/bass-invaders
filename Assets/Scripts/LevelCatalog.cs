using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace CandyCruisers
{
    // The JSON file is the authoring source; this is its in-memory representation.
    public sealed class LevelCatalog
    {
        public const string FilePath = "Assets/Resources/LevelMap.json";
        public readonly Dictionary<string, FleetDefinition> fleetLibrary = new Dictionary<string, FleetDefinition>(StringComparer.Ordinal);
        public readonly Dictionary<string, string[]> fleetSubsets = new Dictionary<string, string[]>(StringComparer.Ordinal);
        public int additionalFleetEveryLevels;
        public LevelDefinition specialLoopLevel;
        public LevelDefinition[] levels = Array.Empty<LevelDefinition>();
        public LevelDefinition ForLevel(int number) => number == RunProgress.SpecialLoopLevel ? specialLoopLevel : number < 1 || levels == null || levels.Length == 0 ? null :
            levels[Math.Min(number, levels.Length) - 1];

        public int FleetCountForLevel(int number)
        {
            int count = Math.Max(1, ForLevel(number)?.fleets?.Length ?? 1);
            if (additionalFleetEveryLevels <= 0 || levels == null || number <= levels.Length) return count;
            long extra = (number - 1L) / additionalFleetEveryLevels - (levels.Length - 1L) / additionalFleetEveryLevels;
            return (int)Math.Min(int.MaxValue, count + extra);
        }

        public List<string> ValidationErrors()
        {
            var errors = new List<string>();
            if (additionalFleetEveryLevels < 0) errors.Add("additionalFleetEveryLevels cannot be negative.");
            if (specialLoopLevel != null)
                foreach (string error in specialLoopLevel.ValidationErrors()) errors.Add("Level S: " + error);
            if (levels == null || levels.Length == 0) errors.Add("The level map needs level 1.");
            else for (int index = 0; index < levels.Length; index++)
            {
                if (levels[index] == null) { errors.Add("Assign settings to Level " + (index + 1) + "."); continue; }
                foreach (string error in levels[index].ValidationErrors()) errors.Add("Level " + (index + 1) + ": " + error);
            }
            return errors;
        }

        public static LevelCatalog Load(TextAsset asset)
        {
#if UNITY_EDITOR
            string path = UnityEditor.AssetDatabase.GetAssetPath(asset);
            if (!string.IsNullOrEmpty(path) && File.Exists(path)) return Parse(File.ReadAllText(path));
#endif
            return Parse(asset.text);
        }

        public static LevelCatalog Parse(string json)
        {
            try
            {
                var root = JObject.Parse(json, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                int version = Integer(root, "schemaVersion");
                if (version != 3 && version != 4) throw new FormatException("schemaVersion must be 3 or 4.");
                if (version == 3) Fields(root, "schemaVersion", "levels");
                else Fields(root, "schemaVersion", "fleetLibrary", "fleetSubsets", "levels", "additionalFleetEveryLevels", "specialFleets");
                if (!(root["levels"] is JObject entries) || entries.Count == 0) throw new FormatException("levels must be an object containing level 1.");
                var catalog = new LevelCatalog { levels = new LevelDefinition[entries.Count - (entries.Property("S") != null ? 1 : 0)] };
                if (version == 4)
                {
                    catalog.ReadLibrary(root);
                    if (root.Property("additionalFleetEveryLevels") != null)
                    {
                        catalog.additionalFleetEveryLevels = Integer(root, "additionalFleetEveryLevels");
                        if (catalog.additionalFleetEveryLevels <= 0) throw new FormatException("additionalFleetEveryLevels must be positive.");
                    }
                }
                foreach (var entry in entries.Properties())
                {
                    bool specialLoop = entry.Name == "S";
                    int number = RunProgress.SpecialLoopLevel;
                    if (!specialLoop && (!int.TryParse(entry.Name, out number) || number < 1 || number > catalog.levels.Length || entry.Name != number.ToString()))
                        throw new FormatException("Level keys must be S or consecutive numbers starting at 1.");
                    if (!(entry.Value is JObject data)) throw new FormatException("Level " + number + " must be an object.");
                    if (specialLoop) Fields(data, "backgroundImage", "possibleSoundtrackTracks");
                    else Fields(data, "backgroundImage", "possibleSoundtrackTracks", "fleets");
                    var level = new LevelDefinition {
                        possibleSoundtrackTracks = Strings(data, "possibleSoundtrackTracks")
                    };
                    if (!specialLoop) catalog.ReadFleets(data, level, version);
                    if (data.Property("backgroundImage") == null) throw new FormatException(data.Path + ".backgroundImage is required.");
                    var background = data["backgroundImage"];
                    if (background != null && background.Type != JTokenType.String && background.Type != JTokenType.Null)
                        throw new FormatException("backgroundImage must be a resource name or an empty string.");
                    string image = background?.Value<string>();
                    if (!string.IsNullOrEmpty(image))
                    {
                        level.backgroundImage = Resources.Load<Sprite>(image);
                        if (level.backgroundImage == null) throw new FormatException("Level " + number + ": background sprite '" + image + "' was not found under Resources.");
                    }
                    if (specialLoop) catalog.specialLoopLevel = level;
                    else catalog.levels[number - 1] = level;
                }
                if (root.Property("specialFleets") != null) catalog.ReadSpecialFleets(root);
                if (catalog.specialLoopLevel != null) catalog.BuildSpecialLoop();
                var errors = catalog.ValidationErrors();
                if (errors.Count > 0) throw new FormatException(string.Join("\n", errors));
                return catalog;
            }
            catch (Exception error) when (error is JsonException || error is FormatException || error is OverflowException)
            { throw new FormatException("LevelMap.json: " + error.Message, error); }
        }

        private static void Fields(JObject data, params string[] allowed)
        {
            foreach (var property in data.Properties())
                if (Array.IndexOf(allowed, property.Name) < 0) throw new FormatException("Unknown setting '" + property.Path + "'.");
        }
        private static int Integer(JObject data, string name)
        {
            if (data[name]?.Type != JTokenType.Integer) throw new FormatException(name + " must be an integer.");
            return data[name].Value<int>();
        }
        private static string[] Strings(JObject data, string name)
        {
            if (!(data[name] is JArray array)) throw new FormatException(data.Path + "." + name + " must be a list of strings.");
            var result = new string[array.Count];
            for (int i = 0; i < result.Length; i++)
            {
                if (array[i].Type != JTokenType.String) throw new FormatException(data.Path + "." + name + "[" + i + "] must be a string.");
                result[i] = array[i].Value<string>();
            }
            return result;
        }
        private static FleetDefinition Fleet(JObject entry)
        {
            Fields(entry, "possibleColors", "requiredColors", "initialFleet", "lineSpawns", "rowShapes");
            return new FleetDefinition
            {
                rowShapes = entry.Property("rowShapes") == null ? Array.Empty<string>() : Strings(entry, "rowShapes"),
                possibleColors = Colors(entry, "possibleColors"),
                requiredColors = entry.Property("requiredColors") == null ? Array.Empty<EnemyColor>() : Colors(entry, "requiredColors"),
                initialFleet = Strings(entry, "initialFleet"),
                lineSpawns = Strings(entry, "lineSpawns")
            };
        }

        private FleetDefinition Reference(string id, string path)
        {
            if (string.IsNullOrWhiteSpace(id) || !fleetLibrary.TryGetValue(id, out var fleet))
                throw new FormatException(path + " references unknown fleet '" + id + "'.");
            return fleet;
        }

        private void ReadLibrary(JObject root)
        {
            if (!(root["fleetLibrary"] is JObject library)) throw new FormatException("fleetLibrary must be an object of named fleets.");
            foreach (var item in library.Properties())
            {
                if (string.IsNullOrWhiteSpace(item.Name) || !(item.Value is JObject data))
                    throw new FormatException(item.Path + " must be a named fleet object.");
                var fleet = Fleet(data);
                var errors = fleet.ValidationErrors();
                if (errors.Count > 0) throw new FormatException(item.Path + ": " + string.Join(" ", errors));
                fleetLibrary.Add(item.Name, fleet);
            }
            if (!(root["fleetSubsets"] is JObject subsets)) throw new FormatException("fleetSubsets must be an object of named fleet lists.");
            foreach (var item in subsets.Properties())
            {
                var ids = Strings(subsets, item.Name);
                if (string.IsNullOrWhiteSpace(item.Name) || ids.Length == 0)
                    throw new FormatException(item.Path + " must be a named, nonempty fleet list.");
                var unique = new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in ids)
                {
                    Reference(id, item.Path);
                    if (!unique.Add(id)) throw new FormatException(item.Path + " contains duplicate fleet '" + id + "'.");
                }
                fleetSubsets.Add(item.Name, ids);
            }
        }

        private void ReadFleets(JObject data, LevelDefinition level, int version)
        {
            string name = data.Path + ".fleets";
            if (!(data["fleets"] is JArray entries)) throw new FormatException(name + " must be a list of fleet objects.");
            var fleets = new List<FleetDefinition>();
            foreach (var token in entries)
            {
                if (!(token is JObject entry)) throw new FormatException(token.Path + " must be a fleet object.");
                if (version == 4 && entry.Property("fleet") != null)
                {
                    Fields(entry, "fleet");
                    if (entry["fleet"].Type != JTokenType.String) throw new FormatException(entry.Path + ".fleet must be a string.");
                    fleets.Add(Reference(entry["fleet"].Value<string>(), entry.Path));
                }
                else if (version == 4 && entry.Property("random") != null)
                {
                    Fields(entry, "random");
                    if (!(entry["random"] is JObject random)) throw new FormatException(entry.Path + ".random must be an object.");
                    Fields(random, "count", "fromSubsets", "allowRepeats");
                    int count = Integer(random, "count");
                    if (count < 1) throw new FormatException(random.Path + ".count must be positive.");
                    bool repeats = true;
                    if (random.Property("allowRepeats") != null)
                    {
                        if (random["allowRepeats"].Type != JTokenType.Boolean) throw new FormatException(random.Path + ".allowRepeats must be a boolean.");
                        repeats = random["allowRepeats"].Value<bool>();
                    }
                    var candidates = new List<FleetDefinition>();
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (string subset in Strings(random, "fromSubsets"))
                    {
                        if (!fleetSubsets.TryGetValue(subset, out var ids)) throw new FormatException(random.Path + " references unknown subset '" + subset + "'.");
                        foreach (string id in ids)
                            if (seen.Add(id)) candidates.Add(fleetLibrary[id]);
                    }
                    if (candidates.Count == 0) throw new FormatException(random.Path + " needs at least one candidate fleet.");
                    if (!repeats && count > candidates.Count) throw new FormatException(random.Path + ".count exceeds available fleets with allowRepeats false.");
                    level.RandomSelections.Add(new LevelDefinition.RandomSelection(fleets.Count, count, candidates.ToArray(), repeats));
                    // Reserve progress slots without drawing randomness while parsing or validating.
                    for (int i = 0; i < count; i++) fleets.Add(candidates[0]);
                }
                else fleets.Add(Fleet(entry));
            }
            level.fleets = fleets.ToArray();
        }
        private static double Number(JObject data, string name)
        {
            var token = data[name];
            if (token?.Type != JTokenType.Integer && token?.Type != JTokenType.Float)
                throw new FormatException(data.Path + "." + name + " must be a number.");
            double value = token.Value<double>();
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new FormatException(token.Path + " must be finite.");
            return value;
        }

        private sealed class SpecialSelection
        {
            internal int RelativeLevel;
            internal int? Slot;
            internal double ChancePercent, BeforeSeconds;
            internal long MinScore;
            internal FleetDefinition[] Candidates;
        }

        private readonly List<SpecialSelection> specialSelections = new List<SpecialSelection>();

        // Index replacements by absolute fleet slot so extended levels repeat only their base sequence.
        public void ResolveSpecialFleets(RunProgress run, Dictionary<int, FleetDefinition> replacements)
        {
            replacements.Clear();
            int relativeLevel = run.RelativeSpecialLevel;
            if (relativeLevel == 0) return;
            foreach (var rule in specialSelections)
            {
                if (rule.RelativeLevel != relativeLevel || run.LevelEntrySeconds >= rule.BeforeSeconds ||
                    run.LevelEntryScore < rule.MinScore || rule.ChancePercent <= 0) continue;
                if (rule.ChancePercent < 100 && UnityEngine.Random.value >= rule.ChancePercent / 100) continue;
                int slot = rule.Slot ?? PickFreeSlot(run.FleetsToClear, replacements);
                replacements.Add(slot, rule.Candidates[UnityEngine.Random.Range(0, rule.Candidates.Length)]);
            }
        }

        private static int PickFreeSlot(int count, Dictionary<int, FleetDefinition> replacements)
        {
            int rank = UnityEngine.Random.Range(0, count - replacements.Count);
            if (replacements.Count == 0) return rank + 1;
            for (int slot = 1; ; slot++)
                if (!replacements.ContainsKey(slot) && rank-- == 0) return slot;
        }

        private void ReadSpecialFleets(JObject data)
        {
            if (!(data["specialFleets"] is JArray rules))
                throw new FormatException("specialFleets must be a list.");
            var slots = new HashSet<(int, int)>();
            var ruleCounts = new Dictionary<int, int>();
            var randomSlots = new List<SpecialSelection>();
            foreach (var token in rules)
            {
                if (!(token is JObject rule)) throw new FormatException(token.Path + " must be an object.");
                Fields(rule, "relativeLevel", "slot", "fromSubset", "chancePercent", "beforeSeconds", "minScore");
                int relativeLevel = Integer(rule, "relativeLevel");
                if (relativeLevel < 1 || relativeLevel > int.MaxValue - RunProgress.FirstSpecialLevel + 1)
                    throw new FormatException(rule.Path + ".relativeLevel must be a reachable positive level.");
                int? slot = rule["slot"]?.Type == JTokenType.String && rule["slot"].Value<string>() == "random"
                    ? (int?)null : Integer(rule, "slot");
                if (slot.HasValue && (slot.Value < 1 || !slots.Add((relativeLevel, slot.Value))))
                    throw new FormatException(rule.Path + ".slot must be positive and unique within its relative level.");
                // A relative slot must exist even on the shortest eligible run.
                int guaranteedSlots = RunProgress.FleetsPerLevel * (relativeLevel == 1 ? 2 : 1);
                ruleCounts.TryGetValue(relativeLevel, out int count);
                ruleCounts[relativeLevel] = count + 1;
                if (count >= guaranteedSlots)
                    throw new FormatException(rule.Path + " has more rules than available fleet slots.");
                if (slot > guaranteedSlots)
                    throw new FormatException(rule.Path + ".slot exceeds the fleet count on relative level " + relativeLevel + ".");
                if (rule["fromSubset"]?.Type != JTokenType.String ||
                    !fleetSubsets.TryGetValue(rule["fromSubset"].Value<string>(), out var ids))
                    throw new FormatException(rule.Path + ".fromSubset must name an existing subset.");
                var selection = new SpecialSelection {
                    RelativeLevel = relativeLevel, Slot = slot, Candidates = Array.ConvertAll(ids, id => fleetLibrary[id]),
                    ChancePercent = Number(rule, "chancePercent"),
                    BeforeSeconds = rule["beforeSeconds"] == null ? double.PositiveInfinity : Number(rule, "beforeSeconds")
                };
                if (selection.ChancePercent < 0 || selection.ChancePercent > 100)
                    throw new FormatException(rule.Path + ".chancePercent must be between 0 and 100.");
                if (selection.BeforeSeconds <= 0) throw new FormatException(rule.Path + ".beforeSeconds must be positive.");
                if (rule["minScore"] != null)
                {
                    if (rule["minScore"].Type != JTokenType.Integer || rule["minScore"].Value<long>() < 0)
                        throw new FormatException(rule.Path + ".minScore must be a nonnegative integer.");
                    selection.MinScore = rule["minScore"].Value<long>();
                }
                if (slot.HasValue) specialSelections.Add(selection);
                else randomSlots.Add(selection);
            }
            // Successful fixed rules reserve their slots before random rules draw.
            specialSelections.AddRange(randomSlots);
        }

        private void BuildSpecialLoop()
        {
            // Include each library map once even when several rules reference it.
            var seen = new HashSet<FleetDefinition>();
            var maps = new List<FleetDefinition>();
            foreach (var rule in specialSelections)
                foreach (var fleet in rule.Candidates)
                    if (seen.Add(fleet)) maps.Add(fleet);
            if (maps.Count == 0) throw new FormatException("Level S needs at least one map in specialFleets.");
            specialLoopLevel.fleets = maps.ToArray();
            specialLoopLevel.RandomSelections.Add(new LevelDefinition.RandomSelection(
                0, maps.Count, specialLoopLevel.fleets, false));
        }

        private static EnemyColor[] Colors(JObject data, string name)
        {
            var names = Strings(data, name); var result = new EnemyColor[names.Length];
            for (int i = 0; i < names.Length; i++)
                if (!Enum.TryParse(names[i], true, out result[i]) || !Enum.IsDefined(typeof(EnemyColor), result[i]) ||
                    !string.Equals(names[i], result[i].ToString(), StringComparison.OrdinalIgnoreCase))
                    throw new FormatException(name + " contains unknown color '" + names[i] + "'.");
            return result;
        }
    }
}
