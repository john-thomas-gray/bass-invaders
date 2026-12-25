using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class BlueGroupShield : MonoBehaviour
    {
        private struct Edge
        {
            public Vector2Int From, To;
            public Vector3 A, B;
            public int Owner;
            public bool Traced;
        }
        private readonly List<Edge> edges = new List<Edge>();
        private readonly List<List<int>> contours = new List<List<int>>();
        private int contourCount;
        private int activeEdgeCount, activeContourCount;
        private readonly List<ShieldTrace> traces = new List<ShieldTrace>();
        private readonly List<EnemyAbilities> traceSources = new List<EnemyAbilities>();
        private EnemyGrid grid;
        private Mesh band;
        private MeshRenderer bandRenderer;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Vector2> bandInsets = new List<Vector2>();
        private Vector2 bandSquash = Vector2.one;
        private readonly List<int> vertexOwners = new List<int>();
        private readonly List<Vector3> posedVertices = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        // Each strip has only three colors: blue, a shared corner, and yellow.
        private readonly List<byte> colorIndices = new List<byte>();
        private readonly Color[] bandColors = new Color[9 * 3];
        private readonly Color[] displayedColors = new Color[9 * 3];
        private bool bandFlickering;
        private readonly List<int> triangles = new List<int>();
        private readonly HashSet<int> protectedIds = new HashSet<int>();
        private readonly HashSet<int> yellowIds = new HashSet<int>();
        private readonly Dictionary<int, int> owners = new Dictionary<int, int>();
        private readonly Dictionary<int, int> tracingOwners = new Dictionary<int, int>();
        private readonly int[] cachedIds = new int[GridModel.Columns * GridModel.Rows];
        private readonly int[] cachedStates = new int[GridModel.Columns * GridModel.Rows];
        private readonly int[] outgoingEdges = new int[(GridModel.Columns + 1) * (GridModel.Rows + 1) * 4];
        private readonly List<GridEnemy> enemyBuffer = new List<GridEnemy>(GridModel.Columns * GridModel.Rows);
        private readonly HashSet<int> visited = new HashSet<int>();
        private bool hasSnapshot, cachedDescending, splitBand;
        private float cachedSpacing;
        public int RebuildCount { get; private set; }
        public int EdgeCount => activeEdgeCount;
        public int ContourCount => activeContourCount;
        public bool Protects(int id) => protectedIds.Contains(id);
        public bool Blocks(int id, EnemyColor shotColor) => Protects(id) &&
            shotColor != (yellowIds.Contains(id) ? EnemyColor.Yellow : EnemyColor.Blue);

        private void LateUpdate()
        {
            if (traceSources.Count > 0)
            {
                if (grid.isActiveAndEnabled) Refresh(grid);
                else DrawTraces();
            }
            if (activeEdgeCount > 0)
            {
                ApplyBandFilter();
                if (bandSquash != GamePalette.SquashScale(PaletteCategory.SpecialShields)) UpdateDescentPose();
            }
        }

#if UNITY_EDITOR
        internal void RefreshPalette()
        {
            if (band != null) BuildBandColors();
            DrawTraces();
        }
#endif

        public void Refresh(EnemyGrid grid)
        {
            this.grid = grid;
            // Check exact state rather than a frame number: abilities and hits can change
            // protection several times within a frame. Grid transforms need no local mesh rebuild.
            bool descending = grid.Formation.ActiveDescent != null;
            bool changed = !hasSnapshot || cachedSpacing != grid.Spacing || cachedDescending != descending;
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                int index = row * GridModel.Columns + column;
                var cell = grid.Model.At(column, row);
                var enemy = cell == null ? null : grid.View(cell.Id);
                var ability = enemy != null ? enemy.GetComponent<EnemyAbilities>() : null;
                int id = cell?.Id ?? 0;
                int state = cell == null ? 0 : 1 + (int)cell.Color * 16 +
                    (enemy != null && enemy.IsSpecial ? 1 : 0) +
                    (ability != null && ability.isActiveAndEnabled && ability.ShieldActive ? 2 : 0) +
                    (ability != null && ability.YellowBlueShield ? 4 : 0) +
                    (ability != null && ability.isActiveAndEnabled && ability.IsTracingShield && enemy.IsSpecial ? 8 : 0);
                changed |= cachedIds[index] != id || cachedStates[index] != state;
                cachedIds[index] = id;
                cachedStates[index] = state;
            }
            if (!changed)
            {
                UpdateDescentPose();
                DrawTraces();
                return;
            }
            hasSnapshot = true;
            cachedSpacing = grid.Spacing;
            cachedDescending = descending;
            RebuildCount++;
            grid.GetComponentsInChildren(false, enemyBuffer);
            for (int i = 0; i < outgoingEdges.Length; i++) outgoingEdges[i] = -1;
            edges.Clear();
            contourCount = 0;
            protectedIds.Clear();
            yellowIds.Clear();
            owners.Clear();
            tracingOwners.Clear();
            visited.Clear();
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = grid.Model.At(column, row);
                if (cell == null || cell.Color != EnemyColor.Blue || !visited.Add(cell.Id)) continue;
                // Incoming cells do not join an existing moving shield until their row has materialized.
                int direction = grid.Formation.DescentDirection(cell.Id);
                var group = grid.Model.ColorGroup(cell.Id, descending ? member => grid.Formation.DescentDirection(member.Id) == direction : null);
                int source = 0;
                int tracingSource = 0;
                float furthestTrace = -1;
                foreach (var member in group)
                {
                    visited.Add(member.Id);
                    var enemy = grid.View(member.Id);
                    if (enemy == null || !enemy.IsSpecial) continue;
                    var ability = enemy.GetComponent<EnemyAbilities>();
                    if (ability == null || !ability.isActiveAndEnabled) continue;
                    if (ability.ShieldActive) source = member.Id;
                    if (ability.IsTracingShield && ability.ShieldTraceProgress > furthestTrace)
                    {
                        tracingSource = member.Id;
                        furthestTrace = ability.ShieldTraceProgress;
                    }
                }
                if (source == 0 && tracingSource == 0) continue;
                foreach (var member in group)
                {
                    if (source != 0)
                    {
                        protectedIds.Add(member.Id);
                        owners[member.Id] = source;
                    }
                    else tracingOwners[member.Id] = tracingSource;
                }
            }
            foreach (var enemy in enemyBuffer)
            {
                var ability = enemy.GetComponent<EnemyAbilities>();
                if (ability == null || !ability.isActiveAndEnabled || !ability.YellowBlueShield) continue;
                if (ability.ShieldActive)
                {
                    protectedIds.Add(enemy.Id);
                    yellowIds.Add(enemy.Id);
                    owners[enemy.Id] = enemy.Id;
                }
                else if (ability.IsTracingShield) tracingOwners[enemy.Id] = enemy.Id;
            }

            // Only completed contours enter the collision and active mesh ranges.
            BuildEdges(grid, owners, false);
            activeEdgeCount = edges.Count;
            TraceContours(0, activeEdgeCount, false);
            activeContourCount = contourCount;
            if (tracingOwners.Count > 0)
            {
                BuildEdges(grid, tracingOwners, true);
                TraceContours(activeEdgeCount, edges.Count, true);
            }
            RebuildTraces();
            foreach (var enemy in enemyBuffer)
                enemy.GetComponent<EnemyAbilities>()?.SetGroupShielded(Protects(enemy.Id));
            if (band == null && activeEdgeCount > 0)
            {
                var child = new GameObject("Rigid Blue perimeter", typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(transform, false);
                Shake.Bind(child.transform, PaletteCategory.SpecialShields);
                band = new Mesh { name = "Inward-fading Blue perimeter" };
                band.MarkDynamic();
                child.GetComponent<MeshFilter>().sharedMesh = band;
                bandRenderer = child.GetComponent<MeshRenderer>();
                bandRenderer.sharedMaterial = EnemyPresentation.StableEffectMaterial(grid.View(edges[0].Owner).Visuals.Body);
                bandRenderer.sortingOrder = 14;
            }
            if (band == null) { UpdateDescentPose(); return; }
            vertices.Clear(); bandInsets.Clear(); vertexOwners.Clear(); colorIndices.Clear(); triangles.Clear();
            for (int contourIndex = 0; contourIndex < activeContourCount; contourIndex++)
            {
                var contour = contours[contourIndex];
                int cornerCount = contour.Count;
                int firstVertex = vertices.Count;
                if (cornerCount < 4) continue;
                for (int strip = 0; strip <= 8; strip++)
                {
                    float t = strip / 8f;
                    float inset = Mathf.Lerp(-.0175f, .21f, t);
                    for (int corner = 0; corner < cornerCount; corner++)
                    {
                        var previous = edges[contour[(corner + cornerCount - 1) % cornerCount]];
                        var next = edges[contour[corner]];
                        Vector3 previousDirection = (previous.B - previous.A).normalized;
                        Vector3 nextDirection = (next.B - next.A).normalized;
                        var point = OffsetCorner(next.A, previousDirection, nextDirection, inset);
                        vertices.Add(point);
                        bandInsets.Add(point - next.A);
                        vertexOwners.Add(next.Owner);
                        int yellowSides = (yellowIds.Contains(previous.Owner) ? 1 : 0) + (yellowIds.Contains(next.Owner) ? 1 : 0);
                        colorIndices.Add((byte)(strip * 3 + yellowSides));
                    }
                }
                for (int strip = 0; strip < 8; strip++)
                {
                    int outer = firstVertex + strip * cornerCount;
                    int inner = outer + cornerCount;
                    for (int corner = 0; corner < cornerCount; corner++)
                    {
                        int nextCorner = (corner + 1) % cornerCount;
                        int a = outer + corner;
                        int b = outer + nextCorner;
                        int c = inner + corner;
                        int d = inner + nextCorner;
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                        triangles.Add(b); triangles.Add(d); triangles.Add(c);
                    }
                }
            }
            band.Clear();
            band.SetVertices(vertices); band.SetTriangles(triangles, 0);
            BuildBandColors();
            splitBand = false;
            bandSquash = Vector2.one;
            band.RecalculateBounds();
            bandRenderer.enabled = activeEdgeCount > 0;
            UpdateDescentPose();
        }

        // Keep the unmodulated band colors separate from the animated mesh. Neither slider
        // edits nor the continuous filter invalidate the contour and collision snapshot.
        private void BuildBandColors()
        {
            var blue = GamePalette.StaticColor(EnemyColor.Blue, PaletteCategory.SpecialShields);
            var yellow = GamePalette.StaticColor(EnemyColor.Yellow, PaletteCategory.SpecialShields);
            for (int strip = 0; strip <= 8; strip++)
            {
                int index = strip * 3;
                bandColors[index] = MimicAbilityVisuals.ShieldBand(blue, strip / 8f);
                bandColors[index + 2] = MimicAbilityVisuals.ShieldBand(yellow, strip / 8f);
                bandColors[index + 1] = Color.Lerp(bandColors[index], bandColors[index + 2], .5f);
            }
            ApplyBandFilter(true);
        }

        private void ApplyBandFilter(bool force = false)
        {
            bool active = GamePalette.FlickerActive(PaletteCategory.SpecialShields);
            if (!force && !active && !bandFlickering) return;
            bandFlickering = active;
            bool changed = force || !active;
            for (int i = 0; i < bandColors.Length; i++)
            {
                var color = active ? GamePalette.ApplyFlicker(bandColors[i], PaletteCategory.SpecialShields) : bandColors[i];
                changed |= !color.Equals(displayedColors[i]);
                displayedColors[i] = color;
            }
            if (!changed) return;
            colors.Clear();
            foreach (var index in colorIndices) colors.Add(displayedColors[index]);
            band.SetColors(colors);
        }

        internal void UpdateDescentPose()
        {
            if (grid == null) return;
            if (band != null && vertices.Count > 0)
            {
                // Preserve the existing rigid translation when every contour moves together.
                Vector3 offset = grid.Formation.DescentOffset(vertexOwners[0]);
                bool uniform = true;
                if (grid.Formation.ActiveDescent != null)
                    foreach (int owner in owners.Values)
                        if (grid.Formation.DescentOffset(owner) != offset) { uniform = false; break; }
                bandRenderer.transform.localPosition = uniform ? offset : Vector3.zero;
                // Animate only the thickness of the strips. The grid corners and
                // the set of protected cells stay fixed, even for concave groups.
                var squash = GamePalette.SquashScale(PaletteCategory.SpecialShields);
                if (!uniform || splitBand || squash != bandSquash)
                {
                    splitBand = !uniform;
                    bandSquash = squash;
                    if (uniform && squash == Vector2.one) band.SetVertices(vertices);
                    else
                    {
                        posedVertices.Clear();
                        var stretch = squash - Vector2.one;
                        for (int i = 0; i < vertices.Count; i++)
                        {
                            Vector3 point = vertices[i] + (Vector3)Vector2.Scale(bandInsets[i], stretch);
                            posedVertices.Add(uniform ? point : point + grid.Formation.DescentOffset(vertexOwners[i]));
                        }
                        band.SetVertices(posedVertices);
                    }
                    band.RecalculateBounds();
                }
            }
            for (int i = 0; i < traceSources.Count; i++)
                traces[i].SetOffset(grid.Formation.DescentOffset(traceSources[i].GetComponent<GridEnemy>().Id));
        }

        private void BuildEdges(EnemyGrid grid, Dictionary<int, int> cellOwners, bool tracing)
        {
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = grid.Model.At(column, row);
                if (cell == null || !cellOwners.TryGetValue(cell.Id, out int source)) continue;
                var center = grid.CellPosition(column, row);
                float half = grid.Spacing / 2;
                var tl = center + new Vector3(-half, half, 0);
                var tr = center + new Vector3(half, half, 0);
                var bl = center + new Vector3(-half, -half, 0);
                var br = center + new Vector3(half, -half, 0);
                bool SameShieldAt(int x, int y)
                {
                    var neighbor = grid.Model.At(x, y);
                    return neighbor != null && cellOwners.TryGetValue(neighbor.Id, out int owner) &&
                        grid.Formation.DescentDirection(owner) == grid.Formation.DescentDirection(source) && (!tracing || owner == source);
                }
                if (!SameShieldAt(column, row - 1)) AddEdge(new Vector2Int(column, row), new Vector2Int(column + 1, row), tl, tr, source);
                if (!SameShieldAt(column + 1, row)) AddEdge(new Vector2Int(column + 1, row), new Vector2Int(column + 1, row + 1), tr, br, source);
                if (!SameShieldAt(column, row + 1)) AddEdge(new Vector2Int(column + 1, row + 1), new Vector2Int(column, row + 1), br, bl, source);
                if (!SameShieldAt(column - 1, row)) AddEdge(new Vector2Int(column, row + 1), new Vector2Int(column, row), bl, tl, source);
            }
        }

        private void RebuildTraces()
        {
            traceSources.Clear();
            for (int index = activeContourCount; index < contourCount; index++)
            {
                var contour = contours[index];
                var source = grid.View(edges[contour[0]].Owner);
                int traceIndex = traceSources.Count;
                traceSources.Add(source.GetComponent<EnemyAbilities>());
                if (traceIndex == traces.Count)
                    traces.Add(new ShieldTrace(transform, EnemyPresentation.StableEffectMaterial(source.Visuals.Body), 14,
                        "Group shield trace", PaletteCategory.SpecialShields));
                var path = new Vector3[contour.Count + 1];
                for (int point = 0; point < contour.Count; point++) path[point] = edges[contour[point]].A;
                path[contour.Count] = path[0];
                traces[traceIndex].SetPath(path);
            }
            for (int index = traceSources.Count; index < traces.Count; index++) traces[index].Draw(0, Color.clear);
            DrawTraces();
        }

        private void DrawTraces()
        {
            for (int i = 0; i < traceSources.Count; i++)
            {
                var source = traceSources[i];
                var tint = GamePalette.StaticColor(source.YellowBlueShield ? EnemyColor.Yellow : EnemyColor.Blue, PaletteCategory.SpecialShields);
                traces[i].Draw(source.ShieldTraceProgress, tint);
            }
        }

        private void OnDestroy()
        {
            if (band == null) return;
            if (Application.isPlaying) Destroy(band); else DestroyImmediate(band);
        }

        private void AddEdge(Vector2Int from, Vector2Int to, Vector3 a, Vector3 b, int owner)
        {
            int slot = ((from.y * (GridModel.Columns + 1) + from.x) * 4) + DirectionIndex(to - from);
            outgoingEdges[slot] = edges.Count;
            edges.Add(new Edge { From = from, To = to, A = a, B = b, Owner = owner });
        }

        private void TraceContours(int firstEdge, int endEdge, bool tracing)
        {
            for (int startEdge = firstEdge; startEdge < endEdge; startEdge++)
            {
                if (edges[startEdge].Traced) continue;
                var contour = contourCount < contours.Count ? contours[contourCount] : new List<int>();
                contour.Clear();
                Vector2Int start = edges[startEdge].From;
                int current = startEdge;
                bool closed = false;
                for (int remaining = endEdge - firstEdge + 1; remaining > 0; remaining--)
                {
                    var edge = edges[current];
                    if (edge.Traced) break;
                    edge.Traced = true;
                    edges[current] = edge;
                    contour.Add(current);
                    if (edge.To == start)
                    {
                        closed = true;
                        break;
                    }
                    current = FindNextEdge(edge, firstEdge, endEdge, tracing);
                    if (current < 0) break;
                }
                if (!closed || contour.Count < 4) continue;
                if (contourCount == contours.Count) contours.Add(contour);
                contourCount++;
            }
        }

        private int FindNextEdge(Edge incoming, int firstEdge, int endEdge, bool tracing)
        {
            Vector2Int vertex = incoming.To;
            int selected = -1;
            int bestPriority = int.MaxValue;
            int firstSlot = (vertex.y * (GridModel.Columns + 1) + vertex.x) * 4;
            for (int direction = 0; direction < 4; direction++)
            {
                int i = outgoingEdges[firstSlot + direction];
                if (i < firstEdge || i >= endEdge) continue;
                var candidate = edges[i];
                if (candidate.Traced || grid.Formation.DescentDirection(candidate.Owner) != grid.Formation.DescentDirection(incoming.Owner) || tracing && candidate.Owner != incoming.Owner) continue;
                int incomingDirection = DirectionIndex(incoming.To - incoming.From);
                int outgoingDirection = DirectionIndex(candidate.To - candidate.From);
                int turn = (outgoingDirection - incomingDirection + 4) % 4;
                int priority = turn == 1 ? 0 : turn == 0 ? 1 : turn == 3 ? 2 : 3;
                if (priority >= bestPriority) continue;
                bestPriority = priority;
                selected = i;
            }
            return selected;
        }

        private static int DirectionIndex(Vector2Int direction)
        {
            if (direction.x > 0) return 0;
            if (direction.y > 0) return 1;
            if (direction.x < 0) return 2;
            return 3;
        }

        private static Vector3 OffsetCorner(Vector3 point, Vector3 previous, Vector3 next, float inset)
        {
            var previousNormal = new Vector3(previous.y, -previous.x, 0);
            var nextNormal = new Vector3(next.y, -next.x, 0);
            var miter = previousNormal + nextNormal;
            if (miter.sqrMagnitude < .000001f) return point + nextNormal * inset;
            miter.Normalize();
            float scale = inset / Vector3.Dot(miter, nextNormal);
            return point + miter * scale;
        }

        public void AddShotLaneBoundaries(List<float> positions, float radius)
        {
            for (int i = 0; i < activeEdgeCount; i++)
            {
                var edge = edges[i];
                float a = transform.TransformPoint(edge.A + grid.Formation.DescentOffset(edge.Owner)).x, b = transform.TransformPoint(edge.B + grid.Formation.DescentOffset(edge.Owner)).x;
                positions.Add(Mathf.Min(a, b) - .0175f - radius + .00001f);
                positions.Add(Mathf.Max(a, b) + .0175f + radius - .00001f);
            }
        }

        public bool FindHit(Vector3 origin, float from, float to, float radius, out int id, out float distance, EnemyColor? shotColor = null)
        {
            id = 0;
            distance = float.PositiveInfinity;
            for (int i = 0; i < activeEdgeCount; i++)
            {
                var edge = edges[i];
                if (shotColor.HasValue && !Blocks(edge.Owner, shotColor.Value)) continue;
                Vector3 offset = grid.Formation.DescentOffset(edge.Owner);
                Vector3 a = transform.TransformPoint(edge.A + offset), b = transform.TransformPoint(edge.B + offset);
                if (origin.x + radius < Mathf.Min(a.x, b.x) - .0175f || origin.x - radius > Mathf.Max(a.x, b.x) + .0175f) continue;
                float near = Mathf.Min(a.y, b.y) - .0175f - origin.y;
                float far = Mathf.Max(a.y, b.y) + .0175f - origin.y;
                if (far < from || near > to) continue;
                float contact = Mathf.Max(from, near);
                if (contact >= distance) continue;
                id = edge.Owner;
                distance = contact;
            }
            return id != 0;
        }
    }
}
