using System.Linq;
using UnityEngine;

namespace CandyCruisers
{
    // Only transform the painted controls. Mouse, touch and keyboard events use the original layout.
    internal static class PaletteGui
    {
        private static readonly GUIContent Measurement = new GUIContent();
        private static GUIStyle halo;
        private static readonly Vector2[] GlowOffsets =
        {
            Vector2.up, Vector2.right, Vector2.down, Vector2.left,
            new Vector2(1.25f, 1.25f), new Vector2(1.25f, -1.25f),
            new Vector2(-1.25f, -1.25f), new Vector2(-1.25f, 1.25f)
        };

        // The overlay is painted after the camera. Draw its glow behind the actual artwork
        // on repaint only, without adding controls or moving any input targets.
        public static void Glow(Rect rect, PaletteCategory category, bool button = false, bool round = false)
        {
            if (Event.current.type != EventType.Repaint || rect.width <= 0 || rect.height <= 0) return;
            float strength = GamePalette.Bloom(category);
            if (strength <= 0) return;
            var previous = GUI.color;
            var background = GUI.backgroundColor;
            var tint = button ? previous * background : previous;
            tint.a *= .32f * strength * Mathf.Clamp01(tint.maxColorComponent);
            if (tint.a <= 0) return;

            const int radius = 12;
            if (halo == null)
            {
                // Nine-slice a single falloff texture so long bars have even, soft edges.
                const int size = radius * 2 + 1;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                    { name = "Palette glow", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float distance = new Vector2(x - radius, y - radius).magnitude / radius;
                    texture.SetPixel(x, y, new Color(1, 1, 1, 1 - Mathf.SmoothStep(0, 1, distance)));
                }
                texture.Apply(false, true);
                halo = new GUIStyle { border = new RectOffset(radius, radius, radius, radius) };
                halo.normal.background = texture;
            }
            rect = Rect.MinMaxRect(rect.xMin - radius, rect.yMin - radius, rect.xMax + radius, rect.yMax + radius);
            GUI.color = tint;
            GUI.backgroundColor = Color.white;
            if (round) GUI.DrawTexture(rect, halo.normal.background);
            else halo.Draw(rect, GUIContent.none, false, false, false, false);
            GUI.backgroundColor = background;
            GUI.color = previous;
        }

        public static void Shutdown()
        {
            if (halo == null) return;
            if (Application.isPlaying) Object.Destroy(halo.normal.background);
            else Object.DestroyImmediate(halo.normal.background);
            halo = null;
        }

        public static void Fill(Rect rect, PaletteCategory category)
        {
            Glow(rect, category);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }

        // Use the actual glyphs for text that has already been positioned and animated.
        public static void PaintLabel(Rect rect, string text, GUIStyle style, PaletteCategory category = PaletteCategory.Text)
        {
            float strength = Event.current.type == EventType.Repaint ? GamePalette.Bloom(category) : 0;
            if (strength > 0)
            {
                var previous = GUI.color;
                var tint = previous;
                tint.a *= strength * Mathf.Clamp01((tint * GUI.contentColor * style.normal.textColor).maxColorComponent);
                Measurement.text = text;
                float radius = Mathf.Clamp(style.fontSize * .1f, 1.5f, 4);
                for (int i = 0; i < GlowOffsets.Length; i++)
                {
                    var copy = rect;
                    copy.position += GlowOffsets[i] * radius;
                    if (i == 0 || i == 4) GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * (i == 0 ? .12f : .06f));
                    style.Draw(copy, Measurement, false, false, false, false);
                }
                GUI.color = previous;
            }
            GUI.Label(rect, text, style);
        }

        public static Matrix4x4 Transform(Vector2 pivot, Vector2 scale, Vector2 offset = default)
        {
            if (scale == Vector2.one && offset == Vector2.zero) return Matrix4x4.identity;
            return Matrix4x4.TRS(pivot - Vector2.Scale(pivot, scale) + offset, Quaternion.identity,
                new Vector3(scale.x, scale.y, 1));
        }

