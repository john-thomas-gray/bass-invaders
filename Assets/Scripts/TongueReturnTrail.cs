using UnityEngine;

namespace CandyCruisers
{
    // A bounded movement history, sampled by the tongue's simulation clock.
    internal sealed class TongueReturnTrail
    {
        private const int Capacity = 512;
        private readonly float[] times = new float[Capacity], positions = new float[Capacity];
        private int newest, count;
        private float worldX, unwrappedX;
        internal float Seconds { get; private set; }

        internal void Reset(float x)
        {
            Seconds = unwrappedX = 0;
            worldX = x;
            newest = 0; count = 1;
            times[0] = positions[0] = 0;
        }

        internal void Advance(float seconds, float x)
        {
            Seconds += Mathf.Max(0, seconds);
            Record(x);
        }

        internal void Record(float x)
        {
            if (count == 0) { Reset(x); return; }
            // Screen wrapping moves the whole tongue to the other edge, preserving its bend.
            unwrappedX += PlayerMovement.Wrap(x - worldX);
            worldX = x;
            if (times[newest] != Seconds)
            {
                newest = (newest + 1) % Capacity;
                count = Mathf.Min(count + 1, Capacity);
            }
            times[newest] = Seconds;
            positions[newest] = unwrappedX;
        }

        internal float Offset(float delay)
        {
            float target = Seconds - Mathf.Max(0, delay);
            int right = newest;
            for (int i = 1; i < count; i++)
            {
                int left = (right + Capacity - 1) % Capacity;
                if (times[left] <= target)
                    return Mathf.Lerp(positions[left], positions[right],
                        Mathf.InverseLerp(times[left], times[right], target)) - unwrappedX;
                right = left;
            }
            return positions[right] - unwrappedX;
        }
    }
}
