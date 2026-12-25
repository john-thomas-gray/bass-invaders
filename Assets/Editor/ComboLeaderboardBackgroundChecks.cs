using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class ComboLeaderboardBackgroundChecks
    {
        public static void RunDeathBreakChecks()
        {
            Run();
            ShotColorComboChecks.Run();
            PlayerDeathChecks.Run();
        }

        public static void Run()
        {
            CheckRunProgressCombo();
            CheckComboMilestonePresentation();
            CheckComboBreakPresentation();
            CheckComboDeathBreak();
            CheckComboColor();
            CheckGameplayTextLayout();
            CheckScoreCalculation();
            CheckPlayerShotCombo();
            CheckLeaderboard();
            CheckBackgroundLevelTransition();
            Debug.Log("Combo, leaderboard and background checks passed: streak scoring, miss reset, saved ranking, wave pulses and level backgrounds.");
        }

        private static void CheckRunProgressCombo()
        {
            var progress = new RunProgress();
            progress.BeginShot();
            Check(progress.RegisterClear(2, false) == 20 && progress.ActiveComboMultiplier == 1,
                "First accepted shot uses base scoring");
            Check(progress.RegisterShotColor(EnemyColor.Red) && progress.ComboStreak == 1 && progress.ActiveComboMultiplier == 2,
                "A new hit color immediately advances the active combo");
            Check(!progress.RegisterShotColor(EnemyColor.Red) && progress.ComboStreak == 1,
                "The same color cannot advance a shot twice");
            Check(progress.RegisterClear(1, false) == 20 && progress.RegisterShotColor(EnemyColor.Blue) &&
                progress.ComboStreak == 2 && progress.ActiveComboMultiplier == 3,
                "The next color scores with the increased multiplier before advancing it again");
            progress.FinishShot(true);
            progress.FinishShot(true);
            Check(progress.ComboStreak == 2 && progress.ComboMultiplier == 3 &&
                !progress.RegisterShotColor(EnemyColor.Green), "Completing a shot never awards an extra streak or leaves it active");
            progress.BeginShot();
            Check(progress.RegisterClear(1, false) == 30 && progress.RegisterShotColor(EnemyColor.Red) &&
                progress.ActiveComboMultiplier == 4, "A new shot can earn another streak for the same color");
            progress.FinishShot(false);
            Check(progress.ComboStreak == 0 && progress.ComboMultiplier == 1 && progress.ActiveComboMultiplier == 1,
                "Miss resets combo multiplier");
        }

        private static void CheckComboMilestonePresentation()
        {
            Check(!GameplayHud.IsComboMilestone(4) && GameplayHud.IsComboMilestone(5) &&
                !GameplayHud.IsComboMilestone(24) && GameplayHud.IsComboMilestone(25) &&
                !GameplayHud.IsComboMilestone(50) && !GameplayHud.IsComboMilestone(74) &&
                GameplayHud.IsComboMilestone(75) && GameplayHud.IsComboMilestone(125),
                "Combo milestone thresholds are displayed x5, x25, x75 and every fifty after");
            var header = new GameplayHud.HeaderLayout(10, 20, 360, 960, 1);
            var resting = header.Combo;
            Check(header.ComboBox.xMin > header.Lives.xMax && Close(resting.center, header.ComboBox.center),
                "Combo multiplier rests in the center of its box to the right of the lives");
            var start = GameplayHud.ComboMultiplierDisplayRect(resting, 400, 800, 0);
            Check(Close(start.center, new Vector2(200, 400)) && start.width > resting.width * 2,
                "Milestone combo starts enlarged at screen center");
            var pulse = GameplayHud.ComboMultiplierDisplayRect(resting, 400, 800, GameplayHud.ComboMilestonePulseSeconds * .25f);
            Check(Close(pulse.center, start.center) && Mathf.Abs(pulse.width - start.width) > .1f,
                "Milestone combo pulses before traveling");
            var shrink = GameplayHud.ComboMultiplierDisplayRect(resting, 400, 800,
                GameplayHud.ComboMilestonePulseSeconds + (GameplayHud.ComboMilestoneAnimationSeconds - GameplayHud.ComboMilestonePulseSeconds) * .5f);
            Check(shrink.center.x > start.center.x && shrink.center.x < resting.center.x &&
                shrink.center.y < start.center.y && shrink.center.y > resting.center.y &&
                shrink.width < pulse.width && shrink.width > resting.width,
                "Milestone combo shrinks toward the resting corner");
            Check(Close(GameplayHud.ComboMultiplierDisplayRect(resting, 400, 800,
                GameplayHud.ComboMilestoneAnimationSeconds), resting),
                "Milestone combo settles into its usual location");
            CheckGameSessionComboMilestoneTrigger();
        }

        private static void CheckGameSessionComboMilestoneTrigger()
        {
            var root = new GameObject("Combo milestone test session",
                typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            try
            {
                var session = root.AddComponent<GameSession>();
                Check(session.Hud.ComboText == "x1", "The combo box starts at x1");
                AdvanceCombo(session, 3);
                Check(!ComboMilestoneActive(session), "Sub-threshold streaks do not trigger combo presentation");
                AdvanceCombo(session, 4);
                Check(ComboMilestoneActive(session) && ComboMilestoneMultiplier(session) == 5,
                    "Displayed x5 triggers the combo multiplier presentation");
                session.Tick(GameplayHud.ComboMilestoneAnimationSeconds);
                Check(!ComboMilestoneActive(session), "Combo milestone presentation expires");
                AdvanceCombo(session, 23);
                Check(!ComboMilestoneActive(session), "Intermediate streaks stay quiet after the first milestone");
                AdvanceCombo(session, 24);
                Check(ComboMilestoneActive(session) && ComboMilestoneMultiplier(session) == 25,
                    "Displayed x25 triggers the milestone presentation");
                session.Tick(GameplayHud.ComboMilestoneAnimationSeconds);
                AdvanceCombo(session, 73);
                Check(!ComboMilestoneActive(session), "Displayed x74 stays quiet after x25");
                AdvanceCombo(session, 74);
                Check(ComboMilestoneActive(session) && ComboMilestoneMultiplier(session) == 75,
                    "Displayed x75 triggers the repeating milestone presentation");
                session.Progress.BeginShot();
                session.Progress.FinishShot(false);
                session.Tick(0);
                Check(!ComboMilestoneActive(session), "Misses clear active combo milestone presentation");
                Check(session.Hud.ComboText == "x1" && session.Hud.ComboBreak.Active && session.Hud.ComboBreak.Multiplier == 75,
                    "A miss immediately shows x1 while the lost multiplier animates separately");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        private static void CheckComboBreakPresentation()
        {
            foreach (var size in new[] { new Vector2(390, 844), new Vector2(960, 540), new Vector2(320, 320) })
            {
                var header = new GameplayHud.HeaderLayout(10, 10, size.x - 20, (int)size.y, PlayerSurvival.StartingExtraLives, true);
                var resting = header.Combo;
                Check(resting.yMin >= 10 && header.ComboBox.xMin > header.Score.xMax,
                    "Compact multiplier clears the score");
                var animation = new ComboBreakAnimation();
                var originalColor = GamePalette.Get(EnemyColor.Blue);
                animation.Begin(26, originalColor);
                Check(Close(animation.DisplayRect(resting, size.x, size.y), resting), "Broken combo departs from its resting location");
                Check(animation.Tint == originalColor && animation.DrainProgress == 0 && animation.SlashOpacity == 0,
                    "Break departs in the last defeated enemy's color without slashing early");
                animation.Tick(ComboBreakAnimation.TravelSeconds);
                var center = animation.DisplayRect(resting, size.x, size.y);
                Check(Close(center.center, size / 2) && center.width > resting.width && center.xMin >= 0 && center.xMax <= size.x,
                    "Lost multiplier enlarges at screen center and fits portrait and landscape views");
                Check(Mathf.Abs(center.width - Mathf.Min(resting.width * 3 * 1.75f, size.x * .8f)) < .001f,
                    "Broken combo grows 75 percent larger while retaining the screen-fit limit");
                Check(animation.SplitProgress == 0 && animation.Opacity == .8f, "Number remains whole until it reaches the center");
                Check(animation.Tint == originalColor, "Travel retains the original color until centerstage");
                animation.Tick(ComboBreakAnimation.HoldSeconds / 2);
                Check(animation.Tint == originalColor && animation.DrainProgress == 0 &&
                    animation.SplitProgress == 0 && animation.SlashOpacity == 0 && animation.Opacity == .8f,
                    "Centerstage holds the last enemy color without draining, fading or separating early");
                animation.Tick(ComboBreakAnimation.HoldSeconds / 2);
                Check(animation.Tint == originalColor && animation.SplitProgress == 0 && animation.Opacity == .8f,
                    "The whole combo retains its color before the slash");
                animation.Tick(ComboBreakAnimation.SlashSeconds / 2);
                Check(animation.SlashProgress > 0 && animation.SlashProgress < 1 && animation.SlashOpacity == .8f &&
                    animation.Tint == originalColor && animation.DrainProgress == 0 && animation.SplitProgress == 0,
                    "The slash crosses a fully colored number before the halves separate");
                animation.Tick(ComboBreakAnimation.SlashSeconds / 2);
                Check(animation.Tint == originalColor && animation.DrainProgress < .00001f,
                    "Color drain has not advanced at the exact split boundary");
                animation.Tick(ComboBreakAnimation.DrainSeconds / 2);
                Check(animation.SplitProgress > 0 && animation.Tint.r > originalColor.r && animation.Tint.r < 1 &&
                    animation.Tint.b >= originalColor.b, "Color drains only while the slashed halves are separating");
                animation.Tick(ComboBreakAnimation.SplitSeconds / 2 - ComboBreakAnimation.DrainSeconds / 2);
                Check(animation.HalfOffset(center.height, false).x < 0 && animation.HalfOffset(center.height, true).x > 0 &&
                    animation.Opacity > 0 && animation.Opacity < .8f && animation.Tint == Color.white && animation.SlashOpacity == 0,
                    "White halves separate and fade after the slash");
                float age = animation.Age;
                animation.Tick(-1);
                Check(animation.Age == age, "Negative time cannot rewind the break");
                animation.Tick(10);
                Check(!animation.Active && animation.Opacity == 0, "Long frames finish the break cleanly");
                animation.Begin(3, originalColor); animation.Reset();
                Check(!animation.Active, "Run reset removes a pending break");
            }

            var phonePixels = new Vector2(1179, 2556);
            float phoneScale = GameSession.GuiScaleFor(true, phonePixels.x, phonePixels.y);
            var phoneCanvas = phonePixels / phoneScale;
            var phoneResting = new GameplayHud.HeaderLayout(10, 10, phoneCanvas.x - 20,
                Mathf.RoundToInt(phoneCanvas.y), PlayerSurvival.StartingExtraLives, true).Combo;
            var phoneBreak = new ComboBreakAnimation();
            phoneBreak.Begin(99, Color.red);
            phoneBreak.Tick(ComboBreakAnimation.TravelSeconds);
            var logicalCenter = phoneBreak.DisplayRect(phoneResting, phoneCanvas.x, phoneCanvas.y).center * phoneScale;
            var rawScreenCenter = phoneBreak.DisplayRect(phoneResting, phonePixels.x, phonePixels.y).center * phoneScale;
            Check(Close(logicalCenter, phonePixels / 2),
                "Mobile combo break targets the scaled GUI canvas center");
            Check(rawScreenCenter.x >= phonePixels.x && rawScreenCenter.y >= phonePixels.y,
                "Regression guard: raw screen coordinates push the scaled mobile break offscreen");

            var coarse = new ComboBreakAnimation();
            var fine = new ComboBreakAnimation();
            coarse.Begin(75, Color.red); fine.Begin(75, Color.red);
            coarse.Tick(.75f);
            for (int i = 0; i < 75; i++) fine.Tick(.01f);
            Check(Mathf.Abs(coarse.SplitProgress - fine.SplitProgress) < .0001f && coarse.Tint == fine.Tint,
                "Travel, slash and post-split drain timing is stable across long and short frames");
        }

        private static void CheckComboDeathBreak()
        {
            foreach (bool shotInFlight in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) InvokeLifecycle(session, "OnEnable");
                try
                {
                    var sentinel = ProgressionChecks.Add(grid, EnemyColor.Red, 4, 0);
                    var target = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                    grid.Combat.ClearMatchingChain(target.Id, EnemyColor.Blue);
                    AdvanceCombo(session, 4);
                    Check(ComboMilestoneActive(session), "Fixture interrupts a combo milestone");
                    if (shotInFlight)
                    {
                        player.Combat.RefreshColor(true);
                        Check(player.Combat.Fire() && tongue.Active, "Damage fixture starts an uncompleted shot");
                    }
                    Check(player.Survival.Hit() && player.Survival.LifeIcons.Active && session.Hud.ComboBreak.Active &&
                        !ComboMilestoneActive(session) && session.Hud.ComboBreak.Multiplier == 5 &&
                        session.Hud.ComboBreak.Age == 0 && session.Progress.ComboMultiplier == 1 && session.Hud.ComboText == "x1",
                        "Life loss breaks the retained combo and clears its milestone, including canceled shots");
                    Check(session.Hud.ComboBreak.SourceColor == player.Combat.AccentColor,
                        "Death break starts in the current player accent");
                    session.Tick(ComboBreakAnimation.TravelSeconds);
                    Check(session.Hud.ComboBreak.Active && session.Hud.ComboBreak.SplitProgress == 0,
                        "Death break travels to center before splitting");
                    float age = session.Hud.ComboBreak.Age;
                    session.Tick(0); session.Tick(-1);
                    Check(session.Hud.ComboBreak.Age == age, "Nonpositive time leaves the break unchanged");
                    session.Pause();
                    session.Tick(5);
                    Check(session.Hud.ComboBreak.Age == age, "Pause freezes the death break");
                    session.Resume();
                    grid.Combat.ClearMatchingChain(sentinel.Id, EnemyColor.Red);
                    session.Tick(ComboBreakAnimation.HoldSeconds + ComboBreakAnimation.SlashSeconds * .5f);
                    Check(session.Hud.ComboBreak.Active && session.Hud.ComboBreak.SlashProgress > 0 &&
                        session.Hud.ComboBreak.SlashProgress < 1, "Life-loss break plays the slash");
                    session.Tick(ComboBreakAnimation.Duration);
                    Check(!session.Hud.ComboBreak.Active, "Death break finishes cleanly");
                    player.Survival.TickSurvival(4);
                    Check(player.Survival.Hit() && !session.Hud.ComboBreak.Active,
                        "Dying at the baseline multiplier does not display a broken x1");
                    typeof(GameplayHud).GetMethod("ResetComboPresentation", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(session.Hud, null);
                    Check(session.Hud.ComboBreak.Multiplier == 0 && !session.Hud.ComboBreak.Active,
                        "Reset clears the death break");
                }
                finally
                {
                    if (!Application.isPlaying) InvokeLifecycle(session, "OnDisable");
                }
            });

            foreach (bool fatalHit in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) InvokeLifecycle(session, "OnEnable");
                if (fatalHit)
                    for (int i = 0; i < PlayerSurvival.StartingExtraLives; i++)
                    { player.Survival.Hit(); player.Survival.TickSurvival(4); }
                AdvanceCombo(session, 3);
                if (fatalHit) Check(player.Survival.Hit(), "Last-life hit starts fatal defeat");
                else
                {
                    session.Progress.ResetCombo();
                    session.Tick(0);
                    Check(session.Hud.ComboBreak.Active, "Fixture starts a normal missed-shot combo break");
                    InvokeLifecycle(session, "BeginPlayerDeath");
                }
                Check(session.State == GameSession.RunState.Dying && session.Hud.ComboBreak.Active &&
                    session.Hud.ComboBreak.Multiplier == 4 && session.Hud.ComboBreak.Age == 0,
                    "Fatal defeat retains the lost combo for its break animation");
                session.Tick(ComboBreakAnimation.TravelSeconds);
                float age = session.Hud.ComboBreak.Age;
                InvokeLifecycle(session, "BreakComboOnDeath");
                Check(session.Hud.ComboBreak.Age == age, "Repeated death notification does not restart the break");
                session.Tick(ComboBreakAnimation.HoldSeconds + ComboBreakAnimation.SlashSeconds * .5f);
                Check(session.Hud.ComboBreak.Active && session.Hud.ComboBreak.SlashProgress > 0 &&
                    session.Hud.ComboBreak.SlashProgress < 1, "Fatal blackout allows the combo slash to play");
                session.Tick(ComboBreakAnimation.Duration);
                Check(!session.Hud.ComboBreak.Active, "Fatal combo break finishes cleanly");
            });
        }

        private static void CheckComboColor()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                ProgressionChecks.Add(grid, EnemyColor.Red, 4, 5);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                {
                    player.Combat.SetCelebrationColor(GamePalette.Get(color));
                    Check(session.Hud.ComboColor == player.Combat.AccentColor && session.Hud.GameplayTextColor == player.Combat.DisplayColor,
                        "Combo, score and level follow the live player color " + color);
                }
                player.Combat.SetCelebrationColor(null);
                typeof(PlayerCombat).GetProperty("MagicCharges").SetValue(player.Combat, 1);
                var flashed = new HashSet<Color>();
                var music = grid.GetComponent<GameplayMusicPlayer>() ?? grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.Configure(session);
                music.PreviewTempo = 120;
                for (int i = 0; i < 12; i++)
                {
                    music.PreviewTime = (i + .5f) * .125f;
                    player.Combat.RefreshPresentation(i * .1f);
                    flashed.Add(session.Hud.GameplayTextColor);
                    Check(session.Hud.ComboColor == player.Combat.DisplayColor, "Charged text follows every magic flash without a clear event");
                }
                Check(flashed.Count == GamePalette.Colors.Count, "Magic text flashes through the full player palette");
                music.PreviewTime = null;
                Check(player.Combat.Fire() && tongue.IsMagic && player.Combat.MagicCharges == 0,
                    "Fixture spends the charge on a magic shot");
                player.Combat.RefreshPresentation(.21f);
                Check(session.Hud.ComboColor == player.Combat.DisplayColor, "Magic shot keeps the text multicolored after spending the charge");
                tongue.Cancel();
                player.Combat.SetCelebrationColor(GamePalette.Get(EnemyColor.Green));
                Check(session.Hud.ComboColor == GamePalette.Get(EnemyColor.Green), "Text immediately restores the current player color");
                player.Combat.SetCelebrationColor(null);
                typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
                player.Combat.RefreshPresentation(0);
                Check(tongue.TryFire(EnemyColor.Red, 1), "Text fixture starts a returning shot");
                tongue.Tick(1f / 14f, grid);
                Check(player.Combat.ReturnColorPreview.HasValue && session.Hud.GameplayTextColor == player.Combat.AccentColor,
                    "Text follows the reserved return color used by the border and progress bar");

                foreach (var alignment in new[] { TextAnchor.MiddleLeft, TextAnchor.MiddleRight })
                foreach (float width in new[] { 58f, 84f, 130f, 260f })
                foreach (string text in new[] { "SCORE 1,234,567,890", "LEVEL 999", "x9999" })
                {
                    var style = session.Hud.GameplayTextStyle(16, alignment);
                    Check(style.font == Resources.Load<Font>("Fonts/Bungee-Regular") && style.fontStyle == FontStyle.Normal,
                        "All gameplay headings use the original Bungee font weight");
                    var rect = new Rect(0, 0, width, 26);
                    GameplayHud.FitGameplayText(style, text, rect);
                    Check(style.CalcSize(new GUIContent(text)).x * GameplayHud.GameplayTextMaxPulseScale <= width + .01f,
                        "Large values fit the heading at the peak of the beat pulse");
                }
                foreach (int frameRate in new[] { 30, 60, 120 })
                {
                    float beat = 0;
                    for (int frame = 0; frame < frameRate; frame++) beat += 2f / frameRate;
                    Check(Mathf.Abs(GameplayHud.GameplayTextPulseScale(beat) - GameplayHud.GameplayTextMaxPulseScale) < .0001f,
                        "Music-position pulse stays aligned at " + frameRate + " frames per second");
                }
                Check(GameplayHud.GameplayTextPulseScale(.5f) == 1 &&
                    GameplayHud.GameplayTextPulseScale(1) == GameplayHud.GameplayTextMaxPulseScale,
                    "Text expands on the beat and returns to resting size between beats");
                foreach (float width in new[] { 200f, 320f, 540f, 680f })
                {
                    var layout = new GameplayHud.HeaderLayout(10, 20, width, 960, PlayerSurvival.MaxExtraLives, true);
                    var style = session.Hud.GameplayTextStyle(layout.ComboFontSize, TextAnchor.MiddleCenter);
                    GameplayHud.FitGameplayText(style, "x999", layout.Combo);
                    var size = style.CalcSize(new GUIContent("x999"));
                    float peak = GameplayHud.GameplayTextMaxPulseScale * MagicPowerPresentation.TextGrowthScale(GamePalette.Colors.Count, 0);
                    Check(style.fontSize == layout.ComboFontSize && size.x * peak < layout.ComboBox.width &&
                        size.y * peak < layout.ComboBox.height, "x999 fits at full pulse without reducing the multiplier font");
                    var label = session.Hud.GameplayTextStyle(layout.ComboLabelFontSize, TextAnchor.MiddleCenter);
                    Check(label.CalcSize(new GUIContent("COMBO")).x < layout.ComboLabel.width,
                        "The full COMBO caption fits over the upper border");
                }
            });
        }

        private static void CheckGameplayTextLayout()
        {
            foreach (int height in new[] { 320, 540, 844, 1278 })
            foreach (float width in new[] { 140f, 200f, 300f, 440f, 680f })
            foreach (bool pauseVisible in new[] { false, true })
            for (int count = 0; count <= PlayerSurvival.MaxExtraLives; count++)
            {
                var header = new GameplayHud.HeaderLayout(10, 20, width, height, count, pauseVisible);
                float right = 10 + width - (pauseVisible ? 54 : 0);
                Check(header.Level.xMin >= 10 && header.Level.xMin < 20 && header.Level.xMin == header.Score.xMin &&
                    header.Level.yMax < header.Score.yMin, "Level and score share a left edge with level on top");
                Check(header.Score.xMax < header.Lives.xMin && header.Lives.xMax < header.ComboBox.xMin &&
                    header.ComboBox.xMax <= right && header.ComboBox.xMax >= right - 8.01f,
                    "The lives separate the headings from the combo box, leaving room for pause");
                Check(Close(header.Combo.center, header.ComboBox.center) &&
                    Close(header.ComboLabel.center, new Vector2(header.ComboBox.center.x, header.ComboBox.yMin)) &&
                    header.ComboLabel.yMin >= 20 && header.ComboBox.yMax < 20 + PlayerLifeIcons.ProgressOffset(height) - 5,
                    "The multiplier and caption stay centered with clearance above and below the box");
                if (width >= 440 && count <= PlayerSurvival.StartingExtraLives)
                    Check(header.FontSize > (height < 600 ? 16 : 20), "Both headings are larger at typical playfield widths");
                if (count == 0) continue;
                float peak = PlayerLifeIcons.BeatScale(0) * MagicPowerPresentation.TextGrowthScale(GamePalette.Colors.Count, 0);
                var last = PlayerLifeIcons.IconRect(header.Lives, 0, peak);
                Check(last.xMax < header.ComboBox.xMin && last.yMin >= 20 && last.yMax < 20 + PlayerLifeIcons.ProgressOffset(height) - 5,
                    "Even the largest life pulse stays inside the heading and above the pulsing progress bar");
            }
        }

        private static void CheckScoreCalculation()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) InvokeLifecycle(session, "OnEnable");
                try
                {
                    AdvanceCombo(session, 2);
                    var red = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                    player.Combat.RefreshColor();
                    var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                    ProgressionChecks.Add(grid, EnemyColor.Green, 0, 0);
                    Check(player.Combat.Fire(), "Score fixture accepts the shot");
                    long before = session.Progress.Score;
                    grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                    grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                    long earned = session.Progress.Score - before;
                    Check(earned == 70, "Multiple clears in one shot accumulate the awarded points: earned " + earned);
                    tongue.Cancel();
                }
                finally
                {
                    if (!Application.isPlaying) InvokeLifecycle(session, "OnDisable");
                }
            });
        }

        internal static void AdvanceCombo(GameSession session, int streak)
        {
            while (session.Progress.ComboStreak < streak)
            {
                session.Progress.BeginShot();
                session.Progress.RegisterShotColor(EnemyColor.Red);
                session.Progress.FinishShot(true);
                session.Tick(0);
            }
        }

        private static void CheckPlayerShotCombo()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) InvokeLifecycle(session, "OnEnable");
                try
                {
                    var red = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 5);
                    var sentinel = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 5);
                    player.transform.position = new Vector3(red.transform.position.x, player.transform.position.y, 0);
                    player.Combat.RefreshColor(true);
                    Check(player.Combat.Fire(), "First combo shot fires");
                    tongue.Tick(10, grid);
                    Check(session.Progress.Score == 10 && session.Progress.ComboStreak == 1 &&
                        session.Progress.ComboMultiplier == 2, "First hit scores base points and starts the streak");
                    grid.Unregister(sentinel); UnityEngine.Object.DestroyImmediate(sentinel.gameObject);

                    red = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 5);
                    sentinel = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 5);
                    player.transform.position = new Vector3(red.transform.position.x, player.transform.position.y, 0);
                    player.Combat.RefreshColor(true);
                    Check(player.Combat.Fire(), "Second combo shot fires");
                    tongue.Tick(10, grid);
                    Check(session.Progress.Score == 30 && session.Progress.ComboStreak == 2 &&
                        session.Progress.ComboMultiplier == 3, "Second hit uses combo x2 and advances the streak");
                    grid.Unregister(sentinel); UnityEngine.Object.DestroyImmediate(sentinel.gameObject);
                    Check(!player.Combat.Fire() && session.Progress.ComboMultiplier == 3,
                        "Rejected empty-field fire leaves combo intact");

                    var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, GridModel.Columns - 1, 5);
                    player.transform.position = new Vector3(-PlayerMovement.HalfWidth + .1f, player.transform.position.y, 0);
                    player.Combat.RefreshColor(true);
                    Check(player.Combat.Fire() && player.Combat.Colors.ReadyColor == EnemyColor.Blue, "Miss shot fires with a represented color");
                    tongue.Tick(.01f, grid);
                    Check(!tongue.Retracting && !session.Hud.ComboBreak.Active && session.Progress.ComboMultiplier == 3,
                        "The combo remains intact while the missed shot extends");
                    for (int i = 0; i < 200 && !tongue.Retracting; i++) tongue.Tick(.01f, grid);
                    Check(tongue.Retracting && session.Hud.ComboBreak.Active && session.Hud.ComboBreak.Multiplier == 3 &&
                        session.Progress.ComboStreak == 0, "Combo break starts as soon as the tongue begins returning");
                    session.Hud.ComboBreak.Tick(.1f);
                    float breakAge = session.Hud.ComboBreak.Age;
                    tongue.Tick(10, grid);
                    Check(session.Hud.ComboBreak.Age == breakAge, "Tongue arrival does not restart the combo-break animation");
                    Check(grid.View(blue.Id) == blue && session.Progress.ComboStreak == 0 &&
                        session.Progress.ComboMultiplier == 1, "Shot that hits no enemy resets the combo");
                }
                finally
                {
                    if (!Application.isPlaying) InvokeLifecycle(session, "OnDisable");
                    UnityEngine.Object.DestroyImmediate(session);
                }
            });
        }

        private static void CheckLeaderboard()
        {
            var previous = LocalLeaderboard.Entries();
            try
            {
                LocalLeaderboard.Clear();
                Check(LocalLeaderboard.Submit(0, 1) == 0 && LocalLeaderboard.Entries().Count == 0,
                    "Zero scores stay out of the leaderboard");
                Check(LocalLeaderboard.Submit(500, 2) == 1, "First score takes rank one");
                Check(LocalLeaderboard.Submit(250, 3) == 2, "Lower score ranks below");
                Check(LocalLeaderboard.Submit(800, 1) == 1, "Higher score moves to rank one");
                for (int i = 0; i < 8; i++) LocalLeaderboard.Submit(100 + i, 1);
                var entries = LocalLeaderboard.Entries();
                Check(entries.Count == LocalLeaderboard.MaxEntries, "Leaderboard keeps only its top entries");
                for (int i = 1; i < entries.Count; i++)
                    Check(entries[i - 1].Score >= entries[i].Score, "Leaderboard remains sorted");
            }
            finally
            {
                LocalLeaderboard.Replace(previous);
            }
        }

        private static void CheckBackgroundLevelTransition()
        {
            var texture = new Texture2D(8, 8);
            var sprite = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * .5f, 8);
            var cameraObject = new GameObject("Background test camera", typeof(Camera), typeof(GameplayFraming));
            var sessionRoot = new GameObject("Background test session", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            var background = new GameObject("Background test stars", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            try
            {
                background.sprite = sprite;
                var session = sessionRoot.AddComponent<GameSession>();
                var framing = cameraObject.GetComponent<GameplayFraming>();
                Check(framing.Background.SolidBlackBackground, "Solid black is the default background");
                framing.Background.SolidBlackBackground = false;
                framing.Background.SetBackground(background);
                framing.SetSession(session);
                framing.Background.Tick(0);
                var start = background.transform.localPosition;
                var firstSprite = background.sprite;
                Check(framing.Background.DisplayedLevel == 1 && framing.Background.DisplayedBackgroundIndex == 0 &&
                    Close(background.color, GameplayBackground.TintForLevel(1)), "Background starts at the first generated level-one starfield");
                framing.Background.TriggerWaveSpawnEffect();
                framing.Background.Tick(.35f);
                Check(framing.Background.WavePulseRemaining > 0 && framing.Background.LevelTransitionRemaining == 0 &&
                    background.sprite == firstSprite && !Close(background.color, GameplayBackground.TintForLevel(1)),
                    "Wave spawn pulse brightens the current starfield without changing level backgrounds");
                framing.Background.Tick(2f);
                Check(framing.Background.WavePulseRemaining == 0 && Close(background.color, GameplayBackground.TintForLevel(1)),
                    "Wave spawn pulse settles back to the level tint");
                float levelOneStart = framing.Background.BackgroundSpinAngle;
                framing.Background.Tick(1f);
                float levelOneSpin = Mathf.Abs(framing.Background.BackgroundSpinAngle - levelOneStart);
                int levelOneDirection = framing.Background.SpinDirection;
                ProgressionChecks.PrepareFinalFleet(session.Progress);
                session.Progress.RegisterClear(1, true);
                framing.Background.Tick(.2f);
                Check(framing.Background.DisplayedLevel == 2 && framing.Background.LevelTransitionRemaining > 0 &&
                    framing.Background.DisplayedBackgroundIndex == 1 && background.sprite != firstSprite &&
                    framing.Background.SpinDirection == -levelOneDirection, "Level change starts a new starfield and reverses spin");
                framing.Background.Tick(2f);
                Check(framing.Background.LevelTransitionRemaining == 0 && Close(background.color, GameplayBackground.TintForLevel(2)),
                    "Cross-fade settles on the new level tint");
                float levelTwoStart = framing.Background.BackgroundSpinAngle;
                framing.Background.Tick(1f);
                float levelTwoSpin = Mathf.Abs(framing.Background.BackgroundSpinAngle - levelTwoStart);
                Check(levelTwoSpin > levelOneSpin, "Higher levels spin faster than the level-one baseline");
                Check(Vector3.Distance(start, background.transform.localPosition) > .001f,
                    "Background drifts over time");
                framing.Background.SolidBlackBackground = true;
                ProgressionChecks.PrepareFinalFleet(session.Progress);
                session.Progress.RegisterClear(1, true);
                framing.Background.TriggerWaveSpawnEffect(); framing.Background.Tick(.1f);
                var camera = cameraObject.GetComponent<Camera>();
                Check(camera.clearFlags == CameraClearFlags.SolidColor && camera.backgroundColor == Color.black &&
                    !background.enabled && framing.Background.WavePulseRemaining == 0 && framing.Background.LevelTransitionRemaining == 0,
                    "Black background keeps ordinary starfields hidden without running a level transition");
                foreach (var layer in UnityEngine.Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                    if (layer.name == background.name + " Crossfade")
                        Check(!layer.enabled, "Old starfield crossfade is hidden in black mode");
                CheckBackgroundSession(framing, background, session);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(background.gameObject);
                UnityEngine.Object.DestroyImmediate(sessionRoot);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(sprite);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        private static void CheckBackgroundSession(GameplayFraming framing, SpriteRenderer background, GameSession original)
        {
            original.Progress.Reset(1);
            original.LevelCatalog = new LevelCatalog { levels = new[] { new LevelDefinition { backgroundImage = background.sprite } } };
            if (original.TryGetComponent<GameplayMusicPlayer>(out var originalMusic)) originalMusic.PreviewTime = 0;
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) InvokeLifecycle(session, "OnEnable");
                try
                {
                    session.LevelCatalog = original.LevelCatalog;
                    var music = grid.GetComponent<GameplayMusicPlayer>();
                    music.PreviewTempo = 120;
                    music.PreviewTime = .25f;
                    Check(tongue.TryFire(EnemyColor.Red, 1, true), "Second session starts a magic shot");
                    var properties = new MaterialPropertyBlock();
                    framing.SetSession(session);
                    background.GetPropertyBlock(properties);
                    Check(Mathf.Approximately(properties.GetVector("_BeatFlash").x, 0) &&
                        Close(background.color, GamePalette.MagicFlashColor(music, Time.time)),
                        "The second session shows its offbeat and magic tint");

                    framing.SetSession(original);
                    background.GetPropertyBlock(properties);
                    Check(Mathf.Approximately(properties.GetVector("_BeatFlash").x, 1) &&
                        Close(background.color, GameplayBackground.TintForLevel(1)),
                        "Switching back restores the original beat and tint while the other player still has magic");
                }
                finally { if (!Application.isPlaying) InvokeLifecycle(session, "OnDisable"); }
            });
        }

        private static bool Close(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) + Mathf.Abs(a.a - b.a) < .01f;
        private static bool Close(Vector2 a, Vector2 b) => Vector2.Distance(a, b) < .01f;
        private static bool Close(Rect a, Rect b) =>
            Close(a.position, b.position) && Close(a.size, b.size);

        private static bool ComboMilestoneActive(GameSession session) =>
            ComboMilestoneMultiplier(session) > 1 && ComboMilestoneElapsed(session) < GameplayHud.ComboMilestoneAnimationSeconds;
        private static int ComboMilestoneMultiplier(GameSession session) => (int)typeof(GameplayHud)
            .GetField("comboMilestoneMultiplier", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .GetValue(session.Hud);
        private static float ComboMilestoneElapsed(GameSession session) => (float)typeof(GameplayHud)
            .GetField("comboMilestoneElapsed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .GetValue(session.Hud);

        private static void InvokeLifecycle(GameSession session, string method) => typeof(GameSession)
            .GetMethod(method, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
            .Invoke(session, null);

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Combo/leaderboard/background check failed: " + message);
        }
    }
}
