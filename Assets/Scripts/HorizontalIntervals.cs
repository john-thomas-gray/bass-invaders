using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    internal static class HorizontalIntervals
    {
        internal static void Subtract(List<Vector2> intervals, float left, float right)
        {
            if (right <= left) return;
            for (int i = intervals.Count - 1; i >= 0; i--)
            {
                var interval = intervals[i];
                if (right <= interval.x || left >= interval.y) continue;
                intervals.RemoveAt(i);
                if (left > interval.x) intervals.Add(new Vector2(interval.x, left));
                if (right < interval.y) intervals.Add(new Vector2(right, interval.y));
            }
        }

    }
}
