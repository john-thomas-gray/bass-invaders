using UnityEngine;

namespace CandyCruisers
{
    [DisallowMultipleComponent]
    public sealed class TongueSoundEffects : MonoBehaviour
    {
        [SerializeField, Min(1)] private float baseFrequency = 210;
        [SerializeField, Min(.1f)] private float octaveLength = 5.5f;
        [SerializeField, Min(.01f)] private float fadeLength = .7f;
        private TongueShot tongue;
        private SoundEffects sounds;
        private AudioSource voice;

        public void Configure(TongueShot shot, SoundEffects effects)
        {
            if (tongue == shot && sounds == effects && voice != null) return;
            Unsubscribe();
            ReleaseVoice();
            tongue = shot;
            sounds = effects;
            if (tongue == null || sounds == null) return;
            voice = sounds.CreateVoice(transform);
            if (isActiveAndEnabled) Subscribe();
        }

        private void OnEnable() => Subscribe();
        private void OnDisable() { Unsubscribe(); Stop(); }
        private void OnDestroy() { Unsubscribe(); ReleaseVoice(); }
        private void Subscribe()
        {
            if (tongue == null) return;
            Unsubscribe();
            TongueSoundSettings.Changed += ApplySettings;
            tongue.ExtensionStarted += Extend;
            tongue.MotionUpdated += FollowMotion;
            tongue.Finished += Stop;
        }
        private void Unsubscribe()
        {
            TongueSoundSettings.Changed -= ApplySettings;
            if (tongue == null) return;
            tongue.ExtensionStarted -= Extend;
            tongue.MotionUpdated -= FollowMotion;
            tongue.Finished -= Stop;
        }
        private void Extend()
        {
            if (sounds == null || !TongueSoundSettings.Enabled) return;
            sounds.SetGain(voice, 0);
            sounds.Play(SoundEffect.TongueWhistle, voice, MusicalPitch(0), true);
            FollowMotion();
        }
        private void FollowMotion()
        {
            if (sounds == null || voice == null || voice.clip == null || !tongue.Active || sounds.Paused) return;
            // Follow physical length through scale notes, including slow deflections and early returns.
            voice.pitch = MusicalPitch(tongue.Length);
            sounds.SetGain(voice, .75f * Mathf.SmoothStep(0, 1, tongue.Length / fadeLength));
        }
        private void ApplySettings()
        {
            if (!TongueSoundSettings.Enabled) Stop();
            else if (tongue != null && tongue.Active) Extend();
        }
        private float MusicalPitch(float length)
        {
            float register = sounds.CurrentTonic > 6 ? 2 : 1;
            float frequency = ArcadeSoundClips.KeyFrequency(baseFrequency * register * Mathf.Pow(2, length / octaveLength), sounds.CurrentTonic);
            // Playback speed transposes the song as well as its tempo. Follow that tuning.
            float songPitch = sounds.GetComponent<GameplayMusicPlayer>()?.Source.pitch ?? 1;
            float pitch = frequency * songPitch / ArcadeSoundClips.TongueFrequency;
            while (pitch < .5f) pitch *= 2;
            while (pitch > 3) pitch /= 2;
            return pitch;
        }
        private void Stop()
        {
            if (sounds != null) sounds.Stop(voice);
        }
        private void ReleaseVoice()
        {
            if (sounds != null) sounds.ReleaseVoice(voice);
            voice = null;
        }
    }
}
