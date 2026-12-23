using System;
using System.Collections.Generic;
using System.Linq;

namespace CandyCruisers
{
    public static class SpawnScript
    {
        // Development fixtures and Spawn Overrides use the same row-shape decoder
        // as the level map, with their own palette and dimensions.
        public static bool IsDevelopmentColorUnlocked(EnemyColor color, int level) =>
            level >= (color == EnemyColor.Green ? 2 : color == EnemyColor.Yellow ? 4 :
                color == EnemyColor.Purple ? 6 : color == EnemyColor.Orange ? 9 : 1);

        public static int DevelopmentRowWidth(int level) =>
            level >= RunProgress.WideRowsStartLevel ? RunProgress.WideRowWidth : RunProgress.StandardRowWidth;

        public static int DevelopmentBatchRows(int level) =>
            level >= 5 ? level == 5 || level == 7 ? 5 : 6 :
            level <= 2 ? 2 : level == 3 ? 3 : 5;

        public static int DevelopmentBatchSize(int level) =>
            DevelopmentBatchRows(level) * DevelopmentRowWidth(level);

        internal static EnemyColor[] DevelopmentOpening(List<EnemyColor> colors)
        {
            if (colors.Count == 2 && colors.Contains(EnemyColor.Red) && colors.Contains(EnemyColor.Blue))
                return Decode("bbrbb/rrbrr", null).Select(cell => cell.Value).ToArray();
            return DevelopmentBatch(colors, 2, RunProgress.StandardRowWidth);
        }

        internal static EnemyColor[] DevelopmentBatch(List<EnemyColor> colors, int rows, int width)
        {
            if (rows < 1 || rows > GridModel.Rows || colors.Count == 0) return null;
            var ordinary = colors.Where(color => color != EnemyColor.Orange).ToList();
            if (ordinary.Count == 0)
                return Enumerable.Repeat(EnemyColor.Orange, rows * width).ToArray();
            int orangeRow = colors.Contains(EnemyColor.Orange) ? UnityEngine.Random.Range(0, rows) : -1;
            var cells = new EnemyColor[rows * width];
            for (int row = 0; row < rows; row++)
                Array.Copy(DevelopmentRow(ordinary, width, row == orangeRow), 0, cells, row * width, width);
            return cells;
        }

        internal static EnemyColor[] DevelopmentRow(List<EnemyColor> ordinary, int width, bool orange)
        {
            int maxRun = width < RunProgress.WideRowWidth ? 2 : width;
            if (!orange)
                return DecodeDevelopmentShape(ordinary, width, 3, maxRun);
            if (ordinary.Count == 1 && width == RunProgress.StandardRowWidth)
                return Decode("11o11", new Dictionary<char, EnemyColor> { ['1'] = ordinary[0] })
                    .Select(cell => cell.Value).ToArray();
            var otherCells = DecodeDevelopmentShape(ordinary, width - 1, 2, maxRun);
            var row = new EnemyColor[width];
            bool left = UnityEngine.Random.Range(0, 2) == 0;
            row[left ? 0 : width - 1] = EnemyColor.Orange;
            Array.Copy(otherCells, 0, row, left ? 1 : 0, otherCells.Length);
            return row;
        }

        private static EnemyColor[] DecodeDevelopmentShape(List<EnemyColor> colors, int width, int maxGroups, int maxRun)
        {
            if (width == 0) return Array.Empty<EnemyColor>();
            if (colors.Count == 1) maxRun = width;
            int groups = Math.Min(maxGroups, Math.Min(colors.Count, width));
            bool repeatFirst = groups * maxRun < width;
            if (repeatFirst) groups++;
            var shapes = new List<string>();
            void Build(string shape, int group, int remaining)
            {
                if (group == groups)
                {
                    if (remaining == 0) shapes.Add(shape);
                    return;
                }
                char symbol = repeatFirst && group == groups - 1 ? '1' : (char)('1' + group);
                for (int size = 1; size <= Math.Min(maxRun, remaining); size++)
                    Build(shape + new string(symbol, size), group + 1, remaining - size);
            }
            Build("", 0, width);
            return ShapeRow(shapes, colors).Select(cell => cell.Value).ToArray();
        }

