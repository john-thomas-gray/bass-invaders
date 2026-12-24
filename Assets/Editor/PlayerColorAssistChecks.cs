using System;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayerColorAssistChecks
    {
        public static void Run()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Red, 0, 2);
                player.Combat.RefreshColor();
                Add(grid, EnemyColor.Red, 1, 2);
                Add(grid, EnemyColor.Blue, 0, 3);
                Add(grid, EnemyColor.Blue, 1, 3);
                var blue = Add(grid, EnemyColor.Blue, 2, 3);
                var green = Add(grid, EnemyColor.Green, 4, 1);
                grid.RefreshSpecials();
                SpecialEnemyChecks.FinishSpecialShields(grid);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Green }),
                    "Every Red immediately above special Blues is excluded; exposed Green remains eligible");
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red && player.Combat.DisplayColor == EnemyPalette.Get(EnemyColor.Red),
                    "A newly blocked color stays loaded and visible");
                var inFlight = player.Combat.Colors.ReadyColor.Value;
                Check(player.Combat.Fire(), "Existing color can still fire");
                player.Combat.RefreshColor(true);
                Check(player.Combat.Colors.ReadyColor == inFlight && tongue.ShotColor == inFlight,
                    "Assistance never changes an in-flight shot");
                tongue.Cancel();
                for (int i = 0; i < 80; i++)
                { player.Combat.RefreshColor(true); Check(player.Combat.Colors.ReadyColor != EnemyColor.Red, "Rerolls exclude blocked-only colors"); }

                var exposed = Add(grid, EnemyColor.Red, 3, 0);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Red), "One unblocked enemy restores the entire color");
                Remove(grid, exposed);
                Remove(grid, green);
                grid.TryMove(blue.Id, 2, 4);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue }),
                    "Only Blue remains when every other enemy is directly blocked");
                for (int i = 0; i < 20; i++)
                { player.Combat.RefreshColor(true); Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue, "Blocked-only colors cannot be selected"); }
                Add(grid, EnemyColor.Green, 4, 0);
                grid.SetColor(grid.Model.At(0, 3).Id, EnemyColor.Purple);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Red), "Changing a blocking Blue releases that color immediately");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Red, 2, 1);
                player.Combat.RefreshColor();
                AddSpecialBlues(grid, Enumerable.Range(0, GridModel.Columns)
                    .Select(column => new Vector2Int(column, 3)).ToArray());
                for (int frame = 0; frame < 60; frame++) player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red && CloseColor(player.Combat.DisplayColor, EnemyPalette.Get(EnemyColor.Red)),
                    "A complete Blue wall cannot change the idle player");
                Check(player.Combat.Fire() && tongue.ShotColor == EnemyColor.Red && player.Combat.ReturnColorPreview == EnemyColor.Blue,
                    "The shot uses the held Red and reserves Blue for the return");
                for (int frame = 0; tongue.Active && frame < 180; frame++)
                    tongue.Tick(1f / 60, grid);
                Check(!tongue.Active && player.Combat.Colors.ReadyColor == EnemyColor.Blue &&
                    CloseColor(player.Combat.DisplayColor, EnemyPalette.Get(EnemyColor.Blue)),
                    "Retraction commits the only eligible next color");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Red, 2, 1);
                player.Combat.RefreshColor();
                AddSpecialBlues(grid, Enumerable.Range(0, GridModel.Columns)
                    .Select(column => new Vector2Int(column, 3)).ToArray());
                Check(player.Survival.Hit() && player.Combat.Colors.ReadyColor == EnemyColor.Blue,
                    "An idle death can choose the only eligible replacement color");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Blue, 0, 3);
                Add(grid, EnemyColor.Red, 0, 2);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Red), "An ordinary Blue does not block color selection");
                Add(grid, EnemyColor.Blue, 1, 3);
                Add(grid, EnemyColor.Blue, 2, 3);
                Add(grid, EnemyColor.Green, 4, 0);
                grid.RefreshSpecials();
                SpecialEnemyChecks.FinishSpecialShields(grid);
                grid.TryMove(grid.Model.At(0, 2).Id, 0, 1);
                Check(!grid.SelectablePlayerColors().Contains(EnemyColor.Red), "A gap behind a shield does not make the column hittable");
                var yellow = Add(grid, EnemyColor.Yellow, 3, 0);
                Check(grid.Model.BeginImitation(yellow.Id, grid.Model.At(4, 0).Id), "Yellow starts transforming");
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Yellow), "Yellow remains selectable during copying windup");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Check(grid.SelectablePlayerColors().Count == 0, "Empty fleets do not invent Blue");
                player.Combat.Colors.PrepareNextWave(new[] { EnemyColor.Red });
                Add(grid, EnemyColor.Red, 0, 0);
                Add(grid, EnemyColor.Blue, 0, 1);
                Add(grid, EnemyColor.Blue, 1, 1);
                Add(grid, EnemyColor.Blue, 2, 1);
                grid.RefreshSpecials();
                SpecialEnemyChecks.FinishSpecialShields(grid);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red, "An arriving front line keeps the reserved color loaded");
                Check(player.Combat.Fire() && tongue.ShotColor == EnemyColor.Red && player.Combat.ReturnColorPreview == EnemyColor.Blue,
                    "The first return rechecks the reserved color against the arriving front line");
            });
            CheckShotColorChanges();
            CheckReachableColumns();
            CheckBarriers();
            CheckMixedShieldLines();
            CheckWeights();
            CheckGreenPopulationBias();
            CheckPlannedWeights();
            CheckReturnPreview();
            Debug.Log("Player color assistance checks passed: mixed shield lines, diagonal/vertical paths, gaps, exposed targets, count/row weights, line-length bias, rerolls and refill selection.");
        }

        public static void RunFadeRegression()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            Run();
            PlayfieldFrameChecks.Run();
            DeflectedTongueChecks.Run();
            TongueTipChecks.CheckCollisions();
            foreach (float tempo in new[] { 90f, 120f, 180f })
            foreach (int frameRate in new[] { 30, 60, 120 })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTime = 0;
                music.PreviewTempo = tempo;
                Add(grid, EnemyColor.Blue, 0, 0);
                typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
                player.Combat.RefreshPresentation(0);
                tongue.TryFire(EnemyColor.Red, 1);
                float beat = music.SecondsForBeats(1);
                float elapsed = 0;
                while (elapsed < beat * .5f - .00001f)
                {
                    float step = Mathf.Min(1f / frameRate, beat * .5f - elapsed);
                    tongue.Tick(step, grid);
                    elapsed += step;
                }
                var halfway = Color.Lerp(EnemyPalette.Get(EnemyColor.Red), EnemyPalette.Get(EnemyColor.Blue), .5f);
                Check(CloseColor(player.Combat.AccentColor, halfway), "Accent fade retains its original one-beat timing across frame rates and tempos");
                tongue.Tick(beat * .5f, grid);
                Check(CloseColor(player.Combat.AccentColor, EnemyPalette.Get(EnemyColor.Blue)), "Short returns retain the one-beat accent fade");
            });
            foreach (int frameRate in new[] { 30, 60, 120 })
            foreach (bool magic in new[] { false, true })
            foreach (float length in new[] { 1f, 10f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Blue, 0, 0);
                tongue.TryFire(EnemyColor.Red, length, magic);
                tongue.Tick(length / (magic ? 56 : 14), grid);
                var line = tongue.GetComponent<LineRenderer>();
                player.Combat.RefreshPresentation(0);
                Check(tongue.Retracting && CloseColor(line.startColor, EnemyPalette.Get(EnemyColor.Red)) &&
                    CloseColor(player.Combat.DisplayColor, line.startColor),
                    "Player and tongue keep the shot color until retraction starts");
                float returnSeconds = tongue.RemainingReturnSeconds;
                float elapsed = 0;
                while (elapsed < returnSeconds * .375f - .000001f)
                {
                    float step = Mathf.Min(1f / frameRate, returnSeconds * .375f - elapsed);
                    tongue.Tick(step, grid);
                    elapsed += step;
                }
                Check(CloseColor(line.startColor, Color.Lerp(EnemyPalette.Get(EnemyColor.Red), EnemyPalette.Get(EnemyColor.Blue), .5f)),
                    "Tongue is halfway through its fade at 37.5% retraction across lengths, speeds and frame rates");
                player.Combat.RefreshPresentation(0);
                Check(CloseColor(player.Combat.DisplayColor, line.startColor), "Player and tongue share the halfway color");
                if (magic)
                {
                    player.Combat.RefreshPresentation(.2f);
                    var flash = EnemyPalette.Get(EnemyPalette.CycleColor(2));
                    Check(CloseColor(player.Combat.DisplayColor, Color.Lerp(flash, EnemyPalette.Get(EnemyColor.Blue), .5f)),
                        "Magic retains its existing color-cycle timing during the shared fade");
                }
                tongue.Tick(returnSeconds * .375f, grid);
                player.Combat.RefreshPresentation(0);
                Check(tongue.Active && CloseColor(player.Combat.DisplayColor, line.startColor) &&
                    CloseColor(line.startColor, EnemyPalette.Get(EnemyColor.Blue)) &&
                    CloseColor(tongue.TipBulb.color, EnemyPalette.Get(EnemyColor.Blue)),
                    "Player, tongue and tip finish changing color at 75% retraction");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var enemy = Add(grid, EnemyColor.Blue, 0, 0);
                typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
                player.Combat.RefreshPresentation(0);
                tongue.TryFire(EnemyColor.Red, 10);
                float beat = AbilityBeatClock.DefaultBeatSeconds;
                tongue.Tick(beat / 4, grid);
                var before = player.Combat.AccentColor;
                var lineBefore = tongue.GetComponent<LineRenderer>().startColor;
                grid.SetColor(enemy.Id, EnemyColor.Green);
                player.Combat.RefreshColor();
                Check(player.Combat.ReturnColorPreview == EnemyColor.Green && CloseColor(player.Combat.AccentColor, before) &&
                    CloseColor(tongue.GetComponent<LineRenderer>().startColor, lineBefore),
                    "Changing an unavailable preview preserves the current tint");
                tongue.Tick(beat * .75f, grid);
                Check(!tongue.Retracting && CloseColor(player.Combat.AccentColor, EnemyPalette.Get(EnemyColor.Green)) &&
                    CloseColor(tongue.GetComponent<LineRenderer>().startColor, lineBefore),
                    "Accent keeps its original one-beat deadline while the tongue waits for retraction");
                tongue.Tick((10 - tongue.Length) / 14, grid);
                tongue.Tick(tongue.RemainingReturnSeconds * .75f, grid);
                Check(CloseColor(player.Combat.AccentColor, EnemyPalette.Get(EnemyColor.Green)),
                    "An updated preview finishes at 75% retraction");
            });
            CheckMagicMissReturn();
            CheckActualReturnLength();
            CaptureReturnFade();
            Debug.Log("Next-color fade regression checks passed at 30, 60 and 120 frames per second and 90, 120 and 180 beats per minute.");
        }

        private static void CheckMagicMissReturn()
        {
            foreach (int frameRate in new[] { 30, 60, 120 })
            foreach (float length in new[] { 1f, 10f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Blue, 4, 0);
                var line = tongue.GetComponent<LineRenderer>();
                line.startWidth = .075f; line.endWidth = .11f;
                tongue.TryFire(EnemyColor.Red, length, true);
                var rainbow = line.colorGradient;
                Check(tongue.ReturnSpeed == 80 && Mathf.Abs(line.startWidth - .15f) < .00001f,
                    "Magic retains its fast, wide outward shot");
                tongue.Tick(length / 56, grid);
                Check(tongue.Retracting && tongue.ReturnSpeed == 20 && Mathf.Abs(tongue.Length - length) < .0001f,
                    "A missed magic shot turns around at normal tongue speed");
                float returnSeconds = tongue.RemainingReturnSeconds;
                void AdvanceTo(float fraction)
                {
                    float remaining = length * (1 - fraction);
                    for (int frame = 0; tongue.Length > remaining + .000001f && frame < 1000; frame++)
                        tongue.Tick(Mathf.Min(1f / frameRate, (tongue.Length - remaining) / tongue.ReturnSpeed), grid);
                }
                AdvanceTo(.375f);
                Check(Mathf.Abs(line.startWidth - .1125f) < .00001f && Mathf.Abs(line.endWidth - .165f) < .00001f &&
                    CloseColor(line.colorGradient.Evaluate(.5f), Color.Lerp(rainbow.Evaluate(.5f), EnemyPalette.Get(EnemyColor.Blue), .5f)),
                    "Missed magic size and rainbow tint reach halfway together after 37.5% retraction");
                Check(Mathf.Abs(tongue.TipBulb.transform.localScale.x - line.endWidth * TongueShot.TipBulbWidthMultiplier) < .00001f,
                    "The tip shrinks with the returning tongue");
                float width = line.startWidth, distance = tongue.Length;
                tongue.Tick(0, grid); tongue.Tick(-1, grid);
                Check(line.startWidth == width && tongue.Length == distance, "Pause freezes both the return and its transformation");
                AdvanceTo(.75f);
                Check(tongue.Active && Mathf.Abs(tongue.Length - length * .25f) < .0001f &&
                    Mathf.Abs(line.startWidth - .075f) < .00001f && Mathf.Abs(line.endWidth - .11f) < .00001f &&
                    CloseColor(line.colorGradient.Evaluate(.5f), EnemyPalette.Get(EnemyColor.Blue)),
                    "The tongue reaches normal size and color at the normal shot's 75%-returned deadline");
                tongue.Tick(returnSeconds, grid);
                Check(!tongue.Active && !tongue.TipBulb.enabled, "Normal-speed return finishes and hides its tip");
                tongue.TryFire(EnemyColor.Blue, length);
                Check(tongue.ReturnSpeed == 20 && Mathf.Abs(line.startWidth - .075f) < .00001f,
                    "A subsequent normal shot retains its authored size and speed");
                tongue.Cancel(); tongue.TryFire(EnemyColor.Red, length, true);
                tongue.Tick(length / 56, grid); AdvanceTo(.375f);
                width = line.startWidth;
                tongue.SetReturnColor(EnemyColor.Red, false);
                Check(line.startWidth == width, "A changed return color cannot snap the shrinking tongue back to magic width");
                AdvanceTo(.75f);
                Check(Mathf.Abs(line.startWidth - .075f) < .00001f && CloseColor(line.startColor, EnemyPalette.Get(EnemyColor.Red)),
                    "Retargeted width and color still finish at 75% retraction");
                tongue.Cancel(); tongue.TryFire(EnemyColor.Blue, length, true);
                Check(tongue.ReturnSpeed == 80 && Mathf.Abs(line.startWidth - .15f) < .00001f,
                    "Canceling a transforming miss cannot slow or shrink the next magic shot");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var target = Add(grid, EnemyColor.Red, 2, 2);
                int targetId = target.Id;
                Add(grid, EnemyColor.Blue, 4, 0);
                player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
                var line = tongue.GetComponent<LineRenderer>(); line.startWidth = .075f; line.endWidth = .11f;
                tongue.TryFire(EnemyColor.Red, 10, true);
                for (int frame = 0; !tongue.Retracting && frame < 1000; frame++) tongue.Tick(.001f, grid);
                Check(grid.View(targetId) == null && tongue.MagicMultiplier == 0 && tongue.ReturnSpeed == 80 &&
                    Mathf.Abs(line.startWidth - .15f) < .00001f,
                    "A singleton hit is successful magic even though it earns no multiplier");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Blue, 4, 0);
                tongue.TryFire(EnemyColor.Red, 10, true);
                tongue.Tick(.25f, grid);
                Check(tongue.Retracting && Mathf.Abs(tongue.Length - (10 - (.25f - 10f / 56) * 20)) < .0001f,
                    "A long frame switches from fast extension to normal return at the exact turning point");
            });
        }

        private static void CheckActualReturnLength()
        {
            foreach (string stop in new[] { "hit", "shield", "magic-clear", "empty-fleet" })
            foreach (int frameRate in new[] { 30, 60, 120 })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                bool magic = stop == "magic-clear";
                var target = Add(grid, stop == "shield" ? EnemyColor.Blue : EnemyColor.Red, 2, 2);
                if (stop == "shield")
                {
                    var shield = target.GetComponent<EnemyAbilities>();
                    shield.Tick(shield.CooldownRemaining + EnemyAbilities.DefaultShieldTraceSeconds);
                    Check(shield.ShieldActive, "Early-return fixture powers up its ordinary shield");
                }
                player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
                float startingLength = 0;
                tongue.RetractionStarted += () =>
                {
                    startingLength = tongue.Length;
                    // Fix the visual destination so these checks isolate the return distance.
                    tongue.SetReturnColor(EnemyColor.Blue, false);
                };
                tongue.TryFire(EnemyColor.Red, 20, magic);
                if (stop == "empty-fleet")
                {
                    tongue.Tick(.1f, grid);
                    Remove(grid, target);
                }
                for (int frame = 0; tongue.Active && !tongue.Retracting && frame < 1000; frame++)
                    tongue.Tick(1f / 120, grid);
                Check(tongue.Retracting && startingLength > 0 && startingLength < 10,
                    "Retraction begins at the actual early-stop length, well before the possible 20-unit reach: " + stop);
                void RetractTo(float remainingFraction)
                {
                    float remaining = startingLength * remainingFraction;
                    for (int frame = 0; tongue.Active && tongue.Length > remaining + .000001f && frame < 1000; frame++)
                        tongue.Tick(Mathf.Min(1f / frameRate, (tongue.Length - remaining) / tongue.ReturnSpeed), grid);
                    Check(tongue.Active && Mathf.Abs(tongue.Length - remaining) < .0001f,
                        "The tongue remains visible at the requested fraction of its actual starting length");
                    player.Combat.RefreshPresentation(0);
                }
                RetractTo(.625f);
                var halfway = Color.Lerp(EnemyPalette.Get(EnemyColor.Red), EnemyPalette.Get(EnemyColor.Blue), .5f);
                Check(CloseColor(tongue.GetComponent<LineRenderer>().startColor, halfway) &&
                    CloseColor(player.Combat.DisplayColor, halfway),
                    "Player and tongue reach half their fade after retracting 37.5% of the actual starting length: " + stop);
                RetractTo(.25f);
                Check(CloseColor(tongue.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(EnemyColor.Blue)) &&
                    CloseColor(player.Combat.DisplayColor, EnemyPalette.Get(EnemyColor.Blue)),
                    "Both finish changing when only 25% of the actual retraction-start length remains: " + stop);
            });
        }

        private static void CaptureReturnFade()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var grid = GameObject.Find("Enemy Grid").GetComponent<EnemyGrid>();
            var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
            var music = grid.GetComponent<GameplayMusicPlayer>();
            music.PreviewTime = 0;
            music.PreviewTempo = 120;
            for (int row = 0; row < 2; row++)
                for (int column = 0; column < GridModel.Columns; column++) Add(grid, EnemyColor.Blue, column, row);
            var tongue = player.Tongue;
            player.Configure(grid, tongue, CharacterVisuals.Ensure(player.gameObject).Body);
            typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
            player.Combat.RefreshPresentation(0);
            tongue.TryFire(EnemyColor.Red, 10);
            var frame = GameObject.Find("Playfield Border").GetComponent<PlayfieldFrame>();
            frame.Configure(player);
            tongue.Tick(10f / 14);
            float returnSeconds = tongue.RemainingReturnSeconds;
            for (int phase = 0; phase < 3; phase++)
            {
                if (phase > 0) tongue.Tick(returnSeconds * .375f);
                player.Combat.RefreshPresentation(0);
                frame.Refresh();
                GameplayChecks.Capture(1280, 720, "next-color-fade-desktop-" + phase);
                GameplayChecks.Capture(390, 844, "next-color-fade-phone-" + phase);
            }
        }

        private static void CheckReturnPreview()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Blue, 0, 0);
                typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
                player.Combat.RefreshPresentation(0);
                Check(tongue.TryFire(EnemyColor.Red, 10), "Preview fixture fires Red");
                var line = tongue.GetComponent<LineRenderer>();
                Check(player.Combat.ReturnColorPreview == EnemyColor.Blue && tongue.ReturnPreviewFading,
                    "The next color is reserved at firing");
                tongue.Tick(AbilityBeatClock.DefaultBeatSeconds / 2, grid);
                var halfway = Color.Lerp(EnemyPalette.Get(EnemyColor.Red), EnemyPalette.Get(EnemyColor.Blue), .5f);
                Check(!tongue.Retracting && CloseColor(line.startColor, EnemyPalette.Get(EnemyColor.Red)) &&
                    CloseColor(player.Combat.AccentColor, halfway),
                    "Tongue keeps the shot color while the accent continues its one-beat fade");
                tongue.Tick(AbilityBeatClock.DefaultBeatSeconds / 2, grid);
                Check(!tongue.Retracting && CloseColor(line.startColor, EnemyPalette.Get(EnemyColor.Red)) &&
                    CloseColor(player.Combat.AccentColor, EnemyPalette.Get(EnemyColor.Blue)),
                    "Accent finishes after one beat while the extending tongue keeps its shot color");
                tongue.Tick((10 - tongue.Length) / 14, grid);
                float returnSeconds = tongue.RemainingReturnSeconds;
                tongue.Tick(returnSeconds * .375f, grid);
                Check(tongue.Retracting && CloseColor(line.startColor, halfway) && tongue.ShotColor == EnemyColor.Red,
                    "The preview fades during retraction without changing the combat color");
                tongue.Tick(returnSeconds * .375f, grid);
                Check(tongue.Active && CloseColor(line.startColor, EnemyPalette.Get(EnemyColor.Blue)),
                    "The fade completes at 75% retraction");
                tongue.Tick(10, grid);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue && CloseColor(player.Combat.DisplayColor, line.startColor),
                    "Player takes the preview color when retraction finishes");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var target = Add(grid, EnemyColor.Red, 2, 0);
                player.Combat.RefreshColor();
                Add(grid, EnemyColor.Blue, 4, 0);
                player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
                Check(player.Combat.Fire(), "Color-clear preview fires");
                while (tongue.Active && !tongue.Retracting) tongue.Tick(.005f, grid);
                Check(tongue.Active && player.Combat.MagicCharges > 0 && !tongue.IsMagic &&
                    tongue.GetComponent<LineRenderer>().colorGradient.colorKeys.Length == 5 &&
                    tongue.GetComponent<LineRenderer>().positionCount == 33 &&
                    !CloseColor(tongue.TipBulb.color, EnemyPalette.Get(EnemyColor.Purple)),
                    "The first returning frame starts fading the tongue and tip toward the rainbow");
                tongue.Tick(10, grid);
                player.transform.position = new Vector3(-2.9f, -4.6f, 0);
                Check(player.Combat.Fire() && tongue.IsMagic && player.Combat.MagicCharges == 0, "Next shot spends the magic charge");
                while (tongue.Active && !tongue.Retracting) tongue.Tick(.005f, grid);
                tongue.Tick(tongue.RemainingReturnSeconds * .1f, grid);
                Check(tongue.Active && tongue.IsMagic && tongue.ReturnSpeed == 20 && player.Combat.ReturnColorPreview == EnemyColor.Blue &&
                    !CloseColor(tongue.GetComponent<LineRenderer>().endColor, EnemyPalette.Get(EnemyColor.Purple)),
                    "Missed magic fades toward the next ordinary color at normal return speed while retaining its shot identity");
                tongue.Tick(10, grid);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue, "Spent magic preview matches the next player color");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var enemy = Add(grid, EnemyColor.Red, 0, 0);
                player.Combat.RefreshColor(); player.Combat.Fire(); tongue.Tick(.1f, grid);
                Remove(grid, enemy);
                player.Combat.Colors.PrepareNextWave(new[] { EnemyColor.Blue }, EnemyColor.Blue);
                tongue.Tick(.001f, grid);
                Check(tongue.Retracting && player.Combat.ReturnColorPreview == EnemyColor.Blue && tongue.ReturnPreviewFading,
                    "Empty-fleet return previews the reserved next-wave color");
                tongue.Tick(10, grid);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue, "Next-wave reservation survives retraction");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Red, 0, 0);
                Add(grid, EnemyColor.Blue, 2, 0);
                Add(grid, EnemyColor.Green, 4, 0);
                player.Combat.RefreshColor(); player.transform.position = new Vector3(-2.9f, -4.6f, 0);
                player.Combat.Fire();
                while (tongue.Active && !tongue.Retracting) tongue.Tick(.005f, grid);
                var preview = tongue.GetComponent<LineRenderer>().startColor;
                var reserved = player.Combat.ReturnColorPreview;
                for (int i = 0; i < 20; i++) player.Combat.RefreshColor(true);
                Check(tongue.GetComponent<LineRenderer>().startColor == preview, "Repeated refreshes do not reroll a valid returning preview");
                tongue.Tick(10, grid);
                Check(CloseColor(player.Combat.DisplayColor, EnemyPalette.Get(reserved.Value)), "Completing a return never rerolls the reserved valid color");
            });
        }

        private static bool CloseColor(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < .015f;

        private static void CheckShotColorChanges()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Red, 0, 0);
                player.Combat.RefreshColor();
                Check(player.Combat.Fire() && player.Combat.ReturnColorPreview == EnemyColor.Red,
                    "The only remaining color can repeat");
                var blue = Add(grid, EnemyColor.Blue, 5, 0);
                player.Combat.RefreshColor();
                Check(player.Combat.ReturnColorPreview == EnemyColor.Blue,
                    "A newly available alternative replaces a same-color preview");
                tongue.Tick(10, grid);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue, "The return commits the new color");

                for (int i = 0; i < 20; i++)
                {
                    var fired = player.Combat.Colors.ReadyColor;
                    Check(player.Combat.Fire() && player.Combat.ReturnColorPreview != fired,
                        "Every shot reserves a different color while both colors remain");
                    tongue.Tick(10, grid);
                    Check(player.Combat.Colors.ReadyColor != fired && grid.Model.Count == 2,
                        "Even a missed shot changes color on return");
                }

                Check(player.Combat.Fire() && player.Combat.ReturnColorPreview == EnemyColor.Red,
                    "Blue reserves Red before the fleet changes");
                Remove(grid, blue);
                tongue.Tick(10, grid);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red,
                    "The only remaining color replaces the fired color");
                Check(player.Combat.Fire() && player.Combat.ReturnColorPreview == EnemyColor.Red,
                    "Red can repeat once it is the only remaining color");
                tongue.Tick(10, grid);
            });
        }

        private static void CheckReachableColumns()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                grid.transform.position = Vector3.up * 3;
                Add(grid, EnemyColor.Red, 0, 0);
                Add(grid, EnemyColor.Green, 2, 0);
                Add(grid, EnemyColor.Purple, 3, 0);
                Add(grid, EnemyColor.Orange, 5, 0);
                Add(grid, EnemyColor.Blue, 1, GridModel.Rows - 1);
                Add(grid, EnemyColor.Blue, 4, GridModel.Rows - 1);
                player.transform.position = new Vector3(0, -4.6f, 0);
                for (int i = 0; i < 80; i++)
                {
                    player.Combat.RefreshColor(true);
                    Check(player.Combat.Colors.ReadyColor == EnemyColor.Green || player.Combat.Colors.ReadyColor == EnemyColor.Purple,
                        "Center lane rolls only colors in columns reachable between bottom-row blockers");
                }
                var centerColor = player.Combat.Colors.ReadyColor.Value;
                player.transform.position = new Vector3(-2.8f, -4.6f, 0);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == centerColor && player.Combat.Fire() &&
                    (player.Combat.ReturnColorPreview == EnemyColor.Red || player.Combat.ReturnColorPreview == EnemyColor.Orange),
                    "Moving to the wrapped edge lane changes which colors the next shot can reserve");
            });
        }

        private static void CheckBarriers()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var barrier = AddSpecialBlues(grid, Enumerable.Range(0, 6).Select(x => new Vector2Int(x, 4)).ToArray());
                Add(grid, EnemyColor.Red, 2, 1);
                Add(grid, EnemyColor.Purple, 0, 1);
                Add(grid, EnemyColor.Purple, 0, 6);
                Add(grid, EnemyColor.Green, 4, 7);
                var weights = grid.PlayerColorWeights();
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple }),
                    "A full Blue barrier excludes colors only above it, even with enemies in front");
                Check(weights[EnemyColor.Blue] == 210 && weights[EnemyColor.Purple] == 9 && weights[EnemyColor.Green] == 8,
                    "Six connected shield enemies get seven times their base weight while a four-row fleet receives no population bonus");
                for (int i = 0; i < 100; i++)
                { player.Combat.RefreshColor(true); Check(player.Combat.Colors.ReadyColor != EnemyColor.Red, "Barrier filtering reaches actual player rerolls"); }
                Remove(grid, barrier[2]);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Red) && grid.PlayerColorWeights()[EnemyColor.Blue] == 90,
                    "Breaking the wall opens its column and reduces the shield-line bonus");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                AddSpecialBlues(grid, Enumerable.Range(0, 6).Select(x => new Vector2Int(x, x + 2)).ToArray());
                Add(grid, EnemyColor.Red, 3, 0);
                Add(grid, EnemyColor.Green, 0, 3);
                Add(grid, EnemyColor.Purple, 5, 8);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple }),
                    "Diagonal contact forms a wall; below means below the wall in that enemy's column");
                grid.SetColor(grid.Model.At(3, 5).Id, EnemyColor.Yellow);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Red), "A converted barrier member opens the diagonal wall immediately");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                AddSpecialBlues(grid, new[] {
                    new Vector2Int(0, 2), new Vector2Int(1, 2), new Vector2Int(1, 3), new Vector2Int(1, 4),
                    new Vector2Int(2, 5), new Vector2Int(3, 4), new Vector2Int(4, 4), new Vector2Int(5, 5)
                });
                Add(grid, EnemyColor.Red, 2, 0);
                Add(grid, EnemyColor.Green, 0, 3);
                Add(grid, EnemyColor.Yellow, 5, 6);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Green, EnemyColor.Yellow }),
                    "Horizontal, vertical and diagonal segments can form one continuous barrier");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                AddSpecialBlues(grid, Enumerable.Range(0, 6).Select(x => new Vector2Int(x, x % 2 == 0 ? 2 : 6)).ToArray());
                Add(grid, EnemyColor.Red, 0, 0);
                Check(!grid.SelectablePlayerColors().Contains(EnemyColor.Red) && grid.PlayerColorWeights()[EnemyColor.Blue] == 60,
                    "Disconnected shields still block their own columns and only receive single-member bonuses");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                for (int x = 0; x < 6; x++) Add(grid, EnemyColor.Blue, x, 4);
                Add(grid, EnemyColor.Red, 2, 0);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Red) && grid.PlayerColorWeights()[EnemyColor.Blue] == 30,
                    "Ordinary Blues neither create a wall nor receive the barrier bonus");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                AddSpecialBlues(grid, Enumerable.Range(1, 5).Select(x => new Vector2Int(x, 4)).ToArray());
                Add(grid, EnemyColor.Red, 2, 0);
                Add(grid, EnemyColor.Green, 4, 6);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Green }),
                    "A shifted five-column fleet uses its occupied width, not unused edge columns");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var positions = Enumerable.Range(0, 6).Select(x => new Vector2Int(x, 3))
                    .Concat(Enumerable.Range(0, 6).Select(x => new Vector2Int(x, 6))).ToArray();
                AddSpecialBlues(grid, positions);
                Add(grid, EnemyColor.Red, 0, 4);
                Add(grid, EnemyColor.Green, 0, 7);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Green }),
                    "With two barriers, only enemies beneath the nearer wall are eligible");
            });

            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                AddSpecialBlues(grid, Enumerable.Range(0, 6).Select(x => new Vector2Int(x, 4)).ToArray());
                var yellow = Add(grid, EnemyColor.Yellow, 1, 6);
                var target = Add(grid, EnemyColor.Red, 2, 6);
                Add(grid, EnemyColor.Yellow, 3, 0);
                Check(grid.Model.BeginImitation(yellow.Id, target.Id), "Exposed Yellow begins transforming");
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Yellow),
                    "An exposed transforming Yellow remains selectable even when other Yellows are hidden");
            });
        }

        private static void CheckMixedShieldLines()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var host = AddSpecialBlues(grid, new[] { new Vector2Int(0, 4), new Vector2Int(1, 3), new Vector2Int(2, 2) })[0];
                var yellows = Enumerable.Range(0, 6).Select(x => Add(grid, EnemyColor.Yellow, x, 5)).ToArray();
                grid.RefreshSpecials();
                for (int i = 0; i < yellows.Length; i++)
                    Check(yellows[i].GetComponent<EnemyAbilities>().BeginImitation(i == 0 ? host : yellows[i - 1]),
                        "A connected special Yellow line copies Blue through its neighbor");
                SpecialEnemyChecks.FinishSpecialShields(grid);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Yellow }),
                    "A Yellow shield line excludes even Blue shield hosts hidden behind it");
                player.Combat.RefreshColor(true);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Yellow, "An all-Yellow front line selects its hittable Yellow color");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var line = AddSpecialBlues(grid, Enumerable.Range(0, 6).Select(x => new Vector2Int(x, 5)).ToArray());
                grid.SetColor(line[2].Id, EnemyColor.Yellow);
                var helperA = Add(grid, EnemyColor.Yellow, 2, 3);
                var helperB = Add(grid, EnemyColor.Yellow, 2, 4);
                grid.RefreshSpecials();
                Remove(grid, helperA); Remove(grid, helperB);
                Check(line[2].GetComponent<EnemyAbilities>().BeginImitation(line[1]), "Special Yellow copies the neighboring shield Blue");
                SpecialEnemyChecks.FinishSpecialShields(grid);
                var hidden = Add(grid, EnemyColor.Purple, 2, 0);
                Add(grid, EnemyColor.Red, 4, 0);
                Check(grid.SelectablePlayerColors().SequenceEqual(new[] { EnemyColor.Blue, EnemyColor.Yellow }),
                    "An unbroken mixed shield line permits only its hittable Blue and Yellow colors");
                for (int i = 0; i < 100; i++)
                {
                    player.Combat.RefreshColor(true);
                    Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue || player.Combat.Colors.ReadyColor == EnemyColor.Yellow,
                        "Actual rerolls honor the mixed shield line");
                }
                for (int i = 0; i < 1000 && player.Combat.Colors.ReadyColor != EnemyColor.Yellow; i++) player.Combat.RefreshColor(true);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Yellow, "Select the exposed Yellow before moving it");
                // Put Yellow behind the nearer Blue: its own shield cannot make it hittable.
                Check(grid.TryMove(line[2].Id, 1, 4), "Move shield Yellow behind the Blue host");
                Check(!grid.SelectablePlayerColors().Contains(EnemyColor.Yellow) &&
                    grid.SelectablePlayerColors().Contains(EnemyColor.Purple) &&
                    !grid.SelectablePlayerColors().Contains(EnemyColor.Red),
                    "A gap opens only that column; a hidden shield color stays excluded");
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Yellow && player.Combat.Fire() && player.Combat.ReturnColorPreview != EnemyColor.Yellow,
                    "Blocked Yellow stays loaded and is excluded from the next roll");
                grid.SetColor(hidden.Id, EnemyColor.Yellow);
                Check(grid.SelectablePlayerColors().Contains(EnemyColor.Yellow), "An unblocked Yellow restores Yellow eligibility");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var line = AddSpecialBlues(grid, new[] { new Vector2Int(0, 5), new Vector2Int(1, 5), new Vector2Int(4, 5) });
                Add(grid, EnemyColor.Red, 0, 0);
                Add(grid, EnemyColor.Green, 3, 0);
                var before = grid.PlayerColorWeights();
                Check(!before.ContainsKey(EnemyColor.Red) && before.ContainsKey(EnemyColor.Green),
                    "Partial shield lines exclude targets behind them and permit colors in open columns");
                Check(grid.TryMove(line[2].Id, 2, 5), "Extend the shield line without changing population or depth");
                var after = grid.PlayerColorWeights();
                Check(after[EnemyColor.Blue] > before[EnemyColor.Blue] && after[EnemyColor.Green] == before[EnemyColor.Green],
                    "A longer connected line increases shield-color probability with equal population and depth");
                var allowed = new[] { false, false, false, true, false, false };
                Check(grid.SelectablePlayerColors(allowed).SequenceEqual(new[] { EnemyColor.Green }),
                    "Shield bonuses cannot introduce colors outside reachable columns");
            });
        }

        private static void CheckWeights()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Add(grid, EnemyColor.Red, 0, 0);
                Add(grid, EnemyColor.Red, 1, 0);
                Add(grid, EnemyColor.Red, 2, 0);
                Add(grid, EnemyColor.Blue, 5, 0);
                var weights = grid.PlayerColorWeights();
                Check(weights[EnemyColor.Red] == 3 && weights[EnemyColor.Blue] == 1, "Enemy count changes color weight");
                UnityEngine.Random.InitState(8421);
                int reds = 0;
                for (int i = 0; i < 2000; i++)
                { player.Combat.RefreshColor(true); if (player.Combat.Colors.ReadyColor == EnemyColor.Red) reds++; }
                Check(reds > 1400 && reds < 1600, "Actual player selections follow the three-to-one population ratio");
                var blue = grid.View(grid.Model.At(5, 0).Id);
                grid.TryMove(blue.Id, 5, 5);
                weights = grid.PlayerColorWeights();
                Check(weights[EnemyColor.Blue] == 6, "Moving an enemy to a lower row immediately increases its weight");
                int blues = 0;
                for (int i = 0; i < 2000; i++)
                { player.Combat.RefreshColor(true); if (player.Combat.Colors.ReadyColor == EnemyColor.Blue) blues++; }
                Check(blues > 1230 && blues < 1430, "A lower enemy receives more selection weight than three top-row enemies");
                Remove(grid, blue);
                Check(!grid.PlayerColorWeights().ContainsKey(EnemyColor.Blue), "Removed colors have zero weight");
            });
        }

        public static void RunMusicSkipAndGreenBiasChecks()
        {
            SoundEffectsChecks.Run();
            CheckGreenPopulationBias();
            Debug.Log("Music skip and Green population bias checks passed.");
        }

        public static void CheckGreenPopulationBias()
        {
            foreach (var boostedColor in new[] { EnemyColor.Green, EnemyColor.Purple })
            {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                for (int row = 0; row < 5; row++) Add(grid, boostedColor, 0, row);
                Add(grid, EnemyColor.Red, 1, 0);
                var weights = grid.PlayerColorWeights();
                Check(weights[boostedColor] == 15 && weights[EnemyColor.Red] == 1,
                    "A five-row fleet gets no population bonus even when the color dominates");
                var sixthRow = Add(grid, boostedColor, 0, 5);
                weights = grid.PlayerColorWeights();
                Check(weights[boostedColor] == 147 && weights[EnemyColor.Red] == 4,
                    "The population bonus activates at exactly six occupied rows");
                var restricted = grid.PlayerColorWeights(new[] { false, true, false, false, false, false });
                Check(restricted.Count == 1 && restricted[EnemyColor.Red] == 1,
                    "The six-row gate preserves reachable-color restrictions");
                Check(grid.PlayerColorWeights(new[] { true, false, false, false, false, false })[boostedColor] == 147,
                    "Fleet row count includes enemies outside reachable columns");
                grid.TryMove(sixthRow.Id, 0, 6);
                Check(grid.PlayerColorWeights()[boostedColor] == 154,
                    "Six sparse occupied rows qualify even with a gap");
                Remove(grid, sixthRow);
                Check(grid.PlayerColorWeights()[boostedColor] == 15,
                    "The bonus disappears when the fleet shrinks back to five rows");
                grid.TryMove(grid.Model.At(1, 0).Id, 1, 6);
                for (int row = 4; row >= 0; row--) grid.TryMove(grid.Model.At(0, row).Id, 0, row + 6);
                Check(grid.PlayerColorWeights()[boostedColor] == 45,
                    "Five rows near the bottom still do not qualify");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                Check(grid.PlayerColorWeights().Count == 0, "Empty fleet has no weighted colors");
                for (int i = 0; i < 12; i++) Add(grid, i < 2 ? boostedColor : EnemyColor.Red, i % 2, i / 2);
                var weights = grid.PlayerColorWeights();
                Check(weights[boostedColor] == 2 && weights[EnemyColor.Red] == 40, "Below eighteen percent gets no bonus");
                var converted = grid.Model.At(0, 1);
                grid.SetColor(converted.Id, boostedColor);
                weights = grid.PlayerColorWeights();
                Check(weights[boostedColor] == 28 && weights[EnemyColor.Red] == 152, "Above eighteen percent applies exact seven-to-four relative weighting");
                UnityEngine.Random.InitState(9031);
                int greens = 0;
                for (int i = 0; i < 4000; i++)
                { player.Combat.RefreshColor(true); if (player.Combat.Colors.ReadyColor == boostedColor) greens++; }
                Check(greens > 520 && greens < 730, "Player rerolls use the boosted normalized probability");
                grid.SetColor(converted.Id, EnemyColor.Red);
                Check(grid.PlayerColorWeights()[boostedColor] == 2, "Bonus disappears immediately below threshold");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                AddSpecialBlues(grid, new[] { new Vector2Int(0, 1), new Vector2Int(1, 1), new Vector2Int(2, 1) });
                for (int column = 0; column < 3; column++) Add(grid, boostedColor, column, 0);
                Check(!grid.PlayerColorWeights().ContainsKey(boostedColor), "Population bonus cannot bypass a special Blue barrier");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                for (int i = 0; i < 50; i++) Add(grid, i < 9 ? boostedColor : EnemyColor.Red, i % GridModel.Columns, i / GridModel.Columns);
                Check(grid.PlayerColorWeights()[boostedColor] == 12, "Exactly eighteen percent does not receive a bonus");
                grid.SetColor(grid.Model.At(3, 1).Id, boostedColor);
                Check(grid.PlayerColorWeights()[boostedColor] == 98, "Moving from eighteen to twenty percent activates the bonus");
            });
            }
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                for (int i = 0; i < 36; i++) Add(grid, i < 7 ? EnemyColor.Green : i < 14 ? EnemyColor.Purple : EnemyColor.Red,
                    i % GridModel.Columns, i / GridModel.Columns);
                var weights = grid.PlayerColorWeights();
                Check(weights[EnemyColor.Green] == 56 && weights[EnemyColor.Purple] == 112 && weights[EnemyColor.Red] == 408,
                    "Green and Purple independently receive one 75 percent bonus without compounding");
            });
            Debug.Log("Green/Purple population checks passed: below/exact/above 18 percent, independent bonuses, rerolls and eligibility.");
        }

        private static void CheckPlannedWeights()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var plan = Enumerable.Repeat(EnemyColor.Red, 5).Concat(Enumerable.Repeat(EnemyColor.Blue, 5)).ToArray();
                UnityEngine.Random.InitState(3982);
                int blues = 0;
                for (int i = 0; i < 1200; i++)
                {
                    player.ResetForRun();
                    player.Combat.Colors.PrepareNextWave(plan);
                    if (player.Combat.Colors.ReadyColor == EnemyColor.Blue) blues++;
                }
                Check(blues > 740 && blues < 860, "Reserved colors also weight the lower planned row more heavily");
                player.ResetForRun();
                player.Combat.Colors.PrepareNextWave(new[] { EnemyColor.Red });
                player.Combat.Colors.PrepareNextWave(plan);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red, "Reserving another refill keeps the current color loaded");
                player.Combat.RefreshColor(true);
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue, "Refill still reserves a different color when one is available");
            });
        }

        private static GridEnemy[] AddSpecialBlues(EnemyGrid grid, Vector2Int[] positions)
        {
            var blues = new GridEnemy[positions.Length];
            for (int i = 0; i < blues.Length; i++) blues[i] = Add(grid, EnemyColor.Blue, i % 6, i / 6);
            grid.RefreshSpecials();
            SpecialEnemyChecks.FinishSpecialShields(grid);
            for (int i = 0; i < blues.Length; i++)
                Check(blues[i].IsSpecial && grid.TryMove(blues[i].Id, positions[i].x, positions[i].y), "Place a previously promoted Blue");
            return blues;
        }
        private static GridEnemy Add(EnemyGrid grid, EnemyColor color, int x, int y) => ProgressionChecks.Add(grid, color, x, y);
        private static void Remove(EnemyGrid grid, GridEnemy enemy)
        { grid.Unregister(enemy); UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Player color assistance check failed: " + message); }
    }
}
