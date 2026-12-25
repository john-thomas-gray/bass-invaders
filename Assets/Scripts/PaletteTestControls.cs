using UnityEngine;

namespace CandyCruisers
{
    public sealed class PaletteTestControls
    {
        private readonly GameSession session;

        internal PaletteTestControls(GameSession session) => this.session = session;

        public bool Frozen { get; private set; }
        public bool DropdownOpen { get; private set; }
        public bool SpeedDropdownOpen { get; private set; }
        private PaletteAnimationLoop Loop => session.PaletteTest.AnimationLoop;
        private static readonly string[] AnimationNames = { "NORMAL GAMEPLAY", "TONGUE SHOOTING", "ENEMY WARP IN", "ENEMY CONTACT" };
        public bool Invincible
        {
            get => DeveloperOptions.PlayerInvincible;
            set => DeveloperOptions.PlayerInvincible = value;
        }

        public void SetFrozen(bool frozen)
        {
            if (Loop.Active) Frozen = frozen;
            else
            {
                if (frozen) session.Pause();
                else session.Resume();
                Frozen = session.IsPaused;
            }
        }

        public void ResetFleet() => session.PaletteTest.ResetFleet();

        // Camera and input both use screen pixels measured from the bottom left.
        public struct Layout
        {
            public Rect Gameplay, Freeze, Invincibility, ResetFleet, Animation, AnimationOptions, Speed, SpeedOptions, ContactPanel;

            public Rect AnimationOption(int index) => new Rect(AnimationOptions.x,
                AnimationOptions.yMax - (index + 1) * Animation.height, AnimationOptions.width, Animation.height);

            public Rect SpeedOption(int index) => new Rect(SpeedOptions.x,
                SpeedOptions.yMax - (index + 1) * Speed.height, SpeedOptions.width, Speed.height);

            public Rect ContactCell(int index)
            {
                float inset = ContactPanel.width * .015f;
                float header = ContactPanel.height * .18f;
                float width = (ContactPanel.width - 3 * inset) / 2;
                float height = (ContactPanel.height - header - 4 * inset) / 3;
                return new Rect(ContactPanel.x + inset + index % 2 * (width + inset),
                    ContactPanel.yMin + inset + (2 - index / 2) * (height + inset), width, height);
            }

            public Rect ContactButton(int index, bool plus)
            {
                var cell = ContactCell(index);
                float width = Mathf.Min(cell.height, cell.width * .3f);
                return new Rect(plus ? cell.xMax - width : cell.x, cell.y, width, cell.height);
            }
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
                layout.Animation = new Rect(x, y + 2 * (height + gap), width, height);
                layout.Freeze = new Rect(x, y + height + gap, width, height);
                layout.Invincibility = new Rect(x, y, width, height);
                layout.ResetFleet = new Rect(x, y - height - gap, width, height);
                layout.Speed = new Rect(x, y - 2 * (height + gap), width, height);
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
                float y = safeArea.yMin + 2 * height + 3 * gap + (wrap ? height + gap : 0);
                layout.Freeze = new Rect(x, y, width, height);
                layout.Invincibility = new Rect(x + width + gap, y, width, height);
                layout.ResetFleet = wrap ? new Rect(x, safeArea.yMin + 2 * height + 3 * gap, groupWidth, height) :
                    new Rect(x + 2 * (width + gap), y, width, height);
                layout.Animation = new Rect(x, safeArea.yMin + gap, groupWidth, height);
                layout.Speed = new Rect(x, safeArea.yMin + height + 2 * gap, groupWidth, height);
                layout.Gameplay.yMin = y + height + gap;
            }
            float menuHeight = AnimationNames.Length * height;
            float menuY = layout.Animation.yMin - gap - menuHeight;
            if (menuY < safeArea.yMin) menuY = layout.Animation.yMax + gap;
            layout.AnimationOptions = new Rect(layout.Animation.x, Mathf.Clamp(menuY, safeArea.yMin,
                safeArea.yMax - menuHeight), layout.Animation.width, menuHeight);
            menuHeight = AnimationPlaybackSpeeds.Values.Length * height;
            menuY = layout.Speed.yMin - gap - menuHeight;
            if (menuY < safeArea.yMin) menuY = layout.Speed.yMax + gap;
            layout.SpeedOptions = new Rect(layout.Speed.x, Mathf.Clamp(menuY, safeArea.yMin,
                safeArea.yMax - menuHeight), layout.Speed.width, menuHeight);
            layout.ContactPanel = new Rect(layout.Gameplay.xMin + gap, layout.Gameplay.yMin + gap,
                Mathf.Min(600 * scale, layout.Gameplay.width - 2 * gap),
                Mathf.Min(3 * height + 44 * scale, layout.Gameplay.height * .62f));
            return layout;
        }