        public static bool TryColor(char symbol, out EnemyColor color)
        {
            switch (char.ToLowerInvariant(symbol))
            {
                case 'r': color = EnemyColor.Red; return true;
                case 'b': color = EnemyColor.Blue; return true;
                case 'g': color = EnemyColor.Green; return true;
                case 'p': color = EnemyColor.Purple; return true;
                case 'y': color = EnemyColor.Yellow; return true;
                case 'o': color = EnemyColor.Orange; return true;
                default: color = default; return false;
            }
        }

        // The small, bounded search guarantees valid assignments without random retry failures.
        public static FleetPlan Plan(FleetDefinition definition, bool randomize = true, bool isSpecialFleet = false)
        {
            if (definition == null || definition.initialFleet == null || definition.initialFleet.Length == 0 ||
                definition.lineSpawns == null || definition.requiredColors == null) return null;
            if (definition.rowShapes != null && definition.rowShapes.Length > 0)
            {
                var generated = new List<EnemyColor?>();
                var palette = LevelDefinition.UniqueColors(definition.possibleColors);
                // Reserve a random row for required Orange, or the first row during validation.
                int orangeRow = definition.requiredColors.Contains(EnemyColor.Orange)
                    ? (randomize ? UnityEngine.Random.Range(0, definition.initialFleet.Length) : 0) : -1;
                for (int row = 0; row < definition.initialFleet.Length; row++)
                {
                    var available = new List<EnemyColor>(palette);
                    // A required Orange needs one singleton group. Reserve it before
                    // repairing other required colors so a deterministic plan cannot miss it.
                    bool reserveOrange = row == orangeRow;
                    if (generated.Contains(EnemyColor.Orange) || (orangeRow >= 0 && !reserveOrange))
                        available.Remove(EnemyColor.Orange);
                    var shapes = reserveOrange ? definition.rowShapes.Where(shape =>
                        shape.Any(symbol => shape.Count(other => other == symbol) == 1)).ToArray() : definition.rowShapes;
                    var cells = ShapeRow(shapes, available, randomize);
                    if (cells == null) return null;
                    if (reserveOrange && !cells.Contains(EnemyColor.Orange))
                    {
                        var singleton = cells.First(color => cells.Count(other => other == color) == 1);
                        for (int column = 0; column < cells.Length; column++)
                            if (cells[column] == singleton) cells[column] = EnemyColor.Orange;
                    }
                    generated.AddRange(cells);
                }
                int width = definition.initialFleet[0].Length;
                // Repair coverage by recoloring whole row-local groups, preserving every shape
                // and every required color already present. No random retries are necessary.
                foreach (var required in definition.requiredColors)
                {
                    if (!palette.Contains(required)) return null;
                    if (generated.Contains(required)) continue;
                    bool assigned = false;
                    for (int start = 0; start < generated.Count && !assigned; start += width)
                    {
                        var row = generated.GetRange(start, width);
                        foreach (var previous in row.Distinct())
                        {
                            int count = row.Count(cell => cell == previous);
                            if (required == EnemyColor.Orange && count != 1) continue;
                            if (previous.HasValue && definition.requiredColors.Contains(previous.Value) &&
                                generated.Count(cell => cell == previous) == count) continue;
                            for (int column = 0; column < width; column++)
                                if (row[column] == previous) generated[start + column] = required;
                            assigned = true;
                            break;
                        }
                    }
                    if (!assigned) return null;
                }
                return new FleetPlan(generated.ToArray(), width,
                    lineSpawns: definition.lineSpawns, rowShapes: definition.rowShapes, isSpecialFleet: isSpecialFleet);
            }
            string pattern = string.Join("/", definition.initialFleet);
            var mandatory = new HashSet<EnemyColor>(definition.requiredColors);
            var digits = new List<char>();
            var literalColors = new HashSet<EnemyColor>();
            var scripts = new List<string> { pattern }; scripts.AddRange(definition.lineSpawns);
            foreach (string script in scripts)
            foreach (char raw in script)
            {
                char symbol = char.ToLowerInvariant(raw);
                if (TryColor(symbol, out var color)) { mandatory.Add(color); literalColors.Add(color); }
                else if (symbol >= '1' && symbol <= '9' && !digits.Contains(symbol)) digits.Add(symbol);
            }
            var pool = LevelDefinition.UniqueColors(definition.possibleColors);
            if (pool.Count == 0 || digits.Count > pool.Count) return null;
            foreach (var color in mandatory) if (!pool.Contains(color)) return null;
            if (randomize) Shuffle(pool);
            var bindings = new Dictionary<char, EnemyColor>();
            var used = new HashSet<EnemyColor>();
            FleetPlan result = null;
            bool Bind(int index)
            {
                if (index == digits.Count)
                {
                    var cells = DecodeFixed(pattern, bindings, out var wildcards);
                    var needed = new HashSet<EnemyColor>(mandatory);
                    foreach (var color in bindings.Values) needed.Add(color);
                    if (!FillWildcards(cells, wildcards, pool, needed, randomize, false)) return false;
                    var actual = new HashSet<EnemyColor>(); int orange = 0;
                    foreach (var cell in cells) if (cell.HasValue)
                    { actual.Add(cell.Value); if (cell == EnemyColor.Orange) orange++; }
                    if (actual.Count == 0 || orange > 1) return false;
                    foreach (var required in definition.requiredColors) if (!actual.Contains(required)) return false;
                    foreach (string line in definition.lineSpawns)
                    {
                        int lineOrange = 0;
                        // Incoming wildcards roll when that line spawns; only fixed cells constrain the opening.
                        foreach (var cell in DecodeFixed(line, bindings, out _))
                        {
                            if (cell.HasValue && !actual.Contains(cell.Value)) return false;
                            if (cell == EnemyColor.Orange) lineOrange++;
                        }
                        if (lineOrange > 1) return false;
                    }
                    result = new FleetPlan(cells, definition.initialFleet[0].Length, bindings, definition.lineSpawns, isSpecialFleet: isSpecialFleet);
                    return true;
                }
                foreach (var color in pool)
                {
                    // Groups 1–5 also avoid literals anywhere in this fleet, including incoming lines.
                    if (digits[index] <= '5' && literalColors.Contains(color)) continue;
                    if (!used.Add(color)) continue;
                    bindings[digits[index]] = color;
                    if (Bind(index + 1)) return true;
                    used.Remove(color); bindings.Remove(digits[index]);
                }
                return false;
            }
            Bind(0);
            return result;
        }

