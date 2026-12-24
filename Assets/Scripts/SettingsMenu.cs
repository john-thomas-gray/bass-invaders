using System.Linq;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class SettingsMenu
    {
        private readonly GameSession session;

        internal SettingsMenu(GameSession session) => this.session = session;

        private PlayerMovement Player => session.Player;
        private GameplayMusicPlayer Music => session.MusicPlayer;
        private Font ComboFont => session.ComboFont;
        private static bool MobileMenuActive => GameSession.MobileMenuActive;
        private static float GuiScale => GameSession.GuiScale;
        private static float GuiWidth => GameSession.GuiWidth;
        private static float GuiHeight => GameSession.GuiHeight;

        public SongSelectionMenu SongSelection { get; } = new SongSelectionMenu();
        public bool SongSelectionAvailable => !session.Warning.Active && !session.Menu.Arriving && !MetronomeOpen &&
            (session.IsPaused || session.State == GameSession.RunState.MainMenu && session.Menu.TitleIntroElapsed >= MainMenu.MenuWordIntroDuration);
        private SongSelectionMenu.Layout SongMenuLayout => new SongSelectionMenu.Layout(
            new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale, MobileMenuActive);
        public bool MetronomeOpen { get; private set; }
        public bool SoundEffectsOpen { get; private set; }
        private int soundEffectPage;
        private static readonly SoundEffect[] MenuSoundEffects = System.Enum.GetValues(typeof(SoundEffect))
            .Cast<SoundEffect>().Where(SoundEffects.IsPlayableEffect).ToArray();
        public bool MetronomeAvailable => session.IsPaused && !session.Warning.Active;

        internal void CloseAll()
        {
            MetronomeOpen = false;
            SoundEffectsOpen = false;
            SongSelection.Close();
        }

        internal bool HandleKey(KeyCode key)
        {
            if (SongSelection.IsOpen) return SongSelection.HandleKey(key, Music, SongMenuLayout);
            if (key == KeyCode.S && SongSelectionAvailable)
            {
                SongSelection.Open();
                Player?.Input.CancelPointer();
                return true;
            }
            if (key == KeyCode.F7 || key == KeyCode.F9 || key == KeyCode.F10)
            {
                if (!MetronomeAvailable) return false;
                if (key == KeyCode.F9) Music?.SetVoiceMetronome(!MetronomeSettings.VoiceEnabled);
                else if (key == KeyCode.F10) MetronomeSettings.VisualEnabled = !MetronomeSettings.VisualEnabled;
                else MetronomeSettings.RoundClockEnabled = !MetronomeSettings.RoundClockEnabled;
                return true;
            }
            if (MetronomeOpen)
            {
                if (key == KeyCode.Escape || key == KeyCode.P)
                {
                    if (SoundEffectsOpen) SoundEffectsOpen = false;
                    else MetronomeOpen = false;
                }
                else if (SoundEffectsOpen && (key == KeyCode.LeftArrow || key == KeyCode.RightArrow))
                    ChangeSoundEffectPage(key == KeyCode.LeftArrow ? -1 : 1, SongMenuLayout.Rows);
                return true;
            }
            return false;
        }

        internal bool TryActivateOptionsMenu(Vector2 point, Vector2 screen, Rect safe, bool mobile) =>
            TryActivateSongSelection(point, screen, safe, mobile) || TryActivateMetronomeMenu(point, screen, safe, mobile);

        public bool TryActivateSongSelection(Vector2 point, Vector2 screen, Rect safe, bool mobile)
        {
            if (!SongSelectionAvailable || Music == null) return false;
            float scale = GameSession.GuiScaleFor(mobile, screen.x, screen.y);
            if (SongSelection.IsOpen)
            {
                SongSelection.Activate(point, Music, new SongSelectionMenu.Layout(screen, safe, scale, mobile));
                return true;
            }
            if (!SongSelectionMenu.ButtonRect(screen, safe, scale, mobile).Contains(point)) return false;
            SongSelection.Open();
            Player?.Input.CancelPointer();
            return true;
        }

        public bool TryActivateMetronomeMenu(Vector2 point, Vector2 screen, Rect safe, bool mobile)
        {
            if (!MetronomeAvailable) return false;
            float scale = GameSession.GuiScaleFor(mobile, screen.x, screen.y);
            if (MetronomeOpen)
            {
                if (SoundEffectsOpen)
                {
                    ActivateSoundEffectsMenu(point, new SongSelectionMenu.Layout(screen, safe, scale, mobile));
                    return true;
                }
                var panel = MetronomeMenuRect(screen, safe, scale, mobile);
                if (MetronomeMenuRowRect(panel, 0).Contains(point))
                    Music?.SetVoiceMetronome(!MetronomeSettings.VoiceEnabled);
                else if (MetronomeMenuRowRect(panel, 1).Contains(point))
                    MetronomeSettings.VisualEnabled = !MetronomeSettings.VisualEnabled;
                else if (MetronomeMenuRowRect(panel, 2).Contains(point))
                    MetronomeSettings.RoundClockEnabled = !MetronomeSettings.RoundClockEnabled;
                else if (MetronomeMenuRowRect(panel, 3).Contains(point))
                    { SoundEffectsOpen = true; soundEffectPage = 0; }
                else if (MetronomeMenuRowRect(panel, 4).Contains(point)) MetronomeOpen = false;
                return true;
            }
            if (!MetronomeMenuButtonRect(screen, safe, scale, mobile).Contains(point)) return false;
            MetronomeOpen = true;
            return true;
        }

        private void ChangeSoundEffectPage(int direction, int rows)
        {
            soundEffectPage = Mathf.Clamp(soundEffectPage + direction, 0, (MenuSoundEffects.Length - 1) / rows);
        }

        private void ActivateSoundEffectsMenu(Vector2 point, SongSelectionMenu.Layout layout)
        {
            ChangeSoundEffectPage(0, layout.Rows);
            int start = soundEffectPage * layout.Rows;
            for (int row = 0; row < layout.Rows && start + row < MenuSoundEffects.Length; row++)
            {
                if (!layout.Row(row).Contains(point)) continue;
                var effect = MenuSoundEffects[start + row];
                SoundEffectSettings.SetEnabled(effect, !SoundEffectSettings.IsEnabled(effect));
                return;
            }
            if (layout.Previous.Contains(point)) ChangeSoundEffectPage(-1, layout.Rows);
            else if (layout.Next.Contains(point)) ChangeSoundEffectPage(1, layout.Rows);
            else if (layout.Back.Contains(point)) SoundEffectsOpen = false;
        }

        internal void DrawButtons(float scale)
        {
            if ((SongSelectionAvailable || session.Menu.Arriving) && !SongSelection.IsOpen)
            {
                var previous = GUI.color;
                GUI.color = new Color(1, 1, 1, session.Menu.Arriving ? 1 - session.Menu.GameplayOpacity : 1);
                SongSelectionMenu.DrawButton(SongSelectionMenu.ButtonRect(new Vector2(Screen.width, Screen.height), Screen.safeArea, scale, MobileMenuActive), ComboFont);
                GUI.color = previous;
            }
            if (MetronomeAvailable && !MetronomeOpen && !SongSelection.IsOpen)
                DrawMetronomeMenuButton();
        }

        internal bool DrawModal()
        {
            if (SongSelection.IsOpen)
            {
                SongSelection.Draw(Music, SongMenuLayout, new Vector2(GuiWidth, GuiHeight), ComboFont);
                return true;
            }
            if (MetronomeOpen && session.IsPaused)
            {
                DrawMetronomeMenu();
                return true;
            }
            return false;
        }

        public static Rect MetronomeMenuButtonRect(Vector2 screen, Rect safeArea, float scale, bool mobile)
        {
            var safe = GameSession.SafeAreaRect(screen, safeArea, scale);
            float height = mobile ? Mathf.Clamp(screen.x / scale * .12f, 44, 72) : 40;
            return new Rect(safe.x + 8, safe.y + 8, Mathf.Min(168, safe.width * .38f), height);
        }

        public static Rect MetronomeMenuRect(Vector2 screen, Rect safeArea, float scale, bool mobile)
        {
            var safe = GameSession.SafeAreaRect(screen, safeArea, scale);
            float buttonHeight = mobile ? Mathf.Clamp(screen.x / scale * .12f, 44, 72) : 44;
            var size = new Vector2(Mathf.Min(340, safe.width - 16), Mathf.Min(92 + buttonHeight * 5, safe.height - 16));
            return new Rect(safe.center - size / 2, size);
        }

        public static Rect MetronomeMenuRowRect(Rect panel, int row)
        {
            float height = (panel.height - 92) / 5;
            return new Rect(panel.x + 12, panel.y + 48 + row * (height + 8), panel.width - 24, height);
        }

        private void DrawMetronomeMenuButton()
        {
            var rect = MetronomeMenuButtonRect(new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale, MobileMenuActive);
            var style = new GUIStyle(GUI.skin.button) { font = ComboFont, fontSize = 16 };
            while (style.fontSize > 9 && style.CalcSize(new GUIContent("Settings")).x > rect.width - 8) style.fontSize--;
            GUI.Box(rect, "Settings", style);
        }

        private void DrawMetronomeMenu()
        {
            if (SoundEffectsOpen) { DrawSoundEffectsMenu(); return; }
            var previous = GUI.color;
            GUI.color = new Color(0, 0, 0, .94f);
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            var panel = MetronomeMenuRect(new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale, MobileMenuActive);
            GUI.color = Color.white;
            GUI.Box(panel, "");
            var heading = new GUIStyle(GUI.skin.label) { font = ComboFont, fontSize = 20, alignment = TextAnchor.MiddleCenter };
            var title = new Rect(panel.x + 12, panel.y + 10, panel.width - 24, 30);
            GameplayHud.FitGameplayText(heading, "SETTINGS", title);
            GUI.Label(title, "SETTINGS", heading);
            string[] labels = { "Voice metronome: " + (MetronomeSettings.VoiceEnabled ? "ON" : "OFF"),
                "Visual metronome: " + (MetronomeSettings.VisualEnabled ? "ON" : "OFF"),
                "Round clock: " + (MetronomeSettings.RoundClockEnabled ? "ON" : "OFF"),
                "SFX", "Back" };
            for (int row = 0; row < labels.Length; row++)
            {
                DrawSettingControl(MetronomeMenuRowRect(panel, row), labels[row]);
            }
            GUI.color = previous;
        }

        private void DrawSoundEffectsMenu()
        {
            var previous = GUI.color;
            GUI.color = new Color(0, 0, 0, .94f);
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            GUI.color = Color.white;
            var layout = SongMenuLayout;
            ChangeSoundEffectPage(0, layout.Rows);
            GUI.Box(layout.Panel, "");
            var heading = new GUIStyle(GUI.skin.label) { font = ComboFont, fontSize = 20, alignment = TextAnchor.MiddleCenter };
            GUI.Label(new Rect(layout.Panel.x, layout.Panel.y + 10, layout.Panel.width, 30), "SFX", heading);
            int start = soundEffectPage * layout.Rows;
            for (int row = 0; row < layout.Rows && start + row < MenuSoundEffects.Length; row++)
            {
                var effect = MenuSoundEffects[start + row];
                string name = System.Text.RegularExpressions.Regex.Replace(effect.ToString(), "([a-z])([A-Z])", "$1 $2");
                DrawSettingControl(layout.Row(row), name + ": " + (SoundEffectSettings.IsEnabled(effect) ? "ON" : "OFF"));
            }
            int pages = (MenuSoundEffects.Length + layout.Rows - 1) / layout.Rows;
            DrawSettingControl(layout.Previous, "< Previous");
            DrawSettingControl(layout.Next, "Next > " + (soundEffectPage + 1) + "/" + pages);
            DrawSettingControl(layout.Back, "Back");
            GUI.color = previous;
        }

        private static void DrawSettingControl(Rect rect, string label)
        {
            var style = new GUIStyle(GUI.skin.button) { fontSize = 18 };
            while (style.fontSize > 10 && style.CalcSize(new GUIContent(label)).x > rect.width - 12) style.fontSize--;
            GUI.Box(rect, label, style);
        }

    }
}
