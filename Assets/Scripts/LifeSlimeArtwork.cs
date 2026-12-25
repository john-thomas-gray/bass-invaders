using System;
using UnityEngine;

namespace CandyCruisers
{
    // Copy real sprite pieces in neutral local space; never inherit the player's current pose.
    public sealed class LifeSlimeArtwork
    {
        private struct Piece
        {
            public Sprite Sprite;
            public Rect Rect;
            public Color Tint;
            public bool Body, Pupil, FlipX, FlipY;
            public float FaceHeight;
        }
        private Piece[] pieces;
        private Transform sourceRoot;
        private Sprite sourceBody;
        private PlayerSlimeVisual jelly;
        private Rect bodyRect, hitRect;
        public Rect Bounds { get; private set; }
        public int PartCount => pieces != null ? pieces.Length : 0;
        public Sprite PartSprite(int index) => pieces[index].Sprite;
        public Rect PartRect(int index) => pieces[index].Rect;
        private Texture2D bentBody;
        private float lastLean = float.NaN;

        public void Bind(CharacterVisuals visuals)
        {
            if (visuals == null || visuals.Body == null || visuals.Body.sprite == null) return;
            if (sourceRoot == visuals.Root && sourceBody == visuals.Body.sprite && pieces != null) return;
            Dispose();
            sourceRoot = visuals.Root; sourceBody = visuals.Body.sprite;
            var slime = visuals.GetComponent<PlayerSlimeVisual>();
            var shock = visuals.GetComponent<PlayerShockVisual>();
            jelly = slime != null && slime.AnimatedSprite == sourceBody ? slime : null;
            var hit = visuals.LocalHitBounds;
            hitRect = new Rect(hit.min, hit.size);
            var renderers = sourceRoot.GetComponentsInChildren<SpriteRenderer>(true);
            Array.Sort(renderers, (a, b) => a.sortingOrder.CompareTo(b.sortingOrder));
            var result = new System.Collections.Generic.List<Piece>();
            Vector2 allMin = Vector2.one * float.PositiveInfinity, allMax = Vector2.one * float.NegativeInfinity;
            foreach (var part in renderers)
            {
                if (part.sprite == null || shock != null && shock.OwnsSprite(part) ||
                    visuals.GetComponent<PlayerShootingAnimation>()?.OwnsSprite(part) == true) continue;
                var matrix = sourceRoot.worldToLocalMatrix * part.transform.localToWorldMatrix;
                var displacement = slime != null ? slime.FaceDisplacement(part.transform, sourceRoot) : Vector3.zero;
                var bounds = part.sprite.bounds;
                Vector2 min = Vector2.one * float.PositiveInfinity, max = Vector2.one * float.NegativeInfinity;
                for (int corner = 0; corner < 4; corner++)
                {
                    var point = matrix.MultiplyPoint3x4(new Vector3((corner & 1) == 0 ? bounds.min.x : bounds.max.x,
                        (corner & 2) == 0 ? bounds.min.y : bounds.max.y, 0)) - displacement;
                    min = Vector2.Min(min, point); max = Vector2.Max(max, point);
                }
                var rect = new Rect(min, max - min);
                bool isBody = part == visuals.Body;
                if (isBody) bodyRect = rect;
                result.Add(new Piece { Sprite = part.sprite, Rect = rect, Body = isBody, Pupil = part.name == "Pupil", Tint = visuals.AuthoredTint(part),
                    FlipX = part.flipX, FlipY = part.flipY, FaceHeight = slime != null ? slime.FaceHeight(part.transform) : 0 });
                allMin = Vector2.Min(allMin, min); allMax = Vector2.Max(allMax, max);
            }
            pieces = result.ToArray(); Bounds = new Rect(allMin, allMax - allMin);
        }

        public Rect FromHitRect(Rect projectedHit)
        {
            // The neutral artwork can extend above the saved collision box.
            if (hitRect.width <= 0 || hitRect.height <= 0) return projectedHit;
            float xScale = projectedHit.width / hitRect.width, yScale = projectedHit.height / hitRect.height;
            return new Rect(projectedHit.x + (Bounds.xMin - hitRect.xMin) * xScale,
                projectedHit.y - (Bounds.yMax - hitRect.yMax) * yScale,
                Bounds.width * xScale, Bounds.height * yScale);
        }

