using UnityEngine;

namespace CandyCruisers
{
    // A portal materializes an enemy only after its telegraph completes.
    public sealed class SummonPortal : MonoBehaviour
    {
        private EnemyGrid grid;
        private GridEnemy source;
        private bool scheduled, preview;
        private LineRenderer rift;
        private Color tint;
        private float progress, disperseAge, tintStartProgress;
        public const int WarpBeats = 3;
        public const float ColorCompletionProgress = .95f;
        private const float ColorFadeStartProgress = .5f;
        internal const int RiftPointCount = 65;
        public EnemyColor SpawnColor { get; private set; }
        public float Progress => progress;
        public Vector2Int Cell { get; private set; }
        public bool Dispersing { get; private set; }
        public bool IsScheduled => scheduled;
        public bool IsValid => !Dispersing && grid != null && grid.gameObject.activeInHierarchy &&
            GridModel.InBounds(Cell.x, Cell.y) && grid.Model.At(Cell.x, Cell.y) == null &&
            (scheduled ? grid.Fleet.IsSpawnReserved(Cell.x, Cell.y, SpawnColor) :
                !grid.Fleet.IsSpawnReserved(Cell.x, Cell.y) && source != null && source.isActiveAndEnabled &&
                grid.Model.Find(source.Id) != null &&
                (source.GetComponent<EnemyAbilities>()?.AbilityColor ?? source.Color) == EnemyColor.Purple);

        public static SummonPortal Create(EnemyGrid grid, GridEnemy source, Vector2Int cell, EnemyColor spawnColor) =>
            Create(grid, source, cell, spawnColor, source.Visuals.Body, false);

        internal static SummonPortal CreateScheduled(EnemyGrid grid, Vector2Int cell, EnemyColor spawnColor, SpriteRenderer appearance) =>
            Create(grid, null, cell, spawnColor, appearance, true);

        internal static SummonPortal CreatePreview(EnemyGrid grid, EnemyColor color, SpriteRenderer appearance) =>
            Create(grid, null, Vector2Int.zero, color, appearance, true, true);

        private static SummonPortal Create(EnemyGrid grid, GridEnemy source, Vector2Int cell, EnemyColor spawnColor,
            SpriteRenderer appearance, bool scheduled, bool preview = false)
        {
            var go = new GameObject("Purple summoning portal", typeof(LineRenderer), typeof(SummonPortal));
            go.transform.SetParent(grid.transform, false);
            go.transform.localPosition = grid.CellPosition(cell.x, cell.y);
            var portal = go.GetComponent<SummonPortal>();
            portal.grid = grid;
            portal.source = source;
            portal.scheduled = scheduled;
            portal.preview = preview;
            portal.Cell = cell;
            // Retarget from the authored colors so editing a live portal never tints an already adjusted blend.
            portal.tint = scheduled ? GamePalette.GetBaseColor(spawnColor) :
                Color.Lerp(GamePalette.GetBaseColor(source != null && source.GetComponent<EnemyAbilities>()?.IsDisguised == true
                    ? EnemyColor.Yellow : EnemyColor.Purple), Color.white, .25f);
            portal.SpawnColor = spawnColor;
            portal.rift = go.GetComponent<LineRenderer>();
            portal.rift.sharedMaterial = EnemyPresentation.StableEffectMaterial(appearance);
            portal.rift.useWorldSpace = false;
            Shake.Bind(go.transform, PaletteCategory.Warp);
            portal.rift.positionCount = RiftPointCount;
            portal.rift.sortingLayerID = appearance.sortingLayerID;
            portal.rift.sortingOrder = appearance.sortingOrder + 2;
            if (!scheduled)
            {
                grid.Model.Updated += portal.Validate;
                grid.Model.ColumnsShifted += portal.ShiftColumns;
            }
            portal.SetProgress(0);
            return portal;
        }

        private void ShiftColumns(int offset)
        {
            Cell += Vector2Int.right * offset;
            transform.localPosition = grid.CellPosition(Cell.x, Cell.y);
            if (!GridModel.InBounds(Cell.x, Cell.y)) Disperse();
        }
        private void Unsubscribe()
        {
            if (grid == null) return;
            grid.Model.Updated -= Validate;
            grid.Model.ColumnsShifted -= ShiftColumns;
        }
        private void Validate()
        {
            if (preview) return;
            if (!IsValid) { Disperse(); return; }
            if (grid.GetComponent<GameSession>()?.IsPaused != true)
                grid.GetComponent<EnemyRowSpawner>()?.RefreshSummonColor(this);
        }
        private Color CurrentTint => ArrivalTint(tint, SpawnColor, progress, tintStartProgress);

        private static Color ArrivalTint(Color initialTint, EnemyColor spawnColor, float progress, float tintStartProgress = 0) =>
            Color.Lerp(initialTint, GamePalette.GetBaseColor(spawnColor), Mathf.SmoothStep(0, 1,
                Mathf.InverseLerp(Mathf.Max(ColorFadeStartProgress, tintStartProgress), ColorCompletionProgress, progress)));
        internal void Retarget(EnemyColor color)
        {
            tint = CurrentTint;
            tintStartProgress = progress;
            SpawnColor = color;
            Draw();
        }
        public void SetProgress(float value)
        {
            if (Dispersing) return;
            progress = Mathf.Clamp01(value);
            Validate();
            Draw();
        }
        public void Disperse()
        {
            if (Dispersing) return;
            Dispersing = true;
            Unsubscribe();
            ReleaseReservation();
            if (source != null) source.GetComponent<EnemyPresentation>()?.SetSummonChannel(false, 0);
            Draw();
        }
        private void Update() => Tick(Time.deltaTime);
        public void Tick(float seconds)
        {
            if (!Dispersing && !scheduled) Validate();
            var session = grid != null ? grid.GetComponent<GameSession>() : null;
            if (!Dispersing || !preview && session != null && session.IsPaused)
            {
                transform.localScale = GamePalette.SquashScale3(PaletteCategory.Warp);
                if (GamePalette.FlickerActive(PaletteCategory.Warp)) RefreshPalette();
                return;
            }
            disperseAge += Mathf.Max(0, seconds);
            Draw();
            if (disperseAge >= .35f)
            {
                gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(gameObject);
            }
        }
        internal void RefreshPalette()
        {
            var color = GamePalette.Tint(CurrentTint, PaletteCategory.Warp);
            color.a *= Mathf.Lerp(.2f, 1, progress) * (1 - Mathf.Clamp01(disperseAge / .35f));
            rift.startColor = rift.endColor = color;
        }

        private void Draw()
        {
            transform.localScale = GamePalette.SquashScale3(PaletteCategory.Warp);
            RefreshPalette();
            float fade = Mathf.Clamp01(disperseAge / .35f);
            float radius = Mathf.Lerp(.08f, .38f, progress) + fade * .4f;
            rift.startWidth = rift.endWidth = Mathf.Lerp(.018f, .055f, progress) * (1 - fade);
            for (int i = 0; i < rift.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / (rift.positionCount - 1);
                float ripple = 1 + .10f * Mathf.Sin(i * 7 + progress * 90 + fade * 12);
                var point = new Vector3(Mathf.Cos(angle) * .7f, Mathf.Sin(angle), 0) * (radius * ripple);
                rift.SetPosition(i, point);
            }
        }
        private void ReleaseReservation()
        {
            if (scheduled && !preview && grid != null) grid.Fleet.ReleaseSpawn(Cell.x, Cell.y, SpawnColor);
        }
        private void OnDestroy()
        {
            Unsubscribe();
            if (!Dispersing) ReleaseReservation();
        }
    }
}
