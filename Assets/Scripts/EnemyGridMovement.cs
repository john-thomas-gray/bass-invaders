using UnityEngine;

namespace CandyCruisers
{
    [DefaultExecutionOrder(10), RequireComponent(typeof(EnemyGrid))]
    public sealed class EnemyGridMovement : MonoBehaviour
    {
        [SerializeField, Min(0f)] private float speed = 0.3f;
        [UnityEngine.Serialization.FormerlySerializedAs("useGreenDashes")]
        [SerializeField] private bool useLegacyMovement;
        [SerializeField, Min(.001f)] private float stepDistance = .15f;
        private double bankedDistance;
        private readonly System.Collections.Generic.List<int> greenOrder = new();
        private readonly System.Collections.Generic.HashSet<int> liveGreens = new();
        private readonly System.Collections.Generic.HashSet<int> pulsedGreens = new();
        public event System.Action<int> GreenPulsed;
        public bool UseLegacyMovement { get => useLegacyMovement; set => useLegacyMovement = value; }
        private Vector3 origin;
        private bool initialized;
        private EnemyGrid grid;
        private int resetVersion;
        private double beatPosition;
        private bool beatClockInitialized;
        private bool beatClockUsesMusic;
        private AudioClip beatClockClip;
        private bool beatClockPreview;
        private int lastMovementBeat = int.MinValue;
        public int Direction { get; private set; } = 1;
        public float CurrentSpeed => speed * CombatBalance.FleetSpeedMultiplier(GetComponent<GameSession>()?.Progress.Level ?? 1)
            // Keep the original beat cadence; each Green contributes 80% of its former distance.
            * (useLegacyMovement ? 1 : .08f * GetComponent<EnemyGrid>().MovementGreenCount);
        public event System.Action SweepEnded;

        private void Awake() => Initialize();
        private void Initialize()
        {
            if (initialized) return;
            grid = GetComponent<EnemyGrid>();
            origin = transform.localPosition;
            initialized = true;
        }

        public void ResetSweep()
        {
            Initialize();
            grid.FinishFormationMotion();
            Direction = 1;
            bankedDistance = 0;
            beatPosition = 0;
            beatClockInitialized = false;
            beatClockUsesMusic = false;
            beatClockClip = null;
            beatClockPreview = false;
            lastMovementBeat = int.MinValue;
            greenOrder.Clear();
            pulsedGreens.Clear();
            transform.localPosition = origin;
            resetVersion++;
        }

        public void RandomizeDirection()
        {
            Initialize();
            Direction = Random.Range(0, 2) == 0 ? -1 : 1;
        }

        private void Update() => Tick(Time.deltaTime);

