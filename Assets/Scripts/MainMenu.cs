using UnityEngine;

namespace CandyCruisers
{
    public sealed class MainMenu
    {
        private readonly GameSession session;

        internal MainMenu(GameSession session) => this.session = session;

        private PlayerMovement Player => session.Player;
        private GameplayMusicPlayer Music => session.MusicPlayer;
        private Font ComboFont => session.ComboFont;
        private static bool MobileMenuActive => GameSession.MobileMenuActive;
        private static float GuiScale => GameSession.GuiScale;
        private static float GuiWidth => GameSession.GuiWidth;
        private static float GuiHeight => GameSession.GuiHeight;

        private string menuLevelDigits = "";
        public const float MenuArrivalSeconds = 1.2f;
        public const float MenuTakeoffSeconds = .32f;
        public bool Arriving { get; private set; }
        public float ArrivalProgress => Mathf.Clamp01(menuArrivalElapsed / MenuArrivalSeconds);
        public float ArrivalFadeProgress => MenuArrivalFadeProgressFor(menuArrivalElapsed);
        public float ArrivalJumpProgress => MenuArrivalJumpProgressFor(menuArrivalElapsed);
        public float TitleIntroElapsed => menuTitleElapsed;
        public const string MenuIntroSeenKey = "CandyCruisers.MenuIntro.Seen";
        public bool FirstLaunchIntro { get; private set; }
        public MenuIntroAnimation.Entrance Entrance { get; private set; }
        private bool menuIntroRecorded;
        private float menuArrivalElapsed;
        private float menuTitleElapsed;
        private float menuEyeDelayElapsed;
        private float menuEyeDelaySeconds;
        private bool menuEyeDelayStarted;
        private readonly MenuGazeAnimation menuGaze = new MenuGazeAnimation();
        private Rect menuDeparture;
        private FleetPlan menuOpeningFleet;
        private float menuDepartureBeat;
        public float GameplayOpacity => session.State != GameSession.RunState.MainMenu ? 1 : Arriving ?
            Mathf.SmoothStep(0, 1, ArrivalFadeProgress) : 0;
        public bool EyeTrackingReady => !Arriving && menuTitleElapsed >= MenuWordIntroDuration &&
            menuEyeDelayStarted && menuEyeDelayElapsed >= menuEyeDelaySeconds;

        public void SetEntrancePreview(MenuIntroAnimation.Entrance entrance)
        {
            if (!session.PresentationPreview || entrance < MenuIntroAnimation.Entrance.FlipRight ||
                entrance > MenuIntroAnimation.Entrance.TractorBeam) return;
            Entrance = entrance;
            menuTitleElapsed = menuArrivalElapsed = 0;
            menuEyeDelayElapsed = menuEyeDelaySeconds = 0;
            menuEyeDelayStarted = false;
            menuGaze.Reset();
            if (Arriving) SetMenuPlayerRendering(true);
            Arriving = false;
            menuOpeningFleet = null;
            menuDeparture = default;
        }
        public void BeginArrival()
        {
            if (session.State != GameSession.RunState.MainMenu || Arriving) return;
            if (FirstLaunchIntro && menuTitleElapsed < MenuWordIntroDuration) return;
            if (!session.PrepareMenuOpeningFleet(out menuOpeningFleet)) return;
            menuDepartureBeat = Music != null ? Music.BeatPosition : 0;
            SetMenuPlayerRendering(false);
            menuTitleElapsed = MenuWordIntroDuration;
            Arriving = true;
            menuArrivalElapsed = 0;
            // Screen dimensions outside a drawing event can describe a different editor view.
            // Capture the departure on the first draw in the actual menu canvas instead.
            menuDeparture = default;
            Player?.Input.CancelPointer();
        }

        private void SkipMainMenuIntro()
        {
            if (!Arriving && menuTitleElapsed < MenuWordIntroDuration)
            {
                if (FirstLaunchIntro) return;
                menuTitleElapsed = MenuWordIntroDuration;
                Player?.Input.CancelPointer();
            }
        }
        internal void Initialize()
        {
            menuTitleElapsed = 0;
            menuEyeDelayElapsed = menuEyeDelaySeconds = 0;
            menuEyeDelayStarted = false;
            menuGaze.Reset();
            FirstLaunchIntro = !session.PresentationPreview && PlayerPrefs.GetInt(MenuIntroSeenKey, 0) == 0;
            Entrance = FirstLaunchIntro ? MenuIntroAnimation.Entrance.TractorBeam :
                (MenuIntroAnimation.Entrance)Random.Range(0, 3);
        }

        internal void ResetLevelDigits() => menuLevelDigits = "";

        internal FleetPlan OpeningFleet => menuOpeningFleet;

        internal void FinishArrival()
        {
            Arriving = false;
            menuOpeningFleet = null;
            SetMenuPlayerRendering(true);
        }

        internal void RestorePlayerRendering()
        {
            if (Arriving) SetMenuPlayerRendering(true);
        }

        private void SetMenuPlayerRendering(bool visible)
        {
            if (Player == null) return;
            foreach (var piece in CharacterVisuals.Ensure(Player.gameObject).Root.GetComponentsInChildren<SpriteRenderer>(true))
                piece.forceRenderingOff = !visible;
        }

