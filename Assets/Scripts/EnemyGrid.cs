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
        [SerializeField] private EnemyContactSettings contactFeedback = new EnemyContactSettings();
        public EnemyContactSettings ContactFeedback => contactFeedback ??= new EnemyContactSettings();
        public void ConfigureAbilities(GameObject missile, Sprite shield)
        { missilePrefab = missile; shieldSprite = shield; }
        public GridModel Model { get; } = new GridModel();
        private GameSession session;
        internal PlayerMovement SubscribedPlayer { get; set; }
        internal PlayerMovement Player
        {
            get
            {
                var player = session != null && session.Player != null ? session.Player : SubscribedPlayer;
                return player != null && player.gameObject.activeInHierarchy ? player : null;
            }
        }
        private readonly Dictionary<int, GridEnemy> views = new Dictionary<int, GridEnemy>();
        public FleetState Fleet => Model.Fleet;
        internal IReadOnlyDictionary<int, GridEnemy> Views => views;
        internal void RemoveClearedView(int id) => views.Remove(id);
        private EnemyGridCombat combat;
        public EnemyGridCombat Combat => combat ??= new EnemyGridCombat(this);
        private EnemyGridFormation formation;
        public EnemyGridFormation Formation => formation ??= new EnemyGridFormation(this);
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
            Formation.FinishFormationMotion();
            Fleet.ResetCycle();
        }
        public event System.Action<List<EnemyColor>> ColorClearStreakReset;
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

        private long promotionRevision = -1;
        public int PromotionScanCount { get; private set; }
        internal bool TutorialTimersDirty { get; set; }

        public void RefreshSpecials()
        {
            RefreshPromotions();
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

        private void RefreshPromotions()
        {
            long revision = Model.Revision;
            if (promotionRevision == revision) return;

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
                    var ability = view.GetComponent<EnemyAbilities>();
                    ability?.OnPromoted();
                    if (ability?.IsTransforming == true) continue;
                    var spawner = GetComponent<EnemyRowSpawner>();
                    if (spawner != null) spawner.ApplyAppearance(view);
                    else view.Visuals.Body.sprite = EnemyPlaceholderArt.Triangle;
                }
            }
            // A Yellow promotion can complete an imitation and qualify a group we already checked.
            promotionRevision = revision;
            PromotionScanCount++;
        }

        private void OnDestroy() => combat?.Dispose();

        public void TickRetreat(float seconds)
        {
            var music = GetComponent<GameplayMusicPlayer>();
            if (music != null && (music.PreviewTime.HasValue || Application.isPlaying && music.Source.clip != null))
                retreatClock.Advance(seconds, music.BeatPosition, music.Source.clip != null ? music.Source.clip.GetInstanceID() : 0);
            else retreatClock.Advance(seconds);
            int currentBeat = Mathf.FloorToInt(retreatClock.Position + .00001f);
            if (Formation.FormationMoving)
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
                session = GetComponent<GameSession>();
                abilities.Suspended = session != null && (session.IsPaused || session.State != GameSession.RunState.Playing);
            }
            return true;
        }
        public void Unregister(GridEnemy enemy)
        {
            Model.Remove(enemy.Id);
            views.Remove(enemy.Id);
            formation?.RemoveEnemy(enemy.Id);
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
                    Combat.ClearMatchingChain(enemy.Id, EnemyColor.Orange, null, true);
        }
        public bool SetColor(int id, EnemyColor color)
        {
            if (!views.TryGetValue(id, out var enemy)) return false;
            var previousColor = enemy.Color;
            if (!Model.SetColor(id, color)) return false;
            enemy.SetColor(color);
            var spawner = GetComponent<EnemyRowSpawner>();
            if (spawner != null) spawner.ApplyAppearance(enemy);
            if (previousColor == EnemyColor.Yellow && color != previousColor) Combat.AwardYellowConversionClear();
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
                    Combat.AwardYellowConversionClear();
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

        internal void DemoteUnsupportedHostGroups(IEnumerable<int> candidates)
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

    }
}
