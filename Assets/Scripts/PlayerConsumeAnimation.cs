using UnityEngine;

namespace CandyCruisers
{
    [DefaultExecutionOrder(125), DisallowMultipleComponent]
    public sealed class PlayerConsumeAnimation : MonoBehaviour
    {
        public const float DefaultScale = 1.3f, DefaultFlashSeconds = .1f, DefaultPulseSeconds = .24f;
        [SerializeField, Range(1, 2)] private float peakScale = DefaultScale;
        [SerializeField, Min(.001f)] private float flashSeconds = DefaultFlashSeconds;
        [SerializeField, Min(.001f)] private float pulseSeconds = DefaultPulseSeconds;
        private PlayerMovement player;
        private CharacterVisuals art;
        private TongueShot tongue;
        private bool automatic = true, subscribed;
        private float age;
        public bool Active { get; private set; }
        public bool Flashing => Active && age < Mathf.Max(.001f, flashSeconds);
        public float Scale { get; private set; } = 1;

        public void CopySettingsFrom(PlayerConsumeAnimation source)
        {
            if (source == null || source == this) return;
            peakScale = source.peakScale;
            flashSeconds = source.flashSeconds;
            pulseSeconds = source.pulseSeconds;
            if (Active) Present();
        }

        public void Configure(PlayerMovement actor, TongueShot shot, bool listenForDelivery = true)
        {
            Unsubscribe();
            player = actor;
            art = CharacterVisuals.Ensure(actor.gameObject);
            tongue = shot;
            automatic = listenForDelivery;
            Subscribe();
        }

        private void Subscribe()
        {
            if (!automatic || subscribed || tongue == null) return;
            tongue.EnemyDelivered += Begin;
            subscribed = true;
        }
        private void Unsubscribe()
        {
            if (subscribed && tongue != null) tongue.EnemyDelivered -= Begin;
            subscribed = false;
        }
        private void OnEnable() => Subscribe();
        private void OnDisable() { Unsubscribe(); Cancel(); }
        private void LateUpdate() => Tick(Time.deltaTime);

        public void Begin()
        {
            age = 0;
            Active = true;
            Present();
            if (automatic && player != null) player.Combat.RefreshPresentation(Time.time);
        }

        public void Tick(float seconds)
        {
            if (!Active || seconds < 0 || player != null && player.Grid?.GetComponent<GameSession>()?.IsPaused == true) return;
            age += Mathf.Max(0, seconds);
            if (age >= Mathf.Max(flashSeconds, pulseSeconds)) Active = false;
            Present();
            if (automatic && player != null) player.Combat.RefreshPresentation(Time.time);
        }

        private void Present()
        {
            float progress = Mathf.Clamp01(age / Mathf.Max(.001f, pulseSeconds));
            float pulse = progress < .3f ? Mathf.SmoothStep(0, 1, progress / .3f) :
                Mathf.SmoothStep(1, 0, (progress - .3f) / .7f);
            Scale = Active ? Mathf.Lerp(1, peakScale, pulse) : 1;
            if (art != null) art.SetEventScale(Scale);
        }

        public Color Tint(Color underneath) => Flashing ? new Color(1, 1, 1, underneath.a) : underneath;

        public void Cancel()
        {
            Active = false;
            Scale = 1;
            if (art != null) art.SetEventScale(1);
            if (automatic && player != null) player.Combat.RefreshPresentation(Time.time);
        }
    }
}
