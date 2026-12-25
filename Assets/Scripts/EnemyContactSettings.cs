using UnityEngine;

namespace CandyCruisers
{
    [System.Serializable]
    public sealed class EnemyContactSettings
    {
        public const float DefaultFlashSeconds = .1f, DefaultPulseSeconds = .2f, DefaultPeakScale = 1.2f;
        [Min(.001f), Tooltip("Seconds for the white contact flash to fade back to the enemy color.")]
        public float flashSeconds = DefaultFlashSeconds;
        [Min(.001f), Tooltip("Seconds for one eased growth and shrink pulse.")]
        public float pulseSeconds = DefaultPulseSeconds;
        [Range(.1f, 3), Tooltip("Size at the peak of the contact pulse, relative to the captured enemy.")]
        public float peakScale = DefaultPeakScale;
        [Range(0, 180), Tooltip("Each contact picks a fresh rotation between minus and plus this many degrees.")]
        public float rotationDegrees = 150;
        [Min(0), Tooltip("How long the player and target wait before each preview lick.")]
        public float previewHoldSeconds = .65f;
        [Min(0), Tooltip("Gap between contacts in the repeating preview.")]
        public float previewGapSeconds = .35f;

        public float FlashSeconds => Mathf.Max(.001f, flashSeconds);
        public float PulseSeconds => Mathf.Max(.001f, pulseSeconds);
        public float PeakScale => Mathf.Clamp(peakScale, .1f, 3);
        public float RotationDegrees => Mathf.Clamp(rotationDegrees, 0, 180);
        public float PreviewHoldSeconds => Mathf.Max(0, previewHoldSeconds);
        public float PreviewGapSeconds => Mathf.Max(0, previewGapSeconds);
    }
}
