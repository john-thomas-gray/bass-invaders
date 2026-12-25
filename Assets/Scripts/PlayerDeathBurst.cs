using UnityEngine;

namespace CandyCruisers
{
    // Detached placeholder artwork; its owning cue controls time and cleanup.
    public sealed class PlayerDeathBurst : MonoBehaviour
    {
        public const float Duration = .9f;
        public const float ShatterSoundSeconds = .08f;
        public const float ShatterSeconds = .14f;
        private SpriteRenderer[] pieces;
        private Vector3[] origins, scales;
        private Color[] colors;
        private SpriteRenderer[] fragments;
        private float[] fragmentSizes;
        private EnemyColor colorKey;
        private float presentedAge;

        public static PlayerDeathBurst Create(SpriteRenderer source, Transform parent, EnemyColor color)
        {
            var root = new GameObject("Player death burst");
            root.transform.SetParent(parent, false);
            Shake.Bind(root.transform, PaletteCategory.Particles);
            var burst = root.AddComponent<PlayerDeathBurst>();
            burst.colorKey = color;
            var visuals = source.GetComponentInParent<CharacterVisuals>();
            var sources = visuals != null ? visuals.Root.GetComponentsInChildren<SpriteRenderer>() : new[] { source };
            burst.pieces = new SpriteRenderer[sources.Length];
            burst.origins = new Vector3[sources.Length];
            burst.scales = new Vector3[sources.Length];
            burst.colors = new Color[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                var original = sources[i];
                var copy = new GameObject(original.name + " snapshot", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                copy.transform.SetParent(root.transform, false);
                Shake.Bind(copy.transform, PaletteCategory.Player);
                copy.transform.position = original.transform.position;
                copy.transform.rotation = original.transform.rotation;
                copy.transform.localScale = original.transform.lossyScale;
                copy.sprite = original.sprite;
                copy.sharedMaterial = original.sharedMaterial;
                copy.sortingOrder = original.sortingOrder + 20;
                burst.pieces[i] = copy;
                burst.origins[i] = copy.transform.localPosition;
                burst.scales[i] = copy.transform.localScale;
                burst.colors[i] = original.color;
            }
            burst.fragments = new SpriteRenderer[14];
            burst.fragmentSizes = new float[burst.fragments.Length];
            for (int i = 0; i < burst.fragments.Length; i++)
            {
                var fragment = new GameObject("Player fragment", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                fragment.transform.SetParent(root.transform, false);
                fragment.sprite = EnemyPlaceholderArt.SpaceDust;
                fragment.sharedMaterial = source.sharedMaterial;
                fragment.sortingOrder = source.sortingOrder + 24;
                burst.fragments[i] = fragment;
                burst.fragmentSizes[i] = EnemyPlaceholderArt.RandomDustSize();
            }
            burst.Present(0);
            return burst;
        }

        public void Present(float age)
        {
            float flash = Mathf.Clamp01(age / ShatterSeconds);
            float scatter = Mathf.Clamp01((age - ShatterSeconds) / .22f);
            for (int i = 0; i < pieces.Length; i++)
            {
                var piece = pieces[i];
                piece.enabled = age < .36f;
                piece.color = Color.Lerp(colors[i], new Color(1, 1, 1, colors[i].a), flash);
                piece.transform.localScale = scales[i] * (1 + flash * .22f) * (1 - scatter);
                piece.transform.localPosition = origins[i] * (1 + scatter * 2);
            }
            presentedAge = age;
            PresentFragments(age);
        }

        private void LateUpdate()
        {
            // The survival clock owns this cue and stops ticking it while frozen.
            if (Time.timeScale == 0 && presentedAge >= ShatterSeconds) PresentFragments(presentedAge);
        }

        private void PresentFragments(float age)
        {
            float t = Mathf.Clamp01((age - ShatterSeconds) / (Duration - ShatterSeconds));
            var tint = GamePalette.Get(colorKey, PaletteCategory.Particles);
            var scale = GamePalette.SquashScale3(PaletteCategory.Particles);
            for (int i = 0; i < fragments.Length; i++)
            {
                var fragment = fragments[i];
                fragment.enabled = age >= ShatterSeconds && age < Duration;
                float angle = i * Mathf.PI * 2 / fragments.Length;
                Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                fragment.transform.localPosition = direction * (.1f + t * .8f) + Vector3.down * t * t * .18f;
                float shimmer = .5f + .5f * Mathf.Sin(age * (8 + i % 5) + i * 2.399963f);
                fragment.transform.localScale = scale * fragmentSizes[i] * Mathf.Lerp(.9f, 1.1f, shimmer);
                var color = Color.Lerp(Color.white, tint, Mathf.Min(1, t * 4));
                color.a = tint.a * (1 - t * t) * Mathf.Lerp(.7f, 1, shimmer);
                fragment.color = color;
            }
        }
    }
}
