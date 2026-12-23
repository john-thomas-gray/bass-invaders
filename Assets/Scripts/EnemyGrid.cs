using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class EnemyGrid : MonoBehaviour
    {
        [SerializeField, Min(0.01f)] private float spacing = 0.75f;
        private readonly AbilityBeatClock retreatClock = new AbilityBeatClock();
        private int lastRetreatBeat;
        [SerializeField] private GameObject missilePrefab;
        [SerializeField] private Sprite shieldSprite;
        public void ConfigureAbilities(GameObject missile, Sprite shield)
        { missilePrefab = missile; shieldSprite = shield; }
        public GridModel Model { get; } = new GridModel();
        private readonly Dictionary<int, GridEnemy> views = new Dictionary<int, GridEnemy>();
        public FleetState Fleet => Model.Fleet;
        public int SpecialGreenCount
        {
            get
            {
                int count = 0;
                foreach (var enemy in views.Values)
                    if (enemy != null && enemy.isActiveAndEnabled && enemy.IsSpecial && (enemy.GetComponent<EnemyAbilities>()?.AbilityColor ?? enemy.Color) == EnemyColor.Green)
                        count++;
                return count;
            }
        }
        public int RegularGreenCount => CountGreens(false);
        public int MovementGreenCount => CountGreens(true);
        private int CountGreens(bool includeSpecial)
        {
            int count = 0;
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = Model.At(column, row);
                if (cell == null) continue;
                var view = View(cell.Id);
                if ((view?.GetComponent<EnemyAbilities>()?.AbilityColor ?? cell.Color) == EnemyColor.Green && (includeSpecial || view?.IsSpecial != true)) count++;
            }
            return count;
        }
        public int ActiveGreenTempoCount
        {
            get
            {
                int count = 0;
                foreach (var enemy in views.Values)
                    if (enemy != null && enemy.isActiveAndEnabled &&
                        enemy.GetComponent<EnemyAbilities>()?.GreenTempoActive == true) count++;
                return count;
            }
        }
        private BlueGroupShield groupShield;
        private readonly List<PresentationCue> deaths = new List<PresentationCue>();
        public bool HasDeathEffects => deaths.Exists(effect => effect != null && !effect.Finished);
        public float Spacing => spacing;
        public BlueGroupShield GroupShield => groupShield;
        public List<EnemyColor> SeenColors() => Fleet.CopyColors();
        public bool IsColorCleared(EnemyColor color) => Fleet.IsCleared(color);
        public bool HasColorClearBar(EnemyColor color) => IsColorCleared(color);
        public bool AllColorClearBarsFilled => Fleet.AllColorsCleared;
        public void ResetColorClearStreak()
        {
            if (Fleet.ClearedColorCount == 0) return;
            var lostColors = Fleet.CopyColors().FindAll(Fleet.IsCleared);
            Fleet.ResetClearStreak();
            ColorClearStreakReset?.Invoke(lostColors);
        }
        public void BeginColorCycle()
        {
            GetComponent<EnemyRowSpawner>()?.CancelScheduledWarps();
            FinishFormationMotion();
            Fleet.ResetCycle();
        }
        public event System.Action FleetCleared;
        public event System.Action<EnemyColor> ColorCleared;
        public event System.Action<List<EnemyColor>> ColorClearStreakReset;
        public event System.Action<EnemyColor> EnemyDestroyed;
        public event System.Action<int, bool, int> MatchCleared;
        public event System.Action<EnemyColor> MatchColorScored;
        public event System.Action<int, bool, int> OrangeBurstCleared;
        public List<EnemyColor> SelectablePlayerColors(bool[] allowedColumns = null)
        {
            var choices = new List<EnemyColor>(PlayerColorWeights(allowedColumns).Keys);
            choices.Sort();
            return choices;
        }

        public int PlayerWeightCalculationCount { get; private set; }
        public Dictionary<EnemyColor, int> PlayerColorWeights(bool[] allowedColumns = null)
        {
            PlayerWeightCalculationCount++;
            var weights = new Dictionary<EnemyColor, int>();
            var eligible = new HashSet<EnemyColor>();
            var occupiedRows = new HashSet<int>();
            var barrier = SpecialShieldBarrierRows(out var shieldLineSizes);
            for (int column = 0; column < GridModel.Columns; column++)
                for (int row = 0; row < GridModel.Rows; row++)
                {
                    var enemy = Model.At(column, row);
                    if (enemy == null) continue;
                    occupiedRows.Add(row);
                    if (allowedColumns != null && (column >= allowedColumns.Length || !allowedColumns[column])) continue;
                    int weight = row + 1;
                    void AddChoice(EnemyColor color)
                    {
                        // Only hittable members earn the line bonus; hidden shields cannot boost a color.
                        bool exposedShield = shieldLineSizes.TryGetValue(enemy.Id, out int lineSize) && row == barrier[column];
                        int amount = exposedShield && color == enemy.Color ? weight * (1 + lineSize) : weight;
                        weights.TryGetValue(color, out int previous);
                        weights[color] = previous + amount;
                        if (row < barrier[column]) return;
                        eligible.Add(color);
                    }
                    AddChoice(enemy.Color);
                    if (Model.IsAttached(enemy.Id) && !Model.IsSpecialImitation(enemy.Id)) AddChoice(Model.CopiedColor(enemy.Id).Value);
                }
            foreach (var color in new List<EnemyColor>(weights.Keys))
                if (!eligible.Contains(color)) weights.Remove(color);
            bool boostGreen = occupiedRows.Count >= 6 && weights.ContainsKey(EnemyColor.Green) && Fleet.ColorCount(EnemyColor.Green) * 100 > Fleet.Count * 18;
            bool boostPurple = occupiedRows.Count >= 6 && weights.ContainsKey(EnemyColor.Purple) && Fleet.ColorCount(EnemyColor.Purple) * 100 > Fleet.Count * 18;
            if (boostGreen || boostPurple)
            {
                // Scale once so qualifying colors each receive exactly 1.75x their original weight.
                foreach (var color in new List<EnemyColor>(weights.Keys))
                    weights[color] *= color == EnemyColor.Green && boostGreen || color == EnemyColor.Purple && boostPurple ? 7 : 4;
            }
            return weights;
        }

        private int[] SpecialShieldBarrierRows(out Dictionary<int, int> lineSizes)
        {
            lineSizes = new Dictionary<int, int>();
            var barrier = new int[GridModel.Columns];
            for (int i = 0; i < barrier.Length; i++) barrier[i] = -1;
            var visited = new HashSet<int>();
            var pending = new Queue<GridModel.Occupant>();
            for (int column = 0; column < GridModel.Columns; column++)
            for (int row = 0; row < GridModel.Rows; row++)
            {
                var start = Model.At(column, row);
                if (!HasSpecialShield(start) || !visited.Add(start.Id)) continue;
                var component = new List<GridModel.Occupant>();
                pending.Enqueue(start);
                while (pending.Count > 0)
                {
                    var enemy = pending.Dequeue();
                    component.Add(enemy);
                    barrier[enemy.Column] = Mathf.Max(barrier[enemy.Column], enemy.Row);
                    // Shield lines connect at corners too; matching/promotion stay orthogonal.
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        var neighbor = Model.At(enemy.Column + dx, enemy.Row + dy);
                        if (HasSpecialShield(neighbor) && visited.Add(neighbor.Id)) pending.Enqueue(neighbor);
                    }
                }
                foreach (var enemy in component) lineSizes[enemy.Id] = component.Count;
            }
            return barrier;
        }
        internal bool HasSpecialShield(GridModel.Occupant enemy)
        {
            var view = enemy == null ? null : View(enemy.Id);
            if (view == null || !view.IsSpecial) return false;
            var ability = view.GetComponent<EnemyAbilities>();
            if (ability == null) return enemy.Color == EnemyColor.Blue;
            return ability.isActiveAndEnabled && ability.ShieldActive && (enemy.Color == EnemyColor.Blue || ability.YellowBlueShield);
        }
        public GridEnemy View(int id) => views.TryGetValue(id, out var enemy) ? enemy : null;
        private void Awake() => RegisterChildren();
        private void Update()
        {
            TickRetreat(Time.deltaTime);
            RefreshSpecials();
            RefreshMimicCoverage();
        }

        internal bool TutorialTimersDirty { get; set; }

        public void RefreshSpecials()
        {
            var visited = new HashSet<int>();
            foreach (var enemy in views.Values)
            {
                if (enemy == null || enemy.Color == EnemyColor.Orange || !visited.Add(enemy.Id)) continue;
                var group = Model.ColorGroup(enemy.Id);
                bool promotes = Model.PromotionCount(group) >= 3;
                foreach (var member in group)
                {
                    visited.Add(member.Id);
                    var view = View(member.Id);
                    if (!promotes || view.IsSpecial) continue;
                    view.Promote();
                    view.GetComponent<EnemyAbilities>()?.OnPromoted();
                    if (view.GetComponent<EnemyAbilities>()?.IsTransforming == true) continue;
                    var spawner = GetComponent<EnemyRowSpawner>();
                    if (spawner != null) spawner.ApplyAppearance(view);
                    else view.Visuals.Body.sprite = EnemyPlaceholderArt.Triangle;
                }
            }
            // Wait for complete groups so a freshly promoted enemy never takes a basic slot.
            if (Fleet.IsTutorial && TutorialTimersDirty)
            {
                TutorialTimersDirty = false;
                foreach (var enemy in views.Values)
                    if (enemy != null) enemy.GetComponent<EnemyAbilities>()?.TryScheduleTutorialTimer();
            }
            if (groupShield == null) groupShield = gameObject.AddComponent<BlueGroupShield>();
            groupShield.Refresh(this);
        }

        private void OnDestroy()
        {
            foreach (var effect in deaths)
                if (effect != null)
                {
                    if (Application.isPlaying) Destroy(effect.gameObject);
                    else DestroyImmediate(effect.gameObject);
                }
        }

        public void TickRetreat(float seconds)
        {
            var music = GetComponent<GameplayMusicPlayer>();
            if (music != null && (music.PreviewTime.HasValue || Application.isPlaying && music.Source.clip != null))
                retreatClock.Advance(seconds, music.BeatPosition, music.Source.clip != null ? music.Source.clip.GetInstanceID() : 0);
            else retreatClock.Advance(seconds);
            int currentBeat = Mathf.FloorToInt(retreatClock.Position + .00001f);
            if (FormationMoving)
            {
                // Formation motion owns the cells until landing; do not replay skipped retreat beats afterward.
                lastRetreatBeat = currentBeat;
                return;
            }
            while (lastRetreatBeat < currentBeat)
            {
                lastRetreatBeat++;
                var moved = Model.RetreatStep();
                foreach (var cell in moved)
                {
                    if (!views.TryGetValue(cell.Id, out var enemy)) continue;
                    enemy.SetCell(cell.Column, cell.Row);
                    enemy.transform.localPosition = CellPosition(cell.Column, cell.Row);
                }
                if (moved.Count > 0) ExplodeTouchingOranges();
                if (moved.Count == 0)
                {
                    lastRetreatBeat = currentBeat;
                    break;
                }
            }
        }
        public void RegisterChildren()
        {
            foreach (var enemy in GetComponentsInChildren<GridEnemy>())
                if (enemy.isActiveAndEnabled) Register(enemy);
        }
        public Vector3 CellPosition(int column, int row) => new Vector3((column - (GridModel.Columns - 1) * .5f) * spacing, -row * spacing, 0);

        public bool OccupiedHorizontalBounds(out float left, out float right)
        {
            left = right = 0;
            if (!Model.OccupiedColumns(out int first, out int last)) return false;
            left = transform.TransformPoint(CellPosition(first, 0) + Vector3.left * spacing * 0.5f).x;
            right = transform.TransformPoint(CellPosition(last, 0) + Vector3.right * spacing * 0.5f).x;
            return true;
        }

        public bool AlignForNewRow() => AlignForNewRow(GridModel.Columns);
        public bool AlignForNewRow(int rowWidth)
        {
            rowWidth = Mathf.Clamp(rowWidth, 1, GridModel.Columns);
            float worldSpacing = Mathf.Abs(transform.TransformVector(Vector3.right * spacing).x);
            if (worldSpacing <= 0) return false;
            float left = transform.TransformPoint(CellPosition(0, 0) + Vector3.left * spacing * 0.5f).x;
            float right = transform.TransformPoint(CellPosition(rowWidth - 1, 0) + Vector3.right * spacing * 0.5f).x;
            float excess = left < -PlayerMovement.HalfWidth ? left + PlayerMovement.HalfWidth :
                right > PlayerMovement.HalfWidth ? right - PlayerMovement.HalfWidth : 0;
            int shift = Mathf.Abs(excess) <= 0.00001f ? 0 :
                (int)Mathf.Sign(excess) * Mathf.CeilToInt((Mathf.Abs(excess) - 0.00001f) / worldSpacing);
            if (shift == 0) return true;
            if (!Model.TryShiftColumns(shift)) return false;
            // Opposite origin/column shifts preserve every survivor's world position.
            transform.position -= Vector3.right * shift * worldSpacing;
            foreach (var enemy in views.Values)
            {
                var cell = Model.Find(enemy.Id);
                enemy.SetCell(cell.Column, cell.Row);
                enemy.transform.localPosition = CellPosition(enemy.Column, enemy.Row);
            }
            return true;
        }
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
            entranceMusic = GetComponent<GameplayMusicPlayer>();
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
            if (OccupiedHorizontalBounds(out float left, out float right))
                transform.position -= Vector3.right * ((left + right) * .5f);
            // Stage each occupied row immediately beyond the visible playfield rim.
            float rim = PlayerMovement.HalfWidth + PlayfieldFrame.BoundaryLineWidth * .5f;
            for (int row = 0; row < GridModel.Rows; row++)
            {
                int first = GridModel.Columns, last = -1;
                for (int column = 0; column < GridModel.Columns; column++)
                {
                    if (Model.At(column, row) == null) continue;
                    first = Mathf.Min(first, column);
                    last = column;
                }
                if (last < 0) continue;
                bool fromLeft = row % 2 == 0;
                int leadingColumn = fromLeft ? last : first;
                Vector3 leadingEdge = CellPosition(leadingColumn, row) + Vector3.right * (fromLeft ? spacing : -spacing) * .5f;
                float edgeX = transform.TransformPoint(leadingEdge).x;
                float travel = (fromLeft ? -rim : rim) - edgeX;
                Vector3 offset = transform.InverseTransformVector(Vector3.right * travel);
                for (int column = first; column <= last; column++)
                {
                    var cell = Model.At(column, row);
                    var enemy = cell != null ? View(cell.Id) : null;
                    if (enemy == null) continue;
                    formationOffsets[enemy.Id] = offset;
                    enemy.transform.localPosition = CellPosition(column, row) + offset;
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
                var enemy = View(pair.Key);
                if (enemy != null)
                    enemy.transform.localPosition = CellPosition(enemy.Column, enemy.Row) + pair.Value * remaining;
            }
            if (!sideEntrance) GetComponent<EnemyRowSpawner>()?.AdvanceScheduledWarps(progress);
            if (descending) groupShield?.UpdateDescentPose();
            if (progress >= 1)
            {
                formationOffsets.Clear();
                foreach (var enemy in views.Values)
                    enemy.GetComponent<EnemyAbilities>()?.OnFormationLanded();
                RefreshSpecials();
                var session = GetComponent<GameSession>();
                session?.Player?.RefreshColor();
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
            if (!Model.TryDescend()) return false;
            sideEntrance = false;
            descending = animate;
            if (animate) BeginBeatMotion(DescentBeats);
            else formationMotion = null;
            foreach (var enemy in views.Values)
            {
                var cell = Model.Find(enemy.Id);
                var target = CellPosition(cell.Column, cell.Row);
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
            if (animate) groupShield?.Refresh(this);
            return true;
        }
        public bool Register(GridEnemy enemy)
        {
            if (views.ContainsKey(enemy.Id)) return true;
            if (!Model.TryAdd(enemy.Id, enemy.Color, enemy.Column, enemy.Row))
            {
                Debug.LogError("Invalid or occupied enemy cell: " + enemy.name, enemy);
                return false;
            }
            views.Add(enemy.Id, enemy);
            enemy.Visuals.Configure(enemy.Visuals.Body);
            enemy.Bind(this);
            enemy.transform.localPosition = CellPosition(enemy.Column, enemy.Row);
            if (missilePrefab != null && shieldSprite != null)
            {
                var abilities = enemy.GetComponent<EnemyAbilities>();
                if (abilities == null) abilities = enemy.gameObject.AddComponent<EnemyAbilities>();
                abilities.Configure(enemy, missilePrefab, shieldSprite);
                var session = GetComponent<GameSession>();
                abilities.Suspended = session != null && (session.IsPaused || session.State != GameSession.RunState.Playing);
            }
            return true;
        }
        public void Unregister(GridEnemy enemy)
        {
            Model.Remove(enemy.Id);
            views.Remove(enemy.Id);
            formationOffsets.Remove(enemy.Id);
            enemy.Bind(null);
        }
        public bool TryMove(int id, int column, int row)
        {
            if (!views.TryGetValue(id, out var enemy) || !Model.TryMove(id, column, row)) return false;
            enemy.SetCell(column, row);
            enemy.transform.localPosition = CellPosition(column, row);
            return true;
        }

        public bool TryOrangeSwap(int id)
        {
            var candidates = Model.OrangeSwapTargets(id);
            if (candidates.Count == 0) return false;
            var target = candidates[Random.Range(0, candidates.Count)];
            var orange = View(id);
            var other = View(target.Id);
            if (orange == null || other == null || !Model.TryOrangeSwap(id, target.Id)) return false;
            foreach (var enemy in new[] { orange, other })
            {
                var cell = Model.Find(enemy.Id);
                enemy.SetCell(cell.Column, cell.Row);
                enemy.transform.localPosition = CellPosition(cell.Column, cell.Row);
                enemy.GetComponent<EnemyPresentation>()?.PhaseIn(enemy.Color, EnemyColor.Orange);
            }
            RefreshSpecials();
            GetComponent<GameSession>()?.CheckPlayerContact();
            return true;
        }

        private void ExplodeTouchingOranges()
        {
            foreach (var enemy in new List<GridEnemy>(views.Values))
                if (enemy != null && View(enemy.Id) != null && enemy.Color == EnemyColor.Orange && Model.ColorGroup(enemy.Id).Count > 1)
                    ClearMatchingChain(enemy.Id, EnemyColor.Orange, null, true);
        }
        public bool SetColor(int id, EnemyColor color)
        {
            if (!views.TryGetValue(id, out var enemy)) return false;
            var previousColor = enemy.Color;
            if (!Model.SetColor(id, color)) return false;
            enemy.SetColor(color);
            var spawner = GetComponent<EnemyRowSpawner>();
            if (spawner != null) spawner.ApplyAppearance(enemy);
            if (previousColor == EnemyColor.Yellow && color != previousColor) AwardYellowConversionClear();
            return true;
        }

        private void AwardYellowConversionClear()
        {
            if (Fleet.RemainingColorCount(EnemyColor.Yellow) != 0 || Fleet.IsCleared(EnemyColor.Yellow)) return;
            Fleet.MarkCleared(EnemyColor.Yellow);
            ColorCleared?.Invoke(EnemyColor.Yellow);
        }

        // Return the depth added to the shot's running peak, not the number killed.
        public int ClearMagicChain(int id, int multiplierBefore)
        {
            var enemy = View(id);
            if (enemy == null) return 0;
            var color = enemy.Color;
            bool magicMimic = Model.IsAttached(id) && !Model.IsSpecialImitation(id);
            var depths = Model.MatchingDepths(id, color, magicMimic);
            int addedDepth = 0;
            if (depths.Count >= 3)
                foreach (int depth in depths.Values) addedDepth = Mathf.Max(addedDepth, depth);
            ClearMatchingChain(depths, multiplierBefore);
            return addedDepth;
        }

        public int ClearMatchingChain(int id, EnemyColor color, int? magicOffset = null, bool orangeBurst = false, bool magicMimic = false) =>
            ClearMatchingChain(Model.MatchingDepths(id, color, magicMimic), magicOffset, orangeBurst);

        private int ClearMatchingChain(Dictionary<int, int> depths, int? magicOffset, bool orangeBurst = false)
        {
            var reverting = new List<GridEnemy>();
            var revealing = new HashSet<int>();
            var pendingReveals = new Queue<int>();
            void QueueAdjacentMimics(GridModel.Occupant enemy, EnemyColor copiedColor)
            {
                foreach (var neighbor in Model.Neighbors(enemy.Column, enemy.Row))
                    if (!depths.ContainsKey(neighbor.Id) && Model.IsSpecialImitation(neighbor.Id) &&
                        Model.CopiedColor(neighbor.Id) == copiedColor && revealing.Add(neighbor.Id))
                        pendingReveals.Enqueue(neighbor.Id);
            }
            foreach (int clearedId in depths.Keys)
            {
                var removed = Model.Find(clearedId);
                QueueAdjacentMimics(removed, removed.Color);
            }
            while (pendingReveals.Count > 0)
            {
                int mimicId = pendingReveals.Dequeue();
                QueueAdjacentMimics(Model.Find(mimicId), Model.CopiedColor(mimicId).Value);
            }
            var affectedHosts = new HashSet<int>();
            foreach (var view in views.Values)
            {
                if (!Model.TryGetImitationTarget(view.Id, out var host)) continue;
                if (depths.ContainsKey(host.Id) && !depths.ContainsKey(view.Id)) reverting.Add(view);
                var hostGroup = Model.HostGroup(view.Id);
                bool losesSupport = depths.ContainsKey(view.Id) || depths.ContainsKey(host.Id);
                foreach (var member in hostGroup)
                    if (depths.ContainsKey(member.Id)) losesSupport = true;
                if (losesSupport)
                    foreach (var member in hostGroup)
                        if (!depths.ContainsKey(member.Id)) affectedHosts.Add(member.Id);
            }
            var cleared = Model.ClearMatchingChain(depths);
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
                if (!views.TryGetValue(clearedId, out var enemy)) continue;
                removedColors.Add(enemy.Color);
                if (enemy.IsSpecial)
                    enemy.GetComponent<EnemyPresentation>()?.TempoDown();
                int animationDepth = depths[clearedId];
                var match = enemy.Visuals.Match(enemy.Color, animationDepth, multipliers[clearedId]);
                var defeat = enemy.Visuals.Defeat(enemy.Color, animationDepth, multipliers[clearedId], Fleet.RemainingColorCount(enemy.Color) == 0);
                if (match != null) deaths.Add(match);
                if (defeat != null) deaths.Add(defeat);
                views.Remove(clearedId);
                enemy.Bind(null);
                EnemyDestroyed?.Invoke(enemy.Color);
                enemy.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(enemy.gameObject);
                else DestroyImmediate(enemy.gameObject);
            }
            foreach (var survivor in reverting)
                survivor.GetComponent<EnemyAbilities>()?.OnHostKilled();
            DemoteUnsupportedHostGroups(affectedHosts);
            foreach (int survivorId in revealing)
                RevealImitation(survivorId);
            if (cleared.Count > 0)
            {
                if (groupShield != null) groupShield.Refresh(this);
                foreach (EnemyColor removedColor in System.Enum.GetValues(typeof(EnemyColor)))
                    if (removedColors.Contains(removedColor) && Fleet.RemainingColorCount(removedColor) == 0)
                    {
                        Fleet.MarkCleared(removedColor);
                        ColorCleared?.Invoke(removedColor);
                    }
                int scoreWeight = 0;
                foreach (int clearedId in cleared) scoreWeight += multipliers[clearedId];
                if (orangeBurst) OrangeBurstCleared?.Invoke(cleared.Count, Fleet.RemainingCount == 0, scoreWeight);
                else
                {
                    MatchCleared?.Invoke(cleared.Count, Fleet.RemainingCount == 0, scoreWeight);
                    // Score this contact first, then advance the combo before the next contact.
                    foreach (var removedColor in removedColors) MatchColorScored?.Invoke(removedColor);
                }
                if (Fleet.RemainingCount == 0) FleetCleared?.Invoke();
            }
            return cleared.Count;
        }

        public bool CompleteImitation(int id) => CompleteImitation(id, out _);

        public bool CompleteImitation(int id, out List<int> joinedGroup)
        {
            joinedGroup = new List<int>();
            if (!Model.TryGetImitationTarget(id, out var target)) return false;
            if (!Model.CompleteImitation(id)) return false;
            foreach (var member in Model.ColorGroup(id)) joinedGroup.Add(member.Id);
            return true;
        }

        private long mimicCoverageRevision = -1;
        private bool refreshingMimics;
        private readonly List<GridEnemy> mimicViews = new List<GridEnemy>(GridModel.Columns * GridModel.Rows);
        public int MimicCoverageBuildCount { get; private set; }

        public void RefreshMimicCoverage()
        {
            if (refreshingMimics || mimicCoverageRevision == Model.Revision) return;
            refreshingMimics = true;
            try
            {
                RefreshMimicCoverageCore();
                // Conversions and detachments may have advanced the revision while resolving.
                mimicCoverageRevision = Model.Revision;
                MimicCoverageBuildCount++;
            }
            finally { refreshingMimics = false; }
        }

        private void RefreshMimicCoverageCore()
        {
            mimicViews.Clear();
            mimicViews.AddRange(views.Values);
            // Detach unsupported chains to a fixed point before counting any promotion support.
            bool detached;
            do
            {
                detached = false;
                foreach (var view in mimicViews)
                {
                    if (!Model.IsAttached(view.Id) || Model.HasHostConnection(view.Id)) continue;
                    if (!Model.TryGetImitationTarget(view.Id, out var host)) continue;
                    Model.RevertImitation(view.Id);
                    view.GetComponent<EnemyAbilities>()?.OnHostKilled();
                    DemoteUnsupportedHostGroups(new[] { host.Id });
                    detached = true;
                }
            } while (detached);
            foreach (var view in mimicViews)
            {
                if (!Model.IsAttached(view.Id)) continue;
                if (Model.IsSpecialImitation(view.Id)) continue;
                if (Model.ConvertIfCovered(view.Id))
                {
                    view.SetColor(Model.Find(view.Id).Color);
                    view.GetComponent<EnemyAbilities>()?.RefreshIdentity();
                    RefreshSpecials();
                    AwardYellowConversionClear();
                }
            }
            if (groupShield != null) groupShield.Refresh(this);
        }

        public bool RevealImitation(int id)
        {
            if (!Model.IsAttached(id) || !Model.IsSpecialImitation(id) || !Model.TryGetImitationTarget(id, out _)) return false;
            var previousGroup = Model.HostGroup(id);
            if (!Model.RevertImitation(id)) return false;
            var mimic = View(id);
            mimic.SetImitationColor(EnemyColor.Yellow);
            mimic.GetComponent<EnemyAbilities>()?.OnHostKilled();
            RefreshMimicCoverage();
            var affectedHosts = new List<int>();
            foreach (var previous in previousGroup)
                if (previous.Id != id) affectedHosts.Add(previous.Id);
            DemoteUnsupportedHostGroups(affectedHosts);
            RefreshSpecials();
            return true;
        }

        private void DemoteUnsupportedHostGroups(IEnumerable<int> candidates)
        {
            var visited = new HashSet<int>();
            foreach (int candidate in candidates)
            {
                if (Model.Find(candidate) == null || !visited.Add(candidate)) continue;
                var group = Model.ColorGroup(candidate);
                foreach (var member in group) visited.Add(member.Id);
                if (Model.PromotionCount(group) >= 3) continue;
                foreach (var member in group)
                {
                    var view = View(member.Id);
                    if (view == null || !view.IsSpecial || Model.IsSpecialImitation(member.Id)) continue;
                    view.Demote();
                    view.GetComponent<EnemyAbilities>()?.OnDemoted();
                    GetComponent<EnemyRowSpawner>()?.ApplyAppearance(view);
                }
            }
        }

        public void BeginYellowGroupPulse(IEnumerable<int> joinedGroup, float arrivalSeconds, float returnSeconds)
        {
            YellowGroupPulse.Ensure(this).Begin(this, joinedGroup, arrivalSeconds, returnSeconds);
        }

        public bool FindMatchingHit(Vector3 origin, float fromLength, float toLength,
            EnemyColor color, float radius, out int id, out float hitLength, bool magic = false,
            ISet<int> excludedRows = null)
        {
            id = 0;
            hitLength = float.PositiveInfinity;
            bool found = false;
            if (groupShield != null && !magic)
            {
                groupShield.Refresh(this);
                found = groupShield.FindHit(origin, fromLength, toLength, radius, out id, out hitLength, color);
            }
            foreach (var pair in views)
            {
                var enemy = pair.Value;
                if (enemy == null || !enemy.isActiveAndEnabled) continue;
                if (excludedRows != null && excludedRows.Contains(enemy.Row)) continue;
                var abilities = enemy.GetComponent<EnemyAbilities>();
                bool blocked = !magic && abilities != null && abilities.isActiveAndEnabled && abilities.ShieldActive &&
                    (abilities.YellowBlueShield ? color != EnemyColor.Yellow :
                    abilities.AbilityColor == EnemyColor.Blue && color != EnemyColor.Blue && color != enemy.Color);
                if (blocked && groupShield != null && groupShield.Protects(enemy.Id)) continue;
                if (!magic && !Model.MatchesShot(enemy.Id, color) && !blocked) continue;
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
                    var previous = View(id);
                    float offset = Mathf.Abs(bounds.center.x - origin.x);
                    float previousOffset = Mathf.Abs(previous.HitBounds.center.x - origin.x);
                    if (Mathf.Abs(offset - previousOffset) > .00001f)
                    {
                        if (offset > previousOffset) continue;
                    }
                    else
                    {
                        bool matches = Model.MatchesShot(enemy.Id, color);
                        bool previousMatches = Model.MatchesShot(previous.Id, color);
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

        public TongueHitResult ResolveTongueHit(int id, EnemyColor color, bool magic = false)
        {
            if (!views.TryGetValue(id, out var enemy)) return TongueHitResult.PassThrough;
            if (magic) { ClearMagicChain(id, 0); return TongueHitResult.Stopped; }
            var mimic = enemy.GetComponent<EnemyAbilities>();
            if (Model.IsAttached(id))
            {
                if (mimic != null && mimic.YellowBlueShield && mimic.ShieldActive && color != EnemyColor.Yellow)
                    return TongueHitResult.Deflected;
                if (color == EnemyColor.Yellow) { ClearMatchingChain(id, EnemyColor.Yellow); return TongueHitResult.Stopped; }
                if (mimic != null && mimic.RevealDisguise(color)) return TongueHitResult.Revealed;
            }
            if (!magic && groupShield != null)
            {
                groupShield.Refresh(this);
                if (groupShield.Blocks(id, color)) return TongueHitResult.Deflected;
            }
            var abilities = enemy.GetComponent<EnemyAbilities>();
            if (!magic && abilities != null && abilities.isActiveAndEnabled && abilities.RevealDisguise(color)) return TongueHitResult.Revealed;
            if (!magic && abilities != null && abilities.isActiveAndEnabled && abilities.Absorb(color))
                return enemy.IsSpecial ? TongueHitResult.Stopped : TongueHitResult.ShieldAbsorbed;
            if (magic) ClearMagicChain(id, 0);
            else ClearMatchingChain(id, color);
            return TongueHitResult.Stopped;
        }
    }
}