        public void Tick(double seconds)
        {
            Initialize();
            if (!enabled || seconds <= 0 || double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
            if (grid.FormationMoving)
            {
                grid.TickFormationMotion((float)seconds);
                if (!useLegacyMovement)
                    lastMovementBeat = (int)System.Math.Floor(AdvanceBeatClock(seconds, CurrentBeatDuration, out _));
                GetComponent<GameSession>()?.CheckPlayerContact();
                return;
            }
            if (speed <= 0) return;
            if (!useLegacyMovement) { TickGreenBeatMovement(seconds); return; }
            TickLegacyMovement(seconds);
        }

        private void TickLegacyMovement(double seconds)
        {
            int version = resetVersion;
            // Integrate the existing speed, spending distance only on discrete steps.
            while (seconds > 0 && enabled && version == resetVersion)
            {
                float currentSpeed = CurrentSpeed;
                if (currentSpeed <= 0 || !grid.OccupiedHorizontalBounds(out float left, out float right) ||
                    right - left >= 2f * PlayerMovement.HalfWidth)
                { if (grid.Fleet.Count == 0) { bankedDistance = 0; greenOrder.Clear(); pulsedGreens.Clear(); } return; }
                double distance = System.Math.Max(0, Direction > 0 ? PlayerMovement.HalfWidth - right : left + PlayerMovement.HalfWidth);
                double step = System.Math.Min(System.Math.Max(.001, stepDistance), distance);
                double untilStep = System.Math.Max(0, step - bankedDistance) / currentSpeed;
                if (seconds + .000001 < untilStep)
                {
                    bankedDistance += seconds * currentSpeed;
                    return;
                }
                bankedDistance = System.Math.Max(0, bankedDistance - step);
                seconds = System.Math.Max(0, seconds - untilStep);
                if (step > 0) PulseNextGreen();
                AdvanceDistance(step);
                if (grid.FormationMoving) return;
            }
        }

        private void TickGreenBeatMovement(double seconds)
        {
            float beatDuration = CurrentBeatDuration;
            double current = AdvanceBeatClock(seconds, beatDuration, out double previous);
            if (current < previous)
            {
                beatPosition = current;
                lastMovementBeat = (int)System.Math.Floor(current);
                return;
            }
            if (lastMovementBeat == int.MinValue) lastMovementBeat = (int)System.Math.Floor(previous);
            int version = resetVersion;
            int currentBeat = (int)System.Math.Floor(current + .000001);
            while (lastMovementBeat < currentBeat && enabled && version == resetVersion)
            {
                lastMovementBeat++;
                var music = GetComponent<GameplayMusicPlayer>();
                float currentSpeed = CurrentSpeed;
                if (currentSpeed <= 0 || !grid.OccupiedHorizontalBounds(out float left, out float right) ||
                    right - left >= 2f * PlayerMovement.HalfWidth)
                {
                    if (grid.MovementGreenCount == 0 || grid.Fleet.Count == 0)
                    {
                        greenOrder.Clear();
                        pulsedGreens.Clear();
                    }
                    continue;
                }
                PulseNextGreen();
                // Spend one completed beat of travel on every beat.
                float elapsedBeat = beatClockUsesMusic && music != null ? music.CompletedBeatDuration(lastMovementBeat) : beatDuration;
                AdvanceDistance(currentSpeed * elapsedBeat);
                if (grid.FormationMoving) return;
            }
        }

        private float CurrentBeatDuration
        {
            get
            {
                var music = GetComponent<GameplayMusicPlayer>();
                return music != null ? music.BeatDuration : FullSetCelebration.StepDuration;
            }
        }

        private double AdvanceBeatClock(double seconds, float beatDuration, out double previous)
        {
            var music = GetComponent<GameplayMusicPlayer>();
            if (Application.isPlaying && music != null && music.BeatClockRunning)
            {
                double current = music.BeatPosition;
                bool sameClock = beatClockInitialized && beatClockUsesMusic &&
                    beatClockClip == music.Source.clip && beatClockPreview == music.PreviewTime.HasValue;
                previous = sameClock ? beatPosition : current;
                // A new song or a return from fallback has a different beat origin.
                // Rebase the consumed-beat cursor too: never wait for an old song's count
                // or replay every beat before the new source's current position.
                if (!sameClock) lastMovementBeat = (int)System.Math.Floor(current);
                beatClockClip = music.Source.clip;
                beatClockPreview = music.PreviewTime.HasValue;
                beatPosition = current;
                beatClockInitialized = true;
                beatClockUsesMusic = true;
                return current;
            }
            if (!beatClockInitialized || beatClockUsesMusic)
            {
                beatPosition = 0;
                lastMovementBeat = 0;
                beatClockClip = null;
                beatClockPreview = false;
                beatClockInitialized = true;
                beatClockUsesMusic = false;
            }
            previous = beatPosition;
            beatPosition += seconds / Mathf.Max(.0001f, beatDuration);
            return beatPosition;
        }

        private void PulseNextGreen()
        {
            liveGreens.Clear();
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var enemy = grid.Model.At(column, row);
                if (enemy == null || (grid.View(enemy.Id)?.GetComponent<EnemyAbilities>()?.AbilityColor ?? enemy.Color) != EnemyColor.Green) continue;
                liveGreens.Add(enemy.Id);
                if (!pulsedGreens.Contains(enemy.Id) && !greenOrder.Contains(enemy.Id)) greenOrder.Add(enemy.Id);
            }
            greenOrder.RemoveAll(id => !liveGreens.Contains(id));
            pulsedGreens.RemoveWhere(id => !liveGreens.Contains(id));
            if (greenOrder.Count == 0 && liveGreens.Count > 0)
            {
                pulsedGreens.Clear();
                for (int row = 0; row < GridModel.Rows; row++)
                for (int column = 0; column < GridModel.Columns; column++)
                {
                    var enemy = grid.Model.At(column, row);
                    if (enemy != null && (grid.View(enemy.Id)?.GetComponent<EnemyAbilities>()?.AbilityColor ?? enemy.Color) == EnemyColor.Green) greenOrder.Add(enemy.Id);
                }
            }
            if (greenOrder.Count == 0) return;
            int next = greenOrder[0];
            greenOrder.RemoveAt(0);
            pulsedGreens.Add(next);
            float untilNextBeat = CurrentBeatDuration * (float)(System.Math.Floor(beatPosition) + 1 - beatPosition);
            grid.View(next)?.GetComponent<EnemyPresentation>()?.MovementPulse(Direction, untilNextBeat);
            GreenPulsed?.Invoke(next);
        }

        public void AdvanceDistance(double remaining)
        {
            Initialize();
            if (!enabled || grid.FormationMoving || remaining < 0 || double.IsNaN(remaining) || double.IsInfinity(remaining)) return;
            if (!useLegacyMovement && grid.MovementGreenCount == 0) return;
            int version = resetVersion;
            while (remaining >= 0 && enabled && version == resetVersion)
            {
                if (!grid.OccupiedHorizontalBounds(out float left, out float right)) return;
                if (right - left >= 2f * PlayerMovement.HalfWidth) return;
                double gap = Direction > 0 ? PlayerMovement.HalfWidth - right : left + PlayerMovement.HalfWidth;
                double distance = System.Math.Max(0, gap);
                if (remaining + 0.000001 < distance)
                {
                    Translate((float)(Direction * remaining));
                    return;
                }
                // Stop exactly at contact before notifying the descent/spawn listener.
                if (!Translate((float)(Direction * distance))) return;
                remaining = System.Math.Max(0, remaining - distance);
                Direction = -Direction;
                SweepEnded?.Invoke();
                if (remaining <= 0 || grid.FormationMoving) return;
                // A callback may spawn, reindex, end the run, or reset the fleet.
                // Re-read occupancy before spending the frame's remaining movement.
                if (!useLegacyMovement && grid.MovementGreenCount == 0) return;
            }
        }

        private bool Translate(float distance)
        {
            var session = GetComponent<GameSession>();
            float fraction = session != null ? session.ContactFraction(distance) : 1;
            transform.position += Vector3.right * (distance * fraction);
            if (session != null) session.FinishContactMove(fraction);
            return enabled;
        }
    }
}
