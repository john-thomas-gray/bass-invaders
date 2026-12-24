using UnityEngine;

namespace CandyCruisers
{
    public sealed class MenuInput
    {
        private readonly GameSession session;

        internal MenuInput(GameSession session) => this.session = session;

        public bool PointerOverMenu(Vector2 point) => session.IsPaused || session.State == GameSession.RunState.MainMenu ||
            session.State == GameSession.RunState.GameOver || session.Hud.PointerOverPauseButton(point);

        internal bool TryHandleFrame()
        {
            if (session.Warning.Active || session.IsPaused || session.State == GameSession.RunState.MainMenu || session.State == GameSession.RunState.GameOver)
                foreach (var touch in Input.touches)
                    if (touch.phase == TouchPhase.Ended && ActivateTouch(touch.position)) return true;
            if ((session.Warning.Active || session.State == GameSession.RunState.GameOver || session.State == GameSession.RunState.MainMenu) && Input.touchCount == 0 && Input.GetMouseButtonUp(0) &&
                ActivateTouch(Input.mousePosition)) return true;
            if (session.IsPaused && Input.touchCount == 0 && Input.GetMouseButtonUp(0) &&
                session.Settings.TryActivateOptionsMenu(GameSession.MenuPointFromScreen(Input.mousePosition, new Vector2(Screen.width, Screen.height), GameSession.MobileMenuActive),
                    new Vector2(Screen.width, Screen.height), Screen.safeArea, GameSession.MobileMenuActive)) return true;
            foreach (var key in MenuKeys)
                if (Input.GetKeyDown(key) && HandleKey(key)) return true;
            return false;
        }

        private static readonly KeyCode[] MenuKeys = { KeyCode.P, KeyCode.Escape, KeyCode.Return,
            KeyCode.KeypadEnter, KeyCode.Space, KeyCode.R, KeyCode.M, KeyCode.LeftArrow, KeyCode.RightArrow,
            KeyCode.S, KeyCode.UpArrow, KeyCode.DownArrow,
            KeyCode.I, KeyCode.F7, KeyCode.F9, KeyCode.F10, KeyCode.Alpha0, KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4,
            KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9,
            KeyCode.Keypad0, KeyCode.Keypad1, KeyCode.Keypad2, KeyCode.Keypad3, KeyCode.Keypad4,
            KeyCode.Keypad5, KeyCode.Keypad6, KeyCode.Keypad7, KeyCode.Keypad8, KeyCode.Keypad9 };

        public bool HandleKey(KeyCode key)
        {
            if (session.Warning.Active) return session.Warning.HandleKey(key);
            // Immediate-mode button events can precede the matching Update input event.
            if (session.Warning.InputBlocked) return true;
            if (session.State == GameSession.RunState.Dying || session.State == GameSession.RunState.GameOver && !session.GameOver.TitleReady) return false;
            if (session.Settings.HandleKey(key)) return true;
            if (DeveloperOptions.Available && key == KeyCode.I)
            {
                DeveloperOptions.TogglePlayerInvincible();
                return true;
            }
            if (session.Menu.HandleKey(key)) return true;
            if (key == KeyCode.P || key == KeyCode.Escape)
            {
                if (session.IsPaused) session.Resume();
                else if (session.State == GameSession.RunState.Playing || session.State == GameSession.RunState.Refilling) session.Pause();
                else return false;
                return true;
            }
            if (key == KeyCode.Space)
            {
                if (session.State == GameSession.RunState.GameOver) session.ReturnToMenu();
                else return false;
                return true;
            }
            if (key == KeyCode.Return || key == KeyCode.KeypadEnter)
            {
                if (session.IsPaused) session.Resume();
                else if (session.State == GameSession.RunState.GameOver) session.Restart();
                else return false;
                return true;
            }
            if (key == KeyCode.R && session.State != GameSession.RunState.MainMenu) { session.Restart(); return true; }
            if (key == KeyCode.M && (session.IsPaused || session.State == GameSession.RunState.GameOver)) { session.ReturnToMenu(); return true; }
            return false;
        }


        public bool ActivateTouch(Vector2 point)
        {
            if (session.Warning.Active) return session.Warning.ActivateTouch(point);
            if (session.Warning.InputBlocked) return true;
            var screen = new Vector2(Screen.width, Screen.height);
            if (session.Settings.TryActivateSongSelection(GameSession.MenuPointFromScreen(point, screen, GameSession.MobileMenuActive), screen, Screen.safeArea, GameSession.MobileMenuActive)) return true;
            if (session.GetComponent<PlaytestHarness>()?.TryOpenPanelAtScreenPoint(point) == true) return true;
            if (session.State == GameSession.RunState.MainMenu)
                return session.Menu.ActivateTouch(point, new Vector2(Screen.width, Screen.height), GameSession.MobileMenuActive);
            point = GameSession.MenuPointFromScreen(point, new Vector2(Screen.width, Screen.height), GameSession.MobileMenuActive);
            if (session.Settings.TryActivateMetronomeMenu(point, new Vector2(Screen.width, Screen.height), Screen.safeArea, GameSession.MobileMenuActive)) return true;
            if (session.State == GameSession.RunState.GameOver)
            {
                if (!session.GameOver.TitleReady) return false;
                session.ReturnToMenu();
                return true;
            }
            return session.PauseMenu.ActivateTouch(point);
        }

    }
}
