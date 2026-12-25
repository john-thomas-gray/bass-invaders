using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class GameplayHud
    {
        private readonly GameSession session;

        internal GameplayHud(GameSession session) => this.session = session;

        private PlayerMovement Player => session.Player;
        private EnemyGrid Grid => session.Grid;
        private GameplayMusicPlayer Music => session.MusicPlayer;
        private RunProgress Progress => session.Progress;
        private PlayfieldFrame Border => session.Border;
        private FullSetCelebration ClearCelebration => session.Transition.Celebration;
        private float MagicTextGrowthScale => session.MagicTextGrowthScale;
        private Font ComboFont => session.ComboFont;
        private static float GuiScale => GameSession.GuiScale;
        private static float GuiWidth => GameSession.GuiWidth;
        private static float GuiHeight => GameSession.GuiHeight;
        private static Vector2 ToGuiPoint(Vector2 point) => point / GuiScale;
        private static Vector3 ToGuiPoint(Vector3 point) => point / GuiScale;
        private static Vector2 FlipGuiY(Vector2 point) => new Vector2(point.x, GuiHeight - point.y);

        public Color ProgressBarColor => Player != null ? Player.Combat.AccentFor(PaletteCategory.ColorBars) :
            GamePalette.Tint(Color.gray, PaletteCategory.ColorBars);
        public const float ComboMilestoneAnimationSeconds = 1.1f;
        public const float ComboMilestonePulseSeconds = .45f;
        private int observedComboStreak;
        private int comboMilestoneMultiplier;
        private float comboMilestoneElapsed = ComboMilestoneAnimationSeconds;
        public ComboBreakAnimation ComboBreak { get; } = new ComboBreakAnimation();
        public Color GameplayTextColor => Player != null ? Player.Combat.AccentFor(PaletteCategory.Text) :
            GamePalette.Tint(Color.gray, PaletteCategory.Text);
        public Color ComboColor => GameplayTextColor;
        public string ComboText => "x" + Progress.ComboMultiplier;
        public const float GameplayTextMaxPulseScale = 1.08f;
        public const float GameplayTextSizeScale = 1.5f;
        public static int GameplayHeadingFontSize(int viewHeight) => viewHeight < 400 ? 22 : viewHeight < 600 ? 24 : 28;
        public static int GameplayComboFontSize(int viewHeight) =>
            Mathf.RoundToInt((viewHeight < 400 ? 11 : viewHeight < 600 ? 13 : 16) * GameplayTextSizeScale);
        public static float GameplayTextPulseScale(float beatPosition) =>
            Mathf.Lerp(1, GameplayTextMaxPulseScale, GameplayMusicPlayer.BeatPulse(beatPosition));

        public GUIStyle GameplayTextStyle(int fontSize, TextAnchor alignment)
        {
            var style = new GUIStyle
            {
                font = ComboFont, fontSize = fontSize, fontStyle = FontStyle.Normal,
                alignment = alignment, padding = new RectOffset(), wordWrap = false,
                clipping = TextClipping.Clip
            };
            style.normal.textColor = Color.white;
            return style;
        }

        public static void FitGameplayText(GUIStyle style, string text, Rect rect)
        {
            var content = new GUIContent(text);
            while (style.fontSize > 1 && (style.CalcSize(content).x * GameplayTextMaxPulseScale > rect.width ||
                style.CalcSize(content).y * GameplayTextMaxPulseScale > rect.height)) style.fontSize--;
        }

        private void DrawGameplayText(Rect rect, string text, GUIStyle style, Color tint, float opacity, float beat,
            float? headerEdge = null, bool bottom = false)
        {
            var previousMatrix = GUI.matrix;
            var previousColor = GUI.color;
            if (headerEdge.HasValue) rect.height = style.fontSize * 1.5f; // Include Bungee's vertical padding.
            FitGameplayText(style, text, rect);
            float pulse = GameplayTextPulseScale(beat);
            var squash = GamePalette.SquashScale(PaletteCategory.Text);
            var offset = GamePalette.ShakePixels(PaletteCategory.Text);
            if (headerEdge.HasValue)
            {
                // Keep the outer edges aligned with the lives even when a long score
                // has to shrink or a magic pulse reaches the available width.
                float fit = rect.width / Mathf.Max(1, GameplayLabelBounds(rect, text, style).width);
                float scale = Mathf.Min(pulse * MagicTextGrowthScale, fit);
                // Extra height grows away from the gap between the level and the score.
                float halfCap = style.fontSize * HeaderLayout.CapHeight * scale * (2 - squash.y) / 2;
                float centerY = headerEdge.Value + (bottom ? -halfCap : halfCap) + offset.y;
                rect.x += offset.x;
                rect.y = centerY - rect.height / 2;
                GUIUtility.ScaleAroundPivot(new Vector2(Mathf.Min(scale * squash.x, fit), scale * squash.y),
                    new Vector2(rect.xMin, centerY));
            }
            else
            {
                rect = InsetGrowingText(rect, text, style, rect.center, GameplayTextMaxPulseScale);
                rect.position += offset;
                GUIUtility.ScaleAroundPivot(squash * pulse, rect.center);
                GUI.matrix = MagicPowerPresentation.ElementMatrix(GUI.matrix, GameplayLabelBounds(rect, text, style), MagicTextGrowthScale);
            }
            opacity *= tint.a;
            GUI.color = new Color(0, 0, 0, .7f * opacity);
            GUI.Label(new Rect(rect.x + 1, rect.y + 1, rect.width, rect.height), text, style);
            GUI.color = new Color(tint.r, tint.g, tint.b, opacity);
            PaletteGui.PaintLabel(rect, text, style);
            GUI.color = previousColor;
            GUI.matrix = previousMatrix;
        }

        private Rect InsetGrowingText(Rect rect, string text, GUIStyle style, Vector2 anchor, float originalPeak = 1)
        {
            var safe = GameSession.SafeAreaRect(new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale);
            safe = new Rect(safe.x + 4, safe.y + 4, Mathf.Max(0, safe.width - 8), Mathf.Max(0, safe.height - 8));
            rect.position += MagicPowerPresentation.PeakTextInset(GameplayLabelBounds(rect, text, style), safe, anchor, originalPeak);
            return rect;
        }

        private static Rect GameplayLabelBounds(Rect rect, string text, GUIStyle style)
        {
            var content = new GUIContent(text);
            var size = style.CalcSize(content);
            size.x = Mathf.Min(size.x, rect.width);
            size.y = Mathf.Min(style.wordWrap ? style.CalcHeight(content, rect.width) : size.y, rect.height);
            int horizontal = (int)style.alignment % 3, vertical = (int)style.alignment / 3;
            return new Rect(horizontal == 0 ? rect.xMin : horizontal == 2 ? rect.xMax - size.x : rect.center.x - size.x / 2,
                vertical == 0 ? rect.yMin : vertical == 2 ? rect.yMax - size.y : rect.center.y - size.y / 2, size.x, size.y);
        }

        private Matrix4x4 BeginMagicText(Rect rect)
        {
            var previous = GUI.matrix;
            GUI.matrix = MagicPowerPresentation.ElementMatrix(previous, PaletteGui.Shift(rect, PaletteCategory.Text), MagicTextGrowthScale);
            return previous;
        }
        private readonly ColorClearBarAnimation clearBarAnimation = new ColorClearBarAnimation();
        private readonly ColorClearBarLayoutAnimation barLayoutAnimation = new ColorClearBarLayoutAnimation();
        public bool BarLayoutTransitionActive => barLayoutAnimation.Active;
        public IReadOnlyList<EnemyColor> PresentedColorClearBarColors => barLayoutAnimation.Active ?
            barLayoutAnimation.Colors : DisplayedColorClearBarColors;
        public Rect PresentedColorClearBarSlotRect(Rect row, EnemyColor color)
        {
            if (barLayoutAnimation.Active) return barLayoutAnimation.Present(row, color);
            var colors = DisplayedColorClearBarColors;
            int index = colors.IndexOf(color);
            return index >= 0 ? ColorClearBarSlotRect(row.x, row.y, row.width, colors.Count, index) :
                new Rect(row.x, row.y, 0, 5);
        }
        public List<EnemyColor> DisplayedColorClearBarColors => session.Fleet?.BarColors() ?? new List<EnemyColor>();
        public Rect DisplayedColorClearBarSlotRect(Rect row, int index)
        {
            var colors = DisplayedColorClearBarColors;
            return ColorClearBarSlotRect(row.x, row.y, row.width, colors.Count, index);
        }
        public Rect DisplayedColorClearBarRect(EnemyColor color, Rect resting, float beat, int slot,
            float peakScale = FullSetCelebration.DefaultPeakScale) =>
            DisplayedColorClearBarRect(color, resting, beat, slot, out _, peakScale);

        public Rect DisplayedColorClearBarRect(EnemyColor color, Rect resting, float beat, int slot,
            out float shakeStrength, float peakScale = FullSetCelebration.DefaultPeakScale)
        {
            var celebration = !Grid.HasColorClearBar(color) && LostBarAnimation.Active && LostBarAnimation.Visible(color)
                ? LostBarAnimation : ClearCelebration;
            Rect bar;
            if (celebration.Active && !celebration.Waiting)
            {
                bar = celebration.Present(color, resting, peakScale);
                if (celebration.SimultaneousPowerDown) peakScale = FullSetCelebration.PowerDownPeakScale;
            }
            else if (clearBarAnimation.IsActive(color)) bar = clearBarAnimation.Present(color, resting, peakScale);
            else
            {
                shakeStrength = 0;
                return ColorClearBarLevelRect(resting, beat, slot);
            }
            // Follow this bar's own rise and fall, before palette squash or screen scaling.
            shakeStrength = Mathf.InverseLerp(resting.height, resting.height * peakScale, bar.height);
            return bar;
        }
        public FullSetCelebration LostBarAnimation { get; } = new FullSetCelebration();


        internal void BeginColorClear(EnemyColor color) => clearBarAnimation.Begin(color);

        internal void BeginBarPowerDown(List<EnemyColor> colors, float duration) =>
            LostBarAnimation.Begin(colors, duration: duration, simultaneousPowerDown: true);

        internal void BeginFleetLayout(IReadOnlyList<EnemyColor> outgoing, IReadOnlyList<EnemyColor> incoming, float duration) =>
            barLayoutAnimation.Begin(outgoing, incoming, duration);

        internal void ResetBarAnimations()
        {
            LostBarAnimation.Reset();
            clearBarAnimation.Reset();
        }

        internal void ResetBarLayout() => barLayoutAnimation.Reset();

        internal void Tick(float seconds)
        {
            ObserveComboStreak();
            TickComboPresentation(seconds);
            clearBarAnimation.Tick(seconds);
            barLayoutAnimation.Tick(seconds);
            if (LostBarAnimation.Active)
            {
                LostBarAnimation.Tick(seconds);
                if (LostBarAnimation.Finished) LostBarAnimation.Reset();
            }
        }

        internal void Dispose()
        {
            if (celebrationBarShaftTexture == null) return;
            if (Application.isPlaying) Object.Destroy(celebrationBarShaftTexture);
            else Object.DestroyImmediate(celebrationBarShaftTexture);
            celebrationBarShaftTexture = null;
        }

        internal void ObserveComboStreak()
        {
            int streak = Progress.ComboStreak;
            if (streak == observedComboStreak) return;
            int previous = observedComboStreak;
            bool advanced = streak > observedComboStreak;
            observedComboStreak = streak;
            if (streak <= 0)
            {
                comboMilestoneMultiplier = 0;
                comboMilestoneElapsed = ComboMilestoneAnimationSeconds;
                if (previous > 0) ComboBreak.Begin(previous + 1, ComboColor);
                return;
            }
            if (advanced && IsComboMilestone(Progress.ComboMultiplier)) BeginComboMilestone();
        }

        internal void ShowComboBreakOnDeath()
        {
            // Cancelling an in-flight tongue can reset the combo before the hit event arrives.
            int multiplier = Progress.ComboMultiplier > 1 ? Progress.ComboMultiplier : ComboBreak.Active ? ComboBreak.Multiplier : 1;
            // PlayerHit and FatalHit can both arrive for the same hit. Keep an already-started break running.
            if (multiplier > 1 && (!ComboBreak.Active || Progress.ComboMultiplier > 1))
                ComboBreak.Begin(multiplier, ComboColor);
            observedComboStreak = 0;
            comboMilestoneMultiplier = 0;
            comboMilestoneElapsed = ComboMilestoneAnimationSeconds;
        }

        private void BeginComboMilestone()
        {
            comboMilestoneMultiplier = Progress.ComboMultiplier;
            comboMilestoneElapsed = 0;
        }

        private void TickComboPresentation(float seconds)
        {
            ComboBreak.Tick(seconds);
            if (comboMilestoneMultiplier <= 1) return;
            comboMilestoneElapsed = Mathf.Min(ComboMilestoneAnimationSeconds,
                comboMilestoneElapsed + Mathf.Max(0, seconds));
        }

        internal void ResetComboPresentation()
        {
            observedComboStreak = Progress.ComboStreak;
            comboMilestoneMultiplier = 0;
            comboMilestoneElapsed = ComboMilestoneAnimationSeconds;
            ComboBreak.Reset();
        }

        public static bool IsComboMilestone(int multiplier) =>
            multiplier == 5 || multiplier == 25 || multiplier >= 75 && (multiplier - 25) % 50 == 0;
        public static Rect LevelProgressFillRect(Rect bar, float fraction) =>
            new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(fraction), bar.height);
        public static Rect LevelProgressSolidRect(Rect bar, float pulse)
        {
            float expansion = LevelProgressPulseExpansion * Mathf.Clamp01(pulse);
            return new Rect(bar.x, bar.y - expansion, bar.width, bar.height + expansion * 2);
        }

        public const float LevelProgressBaseHeight = 9f * 1.5f;
        public const float LevelProgressPulseExpansion = 1.5f;

        private Rect PauseButton
        {
            get
            {
                var camera = Camera.main;
                var corner = camera != null ? ToGuiPoint(camera.WorldToScreenPoint(new Vector3(3, 5.3f, 0))) :
                    new Vector3(GuiWidth, GuiHeight - 8);
                return new Rect(corner.x - 58, GuiHeight - corner.y, 48, 44);
            }
        }
        internal bool PauseButtonVisible => !session.PresentationPreview && GameSession.MobileMenuActive && !session.IsPaused &&
            (session.State == GameSession.RunState.Playing || session.State == GameSession.RunState.Refilling || session.Menu.Arriving);
        internal bool PointerOverPauseButton(Vector2 point) =>
            PauseButtonVisible && PauseButton.Contains(FlipGuiY(ToGuiPoint(point)));

        private void DrawPauseButton(float opacity)
        {
            var previous = GUI.color;
            GUI.color = new Color(1, 1, 1, opacity);
            var pause = PauseButton;
            using var menuColors = new MenuControlTint(Color.white);
            var previousMatrix = GUI.matrix;
            if (Event.current.type == EventType.Repaint)
                GUI.matrix = previousMatrix * PaletteGui.Transform(pause.center, GamePalette.SquashScale(PaletteCategory.Menu),
                    GamePalette.ShakePixels(PaletteCategory.Menu));
            if (session.Menu.Arriving) GUI.Box(pause, "", GUI.skin.button);
            else if (GUI.Button(pause, new GUIContent("", "Pause (P)"))) session.Pause();
            GUI.color = GamePalette.Tint(new Color(1, 1, 1, opacity), PaletteCategory.Menu);
            PaletteGui.Fill(new Rect(pause.x + 8, pause.y + 13, 4, 18), PaletteCategory.Menu);
            PaletteGui.Fill(new Rect(pause.x + 15, pause.y + 13, 4, 18), PaletteCategory.Menu);
            GUI.matrix = previousMatrix;
            GUI.color = new Color(1, 1, 1, opacity);
            var hint = new Rect(pause.x + 22, pause.y + 12, 25, 22);
            var hintStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleCenter };
            var hintMatrix = BeginMagicText(GameplayLabelBounds(hint, "(P)", hintStyle));
            PaletteGui.Label(hint, "(P)", hintStyle);
            GUI.matrix = hintMatrix;
            GUI.color = previous;
        }

        public bool VisualMetronomeVisible => MetronomeSettings.VisualEnabled && !session.Warning.Active &&
            (session.State == GameSession.RunState.Playing || session.State == GameSession.RunState.Refilling || session.Menu.Arriving) && !session.IsPaused;
        public bool RoundClockVisible => MetronomeSettings.RoundClockEnabled && !session.Warning.Active &&
            (session.State == GameSession.RunState.Playing || session.State == GameSession.RunState.Refilling || session.Menu.Arriving) && !session.IsPaused;
        public static Rect DevelopmentMetronomeRect(Vector2 screen, Rect safeArea, float scale, bool showClock = false,
            Rect? playfield = null) => DevelopmentOverlayLayout.Calculate(screen, safeArea, scale,
                playfield ?? default, showClock, true).Metronome;

        public Rect DevelopmentPlayfieldScreenRect()
        {
            var camera = Camera.main;
            if (camera == null) return default;
            // Use the resting projection so temporary scene pulses never move the readouts.
            var viewport = camera.pixelRect;
            var min = camera.transform.InverseTransformPoint(new Vector3(-PlayerMovement.HalfWidth - .2f, -PlayfieldFrame.OuterTopY - .08f));
            var max = camera.transform.InverseTransformPoint(new Vector3(PlayerMovement.HalfWidth + .2f, PlayfieldFrame.OuterTopY + .08f));
            float unit = viewport.height / (2 * camera.orthographicSize);
            return Rect.MinMaxRect(viewport.center.x + min.x * unit, viewport.center.y + min.y * unit,
                viewport.center.x + max.x * unit, viewport.center.y + max.y * unit);
        }

        public DevelopmentOverlayLayout.Rects DeveloperOverlayRects => DevelopmentOverlayLayout.Calculate(
            new Vector2(Screen.width, Screen.height), session.PaletteTest != null ? session.PaletteTest.Controls.Current.Gameplay : Screen.safeArea,
            GuiScale, DevelopmentPlayfieldScreenRect(),
            RoundClockVisible, VisualMetronomeVisible);

        private void DrawDevelopmentMetronome(Rect rect)
        {
            if (rect.width <= 0 || rect.height <= 0) return;
            int active = Music != null && Music.Source.clip != null ? Music.CurrentBeatInMeasure : 0;
            var previous = GUI.color;
            GUI.color = new Color(0, 0, 0, session.Menu.GameplayOpacity * GamePalette.Opacity(PaletteCategory.Text));
            GUI.DrawTexture(PaletteGui.Shift(rect, PaletteCategory.Text), Texture2D.whiteTexture);
            var caption = new GUIStyle(GUI.skin.label) { fontSize = 8, alignment = TextAnchor.MiddleLeft };
            caption.normal.textColor = GamePalette.Tint(new Color(.65f, .7f, .75f), PaletteCategory.Text);
            GUI.color = new Color(1, 1, 1, session.Menu.GameplayOpacity);
            float captionWidth = rect.width >= 130 && rect.height >= 20 ? 30 : 0;
            if (captionWidth > 0) PaletteGui.Label(new Rect(rect.x + 5, rect.y, 26, rect.height), "BEAT", caption);
            var number = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(20, rect.height * .85f))), fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter, padding = new RectOffset() };
            for (int beat = 1; beat <= GameplayMusicPlayer.BeatsPerMeasure; beat++)
            {
                number.normal.textColor = GamePalette.Tint(beat == active ? beat == 1 ? new Color(.35f, 1, .6f) : Color.white : new Color(.3f, .35f, .4f), PaletteCategory.Text);
                float cellWidth = (rect.width - captionWidth) / 4;
                PaletteGui.Label(new Rect(rect.x + captionWidth + (beat - 1) * cellWidth, rect.y, cellWidth, rect.height),
                    beat.ToString(), number);
            }
            GUI.color = previous;
        }

        public static Rect RoundClockRect(Vector2 screen, Rect safeArea, float scale, bool showBeatCounter,
            Rect? playfield = null) => DevelopmentOverlayLayout.Calculate(screen, safeArea, scale,
                playfield ?? default, true, showBeatCounter).Clock;

        private void DrawRoundClock(Rect rect)
        {
            if (rect.width <= 0 || rect.height <= 0) return;
            var previous = GUI.color;
            GUI.color = new Color(0, 0, 0, session.Menu.GameplayOpacity * GamePalette.Opacity(PaletteCategory.Text));
            GUI.DrawTexture(PaletteGui.Shift(rect, PaletteCategory.Text), Texture2D.whiteTexture);
            GUI.color = new Color(1, 1, 1, session.Menu.GameplayOpacity);
            var caption = new GUIStyle(GUI.skin.label) { fontSize = 8, alignment = TextAnchor.MiddleLeft };
            caption.normal.textColor = GamePalette.Tint(new Color(.65f, .7f, .75f), PaletteCategory.Text);
            float captionWidth = rect.width >= 100 && rect.height >= 20 ? 35 : 0;
            if (captionWidth > 0) PaletteGui.Label(new Rect(rect.x + 5, rect.y, 30, rect.height), "TIME", caption);
            var number = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(20, rect.height * .85f))), fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleRight, padding = new RectOffset() };
            number.normal.textColor = GamePalette.Tint(number.normal.textColor, PaletteCategory.Text);
            var time = new Rect(rect.x + captionWidth + 4, rect.y, rect.width - captionWidth - 8, rect.height);
            while (number.fontSize > 1 && number.CalcSize(new GUIContent(session.RoundClockText)).x > time.width) number.fontSize--;
            PaletteGui.Label(time, session.RoundClockText, number);
            GUI.color = previous;
        }

        internal void DrawDeveloperOverlays()
        {
            var overlays = DeveloperOverlayRects;
            if (VisualMetronomeVisible) DrawDevelopmentMetronome(overlays.Metronome);
            if (RoundClockVisible) DrawRoundClock(overlays.Clock);
        }

        internal void Draw(float opacity, float pauseOpacity = 1)
        {
            DrawProgress(opacity);
            if (PauseButtonVisible) DrawPauseButton(pauseOpacity);
        }

        public readonly struct HeaderLayout
        {
            internal const float CapHeight = .72f;
            public readonly Rect Level, Score, Lives, ComboBox, ComboLabel, Combo;
            public readonly int FontSize, ComboFontSize, ComboLabelFontSize;

            public static HeaderLayout FromViewport(Camera camera, float width, float height, int lifeCount, bool pauseVisible)
            {
                var left = camera.WorldToViewportPoint(new Vector3(-3, 5.3f));
                var right = camera.WorldToViewportPoint(new Vector3(3, 5.3f));
                return new HeaderLayout(left.x * width + 10, (1 - left.y) * height,
                    (right.x - left.x) * width - 20, Mathf.RoundToInt(height), lifeCount, pauseVisible);
            }

            public HeaderLayout(float x, float y, float width, int viewHeight, int lifeCount, bool pauseVisible = false)
            {
                float inset = Mathf.Min(8, width * .02f);
                x += inset;
                width -= 2 * inset + (pauseVisible ? 54 : 0);
                float centerY = y + (PlayerLifeIcons.ProgressOffset(viewHeight) - 6) / 2;

                const float gap = 4;
                // Reserve the same box for every streak and life count. Bungee's x999
                // is 2.82 em wide, reaching 4.11 em with the beat and full magic pulse.
                ComboFontSize = Mathf.Clamp(Mathf.FloorToInt(width / 22), 1, GameplayComboFontSize(viewHeight));
                float boxWidth = ComboFontSize * 4.65f;
                ComboBox = new Rect(x + width - boxWidth, centerY - ComboFontSize, boxWidth, ComboFontSize * 2);
                var valueSize = new Vector2(3.15f, 1.5f) * ComboFontSize;
                Combo = new Rect(ComboBox.center - valueSize / 2, valueSize);
                ComboLabelFontSize = Mathf.Max(1, Mathf.RoundToInt(ComboFontSize * .6f));
                var labelSize = new Vector2(ComboFontSize * 2.65f, ComboLabelFontSize * 1.4f);
                ComboLabel = new Rect(new Vector2(ComboBox.center.x, ComboBox.yMin) - labelSize / 2, labelSize);

                // Bungee capitals occupy .72 em. With baselines one em apart the
                // visible two-line stack is 1.72 em, including the gap between lines.
                const float stackHeight = 1 + CapHeight;
                float units = 6.25f + lifeCount * stackHeight * PlayerLifeIcons.PeakWidthPerHeight;
                float available = width - boxWidth - 2 * gap - lifeCount * PlayerLifeIcons.SlotGap;
                FontSize = Mathf.Clamp(Mathf.FloorToInt(available / units), 1, GameplayHeadingFontSize(viewHeight));
                float height = FontSize * stackHeight;
                float rowWidth = lifeCount * PlayerLifeIcons.SlotWidth(height);
                Lives = new Rect(ComboBox.xMin - gap - rowWidth, centerY - height / 2, rowWidth, height);

                float textWidth = Mathf.Max(1, Lives.xMin - gap - x);
                Level = new Rect(x, Lives.yMin, textWidth, FontSize * CapHeight);
                Score = new Rect(x, Lives.yMin + FontSize, textWidth, Level.height);
            }
        }

        public static List<EnemyColor> ColorClearBarColors(EnemyRowSpawner spawner, EnemyGrid grid)
        {
            return grid != null ? grid.Fleet.BarColors() : new List<EnemyColor>();
        }

        public static Rect ColorClearBarSlotRect(float x, float bottom, float width, int count, int index)
        {
            if (count <= 0) return new Rect(x, bottom, 0, 0);
            float segmentWidth = width / count;
            return new Rect(x + index * segmentWidth, bottom, Mathf.Max(1, segmentWidth - 2), 5);
        }

        public static float ColorClearBarPeakScale(Camera camera, float feetY, float screenHeight)
        {
            if (camera == null) return FullSetCelebration.DefaultPeakScale;
            // A little overlap with the resting artwork makes contact visible at the apex.
            float feet = camera.WorldToViewportPoint(new Vector3(0, feetY + .06f, 0)).y;
            float bar = camera.WorldToViewportPoint(new Vector3(0, -5.25f, 0)).y;
            return Mathf.Max(1, 1 + (feet - bar) * screenHeight / 5);
        }

        public static float ColorClearBarPeakScale(Camera camera, PlayerMovement player, float screenHeight)
        {
            if (player == null || camera == null) return FullSetCelebration.DefaultPeakScale;
            var bounds = CharacterVisuals.Ensure(player.gameObject).HitBounds;
            return ColorClearBarPeakScale(camera, player.Survival.LandingHitBounds.center.y - bounds.extents.y, screenHeight);
        }

        public static float ColorClearBarMusicLevel(float beatPosition, int slot)
        {
            float primary = GameplayMusicPlayer.BeatPulse(beatPosition - slot * .17f);
            float offbeat = GameplayMusicPlayer.BeatPulse(beatPosition + slot * .11f, true) * .55f;
            return Mathf.Clamp01(.18f + .82f * Mathf.Max(primary, offbeat));
        }

        public static Rect ColorClearBarLevelRect(Rect resting, float beatPosition, int slot)
        {
            float level = ColorClearBarMusicLevel(beatPosition, slot);
            float height = Mathf.Max(resting.height, Mathf.Lerp(resting.height * 1.2f, 24, level));
            return new Rect(resting.x, resting.yMax - height, resting.width, height);
        }

        public static Color ColorClearBarTint(EnemyColor color, bool powered, float opacity = 1)
        {
            var source = GamePalette.StaticColor(color, PaletteCategory.ColorBars);
            opacity *= source.a;
            var tint = powered ? new Color(source.r, source.g, source.b, .95f * opacity) :
                new Color(Mathf.Lerp(.08f, source.r, .42f), Mathf.Lerp(.1f, source.g, .42f),
                    Mathf.Lerp(.12f, source.b, .42f), .28f * opacity);
            return GamePalette.ApplyFlicker(tint, PaletteCategory.ColorBars);
        }

        public static Color ColorClearBarPowerDownTint(EnemyColor color, float progress, float opacity = 1) =>
            Color.Lerp(ColorClearBarTint(color, true, opacity), ColorClearBarTint(color, false, opacity),
                Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress)));

        public static Rect ComboMultiplierDisplayRect(Rect resting, float screenWidth, float screenHeight, float elapsed)
        {
            if (elapsed >= ComboMilestoneAnimationSeconds) return resting;
            var center = new Vector2(screenWidth * .5f, screenHeight * .5f);
            float scale;
            if (elapsed < ComboMilestonePulseSeconds)
            {
                float pulse = Mathf.Clamp01(elapsed / ComboMilestonePulseSeconds);
                scale = 2.65f + .25f * Mathf.Sin(pulse * Mathf.PI * 2f);
            }
            else
            {
                float shrink = Mathf.Clamp01((elapsed - ComboMilestonePulseSeconds) /
                    (ComboMilestoneAnimationSeconds - ComboMilestonePulseSeconds));
                float eased = Mathf.SmoothStep(0, 1, shrink);
                center = Vector2.Lerp(center, resting.center, eased);
                scale = Mathf.Lerp(2.45f, 1, eased);
            }
            return new Rect(center.x - resting.width * scale * .5f, center.y - resting.height * scale * .5f,
                resting.width * scale, resting.height * scale);
        }

        private void DrawProgress(float opacity = 1)
        {
            var camera = Camera.main;
            if (camera == null || opacity <= 0) return;
            if (Border == null || !Border.isActiveAndEnabled)
            {
                DrawProgressContents(camera, opacity);
                return;
            }
            var clip = Border.InteriorGuiRect(camera, GuiScale, GuiHeight);
            // The native scroll-view clip keeps the drawing coordinates in screen space.
            GUI.BeginScrollView(clip, Vector2.zero, clip, false, false, GUIStyle.none, GUIStyle.none);
            try { DrawProgressContents(camera, opacity); }
            finally { GUI.EndScrollView(false); }
        }

        private void DrawProgressContents(Camera camera, float opacity)
        {
            var previous = GUI.color;
            GUI.color = new Color(1, 1, 1, opacity);
            var left = ToGuiPoint(camera.WorldToScreenPoint(new Vector3(-3, 5.3f, 0)));
            var right = ToGuiPoint(camera.WorldToScreenPoint(new Vector3(3, 5.3f, 0)));
            float width = right.x - left.x - 20;
            float x = left.x + 10, y = GuiHeight - left.y;
            int viewHeight = Mathf.RoundToInt(camera.pixelHeight / GuiScale);
            int lives = Player != null ? Player.Survival.LifeIcons.SlotCount(Player.Survival.ExtraLives) : 0;
            var header = new HeaderLayout(x, y, width, viewHeight, lives, PauseButtonVisible);
            float progressY = y + PlayerLifeIcons.ProgressOffset(viewHeight);
            float beat = Music != null ? Music.BeatPosition : Time.time / FullSetCelebration.StepDuration;
            float pulse = GameplayMusicPlayer.BeatPulse(beat);
            var progressBar = new Rect(x, progressY, width, LevelProgressBaseHeight);
            var progressMatrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(1, MagicTextGrowthScale), progressBar.center);
            var solidBar = SquashBar(LevelProgressSolidRect(progressBar, pulse), x, width);
            GUI.color = GamePalette.Tint(new Color(.3f, .4f, .45f, .7f * opacity), PaletteCategory.ColorBars);
            PaletteGui.Fill(solidBar, PaletteCategory.ColorBars);
            var progressColor = ProgressBarColor;
            progressColor.a *= opacity;
            GUI.color = progressColor;
            PaletteGui.Fill(LevelProgressFillRect(solidBar, Progress.ActiveLevelProgressFraction), PaletteCategory.ColorBars);
            GUI.matrix = progressMatrix;
            var activeColors = DisplayedColorClearBarColors;
            IReadOnlyList<EnemyColor> colors = barLayoutAnimation.Active ? barLayoutAnimation.Colors : activeColors;
            float bottom = GuiHeight - ToGuiPoint(camera.WorldToScreenPoint(new Vector3(0, -5.25f, 0))).y;
            var barRow = new Rect(x, bottom, width, 5);
            float peakScale = ColorClearBarPeakScale(camera, Player, GuiHeight);
            var peakShake = GamePalette.ShakePixels(PaletteCategory.ColorBars);
            for (int barIndex = 0; barIndex < colors.Count; barIndex++)
            {
                var color = colors[barIndex];
                var resting = barLayoutAnimation.Active ? barLayoutAnimation.Present(barRow, color) :
                    ColorClearBarSlotRect(x, bottom, width, colors.Count, barIndex);
                if (resting.width <= 0) continue;
                int i = activeColors.IndexOf(color);
                bool losingPower = Grid != null && !Grid.HasColorClearBar(color) &&
                    LostBarAnimation.Active && LostBarAnimation.Visible(color);
                bool powered = i >= 0 && (losingPower || Grid != null && Grid.HasColorClearBar(color) && ClearCelebration.Visible(color));
                if (!powered)
                {
                    DrawPoweredDownColorClearBar(color, SquashBar(resting, x, width), opacity);
                    continue;
                }
                bool transitioning = ClearCelebration.Active && !ClearCelebration.Waiting;
                var bar = DisplayedColorClearBarRect(color, resting, beat, i, out float shakeStrength, peakScale);
                var offset = peakShake * shakeStrength;
                var animated = SquashBar(bar, x, width, offset);
                float illumination = ClearCelebration.IlluminationFor(color);
                bool nextBar = ClearCelebration.IsNextBar(color);
                if (nextBar) DrawCelebrationBarLightShaft(camera, color, SquashBar(resting, x, width, offset), opacity, illumination);
                float drain = losingPower ? LostBarAnimation.PowerDownProgressFor(color) : ClearCelebration.PowerDownProgressFor(color);
                if (losingPower || transitioning && (ClearCelebration.SimultaneousPowerDown || drain > 0))
                    DrawPoweringDownColorClearBar(color, animated, opacity, drain);
                else DrawPoweredColorClearBar(color, animated, opacity, beat, i);
                float barIllumination = !losingPower && !transitioning ?
                    Mathf.Max(illumination, clearBarAnimation.IlluminationFor(color)) : illumination;
                if (barIllumination > 0) DrawCelebrationBarIllumination(color, animated, opacity, barIllumination);
                if (nextBar) DrawCelebrationBarOutline(animated, opacity, illumination);
            }
            DrawCombo(header, opacity, beat);
            float halfHeight = header.Lives.height * PlayerLifeIcons.BeatScale(beat) * MagicTextGrowthScale / 2;
            float top = header.Lives.center.y - halfHeight;
            float scoreBottom = header.Lives.center.y + halfHeight;
            GUI.color = new Color(1, 1, 1, opacity);
            if (Player != null) Player.Survival.LifeIcons.Draw(Player, header.Lives, opacity, GuiWidth, GuiHeight, MagicTextGrowthScale);
            // Keep the heading above life artwork, including traveling reward/loss animations.
            GUI.color = new Color(1, 1, 1, opacity);
            DrawGameplayText(header.Level, "LEVEL " + RunProgress.LevelLabel(Progress.Level),
                GameplayTextStyle(header.FontSize, TextAnchor.MiddleLeft), GameplayTextColor, opacity, beat, top);
            DrawGameplayText(header.Score, "SCORE " + Progress.Score.ToString("N0"),
                GameplayTextStyle(header.FontSize, TextAnchor.MiddleLeft), GameplayTextColor, opacity, beat, scoreBottom, bottom: true);
            DrawForegroundBrackets(camera, opacity);
            GUI.color = previous;
        }

        private void DrawForegroundBrackets(Camera camera, float opacity)
        {
            if (Border == null || !Border.isActiveAndEnabled) return;
            var offset = GamePalette.ShakePixels(PaletteCategory.Border);
            foreach (var bracket in Border.CornerBrackets)
            {
                if (bracket == null || !bracket.enabled) continue;
                float thickness = Mathf.Abs(camera.WorldToScreenPoint(Vector3.right * bracket.startWidth).x -
                    camera.WorldToScreenPoint(Vector3.zero).x) / GuiScale;
                var color = bracket.startColor;
                color.a *= opacity;
                for (int i = 1; i < bracket.positionCount; i++)
                {
                    Vector3 a = bracket.transform.TransformPoint(bracket.GetPosition(i - 1));
                    Vector3 b = bracket.transform.TransformPoint(bracket.GetPosition(i));
                    GameSession.DrawThinLine(FlipGuiY(ToGuiPoint(camera.WorldToScreenPoint(a))) + offset,
                        FlipGuiY(ToGuiPoint(camera.WorldToScreenPoint(b))) + offset, thickness, color, PaletteCategory.Border);
                }
            }
        }

        private static Rect SquashBar(Rect rect, float x, float width, Vector2 offset = default)
        {
            // Keep adjacent colors distinct and the progress fraction accurate even at maximum width.
            var scale = GamePalette.SquashScale(PaletteCategory.ColorBars);
            if (scale != Vector2.one)
            {
                var center = rect.center;
                rect.width *= Mathf.Min(1, scale.x);
                rect.height *= scale.y;
                rect.center = center;
            }
            rect.width = Mathf.Min(rect.width, width);
            rect.x = Mathf.Clamp(rect.x, x, x + width - rect.width);
            rect.position += offset;
            return rect;
        }

        private static void DrawPoweredDownColorClearBar(EnemyColor color, Rect resting, float opacity)
        {
            var shadow = ColorClearBarTint(color, false, opacity);
            shadow.a *= .5f;
            GUI.color = shadow;
            GUI.DrawTexture(new Rect(resting.x, resting.y + 1, resting.width, resting.height), Texture2D.whiteTexture);
            GUI.color = ColorClearBarTint(color, false, opacity);
            PaletteGui.Fill(resting, PaletteCategory.ColorBars);
        }

        private static void DrawPoweredColorClearBar(EnemyColor color, Rect level, float opacity, float beatPosition, int slot)
        {
            float pulse = ColorClearBarMusicLevel(beatPosition, slot);
            var tint = ColorClearBarTint(color, true, opacity);
            opacity *= GamePalette.Opacity(PaletteCategory.ColorBars);
            var glow = tint;
            glow.a = .14f * opacity * Mathf.Lerp(.55f, 1, pulse);
            GUI.color = glow;
            GUI.DrawTexture(Expanded(level, 8, 7), Texture2D.whiteTexture);
            glow.a *= .65f;
            GUI.color = glow;
            GUI.DrawTexture(Expanded(level, 4, 4), Texture2D.whiteTexture);
            GUI.color = tint;
            PaletteGui.Fill(level, PaletteCategory.ColorBars);
            var shine = Color.Lerp(tint, GamePalette.ApplyFlicker(Color.white, PaletteCategory.ColorBars), .65f);
            shine.a = .35f * opacity;
            GUI.color = shine;
            GUI.DrawTexture(new Rect(level.x, level.y, level.width, Mathf.Min(3, level.height * .28f)), Texture2D.whiteTexture);
        }

        private Texture2D celebrationBarShaftTexture;
        private void DrawCelebrationBarLightShaft(Camera camera, EnemyColor color, Rect resting, float opacity, float illumination)
        {
            if (Player == null || illumination <= 0) return;
            // Stable actor bounds exclude the hop, flip, and squash of the artwork.
            var bounds = CharacterVisuals.Ensure(Player.gameObject).HitBounds;
            float height = Mathf.Abs(camera.WorldToScreenPoint(bounds.max).y -
                camera.WorldToScreenPoint(bounds.min).y) / GuiScale * 2 * ClearCelebration.ShaftExtensionFor(color);
            if (celebrationBarShaftTexture == null)
            {
                const int size = 32;
                celebrationBarShaftTexture = new Texture2D(size, size, TextureFormat.RGBA32, false, true) {
                    name = "Celebration bar light shaft", hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
                };
                var pixels = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float topFade = 1 - Mathf.SmoothStep(0, 1, ((float)y / (size - 1) - .35f) / .65f);
                    pixels[y * size + x] = new Color(1, 1, 1, topFade);
                }
                celebrationBarShaftTexture.SetPixels(pixels);
                celebrationBarShaftTexture.Apply(false, true);
            }
            opacity *= GamePalette.Opacity(PaletteCategory.ColorBars);
            var light = Color.Lerp(GamePalette.Get(color, PaletteCategory.ColorBars), Color.white, .25f);
            light.a = .6f * opacity * Mathf.Lerp(.35f, 1, illumination);
            GUI.color = light;
            GUI.DrawTexture(new Rect(resting.x + resting.width * .05f, resting.y - height, resting.width * .9f, height), celebrationBarShaftTexture);
        }

        private static void DrawCelebrationBarIllumination(EnemyColor color, Rect rect, float opacity, float illumination)
        {
            opacity *= GamePalette.Opacity(PaletteCategory.ColorBars);
            var light = Color.Lerp(GamePalette.Get(color, PaletteCategory.ColorBars), Color.white, .55f);
            light.a = .25f * opacity * illumination;
            GUI.color = light;
            GUI.DrawTexture(Expanded(rect, 10, 9), Texture2D.whiteTexture);
            light.a = .38f * opacity * illumination;
            GUI.color = light;
            GUI.DrawTexture(Expanded(rect, 4, 4), Texture2D.whiteTexture);
            light.a = .65f * opacity * illumination;
            GUI.color = light;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(1, 1, 1, .85f * opacity * illumination);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, Mathf.Min(3, rect.height * .28f)), Texture2D.whiteTexture);
        }

        private static void DrawCelebrationBarOutline(Rect rect, float opacity, float illumination)
        {
            opacity *= GamePalette.Opacity(PaletteCategory.ColorBars);
            GUI.color = new Color(1, 1, 1, opacity * illumination);
            GUI.DrawTexture(new Rect(rect.x - 2, rect.y - 2, rect.width + 4, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x - 2, rect.yMax, rect.width + 4, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x - 2, rect.y, 2, rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax, rect.y, 2, rect.height), Texture2D.whiteTexture);
        }

        private static void DrawPoweringDownColorClearBar(EnemyColor color, Rect rect, float opacity, float progress)
        {
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress));
            float fade = 1 - t;
            var tint = ColorClearBarPowerDownTint(color, progress, opacity);
            var shadow = ColorClearBarTint(color, false, opacity);
            opacity *= GamePalette.Opacity(PaletteCategory.ColorBars);
            shadow.a *= .5f * t;
            GUI.color = shadow;
            GUI.DrawTexture(new Rect(rect.x, rect.y + 1, rect.width, rect.height), Texture2D.whiteTexture);
            var glow = tint;
            glow.a = .16f * opacity * fade;
            GUI.color = glow;
            GUI.DrawTexture(Expanded(rect, 6 * fade, 6 * fade), Texture2D.whiteTexture);
            glow.a *= .45f;
            GUI.color = glow;
            GUI.DrawTexture(Expanded(rect, 3 * fade, 3 * fade), Texture2D.whiteTexture);
            GUI.color = tint;
            PaletteGui.Fill(rect, PaletteCategory.ColorBars);
            var shine = Color.Lerp(tint, GamePalette.ApplyFlicker(Color.white, PaletteCategory.ColorBars), .45f * fade);
            shine.a = .22f * opacity * fade;
            GUI.color = shine;
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, Mathf.Min(3, rect.height * .22f)), Texture2D.whiteTexture);
        }

        private static Rect Expanded(Rect rect, float x, float y) =>
            new Rect(rect.x - x, rect.y - y, rect.width + x * 2, rect.height + y * 2);

        private void DrawCombo(HeaderLayout header, float opacity, float beat)
        {
            var style = GameplayTextStyle(header.ComboFontSize, TextAnchor.MiddleCenter);
            var color = ComboColor;
            string text = ComboText;
            // Keep the live counter in front of both traveling effects. A lost
            // multiplier departs from the center while the counter already reads x1.
            if (comboMilestoneMultiplier > 1 && comboMilestoneElapsed < ComboMilestoneAnimationSeconds)
            {
                var rect = ComboMultiplierDisplayRect(header.Combo, GuiWidth, GuiHeight, comboMilestoneElapsed);
                float scale = rect.height / header.Combo.height;
                var enlarged = new GUIStyle(style) { fontSize = Mathf.RoundToInt(style.fontSize * scale) };
                DrawGameplayText(rect, text, enlarged, color, opacity, beat);
            }
            if (ComboBreak.Active)
            {
                var matrix = GUI.matrix;
                var travel = ComboBreak.DisplayRect(header.Combo, GuiWidth, GuiHeight);
                GUI.matrix = matrix * Matrix4x4.Translate(GamePalette.ShakePixels(PaletteCategory.Text));
                GUIUtility.ScaleAroundPivot(GamePalette.SquashScale(PaletteCategory.Text) * GameplayTextPulseScale(beat), travel.center);
                ComboBreak.Draw(header.Combo, style, opacity, GuiWidth, GuiHeight, color, MagicTextGrowthScale);
                GUI.matrix = matrix;
            }

            var caption = color;
            caption.a *= opacity;
            GUI.color = new Color(0, 0, 0, caption.a);
            var box = PaletteGui.Shift(header.ComboBox, PaletteCategory.Text);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            MainMenu.DrawThinRect(box, Mathf.Max(1, Mathf.Round(header.ComboFontSize / 12f)), caption, PaletteCategory.Text);
            GUI.DrawTexture(PaletteGui.Shift(header.ComboLabel, PaletteCategory.Text), Texture2D.whiteTexture);
            GUI.color = caption;
            PaletteGui.Label(header.ComboLabel, "COMBO", GameplayTextStyle(header.ComboLabelFontSize, TextAnchor.MiddleCenter));
            DrawGameplayText(header.Combo, text, style, color, opacity, beat);
        }

    }
}