        public bool LevelSelectVisible => MainMenuLevelSelectVisibleFor(GameSession.HighestReachedLevel,
            menuTitleElapsed, Arriving);

        public static bool MainMenuLevelSelectVisibleFor(int highestReachedLevel, float introElapsed, bool arriving) =>
            !arriving && introElapsed >= MenuWordIntroDuration;

        internal bool HandleKey(KeyCode key)
        {
            if (session.State != GameSession.RunState.MainMenu) return false;
            if (HandleMenuLevelDigit(key)) return true;
            if ((key == KeyCode.Space || key == KeyCode.Return || key == KeyCode.KeypadEnter))
            {
                if (LevelSelectVisible) BeginArrival();
                else SkipMainMenuIntro();
                return true;
            }
            if (LevelSelectVisible &&
                (key == KeyCode.LeftArrow || key == KeyCode.RightArrow))
            {
                menuLevelDigits = "";
                session.SetSelectableStartLevel(session.StartLevel + (key == KeyCode.LeftArrow ? -1 : 1));
                return true;
            }
            return false;
        }

        private bool HandleMenuLevelDigit(KeyCode key)
        {
            if (session.State != GameSession.RunState.MainMenu || !LevelSelectVisible) return false;
            int digit = MenuDigit(key);
            if (digit < 0) return false;
            if (menuLevelDigits.Length >= 2) menuLevelDigits = "";
            menuLevelDigits += digit.ToString();
            session.SetSelectableStartLevel(RunProgress.MenuLevelFromNumber(int.Parse(menuLevelDigits)));
            return true;
        }

        private static int MenuDigit(KeyCode key)
        {
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return (int)key - (int)KeyCode.Alpha0;
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return (int)key - (int)KeyCode.Keypad0;
            return -1;
        }

        public bool ActivateTouch(Vector2 point, Vector2 screen, bool mobile)
        {
            float scale = GameSession.GuiScaleFor(mobile, screen.x, screen.y);
            point = GameSession.MenuPointFromScreen(point, screen, mobile);
            if (!LevelSelectVisible)
                SkipMainMenuIntro();
            else if (MainMenuStartButtonRect(screen.x / scale, screen.y / scale, mobile).Contains(point))
                BeginArrival();
            else
                TryActivateMainMenuLevelSelect(point, screen.x / scale, screen.y / scale, mobile);
            return true;
        }

        private bool TryActivateMainMenuLevelSelect(Vector2 point, float width, float height, bool mobile)
        {
            if (!LevelSelectVisible) return false;
            var row = MainMenuLevelSelectRect(width, height, mobile);
            if (MainMenuLevelSelectLeftButtonRect(row).Contains(point))
            {
                menuLevelDigits = "";
                session.SetSelectableStartLevel(session.StartLevel - 1);
                return true;
            }
            if (MainMenuLevelSelectRightButtonRect(row).Contains(point))
            {
                menuLevelDigits = "";
                session.SetSelectableStartLevel(session.StartLevel + 1);
                return true;
            }
            // Gaps and the number belong to the selector.
            return MainMenuLevelSelectTouchRect(row, mobile).Contains(point);
        }

        internal void Tick(float seconds)
        {
            float elapsed = Mathf.Max(0, seconds);
            if (Arriving)
            {
                menuGaze.Tick(elapsed, null);
                menuArrivalElapsed += elapsed;
                if (ArrivalProgress >= 1)
                {
                    float overshoot = menuArrivalElapsed - MenuArrivalSeconds;
                    session.StartRun();
                    if (Player != null) CharacterVisuals.Ensure(Player.gameObject).BeginLanding(overshoot);
                }
            }
            else
            {
                float previousTitleElapsed = menuTitleElapsed;
                menuTitleElapsed = Mathf.Min(MenuWordIntroDuration, menuTitleElapsed + elapsed);
                float afterIntro = Mathf.Max(0, elapsed -
                    Mathf.Max(0, MenuWordIntroDuration - previousTitleElapsed));
                if (menuTitleElapsed >= MenuWordIntroDuration)
                {
                    TickMenuEyeTrackingDelay(afterIntro);
                    menuGaze.Tick(afterIntro, EyeTrackingReady && !MobileMenuActive && Input.mousePresent ?
                        MenuEyeTarget(MenuPlayerRect()) : null);
                }
                if (FirstLaunchIntro && !menuIntroRecorded && !session.PresentationPreview && menuTitleElapsed >= MenuWordIntroDuration)
                {
                    PlayerPrefs.SetInt(MenuIntroSeenKey, 1);
                    PlayerPrefs.Save();
                    menuIntroRecorded = true;
                }
            }
        }