        public Rect Fit(Rect frame)
        {
            float scale = Mathf.Min(frame.width / Mathf.Max(.0001f, Bounds.width), frame.height / Mathf.Max(.0001f, Bounds.height));
            var size = Bounds.size * scale;
            return new Rect(frame.center - size / 2, size);
        }

        public void Draw(Rect frame, Color color, float opacity, float lean = 0, float rotation = 0, float verticalScale = 1,
            float pupilScale = 1)
        {
            if (pieces == null || pieces.Length == 0) return;
            var bodyTexture = BodyTexture(lean);
            var rect = Fit(frame);
            var matrix = GUI.matrix; var tint = GUI.color;
            GUI.matrix = AnimatedGuiMatrix(matrix, rect, rotation, verticalScale);
            try
            {
                foreach (var piece in pieces)
                {
                    var part = piece.Rect;
                    if (!piece.Body && jelly) part.x += jelly.FaceOffset(piece.FaceHeight, lean) * bodyRect.width * .5f;
                    var target = new Rect(rect.x + (part.x - Bounds.x) / Bounds.width * rect.width,
                        rect.y + (Bounds.yMax - part.yMax) / Bounds.height * rect.height,
                        part.width / Bounds.width * rect.width, part.height / Bounds.height * rect.height);
                    if (piece.Pupil) target = new Rect(target.center - target.size * pupilScale / 2, target.size * pupilScale);
                    var texture = piece.Body ? bodyTexture : piece.Sprite.texture;
                    var uv = new Rect(piece.Sprite.rect.x / texture.width,
                        piece.Sprite.rect.y / texture.height, piece.Sprite.rect.width / texture.width, piece.Sprite.rect.height / texture.height);
                    if (piece.FlipX) { uv.x += uv.width; uv.width = -uv.width; }
                    if (piece.FlipY) { uv.y += uv.height; uv.height = -uv.height; }
                    var partTint = piece.Body ? color : GamePalette.Tint(piece.Tint, PaletteCategory.LifeIndicators);
                    partTint.a *= opacity; GUI.color = partTint;
                    if (piece.Body) PaletteGui.Glow(target, PaletteCategory.LifeIndicators, round: true);
                    GUI.DrawTextureWithTexCoords(target, texture, uv, true);
                }
            }
            finally { GUI.matrix = matrix; GUI.color = tint; }
        }

        public static Matrix4x4 AnimatedGuiMatrix(Matrix4x4 baseMatrix, Rect rect, float rotation, float verticalScale)
        {
            float safeScale = Mathf.Max(.0001f, verticalScale);
            var center = new Vector3(rect.center.x, rect.center.y, 0);
            var feet = new Vector3(rect.center.x, rect.yMax, 0);
            var rotate = Matrix4x4.Translate(center) * Matrix4x4.Rotate(Quaternion.Euler(0, 0, rotation)) *
                Matrix4x4.Translate(-center);
            var scale = Matrix4x4.Translate(feet) *
                Matrix4x4.Scale(new Vector3(1 / Mathf.Sqrt(safeScale), safeScale, 1)) *
                Matrix4x4.Translate(-feet);
            return baseMatrix * rotate * scale;
        }

        public Texture2D BodyTexture(float lean)
        {
            if (jelly == null) return sourceBody.texture;
            if (bentBody == null) bentBody = PlayerSlimeVisual.CreateBodyTexture(sourceBody);
            if (float.IsNaN(lastLean) || Mathf.Abs(lean - lastLean) >= .002f)
            {
                lastLean = lean;
                jelly.PaintBody(bentBody, lean);
            }
            return bentBody;
        }
        public void Dispose()
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(bentBody); else UnityEngine.Object.DestroyImmediate(bentBody);
            bentBody = null; jelly = null; lastLean = float.NaN; pieces = null; sourceRoot = null; sourceBody = null;
        }
    }
}