        public static EnemyColor?[] IncomingShapeRow(IReadOnlyList<string> shapes, IReadOnlyList<EnemyColor> palette, bool randomize = true)
        {
            // ShapeRow filters the full pool before drawing, so unavailable group counts
            // cannot consume a line spawn. Openings keep their stricter authored shapes.
            var row = ShapeRow(shapes, palette, randomize);
            if (row != null || shapes.Count == 0) return row;
            var ordinary = palette.Where(color => color != EnemyColor.Orange).Distinct().ToArray();
            // Orange remains a singleton: it can never fill a complete row by itself.
            return ordinary.Length == 1
                ? Enumerable.Repeat<EnemyColor?>(ordinary[0], shapes[0].Length).ToArray() : null;
        }

        // Each row draws its own injective color mapping. Orange can only occupy a singleton.
        public static EnemyColor?[] ShapeRow(IReadOnlyList<string> shapes, IReadOnlyList<EnemyColor> palette, bool randomize = true)
        {
            var candidates = new List<string>();
            foreach (string shape in shapes)
            {
                var groups = new HashSet<char>(shape);
                int ordinary = 0;
                foreach (var color in palette) if (color != EnemyColor.Orange) ordinary++;
                bool singleton = false;
                foreach (char group in groups)
                    if (shape.IndexOf(group) == shape.LastIndexOf(group)) singleton = true;
                if (groups.Count <= ordinary || singleton && palette.Contains(EnemyColor.Orange) && groups.Count <= ordinary + 1)
                    candidates.Add(shape);
            }
            if (candidates.Count == 0) return null;
            string selected = candidates[randomize ? UnityEngine.Random.Range(0, candidates.Count) : 0];
            var pool = new List<EnemyColor>(palette);
            if (randomize) Shuffle(pool);
            var bindings = new Dictionary<char, EnemyColor>();
            // Repeated groups bind first so a singleton cannot consume their last ordinary color.
            var ordered = new List<char>();
            foreach (char group in selected) if (!ordered.Contains(group)) ordered.Add(group);
            ordered.Sort((a, b) => (selected.IndexOf(a) == selected.LastIndexOf(a) ? 1 : 0)
                .CompareTo(selected.IndexOf(b) == selected.LastIndexOf(b) ? 1 : 0));
            foreach (char group in ordered)
            {
                bool repeated = selected.IndexOf(group) != selected.LastIndexOf(group);
                int index = pool.FindIndex(color => !repeated || color != EnemyColor.Orange);
                if (index < 0) return null;
                bindings[group] = pool[index]; pool.RemoveAt(index);
            }
            return Decode(selected, bindings);
        }