        public const int MainMenuTitleFontSize = 144;
        public const int MainMenuSubtitleFontSize = 64;
        public const float MainMenuTitleCharacterSpacing = 2.5f;
        public const float MainMenuTitleLineGapMultiplier = .4f;
        public const string MainMenuTitle = "BASS\nINVADERS";
        public const string MainMenuSubtitle = "THE RHYTHM IS\nOUT THERE";
        private static readonly string[] MainMenuTitleWords = { "BASS", "INVADERS" };
        private static readonly string[] MainMenuSubtitleWords = { "THE", "RHYTHM", "IS", "OUT", "THERE" };
        private static readonly Color[] MenuSubtitleBeatPalette = {
            new Color(.015f, .45f, 1f), new Color(1f, .025f, .04f), new Color(1f, .62f, .01f),
            new Color(.015f, 1f, .04f), new Color(.5f, .015f, 1f)
        };
        public static int MainMenuAnimatedWordCount => MainMenuTitleWords.Length + MainMenuSubtitleWords.Length;
        public static float MenuWordIntroDuration => MenuIntroAnimation.Duration;
        public static int FitMainMenuTitle(GUIStyle style, Rect rect)
        {
            var content = new GUIContent(MainMenuTitle);
            while (style.fontSize > 20 &&
                (Mathf.Max(MainMenuTitleWordWidth("BASS", style), MainMenuTitleWordWidth("INVADERS", style)) > rect.width ||
                    style.CalcHeight(content, rect.width) > rect.height))
                style.fontSize--;
            return style.fontSize;
        }

        public static int FitMainMenuSubtitle(GUIStyle style, Rect rect) => GameSession.FitTextToRect(style, rect, MainMenuSubtitle);

        public static float MainMenuWordRevealProgress(int wordIndex, float elapsed)
        {
            if (wordIndex < 0 || wordIndex >= MainMenuAnimatedWordCount) return 0;
            return wordIndex < MainMenuTitleWords.Length ? 1 : MenuIntroAnimation.SubtitleProgress(elapsed);
        }

        public static Color MainMenuSubtitleBeatColor(float beatPosition, float opacity = 1) =>
            GamePalette.Tint(RawSubtitleBeatColor(beatPosition, opacity), PaletteCategory.Text);

        private static Color RawSubtitleBeatColor(float beatPosition, float opacity)
        {
            var color = MainMenuPaletteColor(beatPosition, opacity);
            color = Color.Lerp(color, Color.white, .35f * GameplayMusicPlayer.BeatPulse(beatPosition));
            color.a = Mathf.Clamp01(opacity);
            return color;
        }

        public static Color MainMenuCharacterColor(float beatPosition, float opacity = 1) =>
            GamePalette.Tint(MainMenuPaletteColor(beatPosition, opacity), PaletteCategory.Menu);

        private static Color MainMenuPaletteColor(float beatPosition, float opacity)
        {
            var color = MenuSubtitleBeatPalette[PositiveModulo(Mathf.FloorToInt(beatPosition), MenuSubtitleBeatPalette.Length)];
            color.a = Mathf.Clamp01(opacity);
            return color;
        }

        private static int PositiveModulo(int value, int divisor)
        {
            int result = value % divisor;
            return result < 0 ? result + divisor : result;
        }
        public static Rect MinimalTitleRect(float width, float height, float pulse)
        {
            float scale = 1 + .075f * Mathf.Clamp01(pulse);
            float w = Mathf.Min(1280, Mathf.Min(width - 40, (width - 16) / 1.075f)) * scale;
            float lineHeight = Mathf.Min(144, height * (height < 420 ? .15f : .22f)) * scale;
            float center = height * (height < 420 ? .28f : height < 700 ? .36f : .4f);
            return new Rect((width - w) / 2, center - lineHeight, w, lineHeight * 2);
        }

        public static float MenuArrivalJumpProgressFor(float elapsed) =>
            Mathf.Clamp01(elapsed / MenuTakeoffSeconds);

        public static float MenuArrivalFadeProgressFor(float elapsed) =>
            Mathf.Clamp01((elapsed - MenuTakeoffSeconds) / Mathf.Max(.0001f, MenuArrivalSeconds - MenuTakeoffSeconds));

        public static float MenuJumpVerticalScale(float progress) =>
            PlayerLifeIcons.LossVerticalScale(Mathf.Lerp(0, PlayerLifeIcons.ApexProgress, Mathf.Clamp01(progress)));

        public static Rect MenuJumpRect(Rect resting, float progress)
        {
            float t = Mathf.Clamp01(progress);
            float scale = MenuJumpVerticalScale(t);
            float lift = resting.height * .62f * Mathf.SmoothStep(0, 1, t);
            var size = new Vector2(resting.width / Mathf.Sqrt(scale), resting.height * scale);
            float bottom = resting.yMax - lift;
            return new Rect(resting.center.x - size.x / 2, bottom - size.y, size.x, size.y);
        }

        private Rect PulsingTitleRect => MinimalTitleRect(GuiWidth, GuiHeight,
            Music != null ? GameplayMusicPlayer.BeatPulse(Music.BeatPosition) : 0);

        public const float MainMenuSubtitleGapMultiplier = .2f;
        private static Vector2 cachedSubtitleCanvas;
        private static Rect cachedSubtitleRect;

