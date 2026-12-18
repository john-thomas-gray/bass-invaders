# Level map

Edit **`Assets/Resources/LevelMap.json`** in a text editor. This is the only
source for authored level progression. The former Level Progression window,
level ScriptableObjects, Initial Wave Lines and enemiesToDefeat settings have been removed.

Save the file and start a new run. The Unity Editor reads the saved file again
at run start; an in-progress run keeps its loaded settings and reservations.
Desktop and iOS (iPhone Operating System) builds package the same file. Rebuild
an installed game to include file changes.

## Format

Select **S** one step left of T1 to play every special fleet in a shuffled
loop. Each map appears once per loop, even if several rules reference it.
After the last map, the game shuffles the full pool again. The same map can
end one loop and start the next. S ignores chance, time, score and relative
level conditions. It stays on S and does not submit leaderboard scores.

The optional `"S"` entry in `levels` sets the background and soundtrack.
Its maps come from the subsets referenced by `specialFleets`, including
rules with zero chance. Numbered keys start at `"1"` and are consecutive. Each key
identifies a level, so there is no redundant `levelNumber` setting. Object key
order does not matter. Levels beyond the last entry reuse the last entry's
settings and fleet sequence. Map IDs 1–4 are T1–T4. Map ID 5 is displayed
as level 1, ID 6 as level 2, and so on. The map examples below use map IDs.
Numbered levels use fleet clear targets. The parser still accepts the older
`additionalFleetEveryLevels` setting for map compatibility.

```json
{
  "schemaVersion": 4,
  "fleetLibrary": {
    "red-intro": {
      "possibleColors": ["Red", "Blue"],
      "initialFleet": ["r0rr0r"],
      "lineSpawns": ["0r0r0r"]
    },
    "blue-intro": {
      "possibleColors": ["Blue"],
      "initialFleet": ["b0bb0b"],
      "lineSpawns": []
    }
  },
  "fleetSubsets": {
    "intro": ["red-intro", "blue-intro"]
  },
  "levels": {
    "1": {
      "backgroundImage": "",
      "possibleSoundtrackTracks": [],
      "fleets": [
        { "fleet": "red-intro" },
        {
          "random": {
            "count": 2,
            "fromSubsets": ["intro"],
            "allowRepeats": false
          }
        },
        {
          "possibleColors": ["Red", "Blue", "Purple"],
          "requiredColors": ["Purple"],
          "initialFleet": ["112211", "221122"],
          "lineSpawns": ["121212", "212121"]
        }
      ]
    }
  }
}
```

Level settings:

| Field | Meaning |
| --- | --- |
| `backgroundImage` | Sprite resource path relative to `Assets/Resources`, without an extension; empty or null means black. |
| `possibleSoundtrackTracks` | Names from Gameplay Music Player's soundtrack registry, without extensions. An empty list permits the full soundtrack. |
| `fleets` | Ordered, nonempty list of inline fleet objects, exact library references, or random selection blocks. |

Fleet settings:

| Field | Meaning |
| --- | --- |
| `possibleColors` | Nonempty candidate pool for resolving this fleet's numbered groups and opening wildcards. Literal colors must also belong to this pool. Use full color names: Red, Blue, Green, Purple, Yellow, Orange. |
| `requiredColors` | Optional list of colors that must actually appear in this fleet's opening. Omission means `[]`; explicit null is invalid. Required colors must belong to `possibleColors`. |
| `initialFleet` | Nonempty list of opening row strings, from top to bottom; at least one position must contain an enemy. |
| `lineSpawns` | Ordered list of incoming top-row patterns for this fleet. An empty list adds no enemies on descent; existing enemies still descend normally. |

`schemaVersion` is currently 4. Its root contains `fleetLibrary`,
`fleetSubsets` and `levels`. Version 3 inline-only maps remain supported without
changes. Versions 1 and 2 are rejected. `spawnPaletteSource` is not a setting:
using the resolved opening palette is a fixed fleet rule.

All level and inline/library fleet fields above are required except
`requiredColors`. Unknown settings, missing required fields, nonconsecutive level
keys, duplicate keys, invalid colors and impossible spawn patterns are reported
as errors. Invalid maps block Play from starting a run and also block player
builds; they do not silently select procedural defaults. The authoring file is
JSON (JavaScript Object Notation).

## Shared library and random selection

`fleetLibrary` maps unique, case-sensitive names to complete fleet configurations,
including colors, opening rows and incoming lines. Even unused library entries
are validated. `fleetSubsets` maps names to nonempty lists of library names;
references must exist and a subset cannot list the same fleet twice. Empty
library and subset objects are allowed for maps using only inline fleets.

Each `fleets` entry is exactly one of:

- An inline fleet object, using the original granular format.
- `{ "fleet": "red-intro" }`, selecting that exact configuration.
- `{ "random": { "count": 3, "fromSubsets": ["easy", "medium"], "allowRepeats": false } }`.

Entries execute in list order. A random block expands into `count` fleet slots
at its position; exact entries before and after it keep their positions. The
example above completes four fleets: the exact Red opening, two random fleets,
then the inline numbered fleet.

Random selection combines all named subsets into one pool and deduplicates
library names across subsets. Every configuration in that union has equal
selection probability; belonging to several subsets does not increase its odds.
`count` must be a positive integer. Optional `allowRepeats` defaults to `true`.
When false, selections are made without replacement within that block, and
`count` cannot exceed the pool size. Separate random blocks draw independently;
a fixed fleet can also occur in a later random block.

The spawner resolves and retains a complete sequence when first planning a fleet
for that level visit. Pauses and subsequent fleet planning keep that sequence.
Starting/restarting a run or entering another level draws a fresh sequence.
Levels beyond the last map entry also draw again for each new level number.
The library remains unchanged. Selecting a configuration does not resolve its
colors early: numbered groups, wildcards and incoming lines still follow the
per-fleet rules below. Parsing and validation do not consume random draws.

The active map preserves the fleet sequences for levels 1–4. Regular fleets from level 5 onward use
full rows generated independently from row-shape pools: five rows on levels 5 and 7,
six on levels 6, 8 and 9, and seven from level 10 onward. Levels 5–6 remain
five columns wide; levels 7 onward remain six columns wide. Tutorials require 5, 5, 6 and 6 fleets respectively. Level 9 adds Orange; level 10 adds a seven-row fleet with the same
row-generation settings, which later levels reuse and continue advancing.
T1 through T4 use the slowest soundtrack pool, DiscoDescent and Contact.
The first numbered level played uses the level 1 pool regardless of starting difficulty.
The next pools cover relative levels 2 through 4, 5 through 8, and 9 onward.
For example, starting at level 10 uses the level 1 pool, then levels 11 through 13
use the level 2 pool. Level S keeps its own soundtrack setting.
Levels 11–13 reuse level 10's fleet generator and background settings. The previous map, spawn library,
parser sources and documentation are preserved separately in
[the previous progression archive](../Archive/previous-level-progression/README.md).

## Special fleets

Add a map to `fleetLibrary` and list its name in a `fleetSubsets` group.
Keep specials out of ordinary pools if they should appear only through these rules.
Put `specialFleets` at the top of the version 4 map alongside `fleetLibrary`.
The first eligible level is the higher of level 5 and the player's starting level.
Levels 1 through 4 never roll specials.

| Start | `relativeLevel` 1 | `relativeLevel` 2 | `relativeLevel` 3 |
| --- | --- | --- | --- |
| 1 through 5 | 5 | 6 | 7 |
| 6 | 6 | 7 | 8 |
| 9 | 9 | 10 | 11 |

```json
"specialFleets": [
  {
    "relativeLevel": 1,
    "slot": 1,
    "fromSubset": "speed-run",
    "chancePercent": 25,
    "beforeSeconds": 180
  }
]
```

This rule rolls on the first eligible level if the run clock is under three minutes.
Starts at level 5 or higher qualify immediately. For earlier starts, time spent on
levels 1 through 4 counts toward the deadline. At exactly 180 seconds the regular
fleet stays in place. Eligible runs have a 12.5% chance of Diamond, a 12.5% chance
of Crown and a 75% chance of the regular opening.

- `relativeLevel` counts eligible levels from 1, including levels beyond the last authored entry.
- `slot` counts from 1 after expanding random blocks. Each slot must exist on
  every possible target level. The first eligible level supports slots 1–8
  and later levels support slots 1–4. Each relative level can use a given slot once.
- `fromSubset` names a pool. A successful roll picks one map uniformly. Use a
  one-map subset for a specific fleet.
- `chancePercent` accepts decimals from 0 through 100. Use 0 to disable a rule
  and 100 to guarantee a replacement when all conditions pass.
- `beforeSeconds` and `minScore` are optional. Both use values at level entry.
  The minimum score uses the cumulative run score after the last clear bonus.

Each rule rolls independently once per visit. A special appears only if the
player reaches its slot before the level ends. Clearing a special counts as one fleet.

## Spawn characters and positions

| Character | Meaning |
| --- | --- |
| `r`, `b`, `g`, `p`, `y`, `o` | Red, Blue, Green, Purple, Yellow, Orange; uppercase also works. |
| `0` | Empty cell; does not count as an enemy or player color. |
| `1` through `5` | Random color identifiers; distinct from every other digit and every letter-selected color in this fleet’s opening and incoming lines. |
| `6` through `9` | Random color identifiers; distinct from every other digit, but may match letter-selected colors. |
| `*` | Independent random color for this cell. Stars may match any letter, digit, or other star; they do not share a numbered assignment. |

