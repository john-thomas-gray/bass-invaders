using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerLifeGainAnimation
    {
        public int Slot { get; private set; } = -1;
        public int Count { get; private set; }
        public float EntranceDelay { get; private set; }
        public float Age { get; private set; }
        public float FlightDuration { get; private set; }
        public float EntranceDuration { get; private set; }
        public Bounds TakeoffBounds { get; private set; }
        public Color TakeoffColor { get; private set; }
        public float Duration => FlightDuration + EntranceDelay + EntranceDuration;
        public bool Active => Age < Duration;
        public bool Outgoing => Active && Count > 0 && Age < FlightDuration;
        public bool Entering => Active && Age >= FlightDuration + EntranceDelay;
        public bool PendingSlot(int slot) => Outgoing && slot >= Slot && slot < Slot + Count;
        public float TravelProgress => Mathf.Clamp01(Age / Mathf.Max(.0001f, FlightDuration));
        public float EntranceProgress => Mathf.Clamp01((Age - FlightDuration - EntranceDelay) / Mathf.Max(.0001f, EntranceDuration));

        public void Begin(int slot, Bounds takeoff, Color color, float flightDuration, float entranceDuration, int count = 1)
        {
            Reset();
            if (slot < 0 || count <= 0 || slot + count > PlayerMovement.MaxExtraLives) return;
            Slot = slot;
            Count = count;
            TakeoffBounds = takeoff;
            TakeoffColor = color;
            FlightDuration = Mathf.Max(.0001f, flightDuration);
            EntranceDuration = Mathf.Max(.0001f, entranceDuration);
        }

        public void BeginReplacement(float entranceDuration, float delay)
        {
            Reset();
            EntranceDelay = Mathf.Max(0, delay);
            EntranceDuration = Mathf.Max(.0001f, entranceDuration);
        }

        public void Reset() { Slot = -1; Count = 0; Age = FlightDuration = EntranceDuration = EntranceDelay = 0; }
        public void Tick(float seconds)
        {
            if (Active) Age = Mathf.Min(Duration, Age + Mathf.Max(0, seconds));
        }

        public Rect FlightRect(Rect takeoff, Rect tally, Rect field, float growth = 1)
        {
            float t = TravelProgress;
            if (t <= 0) return takeoff;
            if (t >= 1) return PlayerLifeIcons.ConstrainLossRect(tally, field, growth: growth);
            // The final bounce arcs past the tally before settling into its slot.
            float apex = Mathf.Max(field.yMin + tally.height * growth / 2, tally.center.y - tally.height * 1.25f);
            float up = Mathf.Sqrt(Mathf.Max(.0001f, takeoff.center.y - apex));
            float down = Mathf.Sqrt(Mathf.Max(.0001f, tally.center.y - apex));
            float vertical = (up + down) * t - up;
            var center = new Vector2(Mathf.Lerp(takeoff.center.x, tally.center.x, t), apex + vertical * vertical);
            var size = Vector2.Lerp(takeoff.size, tally.size, Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / .7f)));
            return PlayerLifeIcons.ConstrainLossRect(new Rect(center - size / 2, size), field, growth: growth);
        }

        public MenuIntroAnimation.Pose ReplacementPose(Rect landing, float rightEdge) =>
            EntranceProgress >= 1 ? new MenuIntroAnimation.Pose(landing) :
            MenuIntroAnimation.CharacterPose(landing, rightEdge,
                MenuIntroAnimation.CharacterStart + EntranceProgress * MenuIntroAnimation.CharacterSeconds,
                MenuIntroAnimation.Entrance.FlipRight);
    }
}