        public static Rect MinimalSubtitleRect(float width, float height)
        {
            var canvas = new Vector2(width, height);
            if (cachedSubtitleCanvas == canvas && cachedSubtitleRect.width > 0) return cachedSubtitleRect;
            var title = MinimalTitleRect(width, height, 0);
            var subtitle = new Rect(title.x, title.yMax + 6, title.width,
                Mathf.Min(68, height * (height < 420 ? .075f : .1f)) * 2);
            var titleStyle = new GUIStyle { font = Resources.Load<Font>("Fonts/Bungee-Regular"),
                fontSize = MainMenuTitleFontSize, alignment = TextAnchor.MiddleCenter,
                wordWrap = false, padding = new RectOffset() };
            FitMainMenuTitle(titleStyle, title);
            var subtitleStyle = new GUIStyle(titleStyle) { fontSize = MainMenuSubtitleFontSize };
            FitMainMenuSubtitle(subtitleStyle, subtitle);
            float titleBottom = MenuBacklight.TextInkBounds("INVADERS",
                MainMenuTitleTextRowRect(title, 1, titleStyle), titleStyle).yMax;
            float subtitleTop = MenuBacklight.TextInkBounds("THE RHYTHM IS",
                MainMenuTextRowRect(subtitle, 0), subtitleStyle).yMin;
            // Reduce the visible letter-to-letter gap, including padding inside both text rows.
            subtitle.y -= Mathf.Max(0, subtitleTop - titleBottom) * (1 - MainMenuSubtitleGapMultiplier);
            cachedSubtitleCanvas = canvas;
            cachedSubtitleRect = subtitle;
            return subtitle;
        }

        public static Rect MainMenuLevelSelectRect(float width, float height, bool mobile = false)
        {
            var subtitle = MinimalSubtitleRect(width, height);
            float size = mobile ? Mathf.Clamp(Mathf.Min(width * .11f, height * .08f), 44, 72) : height < 520 ? 30 : height < 720 ? 34 : 40;
            float rowWidth = Mathf.Min(width - 72, Mathf.Max(size * 3.8f, size * 2 + 86));
            float y = Mathf.Min(height - size - 34, subtitle.yMax + (height < 520 ? 12 : 20));
            y = Mathf.Max(subtitle.yMax + 8, y);
            return new Rect((width - rowWidth) / 2, y, rowWidth, size);
        }

        public static Rect MainMenuStartButtonRect(float width, float height, bool mobile = false)
        {
            var row = MainMenuLevelSelectRect(width, height, mobile);
            float gap = mobile ? 16 : 12;
            return new Rect(row.x, row.yMax + gap, row.width, row.height);
        }

        public static Rect MainMenuLevelSelectLeftButtonRect(Rect row) =>
            new Rect(row.x, row.y, row.height, row.height);

        public static Rect MainMenuLevelSelectRightButtonRect(Rect row) =>
            new Rect(row.xMax - row.height, row.y, row.height, row.height);

        public static Rect MainMenuLevelSelectTouchRect(Rect row, bool mobile)
        {
            float padding = mobile ? 12 : 0;
            return new Rect(row.x - padding, row.y - padding, row.width + padding * 2, row.height + padding * 2);
        }

        public static Rect MainMenuLevelSelectValueRect(Rect row)
        {
            float gap = Mathf.Max(8, row.height * .35f);
            return new Rect(row.x + row.height + gap, row.y, row.width - row.height * 2 - gap * 2, row.height);
        }

        private GUIStyle MenuTitleStyle(Rect rect)
        {
            var style = new GUIStyle { font = ComboFont, fontSize = MainMenuTitleFontSize,
                alignment = TextAnchor.MiddleCenter, wordWrap = false, padding = new RectOffset() };
            style.normal.textColor = Color.white;
            FitMainMenuTitle(style, MinimalTitleRect(GuiWidth, GuiHeight, 0));
            style.fontSize = Mathf.RoundToInt(style.fontSize * rect.height / MinimalTitleRect(GuiWidth, GuiHeight, 0).height);
            return style;
        }

        private Rect MenuPlayerRect(Matrix4x4? titleTransform = null)
        {
            var title = PulsingTitleRect;
            var style = MenuTitleStyle(title);
            // Bungee's capital ink sits above the line center; the feet follow that same pulsing edge.
            float top = MainMenuTitleTextRowRect(title, 0, style).center.y - style.fontSize * .36f;
            var size = GameplayPlayerRect().size;
            if (titleTransform.HasValue)
            {
                top = titleTransform.Value.MultiplyPoint3x4(new Vector3(title.center.x, top)).y;
                size = Vector2.Scale(size, GamePalette.SquashScale(PaletteCategory.Menu));
            }
            return PerchedPlayerRect(title.center.x, top, size);
        }

        public static Rect PerchedPlayerRect(float centerX, float top, Vector2 gameplaySize) =>
            new Rect(centerX - gameplaySize.x / 2, top - gameplaySize.y, gameplaySize.x, gameplaySize.y);

        private Rect GameplayPlayerRect()
        {
            if (Player == null || Camera.main == null) return default;
            var body = CharacterVisuals.Ensure(Player.gameObject).Body;
            if (body == null) return default;
            var lo = Camera.main.WorldToViewportPoint(body.bounds.min);
            var hi = Camera.main.WorldToViewportPoint(body.bounds.max);
            return new Rect(lo.x * GuiWidth, (1 - hi.y) * GuiHeight,
                (hi.x - lo.x) * GuiWidth, (hi.y - lo.y) * GuiHeight);
        }

