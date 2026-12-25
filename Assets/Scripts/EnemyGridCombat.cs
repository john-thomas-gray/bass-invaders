using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class EnemyGridCombat
    {
        private readonly EnemyGrid grid;

        internal EnemyGridCombat(EnemyGrid grid) => this.grid = grid;

        private readonly List<PresentationCue> deaths = new List<PresentationCue>();
        public bool HasDeathEffects => deaths.Exists(effect => effect != null && !effect.Finished);

        public event System.Action FleetCleared;
        public event System.Action<EnemyColor> ColorCleared;
        public event System.Action<EnemyColor> EnemyDestroyed;
        public event System.Action<int, bool, int> MatchCleared;
        public event System.Action<EnemyColor> MatchColorScored;
        public event System.Action<int, bool, int> OrangeBurstCleared;

        internal void Dispose()
        {
            foreach (var effect in deaths)
                if (effect != null)
                {
                    if (Application.isPlaying) Object.Destroy(effect.gameObject);
                    else Object.DestroyImmediate(effect.gameObject);
                }
        }

        internal void AwardYellowConversionClear()
        {
            if (grid.Fleet.RemainingColorCount(EnemyColor.Yellow) != 0 || grid.Fleet.IsCleared(EnemyColor.Yellow)) return;
            grid.Fleet.MarkCleared(EnemyColor.Yellow);
            ColorCleared?.Invoke(EnemyColor.Yellow);
        }

        // Return the depth added to the shot's running peak, not the number killed.
        public int ClearMagicChain(int id, int multiplierBefore)
        {
            var enemy = grid.View(id);
            if (enemy == null) return 0;
            var color = enemy.Color;
            bool magicMimic = grid.Model.IsAttached(id) && !grid.Model.IsSpecialImitation(id);
            var depths = grid.Model.MatchingDepths(id, color, magicMimic);
            int addedDepth = 0;
            if (depths.Count >= 3)
                foreach (int depth in depths.Values) addedDepth = Mathf.Max(addedDepth, depth);
            ClearMatchingChain(depths, multiplierBefore);
            return addedDepth;
        }

        public int ClearMatchingChain(int id, EnemyColor color, int? magicOffset = null, bool orangeBurst = false,
            bool magicMimic = false, System.Action<PresentationCue> rootDefeat = null) =>
            ClearMatchingChain(grid.Model.MatchingDepths(id, color, magicMimic), magicOffset, orangeBurst, id, rootDefeat);

        private int ClearMatchingChain(Dictionary<int, int> depths, int? magicOffset, bool orangeBurst = false,
            int rootId = 0, System.Action<PresentationCue> rootDefeat = null)
        {
            var reverting = new List<GridEnemy>();
            var revealing = new HashSet<int>();
            var pendingReveals = new Queue<int>();
            void QueueAdjacentMimics(GridModel.Occupant enemy, EnemyColor copiedColor)
            {
                foreach (var neighbor in grid.Model.Neighbors(enemy.Column, enemy.Row))
                    if (!depths.ContainsKey(neighbor.Id) && grid.Model.IsSpecialImitation(neighbor.Id) &&
                        grid.Model.CopiedColor(neighbor.Id) == copiedColor && revealing.Add(neighbor.Id))
                        pendingReveals.Enqueue(neighbor.Id);
            }
            foreach (int clearedId in depths.Keys)
            {
                var removed = grid.Model.Find(clearedId);
                QueueAdjacentMimics(removed, removed.Color);
            }
            while (pendingReveals.Count > 0)
            {
                int mimicId = pendingReveals.Dequeue();
                QueueAdjacentMimics(grid.Model.Find(mimicId), grid.Model.CopiedColor(mimicId).Value);
            }
            var affectedHosts = new HashSet<int>();
            foreach (var view in grid.Views.Values)
            {
                if (!grid.Model.TryGetImitationTarget(view.Id, out var host)) continue;
                if (depths.ContainsKey(host.Id) && !depths.ContainsKey(view.Id)) reverting.Add(view);
                var hostGroup = grid.Model.HostGroup(view.Id);
                bool losesSupport = depths.ContainsKey(view.Id) || depths.ContainsKey(host.Id);
                foreach (var member in hostGroup)
                    if (depths.ContainsKey(member.Id)) losesSupport = true;
                if (losesSupport)
                    foreach (var member in hostGroup)
                        if (!depths.ContainsKey(member.Id)) affectedHosts.Add(member.Id);
            }
            var cleared = grid.Model.ClearMatchingChain(depths);
            bool earnsMultipliers = cleared.Count >= 3;
            var multipliers = new Dictionary<int, int>(depths);
            if (orangeBurst)
                foreach (int clearedId in cleared) multipliers[clearedId] = 5;
            else if (!earnsMultipliers)
                foreach (int clearedId in cleared) multipliers[clearedId] = 1;
            else if (magicOffset.HasValue)
            {
                int offset = Mathf.Max(0, magicOffset.Value);
                foreach (int clearedId in cleared) multipliers[clearedId] = offset + depths[clearedId];
            }
            deaths.RemoveAll(effect => effect == null || effect.Finished);
            var removedColors = new HashSet<EnemyColor>();
            foreach (int clearedId in cleared)
            {
                if (!grid.Views.TryGetValue(clearedId, out var enemy)) continue;
                removedColors.Add(enemy.Color);
                if (enemy.IsSpecial)
                    enemy.GetComponent<EnemyPresentation>()?.TempoDown();
                int animationDepth = depths[clearedId];
                var match = enemy.Visuals.Match(enemy.Color, animationDepth, multipliers[clearedId]);
                var defeat = enemy.Visuals.Defeat(enemy.Color, animationDepth, multipliers[clearedId], grid.Fleet.RemainingColorCount(enemy.Color) == 0);
                if (clearedId == rootId) rootDefeat?.Invoke(defeat);
                if (match != null) deaths.Add(match);
                if (defeat != null) deaths.Add(defeat);
                grid.RemoveClearedView(clearedId);
                enemy.Bind(null);
                EnemyDestroyed?.Invoke(enemy.Color);
                enemy.gameObject.SetActive(false);
                if (Application.isPlaying) Object.Destroy(enemy.gameObject);
                else Object.DestroyImmediate(enemy.gameObject);
            }
            foreach (var survivor in reverting)
                survivor.GetComponent<EnemyAbilities>()?.OnHostKilled();
            grid.DemoteUnsupportedHostGroups(affectedHosts);
            foreach (int survivorId in revealing)
                grid.RevealImitation(survivorId);
            if (cleared.Count > 0)
            {
                if (grid.GroupShield != null) grid.GroupShield.Refresh(grid);
                foreach (EnemyColor removedColor in System.Enum.GetValues(typeof(EnemyColor)))
                    if (removedColors.Contains(removedColor) && grid.Fleet.RemainingColorCount(removedColor) == 0)
                    {
                        grid.Fleet.MarkCleared(removedColor);
                        ColorCleared?.Invoke(removedColor);
                    }
                int scoreWeight = 0;
                foreach (int clearedId in cleared) scoreWeight += multipliers[clearedId];
                if (orangeBurst) OrangeBurstCleared?.Invoke(cleared.Count, grid.Fleet.RemainingCount == 0, scoreWeight);
                else
                {
                    MatchCleared?.Invoke(cleared.Count, grid.Fleet.RemainingCount == 0, scoreWeight);
                    // Score this contact first, then advance the combo before the next contact.
                    foreach (var removedColor in removedColors) MatchColorScored?.Invoke(removedColor);
                }
                if (grid.Fleet.RemainingCount == 0) FleetCleared?.Invoke();
            }
            return cleared.Count;
        }

        public bool FindMatchingHit(Vector3 origin, float fromLength, float toLength,
            EnemyColor color, float radius, out int id, out float hitLength, bool magic = false,
            ISet<int> excludedRows = null)
        {
            id = 0;
            hitLength = float.PositiveInfinity;
            bool found = false;
            if (grid.GroupShield != null && !magic)
            {
                grid.GroupShield.Refresh(grid);
                found = grid.GroupShield.FindHit(origin, fromLength, toLength, radius, out id, out hitLength, color);
            }
            foreach (var pair in grid.Views)
            {
                var enemy = pair.Value;
                if (enemy == null || !enemy.isActiveAndEnabled) continue;
                if (excludedRows != null && excludedRows.Contains(enemy.Row)) continue;
                var abilities = enemy.GetComponent<EnemyAbilities>();
                bool blocked = !magic && abilities != null && abilities.isActiveAndEnabled && abilities.ShieldActive &&
                    (abilities.YellowBlueShield ? color != EnemyColor.Yellow :
                    abilities.AbilityColor == EnemyColor.Blue && color != EnemyColor.Blue && color != enemy.Color);
                if (blocked && grid.GroupShield != null && grid.GroupShield.Protects(enemy.Id)) continue;
                if (!magic && !grid.Model.MatchesShot(enemy.Id, color) && !blocked) continue;
                var bounds = blocked ? abilities.ShieldBounds : enemy.HitBounds;
                if (origin.x + radius < bounds.min.x || origin.x - radius > bounds.max.x) continue;
                float near = bounds.min.y - origin.y;
                float far = bounds.max.y - origin.y;
                if (far < fromLength || near > toLength) continue;
                float contact = Mathf.Max(fromLength, near);
                if (contact > hitLength) continue;
                if (contact == hitLength && found)
                {
                    // Equal-height contacts go to the nearer center. At a centered gutter,
                    // prefer the shot's color, then the left column for a stable final tie.
                    var previous = grid.View(id);
                    float offset = Mathf.Abs(bounds.center.x - origin.x);
                    float previousOffset = Mathf.Abs(previous.HitBounds.center.x - origin.x);
                    if (Mathf.Abs(offset - previousOffset) > .00001f)
                    {
                        if (offset > previousOffset) continue;
                    }
                    else
                    {
                        bool matches = grid.Model.MatchesShot(enemy.Id, color);
                        bool previousMatches = grid.Model.MatchesShot(previous.Id, color);
                        if (matches != previousMatches) { if (!matches) continue; }
                        else if (enemy.Column >= previous.Column) continue;
                    }
                }
                found = true;
                id = pair.Key;
                hitLength = contact;
            }
            return found;
        }

        public enum TongueHitResult { Stopped, Deflected, PassThrough, ShieldAbsorbed, Revealed }

        public TongueHitResult ResolveTongueHit(int id, EnemyColor color, bool magic = false,
            System.Action<PresentationCue> rootDefeat = null)
        {
            if (!grid.Views.TryGetValue(id, out var enemy)) return TongueHitResult.PassThrough;
            if (magic) { ClearMagicChain(id, 0); return TongueHitResult.Stopped; }
            var abilities = enemy.GetComponent<EnemyAbilities>();
            if (grid.Model.IsAttached(id))
            {
                if (abilities != null && abilities.YellowBlueShield && abilities.ShieldActive && color != EnemyColor.Yellow)
                    return TongueHitResult.Deflected;
                if (color == EnemyColor.Yellow) { ClearMatchingChain(id, EnemyColor.Yellow, rootDefeat: rootDefeat); return TongueHitResult.Stopped; }
                if (abilities != null && abilities.RevealDisguise(color)) return TongueHitResult.Revealed;
            }
            if (grid.GroupShield != null)
            {
                grid.GroupShield.Refresh(grid);
                if (grid.GroupShield.Blocks(id, color)) return TongueHitResult.Deflected;
            }
            if (abilities != null && abilities.isActiveAndEnabled)
            {
                if (abilities.RevealDisguise(color)) return TongueHitResult.Revealed;
                if (abilities.Absorb(color)) return enemy.IsSpecial ? TongueHitResult.Stopped : TongueHitResult.ShieldAbsorbed;
            }
            ClearMatchingChain(id, color, rootDefeat: rootDefeat);
            return TongueHitResult.Stopped;
        }
    }
}
