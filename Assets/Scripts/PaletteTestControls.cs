using UnityEngine;

namespace CandyCruisers
{
    public sealed class PaletteTestControls
    {
        private readonly GameSession session;

        internal PaletteTestControls(GameSession session) => this.session = session;

        public bool Frozen { get; private set; }
        public bool Invincible
        {
            get => DeveloperOptions.PlayerInvincible;
            set => DeveloperOptions.PlayerInvincible = value;
        }

        // Camera and input both use screen pixels measured from the bottom left.
        public struct Layout
        {
            public Rect Gameplay, Freeze, Invincibility, ResetFleet;
        }

        // The editor toolbar can change Screen.height between game and editor callbacks.
        // Input, drawing and framing all use the layout captured during gameplay.
        public Layout Current { get; internal set; }

        public static Layout Calculate(Vector2 screen, Rect safeArea, bool mobile)
        {
            if (safeArea.width <= 0 || safeArea.height <= 0) safeArea = new Rect(Vector2.zero, screen);
            float scale = GameSession.GuiScaleFor(mobile, screen.x, screen.y);
            float height = mobile ? Mathf.Clamp(Mathf.Min(screen.x, screen.y) * .12f, 44 * scale, 68 * scale) : 44;
            height = Mathf.Min(height, safeArea.height * .18f);
            float gap = Mathf.Min(8 * scale, safeArea.width * .025f);
            float width = 184 * scale;
            var layout = new Layout { Gameplay = safeArea };

            // The resting gameplay camera fits 6.4 by 12 world units. Use the spare
            // space beside it when possible, otherwise reserve space below it.
            float rightEdge = safeArea.center.x + safeArea.height * 3.2f / 12f;
            float gutter = safeArea.xMax - rightEdge;
            if (gutter >= 144 * scale + 2 * gap)
            {
                width = Mathf.Min(width, gutter - 2 * gap);
                float x = rightEdge + Mathf.Min(3 * gap, (gutter - width) / 2);
                float y = safeArea.center.y - height / 2;
                layout.Freeze = new Rect(x, y + height + gap, width, height);
                layout.Invincibility = new Rect(x, y, width, height);
                layout.ResetFleet = new Rect(x, y - height - gap, width, height);
            }
            else
            {
                // On narrow phones the two switches share the first row and
                // the action spans the row underneath, preserving large tap targets.
                bool wrap = safeArea.width < 3 * 144 * scale + 4 * gap;
                int columns = wrap ? 2 : 3;
                width = Mathf.Min(width, (safeArea.width - (columns + 1) * gap) / columns);
                float groupWidth = columns * width + (columns - 1) * gap;
                float x = safeArea.center.x - groupWidth / 2;
                float y = safeArea.yMin + gap + (wrap ? height + gap : 0);
                layout.Freeze = new Rect(x, y, width, height);
                layout.Invincibility = new Rect(x + width + gap, y, width, height);
                layout.ResetFleet = wrap ? new Rect(x, safeArea.yMin + gap, groupWidth, height) :
                    new Rect(x + 2 * (width + gap), y, width, height);
                layout.Gameplay.yMin = y + height + gap;
            }
            return layout;
        }

        public bool TryActivate(Vector2 screenPoint)
        {
            var layout = Current;
            if (layout.Freeze.Contains(screenPoint))
            {
                if (Frozen) session.Resume();
                else session.Pause();
                Frozen = session.IsPaused;
            }
            else if (layout.Invincibility.Contains(screenPoint)) Invincible = !Invincible;
            else if (layout.ResetFleet.Contains(screenPoint)) session.PaletteTest.ResetFleet();
            else return false;
            session.Player.Input.CancelPointer();
            session.BlockGameplayInput();
            return true;
        }

        // Process the press once, even when scaled time is stopped. Dragging from
        // the field onto a switch must never toggle it.
        public void TickInput()
        {
            if (Input.touchCount == 0 && Input.GetMouseButtonDown(0)) TryActivate(Input.mousePosition);
            for (int i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began) TryActivate(touch.position);
            }
        }

        private GUIStyle label, action;

        public void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            var previous = GUI.color;
            var screen = new Vector2(Screen.width, Screen.height);
            var layout = Current;
            var field = GameSession.SafeAreaRect(screen, layout.Gameplay, 1);
            // The camera doesn't clear pixels outside its viewport.
            Fill(new Rect(0, 0, screen.x, field.yMin), Color.black);
            Fill(new Rect(0, field.yMax, screen.x, screen.y - field.yMax), Color.black);
            Fill(new Rect(0, field.y, field.xMin, field.height), Color.black);
            Fill(new Rect(field.xMax, field.y, screen.x - field.xMax, field.height), Color.black);

            label ??= session.Hud.GameplayTextStyle(16, TextAnchor.MiddleLeft);
            DrawSwitch(GameSession.SafeAreaRect(screen, layout.Freeze, 1), "FREEZE", Frozen);
            DrawSwitch(GameSession.SafeAreaRect(screen, layout.Invincibility, 1), "INVINCIBLE", Invincible);
            DrawReset(GameSession.SafeAreaRect(screen, layout.ResetFleet, 1));
            GUI.color = previous;
        }

        private static float DrawFrame(Rect button, Color edge, Color background)
        {
            float unit = Mathf.Min(button.width / 144, button.height / 44);
            float stroke = Mathf.Max(1, Mathf.Round(unit));
            Fill(button, edge);
            Fill(new Rect(button.x + stroke, button.y + stroke, button.width - 2 * stroke, button.height - 2 * stroke),
                background);
            return unit;
        }

        private void DrawReset(Rect button)
        {
            var accent = new Color(.65f, .84f, 1f);
            float unit = DrawFrame(button, accent, new Color(.07f, .12f, .19f));
            action ??= session.Hud.GameplayTextStyle(16, TextAnchor.MiddleCenter);
            action.fontSize = Mathf.Max(1, Mathf.RoundToInt(15 * unit));
            GameSession.FitTextToRect(action, button, "RESET FLEET");
            GUI.color = accent;
            GUI.Label(button, "RESET FLEET", action);
        }

        private void DrawSwitch(Rect button, string text, bool on)
        {
            Color accent = on ? new Color(.45f, .96f, .83f) : new Color(.34f, .39f, .47f);
            float unit = DrawFrame(button, accent, on ? new Color(.045f, .15f, .15f) : new Color(.07f, .085f, .11f));
            var track = new Rect(button.xMax - 42 * unit, button.center.y - 9 * unit, 32 * unit, 18 * unit);
            Fill(track, accent);
            Fill(new Rect(track.x + (on ? 17 : 3) * unit, track.y + 3 * unit, 12 * unit, 12 * unit),
                on ? Color.black : Color.white);
            GUI.color = on ? accent : Color.white;
            var caption = new Rect(button.x + 10 * unit, button.y, button.width - 60 * unit, button.height);
            label.fontSize = Mathf.Max(1, Mathf.RoundToInt(15 * unit));
            GameSession.FitTextToRect(label, caption, "INVINCIBLE");
            GUI.Label(caption, text, label);
        }

        private static void Fill(Rect rect, Color tint)
        {
            if (rect.width <= 0 || rect.height <= 0) return;
            GUI.color = tint;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
        }
    }
}