        internal void Draw()
        {
            var previous = GUI.color;
            float fade = Arriving ? ArrivalFadeProgress : 0;
            GUI.color = GamePalette.Tint(new Color(0, 0, 0, 1 - GameplayOpacity), PaletteCategory.Menu);
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            if (Arriving)
            {
                session.Hud.Draw(GameplayOpacity, GameplayOpacity);
            }
            var title = MenuIntroAnimation.TitleRect(PulsingTitleRect, GuiWidth, menuTitleElapsed);
            float opacity = 1 - Mathf.SmoothStep(0, 1, fade * 1.8f);
            var titleStyle = MenuTitleStyle(title);
            var subtitleRect = MinimalSubtitleRect(GuiWidth, GuiHeight);
            var subtitle = new GUIStyle(titleStyle) { fontSize = MainMenuSubtitleFontSize };
            FitMainMenuSubtitle(subtitle, subtitleRect);
            float reveal = MenuIntroAnimation.SubtitleProgress(menuTitleElapsed);
            var subtitleTransform = MenuIntroAnimation.SubtitleTransform(subtitleRect, menuTitleElapsed);
            var titleTransform = Matrix4x4.identity;
            var textScale = GamePalette.SquashScale(PaletteCategory.Text);
            if (textScale != Vector2.one)
            {
                // Grow away from the gap between title and subtitle. Leave room for the perched character.
                float top = MainMenuTitleTextRowRect(title, 0, titleStyle).center.y - titleStyle.fontSize * .36f;
                float bottom = MainMenuTitleTextRowRect(title, 1, titleStyle).center.y + titleStyle.fontSize * .36f;
                float perch = GameplayPlayerRect().height * GamePalette.SquashScale(PaletteCategory.Menu).y;
                textScale.x = Mathf.Min(textScale.x, Mathf.Max(1, (GuiWidth - 16) / Mathf.Max(1, title.width)));
                textScale.y = Mathf.Min(textScale.y, Mathf.Max(1, (bottom - perch) / Mathf.Max(1, bottom - top)));
                titleTransform = PaletteGui.Transform(new Vector2(title.center.x, bottom), textScale);
                var subtitleTop = new Vector2(subtitleRect.center.x, MainMenuTextRowRect(subtitleRect, 0).center.y - subtitle.fontSize * .36f);
                subtitleTransform *= PaletteGui.Transform(subtitleTop, textScale);
            }
            var art = Player != null ? CharacterVisuals.Ensure(Player.gameObject) : null;
            float beat = Music != null ? Music.BeatPosition : 0;
            var landing = art != null ? MenuPlayerRect(titleTransform) : default;
            var character = art != null ? MenuCharacterPose(art, landing) : default;
            // Compute the perch before adding either translation. Even when the text and
            // character share a shake channel, the character should travel only once.
            var textShift = GamePalette.ShakePixels(PaletteCategory.Text);
            if (textShift != Vector2.zero)
            {
                var translation = Matrix4x4.Translate(textShift);
                titleTransform = translation * titleTransform;
                subtitleTransform = translation * subtitleTransform;
            }
            var menuShift = GamePalette.ShakePixels(PaletteCategory.Menu) * (1 - fade);
            var characterTransform = Matrix4x4.Translate(menuShift) * character.Transform;
            // The light, controls and lettering share a beat but have independent adjustments.
            var pulse = RawSubtitleBeatColor(beat, 1);
            var lightColor = GamePalette.Tint(pulse, PaletteCategory.Menu);
            var subtitleColor = GamePalette.Tint(pulse, PaletteCategory.Text);
            var titleColor = GamePalette.Tint(Color.white, PaletteCategory.Text);
            float lightOpacity = opacity * MainMenuWordRevealProgress(MainMenuTitleWords.Length, menuTitleElapsed);
            if (Event.current.type == EventType.Repaint && lightOpacity > 0)
            {
                MenuBacklight.Begin(new Vector2(GuiWidth, GuiHeight));
                int shadowWord = 0;
                DrawAnimatedMenuWords(MainMenuTitleWords, title, titleStyle, menuTitleElapsed, 1, titleColor,
                    ref shadowWord, titleTransform);
                if (art != null && character.Visible)
                {
                    foreach (var piece in art.Root.GetComponentsInChildren<SpriteRenderer>())
                        if (piece.enabled && piece.sprite != null)
                            MenuBacklight.Sprite(piece.sprite, MenuPieceRect(piece.bounds, art.Body.bounds, character.Body), characterTransform);
                }
                var upperInk = MenuBacklight.TextInkBounds("THE RHYTHM IS", MainMenuTextRowRect(subtitleRect, 0), subtitle);
                var lowerInk = MenuBacklight.TextInkBounds("OUT THERE", MainMenuTextRowRect(subtitleRect, 1), subtitle);
                float basePadding = MenuBacklight.TextInkBounds("H", MainMenuTextRowRect(subtitleRect, 1), subtitle).width * .5f;
                var sourceRect = Rect.MinMaxRect(lowerInk.xMin - basePadding, upperInk.yMin,
                    lowerInk.xMax + basePadding, lowerInk.yMax);
                MenuBacklight.End(MenuIntroAnimation.TransformRect(sourceRect, subtitleTransform), lightColor, beat, lightOpacity, reveal);
            }
            int wordIndex = 0;
            GUI.color = Color.white;
            var previousMatrix = GUI.matrix;
            GUI.matrix = previousMatrix * titleTransform;
            DrawAnimatedMenuWords(MainMenuTitleWords, title, titleStyle, menuTitleElapsed, opacity, titleColor,
                ref wordIndex);
            // A fully edge-on subtitle has a singular transform; it is invisible at that point.
            GUI.matrix = reveal > .001f ? previousMatrix * subtitleTransform : previousMatrix;
            // The colored glow remains bright around the darkened letter faces.
            float bloom = GamePalette.Bloom(PaletteCategory.Text);
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                var glowRect = subtitleRect;
                glowRect.position += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (3.5f + bloom);
                int glowWord = MainMenuTitleWords.Length;
                DrawAnimatedMenuWords(MainMenuSubtitleWords, glowRect, subtitle, menuTitleElapsed,
                    opacity * (.08f + .08f * bloom) * MenuBacklight.Intensity(beat), subtitleColor, ref glowWord);
            }
            // A fine white keyline separates the solid letter faces from their own light.
            for (int i = 0; i < 8; i++)
            {
                float angle = i * Mathf.PI / 4;
                var outlineRect = subtitleRect;
                outlineRect.position += new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                int outlineWord = MainMenuTitleWords.Length;
                DrawAnimatedMenuWords(MainMenuSubtitleWords, outlineRect, subtitle, menuTitleElapsed,
                    opacity * .8f, titleColor, ref outlineWord);
            }
            DrawAnimatedMenuWords(MainMenuSubtitleWords, subtitleRect, subtitle, menuTitleElapsed, opacity,
                GamePalette.Tint(new Color(pulse.r * .2f, pulse.g * .2f, pulse.b * .2f), PaletteCategory.Text), ref wordIndex);
            GUI.matrix = previousMatrix;
            DrawMainMenuLevelSelect(lightColor, subtitleColor, titleColor, opacity);
            if (art != null && character.Visible)
            {
                GUI.matrix = previousMatrix * characterTransform;
                DrawMenuCharacter(art, character.Body, menuGaze,
                    MenuEntranceForwardGazeFor(menuTitleElapsed, Arriving), Arriving ?
                        Color.Lerp(MainMenuCharacterColor(menuDepartureBeat), Player.Combat.DisplayColor, Mathf.SmoothStep(0, 1, ArrivalJumpProgress)) :
                        MainMenuCharacterColor(beat));
                GUI.matrix = previousMatrix;
                if (!Arriving && Entrance == MenuIntroAnimation.Entrance.TractorBeam)
                {
                    landing.position += menuShift;
                    MenuIntroAnimation.DrawBeam(landing, menuTitleElapsed);
                }
            }
            GUI.color = previous;
        }

