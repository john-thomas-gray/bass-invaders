using UnityEngine;

namespace CandyCruisers
{
    public sealed class SongSelectionMenu
    {
        private static Texture2D playbackIcon;
        public bool IsOpen { get; private set; }
        public int FocusedSong { get; private set; }
        public void Open() { IsOpen = true; FocusedSong = 0; }
        public void Close() => IsOpen = false;

        public readonly struct Layout
        {
            public readonly Rect Panel;
            public readonly int Rows;
            public readonly float RowHeight;
            private readonly float buttonHeight;
            public Layout(Vector2 screen, Rect safeArea, float scale, bool mobile = false)
            {
                var safe = GameSession.SafeAreaRect(screen, safeArea, scale);
                RowHeight = mobile ? Mathf.Min(Mathf.Clamp(screen.x / scale * .12f, 48, 72),
                    Mathf.Max(36, (safe.height - 112) / 3)) : 48;
                buttonHeight = RowHeight - 4;
                float fixedHeight = 104 + buttonHeight * 2;
                Rows = Mathf.Clamp(Mathf.FloorToInt((safe.height - 16 - fixedHeight) / RowHeight), 1, 8);
                var size = new Vector2(Mathf.Min(520, safe.width - 16), fixedHeight + Rows * RowHeight);
                Panel = new Rect(safe.center - size / 2, size);
            }
            public Rect Row(int index) => new Rect(Panel.x + 12, Panel.y + 82 + index * RowHeight, Panel.width - 24, RowHeight - 4);
            public Rect PlaybackIcon(int index)
            {
                var row = Row(index);
                return new Rect(row.xMax - 32, row.center.y - 10, 20, 20);
            }
            public Rect Previous => new Rect(Panel.x + 12, Panel.yMax - 16 - buttonHeight * 2, (Panel.width - 32) / 2, buttonHeight);
            public Rect Next => new Rect(Previous.xMax + 8, Previous.y, Previous.width, buttonHeight);
            public Rect Back => new Rect(Panel.x + 12, Panel.yMax - 10 - buttonHeight, Panel.width - 24, buttonHeight);
        }

        public static Rect ButtonRect(Vector2 screen, Rect safeArea, float scale, bool mobile = false)
        {
            var safe = GameSession.SafeAreaRect(screen, safeArea, scale);
            float width = Mathf.Min(180, (safe.width - 24) / 2);
            float height = mobile ? Mathf.Clamp(screen.x / scale * .12f, 44, 72) : 44;
            return new Rect(safe.xMax - width - 8, safe.y + 8, width, height);
        }

        public bool HandleKey(KeyCode key, GameplayMusicPlayer music, Layout layout)
        {
            if (!IsOpen) return false;
            if (key == KeyCode.Escape || key == KeyCode.P || key == KeyCode.S) Close();
            else if (key == KeyCode.UpArrow) FocusedSong = Mathf.Max(0, FocusedSong - 1);
            else if (key == KeyCode.DownArrow) FocusedSong = Mathf.Min(music.TrackCount - 1, FocusedSong + 1);
            else if (key == KeyCode.LeftArrow) ChangePage(-1, music.TrackCount, layout.Rows);
            else if (key == KeyCode.RightArrow) ChangePage(1, music.TrackCount, layout.Rows);
            else if (key == KeyCode.Space || key == KeyCode.Return || key == KeyCode.KeypadEnter) Toggle(music);
            return true;
        }

        public void Activate(Vector2 point, GameplayMusicPlayer music, Layout layout)
        {
            int start = FocusedSong / layout.Rows * layout.Rows;
            for (int row = 0; row < layout.Rows && start + row < music.TrackCount; row++)
                if (layout.Row(row).Contains(point)) { FocusedSong = start + row; Toggle(music); return; }
            if (layout.Previous.Contains(point)) ChangePage(-1, music.TrackCount, layout.Rows);
            else if (layout.Next.Contains(point)) ChangePage(1, music.TrackCount, layout.Rows);
            else if (layout.Back.Contains(point)) Close();
        }

        private void ChangePage(int direction, int count, int rows) =>
            FocusedSong = Mathf.Clamp(FocusedSong / rows + direction, 0, Mathf.Max(0, (count - 1) / rows)) * rows;

        private void Toggle(GameplayMusicPlayer music)
        {
            var names = music.SoundtrackNames;
            if (FocusedSong >= 0 && FocusedSong < names.Length)
                music.SetSongSelected(names[FocusedSong], !SongSelectionSettings.IsSelected(names[FocusedSong]));
        }

        public static void DrawButton(Rect rect, Font font) => DrawControl(rect, "Song Selection (S)", font, 15);

