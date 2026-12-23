using System;
using UnityEngine;

namespace CandyCruisers
{
    public static class SoundEffectSettings
    {
        public static event Action<SoundEffect> Changed;
        public static string Key(SoundEffect effect) => "CandyCruisers.SoundEffects." + effect;
        public static bool IsEnabled(SoundEffect effect) => PlayerPrefs.GetInt(Key(effect), 0) != 0;
        public static void SetEnabled(SoundEffect effect, bool enabled)
        {
            if (IsEnabled(effect) == enabled) return;
            PlayerPrefs.SetInt(Key(effect), enabled ? 1 : 0);
            PlayerPrefs.Save();
            Changed?.Invoke(effect);
        }
    }

    public static class TongueSoundSettings
    {
        public const string EnabledKey = "CandyCruisers.SoundEffects.TongueWhistle";
        public static event Action Changed;
        static TongueSoundSettings()
        {
            SoundEffectSettings.Changed += effect =>
            {
                if (effect == SoundEffect.TongueWhistle) Changed?.Invoke();
            };
        }
        public static bool Enabled
        {
            get => SoundEffectSettings.IsEnabled(SoundEffect.TongueWhistle);
            set => SoundEffectSettings.SetEnabled(SoundEffect.TongueWhistle, value);
        }
    }
}
