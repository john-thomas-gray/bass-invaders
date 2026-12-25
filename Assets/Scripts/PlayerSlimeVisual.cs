using UnityEngine;

namespace CandyCruisers
{
    // Bend the authored pixel rows, leaving the actor and its collision bounds alone.
    [DefaultExecutionOrder(100)]
    public sealed class PlayerSlimeVisual : MonoBehaviour
    {
        private SpriteRenderer body;
        private Transform[] face;
        private Vector3[] facePositions;
        private float[] faceHeights;
        private float[] pupilTravel;
        private Transform visualRoot;
        private bool hasPupils;
        private Vector2 gazeDirection = Vector2.up;
        public EnemyMissile GazeTarget { get; private set; }
        public const float GazeResponse = 10;
        private Color32[] sourcePixels, pixels;
        // A death snapshot can still reference the previous sprite after a switch.
        private readonly System.Collections.Generic.Dictionary<Sprite, Sprite> animated = new();
        private bool smooth;
        private float lastDrawnLean = float.NaN;
        private Vector3 previousPosition;
        private float lean, velocity;
        private Sprite sprite;
        private Texture2D texture;
        internal Sprite AnimatedSprite => sprite;

        public Vector3 DefaultPupilPosition(Transform pupil)
        {
            if (face != null)
                for (int i = 0; i < face.Length; i++)
                    if (face[i] == pupil) return pupil.parent.TransformPoint(facePositions[i]);
            return pupil.position;
        }

        public Vector3 FaceDisplacement(Transform piece, Transform relativeTo)
        {
            if (face == null) return Vector3.zero;
            for (int i = 0; i < face.Length; i++)
                if (face[i] != null && (piece == face[i] || piece.IsChildOf(face[i])))
                    return relativeTo.InverseTransformVector(face[i].parent.TransformVector(face[i].localPosition - facePositions[i]));
            return Vector3.zero;
        }

        public float FaceHeight(Transform piece)
        {
            if (face != null)
                for (int i = 0; i < face.Length; i++)
                    if (face[i] != null && (piece == face[i] || piece.IsChildOf(face[i]))) return faceHeights[i];
            return 0;
        }

        public static float OpposingLean(float horizontalSpeed) => Mathf.Clamp(horizontalSpeed * 2.5f, -18, 18);
        public static float JellyOffset(float height, float leanDegrees, bool smooth = false)
        {
            // Bumbus has straight sides below the eyes. Keep those full-width rows in frame.
            float t = smooth ? Mathf.Clamp01(height) : Mathf.InverseLerp(.45f, 1, height);
            return -Mathf.Clamp(leanDegrees, -24, 24) / 18 * .28f * t * t;
        }

        internal float FaceOffset(float height, float degrees) => JellyOffset(height, degrees, smooth);

