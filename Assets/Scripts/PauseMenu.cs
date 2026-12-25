using UnityEngine;

namespace CandyCruisers
{
    public sealed class PauseMenu
    {
        private readonly GameSession session;
        private static float GuiWidth => GameSession.GuiWidth;
        private static float GuiHeight => GameSession.GuiHeight;

        internal PauseMenu(GameSession session) => this.session = session;

        internal bool ActivateTouch(Vector2 point)
        {
            if (!session.IsPaused) return false;
            float width = MenuWidth;
            float x = (GuiWidth - width) / 2;
            float y = GuiHeight / 2f;

            if (MenuPrimaryButtonRect(x, y, width).Contains(point))
            {
                session.Resume();
                return true;
            }

            if (DeveloperOptions.Available &&
                DevInvincibleButtonRect(x, y, width).Contains(point))
            {
                DeveloperOptions.TogglePlayerInvincible();
                return true;
            }

            if (RestartButtonRect(x, y, width).Contains(point))
            {
                session.Restart();
                return true;
            }

            if (MainMenuButtonRect(x, y, width).Contains(point))
            {
                session.ReturnToMenu();
                return true;
            }
            return false;
        }
        internal void Draw()
        {
            if (!session.IsPaused) return;
            var previous = GUI.color;
            GUI.color = GamePalette.Tint(new Color(0.015f, 0.025f, 0.04f, .88f), PaletteCategory.Menu);
            GUI.DrawTexture(new Rect(0, 0, GuiWidth, GuiHeight), Texture2D.whiteTexture);
            GUI.color = Color.white;
            using var tint = new MenuControlTint(Color.white);

            float width = MenuWidth;
            float x = (GuiWidth - width) / 2;
            float y = GuiHeight / 2f;

            var heading = new GUIStyle(GUI.skin.label)
            {
                fontSize = 32,
                alignment = TextAnchor.MiddleCenter
            };
            heading.normal.textColor = Color.white;
            PaletteGui.Label(new Rect(x, y - 120, width, 48), "Paused", heading);

            var scoreLabel = new GUIStyle(heading) { fontSize = 18 };
            PaletteGui.Label(new Rect(x, y - 70, width, 26),
                "Score " + session.Progress.Score.ToString("N0"), scoreLabel);

            var button = new GUIStyle(GUI.skin.button) { fontSize = 20 };

            if (PaletteGui.Button(MenuPrimaryButtonRect(x, y, width), "Resume (P / Enter)", button))
                session.Resume();

            if (PaletteGui.Button(RestartButtonRect(x, y, width), "Restart (R)", button))
                session.Restart();

            if (PaletteGui.Button(MainMenuButtonRect(x, y, width), "Main Menu (M)", button))
                session.ReturnToMenu();

            if (DeveloperOptions.Available)
            {
                string label = "Invincible: " + (DeveloperOptions.PlayerInvincible ? "ON" : "OFF") + " (I)";
                if (PaletteGui.Button(DevInvincibleButtonRect(x, y, width), label, button))
                    DeveloperOptions.TogglePlayerInvincible();
            }

            GUI.color = previous;
        }

        private static float MenuWidth => Mathf.Min(300, GuiWidth - 32);
        private static Rect MenuPrimaryButtonRect(float x, float y, float width) => new Rect(x, y - 24, width, 54);
        private static Rect DevInvincibleButtonRect(float x, float y, float width) =>
            new Rect(x, y + 154, width, 40);
        private static Rect RestartButtonRect(float x, float y, float width) => new Rect(x, y + 42, width, 48);
        private static Rect MainMenuButtonRect(float x, float y, float width) => new Rect(x, y + 102, width, 48);
    }
}