        public bool TryActivate(Vector2 screenPoint)
        {
            var layout = Current;
            if (SpeedDropdownOpen)
            {
                for (int i = 0; i < AnimationPlaybackSpeeds.Values.Length; i++)
                    if (layout.SpeedOption(i).Contains(screenPoint))
                    {
                        Loop.Speed = AnimationPlaybackSpeeds.Values[i];
                        break;
                    }
                SpeedDropdownOpen = false;
            }
            else if (DropdownOpen)
            {
                for (int i = 0; i < AnimationNames.Length; i++)
                    if (layout.AnimationOption(i).Contains(screenPoint))
                    {
                        Loop.Select((PaletteAnimationLoop.Animation)i);
                        break;
                    }
                // Dismissing the menu consumes the press, including presses over the playfield.
                DropdownOpen = false;
            }
            else if (layout.Animation.Contains(screenPoint)) DropdownOpen = true;
            else if (Loop.Active && layout.Speed.Contains(screenPoint)) SpeedDropdownOpen = true;
            else if (layout.Freeze.Contains(screenPoint))
                SetFrozen(!Frozen);
            else if (layout.Invincibility.Contains(screenPoint)) Invincible = !Invincible;
            else if (layout.ResetFleet.Contains(screenPoint)) ResetFleet();
            else if (Loop.Selected == PaletteAnimationLoop.Animation.EnemyContact && layout.ContactPanel.Contains(screenPoint))
            {
                for (int i = 0; i < 6; i++)
                {
                    if (layout.ContactButton(i, false).Contains(screenPoint)) AdjustContact(i, -1);
                    else if (layout.ContactButton(i, true).Contains(screenPoint)) AdjustContact(i, 1);
                }
            }
            else return false;
            session.Player.Input.CancelPointer();
            session.BlockGameplayInput();
            return true;
        }

        private void AdjustContact(int index, int direction)
        {
            var settings = session.Grid.ContactFeedback;
            switch (index)
            {
                case 0: settings.flashSeconds = Mathf.Clamp(settings.flashSeconds + direction * .025f, .025f, 5); break;
                case 1: settings.pulseSeconds = Mathf.Clamp(settings.pulseSeconds + direction * .025f, .025f, 5); break;
                case 2: settings.peakScale = Mathf.Clamp(settings.peakScale + direction * .05f, .1f, 3); break;
                case 3: settings.rotationDegrees = Mathf.Clamp(settings.rotationDegrees + direction * 15, 0, 180); break;
                case 4: settings.previewHoldSeconds = Mathf.Clamp(settings.PreviewHoldSeconds + direction * .1f, 0, 5); break;
                case 5: settings.previewGapSeconds = Mathf.Clamp(settings.previewGapSeconds + direction * .05f, 0, 5); break;
            }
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
            if (DropdownOpen || SpeedDropdownOpen) session.BlockGameplayInput();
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
            DrawAction(GameSession.SafeAreaRect(screen, layout.Animation, 1),
                (Loop.Active ? AnimationNames[(int)Loop.Selected] : "LOOP: OFF") + (DropdownOpen ? "  ^" : "  v"));
            if (Loop.Active) DrawAction(GameSession.SafeAreaRect(screen, layout.Speed, 1),
                "SPEED: " + Loop.Speed.ToString("0.##") + "x" + (SpeedDropdownOpen ? "  ^" : "  v"));
            if (Loop.Selected == PaletteAnimationLoop.Animation.EnemyContact) DrawContactControls(screen, layout);
            if (DropdownOpen)
                for (int i = 0; i < AnimationNames.Length; i++)
                    DrawAction(GameSession.SafeAreaRect(screen, layout.AnimationOption(i), 1),
                        ((int)Loop.Selected == i ? "> " : "") + AnimationNames[i]);
            if (SpeedDropdownOpen)
                for (int i = 0; i < AnimationPlaybackSpeeds.Values.Length; i++)
                    DrawAction(GameSession.SafeAreaRect(screen, layout.SpeedOption(i), 1),
                        (Loop.Speed == AnimationPlaybackSpeeds.Values[i] ? "> " : "") + AnimationPlaybackSpeeds.Names[i]);
            GUI.color = previous;
        }

