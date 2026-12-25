using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    // One render pass for all subscribed artwork. There is no per-element Update loop.
    [ExecuteAlways, AddComponentMenu(""), DisallowMultipleComponent]
    internal sealed class ShakeBinding : MonoBehaviour
    {
        private static readonly Dictionary<Transform, ShakeBinding> targets = new();
        // Bloom and shake use the same category boundaries, including nested artwork.
        internal static Dictionary<Transform, ShakeBinding>.ValueCollection Artwork => targets.Values;
        internal static bool BelongsTo(Transform child, ShakeBinding owner)
        {
            while (child != null)
            {
                if (targets.TryGetValue(child, out var binding) && binding.Category != PaletteCategory.Original)
                    return binding == owner;
                child = child.parent;
            }
            return false;
        }
        private static readonly List<ShakeBinding> moved = new();
        private static int sources, depth;
        internal PaletteCategory Category = PaletteCategory.Original;
        private Shake source;
        private LineRenderer line;
        private Vector3[] points;
        private Vector3 before;
        private bool applied, movedLine;

        internal Shake Source
        {
            get => source;
            set
            {
                if (source != null) sources--;
                source = value;
                if (source != null) sources++;
            }
        }

        internal static ShakeBinding For(Transform target)
        {
            if (!target.TryGetComponent<ShakeBinding>(out var binding))
            {
                binding = target.gameObject.AddComponent<ShakeBinding>();
                binding.hideFlags = HideFlags.HideInInspector | HideFlags.DontSaveInEditor;
            }
            return binding;
        }

        private void OnEnable()
        {
            if (targets.Count == 0)
            {
                Camera.onPreCull += BeforeCamera;
                Camera.onPostRender += AfterCamera;
            }
            targets[transform] = this;
            line = GetComponent<LineRenderer>();
        }

        private void OnDisable()
        {
            Restore();
            targets.Remove(transform);
            if (targets.Count != 0) return;
            Camera.onPreCull -= BeforeCamera;
            Camera.onPostRender -= AfterCamera;
            moved.Clear();
            depth = 0;
        }

        private void OnDestroy() => Source = null;

        private static void BeforeCamera(Camera camera)
        {
            if (depth++ != 0 || sources == 0 && !GamePalette.AnyShake) return;
            foreach (var pair in targets)
            {
                var binding = pair.Value;
                if (binding.Bound) binding.Apply(pair.Key);
            }
        }

        private static void AfterCamera(Camera camera)
        {
            if (depth == 0 || --depth != 0) return;
            foreach (var binding in moved)
                if (binding != null) binding.Restore();
            moved.Clear();
        }

        private bool Bound => Category != PaletteCategory.Original || source != null;
        private Vector2 Offset => source != null ? source.Offset : GamePalette.ShakeOffset(Category);

        private void Apply(Transform artwork)
        {
            Vector2 offset = Offset;
            Vector2 delta = offset;
            // A child with its own category (e.g. an enemy's shield) follows its own path.
            // Subtract the nearest bound ancestor once, regardless of registration order.
            for (var parent = artwork.parent; parent != null; parent = parent.parent)
            {
                if (!targets.TryGetValue(parent, out var ancestor) || !ancestor.Bound) continue;
                delta -= ancestor.Offset;
                break;
            }
            movedLine = line != null && line.useWorldSpace && offset != Vector2.zero;
            if (delta == Vector2.zero && !movedLine) return;
            before = artwork.localPosition;
            applied = true;
            moved.Add(this);
            if (delta != Vector2.zero) artwork.position += (Vector3)delta;
            if (!movedLine) return;
            // World-space trails and tendrils ignore their transform's translation.
            int count = line.positionCount;
            if (points == null || points.Length < count) points = new Vector3[count];
            line.GetPositions(points);
            for (int i = 0; i < count; i++) line.SetPosition(i, points[i] + (Vector3)offset);
        }

        private void Restore()
        {
            if (!applied) return;
            transform.localPosition = before;
            if (movedLine && line != null) line.SetPositions(points);
            applied = false;
        }
    }
}
