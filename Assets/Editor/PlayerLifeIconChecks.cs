using System;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayerLifeIconChecks
    {
        public static void Run()
        {
            CheckChoreography();
            CheckBeatSynchronization();
            CheckLayout();
            CheckBorderContainment();
            CheckApexHandoff();
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                player.Combat.RefreshColor();
                Check(player.Survival.Lives == PlayerSurvival.StartingLives, "A regular player starts with two extra lives");
                SpecialEnemyChecks.FillExtraLives(player);
                Check(player.Survival.Lives == PlayerSurvival.MaxLives && !player.Survival.GrantLife(), "Four extra lives are the cap, for five total lives");
                for (int hit = 1; hit <= PlayerSurvival.MaxExtraLives; hit++)
                {
                    Check(player.Survival.Hit() && player.Survival.LifeIcons.Active && !player.Survival.FatallyDefeated,
                        "A nonfatal hit starts a spare's downward jump");
                    Check(player.Survival.LifeIcons.ConsumedSlot == PlayerSurvival.MaxExtraLives - hit && !player.Survival.Hit(),
                        "Exactly the leftmost spare is spent and repeat damage is ignored");
                    Check(player.Survival.LifeIcons.SlotCount(player.Survival.ExtraLives) == PlayerSurvival.MaxExtraLives - hit + 1,
                        "The departing spare retains its original slot during the jump");
                    player.Survival.TickSurvival(.1f);
                    Check(player.Survival.LifeIcons.Started && player.Survival.LifeIcons.TravelProgress > 0 && !player.Survival.Alive,
                        "Spare jumps down while the player's death animation plays");
                    float age = player.Survival.LifeIcons.Age;
                    player.Survival.TickSurvival(-3);
                    Check(player.Survival.LifeIcons.Age == age, "Negative time cannot reverse the jump");
                    player.Survival.TickSurvival(4);
                    Check(player.Survival.Alive && !player.Survival.Invulnerable && !player.Survival.LifeIcons.Active,
                        "Spare is consumed once and the player recovers normally");
                    Check(player.Survival.LifeIcons.SlotCount(player.Survival.ExtraLives) == player.Survival.ExtraLives,
                        "Landing releases the spent spare's slot");
                }
                Check(player.Survival.ExtraLives == 0 && player.Combat.Fire(), "Final active life remains playable");
                Check(player.Survival.Hit() && player.Survival.FatallyDefeated && !player.Survival.LifeIcons.Active && !player.Survival.GrantLife(),
                    "Fatal death creates no phantom spare or late resurrection");
                player.ResetForRun();
                Check(player.Survival.Lives == PlayerSurvival.StartingLives && !player.Survival.LifeIcons.Animating,
                    "Restart clears all life animations and restores the cap");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                player.Music.StopPlayback();
                player.Survival.Hit(); player.Survival.TickSurvival(.15f);
                session.Pause();
                float age = player.Survival.LifeIcons.Age, beat = player.Survival.LifeIcons.Choreography.Beat;
                player.Survival.TickSurvival(10);
                Check(age == player.Survival.LifeIcons.Age && beat == player.Survival.LifeIcons.Choreography.Beat,
                    "Pause freezes both the downward jump and group choreography");
                session.Resume();
                player.Music.StopPlayback();
                Check(player.Survival.GrantLife(), "A reward during recovery remains allowed");
                player.Survival.TickSurvival(4); player.Survival.TickSurvival(4);
                Check(!player.Survival.LifeIcons.Animating && player.Survival.Lives == PlayerSurvival.StartingLives,
                    "A granted spare survives recovery without duplicating icons");
            });
            PlayerLifeRewardChecks.Run();
            Debug.Log("Player life icon checks passed: independent choreography, four-beat boundaries, cap flips, drop-in recovery, layout, pause, rewards and restart.");
        }

        private static void CheckChoreography()
        {
            var dance = new LifeSlimeChoreography();
            dance.SetBeat(1, 1, 7);
            dance.SetBeat(12.99f, 1, 7);
            Check(!dance.Swaying, "Normal pulse is the usual routine");
            dance.SetBeat(13, 1, 7);
            Check(dance.Swaying, "Side-to-side routine starts at a four-beat measure boundary");
            dance.SetBeat(13.5f, 1, 7); float right = dance.Lean;
            dance.SetBeat(14.5f, 1, 7);
            Check(right > 0 && dance.Lean < 0 && dance.Swaying, "All miniatures rock in place on alternating beats");
            dance.SetBeat(16.99f, 1, 7);
            Check(dance.Swaying, "Routine remains unchanged throughout the measure");
            dance.SetBeat(17, 1, 7);
            Check(!dance.Swaying && Mathf.Abs(dance.Lean) < .0001f, "Normal pulse returns only at the next measure");
            dance.BeginFlip(.5f); dance.Tick(.25f, null);
            Check(dance.Flipping && Mathf.Abs(dance.FlipAngle - 180) < .01f,
                "One-off cap flip can interrupt a measure without switching its routine");
            dance.Tick(.25f, null);
            Check(!dance.Flipping && dance.FlipAngle == 0, "Group flip lands upright");
            dance.SetBeat(13, 1, 7); bool before = dance.Swaying;
            dance.SetBeat(6.4f, 0, 8);
            Check(before == dance.Swaying, "Song skips preserve the routine until the next measure");
            dance.Reset();
            Check(!dance.Flipping && !dance.Swaying, "Restart clears choreography");
            dance.BeginFlip(1); dance.Tick(.05f, null);
            Check(dance.FlipHop > 0 && dance.FlipVerticalScale < 1,
                "Full-cap celebration starts by squashing into an upward hop");
            dance.Tick(.45f, null);
            Check(dance.FlipHop > .9f && dance.FlipVerticalScale > 1,
                "Full-cap celebration reaches real verticality with a stretched body");
            dance.Tick(.5f, null);
            Check(!dance.Flipping && Mathf.Abs(dance.FlipVerticalScale - 1) < .0001f,
                "Full-cap celebration lands back at neutral scale");
            var art = new Color32[128 * 128]; var independent = new Color32[128 * 128];
            PlayerSlimeVisual.PaintDome(independent, 128, 0);
            PlayerSlimeVisual.PaintDome(art, 128, 18);
            var stationary = new Color32[128 * 128]; PlayerSlimeVisual.PaintDome(stationary, 128, 0);
            for (int i = 0; i < stationary.Length; i++)
                Check(stationary[i].Equals(independent[i]), "Player deformation cannot mutate independent icon pixels");
        }

        private static void CheckBeatSynchronization()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = 120;
                music.Source.Stop();
                var dance = player.Survival.LifeIcons.Choreography;
                var character = CharacterVisuals.Ensure(player.gameObject);
                var art = new GameObject("Pulse test artwork", typeof(SpriteRenderer));
                art.transform.SetParent(player.transform, false);
                var body = art.GetComponent<SpriteRenderer>();
                body.sprite = player.GetComponent<SpriteRenderer>().sprite;
                character.Configure(body, art.transform);
                var resting = new Rect(10, 80, 200, GameplayHud.LevelProgressBaseHeight);
                foreach (float beat in new[] { 0f, .5f, 1f, 9.5f, 10f })
                {
                    music.PreviewTime = beat * .5f;
                    dance.Tick(.17f, music);
                    character.RefreshBeat(beat, true);
                    bool onBeat = beat == Mathf.Floor(beat);
                    var bar = GameplayHud.LevelProgressSolidRect(resting, GameplayMusicPlayer.BeatPulse(beat));
                    Check(Mathf.Abs(dance.Beat - beat) < .0001f &&
                        Mathf.Abs(dance.Scale - (onBeat ? 1.09f : 1)) < .0001f,
                        "Extra lives use the main music beat even after a seek or without audible playback");
                    Check((GameplayHud.GameplayTextPulseScale(beat) > 1) == onBeat &&
                        (bar.height > resting.height) == onBeat,
                        "Lives, text and ordinary progress peak together on integer beats");
                    Check(Mathf.Abs(character.BeatScale - (onBeat ? 1 : 1.09f)) < .0001f,
                        "The player keeps its separate half-beat pulse");
                }
                foreach (int frameRate in new[] { 30, 60, 120 })
                {
                    for (int frame = 0; frame <= frameRate; frame++)
                    {
                        music.PreviewTime = frame / (float)frameRate;
                        dance.Tick(1f / frameRate, music);
                    }
                    Check(Mathf.Abs(dance.Beat - 2) < .0001f && Mathf.Abs(dance.Scale - 1.09f) < .0001f,
                        "Life timing stays on the music clock at " + frameRate + " frames per second");
                }
                music.PreviewTime = null;
                float stoppedBeat = music.BeatPosition;
                dance.Tick(5, music);
                Check(Mathf.Abs(dance.Beat - stoppedBeat) < .0001f,
                    "A stopped music clock cannot let extra lives drift onto their own beat");
            });
        }

        private static void CheckApexHandoff()
        {
            foreach (bool flip in new[] { false, true })
            {
                var icons = new PlayerLifeIcons(); icons.BeginLoss(0, flip);
                icons.Tick(PlayerLifeIcons.AnticipationSeconds);
                Check(icons.LossRotation == 0, "The takeoff flip waits until after the crouch hold");
                icons.Tick((PlayerLifeIcons.ApexSeconds - PlayerLifeIcons.AnticipationSeconds) / 2);
                Check(icons.LossFlips == flip && Mathf.Abs(icons.LossRotation - (flip ? -180 : 0)) < .01f,
                    "Replacement can start with either a flip or a plain jump");
                icons.Tick((PlayerLifeIcons.ApexSeconds - PlayerLifeIcons.AnticipationSeconds) / 2);
                Check(Mathf.Abs(icons.LossRotation - (flip ? -360 : 0)) < .01f, "Optional flip finishes at the apex");
                icons.Dispose();
            }
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                float ground = player.transform.position.y;
                player.Survival.Hit(); player.Survival.TickSurvival(PlayerLifeIcons.ApexSeconds - .001f);
                Check(!player.Survival.Alive && !player.Survival.Invulnerable, "No control or protection before apex");
                player.Survival.TickSurvival(.002f);
                Check(player.Survival.Alive && player.Survival.ReplacementFalling && player.Survival.LifeIcons.LossHandedOff && player.Survival.Invulnerable &&
                    !player.Survival.RespawnProtectionActive, "Apex hands control to an invincible actor without starting landing protection");
                float x = player.transform.position.x;
                player.Move(1, .01f);
                Check(player.transform.position.x != x && player.Combat.Fire(), "Falling player can move and fire");
                player.Survival.TickSurvival(PlayerLifeIcons.Duration - PlayerLifeIcons.ApexSeconds);
                Check(!player.Survival.ReplacementFalling && player.Survival.Invulnerable && player.Survival.RespawnProtectionActive &&
                    Mathf.Abs(player.transform.position.y - ground) < .001f,
                    "Landing begins protection at the original ground height");
                player.Survival.TickSurvival(1.49f); Check(player.Survival.Invulnerable, "Landing protection lasts a full interval");
                player.Survival.TickSurvival(.02f); Check(!player.Survival.Invulnerable, "Landing protection expires normally");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                float ground = player.transform.position.y;
                player.Survival.Hit(); player.Survival.TickSurvival(PlayerLifeIcons.ApexSeconds + .1f);
                int lives = player.Survival.Lives;
                for (int i = 0; i < 8; i++)
                {
                    Check(player.Survival.Invulnerable && !player.Survival.RespawnProtectionActive && !player.Survival.Hit() && player.Survival.Lives == lives &&
                        player.GetComponentsInChildren<SpriteRenderer>().Where(sprite => sprite.GetComponentInParent<TongueShot>() == null)
                            .All(sprite => sprite.enabled),
                        "Falling replacement rejects hits and stays solid without consuming landing protection");
                    player.Survival.TickSurvival(.1f);
                }
                var missile = new GameObject("Airborne protection missile", typeof(EnemyMissile)).GetComponent<EnemyMissile>();
                try
                {
                    missile.transform.position = player.transform.position;
                    missile.SetTarget(player); missile.Tick(.01f);
                    Check(!missile.Finished && missile.isActiveAndEnabled && player.Survival.Lives == lives && player.Survival.ReplacementFalling,
                        "A missile overlapping the falling player stays in flight without costing a life");
                }
                finally { if (missile != null) UnityEngine.Object.DestroyImmediate(missile.gameObject); }
                player.Survival.TickSurvival(PlayerLifeIcons.Duration - PlayerLifeIcons.ApexSeconds - .9f);
                Check(!player.Survival.ReplacementFalling && player.Survival.RespawnProtectionActive &&
                    Mathf.Abs(player.transform.position.y - ground) < .001f, "Landing starts the timed protection interval");
                player.Survival.TickSurvival(.05f);
                Check(player.Survival.Invulnerable && player.GetComponentsInChildren<SpriteRenderer>().All(sprite => !sprite.enabled),
                    "Invincibility flashing starts after landing, not in the air");
                player.Survival.TickSurvival(1.43f);
                Check(player.Survival.Invulnerable, "The airborne descent does not shorten the landing interval");
                player.Survival.TickSurvival(.03f);
                Check(!player.Survival.Invulnerable && player.GetComponentsInChildren<SpriteRenderer>()
                    .Where(sprite => sprite.GetComponentInParent<TongueShot>() == null).All(sprite => sprite.enabled) &&
                    player.Survival.Hit(), "Protection ends normally and restores the solid, damageable player");
            });
        }

        private static void CheckLayout()
        {
            foreach (float startX in new[] { 30f, 170f })
            {
                var slot = new Rect(startX - 9, 60, 18, 18);
                var target = new Rect(startX - 20, 400, 40, 32);
                var peak = PlayerLifeIcons.LossDisplayRect(slot, target, PlayerLifeIcons.ApexProgress, 100);
                Check(Mathf.Abs(peak.center.x - 100) < Mathf.Abs(startX - 100) &&
                    Mathf.Abs(Mathf.Abs(peak.center.x - startX) - 32) < .001f,
                    "The rise swishes inward by less than one body width even when landing directly below the slot");
                Check(PlayerLifeIcons.LossDisplayRect(slot, target, 1, 100) == target,
                    "The inward rise preserves the intended landing destination");
            }
            Check(PlayerLifeIcons.LossVerticalScale(.03f) < 1 && PlayerLifeIcons.LossVerticalScale(.23f) > 1 &&
                PlayerLifeIcons.LossVerticalScale(.5f) > 1 && PlayerLifeIcons.LossVerticalScale(.95f) < 1,
                "Replacement compresses on takeoff, stretches in flight and softens its landing");
            foreach (float t in new[] { 0, PlayerLifeIcons.ApexProgress, 1 })
                Check(Mathf.Abs(PlayerLifeIcons.LossVerticalScale(t) - 1) < .0001f,
                    "Jump starts, hands off and ends at neutral scale");
            CheckAnimatedGuiTransform();
            foreach (var size in new[] { new Vector2(320, 320), new Vector2(390, 844), new Vector2(960, 540), new Vector2(1179, 2556) })
            for (int count = 1; count <= PlayerSurvival.MaxExtraLives; count++)
            {
                var header = new GameplayHud.HeaderLayout(10, 0, size.x - 20, (int)size.y, count);
                var row = header.Lives;
                int slot = count - 1;
                var resting = PlayerLifeIcons.IconRect(row, slot);
                float peak = PlayerLifeIcons.BeatScale(0) * MagicPowerPresentation.TextGrowthScale(GamePalette.Colors.Count, 0);
                var pulsing = PlayerLifeIcons.IconRect(row, slot, peak);
                Check(Mathf.Abs(resting.yMin - header.Level.yMin) < .001f &&
                    Mathf.Abs(resting.yMax - header.Score.yMax) < .001f &&
                    Mathf.Abs(resting.width - resting.height * 1.3f) < .001f,
                    "Each extra life spans both lines of text and keeps its artwork proportions");
                float leftmostX = row.xMin + row.width / (2 * count);
                var rightmost = PlayerLifeIcons.IconRect(row, 0, peak);
                Check(Mathf.Abs(resting.center.x - leftmostX) < .001f &&
                    Mathf.Abs(rightmost.center.x - (row.xMax - row.width / (2 * count))) < .001f,
                    "Spare slots fill right to left, with the spent spare at the left edge");
                Check(pulsing.xMin > Mathf.Max(header.Level.xMax, header.Score.xMax) && rightmost.xMax <= row.xMax &&
                    pulsing.yMax < PlayerLifeIcons.ProgressOffset((int)size.y) - 3,
                    "Pulsing lives stay to the right of the text and above the progress bar");
                var destination = new Rect(size.x / 2 - 20, size.y - 70, 40, 32);
                Check(PlayerLifeIcons.LossDisplayRect(resting, destination, 0) == resting,
                    "Spent slime starts in its own top-row slot");
                foreach (float fraction in new[] { .5f, .75f, 1f })
                {
                    float t = PlayerLifeIcons.AnticipationProgress * fraction;
                    Check(PlayerLifeIcons.LossDisplayRect(resting, destination, t) == resting &&
                        Mathf.Abs(PlayerLifeIcons.LossVerticalScale(t) - .5f) < .0001f,
                        "The slime visibly holds its half-height crouch in its original life slot");
                }
                var ascent = PlayerLifeIcons.LossDisplayRect(resting, destination,
                    (PlayerLifeIcons.AnticipationProgress + PlayerLifeIcons.ApexProgress) / 2);
                var apex = PlayerLifeIcons.LossDisplayRect(resting, destination, PlayerLifeIcons.ApexProgress);
                Check(Mathf.Abs(apex.center.x - Mathf.MoveTowards(leftmostX, destination.center.x, destination.width * .8f)) < .001f,
                    "The player takes over at the apex of the leftmost spare's jump");
                float direction = Mathf.Sign(destination.center.x - resting.center.x);
                Check((ascent.center.x - resting.center.x) * direction > 0 && (apex.center.x - ascent.center.x) * direction > 0 &&
                    apex.center.y < ascent.center.y && ascent.center.y < resting.center.y,
                    "The replacement arcs upward toward its landing position after its crouch hold");
                var afterApex = PlayerLifeIcons.LossDisplayRect(resting, destination, PlayerLifeIcons.ApexProgress + .001f);
                Check(Vector2.Distance(afterApex.center, apex.center) < 2,
                    "The arc remains continuous through the controllable handoff");
                var middle = PlayerLifeIcons.LossDisplayRect(resting, destination, .65f);
                Check(middle.center.y > resting.center.y && middle.center.y < destination.center.y,
                    "Spent slime drops down the screen toward the player");
                Check(PlayerLifeIcons.LossDisplayRect(resting, destination, 1) == destination,
                    "Spent slime lands at the player position rather than breaking apart");
                if (slot > 0)
                {
                    var previous = PlayerLifeIcons.IconRect(row, slot - 1, peak);
                    Check(previous.xMin - pulsing.xMax >= 3.999f,
                        "Life slots leave four pixels between icons at maximum magic growth");
                    var remaining = new GameplayHud.HeaderLayout(10, 0, size.x - 20, (int)size.y, count - 1);
                    Check(Mathf.Abs(remaining.Lives.xMax - row.xMax) < .001f,
                        "Removing the leftmost spare keeps the right edge of the row fixed");
                }
                Check(PlayerLifeIcons.ApexSeconds - PlayerLifeIcons.AnticipationSeconds >= .3f,
                    "The takeoff has enough time to read before the apex handoff");
                var beforeRise = PlayerLifeIcons.LossDisplayRect(resting, destination, PlayerLifeIcons.AnticipationProgress);
                var afterRise = PlayerLifeIcons.LossDisplayRect(resting, destination, PlayerLifeIcons.AnticipationProgress + .001f);
                Check(Vector2.Distance(beforeRise.center, afterRise.center) < .02f &&
                    Vector2.Distance(beforeRise.size, afterRise.size) < .02f,
                    "Takeoff starts smoothly in position and size after the crouch");
            }
        }

        private static void CheckBorderContainment()
        {
            var viewObject = new GameObject("Respawn border camera", typeof(Camera));
            var view = viewObject.GetComponent<Camera>();
            view.enabled = false; view.orthographic = true;
            try
            {
                foreach (var size in new[] { new Vector2(320, 320), new Vector2(390, 844),
                    new Vector2(1280, 720), new Vector2(1206, 2622), new Vector2(2622, 1206) })
                foreach (bool mobile in new[] { false, true })
                {
                    view.aspect = size.x / size.y;
                    view.orthographicSize = Mathf.Max(6, 3.3f / view.aspect);
                    view.transform.position = new Vector3(0, mobile ? .35f : 0, -10);
                    float scale = GameSession.GuiScaleFor(mobile, size.x, size.y);
                    float width = size.x / scale, height = size.y / scale;
                    var field = PlayerLifeIcons.LossPlayfieldRect(view, width, height);
                    for (int slot = 0; slot < PlayerSurvival.MaxExtraLives; slot++)
                    foreach (float landingX in new[] { -2.8f, 0, 2.8f })
                    foreach (bool flip in new[] { false, true })
                    foreach (int frameRate in new[] { 30, 60, 120 })
                    {
                        var lo = view.WorldToViewportPoint(new Vector3(landingX - .4f, -4.9f));
                        var hi = view.WorldToViewportPoint(new Vector3(landingX + .4f, -4.1f));
                        var destination = new Rect(lo.x * width, (1 - hi.y) * height,
                            (hi.x - lo.x) * width, (hi.y - lo.y) * height);
                        var header = GameplayHud.HeaderLayout.FromViewport(view, width, height, slot + 1, mobile);
                        var resting = PlayerLifeIcons.IconRect(header.Lives, slot);
                        for (int frame = 0; frame <= frameRate * PlayerLifeIcons.Duration; frame++)
                        {
                            float t = frame / (frameRate * PlayerLifeIcons.Duration);
                            float rotation = flip ? -360 * Mathf.SmoothStep(0, 1,
                                Mathf.Clamp01((t - PlayerLifeIcons.AnticipationProgress) /
                                (PlayerLifeIcons.ApexProgress - PlayerLifeIcons.AnticipationProgress))) : 0;
                            float stretch = PlayerLifeIcons.LossVerticalScale(t);
                            const float growth = 1.35f;
                            var rect = PlayerLifeIcons.LossDisplayRect(resting, destination, t,
                                width / 2, field, rotation, stretch, growth);
                            // Verify the same transform used to draw the full sprite, including every flipped corner.
                            var matrix = LifeSlimeArtwork.AnimatedGuiMatrix(
                                MagicPowerPresentation.ElementMatrix(Matrix4x4.identity, rect, growth), rect, rotation, stretch);
                            for (int corner = 0; corner < 4; corner++)
                            {
                                var point = matrix.MultiplyPoint3x4(new Vector3((corner & 1) == 0 ? rect.xMin : rect.xMax,
                                    (corner & 2) == 0 ? rect.yMin : rect.yMax));
                                Check(point.x >= field.xMin - .002f && point.x <= field.xMax + .002f &&
                                    point.y >= field.yMin - .002f && point.y <= field.yMax + .002f,
                                    "Full respawn artwork stays within the border at " + size + ", mobile=" + mobile +
                                    ", slot=" + slot + ", flip=" + flip + ", progress=" + t);
                            }
                        }
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(viewObject); }
        }

        private static void CheckAnimatedGuiTransform()
        {
            var rect = new Rect(92, 48, 18, 18);
            var center = new Vector3(rect.center.x, rect.center.y, 0);
            var feet = new Vector3(rect.center.x, rect.yMax, 0);
            foreach (float guiScale in new[] { 1f, GameSession.SmallPhoneGuiScale, GameSession.MediumPhoneGuiScale,
                GameSession.LargePhoneGuiScale })
            {
                var baseMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(guiScale, guiScale, 1));
                var rotating = LifeSlimeArtwork.AnimatedGuiMatrix(baseMatrix, rect, -270, 1);
                Check(Vector2.Distance(rotating.MultiplyPoint3x4(center), baseMatrix.MultiplyPoint3x4(center)) < .001f,
                    "Rotating life copies keep the same logical pivot under phone GUI scaling");
                var squashing = LifeSlimeArtwork.AnimatedGuiMatrix(baseMatrix, rect, 0, .5f);
                Check(Vector2.Distance(squashing.MultiplyPoint3x4(feet), baseMatrix.MultiplyPoint3x4(feet)) < .001f,
                    "Squashing life copies keep their feet anchored under phone GUI scaling");
            }
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Player life icon check failed: " + message); }
    }
}