        private void DrawMainMenuLevelSelect(Color color, Color levelColor, Color startColor, float opacity)
        {
            if (!LevelSelectVisible && !Arriving) return;
            var row = MainMenuLevelSelectRect(GuiWidth, GuiHeight, MobileMenuActive);
            color.a *= opacity;
            levelColor.a *= opacity;
            startColor.a *= opacity;
            float thickness = Mathf.Max(1, Mathf.Round(row.height * .05f));
            DrawLevelSelectArrow(MainMenuLevelSelectLeftButtonRect(row), true, color, thickness);
            DrawLevelSelectArrow(MainMenuLevelSelectRightButtonRect(row), false, color, thickness);
            var value = MainMenuLevelSelectValueRect(row);
            var style = new GUIStyle
            {
                font = ComboFont,
                fontSize = Mathf.RoundToInt(row.height * .9f),
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Clip,
                padding = new RectOffset()
            };
            style.normal.textColor = levelColor;
            string text = RunProgress.LevelLabel(session.StartLevel);
            var content = new GUIContent(text);
            while (style.fontSize > 12 && style.CalcSize(content).x > value.width) style.fontSize--;
            PaletteGui.Label(value, text, style);
            var start = MainMenuStartButtonRect(GuiWidth, GuiHeight, MobileMenuActive);
            DrawThinRect(GamePalette.SquashRect(start, PaletteCategory.Menu), thickness, color);
            style.fontSize = Mathf.RoundToInt(start.height * .65f);
            style.normal.textColor = startColor;
            PaletteGui.Label(start, "START", style);
        }

        private static void DrawLevelSelectArrow(Rect rect, bool left, Color color, float thickness)
        {
            rect = GamePalette.SquashRect(rect, PaletteCategory.Menu);
            DrawThinRect(rect, thickness, color);
            float back = left ? rect.xMax - rect.width * .34f : rect.x + rect.width * .34f;
            float tip = left ? rect.x + rect.width * .36f : rect.xMax - rect.width * .36f;
            var upper = new Vector2(back, rect.y + rect.height * .28f);
            var middle = new Vector2(tip, rect.center.y);
            var lower = new Vector2(back, rect.yMax - rect.height * .28f);
            GameSession.DrawThinLine(upper, middle, thickness, color, PaletteCategory.Menu);
            GameSession.DrawThinLine(middle, lower, thickness, color, PaletteCategory.Menu);
        }

        internal static void DrawThinRect(Rect rect, float thickness, Color color, PaletteCategory category = PaletteCategory.Menu)
        {
            var previous = GUI.color;
            GUI.color = color;
            PaletteGui.Fill(new Rect(rect.x, rect.y, rect.width, thickness), category);
            PaletteGui.Fill(new Rect(rect.x, rect.yMax - thickness, rect.width, thickness), category);
            PaletteGui.Fill(new Rect(rect.x, rect.y, thickness, rect.height), category);
            PaletteGui.Fill(new Rect(rect.xMax - thickness, rect.y, thickness, rect.height), category);
            GUI.color = previous;
        }