        private void DrawContactControls(Vector2 screen, Layout layout)
        {
            var settings = session.Grid.ContactFeedback;
            var panel = GameSession.SafeAreaRect(screen, layout.ContactPanel, 1);
            Fill(panel, new Color(.035f, .055f, .085f));
            action ??= session.Hud.GameplayTextStyle(16, TextAnchor.MiddleCenter);
            var header = new Rect(panel.x, panel.y, panel.width, panel.height * .18f);
            action.fontSize = Mathf.RoundToInt(Mathf.Min(header.height * .5f, 20 * panel.width / 320));
            GUI.color = Color.white;
            GUI.Label(header, "ENEMY CONTACT", action);
            for (int i = 0; i < 6; i++)
            {
                var minus = layout.ContactButton(i, false);
                var plus = layout.ContactButton(i, true);
                var cell = layout.ContactCell(i);
                DrawAction(GameSession.SafeAreaRect(screen, minus, 1), "-", true);
                DrawAction(GameSession.SafeAreaRect(screen, plus, 1), "+", true);
                var caption = GameSession.SafeAreaRect(screen, new Rect(minus.xMax, cell.y,
                    plus.xMin - minus.xMax, cell.height), 1);
                string text = i switch
                {
                    0 => "Flash\n" + settings.FlashSeconds.ToString("0.000") + " s",
                    1 => "Pulse\n" + settings.PulseSeconds.ToString("0.000") + " s",
                    2 => "Scale\n" + settings.PeakScale.ToString("0.00") + "x",
                    3 => "Angle\n+/-" + settings.RotationDegrees.ToString("0") + " deg",
                    4 => "Hold\n" + settings.PreviewHoldSeconds.ToString("0.00") + " s",
                    _ => "Gap\n" + settings.PreviewGapSeconds.ToString("0.00") + " s"
                };
                action.fontSize = Mathf.Max(1, Mathf.RoundToInt(cell.height * .25f));
                GameSession.FitTextToRect(action, caption, text);
                GUI.color = Color.white;
                GUI.Label(caption, text, action);
            }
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

        private void DrawReset(Rect button) => DrawAction(button, "RESET FLEET");

        private void DrawAction(Rect button, string text, bool symbol = false)
        {
            var accent = new Color(.65f, .84f, 1f);
            float unit = DrawFrame(button, accent, new Color(.07f, .12f, .19f));
            action ??= session.Hud.GameplayTextStyle(16, TextAnchor.MiddleCenter);
            if (symbol)
            {
                action.fontSize = Mathf.Max(1, Mathf.RoundToInt(button.height * .45f));
                GUI.color = accent;
                GUI.Label(button, text, action);
                return;
            }
            action.fontSize = Mathf.Max(1, Mathf.RoundToInt(15 * unit));
            var caption = new Rect(button.x + 8 * unit, button.y, button.width - 16 * unit, button.height);
            GameSession.FitTextToRect(action, caption, text);
            GUI.color = accent;
            GUI.Label(caption, text, action);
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