        public void Configure(CharacterVisuals art, bool originalDome = false)
        {
            if (art.Body == null || art.Body.sprite == null || art.Root == transform) return;
            var original = art.Body.sprite;
            if (original == sprite) return;
            body = art.Body;
            smooth = originalDome;
            hasPupils = false;
            lastDrawnLean = float.NaN;
            sprite = null;
            texture = null;
            var rect = original.rect;
            if (smooth || original.texture.isReadable && rect.height > 1)
            {
                if (!animated.TryGetValue(original, out sprite))
                {
                    var surface = CreateBodyTexture(original, smooth);
                    var size = new Vector2(surface.width, surface.height);
                    sprite = Sprite.Create(surface, new Rect(Vector2.zero, size), original.pivot / rect.size,
                        smooth ? size.x : original.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                    sprite.name = surface.name;
                    animated.Add(original, sprite);
                }
                texture = sprite.texture;
                if (!smooth)
                {
                    var source = original.texture.GetPixels((int)rect.x, (int)rect.y, (int)rect.width, (int)rect.height);
                    sourcePixels = System.Array.ConvertAll(source, color => (Color32)color);
                }
                pixels = new Color32[texture.width * texture.height];
                body.sprite = sprite;
            }
            var features = new System.Collections.Generic.List<Transform>();
            foreach (var part in art.Root.GetComponentsInChildren<SpriteRenderer>())
            {
                if (part == body || art.GetComponent<PlayerShockVisual>()?.OwnsSprite(part) == true ||
                    art.GetComponent<PlayerShootingAnimation>()?.OwnsSprite(part) == true) continue;
                art.BindPlayerFeature(part);
                bool followsAnotherFeature = false;
                for (var parent = part.transform.parent; parent != null && parent != art.Root; parent = parent.parent)
                    if (parent.GetComponent<SpriteRenderer>() != null && parent != body.transform)
                        followsAnotherFeature = true;
                if (!followsAnotherFeature) features.Add(part.transform);
            }
            face = features.ToArray();
            facePositions = new Vector3[face.Length];
            faceHeights = new float[face.Length];
            pupilTravel = new float[face.Length];
            if (visualRoot == null) gazeDirection = art.Root.up;
            visualRoot = art.Root;
            for (int i = 0; i < face.Length; i++)
            {
                facePositions[i] = face[i].localPosition;
                faceHeights[i] = (body.transform.InverseTransformPoint(face[i].position).y - original.bounds.min.y) / original.bounds.size.y;
                if (face[i].name != "Pupil") continue;
                Transform eye = null;
                float nearest = float.PositiveInfinity;
                foreach (var feature in face)
                {
                    float distance = (feature.position - face[i].position).sqrMagnitude;
                    if (feature.name != "Eye" || distance >= nearest) continue;
                    eye = feature; nearest = distance;
                }
                if (eye == null) continue;
                // Both halves of the eye travel together even at maximum lean.
                faceHeights[i] = (body.transform.InverseTransformPoint(eye.position).y - original.bounds.min.y) / original.bounds.size.y;
                // Keep the authored horizontal alignment while looking around.
                pupilTravel[i] = face[i].localPosition.y - face[i].parent.InverseTransformPoint(eye.position).y;
                hasPupils = true;
            }
            RenderJelly();
            previousPosition = transform.position;
        }

        private void LateUpdate()
        {
            if (body == null || Time.deltaTime <= 0) return;
            float dx = transform.position.x - previousPosition.x;
            previousPosition = transform.position;
            TickMotion(dx, Time.deltaTime);
            TickGaze(Time.deltaTime);
        }

        public void TickGaze(float seconds)
        {
            if (body == null || !hasPupils || seconds <= 0) return;
            var nearest = CanTrackMissile(GazeTarget) ? GazeTarget : null;
            float distance = nearest != null ? ((Vector2)(nearest.transform.position - transform.position)).sqrMagnitude : float.PositiveInfinity;
            foreach (var missile in FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
            {
                if (!CanTrackMissile(missile)) continue;
                float candidate = ((Vector2)(missile.transform.position - transform.position)).sqrMagnitude;
                if (candidate >= distance) continue;
                nearest = missile; distance = candidate;
            }
            GazeTarget = nearest;
            Vector2 target = nearest != null ? (Vector2)(nearest.transform.position - EyeCenter()) : (Vector2)visualRoot.up;
            if (target.sqrMagnitude < .000001f) target = visualRoot.up;
            gazeDirection = Vector2.Lerp(gazeDirection, target.normalized, 1 - Mathf.Exp(-GazeResponse * seconds));
            RenderJelly();
        }

        private static bool CanTrackMissile(EnemyMissile missile)
        {
            if (missile == null || !missile.isActiveAndEnabled || missile.Finished) return false;
            var position = missile.transform.position;
            // The visible rim ends at +/-5.5, before the missiles' delayed cleanup boundary.
            return Mathf.Abs(position.x) <= PlayerMovement.HalfWidth && Mathf.Abs(position.y) <= 5.5f;
        }

        private Vector3 EyeCenter()
        {
            var center = Vector3.zero;
            int count = 0;
            foreach (var feature in face)
            {
                if (feature == null || feature.name != "Eye") continue;
                center += feature.position;
                count++;
            }
            return count > 0 ? center / count : transform.position;
        }

        public void TickMotion(float dx, float seconds)
        {
            if (body == null || seconds <= 0) return;
            // Wrapping and respawning are teleports, not acceleration impulses.
            float target = Mathf.Abs(dx) < .8f ? OpposingLean(dx / seconds) : 0;
            float dt = Mathf.Min(seconds, .035f);
            velocity += ((target - lean) * 110 - velocity * 12) * dt;
            lean += velocity * dt;
            RenderJelly();
        }

        private void RenderJelly()
        {
            if (texture != null && (float.IsNaN(lastDrawnLean) || Mathf.Abs(lastDrawnLean - lean) >= .002f))
            {
                lastDrawnLean = lean;
                PaintBody(texture, lean);
            }
            for (int i = 0; i < face.Length; i++)
            {
                if (face[i] == null) continue;
                var displacement = body.transform.TransformVector(Vector3.right *
                    (texture != null ? FaceOffset(faceHeights[i], lean) * sprite.bounds.size.x * .5f : 0));
                face[i].localPosition = facePositions[i] + face[i].parent.InverseTransformVector(displacement);
                if (pupilTravel[i] > 0)
                    face[i].localPosition += (face[i].parent.InverseTransformDirection(gazeDirection) - Vector3.up) * pupilTravel[i];
            }
        }

        internal static Texture2D CreateBodyTexture(Sprite source, bool originalDome = false) =>
            new Texture2D(originalDome ? 128 : (int)source.rect.width, originalDome ? 128 : (int)source.rect.height,
                TextureFormat.RGBA32, false)
            {
                name = originalDome ? "Original" : source.name, filterMode = source.texture.filterMode, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

        internal void PaintBody(Texture2D target, float degrees)
        {
            // The player and spare lives each own a texture, but always start from the same resting pixels.
            int width = target.width, height = target.height;
            if (smooth) PaintDome(pixels, width, degrees);
            else PaintRows(width, height, degrees);
            target.SetPixels32(pixels);
            target.Apply(false);
        }

        private void PaintRows(int width, int height, float degrees)
        {
            System.Array.Clear(pixels, 0, pixels.Length);
            for (int y = 0; y < height; y++)
            {
                int shift = Mathf.RoundToInt(JellyOffset((float)y / (height - 1), degrees) * width * .5f);
                int row = y * width;
                System.Array.Copy(sourcePixels, row + Mathf.Max(0, -shift), pixels, row + Mathf.Max(0, shift),
                    width - Mathf.Abs(shift));
            }
        }

        private static void PaintDome(Color32[] pixels, int size, float lean)
        {
            for (int y = 0; y < size; y++)
            {
                float height = (float)y / (size - 1);
                float halfWidth = Mathf.Sqrt(Mathf.Max(0, 1 - height * height)) *
                    Mathf.Lerp(.91f, 1, Mathf.Clamp01(height * 12));
                float offset = JellyOffset(height, lean, true);
                for (int x = 0; x < size; x++)
                {
                    float px = (x + .5f) / size * 2 - 1;
                    byte alpha = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01((halfWidth - Mathf.Abs(px - offset)) * size / 2));
                    pixels[y * size + x] = new Color32(255, 255, 255, alpha);
                }
            }
        }

        private void OnDestroy()
        {
            foreach (var frame in animated.Values)
            {
                if (frame == null) continue;
                var surface = frame.texture;
                if (Application.isPlaying) { Destroy(frame); Destroy(surface); }
                else { DestroyImmediate(frame); DestroyImmediate(surface); }
            }
        }
    }
}
