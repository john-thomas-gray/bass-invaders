using UnityEngine;

namespace CandyCruisers
{
    // Paths are sampled at equal distances so the tip travels at a steady rate.
    internal sealed class ShieldTrace
    {
        private readonly LineRenderer glow;
        private readonly LineRenderer core;
        private readonly PaletteCategory category;
        private Vector3[] path;
        private float lastProgress = -1;
        private float lastScale;
        private Vector3 lastSquash = Vector3.one;
        private const float GlowWidth = .085f, CoreWidth = .028f;
        private Color lastTint, lastCore, lastHighlight;

        public ShieldTrace(Transform parent, Material material, int sortingOrder, string name, PaletteCategory category)
        {
            this.category = category;
            glow = CreateLine(parent, material, sortingOrder, name + " glow", GlowWidth);
            core = CreateLine(parent, material, sortingOrder + 1, name + " core", CoreWidth);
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

        public void Draw(float progress, Color baseTint, float scale = 1, Vector3? circleShape = null)
        {
            bool pathChanged = progress != lastProgress || scale != lastScale;
            if (!pathChanged && progress <= 0) return;
            var squash = circleShape ?? GamePalette.SquashScale3(category);
            if (progress > 0 && squash != lastSquash)
            {
                lastSquash = squash;
                if (circleShape.HasValue) glow.transform.localScale = core.transform.localScale = squash;
                else
                {
                    glow.widthMultiplier = GlowWidth * squash.x;
                    core.widthMultiplier = CoreWidth * squash.x;
                }
            }
            var white = GamePalette.StaticTint(Color.white, category);
            var tint = GamePalette.ApplyFlicker(baseTint, category);
            var coreTint = GamePalette.ApplyFlicker(Color.Lerp(baseTint, white, .55f), category);
            var highlight = GamePalette.ApplyFlicker(white, category);
            if (!pathChanged && tint.Equals(lastTint) && coreTint.Equals(lastCore) && highlight.Equals(lastHighlight)) return;
            lastProgress = progress;
            lastScale = scale;
            lastTint = tint;
            lastCore = coreTint;
            lastHighlight = highlight;
            glow.enabled = core.enabled = progress > 0;
            if (!core.enabled) return;

            glow.startColor = new Color(tint.r, tint.g, tint.b, .58f * tint.a);
            glow.endColor = new Color(tint.r, tint.g, tint.b, .95f * tint.a);
            core.startColor = coreTint;
            core.endColor = highlight;
            if (!pathChanged) return;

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

        private LineRenderer CreateLine(Transform parent, Material material, int order, string name, float width)
        {
            var line = new GameObject(name, typeof(LineRenderer)).GetComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            Shake.Bind(line.transform, category);
            line.sortingOrder = order;
            line.widthMultiplier = width;
            line.enabled = false;
            return line;
        }
    }
}
