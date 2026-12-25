using UnityEngine;

namespace CandyCruisers
{
    [System.Serializable]
    public sealed class ShakeSettings : TimedEffectSettings
    {
        public new const float DefaultMilliseconds = 80;
        public const float DefaultXRange = .06f, DefaultYRange = .04f;
        public static AnimationCurve DefaultCurve => AnimationCurve.EaseInOut(0, 0, 1, 1);
        [Range(0, .5f)] public float xRange = DefaultXRange;
        [Range(0, .5f)] public float yRange = DefaultYRange;
        public AnimationCurve curve = DefaultCurve;

        public ShakeSettings() => milliseconds = DefaultMilliseconds;

        // Each step has a stable destination, independent of frame rate and Unity's gameplay random stream.
        private static float SignedOffset(uint index)
        {
            unchecked
            {
                index ^= index >> 16;
                index *= 0x7feb352d;
                index ^= index >> 15;
                index *= 0x846ca68b;
                index ^= index >> 16;
                return (index >> 8) * (2f / 16777215f) - 1;
            }
        }

        public Vector2 SampleAt(double seconds, double? songBeat = null, int seed = 0)
        {
            if (!Active || xRange == 0 && yRange == 0) return Vector2.zero;
            double step = Cycle(seconds, songBeat);
            double whole = System.Math.Floor(step);
            float progress = (float)(step - whole);
            float t = curve == null || curve.length == 0 ? progress : Mathf.Clamp01(curve.Evaluate(progress));
            unchecked
            {
                uint i = (uint)(long)whole * 2 + (uint)seed * 0x9e3779b9 + 17;
                return new Vector2(
                    Mathf.Lerp(SignedOffset(i), SignedOffset(i + 2), t) * xRange,
                    Mathf.Lerp(SignedOffset(i + 1), SignedOffset(i + 3), t) * yRange);
            }
        }
    }

    [AddComponentMenu("Candy Cruisers/Shake"), DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class Shake : MonoBehaviour
    {
        [Tooltip("Leave empty for this object's character artwork or its own transform.")]
        public Transform target;
        [Tooltip("Keep shaking whenever this component is enabled.")]
        public bool continuous;
        [Min(0), Tooltip("Seconds per trigger. Zero runs until EndShake.")]
        public float duration = .3f;
        [HideInInspector] public int shakeChannel;
        public ShakeSettings shake = new ShakeSettings { enabled = true };

        private ShakeBinding binding;
        private Transform selected;
        private bool triggered;
        private double started;
        private float seconds;
        public bool IsActive => binding != null && binding.Source == this;
        public Vector2 Offset { get; private set; }

        internal static void Bind(Transform artwork, PaletteCategory category)
        {
            if (!Application.isPlaying || artwork == null || category == PaletteCategory.Original) return;
            ShakeBinding.For(artwork).Category = category;
        }

        public void BeginShake() => ShakeFor(duration);

        public void ShakeFor(float durationSeconds)
        {
            if (!isActiveAndEnabled) return;
            seconds = Mathf.Max(0, durationSeconds);
            started = Time.unscaledTimeAsDouble;
            triggered = true;
            Tick(started);
        }

        public void EndShake()
        {
            triggered = false;
            if (!continuous) Release();
        }

        private void Release()
        {
            if (IsActive) binding.Source = null;
            selected = null;
            binding = null;
            Offset = Vector2.zero;
        }

        private void OnEnable()
        {
            started = Time.unscaledTimeAsDouble;
            if (continuous) Tick(started);
        }

        private void OnDisable()
        {
            triggered = false;
            Release();
        }

        private void LateUpdate()
        {
            if (triggered || continuous || binding != null) Tick(Time.unscaledTimeAsDouble);
        }

        public void Tick(double now)
        {
            if (triggered && seconds > 0 && now - started >= seconds) triggered = false;
            var linked = GamePalette.ChannelShake(shakeChannel);
            var settings = linked ?? shake;
            if (!isActiveAndEnabled || !continuous && !triggered || settings?.Active != true)
            {
                triggered = false;
                Release();
                return;
            }
            var requested = target != null ? target : transform;
            if (selected != requested || binding == null)
            {
                Release();
                selected = requested;
                var art = requested.GetComponentInParent<CharacterVisuals>();
                if (art != null && art.Root != null &&
                    (requested == art.transform || art.Body != null && requested == art.Body.transform))
                    requested = art.Root;
                binding = ShakeBinding.For(requested);
                binding.Source = this;
            }
            // A shared channel joins the current step. A local trigger starts its own clock.
            Offset = linked != null ? settings.SampleAt(now, seed: shakeChannel) :
                settings.SampleAt(now - started, seed: GetInstanceID());
        }
    }
}
