using UnityEngine;

namespace CandyCruisers
{
    [AddComponentMenu("Candy Cruisers/Squash and Stretch"), DisallowMultipleComponent]
    [DefaultExecutionOrder(1000)]
    public sealed class SquashAndStretch : MonoBehaviour
    {
        [Tooltip("Leave empty for this character's artwork or this object's transform.")]
        public Transform target;
        [Min(0), Tooltip("Seconds per event. Zero keeps the effect running until EndSquashAndStretch.")]
        public float duration = 1f;
        [HideInInspector] public int squashChannel;
        public SquashStretchSettings squash = new SquashStretchSettings { enabled = true };

        private SquashStretchSettings Settings => GamePalette.ChannelSquash(squashChannel) ?? squash;
        private CharacterVisuals character;
        private Transform active;
        private Vector3 renderScale = Vector3.one, originalScale;
        private double started;
        private float seconds;
        private int renderDepth;
        public bool IsActive => active != null;

        public void BeginSquashAndStretch() => SquashAndStretchFor(duration);

        public void SquashAndStretchFor(float durationSeconds)
        {
            EndSquashAndStretch();
            if (!isActiveAndEnabled || Settings?.Active != true) return;
            active = target != null ? target : transform;
            started = Time.unscaledTimeAsDouble;
            seconds = Mathf.Max(0, durationSeconds);
            var art = active.GetComponentInParent<CharacterVisuals>();
            if (art != null && art.Root != null && art.Root != art.transform &&
                (active == art.transform || active == art.Root || art.Body != null && active == art.Body.transform))
            {
                character = art;
                return;
            }
            // For arbitrary scene objects, only modify the transform while a camera
            // renders it. Physics, input and animation keep their normal coordinates.
            Camera.onPreCull += BeforeCamera;
            Camera.onPostRender += AfterCamera;
        }

        private void BeforeCamera(Camera camera)
        {
            if (active == null || renderDepth++ != 0) return;
            originalScale = active.localScale;
            active.localScale = Vector3.Scale(originalScale, renderScale);
        }

        private void AfterCamera(Camera camera)
        {
            if (renderDepth > 0 && --renderDepth == 0 && active != null) active.localScale = originalScale;
        }

        public void EndSquashAndStretch()
        {
            if (character != null) character.SetEventHeight(1);
            Camera.onPreCull -= BeforeCamera;
            Camera.onPostRender -= AfterCamera;
            if (renderDepth > 0 && active != null) active.localScale = originalScale;
            renderDepth = 0;
            renderScale = Vector3.one;
            character = null;
            active = null;
        }

        private void OnDisable() => EndSquashAndStretch();
        private void LateUpdate()
        {
            if (!ReferenceEquals(active, null)) Tick(Time.unscaledTimeAsDouble);
        }

        public void Tick(double now)
        {
            double elapsed = now - started;
            var effect = Settings;
            if (active == null || effect?.Active != true || seconds > 0 && elapsed >= seconds)
            {
                EndSquashAndStretch();
                return;
            }
            // Local events restart at neutral. A linked event joins the shared phase.
            var scale = effect.SampleAt(ReferenceEquals(effect, squash) ? elapsed : now);
            if (character != null)
            {
                bool shared = squashChannel > 0 && GamePalette.UsesSquashChannel(character.ActorCategory, squashChannel);
                character.SetEventHeight(shared ? 1 : scale.y);
            }
            else renderScale = new Vector3(scale.x, scale.y, 1);
        }
    }
}
