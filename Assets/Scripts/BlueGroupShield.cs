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
        private Mesh band;
        private MeshRenderer bandRenderer;
        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<int> triangles = new List<int>();
        private readonly HashSet<int> protectedIds = new HashSet<int>();
        private readonly HashSet<int> yellowIds = new HashSet<int>();
        private readonly Dictionary<int, int> owners = new Dictionary<int, int>();
        private readonly int[] cachedIds = new int[GridModel.Columns * GridModel.Rows];
        private readonly int[] cachedStates = new int[GridModel.Columns * GridModel.Rows];
        private readonly int[] outgoingEdges = new int[(GridModel.Columns + 1) * (GridModel.Rows + 1) * 4];
        private readonly List<GridEnemy> enemyBuffer = new List<GridEnemy>(GridModel.Columns * GridModel.Rows);
        private readonly HashSet<int> visited = new HashSet<int>();
        private bool hasSnapshot;
        private float cachedSpacing;
        public int RebuildCount { get; private set; }
        public int EdgeCount => edges.Count;
        public int ContourCount => contourCount;
        public bool Protects(int id) => protectedIds.Contains(id);
        public bool Blocks(int id, EnemyColor shotColor) => Protects(id) &&
            shotColor != (yellowIds.Contains(id) ? EnemyColor.Yellow : EnemyColor.Blue);
        private Color Tint(int owner) => yellowIds.Contains(owner) ? MimicAbilityVisuals.ShieldYellow : MimicAbilityVisuals.ShieldBlue;

        public void Refresh(EnemyGrid grid)
        {
            // Check exact state rather than a frame number: abilities and hits can change
            // protection several times within a frame. Grid transforms need no local mesh rebuild.
            bool changed = !hasSnapshot || cachedSpacing != grid.Spacing;
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                int index = row * GridModel.Columns + column;
                var cell = grid.Model.At(column, row);
                var enemy = cell == null ? null : grid.View(cell.Id);
                var ability = enemy != null ? enemy.GetComponent<EnemyAbilities>() : null;
                int id = cell?.Id ?? 0;
                int state = cell == null ? 0 : 1 + (int)cell.Color * 8 +
                    (enemy != null && enemy.IsSpecial ? 1 : 0) +
                    (ability != null && ability.isActiveAndEnabled && ability.ShieldActive ? 2 : 0) +
                    (ability != null && ability.YellowBlueShield ? 4 : 0);
                changed |= cachedIds[index] != id || cachedStates[index] != state;
                cachedIds[index] = id;
                cachedStates[index] = state;
            }
            if (!changed) return;
            hasSnapshot = true;
            cachedSpacing = grid.Spacing;
            RebuildCount++;
            grid.GetComponentsInChildren(false, enemyBuffer);
            for (int i = 0; i < outgoingEdges.Length; i++) outgoingEdges[i] = -1;
            edges.Clear();
            contourCount = 0;
            protectedIds.Clear();
            yellowIds.Clear();
            owners.Clear();
            visited.Clear();
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = grid.Model.At(column, row);
                if (cell == null || cell.Color != EnemyColor.Blue || !visited.Add(cell.Id)) continue;
                var group = grid.Model.ColorGroup(cell.Id);
                int source = 0;
                foreach (var member in group)
                {
                    visited.Add(member.Id);
                    var enemy = grid.View(member.Id);
                    var ability = enemy.GetComponent<EnemyAbilities>();
                    if (enemy.IsSpecial && ability != null && ability.isActiveAndEnabled && ability.ShieldActive) source = member.Id;
                }
                if (source == 0) continue;
                foreach (var member in group)
                {
                    protectedIds.Add(member.Id);
                    owners[member.Id] = source;
                }
            }
            foreach (var enemy in enemyBuffer)
            {
                var ability = enemy.GetComponent<EnemyAbilities>();
                if (ability == null || !ability.isActiveAndEnabled || !ability.YellowBlueShield || !ability.ShieldActive) continue;
                protectedIds.Add(enemy.Id);
                yellowIds.Add(enemy.Id);
                owners[enemy.Id] = enemy.Id;
            }
            // Trace one union of shielded cells. Shared edges vanish even when their colors differ.
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var member = grid.Model.At(column, row);
                if (member == null || !Protects(member.Id)) continue;
                int source = owners[member.Id];
                var center = grid.CellPosition(column, row);
                float half = grid.Spacing / 2;
                var tl = center + new Vector3(-half, half, 0);
                var tr = center + new Vector3(half, half, 0);
                var bl = center + new Vector3(-half, -half, 0);
                var br = center + new Vector3(half, -half, 0);
                bool ShieldAt(int x, int y)
                {
                    var cell = grid.Model.At(x, y);
                    return cell != null && Protects(cell.Id);
                }
                if (!ShieldAt(column, row - 1)) AddEdge(new Vector2Int(column, row), new Vector2Int(column + 1, row), tl, tr, source);
                if (!ShieldAt(column + 1, row)) AddEdge(new Vector2Int(column + 1, row), new Vector2Int(column + 1, row + 1), tr, br, source);
                if (!ShieldAt(column, row + 1)) AddEdge(new Vector2Int(column + 1, row + 1), new Vector2Int(column, row + 1), br, bl, source);
                if (!ShieldAt(column - 1, row)) AddEdge(new Vector2Int(column, row + 1), new Vector2Int(column, row), bl, tl, source);
            }
            TraceContours(0, edges.Count);
            foreach (var enemy in enemyBuffer)
                enemy.GetComponent<EnemyAbilities>()?.SetGroupShielded(Protects(enemy.Id));
            if (band == null && edges.Count > 0)
            {
                var child = new GameObject("Rigid Blue perimeter", typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(transform, false);
                band = new Mesh { name = "Inward-fading Blue perimeter" };
                band.MarkDynamic();
                child.GetComponent<MeshFilter>().sharedMesh = band;
                bandRenderer = child.GetComponent<MeshRenderer>();
                bandRenderer.sharedMaterial = EnemyPresentation.StableEffectMaterial(grid.View(edges[0].Owner).Visuals.Body);
                bandRenderer.sortingOrder = 14;
            }
            if (band == null) return;
            vertices.Clear(); colors.Clear(); triangles.Clear();
            for (int contourIndex = 0; contourIndex < contourCount; contourIndex++)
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
                        vertices.Add(OffsetCorner(next.A, previousDirection, nextDirection, inset));
                        var tint = Color.Lerp(MimicAbilityVisuals.ShieldBand(Tint(previous.Owner), t),
                            MimicAbilityVisuals.ShieldBand(Tint(next.Owner), t), .5f);
                        colors.Add(tint);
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
            band.SetVertices(vertices); band.SetColors(colors); band.SetTriangles(triangles, 0);
            band.RecalculateBounds();
            bandRenderer.enabled = edges.Count > 0;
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

        private void TraceContours(int firstEdge, int endEdge)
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
                    current = FindNextEdge(edge.To, edge.To - edge.From, firstEdge, endEdge);
                    if (current < 0) break;
                }
                if (!closed || contour.Count < 4) continue;
                if (contourCount == contours.Count) contours.Add(contour);
                contourCount++;
            }
        }

        private int FindNextEdge(Vector2Int vertex, Vector2Int incoming, int firstEdge, int endEdge)
        {
            int selected = -1;
            int bestPriority = int.MaxValue;
            int firstSlot = (vertex.y * (GridModel.Columns + 1) + vertex.x) * 4;
            for (int direction = 0; direction < 4; direction++)
            {
                int i = outgoingEdges[firstSlot + direction];
                if (i < firstEdge || i >= endEdge) continue;
                var candidate = edges[i];
                if (candidate.Traced || candidate.From != vertex) continue;
                int incomingDirection = DirectionIndex(incoming);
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
            foreach (var edge in edges)
            {
                float a = transform.TransformPoint(edge.A).x, b = transform.TransformPoint(edge.B).x;
                positions.Add(Mathf.Min(a, b) - .0175f - radius + .00001f);
                positions.Add(Mathf.Max(a, b) + .0175f + radius - .00001f);
            }
        }

        public bool FindHit(Vector3 origin, float from, float to, float radius, out int id, out float distance, EnemyColor? shotColor = null)
        {
            id = 0;
            distance = float.PositiveInfinity;
            foreach (var edge in edges)
            {
                if (shotColor.HasValue && !Blocks(edge.Owner, shotColor.Value)) continue;
                Vector3 a = transform.TransformPoint(edge.A), b = transform.TransformPoint(edge.B);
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