Each string describes one row's grid positions from left to right. For example,
`["0r0r0r", "b0b0b0"]` places three Reds in the top row's second, fourth and sixth
positions and three Blues in the next row's first, third and fifth positions.
Blanks remain real gaps rather than shifting the remaining enemies together.

Rows may have 1–6 positions, and fleets may have 1–11 rows. All patterns within
one fleet must use the same width. Different fleets may have different widths.
Early levels can use six positions with only three enemies; there is no level-number gate on authored widths. Each fleet's
`initialFleet` list length sets its row count. Put every row in its own string;
`/` is not a spawn character. Completely blank incoming lines are valid; completely blank fleets are not.

Patterns are literal layouts. They are not reordered or regrouped by the old
procedural row generator. To limit matching runs, write those limits into the
patterns, for example `11221`, `22112`, `21122`, `12211`, `12112`, `21221`.

## Round-wide randomness

A round starts when a fresh fleet is planned and ends when that fleet is cleared.
Its allowed palette and all numbered assignments are captured once in an
immutable reservation. Every numbered character in that fleet and every
incoming line uses those assignments, including lines that wrap to the start of
the list. A new round rolls fresh assignments for its next scripted fleet.
A reroll can legitimately choose the same colors as the previous round.
For `1g2g1`, `1` and `2` choose two different non-Green colors. For `6g7g6`,
`6` and `7` still differ, but either may be Green. These rules apply across
all rows and incoming lines of the same fleet, not just within one row.
There are six available colors, so patterns requiring more distinct colors
than the candidate pool permits are rejected.

Use `*` in either `initialFleet` or `lineSpawns`. For example, `1**001`
keeps both `1` cells the same color while rolling each star separately. Opening
stars draw from this fleet's `possibleColors`; the resolved cells are captured
in the fleet plan. Optional required colors and fixed incoming colors still
have to appear in the opening, so stars supply them when needed.

Incoming stars roll again on every line spawn, including when the line list
loops. They choose only from the captured opening palette, excluding cleared
colors and an Orange that is already alive. A star leaves a gap if no legal
color remains. Stars also respect the one-Orange limit within a row; an authored
literal or numbered Orange reserves that slot before stars roll.

For `312213`, if `1 = Red`, `2 = Blue`, and `3 = Green`, the resolved row is
`grbbrg`. A later `123123` row in that round resolves to `rbgrbg`.

`possibleColors` is the candidate pool, not the palette used for subsequent
spawns. The planner resolves `initialFleet`, then captures the distinct colors
actually present in those opening cells. Incoming lines and Purple summons must
stay within that captured palette for the entire fleet. For example, an opening
`rrpprr` permits Red and Purple only, even if Blue belongs to `possibleColors`.
A new full fleet captures its own palette; it does not inherit the previous one.

Digits bind to distinct colors. Numbered groups appearing only in incoming lines
must also resolve to opening colors. A literal incoming color can constrain the
random opening choices, but cannot introduce an absent color. Planning chooses
compatible assignments; a fleet is invalid if no assignment satisfies its
opening, incoming lines, optional required colors and the Orange limit. For
example, `rrpprr` followed by `bbbbbb` is invalid, as is an incoming `678678`
requiring three distinct colors after that two-color opening. Incoming `1`–`5`
groups also cannot use that entirely letter-selected opening palette.

Every literal and required color must belong to `possibleColors`. Required
colors must appear in the opening itself, rather than only in incoming lines.
Assignments stay fixed as enemies are cleared; the palette is never recomputed
from survivors or expanded by incoming enemies.

Orange remains limited to one live enemy. Validation chooses digit bindings
that respect that limit. Incoming Orange cells remain blank while an Orange is
already alive. A cleared color stays locked for the current clear streak:
later script cells for that color remain blank, including numbered cells.
Assignments never change to refill those gaps. Purple summons use the same
captured allowed palette and cleared-color locks.

## Fleet completion and incoming lines

T1–T4 count cleared fleets in the authored sequence. Chain and combo
multipliers apply to enemy points. Every fleet clear earns a separate bonus
using the NES Tetris four-line award for the displayed level, with tutorials
using level zero.

| Displayed level | Base points per enemy | Fleet bonus | Fleet clears when starting here |
|---|---|---|---|
| T1–T4 | 10 | 1,200 | Scripted fleets |
| 1 | 10 | 2,400 | 8 |
| 2 | 20 | 3,600 | 12 |
| 3 | 30 | 4,800 | 16 |
| 10 | 100 | 13,200 | 44 |

