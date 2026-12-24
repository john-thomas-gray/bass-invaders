using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class EnemyGridFormation
    {
        private readonly EnemyGrid grid;

        internal EnemyGridFormation(EnemyGrid grid) => this.grid = grid;

        private readonly Dictionary<int, Vector3> formationOffsets = new Dictionary<int, Vector3>();
        internal sealed class FormationMotion
        {
            internal float Duration { get; }
            internal float Elapsed { get; private set; }
            internal float Remaining => Duration - Elapsed;
            internal float Progress => Elapsed / Duration;
            internal bool Active => Elapsed < Duration;
            internal FormationMotion(float duration) { Duration = Mathf.Max(.01f, duration); }
            internal void Advance(float amount)
            {
                Elapsed = Mathf.Min(Duration, Elapsed + Mathf.Max(0, amount));
                if (Duration - Elapsed < .00001f) Elapsed = Duration;
            }
        }
        internal void RemoveEnemy(int id) => formationOffsets.Remove(id);

        private FormationMotion formationMotion;
        private bool sideEntrance, descending;
        private GameplayMusicPlayer entranceMusic;
        private AudioClip entranceClip;
        private bool entranceUsesMusic, entrancePreview;
        private float entrancePlaybackSeconds;
        public bool FormationMoving => formationMotion?.Active == true;
        public bool SpecialFleetEntering => sideEntrance && FormationMoving;
        internal FormationMotion ActiveDescent => FormationMoving && descending ? formationMotion : null;
        internal int DescentDirection(int id) => ActiveDescent != null && formationOffsets.TryGetValue(id, out var offset)
            ? (int)Mathf.Sign(offset.y) : 0;
        internal Vector3 DescentOffset(int id) => ActiveDescent != null && formationOffsets.TryGetValue(id, out var offset)
            ? offset * (1 - formationMotion.Progress) : Vector3.zero;
        public const int FleetEntranceBeats = 1;
        public const int DescentBeats = FleetEntranceBeats;

        private void BeginFleetMotion(bool fromSides)
        {
            FinishFormationMotion();
            sideEntrance = fromSides;
            descending = false;
            BeginBeatMotion(FleetEntranceBeats);
        }

        private void BeginBeatMotion(int beats)
        {
            formationMotion = new FormationMotion(beats);
            entranceMusic = grid.GetComponent<GameplayMusicPlayer>();
            entranceUsesMusic = false;
            EntranceBeatDelta(0);
        }

        public void BeginWarpEntrance() => BeginFleetMotion(false);

        internal void BeginRowWarp()
        {
            if (FormationMoving) return;
            sideEntrance = descending = false;
            BeginBeatMotion(DescentBeats);
        }

        public void BeginSideEntrance()
        {
            BeginFleetMotion(true);
            // Center the occupied span, including formations with empty edge columns.
            if (grid.OccupiedHorizontalBounds(out float left, out float right))
                grid.transform.position -= Vector3.right * ((left + right) * .5f);
            // Stage each occupied row immediately beyond the visible playfield rim.
            float rim = PlayerMovement.HalfWidth + PlayfieldFrame.BoundaryLineWidth * .5f;
            for (int row = 0; row < GridModel.Rows; row++)
            {
                int first = GridModel.Columns, last = -1;
                for (int column = 0; column < GridModel.Columns; column++)
                {
                    if (grid.Model.At(column, row) == null) continue;
                    first = Mathf.Min(first, column);
                    last = column;
                }
                if (last < 0) continue;
                bool fromLeft = row % 2 == 0;
                int leadingColumn = fromLeft ? last : first;
                Vector3 leadingEdge = grid.CellPosition(leadingColumn, row) + Vector3.right * (fromLeft ? grid.Spacing : -grid.Spacing) * .5f;
                float edgeX = grid.transform.TransformPoint(leadingEdge).x;
                float travel = (fromLeft ? -rim : rim) - edgeX;
                Vector3 offset = grid.transform.InverseTransformVector(Vector3.right * travel);
                for (int column = first; column <= last; column++)
                {
                    var cell = grid.Model.At(column, row);
                    var enemy = cell != null ? grid.View(cell.Id) : null;
                    if (enemy == null) continue;
                    formationOffsets[enemy.Id] = offset;
                    enemy.transform.localPosition = grid.CellPosition(column, row) + offset;
                }
            }
        }

        private float EntranceBeatDelta(float seconds)
        {
            float beatDuration = entranceMusic != null ? entranceMusic.BeatDuration : AbilityBeatClock.DefaultBeatSeconds;
            float fallback = Mathf.Max(0, seconds) / Mathf.Max(.0001f, beatDuration);
            if (entranceMusic == null || !entranceMusic.BeatClockRunning)
            {
                entranceUsesMusic = false;
                return fallback;
            }
            float now = entranceMusic.PlaybackSeconds;
            bool sameClock = entranceUsesMusic && entranceClip == entranceMusic.Source.clip &&
                entrancePreview == entranceMusic.PreviewTime.HasValue && now >= entrancePlaybackSeconds - .05f;
            if (sameClock) now = Mathf.Max(now, entrancePlaybackSeconds);
            float beats = sameClock ? Mathf.Max(0, entranceMusic.BeatPositionAtTime(now) -
                entranceMusic.BeatPositionAtTime(entrancePlaybackSeconds)) : fallback;
            entrancePlaybackSeconds = now;
            entranceClip = entranceMusic.Source.clip;
            entrancePreview = entranceMusic.PreviewTime.HasValue;
            entranceUsesMusic = true;
            return beats;
        }

        public void TickFormationMotion(float seconds)
        {
            if (!FormationMoving) return;
            formationMotion.Advance(EntranceBeatDelta(seconds));
            ApplyFormationMotion();
        }

        private void ApplyFormationMotion()
        {
            float progress = formationMotion.Progress;
            float remaining = 1 - progress;
            if (sideEntrance) remaining *= remaining; // Ease out to a complete stop at the center.
            foreach (var pair in formationOffsets)
            {
                var enemy = grid.View(pair.Key);
                if (enemy != null)
                    enemy.transform.localPosition = grid.CellPosition(enemy.Column, enemy.Row) + pair.Value * remaining;
            }
            if (!sideEntrance) grid.GetComponent<EnemyRowSpawner>()?.AdvanceScheduledWarps(progress);
            if (descending) grid.GroupShield?.UpdateDescentPose();
            if (progress >= 1)
            {
                formationOffsets.Clear();
                foreach (var enemy in grid.Views.Values)
                    enemy.GetComponent<EnemyAbilities>()?.OnFormationLanded();
                grid.RefreshSpecials();
                var session = grid.GetComponent<GameSession>();
                session?.Player?.Combat.RefreshColor();
                session?.CheckPlayerContact();
            }
        }

        public void FinishFormationMotion()
        {
            if (!FormationMoving) return;
            formationMotion.Advance(formationMotion.Remaining);
            ApplyFormationMotion();
        }

        public bool TryDescend(bool animate = false)
        {
            FinishFormationMotion();
            if (!grid.Model.TryDescend()) return false;
            sideEntrance = false;
            descending = animate;
            if (animate) BeginBeatMotion(DescentBeats);
            else formationMotion = null;
            foreach (var enemy in grid.Views.Values)
            {
                var cell = grid.Model.Find(enemy.Id);
                var target = grid.CellPosition(cell.Column, cell.Row);
                Vector3 offset = enemy.transform.localPosition - target;
                enemy.SetCell(cell.Column, cell.Row);
                if (animate && Mathf.Abs(offset.y) > .001f)
                {
                    formationOffsets[enemy.Id] = offset;
                    enemy.transform.localPosition = target + offset;
                    var ability = enemy.GetComponent<EnemyAbilities>();
                    if (offset.y > 0 && (ability?.AbilityColor ?? enemy.Color) == EnemyColor.Green)
                        enemy.GetComponent<EnemyPresentation>()?.BeginDescentPulse(formationMotion);
                }
                else enemy.transform.localPosition = target;
            }
            if (animate) grid.GroupShield?.Refresh(grid);
            return true;
        }
    }
}
