using System;
using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public enum SoundEffect { TongueWhistle = 0, RedFire, GreenStep, GreenDash, ShieldPower,
        YellowTransform, YellowHide, YellowReveal, PurpleWarp, EnemyDefeat, WaveSpawn, LevelUp, OneUp, ColorClear, Jackpot, BarPowerDown, BarPowerUp, GameOver, PlayerShatter, MissileFlight }

    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class SoundEffects : MonoBehaviour
    {
        [Serializable]
        private sealed class Cue
        {
            public SoundEffect effect;
            public AudioClip clip;
            [Range(0, 1)] public float volume = 1;
        }

        private sealed class Voice
        {
            public AudioSource source;
            public float volume = 1;
            public float gain = 1;
            public SoundEffect effect;
        }

        [SerializeField, Range(0, 1)] private float volume = .65f;
        [SerializeField] private bool muted;
        [SerializeField] private Cue[] cues = {
            new Cue { effect = SoundEffect.TongueWhistle, volume = .65f }
        };
        private readonly List<Voice> voices = new List<Voice>();
        private readonly Dictionary<(SoundEffect, int, int), AudioClip> generatedClips = new Dictionary<(SoundEffect, int, int), AudioClip>();
        private readonly List<AudioClip> ownedClips = new List<AudioClip>();
        private static readonly Dictionary<(SoundEffect, int, int), AudioClip> preparedClips = new Dictionary<(SoundEffect, int, int), AudioClip>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPreparedClips()
        {
            ReleasePreparedClips();
            Application.quitting -= ReleasePreparedClips;
            Application.quitting += ReleasePreparedClips;
        }

        private static void ReleasePreparedClips()
        {
            foreach (var clip in preparedClips.Values) if (clip != null) Dispose(clip);
            preparedClips.Clear();
        }
        public int GeneratedClipCount => generatedClips.Count;
        public long GeneratedSampleBytes
        {
            get
            {
                long bytes = 0;
                foreach (var clip in generatedClips.Values) bytes += (long)clip.samples * clip.channels * sizeof(float);
                return bytes;
            }
        }
        private bool gameplayPrepared;
        public int CurrentTonic => GetComponent<GameplayMusicPlayer>()?.CurrentRelativeMajorTonic ?? 0;
        private readonly List<AudioSource> oneShots = new List<AudioSource>();
        private int nextVoice;
        public event Action<SoundEffect, float> CuePlayed;
        private static readonly int[] MajorArpeggio = { 0, 4, 7, 12, 16, 19 };
        public static bool IsPlayableEffect(SoundEffect effect) => effect != SoundEffect.RedFire &&
            effect != SoundEffect.GreenStep && effect != SoundEffect.GreenDash &&
            effect != SoundEffect.WaveSpawn;
        // Repeat two octaves rather than clamp later notes to a non-chord pitch.
        public static float DefeatPitch(int multiplier) => Mathf.Pow(2, MajorArpeggio[(Mathf.Max(1, multiplier) - 1) % MajorArpeggio.Length] / 12f);

        public bool PlayCue(SoundEffect effect, float pitch = 1)
        {
            if (!isActiveAndEnabled || Paused || !IsPlayableEffect(effect) || !SoundEffectSettings.IsEnabled(effect)) return false;
            AudioSource source = NextOneShotVoice();
            if (!Play(effect, source, pitch)) return false;
            CuePlayed?.Invoke(effect, Mathf.Clamp(pitch, .5f, 3));
            return true;
        }

        public bool PlayCueForDuration(SoundEffect effect, float seconds, float pitch = 1)
        {
            if (!isActiveAndEnabled || Paused || !IsPlayableEffect(effect) || !SoundEffectSettings.IsEnabled(effect)) return false;
            AudioSource source = NextOneShotVoice();
            if (!Play(effect, source, pitch)) return false;
            if (source.clip != null && seconds > .0001f)
                source.pitch = Mathf.Clamp(source.clip.length / seconds, .01f, 3f);
            CuePlayed?.Invoke(effect, Mathf.Clamp(pitch, .5f, 3));
            return true;
        }

        private AudioSource NextOneShotVoice()
        {
            AudioSource source = oneShots.Find(voice => voice != null && !voice.isPlaying);
            if (source == null && oneShots.Count < 24)
            { source = CreateVoice(transform); oneShots.Add(source); }
            return source ?? oneShots[nextVoice++ % oneShots.Count];
        }

        private void OnEnable()
        {
            SoundEffectSettings.Changed += ApplyEffectSetting;
            var configured = new List<Cue>(cues ?? Array.Empty<Cue>());
            configured.RemoveAll(cue => cue == null || !IsPlayableEffect(cue.effect));
            foreach (SoundEffect effect in Enum.GetValues(typeof(SoundEffect)))
                if (IsPlayableEffect(effect) && !configured.Exists(cue => cue != null && cue.effect == effect))
                    configured.Add(new Cue { effect = effect, volume = effect == SoundEffect.MissileFlight ? .55f : .7f });
            cues = configured.ToArray();
        }
        public bool Paused { get; private set; }
        public float Volume
        {
            get => volume;
            set { volume = Mathf.Clamp01(value); RefreshVolumes(); }
        }
        public bool Muted
        {
            get => muted;
            set { muted = value; RefreshVolumes(); }
        }

        private void Awake()
        {
            if (!Application.isPlaying || FindFirstObjectByType<AudioListener>() != null) return;
            var camera = Camera.main;
            if (camera != null) camera.gameObject.AddComponent<AudioListener>();
        }

        public AudioSource CreateVoice(Transform owner)
        {
            voices.RemoveAll(voice => voice.source == null);
            var source = new GameObject("Sound effects voice").AddComponent<AudioSource>();
            source.transform.SetParent(owner, false);
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
            voices.Add(new Voice { source = source });
            RefreshVolumes();
            return source;
        }

        public AudioClip GetClip(SoundEffect effect) => GetClip(effect, 1);
        private AudioClip GetClip(SoundEffect effect, float pitch)
        {
            if (!IsPlayableEffect(effect)) return null;
            var cue = FindCue(effect);
            if (cue != null && cue.clip != null) return cue.clip;
            bool tonal = effect != SoundEffect.TongueWhistle && effect != SoundEffect.PlayerShatter;
            int shift = tonal ? Mathf.RoundToInt(12 * Mathf.Log(Mathf.Clamp(pitch, .5f, 3), 2)) : 0;
            return GetGeneratedClip(effect, tonal ? CurrentTonic : 0, shift);
        }

        private AudioClip GetGeneratedClip(SoundEffect effect, int tonic, int shift, bool prepare = false)
        {
            var key = (effect, tonic, shift);
            if (!generatedClips.TryGetValue(key, out var clip))
            {
                bool shared = prepare && Application.isPlaying;
                if (!shared || !preparedClips.TryGetValue(key, out clip) || clip == null)
                {
                    clip = ArcadeSoundClips.Create(effect, key.Item2, shift);
                    if (clip != null)
                    {
                        if (shared) preparedClips[key] = clip;
                        else ownedClips.Add(clip);
                    }
                }
                if (clip != null) generatedClips.Add(key, clip);
            }
            return clip;
        }

        // Prepare the finite set used by built-in gameplay before the first interactive
        // frame, including future song keys. Arbitrary custom pitches retain lazy fallback.
        public void PrepareGameplay()
        {
            if (gameplayPrepared) return;
            gameplayPrepared = true;
            foreach (SoundEffect effect in Enum.GetValues(typeof(SoundEffect)))
            {
                if (!IsPlayableEffect(effect) || FindCue(effect)?.clip != null) continue;
                bool tonal = effect != SoundEffect.TongueWhistle && effect != SoundEffect.PlayerShatter;
                for (int tonic = 0; tonic < (tonal ? 12 : 1); tonic++)
                {
                    GetGeneratedClip(effect, tonic, 0, true);
                    if (effect == SoundEffect.EnemyDefeat)
                        foreach (int shift in MajorArpeggio) GetGeneratedClip(effect, tonic, shift, true);
                    if (effect == SoundEffect.ColorClear || effect == SoundEffect.BarPowerUp)
                        for (int bar = 1; bar <= 6; bar++)
                        {
                            int shift = Mathf.RoundToInt(12 * Mathf.Log(ColorClearBarAnimation.TonePitch(bar), 2));
                            GetGeneratedClip(effect, tonic, shift, true);
                        }
                }
            }
            while (oneShots.Count < 24) oneShots.Add(CreateVoice(transform));
        }

        public bool Play(SoundEffect effect, AudioSource source, float pitch = 1, bool loop = false)
        {
            if (!isActiveAndEnabled || source == null || !SoundEffectSettings.IsEnabled(effect)) return false;
            var voice = voices.Find(item => item.source == source);
            var clip = GetClip(effect, pitch);
            if (voice == null || clip == null) return false;
            voice.effect = effect;
            voice.volume = FindCue(effect)?.volume ?? 1;
            source.Stop();
            source.clip = clip;
            source.loop = loop;
            bool generatedTonal = effect != SoundEffect.TongueWhistle && effect != SoundEffect.PlayerShatter && FindCue(effect)?.clip == null;
            // Bake the musical shift into generated samples so pitch changes do not shorten cues or move scale notes out of key.
            source.pitch = generatedTonal ? 1 : Mathf.Clamp(pitch, .5f, 3);
            source.volume = volume * voice.volume * voice.gain;
            source.mute = muted;
            if (Application.isPlaying)
            {
                source.Play();
                if (Paused) source.Pause();
            }
            return true;
        }

        public void Stop(AudioSource source)
        {
            if (source == null) return;
            source.Stop();
            source.clip = null;
        }

        public void SetGain(AudioSource source, float gain)
        {
            var voice = voices.Find(item => item.source == source);
            if (voice == null || source == null) return;
            voice.gain = Mathf.Clamp01(gain);
            source.volume = volume * voice.volume * voice.gain;
        }

        public void ReleaseVoice(AudioSource source)
        {
            voices.RemoveAll(voice => voice.source == null || voice.source == source);
            if (source == null) return;
            Stop(source);
            Dispose(source.gameObject);
        }

        public void SetPaused(bool paused)
        {
            if (Paused == paused) return;
            Paused = paused;
            foreach (var voice in voices)
            {
                if (voice.source == null) continue;
                if (paused) voice.source.Pause();
                else voice.source.UnPause();
            }
        }

        private Cue FindCue(SoundEffect effect)
            => Array.Find(cues, cue => cue != null && cue.effect == effect);

        private void RefreshVolumes()
        {
            foreach (var voice in voices)
            {
                if (voice.source == null) continue;
                voice.source.volume = volume * voice.volume * voice.gain;
                voice.source.mute = muted;
            }
        }

        private void OnValidate() => RefreshVolumes();
        private void ApplyEffectSetting(SoundEffect effect)
        {
            if (SoundEffectSettings.IsEnabled(effect)) return;
            foreach (var voice in voices)
                if (voice.effect == effect) Stop(voice.source);
        }

        private void OnDisable()
        {
            SoundEffectSettings.Changed -= ApplyEffectSetting;
            foreach (var voice in voices) Stop(voice.source);
            Paused = false;
        }
        private void OnDestroy()
        {
            foreach (var voice in voices)
                if (voice.source != null) Dispose(voice.source.gameObject);
            voices.Clear();
            foreach (var clip in ownedClips) Dispose(clip);
            ownedClips.Clear();
            generatedClips.Clear();
        }
        private static void Dispose(UnityEngine.Object value)
        {
            if (Application.isPlaying) Destroy(value);
            else DestroyImmediate(value);
        }
    }
}