The first numbered level requires `4 × (displayed level + 1)` fleet clears.
After T4, level 1 gets its full 8-fleet target. Every subsequent level
requires 4 clears. For example, starting on level 10 requires 44 clears,
while reaching level 10 from level 9 requires 4. Both pay the same bonus per fleet.

The bar advances once when the last enemy in a fleet is cleared. Incoming
rows and Purple summons belong to that fleet. The final clear earns the
outgoing level’s bonus and immediately advances the level. The bar resets
and the score and combo continue.

The fleet sequence repeats if needed. Each new fleet starts its own incoming
line sequence from the beginning. Each new level starts at the first fleet.

## Configuration, plans and live state

`LevelCatalog` contains ordered `LevelDefinition` objects. Each level owns its
background, music settings, fleet slots and random selection blocks. The catalog
also owns the shared library and named subsets. `LevelDefinition.ResolveFleets`
returns a fresh sequence; `EnemyRowSpawner` retains it for the level visit. A fleet
definition owns the candidate colors, optional required colors, opening rows and
incoming lines. No separate data transfer classes are needed by the explicit
loader.

`SpawnScript.Plan` validates a fleet's assignments and produces a `FleetPlan`.
The plan captures resolved cells, opening colors, number bindings and copied
incoming scripts. `FleetPlan.SpawnPalette` is the opening palette itself, so it
cannot drift from the initial cells. `FleetState` exposes the live grid's counts
and tracks cleared-color locks separately from those authored definitions.

## Progress, presentation and shared state

Defeated enemies still award points, and each full clear still awards the fleet
bonus. Neither enemy counts nor score multipliers change level progression.
There is no enemiesToDefeat setting or banked progress toward a future level.
Starting from a later level begins with its first fleet and zero completed fleets.

Background images must be imported as sprites under `Assets/Resources`, for
example `Assets/Resources/Backgrounds/Nebula.png` is referenced as
`"Backgrounds/Nebula"`. Images retain their proportions and crop to cover the
screen on desktop and phone layouts. Missing sprite paths are reported as
errors. The main menu stays black.

Soundtrack names refer to the existing registry, such as `AnotherJoe` or
`Contact`. Missing local audio is skipped; no unrelated track substitutes for a
restricted pool. Audio recordings remain local-only resources.

`EnemyGrid.Fleet` remains the shared source of live colors, counts, cleared
rewards and future reservations. The active plan also owns the captured palette,
number bindings, row dimensions and incoming scripts. Player shot weights ignore
gaps and use the actual occupied cells' row depths.

Bottom bars describe colors that have participated in the current fleet, not
all possible colors in the level. Cleared colors retain their slots through the
clear celebration. Incoming lines and summons use only the opening palette.
Incoming reservations cannot change outgoing bar slots; they switch together when the next fleet spawns.

Run **Candy Cruisers > Run Level Map Checks** for focused validation, or
**Candy Cruisers > Run Checks** for the full gameplay suite. These checks cover
parsing, invalid maps, required colors, sparse layouts, numbered bindings,
library references, mixed exact/random sequences, subset unions, repeat policies,
sequence retention and rerolls, independent fleet widths and palettes, optional required colors, incoming-line
loops and resets, level/reset behavior, clear locks, full-clear advancement and shared
fleet state. Runtime checks cover desktop and phone layouts.

## Row-based progression from level 5

The special `t` and `T2` levels and their menu shortcuts have been removed. Their
row generators now drive regular numbered progression, using each level's normal
movement speed, ability timing, scoring and leaderboard behavior.

Regular opening and replacement fleets have five full rows on levels 5 and 7, six on
levels 6, 8 and 9, and seven from level 10 onward. Every regular row-generated fleet contains
Red, Blue, Green, Purple and Yellow. Orange first appears at level 9, exactly
once in each opening and replacement fleet; later lines and summons retain
the one-live-Orange limit. A row independently
selects a shape and assigns distinct colors to its numbered groups. Required
color coverage preserves each row's shape and distinct group colors.

Five-wide levels 5–6 draw from `12233`, `12221`, `11222`, `11211`, `12121` and
their horizontal mirrors. Six-wide levels 7 onward draw from `111222`, `112233`,
`122221`, `122333`, `121121` and their horizontal mirrors. Symmetric shapes
appear once in each pool.

Incoming lines use the same shape pool and the current fleet's opening palette,
respecting cleared-color locks. Shapes requiring unavailable colors are filtered
out before selection. When only one ordinary color can fill a row, that color
fills every slot, even if no single-group shape was authored. Orange retains its
singleton limit and cannot fill a whole row by itself.

`rowShapes` is an optional fleet field containing full-width numbered row
patterns. The number and width of `initialFleet` rows still determine fleet
size; each placeholder row is resolved independently through `rowShapes`.
The original literal, wildcard, numbered mapping, fleet-library and random-subset
formats remain available for authored scenarios and levels 1–4.
