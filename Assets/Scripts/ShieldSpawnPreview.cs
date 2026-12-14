using System;
using System.Linq;
using UnityEngine;
using Random = UnityEngine.Random;

namespace CandyCruisers
{
    internal sealed class ShieldSpawnPreview
    {
        private static readonly string[] Titles =
        {
            "Special Yellow mimics a regular Blue",
            "Special Yellow mimics a special Blue",
            "A retreating Blue joins a special Blue group",
            "Purple summons a Blue beside a special Blue group",
            "Purple summons a special Blue between two groups",
            "Special Yellow copies Blue and links two groups"
        };

        private const int BeatsPerScenario = 14;
        private const int ActionBeat = 6;
        internal const int TotalBeats = BeatsPerScenario * 6;
        private readonly EnemyGrid grid;
        private readonly EnemyRowSpawner spawner;
        private readonly Func<EnemyColor, int, int, GridEnemy> add;
        private readonly Action clear;
        private GridEnemy yellow, purple, retreating;
        private bool started;
        private GUIStyle captionStyle;
        internal int Index { get; private set; } = -1;
        internal string Title => Index < 0 ? "" : Titles[Index];
        internal GridEnemy Caster => purple;

        internal ShieldSpawnPreview(EnemyGrid grid, Func<EnemyColor, int, int, GridEnemy> add, Action clear)
        {
            this.grid = grid;
            this.add = add;
            this.clear = clear;
            spawner = grid.GetComponent<EnemyRowSpawner>();
        }

        internal void Tick(float beat, float seconds)
        {
            int index = Mathf.Clamp(Mathf.FloorToInt(beat / BeatsPerScenario), 0, Titles.Length - 1);
            if (index != Index) Prepare(index);

            if (!started && beat >= Index * BeatsPerScenario + ActionBeat)
            {
                started = true;
                if (yellow != null)
                {
                    var ability = yellow.GetComponent<EnemyAbilities>();
                    ability.Suspended = false;
                    if (!ability.BeginImitation(grid.View(grid.Model.At(3, 4).Id)))
                        throw new InvalidOperationException("Shield preview could not start the Blue imitation.");
                }
                else if (purple != null) BeginSummon();
                else
                {
                    // Synchronize the normal retreat clock before introducing the disconnected actor.
                    grid.TickRetreat(0);
                    retreating = add(EnemyColor.Blue, 1, 4);
                    retreating.GetComponent<EnemyAbilities>().BeginSpawnEffect();
                }
            }

            if (retreating != null && retreating.Row > 2) grid.TickRetreat(seconds);
            if (purple != null && purple.GetComponent<EnemyAbilities>().IsCasting)
            {
                var ability = purple.GetComponent<EnemyAbilities>();
                ability.Suspended = false;
                try { ability.Tick(seconds); }
                finally { ability.Suspended = true; }
            }
        }

        internal void DrawCaption(Camera camera)
        {
            if (Index < 0 || camera == null) return;
            var safeArea = Screen.safeArea;
            var topLeft = camera.WorldToScreenPoint(new Vector3(-PlayerMovement.HalfWidth, -3.05f));
            var topRight = camera.WorldToScreenPoint(new Vector3(PlayerMovement.HalfWidth, -3.05f));
            float left = Mathf.Max(safeArea.xMin, topLeft.x) + 8;
            float right = Mathf.Min(safeArea.xMax, topRight.x) - 8;
            float top = Screen.height - Mathf.Min(safeArea.yMax, topLeft.y);
            captionStyle ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.UpperCenter,
                fontStyle = FontStyle.Bold,
                wordWrap = true
            };
            captionStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt((right - left) / 24), 12, 44);
            GUI.Label(new Rect(left, top, right - left, captionStyle.fontSize * 3), Title, captionStyle);
        }

        private void Prepare(int index)
        {
            clear();
            Index = index;
            started = false;
            yellow = purple = retreating = null;
            if (index == 2)
            {
                add(EnemyColor.Blue, 1, 0);
                add(EnemyColor.Blue, 2, 0);
                add(EnemyColor.Blue, 1, 1);
            }
            else
            {
                add(EnemyColor.Blue, 3, 4);
                if (index != 0)
                {
                    add(EnemyColor.Blue, 4, 4);
                    add(EnemyColor.Blue, 4, 5);
                }
                if (index >= 4)
                {
                    add(EnemyColor.Blue, 1, 4);
                    add(EnemyColor.Blue, 0, 4);
                    add(EnemyColor.Blue, 0, 5);
                }
                if (index == 3 || index == 4)
                {
                    purple = add(EnemyColor.Purple, 2, 2);
                    var palette = new EnemyColor[GridModel.Columns];
                    Array.Fill(palette, EnemyColor.Blue);
                    grid.Fleet.Begin(new FleetPlan(palette, GridModel.Columns), true);
                }
                else
                {
                    add(EnemyColor.Yellow, 2, 2);
                    add(EnemyColor.Yellow, 2, 3);
                    yellow = add(EnemyColor.Yellow, 2, 4);
                }
            }
            grid.RefreshSpecials();
        }

        private void BeginSummon()
        {
            var ability = purple.GetComponent<EnemyAbilities>();
            var target = new Vector2Int(2, 4);
            var savedRandom = Random.state;
            ability.Suspended = false;
            try
            {
                var candidates = spawner.SummonCandidates(grid.Model);
                var anchors = candidates.Where(pair => pair.Value.Count > 0).Select(pair => pair.Key).ToArray();
                // Use the production anchor/gap selection with a repeatable roll for this cell.
                for (int seed = 0; anchors.Length > 0 && seed < 4096; seed++)
                {
                    Random.InitState(seed);
                    var gaps = candidates[anchors[Random.Range(0, anchors.Length)]];
                    if (gaps[Random.Range(0, gaps.Count)] != target) continue;
                    Random.InitState(seed);
                    if (ability.BeginSummoning()) return;
                    break;
                }
                throw new InvalidOperationException("Shield preview could not summon Blue into the intended gap.");
            }
            finally
            {
                ability.Suspended = true;
                Random.state = savedRandom;
            }
        }

    }
}
