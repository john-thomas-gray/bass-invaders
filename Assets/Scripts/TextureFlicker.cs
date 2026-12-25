using UnityEngine;

namespace CandyCruisers
{
    [AddComponentMenu("Candy Cruisers/Texture Flicker"), DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class TextureFlicker : MonoBehaviour
    {
        [Tooltip("Leave empty to use this character's body or the renderer on this object.")]
        public Renderer target;
        [Min(0), Tooltip("Seconds after BeginFlicker. Zero keeps flickering until EndFlicker.")]
        public float duration = 1f;
        [HideInInspector] public int flickerChannel;
        public FlickerSettings flicker = new FlickerSettings { enabled = true };
        private FlickerSettings Settings => GamePalette.ChannelFlicker(flickerChannel) ?? flicker;

        private static readonly int TextureFilter = Shader.PropertyToID("_TextureFlicker");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Tint = Shader.PropertyToID("_Color");
        private static Shader defaultSprite;
        private static Material plainSprite, snappedSprite;
        private Renderer active;
        private PaletteCategory bodyCategory;
        private bool hasOverlay;
        private Material source, replacement;
        private MaterialPropertyBlock original, overlay;
        private double started;
        private float seconds;
        public bool IsFlickering => active != null;

        public void BeginFlicker() => FlickerFor(duration);

        public void FlickerFor(float durationSeconds)
        {
            EndFlicker();
            if (!isActiveAndEnabled || Settings?.Active != true) return;
            var renderer = target;
            if (renderer == null && TryGetComponent<CharacterVisuals>(out var character)) renderer = character.Body;
            if (renderer == null) renderer = GetComponent<Renderer>();
            if (renderer == null || renderer.sharedMaterial == null) return;

            active = renderer;
            bodyCategory = PaletteCategory.Original;
            var visuals = renderer.GetComponentInParent<CharacterVisuals>();
            if (visuals != null && visuals.Body == renderer) bodyCategory = visuals.ActorCategory;
            started = Time.unscaledTimeAsDouble;
            seconds = Mathf.Max(0, durationSeconds);
        }

        public void EndFlicker()
        {
            RestoreOverlay();
            active = null;
        }

        private void RestoreOverlay()
        {
            if (!hasOverlay) return;
            if (active != null && active.sharedMaterial != null)
            {
                if (active.sharedMaterial == replacement) active.sharedMaterial = source;
                active.SetPropertyBlock(original.isEmpty ? null : original, 0);
            }
            source = replacement = null;
            hasOverlay = false;
        }

        // Attachments can outlive an event and need the material to restore later.
        internal static Material SourceMaterial(Renderer renderer)
        {
            var material = renderer.sharedMaterial;
            if (material == null || material != plainSprite && material != snappedSprite) return material;
            var effect = renderer.GetComponentInParent<TextureFlicker>();
            return effect != null && effect.active == renderer && effect.replacement == material ? effect.source : material;
        }

        private static Material SpriteMaterial(bool snap)
        {
            var material = snap ? snappedSprite : plainSprite;
            if (material != null) return material;
            material = new Material(Resources.Load<Shader>("FlickerSprite")) { name = "Flicker sprite" };
            if (snap)
            {
                material.EnableKeyword("PIXELSNAP_ON");
                snappedSprite = material;
            }
            else plainSprite = material;
            return material;
        }

        private void OnDisable() => EndFlicker();
        private void LateUpdate()
        {
            if (IsFlickering) Tick(Time.unscaledTimeAsDouble);
        }

        public void Tick(double now)
        {
            double elapsed = now - started;
            var settings = Settings;
            if (!isActiveAndEnabled || active == null || settings?.Active != true ||
                (seconds > 0 && elapsed >= seconds))
            {
                EndFlicker();
                return;
            }

            // A character's body tint may already include the same pulse. Keep the
            // event timer running so unlinking the category resumes this layer.
            if (flickerChannel > 0 && GamePalette.UsesFlickerChannel(bodyCategory, flickerChannel))
            {
                RestoreOverlay();
                return;
            }
            var material = active.sharedMaterial;
            if (material == null) return;
            if (!hasOverlay)
            {
                original ??= new MaterialPropertyBlock();
                overlay ??= new MaterialPropertyBlock();
                active.GetPropertyBlock(original, 0);
                hasOverlay = true;
            }
            if (active is SpriteRenderer && material != replacement)
            {
                if (defaultSprite == null) defaultSprite = Shader.Find("Sprites/Default");
                if (material.shader == defaultSprite)
                {
                    source = material;
                    replacement = SpriteMaterial(source.IsKeywordEnabled("PIXELSNAP_ON"));
                    active.sharedMaterial = material = replacement;
                }
                else source = replacement = null;
            }

            // A slot override takes precedence over the renderer block. Copy the latest
            // gameplay values each frame so ending the event simply uncovers them.
            if (original.isEmpty) active.GetPropertyBlock(overlay);
            else
            {
                active.SetPropertyBlock(original, 0);
                active.GetPropertyBlock(overlay, 0);
            }
            double sampleTime = ReferenceEquals(settings, flicker) ? elapsed : now;
            if (material.HasProperty(TextureFilter))
            {
                if (material == replacement && !overlay.HasColor(Tint)) overlay.SetColor(Tint, source.GetColor(Tint));
                var sample = settings.SampleAt(sampleTime);
                overlay.SetVector(TextureFilter, new Vector4(sample.x, sample.y, 0, 0));
            }
            else
            {
                int property = material.HasProperty(BaseColor) ? BaseColor : Tint;
                if (!material.HasProperty(property)) { EndFlicker(); return; }
                var tint = overlay.HasColor(property) ? overlay.GetColor(property) : material.GetColor(property);
                overlay.SetColor(property, settings.Apply(tint, sampleTime));
            }
            active.SetPropertyBlock(overlay, 0);
        }
    }
}
