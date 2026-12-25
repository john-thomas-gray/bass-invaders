using UnityEngine;

namespace CandyCruisers
{
    public sealed class OpeningWarning
    {
        private readonly GameSession session;
        private static bool epilepsyWarningShown;
        public static bool FlickerDisabled { get; private set; }
        private int inputBlockedThrough = -1;
        private static float GuiScale => GameSession.GuiScale;
        private static float GuiWidth => GameSession.GuiWidth;
        private static float GuiHeight => GameSession.GuiHeight;

        internal OpeningWarning(GameSession session) => this.session = session;
        internal static void ResetStartup() => epilepsyWarningShown = FlickerDisabled = false;
        public bool Active => Application.isPlaying && !session.IsPreview && !epilepsyWarningShown;
        internal bool InputBlocked => Time.frameCount <= inputBlockedThrough;

        public const string EpilepsyWarningTitle = "PHOTOSENSITIVITY WARNING";
        public const string EpilepsyWarningMessage =
            "This game contains flashing lights and other visual effects that may trigger seizures in people with photosensitive epilepsy.\n\n" +
            "If you or anyone in your family has an epileptic condition, consult a doctor before playing. Player discretion is advised.";
        internal bool HandleKey(KeyCode key)
        {
            if (key != KeyCode.Space && key != KeyCode.Return && key != KeyCode.KeypadEnter) return false;
            Dismiss();
            return true;
        }

        internal bool ActivateTouch(Vector2 point)
        {
            var safe = OpeningWarningSafeRect;
            var local = GameSession.MenuPointFromScreen(point, new Vector2(Screen.width, Screen.height), GameSession.MobileMenuActive) - safe.position;
            bool disable = EpilepsyWarningButtonRect(safe.width, safe.height, true).Contains(local);
            if (disable || EpilepsyWarningButtonRect(safe.width, safe.height, false).Contains(local))
                Dismiss(disable);
            return true;
        }

        private void Dismiss(bool disableFlicker = false)
        {
            FlickerDisabled = disableFlicker;
            epilepsyWarningShown = true;
            inputBlockedThrough = Time.frameCount + 1;
            session.BlockGameplayInput();
            session.Player?.Input.CancelPointer();
            session.MusicPlayer?.UpdatePlayback();
        }

        public static Rect EpilepsyWarningRect(float screenWidth, float screenHeight)
        {
            float width = Mathf.Min(720, Mathf.Max(120, screenWidth - 32));
            float height = Mathf.Min(380, Mathf.Max(200, screenHeight - 32));
            return new Rect((screenWidth - width) / 2, (screenHeight - height) / 2, width, height);
        }

        public static Rect EpilepsyWarningTitleRect(float screenWidth, float screenHeight)
        {
            var warning = EpilepsyWarningRect(screenWidth, screenHeight);
            return new Rect(warning.x, warning.y, warning.width, Mathf.Min(42, warning.height * .25f));
        }

        public static Rect EpilepsyWarningMessageRect(float screenWidth, float screenHeight)
        {
            var warning = EpilepsyWarningRect(screenWidth, screenHeight);
            var title = EpilepsyWarningTitleRect(screenWidth, screenHeight);
            return new Rect(warning.x, title.yMax + 14, warning.width, warning.yMax - title.yMax - 116);
        }

        public static Rect EpilepsyWarningButtonRect(float screenWidth, float screenHeight, bool disableFlashing)
        {
            var warning = EpilepsyWarningRect(screenWidth, screenHeight);
            return new Rect(warning.x, warning.yMax - (disableFlashing ? 44 : 96), warning.width, 44);
        }

        private static Rect OpeningWarningSafeRect => GameSession.SafeAreaRect(
            new Vector2(Screen.width, Screen.height), Screen.safeArea, GuiScale);

        internal void Draw()
        {
            var previous = GUI.color;
            var background = GamePalette.StaticTint(Color.black, PaletteCategory.Menu);
            // Palette opacity and lifted blacks must never hide the warning or its controls.
            if (background.a < 1 || background.grayscale > .45f) background = Color.black;
            GUI.color = background;
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            GUI.color = Color.white;
            using var tint = new MenuControlTint(Color.white, allowFlicker: false);
            if (GUI.contentColor.a < 1 || GUI.contentColor.grayscale - background.grayscale < .5f)
                GUI.contentColor = Color.white;
            if (GUI.backgroundColor.a < 1) GUI.backgroundColor = Color.white;
            var safe = OpeningWarningSafeRect;
            GUI.BeginGroup(safe);
            var titleRect = EpilepsyWarningTitleRect(safe.width, safe.height);
            var messageRect = EpilepsyWarningMessageRect(safe.width, safe.height);
            var title = new GUIStyle(GUI.skin.label)
            {
                fontSize = GuiHeight < 400 ? 16 : GuiHeight < 600 ? 21 : 26,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                padding = new RectOffset()
            };
            title.normal.textColor = Color.white;
            var titleContent = new GUIContent(EpilepsyWarningTitle);
            while (title.fontSize > 10 && title.CalcSize(titleContent).x > titleRect.width) title.fontSize--;
            GUI.Label(titleRect, titleContent, title);
            var message = new GUIStyle(GUI.skin.label)
            {
                fontSize = GuiHeight < 400 ? 12 : GuiHeight < 600 ? 15 : 18,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true,
                padding = new RectOffset()
            };
            message.normal.textColor = Color.white;
            var content = new GUIContent(EpilepsyWarningMessage);
            while (message.fontSize > 8 && message.CalcHeight(content, messageRect.width) > messageRect.height)
                message.fontSize--;
            GUI.Label(messageRect, content, message);
            var button = new GUIStyle(GUI.skin.button) { fontSize = safe.height < 400 ? 12 : 16 };
            if (GUI.Button(EpilepsyWarningButtonRect(safe.width, safe.height, false), "Continue", button))
                Dismiss();
            if (GUI.Button(EpilepsyWarningButtonRect(safe.width, safe.height, true), "Disable Flashing Effects", button))
                Dismiss(true);
            GUI.EndGroup();
            GUI.color = previous;
        }


    }
}
