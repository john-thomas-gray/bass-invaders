using UnityEngine;

namespace CandyCruisers
{
  public static class ScreenShake
  {
    public static Vector3 Sample(
      float elapsed,
      float strength,
      float duration)
    {
      if (elapsed < 0f ||
      elapsed >= duration ||
      strength <= 0f)
      {
        return Vector3.zero;
      }

      float hold = Mathf.Min(1f / 30f, duration * .25f);

      float progress = Mathf.InverseLerp(
        hold,
        duration,
        elapsed
      );

      float decay = (1f - progress) * (1f - progress);

      // Calculate horizontal and vertical movement.
            float x = Mathf.Cos(progress * Mathf.PI * 3f);
            float y = Mathf.Sin(progress * Mathf.PI * 4f) * .5f;

            return new Vector3(x, y, 0f) * strength * decay;
        }

        public static Vector3 ForLifeLoss(
            PlayerLifeIcons lifeIcons,
            float strength,
            float duration)
        {
            if (lifeIcons == null || !lifeIcons.Active)
            {
                return Vector3.zero;
            }

            float elapsed =
                lifeIcons.Age - PlayerDeathBurst.ShatterSeconds;

            return Sample(elapsed, strength, duration);
        }
    }
}
