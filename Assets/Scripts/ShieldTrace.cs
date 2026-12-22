using UnityEngine;

namespace CandyCruisers
{
    // Paths are sampled at equal distances so the tip travels at a steady rate.
    internal sealed class ShieldTrace
    {
        private readonly LineRenderer glow;
        private readonly LineRenderer core;
        private Vector3[] path;
        private float lastProgress = -1;
        private float lastScale;
        private Color lastTint;

        public ShieldTrace(Transform parent, Material material, int sortingOrder, string name)
        {
            glow = CreateLine(parent, material, sortingOrder, name + " glow", .085f);
            core = CreateLine(parent, material, sortingOrder + 1, name + " core", .028f);
        }

        public void SetOffset(Vector3 offset)
        {
            glow.transform.localPosition = core.transform.localPosition = offset;
        }

        public void SetPath(Vector3[] points)
        {
            path = points;
            lastProgress = -1;
        }

        public void Draw(float progress, Color tint, float scale = 1)
        {
            if (progress == lastProgress && scale == lastScale && tint == lastTint) return;
            lastProgress = progress;
            lastScale = scale;
            lastTint = tint;
            glow.enabled = core.enabled = progress > 0;
            if (!core.enabled) return;

            glow.startColor = new Color(tint.r, tint.g, tint.b, .58f);
            glow.endColor = new Color(tint.r, tint.g, tint.b, .95f);
            core.startColor = Color.Lerp(tint, Color.white, .55f);
            core.endColor = Color.white;

            float tip = (path.Length - 1) * progress;
            int lastSegment = Mathf.CeilToInt(tip);
            glow.positionCount = core.positionCount = lastSegment + 1;
            for (int i = 0; i < lastSegment; i++) SetPoint(i, path[i] * scale);
            SetPoint(lastSegment, Vector3.Lerp(path[lastSegment - 1], path[lastSegment], tip - lastSegment + 1) * scale);
        }

        private void SetPoint(int index, Vector3 point)
        {
            glow.SetPosition(index, point);
            core.SetPosition(index, point);
        }

        private static LineRenderer CreateLine(Transform parent, Material material, int order, string name, float width)
        {
            var line = new GameObject(name, typeof(LineRenderer)).GetComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.sortingOrder = order;
            line.widthMultiplier = width;
            line.enabled = false;
            return line;
        }
    }
}
