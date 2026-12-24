using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerColorSelection
    {
        private readonly PlayerMovement player;
        private readonly PlayerCombat combat;
        private EnemyGrid Grid => player.Grid;
        private const float HalfWidth = PlayerMovement.HalfWidth;

        internal PlayerColorSelection(PlayerMovement player, PlayerCombat combat)
        {
            this.player = player;
            this.combat = combat;
        }

        public EnemyColor? ReadyColor { get; private set; }
        private EnemyColor? nextWaveColor;
        private bool reservedCelebrationColor;

        internal void ResetForRun()
        {
            ReadyColor = null;
            nextWaveColor = null;
            reservedCelebrationColor = false;
        }

        internal void CompleteShot(EnemyColor? preview, bool prepared, EnemyColor shotColor)
        {
            ReadyColor = SelectColor(prepared ? preview : ReadyColor, !prepared, shotColor) ?? ReadyColor;
        }

        internal void RefreshLoadedColor(bool reroll)
        {
            // Fleet changes affect the next roll while the current shot color stays loaded.
            if (reroll || !ReadyColor.HasValue)
                ReadyColor = SelectColor(ReadyColor, reroll) ?? ReadyColor;
            else if (Grid != null)
            {
                RefreshColorChoices();
                if (Grid.Fleet.Count > 0 && nextWaveColor == ReadyColor)
                {
                    nextWaveColor = null;
                    reservedCelebrationColor = false;
                }
            }
        }

        public void PrepareNextWave(EnemyColor[] plan, EnemyColor? reservedColor = null)
        {
            if (plan == null || plan.Length == 0) return;
            int rowWidth = Grid != null ? Grid.GetComponent<EnemyRowSpawner>()?.RowWidthForPlan(plan) ?? plan.Length : plan.Length;
            if (rowWidth == 0) rowWidth = plan.Length;
            PrepareNextWave(new FleetPlan(plan, rowWidth), reservedColor);
        }

        public void PrepareNextWave(FleetPlan plan, EnemyColor? reservedColor = null)
        {
            if (plan == null) return;
            var weights = plan.PlayerColorWeights();
            if (weights.Count > 1 && ReadyColor.HasValue) weights.Remove(ReadyColor.Value);
            nextWaveColor = reservedColor.HasValue && plan.Contains(reservedColor.Value) ? reservedColor : ChooseColor(weights);
            reservedCelebrationColor = reservedColor.HasValue && nextWaveColor == reservedColor;
            combat.RefreshColor(reservedColor.HasValue);
        }

        public EnemyColor? PlannedWaveColor => nextWaveColor;

        public void CommitNextWaveColor()
        {
            if (!nextWaveColor.HasValue) return;
            combat.FinishWaveReturn();
            ReadyColor = nextWaveColor;
            combat.RefreshPresentation(Time.time);
        }

        private static EnemyColor? ChooseColor(Dictionary<EnemyColor, int> weights, EnemyColor? excluded = null)
        {
            int total = 0;
            foreach (var choice in weights)
                if (choice.Key != excluded) total += choice.Value;
            if (total == 0) return null;
            int ticket = Random.Range(0, total);
            foreach (var choice in weights)
            {
                if (choice.Key == excluded) continue;
                if (ticket < choice.Value) return choice.Key;
                ticket -= choice.Value;
            }
            return null;
        }
        internal EnemyColor? SelectColor(EnemyColor? current, bool reroll, EnemyColor? shotColor = null)
        {
            if (Grid == null) return current;
            RefreshColorChoices();
            // A collision can leave no reachable shooting position, and the replacement
            // crosses enemy rows while falling. Neither should invalidate the hit color.
            var weights = player.Survival.UseUnrestrictedColorWeights
                ? Grid.PlayerColorWeights() : cachedColorWeights;
            // Exclude the fired color whenever another eligible color exists.
            EnemyColor? excluded = shotColor.HasValue &&
                (weights.Count > 1 || weights.Count == 1 && !weights.ContainsKey(shotColor.Value))
                ? shotColor : null;
            if (nextWaveColor.HasValue)
            {
                var chosen = nextWaveColor;
                if (Grid.Fleet.Count > 0)
                {
                    if (chosen == excluded || !reservedCelebrationColor && !weights.ContainsKey(chosen.Value))
                        chosen = ChooseColor(weights, excluded);
                    nextWaveColor = null;
                    reservedCelebrationColor = false;
                }
                return chosen;
            }
            if (Grid.Fleet.Count == 0) return current;
            // A Yellow preview can stay reserved while it has a globally exposed target.
            if (!reroll && current != excluded && current == EnemyColor.Yellow && HeldYellowEligible()) return current;
            if (weights.Count == 0) return null;
            // Reserve the preview using the same reachable colors as the next shot.
            return reroll || !current.HasValue || current == excluded || !weights.ContainsKey(current.Value)
                ? ChooseColor(weights, excluded) : current;
        }

        private EnemyGrid colorCacheGrid;
        private long colorCacheRevision = -1;
        private Bounds colorCachePlayerBounds;
        private Vector3 colorCachePlayerPosition;
        private readonly Bounds[] colorCacheEnemyBounds = new Bounds[GridModel.Columns * GridModel.Rows];
        private readonly bool[] colorCacheEnemyActive = new bool[GridModel.Columns * GridModel.Rows];
        private readonly bool[] colorCacheSpecialShields = new bool[GridModel.Columns * GridModel.Rows];
        private readonly bool[] cachedAllowedColumns = new bool[GridModel.Columns];
        private readonly List<Vector2> shotIntervals = new List<Vector2>(GridModel.Columns * GridModel.Rows + 1);
        private readonly List<Vector2> cachedReachableOrigins = new List<Vector2>(2);
        private Dictionary<EnemyColor, int> cachedColorWeights;
        private bool cachedYellowEligible;
        private bool yellowEligibilityDirty = true;
        private int cachedAllowedMask;
        public int ColorReachabilityBuildCount { get; private set; }
        public int ColorWeightBuildCount { get; private set; }

        private void RefreshColorChoices()
        {
            var playerBounds = player.HitBounds;
            var position = player.transform.position;
            bool modelChanged = colorCacheGrid != Grid || colorCacheRevision != Grid.Model.Revision;
            bool geometryChanged = modelChanged || !colorCachePlayerBounds.Equals(playerBounds) ||
                !colorCachePlayerPosition.Equals(position);
            bool shieldsChanged = false;
            // Exact world-space collision bounds also catch direct transform/scale changes
            // made by tests, previews or platform tuning, without relying on frame numbers.
            for (int column = 0; column < GridModel.Columns; column++)
            for (int row = 0; row < GridModel.Rows; row++)
            {
                int index = row * GridModel.Columns + column;
                var cell = Grid.Model.At(column, row);
                var enemy = cell != null ? Grid.View(cell.Id) : null;
                bool active = enemy != null && enemy.isActiveAndEnabled;
                var bounds = active ? enemy.HitBounds : default;
                bool specialShield = Grid.HasSpecialShield(cell);
                geometryChanged |= colorCacheEnemyActive[index] != active || !colorCacheEnemyBounds[index].Equals(bounds);
                shieldsChanged |= colorCacheSpecialShields[index] != specialShield;
                colorCacheEnemyActive[index] = active;
                colorCacheEnemyBounds[index] = bounds;
                colorCacheSpecialShields[index] = specialShield;
            }
            if (!geometryChanged && !shieldsChanged) return;
            int allowedMask = cachedAllowedMask;
            if (geometryChanged)
            {
                ColorReachabilityBuildCount++;
                shotIntervals.Clear();
                shotIntervals.Add(new Vector2(-HalfWidth, HalfWidth));
                float leftOffset = playerBounds.min.x - position.x;
                float rightOffset = playerBounds.max.x - position.x;
                for (int i = 0; i < colorCacheEnemyBounds.Length; i++)
                {
                    if (!colorCacheEnemyActive[i]) continue;
                    var bounds = colorCacheEnemyBounds[i];
                    if (bounds.max.y < playerBounds.min.y || bounds.min.y > playerBounds.max.y) continue;
                    HorizontalIntervals.Subtract(shotIntervals, bounds.min.x - rightOffset - .001f,
                        bounds.max.x - leftOffset + .001f);
                }
                ReachableComponent(shotIntervals, PlayerMovement.Wrap(position.x), cachedReachableOrigins);
                System.Array.Clear(cachedAllowedColumns, 0, cachedAllowedColumns.Length);
                allowedMask = 0;
                for (int column = 0; column < GridModel.Columns; column++)
                for (int row = 0; row < GridModel.Rows; row++)
                {
                    int index = row * GridModel.Columns + column;
                    if (!colorCacheEnemyActive[index]) continue;
                    var bounds = colorCacheEnemyBounds[index];
                    if (!IntersectsAny(cachedReachableOrigins, bounds.min.x - TongueShot.NormalHitRadius,
                        bounds.max.x + TongueShot.NormalHitRadius)) continue;
                    cachedAllowedColumns[column] = true;
                    allowedMask |= 1 << column;
                    break;
                }
            }
            if (modelChanged || shieldsChanged || allowedMask != cachedAllowedMask)
            {
                cachedColorWeights = Grid.PlayerColorWeights(cachedAllowedColumns);
                ColorWeightBuildCount++;
            }
            if (modelChanged || shieldsChanged) yellowEligibilityDirty = true;
            cachedAllowedMask = allowedMask;
            colorCacheGrid = Grid;
            colorCacheRevision = Grid.Model.Revision;
            colorCachePlayerBounds = playerBounds;
            colorCachePlayerPosition = position;
        }

        private bool HeldYellowEligible()
        {
            if (yellowEligibilityDirty)
            {
                cachedYellowEligible = cachedColorWeights.ContainsKey(EnemyColor.Yellow) ||
                    Grid.Model.ColorCount(EnemyColor.Yellow) > 0 && Grid.PlayerColorWeights().ContainsKey(EnemyColor.Yellow);
                yellowEligibilityDirty = false;
            }
            return cachedYellowEligible;
        }

        public List<Vector2> ReachableShotOrigins()
        {
            if (Grid == null) return new List<Vector2> { new Vector2(-HalfWidth, HalfWidth) };
            RefreshColorChoices();
            // Public callers retain their own mutable result; the gameplay path uses the buffers.
            return new List<Vector2>(cachedReachableOrigins);
        }

        private static void ReachableComponent(List<Vector2> intervals, float origin, List<Vector2> result)
        {
            result.Clear();
            if (intervals.Count == 0) return;
            intervals.Sort((a, b) => a.x.CompareTo(b.x));
            int current = -1;
            for (int i = 0; i < intervals.Count; i++)
                if (origin >= intervals[i].x && origin <= intervals[i].y)
                { current = i; break; }
            if (current < 0) return;
            var first = intervals[0];
            var last = intervals[intervals.Count - 1];
            bool wraps = first.x <= -HalfWidth + .0001f && last.y >= HalfWidth - .0001f;
            if (wraps && (current == 0 || current == intervals.Count - 1))
            {
                result.Add(first);
                if (intervals.Count > 1) result.Add(last);
            }
            else result.Add(intervals[current]);
        }

        private static bool IntersectsAny(List<Vector2> intervals, float left, float right)
        {
            foreach (var interval in intervals)
                if (right >= interval.x && left <= interval.y) return true;
            return false;
        }

    }
}
