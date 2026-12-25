using UnityEngine;

namespace CandyCruisers
{
    public enum WiggleDirection { Outward, Inward, Standing }

    [System.Serializable]
    public sealed class WiggleSettings : TimedEffectSettings
    {
        public new const float DefaultMilliseconds = 250;
        public const float DefaultAmplitude = .22f, DefaultFrequency = 2, DefaultDamping = .15f;
        public const float DefaultStraightenAt = .9f, DefaultVerticalStretch = .25f;
        [Range(0, .4f)] public float amplitude = DefaultAmplitude;
        [Range(.25f, 6)] public float frequency = DefaultFrequency;
        public WiggleDirection direction;
        public bool pinTip = true;
        [Range(0, 1)] public float straightenAt = DefaultStraightenAt;
        [Range(0, .6f)] public float verticalStretch = DefaultVerticalStretch;
        public bool wiggleOnRetract;
        [Range(0, 1)] public float damping = DefaultDamping;

        public WiggleSettings()
        {
            enabled = true;
            milliseconds = DefaultMilliseconds;
        }

        // A hit takes priority over both the extension wave and the optional miss animation.
        internal void Sample(float extension, bool contact, bool returning, float returnSeconds,
            out float wave, out float stretch)
        {
            wave = stretch = 0;
            if (!Active) return;
            if (contact)
            {
                stretch = verticalStretch;
                return;
            }
            if (returning)
            {
                float fade = damping > 0 ? Mathf.Clamp01(returnSeconds / damping) : 1;
                stretch = verticalStretch * (1 - Mathf.SmoothStep(0, 1, fade));
                if (wiggleOnRetract) wave = amplitude * Mathf.Sin(Mathf.PI * fade) * (1 - fade);
                return;
            }
            if (extension < straightenAt)
                wave = amplitude * Mathf.SmoothStep(1, 0, extension / straightenAt);
            else
                stretch = verticalStretch * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(straightenAt, 1, extension));
        }

        internal float Phase(double seconds) => (float)(Cycle(seconds, null) % 1) * (2 * Mathf.PI);

        internal float Offset(float t, float phase)
        {
            // Keep the mouth anchored. Ease just the ends so the first wave is still pronounced.
            float distance = pinTip ? Mathf.Min(t, 1 - t) : t;
            float envelope = Mathf.SmoothStep(0, 1, distance * 8);
            float angle = t * frequency * (2 * Mathf.PI);
            return envelope * (direction switch
            {
                WiggleDirection.Inward => Mathf.Sin(angle + phase),
                WiggleDirection.Standing => Mathf.Sin(angle) * Mathf.Cos(phase),
                _ => Mathf.Sin(angle - phase)
            });
        }
    }

    // Optional event override. Ordinary shots use the Player Shot palette automatically.
    [AddComponentMenu("Candy Cruisers/Tongue Wiggle"), DisallowMultipleComponent]
    public sealed class TongueWiggle : MonoBehaviour
    {
        [Tooltip("Leave empty to use the tongue on this object or one of its children.")]
        public TongueShot target;
        [Min(0), Tooltip("Seconds per event. Zero keeps the override until EndWiggle.")]
        public float duration = 1;
        [HideInInspector] public int wiggleChannel;
        public WiggleSettings wiggle = new WiggleSettings();

        private TongueShot active;
        private double started;
        private float seconds;
        public bool IsActive => active != null && active.WiggleOverride == this;
        internal WiggleSettings Settings(out double time)
        {
            var linked = GamePalette.ChannelWiggle(wiggleChannel);
            time = Time.unscaledTimeAsDouble - (linked == null ? started : 0);
            return linked ?? wiggle;
        }

        public void BeginWiggle() => WiggleFor(duration);

        public void WiggleFor(float durationSeconds)
        {
            EndWiggle();
            if (!isActiveAndEnabled || Settings(out _)?.Active != true) return;
            active = target != null ? target : GetComponentInChildren<TongueShot>();
            if (active == null) return;
            started = Time.unscaledTimeAsDouble;
            seconds = Mathf.Max(0, durationSeconds);
            active.WiggleOverride = this;
        }

        public void EndWiggle()
        {
            if (IsActive) active.WiggleOverride = null;
            active = null;
        }

        private void Update()
        {
            if (IsActive && (seconds > 0 && Time.unscaledTimeAsDouble - started >= seconds ||
                Settings(out _)?.Active != true)) EndWiggle();
        }

        private void OnDisable() => EndWiggle();
    }
}