        private MenuIntroAnimation.Pose MenuCharacterPose(CharacterVisuals art, Rect target)
        {
            if (Arriving && menuDeparture.width <= 0) menuDeparture = target;
            if (!Arriving) return MenuIntroAnimation.CharacterPose(target, GuiWidth, menuTitleElapsed, Entrance);
            if (Camera.main == null || art.Body == null) return new MenuIntroAnimation.Pose(target);
            float fade = ArrivalFadeProgress;
            var departure = MenuJumpRect(menuDeparture, 1);
            var destination = GameplayPlayerRect();
            float ease = Mathf.SmoothStep(0, 1, fade);
            return new MenuIntroAnimation.Pose(fade <= 0 ? MenuJumpRect(menuDeparture, ArrivalJumpProgress) :
                new Rect(Vector2.Lerp(departure.position, destination.position, ease),
                    Vector2.Lerp(departure.size, destination.size, ease)));
        }

        private Vector2? MenuEyeTarget(Rect characterBody) =>
            MenuEyeTargetFor(MobileMenuActive, Input.mousePresent, Input.mousePosition, GuiScale, GuiHeight,
                characterBody, EyeTrackingReady);

        public static Vector2? MenuEyeTargetFor(bool mobilePlatform, bool mousePresent, Vector2 mousePosition,
            float guiScale, float guiHeight, Rect characterBody, bool trackingReady = true)
        {
            if (!trackingReady || mobilePlatform || !mousePresent) return null;
            var point = mousePosition / Mathf.Max(.0001f, guiScale);
            var target = new Vector2(point.x, guiHeight - point.y);
            return target.y < characterBody.center.y ? target : (Vector2?)null;
        }

        public static bool MenuEntranceForwardGazeFor(float elapsed, bool arriving) =>
            !arriving && elapsed >= MenuIntroAnimation.CharacterStart && elapsed < MenuWordIntroDuration;

        private void TickMenuEyeTrackingDelay(float seconds)
        {
            if (!menuEyeDelayStarted)
            {
                menuEyeDelayStarted = true;
                menuEyeDelaySeconds = Music != null ?
                    Music.SecondsForBeats(GameplayMusicPlayer.BeatsPerMeasure) :
                    GameplayMusicPlayer.BeatsPerMeasure * session.CurrentBeatDuration;
                menuEyeDelaySeconds = Mathf.Max(.0001f, menuEyeDelaySeconds);
            }
            menuEyeDelayElapsed = Mathf.Min(menuEyeDelaySeconds,
                menuEyeDelayElapsed + Mathf.Max(0, seconds));
        }

        public static Rect MainMenuTextRowRect(Rect block, int row) =>
            new Rect(block.x, block.y + row * block.height / 2, block.width, block.height / 2);

        public static Rect MainMenuTitleTextRowRect(Rect block, int row, GUIStyle style)
        {
            float rowHeight = block.height / 2;
            // Bungee's capital ink is .72 of its font size, matching the slime's perch calculation.
            float inkHeight = style.fontSize * .72f;
            // The text and its row height doubled; recover the previous gap before applying .4.
            float gap = Mathf.Max(0, rowHeight - inkHeight) * .5f * MainMenuTitleLineGapMultiplier;
            float center = block.center.y + (row - .5f) * (inkHeight + gap);
            return new Rect(block.x, center - rowHeight / 2, block.width, rowHeight);
        }

        public static float MainMenuTitleCharacterGap(char left, char right, GUIStyle style, float multiplier)
        {
            style.font.RequestCharactersInTexture(new string(new[] { left, right }), style.fontSize, style.fontStyle);
            if (!style.font.GetCharacterInfo(left, out var a, style.fontSize, style.fontStyle) ||
                !style.font.GetCharacterInfo(right, out var b, style.fontSize, style.fontStyle)) return 0;
            return Mathf.Max(0, a.advance - a.maxX + b.minX) * multiplier;
        }

        public static float MainMenuTitleCharacterAdvance(string text, int index, GUIStyle style)
        {
            float advance = style.CalcSize(new GUIContent(text[index].ToString())).x;
            if (index + 1 < text.Length)
                advance += MainMenuTitleCharacterGap(text[index], text[index + 1], style,
                    MainMenuTitleCharacterSpacing - 1);
            return advance;
        }

        public static float MainMenuTitleWordWidth(string text, GUIStyle style)
        {
            float width = 0;
            for (int i = 0; i < text.Length; i++) width += MainMenuTitleCharacterAdvance(text, i, style);
            return width;
        }

        private static void DrawAnimatedMenuWords(string[] words, Rect block, GUIStyle style, float elapsed,
            float opacity, Color color, ref int wordIndex, Matrix4x4? shadow = null)
        {
            if (words == null || words.Length == 0 || opacity <= 0) return;
            int split = words == MainMenuTitleWords ? 1 : 3;
            bool title = words == MainMenuTitleWords;
            DrawAnimatedMenuWordLine(words, 0, split,
                title ? MainMenuTitleTextRowRect(block, 0, style) : MainMenuTextRowRect(block, 0), style,
                elapsed, opacity, color, ref wordIndex, shadow);
            DrawAnimatedMenuWordLine(words, split, words.Length - split,
                title ? MainMenuTitleTextRowRect(block, 1, style) : MainMenuTextRowRect(block, 1), style,
                elapsed, opacity, color, ref wordIndex, shadow);
        }