        public static EnemyColor?[] Decode(string pattern, IReadOnlyDictionary<char, EnemyColor> bindings,
            IReadOnlyList<EnemyColor> wildcardColors = null, bool randomize = true)
        {
            var cells = DecodeFixed(pattern, bindings, out var wildcards);
            if (wildcards.Count == 0) return cells;
            if (wildcardColors == null) throw new FormatException("Wildcard spawn characters need a color palette.");
            if (!FillWildcards(cells, wildcards, new List<EnemyColor>(wildcardColors), Array.Empty<EnemyColor>(), randomize, true))
                throw new FormatException("Cannot resolve wildcard spawn colors within the one-Orange limit.");
            return cells;
        }

        private static EnemyColor?[] DecodeFixed(string pattern, IReadOnlyDictionary<char, EnemyColor> bindings,
            out List<int> wildcards)
        {
            var result = new List<EnemyColor?>();
            wildcards = new List<int>();
            foreach (char raw in pattern)
            {
                char symbol = char.ToLowerInvariant(raw);
                if (symbol == '/') continue;
                if (symbol == '*') { wildcards.Add(result.Count); result.Add(null); }
                else if (symbol == '0') result.Add(null);
                else if (TryColor(symbol, out var color)) result.Add(color);
                else if (bindings.TryGetValue(symbol, out color)) result.Add(color);
                else throw new FormatException("Unassigned spawn character '" + raw + "'.");
            }
            return result.ToArray();
        }

        private static bool FillWildcards(EnemyColor?[] cells, List<int> positions, List<EnemyColor> pool,
            IEnumerable<EnemyColor> required, bool randomize, bool allowBlanks)
        {
            var present = new HashSet<EnemyColor>();
            int orange = 0;
            foreach (var cell in cells) if (cell.HasValue)
            { present.Add(cell.Value); if (cell == EnemyColor.Orange) orange++; }
            if (orange > 1) return false;
            var missing = new List<EnemyColor>();
            foreach (var color in required)
                if (!present.Contains(color) && !missing.Contains(color))
                {
                    if (!pool.Contains(color)) return false;
                    missing.Add(color);
                }
            if (missing.Count > positions.Count) return false;
            if (randomize) Shuffle(positions);
            int index = 0;
            // Reserve required colors before the independent rolls, avoiding random validation failures.
            foreach (var color in missing)
            {
                cells[positions[index++]] = color;
                if (color == EnemyColor.Orange) orange++;
            }
            var available = new List<EnemyColor>(pool);
            if (orange > 0) available.RemoveAll(color => color == EnemyColor.Orange);
            for (; index < positions.Count; index++)
            {
                if (available.Count == 0) { if (!allowBlanks) return false; continue; }
                var color = available[randomize ? UnityEngine.Random.Range(0, available.Count) : 0];
                cells[positions[index]] = color;
                if (color == EnemyColor.Orange) available.RemoveAll(candidate => candidate == EnemyColor.Orange);
            }
            return true;
        }

        private static void Shuffle<T>(List<T> items)
        {
            for (int i = items.Count - 1; i > 0; i--)
            { int j = UnityEngine.Random.Range(0, i + 1); var swap = items[i]; items[i] = items[j]; items[j] = swap; }
        }
    }
}