        public static Rect Shift(Rect rect, PaletteCategory category)
        {
            rect.position += GamePalette.ShakePixels(category);
            return rect;
        }

        public static void Label(Rect rect, string text, GUIStyle style, PaletteCategory category = PaletteCategory.Text)
        {
            var scale = GamePalette.SquashScale(category);
            var offset = GamePalette.ShakePixels(category);
            if (Event.current.type != EventType.Repaint || scale == Vector2.one && offset == Vector2.zero)
            {
                PaintLabel(rect, text, style, category);
                return;
            }
            // Keep long song names and settings captions inside their allotted width.
            if (scale.x > 1)
            {
                Measurement.text = text;
                scale.x = Mathf.Min(scale.x, Mathf.Max(1, rect.width / Mathf.Max(1, style.CalcSize(Measurement).x)));
            }
            var pivot = rect.center;
            int alignment = (int)style.alignment % 3;
            if (alignment == 0) pivot.x = rect.xMin;
            if (alignment == 2) pivot.x = rect.xMax;
            var previous = GUI.matrix;
            GUI.matrix = previous * Transform(pivot, scale, offset);
            try { PaintLabel(rect, text, style, category); }
            finally { GUI.matrix = previous; }
        }

        // A built-in button normally draws the caption and face together. Split them only
        // when animated, so each can follow its own category without compounding the scales.
        public static bool Button(Rect rect, string text, GUIStyle style, bool interactive = true)
        {
            bool separate = Event.current.type == EventType.Repaint &&
                (GamePalette.SquashScale(PaletteCategory.Menu) != Vector2.one ||
                 GamePalette.SquashScale(PaletteCategory.Text) != Vector2.one ||
                 GamePalette.ShakeOffset(PaletteCategory.Menu) != Vector2.zero ||
                 GamePalette.ShakeOffset(PaletteCategory.Text) != Vector2.zero ||
                 GamePalette.Bloom(PaletteCategory.Text) > 0);
            var face = separate ? GamePalette.SquashRect(rect, PaletteCategory.Menu) : rect;
            var caption = separate ? string.Empty : text;
            bool clicked = false;
            Glow(face, PaletteCategory.Menu, button: true);
            if (interactive) clicked = GUI.Button(face, caption, style);
            else GUI.Box(face, caption, style);
            if (!separate) return clicked;
            var previous = GUI.backgroundColor;
            GUI.backgroundColor = Color.clear;
            try { Label(rect, text, style); }
            finally { GUI.backgroundColor = previous; }
            return clicked;
        }
    }

    // Button faces and captions share GUI.color. Tint the two channels separately
    // and restore both before the next screen draws.
    internal readonly struct MenuControlTint : System.IDisposable
    {
        private readonly Color background, content;

        public MenuControlTint(Color source, bool allowFlicker = true)
        {
            background = GUI.backgroundColor;
            content = GUI.contentColor;
            GUI.backgroundColor = allowFlicker ? GamePalette.Tint(source, PaletteCategory.Menu) :
                GamePalette.StaticTint(source, PaletteCategory.Menu);
            GUI.contentColor = allowFlicker ? GamePalette.Tint(source, PaletteCategory.Text) :
                GamePalette.StaticTint(source, PaletteCategory.Text);
        }

        public void Dispose()
        {
            GUI.backgroundColor = background;
            GUI.contentColor = content;
        }
    }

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
                else if (MetronomeMenuRowRect(panel, 4).Contains(point))
                    Player?.GetComponent<PlayerArtwork>()?.Cycle();
                else if (MetronomeMenuRowRect(panel, 5).Contains(point)) MetronomeOpen = false;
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

        private const int SettingsRowCount = 6;
        private const float SettingsHeader = 48, SettingsFooter = 12, SettingsGap = 8;

        public static Rect MetronomeMenuRect(Vector2 screen, Rect safeArea, float scale, bool mobile)
        {
            var safe = GameSession.SafeAreaRect(screen, safeArea, scale);
            float buttonHeight = mobile ? Mathf.Clamp(screen.x / scale * .12f, 44, 72) : 44;
            float height = SettingsHeader + SettingsFooter + buttonHeight * SettingsRowCount + SettingsGap * (SettingsRowCount - 1);
            var size = new Vector2(Mathf.Min(340, safe.width - 16), Mathf.Min(height, safe.height - 16));
            return new Rect(safe.center - size / 2, size);
        }

        public static Rect MetronomeMenuRowRect(Rect panel, int row)
        {
            float space = panel.height - SettingsHeader - SettingsFooter;
            float gap = Mathf.Clamp((space - 44 * SettingsRowCount) / (SettingsRowCount - 1), 3, SettingsGap);
            float height = (space - gap * (SettingsRowCount - 1)) / SettingsRowCount;
            return new Rect(panel.x + 12, panel.y + SettingsHeader + row * (height + gap), panel.width - 24, height);
        }

        private void DrawMetronomeMenuButton()
        {
            using var tint = new MenuControlTint(Color.white);
            var rect = MetronomeMenuButtonRect(new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale, MobileMenuActive);
            var style = new GUIStyle(GUI.skin.button) { font = ComboFont, fontSize = 16 };
            while (style.fontSize > 9 && style.CalcSize(new GUIContent("Settings")).x > rect.width - 8) style.fontSize--;
            PaletteGui.Button(rect, "Settings", style, interactive: false);
        }

        private void DrawMetronomeMenu()
        {
            if (SoundEffectsOpen) { DrawSoundEffectsMenu(); return; }
            var previous = GUI.color;
            GUI.color = GamePalette.Tint(new Color(0, 0, 0, .94f), PaletteCategory.Menu);
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            var panel = MetronomeMenuRect(new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale, MobileMenuActive);
            GUI.color = Color.white;
            using var tint = new MenuControlTint(Color.white);
            GUI.Box(GamePalette.SquashRect(panel, PaletteCategory.Menu), "");
            var heading = new GUIStyle(GUI.skin.label) { font = ComboFont, fontSize = 20, alignment = TextAnchor.MiddleCenter };
            var title = new Rect(panel.x + 12, panel.y + 10, panel.width - 24, 30);
            GameplayHud.FitGameplayText(heading, "SETTINGS", title);
            PaletteGui.Label(title, "SETTINGS", heading);
            string[] labels = { "Voice metronome: " + (MetronomeSettings.VoiceEnabled ? "ON" : "OFF"),
                "Visual metronome: " + (MetronomeSettings.VisualEnabled ? "ON" : "OFF"),
                "Round clock: " + (MetronomeSettings.RoundClockEnabled ? "ON" : "OFF"),
                "SFX", "Player: " + PlayerArtwork.Label, "Back" };
            for (int row = 0; row < labels.Length; row++)
            {
                DrawSettingControl(MetronomeMenuRowRect(panel, row), labels[row]);
            }
            GUI.color = previous;
        }

        private void DrawSoundEffectsMenu()
        {
            var previous = GUI.color;
            GUI.color = GamePalette.Tint(new Color(0, 0, 0, .94f), PaletteCategory.Menu);
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            GUI.color = Color.white;
            using var tint = new MenuControlTint(Color.white);
            var layout = SongMenuLayout;
            ChangeSoundEffectPage(0, layout.Rows);
            GUI.Box(GamePalette.SquashRect(layout.Panel, PaletteCategory.Menu), "");
            var heading = new GUIStyle(GUI.skin.label) { font = ComboFont, fontSize = 20, alignment = TextAnchor.MiddleCenter };
            PaletteGui.Label(new Rect(layout.Panel.x, layout.Panel.y + 10, layout.Panel.width, 30), "SFX", heading);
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
            var style = new GUIStyle(GUI.skin.button) { fontSize = Mathf.Clamp(Mathf.FloorToInt(rect.height) - 8, 10, 18) };
            while (style.fontSize > 10 && style.CalcSize(new GUIContent(label)).x > rect.width - 12) style.fontSize--;
            PaletteGui.Button(rect, label, style, interactive: false);
        }

    }
}