        private static void DrawAnimatedMenuWordLine(string[] words, int start, int count, Rect lineRect,
            GUIStyle style, float elapsed, float opacity, Color color, ref int wordIndex, Matrix4x4? shadow)
        {
            bool title = words == MainMenuTitleWords;
            float space = style.CalcSize(new GUIContent(" ")).x;
            float total = 0;
            var widths = new float[count];
            for (int i = 0; i < count; i++)
            {
                widths[i] = title ? MainMenuTitleWordWidth(words[start + i], style) :
                    style.CalcSize(new GUIContent(words[start + i])).x;
                total += widths[i];
            }
            total += space * (count - 1);
            float x = lineRect.center.x - total / 2f;
            var wordStyle = new GUIStyle(style);
            opacity *= color.a;
            for (int i = 0; i < count; i++, wordIndex++)
            {
                float progress = MainMenuWordRevealProgress(wordIndex, elapsed);
                if (progress > .001f)
                {
                    color.a = opacity * progress;
                    wordStyle.normal.textColor = color;
                    var wordRect = new Rect(x, lineRect.y, widths[i], lineRect.height);
                    if (title)
                    {
                        float characterX = wordRect.x;
                        var characterStyle = new GUIStyle(wordStyle) { alignment = TextAnchor.MiddleLeft };
                        string text = words[start + i];
                        for (int character = 0; character < text.Length; character++)
                        {
                            string letter = text[character].ToString();
                            var characterRect = new Rect(characterX, wordRect.y,
                                style.CalcSize(new GUIContent(letter)).x, wordRect.height);
                            if (shadow.HasValue) MenuBacklight.Word(letter, characterRect, characterStyle, color.a, shadow);
                            else PaletteGui.PaintLabel(characterRect, letter, characterStyle);
                            characterX += MainMenuTitleCharacterAdvance(text, character, style);
                        }
                    }
                    else if (shadow.HasValue) MenuBacklight.Word(words[start + i], wordRect, wordStyle, color.a, shadow);
                    else GUI.Label(wordRect, words[start + i], wordStyle);
                }
                x += widths[i] + space;
            }
        }

        public static bool IsMenuEyePiece(SpriteRenderer piece)
        {
            if (piece == null) return false;
            var name = piece.name;
            return name == "Pupil" || name.Contains("Pupil");
        }

        public static Rect MenuEyeFollowRect(Rect pupil, Rect eye, Vector2 mousePosition)
            => MenuEyeGazeRect(pupil, eye, Vector2.ClampMagnitude((mousePosition - eye.center) / 180f, 1));

        public static Rect MenuEyeGazeRect(Rect pupil, Rect eye, Vector2 direction)
        {
            var travel = new Vector2(Mathf.Max(0, eye.width - pupil.width),
                Mathf.Max(0, eye.height - pupil.height)) * .4f;
            var offset = Vector2.Scale(Vector2.ClampMagnitude(direction, 1), travel);
            // Center each pupil independently so a forward gaze looks directly at the Player.
            return new Rect(eye.center + offset - pupil.size / 2, pupil.size);
        }

        private static Rect MenuPieceRect(Bounds part, Bounds body, Rect target) =>
            new Rect(target.x + (part.min.x - body.min.x) / body.size.x * target.width,
                target.y + (body.max.y - part.max.y) / body.size.y * target.height,
                part.size.x / body.size.x * target.width, part.size.y / body.size.y * target.height);

        private static void DrawMenuCharacter(CharacterVisuals art, Rect target, MenuGazeAnimation gaze,
            bool forwardGaze, Color bodyColor)
        {
            if (art.Body == null || art.Body.sprite == null) return;
            var bounds = art.Body.bounds;
            var pieces = art.Root.GetComponentsInChildren<SpriteRenderer>();
            System.Array.Sort(pieces, (a, b) => a.sortingOrder.CompareTo(b.sortingOrder));
            foreach (var piece in pieces)
            {
                if (piece.sprite == null || !piece.enabled) continue;
                var rect = MenuPieceRect(piece.bounds, bounds, target);
                if (IsMenuEyePiece(piece))
                {
                    SpriteRenderer eye = null;
                    float nearest = float.PositiveInfinity;
                    foreach (var candidate in pieces)
                    {
                        if (candidate.name != "Eye" || candidate.sprite == null || !candidate.enabled) continue;
                        float distance = (candidate.bounds.center - piece.bounds.center).sqrMagnitude;
                        if (distance >= nearest) continue;
                        eye = candidate;
                        nearest = distance;
                    }
                    if (eye != null)
                    {
                        var eyeRect = MenuPieceRect(eye.bounds, bounds, target);
                        rect = MenuEyeGazeRect(rect, eyeRect, forwardGaze ? Vector2.zero : gaze.DirectionFor(eyeRect));
                    }
                }
                var source = piece.sprite.rect;
                var texture = piece.sprite.texture;
                GUI.color = piece == art.Body ? bodyColor : GamePalette.Tint(art.AuthoredTint(piece), PaletteCategory.Menu);
                if (piece == art.Body) PaletteGui.Glow(rect, PaletteCategory.Menu, round: true);
                GUI.DrawTextureWithTexCoords(rect, texture, new Rect(source.x / texture.width,
                    source.y / texture.height, source.width / texture.width, source.height / texture.height));
            }
        }
    }
}
