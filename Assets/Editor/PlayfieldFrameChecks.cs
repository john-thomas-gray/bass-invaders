using System;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayfieldFrameChecks
    {
        public static void RunColorChecks()
        {
            CheckMagicFrame();
            CheckReturnPreview();
            CheckCelebrationFrame();
        }
        public static void RunScene()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            Run();
        }

        public static void Run()
        {
            var frame = GameObject.Find("Playfield Border").GetComponent<PlayfieldFrame>();
            Check(frame != null, "Scene includes the arcade frame");
            // Earlier gameplay checks may leave a returning shot or reward accent active.
            // This geometry/color fixture starts from a neutral player presentation.
            var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
            player.ResetForRun();
            Check(player.Combat.ReturnColorPreview == null, "A fresh run clears any previous shot's reserved accent");
            var body = CharacterVisuals.Ensure(GameObject.Find("Player")).Body;
            Color original = body.color;
            try
            {
                var lines = frame.GetComponentsInChildren<LineRenderer>();
                Check(lines.Length == 6, "Boundary, outer outline and four corner brackets");
                Check(Array.TrueForAll(lines, line => line.sortingOrder == PlayfieldFrame.ForegroundOrder),
                    "All border strokes render above every game-area world layer");
                var boundary = frame.GetComponent<LineRenderer>();
                Check(boundary.loop && boundary.positionCount == 4, "Logical boundary stays rectangular");
                foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                {
                    body.color = GamePalette.Get(color);
                    frame.Refresh(0);
                    Color expected = (Color32)body.color;
                    foreach (var line in lines)
                    {
                        var actual = line.startColor;
                        Check(Mathf.Abs(actual.r - expected.r) < .005f && Mathf.Abs(actual.g - expected.g) < .005f &&
                            Mathf.Abs(actual.b - expected.b) < .005f, "Every frame element follows the player's displayed color: " + line.name + ", actual=" + actual + ", expected=" + expected);
                    }
                    Check(boundary.startColor.a > .8f && boundary.startWidth > .04f, "Boundary is brighter and thicker");
                }
            }
            finally { body.color = original; frame.Refresh(); }
            CheckMagicFrame();
            CheckReturnPreview();
            CheckCelebrationFrame();
            CheckPlayerClip(frame);
            CheckExteriorCover(frame);
            Debug.Log("Playfield frame checks passed: geometry, player colors, earned-color magic flashes, increasing speed and player clipping at every rim edge.");
        }

        private static void CheckPlayerClip(PlayfieldFrame frame)
        {
            var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
            var art = CharacterVisuals.Ensure(player.gameObject);
            var sprites = art.Root.GetComponentsInChildren<SpriteRenderer>(true);
            var visible = Array.ConvertAll(sprites, sprite => sprite.enabled);
            var originalPosition = player.transform.position;
            var originalArtworkPosition = art.Root.localPosition;
            var camera = Camera.main;
            var framing = camera.GetComponent<GameplayFraming>();
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var cover = GameOverBlackout.Create(frame.transform, null);
            frame.RefreshPlayerClip();
            // Exercise the independent, actor-local clip without the new world cover hiding the difference.
            var rim = frame.transform.Find("Black playfield rim").GetComponent<MeshRenderer>();
            var exterior = frame.transform.Find("Black playfield exterior").GetComponent<MeshRenderer>();
            rim.enabled = exterior.enabled = false;
            try
            {
                foreach (var size in new[] { new Vector2Int(320, 480), new Vector2Int(540, 960), new Vector2Int(960, 540) })
                {
                    var target = new RenderTexture(size.x, size.y, 24);
                    var pixels = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                    try
                    {
                        camera.targetTexture = target;
                        framing.Refresh();
                        art.RefreshBeat(.5f, true);
                        foreach (bool held in new[] { false, true })
                        {
                            if (held) cover.HoldPlayer(art.Root);
                            else cover.ShowDeath(null);
                            cover.Present(held ? 1 : 0);
                            // Probe rim clipping with the artwork at the rim; the death cinematic
                            // normally moves held art to screen center as the cover becomes opaque.
                            art.Root.localPosition = originalArtworkPosition;
                            foreach (var point in new[] { new Vector3(-2.95f, -4.6f), new Vector3(2.95f, -4.6f),
                                new Vector3(0, 5.45f), new Vector3(0, -5.45f) })
                            {
                                player.transform.position = point;
                                var bounds = player.HitBounds;
                                frame.Refresh(0);
                                Check(player.HitBounds == bounds && player.transform.position == point,
                                    "Clipping does not alter the player's position or hitbox");
                                var mask = art.Root.GetComponentInChildren<SpriteMask>();
                                Check(mask != null && mask.enabled && Array.TrueForAll(sprites,
                                    sprite => sprite.maskInteraction == SpriteMaskInteraction.VisibleInsideMask),
                                    "All player parts share the local playfield mask, including above the game-over fade");
                                float inset = frame.GetComponent<LineRenderer>().startWidth / 2;
                                var min = camera.WorldToViewportPoint(new Vector3(-3 + inset, -5.5f + inset));
                                var max = camera.WorldToViewportPoint(new Vector3(3 - inset, 5.5f - inset));
                                var interior = Rect.MinMaxRect(min.x * size.x - 1, min.y * size.y - 1,
                                    max.x * size.x + 1, max.y * size.y + 1);
                                foreach (var sprite in sprites) sprite.enabled = false;
                                var background = ReadFrame(camera, target, pixels);
                                foreach (var sprite in sprites) sprite.enabled = true;
                                var clipped = ReadFrame(camera, target, pixels);
                                if (!held)
                                    System.IO.File.WriteAllBytes("TestResults/player-clipped-" + size.x + "x" + size.y + "-" +
                                        (point.x < 0 ? "left" : point.x > 0 ? "right" : point.y > 0 ? "top" : "bottom") + ".png", pixels.EncodeToPNG());
                                foreach (var sprite in sprites) sprite.maskInteraction = SpriteMaskInteraction.None;
                                var unclipped = ReadFrame(camera, target, pixels);
                                foreach (var sprite in sprites) sprite.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                                int inside = 0, outside = 0, unmaskedOutside = 0;
                                for (int i = 0; i < clipped.Length; i++)
                                {
                                    bool inView = interior.Contains(new Vector2(i % size.x + .5f, i / size.x + .5f));
                                    if (Different(clipped[i], background[i]))
                                    { if (inView) inside++; else outside++; }
                                    if (!inView && Different(unclipped[i], background[i])) unmaskedOutside++;
                                }
                                Check(inside > 8 && outside == 0 && unmaskedOutside > 8,
                                    "Only the portion inside the rim is visible at " + size + ", position=" + point +
                                    ", held=" + held + ", inside=" + inside +
                                    ", outside=" + outside + ", unmaskedOutside=" + unmaskedOutside);
                            }
                        }
                    }
                    finally
                    {
                        camera.targetTexture = previousTarget;
                        RenderTexture.active = previousActive;
                        UnityEngine.Object.DestroyImmediate(pixels);
                        target.Release();
                        UnityEngine.Object.DestroyImmediate(target);
                    }
                }
                cover.ShowDeath(null);
                frame.enabled = false;
                Check(Array.TrueForAll(sprites, sprite => sprite.maskInteraction == SpriteMaskInteraction.None),
                    "Disabling the frame restores normal sprite rendering without leaving an orphaned mask");
                frame.enabled = true;
                frame.RefreshPlayerClip();
                frame.Refresh();
                Check(Array.TrueForAll(sprites, sprite => sprite.maskInteraction == SpriteMaskInteraction.VisibleInsideMask),
                    "Re-enabling the frame restores the clip");
            }
            finally
            {
                if (rim != null) rim.enabled = true;
                if (exterior != null) exterior.enabled = true;
                cover.ShowDeath(null);
                UnityEngine.Object.DestroyImmediate(cover.gameObject);
                player.transform.position = originalPosition;
                for (int i = 0; i < sprites.Length; i++) sprites[i].enabled = visible[i];
                art.RefreshBeat(0, true);
                framing.Refresh();
                frame.Refresh();
                if (!Application.isPlaying)
                {
                    frame.enabled = false;
                    frame.enabled = true;
                }
            }
        }

        private static void CheckExteriorCover(PlayfieldFrame frame)
        {
            var camera = Camera.main;
            var framing = camera.GetComponent<GameplayFraming>();
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            var probe = new GameObject("Exterior rendering probe", typeof(SpriteRenderer));
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width,
                Texture2D.whiteTexture.height), Vector2.one / 2, 1);
            var renderer = probe.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.red;
            probe.transform.localScale = new Vector3(100, 100, 1);
            try
            {
                foreach (var size in new[] { new Vector2Int(960, 540), new Vector2Int(540, 960), new Vector2Int(1206, 2622) })
                {
                    var target = new RenderTexture(size.x, size.y, 24);
                    var pixels = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                    try
                    {
                        camera.targetTexture = target;
                        camera.aspect = size.x / (float)size.y;
                        framing.Refresh();
                        frame.RefreshBeat(0);
                        foreach (int order in new[] { GameOverBlackout.CoverOrder - 3, GameOverBlackout.CoverOrder + 2 })
                        {
                            renderer.sortingOrder = order;
                            ReadFrame(camera, target, pixels);
                            Color Sample(Vector3 point)
                            {
                                var viewport = camera.WorldToViewportPoint(point);
                                Check(viewport.x > 0 && viewport.x < 1 && viewport.y > 0 && viewport.y < 1,
                                    "Test point is visible on the camera");
                                return pixels.GetPixel(Mathf.FloorToInt(viewport.x * size.x), Mathf.FloorToInt(viewport.y * size.y));
                            }
                            Check(Sample(Vector3.zero).r > .9f, "The cover leaves the gameplay area visible");
                            Check(Sample(new Vector3(-3, 0)).g > .4f,
                                "The border remains visible above a high-order sprite spanning the playfield");
                            foreach (var point in new[] { new Vector3(-3.17f, 0), new Vector3(3.17f, 0),
                                new Vector3(0, 5.7f), new Vector3(0, -5.7f) })
                            {
                                Color pixel = Sample(point);
                                Check(pixel.r < .02f && pixel.g < .02f && pixel.b < .02f,
                                    "The exterior is solid black even over high-order world visuals at " + size + ", " + point);
                            }
                        }
                    }
                    finally
                    {
                        camera.targetTexture = previousTarget;
                        RenderTexture.active = previousActive;
                        UnityEngine.Object.DestroyImmediate(pixels);
                        target.Release();
                        UnityEngine.Object.DestroyImmediate(target);
                    }
                }
            }
            finally
            {
                // Let subsequent renders follow their own target dimensions.
                camera.ResetAspect();
                framing.Refresh();
                UnityEngine.Object.DestroyImmediate(probe);
                UnityEngine.Object.DestroyImmediate(sprite);
            }
        }

        private static bool Different(Color32 a, Color32 b) =>
            Math.Abs(a.r - b.r) + Math.Abs(a.g - b.g) + Math.Abs(a.b - b.b) > 12;

        private static Color32[] ReadFrame(Camera camera, RenderTexture target, Texture2D pixels)
        {
            UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups();
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            pixels.Apply();
            return pixels.GetPixels32();
        }
        private static void CheckMagicFrame()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var root = new GameObject("Magic frame test", typeof(LineRenderer), typeof(PlayfieldFrame));
                try
                {
                    var frame = root.GetComponent<PlayfieldFrame>(); frame.Configure(player);
                    frame.RefreshBeat(0); CheckTint(frame, Color.white);
                    foreach (float beat in new[] { .25f, .75f, 1f, 2.75f, 99.5f })
                    { frame.RefreshBeat(beat); CheckTint(frame, Color.white); }
                    var colors = (EnemyColor[])Enum.GetValues(typeof(EnemyColor));
                    foreach (var color in colors) ProgressionChecks.Add(grid, color, (int)color, 0);
                    float previousInterval = float.MaxValue;
                    for (int count = 1; count <= colors.Length; count++)
                    {
                        var enemy = grid.Model.At(count - 1, 0);
                        grid.Combat.ClearMatchingChain(enemy.Id, colors[count - 1]);
                        // The last fleet clear consumes charges; exercise the full-bar presentation independently.
                        typeof(PlayerCombat).GetProperty("MagicCharges").SetValue(player.Combat, 1);
                        float interval = Mathf.Max(.2f, .4f - .04f * (count - 1));
                        Check(interval < previousInterval, "Each earned bar speeds up the flashes");
                        previousInterval = interval;
                        for (int phase = 0; phase < count * 2 + 2; phase++)
                        {
                            frame.Refresh((phase + .25f) * interval);
                            Color expected = phase % 2 == 0 ? Color.white : GamePalette.Get(colors[(phase / 2) % count]);
                            CheckTint(frame, expected);
                        }
                        for (int beat = 0; beat < count + 1; beat++)
                        {
                            frame.RefreshBeat(beat + .1f); CheckTint(frame, Color.white);
                            frame.RefreshBeat(beat + .75f);
                            CheckTint(frame, player.Combat.HasFleet ? player.Combat.DisplayColor : Color.white);
                        }
                    }
                    typeof(PlayerCombat).GetProperty("MagicCharges").SetValue(player.Combat, 0);
                    frame.Refresh(.1f); CheckTint(frame, player.Combat.DisplayColor);
                    typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
                    player.Combat.RefreshPresentation(0);
                    grid.ResetColorClearStreak();
                    frame.RefreshBeat(.75f); CheckTint(frame, Color.white);
                    typeof(PlayerCombat).GetProperty("MagicCharges").SetValue(player.Combat, 1);
                    grid.ResetColorClearStreak();
                    frame.Refresh(.1f); CheckTint(frame, player.Combat.DisplayColor);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            });
        }
        private static void CheckReturnPreview()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var frameRoot = new GameObject("Return preview frame", typeof(LineRenderer), typeof(PlayfieldFrame));
                try
                {
                    ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 0);
                    typeof(PlayerColorSelection).GetProperty("ReadyColor").SetValue(player.Combat.Colors, EnemyColor.Red);
                    player.Combat.RefreshPresentation(0);
                    var session = grid.gameObject.AddComponent<GameSession>();
                    session.Configure(player);
                    var frame = frameRoot.GetComponent<PlayfieldFrame>();
                    frame.Configure(player);
                    Check(player.Combat.ReturnColorPreview == null && session.Hud.ProgressBarColor == player.Combat.DisplayColor,
                        "Border and progress start on the player's current color");
                    Check(tongue.TryFire(EnemyColor.Red, 1), "Preview fixture starts a return shot");
                    Check(!tongue.Retracting && player.Combat.ReturnColorPreview == EnemyColor.Blue && tongue.ReturnPreviewFading,
                        "Firing prepares the next reachable player color immediately");
                    var expected = GamePalette.Get(EnemyColor.Blue);
                    Check(session.Hud.ProgressBarColor == GamePalette.Get(EnemyColor.Red),
                        "Progress bar keeps its previous color at the start of the fade");
                    frame.Refresh(.1f);
                    // In Play mode the preview follows the selected track's beat.
                    float halfBeat = (player.Music != null ? player.Music.SecondsForBeats(1) : AbilityBeatClock.DefaultBeatSeconds) / 2;
                    tongue.Tick(halfBeat, grid);
                    var halfway = Color.Lerp(GamePalette.Get(EnemyColor.Red), expected, .5f);
                    Check(Mathf.Abs(session.Hud.ProgressBarColor.r - halfway.r) + Mathf.Abs(session.Hud.ProgressBarColor.g - halfway.g) +
                        Mathf.Abs(session.Hud.ProgressBarColor.b - halfway.b) < .005f &&
                        player.Combat.ReturnColorPreview == EnemyColor.Blue,
                        "Preview continues at half progress after a short tongue has returned");
                    tongue.Tick(halfBeat, grid);
                    Check(session.Hud.ProgressBarColor == expected && player.Combat.AccentColor == expected,
                        "Progress bar reaches the prepared color after one beat");
                    frame.Refresh(.1f); CheckTint(frame, expected);
                    frame.RefreshBeat(0); CheckTint(frame, Color.white);
                    frame.RefreshBeat(.75f); CheckTint(frame, expected);
                }
                finally { UnityEngine.Object.DestroyImmediate(frameRoot); }
            });
        }
        private static void CheckCelebrationFrame()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var root = new GameObject("Celebration frame", typeof(LineRenderer), typeof(PlayfieldFrame));
                try
                {
                    ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                    var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                    if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                    var music = grid.GetComponent<GameplayMusicPlayer>(); music.StopPlayback();
                    var frame = root.GetComponent<PlayfieldFrame>(); frame.Configure(player);
                    Check(tongue.TryFire(EnemyColor.Red, 1) && player.Combat.ReturnColorPreview.HasValue,
                        "Celebration fixture has a competing return-color preview");
                    session.Transition.Celebration.Begin(new System.Collections.Generic.List<EnemyColor> {
                        EnemyColor.Purple, EnemyColor.Red, EnemyColor.Green }, duration: 4, holdDuration: 1,
                        order: FullSetCelebration.BarOrder.ClearOrder);
                    typeof(FleetTransition).GetMethod("BeginBatch", System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.NonPublic).Invoke(session.Transition, new object[] {
                            grid.GetComponent<EnemyRowSpawner>().PlanNextFleet(), 4f, false });
                    void Verify(Color expected)
                    {
                        player.Combat.RefreshPresentation(0);
                        Check(player.Combat.DisplayColor == expected && player.Combat.AccentColor == expected &&
                            session.Hud.ProgressBarColor == expected,
                            "Player and edge accents share the eased celebration tint despite the shot preview");
                        frame.Refresh(0); CheckTint(frame, expected);
                        frame.RefreshBeat(0); CheckTint(frame, expected);
                        frame.RefreshBeat(.75f); CheckTint(frame, expected);
                    }
                    Verify(GamePalette.Get(EnemyColor.Purple));
                    session.Tick(1.001f); Verify(session.Transition.Celebration.Color);
                    var pausedTint = session.Transition.Celebration.Color;
                    session.Pause(); session.Tick(10); Verify(pausedTint);
                    session.Resume(); music.StopPlayback();
                    session.Tick(1); Verify(session.Transition.Celebration.Color);
                    session.Tick(.2f); Verify(GamePalette.Get(EnemyColor.Green));
                    var previousTint = frame.GetComponent<LineRenderer>().startColor;
                    player.Combat.SetCelebrationColor(null);
                    var expected = player.Combat.ReturnColorPreview.HasValue ?
                        Color.Lerp(previousTint, GamePalette.Get(player.Combat.ReturnColorPreview.Value), tongue.ReturnPreviewProgress) :
                        player.Combat.AccentColor;
                    frame.Refresh(0);
                    CheckTint(frame, expected);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            });
        }

        private static void CheckTint(PlayfieldFrame frame, Color expected)
        {
            foreach (var line in frame.GetComponentsInChildren<LineRenderer>())
            {
                var actual = line.startColor;
                Check(Mathf.Abs(actual.r - expected.r) < .005f && Mathf.Abs(actual.g - expected.g) < .005f &&
                    Mathf.Abs(actual.b - expected.b) < .005f, "Frame alternates white and earned colors only, or restores the player tint");
            }
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Playfield frame check failed: " + message); }
    }
}
