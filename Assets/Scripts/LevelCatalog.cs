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
        public LevelDefinition developmentLevel;
        public LevelDefinition[] levels = Array.Empty<LevelDefinition>();
        public LevelDefinition ForLevel(int number) => number == RunProgress.DevelopmentLevel ? developmentLevel : number < 1 || levels == null || levels.Length == 0 ? null :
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
            if (developmentLevel != null)
                foreach (string error in developmentLevel.ValidationErrors()) errors.Add("Level D: " + error);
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
                else Fields(root, "schemaVersion", "fleetLibrary", "fleetSubsets", "levels", "additionalFleetEveryLevels");
                if (!(root["levels"] is JObject entries) || entries.Count == 0) throw new FormatException("levels must be an object containing level 1.");
                var catalog = new LevelCatalog { levels = new LevelDefinition[entries.Count - (entries.Property("D") != null ? 1 : 0)] };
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
                    bool development = entry.Name == "D";
                    int number = RunProgress.DevelopmentLevel;
                    if (!development && (!int.TryParse(entry.Name, out number) || number < 1 || number > catalog.levels.Length || entry.Name != number.ToString()))
                        throw new FormatException("Level keys must be D or consecutive numbers starting at 1.");
                    if (!(entry.Value is JObject data)) throw new FormatException("Level " + number + " must be an object.");
                    Fields(data, "backgroundImage", "possibleSoundtrackTracks", "fleets");
                    var level = new LevelDefinition {
                        possibleSoundtrackTracks = Strings(data, "possibleSoundtrackTracks")
                    };
                    catalog.ReadFleets(data, level, version);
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
                    if (development) catalog.developmentLevel = level;
                    else catalog.levels[number - 1] = level;
                }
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
