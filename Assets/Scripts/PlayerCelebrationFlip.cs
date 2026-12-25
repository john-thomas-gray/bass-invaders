using UnityEngine;

namespace CandyCruisers
{
    [DefaultExecutionOrder(200)]
    public sealed class PlayerCelebrationFlip : MonoBehaviour
    {
        private Transform pivot;
        private CharacterVisuals visuals;
        private float elapsed, duration;
        private float rotationSign = -1;
        public bool Active => duration > 0 && elapsed < duration;

        public static Rect BounceSupportRect(Rect bar)
        {
            float padding = bar.width * .05f;
            return new Rect(bar.x - padding, bar.y, bar.width + padding * 2, bar.height);
        }

        public static bool TryDirection(float bodyLeft, float bodyRight, float barLeft, float barRight,
            float movement, out bool clockwise)
        {
            clockwise = true;
            float width = bodyRight - bodyLeft;
            float left = Mathf.Max(bodyLeft, barLeft), right = Mathf.Min(bodyRight, barRight);
            float overlap = right - left;
            if (width <= 0 || overlap <= 0 || overlap + width * .000001f < width * .1f) return false;
            // Positive rotation lifts the right side; broad support instead follows travel.
            clockwise = overlap > width * .5f && movement != 0
                ? movement > 0 : (left + right) <= (bodyLeft + bodyRight);
            return true;
        }

        public void Begin(float seconds, bool clockwise = true)
        {
            visuals = CharacterVisuals.Ensure(gameObject);
            visuals.ResetJumpPose();
            if (pivot == null)
            {
                if (visuals.Root == null || visuals.Root == transform) return;
                // Keep the hop outside the shared foot-anchored stretch and beat pivots.
                var root = visuals.Root;
                while (root.parent != null && root.parent != transform) root = root.parent;
                pivot = new GameObject("Celebration trampoline").transform;
                pivot.SetParent(root.parent, false);
                root.SetParent(pivot, false);
            }
            elapsed = 0;
            rotationSign = clockwise ? -1 : 1;
            duration = Mathf.Max(.001f, seconds);
            Present();
        }

        private void LateUpdate()
        {
            var player = GetComponent<PlayerMovement>();
            if (player != null && !player.Survival.Alive) { ResetPose(); return; }
            Tick(Time.deltaTime);
        }

        public void Tick(float seconds)
        {
            if (!Active) return;
            float next = elapsed + Mathf.Max(0, seconds);
            float overshoot = Mathf.Max(0, next - duration);
            bool landed = next >= duration;
            elapsed = Mathf.Min(duration, next);
            Present();
            if (landed) visuals.BeginLanding(overshoot);
        }

        private void Present()
        {
            if (pivot == null) return;
            // Store energy on the bar, then release it without extending the reward's deadline.
            float anticipation = Mathf.Min(.08f, duration * .2f);
            float t = Mathf.Clamp01((elapsed - anticipation) / (duration - anticipation));
            if (elapsed < anticipation)
            {
                float compression = elapsed / anticipation;
                visuals.SetJumpStretch(compression < .65f
                    ? Mathf.SmoothStep(1, .72f, compression / .65f)
                    : Mathf.SmoothStep(.72f, 1, (compression - .65f) / .35f));
            }
            else
            {
                float stretch = t < .1f ? Mathf.SmoothStep(0, 1, t / .1f)
                    : 1 - Mathf.SmoothStep(0, 1, (t - .1f) / .3f);
                visuals.SetJumpStretch(1 + .3f * stretch);
            }
            pivot.localPosition = Vector3.up * (.8f * 4 * t * (1 - t));
            pivot.localRotation = Quaternion.Euler(0, 0, rotationSign * 360 * Mathf.SmoothStep(0, 1, t));
            if (t >= 1) ResetPose();
        }

        private void ResetPose()
        {
            if (duration > 0 && visuals != null) visuals.ResetJumpPose();
            duration = 0;
            if (pivot == null) return;
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;
        }

        public void Cancel() => ResetPose();

        private void OnDisable() => ResetPose();
    }
}