        public void Draw(GameplayMusicPlayer music, Layout layout, Vector2 canvas, Font font)
        {
            var previous = GUI.color;
            var label = GamePalette.Tint(Color.white, PaletteCategory.Text);
            var panel = GamePalette.Tint(Color.white, PaletteCategory.Menu);
            var focus = GamePalette.Tint(new Color(.5f, .9f, 1), PaletteCategory.Menu);
            var disabled = GamePalette.Tint(new Color(.65f, .7f, .75f), PaletteCategory.Menu);
            var check = GamePalette.Tint(new Color(.05f, .15f, .2f), PaletteCategory.Menu);
            GUI.color = GamePalette.Tint(new Color(0, 0, 0, .97f), PaletteCategory.Menu);
            GUI.DrawTexture(new Rect(Vector2.zero, canvas), Texture2D.whiteTexture);
            GUI.color = panel;
            GUI.Box(GamePalette.SquashRect(layout.Panel, PaletteCategory.Menu), "");
            GUI.color = label;
            var title = new Rect(layout.Panel.x + 12, layout.Panel.y + 8, layout.Panel.width - 24, 32);
            DrawLabel(title, "SONG SELECTION", font, 22, TextAnchor.MiddleCenter);
            var names = music.SoundtrackNames;
            string activeTrack = music.ActiveTrackName;
            int count = SongSelectionSettings.SelectedCount(names);
            DrawLabel(new Rect(title.x, title.yMax + 2, title.width, 22), count + " of " + names.Length + " selected", null, 15, TextAnchor.MiddleCenter);
            DrawLabel(new Rect(title.x, title.yMax + 24, title.width, 20), "Keep at least one song selected.", null, 13, TextAnchor.MiddleCenter);
            int start = FocusedSong / layout.Rows * layout.Rows;
            for (int row = 0; row < layout.Rows && start + row < names.Length; row++)
            {
                int index = start + row;
                bool selected = SongSelectionSettings.IsSelected(names[index]);
                var rect = layout.Row(row);
                GUI.color = selected && count == 1 ? disabled : index == FocusedSong ? focus : panel;
                var face = GamePalette.SquashRect(rect, PaletteCategory.Menu);
                PaletteGui.Glow(face, PaletteCategory.Menu, button: true);
                GUI.Box(face, "", GUI.skin.button);
                var box = new Rect(rect.x + 10, rect.center.y - 11, 22, 22);
                GUI.Box(GamePalette.SquashRect(box, PaletteCategory.Menu), "");
                if (selected)
                {
                    var fill = new Rect(box.x + 4, box.y + 4, 14, 14);
                    PaletteGui.Fill(GamePalette.SquashRect(fill, PaletteCategory.Menu), PaletteCategory.Menu);
                    GUI.color = check;
                    DrawLabel(box, "✓", null, 18, TextAnchor.MiddleCenter, PaletteCategory.Menu);
                }
                GUI.color = label;
                var icon = layout.PlaybackIcon(row);
                DrawLabel(new Rect(rect.x + 42, rect.y, icon.x - rect.x - 46, rect.height),
                    SongSelectionSettings.DisplayName(names[index]), null, 18, TextAnchor.MiddleLeft);
                if (names[index] == activeTrack)
                {
                    GUI.color = focus;
                    GUI.DrawTexture(GamePalette.SquashRect(icon, PaletteCategory.Menu), PlaybackIconTexture());
                }
            }
            int page = start / layout.Rows, pages = Mathf.Max(1, Mathf.CeilToInt(names.Length / (float)layout.Rows));
            GUI.color = Color.white;
            DrawControl(layout.Previous, "< Previous", null, 16, page > 0);
            DrawControl(layout.Next, "Next >  " + (page + 1) + "/" + pages, null, 16, page + 1 < pages);
            DrawControl(layout.Back, "Back (Esc)", null, 18);
            GUI.color = previous;
        }

        private static Texture2D PlaybackIconTexture()
        {
            if (playbackIcon != null) return playbackIcon;

            const int size = 24;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float edge = 21 - x - 1.7f * Mathf.Abs(y + .5f - size / 2f);
                pixels[y * size + x] = new Color(1, 1, 1, x < 4 ? 0 : Mathf.Clamp01(edge));
            }
            playbackIcon = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Current song play icon",
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp
            };
            playbackIcon.SetPixels(pixels);
            playbackIcon.Apply(false, true);
            return playbackIcon;
        }

        private static void DrawControl(Rect rect, string text, Font font, int size, bool enabled = true)
        {
            using var tint = new MenuControlTint(enabled ? Color.white : Color.gray);
            var face = GamePalette.SquashRect(rect, PaletteCategory.Menu);
            PaletteGui.Glow(face, PaletteCategory.Menu, button: true);
            GUI.Box(face, "", GUI.skin.button);
            DrawLabel(rect, text, font, size, TextAnchor.MiddleCenter);
        }

        private static void DrawLabel(Rect rect, string text, Font font, int size, TextAnchor alignment,
            PaletteCategory category = PaletteCategory.Text)
        {
            var style = new GUIStyle(GUI.skin.label) { font = font, fontSize = size, alignment = alignment };
            while (style.fontSize > 9 && style.CalcSize(new GUIContent(text)).x > rect.width - 8) style.fontSize--;
            PaletteGui.Label(rect, text, style, category);
        }
    }
}
