using UnityEngine;

namespace CandyCruisers
{
    public static class TongueSoundSettings
    {
        public const string EnabledKey = "CandyCruisers.Sound.TongueEnabled";
        public static event System.Action Changed;
        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledKey, 1) != 0;
            set
            {
                bool changed = Enabled != value;
                PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0);
                PlayerPrefs.Save();
                if (changed) Changed?.Invoke();
            }
        }
    }
}
