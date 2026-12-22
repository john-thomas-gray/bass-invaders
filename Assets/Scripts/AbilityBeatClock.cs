using UnityEngine;

namespace CandyCruisers
{
    // Deadlines remain whole beats, including across track changes and seeks.
    public sealed class AbilityBeatClock
    {
        public const float DefaultBeatSeconds = 60f / GameplayMusicPlayer.DefaultBeatsPerMinute;
        public float Position { get; private set; }
        private float lastSongBeat;
        private float offset;
        private int? songId;
        public void Advance(float seconds, float? songBeat = null, int trackId = 0, bool held = false)
        {
            if (songBeat.HasValue)
            {
                float beat = songBeat.Value;
                if (held) offset = Position - beat;
                else
                {
                    if (songId != trackId || beat < lastSongBeat - .001f)
                        offset = Mathf.Floor(Position) - Mathf.Floor(beat);
                    Position = beat + offset;
                }
                lastSongBeat = beat;
                songId = trackId;
            }
            else
            {
                songId = null;
                if (!held) Position += Mathf.Max(0, seconds) / DefaultBeatSeconds;
            }
        }
        public float AfterBeats(int beats) => Mathf.Floor(Position + .00001f) + Mathf.Max(1, beats);
        // Enemy clocks can start on different beats. Transfer deadlines in song coordinates.
        internal float ToSharedBeat(float deadline) => songId.HasValue ? deadline - offset : deadline;
        internal float InheritedTutorialDeadline(float sharedBeat, int warningBeats)
        {
            float localBeat = songId.HasValue ? sharedBeat + offset : sharedBeat;
            // A late handoff still needs a full warning starting on a beat.
            return Mathf.Max(localBeat, Mathf.CeilToInt(Position - .00001f)) + warningBeats;
        }
        public float TutorialDeadline(GameplayMusicPlayer music = null)
        {
            // Pick a whole beat inside the time window, including fractional spawn phase.
            float FutureBeat(float seconds) => music != null && songId.HasValue
                ? music.BeatPositionAtTime(music.PlaybackSeconds + seconds) + offset
                : Position + seconds / DefaultBeatSeconds;
            int first = Mathf.CeilToInt(FutureBeat(1) - .00001f);
            int last = Mathf.FloorToInt(FutureBeat(3) + .00001f);
            return first <= last ? Random.Range(first, last + 1) : FutureBeat(2);
        }
        public bool Reached(float deadline) => Position + .00001f >= deadline;
        public float SecondsUntil(float deadline, GameplayMusicPlayer music = null, bool held = false) => music != null && songId.HasValue
            ? music.SecondsAtBeat(held ? music.BeatPosition + deadline - Position : deadline - offset) - music.PlaybackSeconds
            : (deadline - Position) * DefaultBeatSeconds;
    }
}
