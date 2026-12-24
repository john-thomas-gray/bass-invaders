using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class GameOverPresentationChecks
    {
        private const string FatalPlayCheck = "CandyCruisers.FatalMeltChecks";

        public static void RunSummaryChecks()
        {
            foreach (var size in new[] { new Vector2(320, 480), new Vector2(390, 844),
                new Vector2(540, 960), new Vector2(960, 540), new Vector2(1920, 1080), new Vector2(568, 320),
                new Vector2(1179, 2556) })
            foreach (bool mobile in new[] { false, true })
            {
                var canvas = size / GameSession.GuiScaleFor(mobile, size.x, size.y);
                var title = GameOverPresentation.TitleRect(canvas.x, canvas.y);
                var summary = GameOverPresentation.SummaryRect(canvas.x, canvas.y);
                var survival = GameOverPresentation.SurvivalRect(canvas.x, canvas.y);
                Check(survival.yMin >= summary.yMax && survival.yMax <= canvas.y - 16 &&
                    survival.xMin == summary.xMin && survival.xMax == summary.xMax,
                    "Survival time stays below the level and score and inside desktop and phone layouts");
                Check(summary.xMin >= 16 && summary.xMax <= canvas.x - 16 && summary.yMin >= title.yMax &&
                    summary.height == 26 && GameOverPresentation.SummaryText(7, 123456) == "LEVEL 3    SCORE 123,456",
                    "Game-over summary stays beneath the title and preserves the final level and score format");
            }
            Debug.Log("Game-over summary checks passed: final level, score and survival time fit beneath the title.");
        }

        static GameOverPresentationChecks() => EditorApplication.update += PollFatalPlayCheck;

        public static void RunFatalMeltInPlayMode()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            SessionState.SetBool(FatalPlayCheck, true);
            EditorApplication.EnterPlaymode();
        }

        private static void PollFatalPlayCheck()
        {
            if (!SessionState.GetBool(FatalPlayCheck, false) || !EditorApplication.isPlaying || Time.timeSinceLevelLoad < .5f) return;
            SessionState.SetBool(FatalPlayCheck, false);
            try
            {
                using var metronomes = new MetronomeCheckSettings();
                var session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
                if (session != null && session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Return);
                Run();
                PlayerDeathChecks.Run();
                Debug.Log("Fatal melt Play mode checks passed.");
                EditorApplication.Exit(0);
            }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        public static void RenderFatalMeltPreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            System.IO.Directory.CreateDirectory("TestResults/fatal-melt-frames");
            CaptureFatalMelt(true);
        }

        [MenuItem("Candy Cruisers/Check Fatal Melt")]
        public static void RunFatalMeltChecks()
        {
            using var metronomes = new MetronomeCheckSettings();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            System.IO.Directory.CreateDirectory("TestResults");
            Run();
            PlayerDeathChecks.Run();
            CaptureFatalMelt();
            Debug.Log("Fatal melt checks and portrait/landscape previews passed.");
        }
        public static void RunSpawnBorderChecks()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            CheckTransition();
            PlayfieldFrameChecks.RunColorChecks();
            Debug.Log("Stationary spawn border checks passed: arrival, repeat spawns, pause, fixed projection and widths, and color flashes.");
        }
        public static void RunDustChecks()
        {
            var random = UnityEngine.Random.state;
            var sizes = Enumerable.Range(0, 64).Select(_ => EnemyPlaceholderArt.RandomDustSize()).ToArray();
            Check(sizes.All(size => size >= .055f && size <= .16f) && sizes.Distinct().Count() > 32,
                "Dust sizes are randomized within their visible bounds");
            Check(UnityEngine.Random.state.Equals(random), "Dust sizes do not consume gameplay randomness");
            ColorClearCelebrationChecks.Run();
            PlayerDeathChecks.Run();
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            Run();
        }
        public static void Run()
        {
            CheckBeats();
            CheckTransition();
            PlayerMeltDeathChecks.Run();
            CheckBlackoutRendering();
            foreach (var size in new[] { new Vector2(320, 480), new Vector2(390, 844),
                new Vector2(540, 960), new Vector2(960, 540), new Vector2(1920, 1080), new Vector2(568, 320),
                new Vector2(1179, 2556) })
            foreach (bool mobile in new[] { false, true })
            {
                var canvas = size / GameSession.GuiScaleFor(mobile, size.x, size.y);
                var rect = GameOverPresentation.TitleRect(canvas.x, canvas.y);
                var summaryRect = GameOverPresentation.SummaryRect(canvas.x, canvas.y);
                var enemiesRect = GameOverPresentation.ClearsRect(canvas.x, canvas.y, false);
                var fleetsRect = GameOverPresentation.ClearsRect(canvas.x, canvas.y, true);
                Check(enemiesRect.yMin >= GameOverPresentation.SurvivalRect(canvas.x, canvas.y).yMax &&
                    !fleetsRect.Overlaps(enemiesRect) && fleetsRect.yMax <= canvas.y - 16 &&
                    fleetsRect.xMin >= 16 && fleetsRect.xMax <= canvas.x - 16,
                    "Enemy and fleet totals fit beneath survival time without overlap at desktop and phone sizes");
                var title = new GUIStyle
                {
                    font = Resources.Load<Font>("Fonts/Bungee-Regular"), fontSize = 48,
                    alignment = TextAnchor.MiddleCenter, wordWrap = false, padding = new RectOffset()
                };
                GameOverPresentation.FitTitle(title, rect);
                var content = new GUIContent(GameOverPresentation.Title);
                Check(GameOverPresentation.Title == "GAME OVER" && title.font != null,
                    "Game over uses uppercase text with the bundled main-title font");
                Check(rect.xMin >= 16 && rect.yMin >= 16 && rect.xMax <= canvas.x - 16 && rect.yMax <= canvas.y - 16 &&
                    Vector2.Distance(rect.center, new Vector2(canvas.x / 2, canvas.y * .4f)) < .001f,
                    "Game-over text stays horizontally centered and sits above the midpoint on portrait and landscape screens");
                Check(title.CalcSize(content).x <= rect.width && title.CalcHeight(content, rect.width) <= rect.height,
                    "The title fits on one line at desktop and mobile interface scales");
                Check(summaryRect.xMin >= 16 && summaryRect.xMax <= canvas.x - 16 && summaryRect.yMin >= rect.yMax &&
                    summaryRect.height == 26 && GameOverPresentation.SummaryText(7, 123456) == "LEVEL 3    SCORE 123,456",
                    "Game-over summary shows the final level and score in a centered white-text slot beneath the title");
            }
            Debug.Log("Game-over presentation checks passed: opposite beats, fixed hitboxes, stable framing, spinning pupils, X eyes, melted puddle, music slowdown, four-beat player-only fade, title-only reveal and input gating.");
        }

        public static void RunShatterAudio()
        {
            CheckShatterSpace();
            var root = new GameObject("Shatter audio check", typeof(SoundEffects));
            try
            {
                var clip = root.GetComponent<SoundEffects>().GetClip(SoundEffect.PlayerShatter);
                var samples = new float[clip.samples * clip.channels];
                Check(clip.channels == 2 && Near(clip.length, ArcadeSoundClips.ShatterTailSeconds) &&
                    clip.GetData(samples, 0) && samples.Any(value => Mathf.Abs(value) > .1f) &&
                    samples.All(value => !float.IsNaN(value) && Mathf.Abs(value) < 1) && Mathf.Abs(samples.Last()) < .001f,
                    "Stereo shattering audio is audible, unclipped and has a clean reverberant tail");
                int oldTail = Mathf.RoundToInt(2.1f * clip.frequency) * clip.channels;
                Check(samples.Skip(oldTail).Any(value => Mathf.Abs(value) > .00005f),
                    "The longer shatter tail remains audible past the previous 2.1-second cutoff");
                Debug.Log("Shatter audio checks passed: early cue support and longer stereo reverb tail.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckBeats()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var enemy = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var art = new GameObject("Pulse player art").transform;
                art.SetParent(player.transform, false);
                var body = new GameObject("Body", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                body.transform.SetParent(art, false);
                body.sprite = EnemyPlaceholderArt.Triangle;
                var playerVisuals = CharacterVisuals.Ensure(player.gameObject);
                playerVisuals.Configure(body, art);
                var enemyBounds = enemy.HitBounds;
                var playerBounds = player.HitBounds;
                var scale = enemy.Visuals.Root.localScale;
                for (int beat = 0; beat < 4; beat++)
                {
                    enemy.Visuals.RefreshBeat(beat, false);
                    playerVisuals.RefreshBeat(beat, true);
                    Check(Near(enemy.Visuals.BeatScale, 1.09f) && Near(playerVisuals.BeatScale, 1), "Enemies peak on the downbeat");
                    enemy.Visuals.RefreshBeat(beat + .5f, false);
                    playerVisuals.RefreshBeat(beat + .5f, true);
                    Check(Near(enemy.Visuals.BeatScale, 1) && Near(playerVisuals.BeatScale, 1.09f), "Player peaks on the opposite half-beat");
                    Check(enemy.HitBounds == enemyBounds && player.HitBounds == playerBounds && enemy.Visuals.Root.localScale == scale,
                        "Beat animation leaves gameplay bounds and authored art scale unchanged");
                }
                enemy.GetComponent<EnemyAbilities>().BeginSpawnEffect();
                enemy.Visuals.RefreshBeat(4, false);
                Check(enemy.Visuals.Body.transform.localScale == Vector3.zero, "Beat cannot reveal a zero-scale spawning enemy");
                enemy.GetComponent<EnemyPresentation>().Tick(.8f, EnemyColor.Red, 0);
                var clone = ProgressionChecks.Add(grid, EnemyColor.Yellow, 1, 0);
                clone.Visuals.CopyVisualScale(enemy.Visuals);
                Check(Vector3.Distance(clone.Visuals.Root.lossyScale, enemy.Visuals.Root.lossyScale / enemy.Visuals.BeatScale) < .0001f,
                    "Disguises do not bake a transient beat into their copied size");
                enemy.Visuals.enabled = false;
                if (!Application.isPlaying) Invoke(enemy.Visuals, "OnDisable");
                Check(enemy.Visuals.BeatScale == 1, "Disabling visuals restores the resting scale");
            });
        }

        private static void CheckTransition()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                UseChildPlayerArtwork(grid, player, tongue);
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) Invoke(session, "OnEnable");
                Invoke(session, "Start");
                var music = grid.GetComponent<GameplayMusicPlayer>();
                var frameRoot = new GameObject("Playfield frame fixture", typeof(LineRenderer), typeof(PlayfieldFrame));
                try
                {
                    var boundary = frameRoot.GetComponent<LineRenderer>();
                    boundary.useWorldSpace = false;
                    boundary.positionCount = 4;
                    boundary.SetPositions(new[] { new Vector3(-3, -5.5f), new Vector3(-3, 5.5f),
                        new Vector3(3, 5.5f), new Vector3(3, -5.5f) });
                    var frame = frameRoot.GetComponent<PlayfieldFrame>();
                    frame.Configure(player);
                    var lines = frame.GetComponentsInChildren<LineRenderer>();
                    var widths = lines.Select(line => line.startWidth).ToArray();
                    var positions = lines.Select(line => line.GetPosition(0)).ToArray();
                    var restingScale = Vector3.one * .95f;
                    frame.transform.localScale = restingScale;
                    var camera = EnsureCamera();
                    var framing = camera.GetComponent<GameplayFraming>();
                    framing.Refresh();
                    var restingProjection = camera.projectionMatrix;
                    var restingView = camera.worldToCameraMatrix;
                    session.StartRun();
                    // Advance the silent fallback here; real audio arrival has separate frame checks.
                    music.StopPlayback();
                    session.Tick(2);
                    Check(grid.Fleet.PendingSpawnCount > 0, "The opening fleet is arriving");
                    frame.Refresh(0);
                    var colors = lines.Select(line => line.startColor).ToArray();
                    var playerBounds = player.HitBounds;
                    grid.Formation.FinishFormationMotion();
                    var enemy = grid.GetComponentInChildren<GridEnemy>();
                    var enemyBounds = enemy.HitBounds;
                    frame.Refresh(0);
                    framing.Refresh();
                    Check(camera.projectionMatrix == restingProjection && camera.worldToCameraMatrix == restingView,
                        "Fleet arrival keeps the playfield in its original screen position");
                    for (int i = 0; i < lines.Length; i++)
                        Check(Near(lines[i].startWidth, widths[i]) &&
                            lines[i].startColor == colors[i] && lines[i].GetPosition(0) == positions[i],
                            "All rim segments preserve their width, tint and geometry during wave spawn");
                    foreach (var point in new[] { player.transform.position, enemy.transform.position,
                        tongue.transform.position, new Vector3(-2, 1), new Vector3(1, -3) })
                        Check(Vector3.Distance(camera.ScreenToWorldPoint(camera.WorldToScreenPoint(point)), point) < .0001f,
                            "Screen coordinates map back to the original playfield point");
                    Check(player.HitBounds == playerBounds && enemy.HitBounds == enemyBounds && Near(PlayerMovement.Wrap(3.1f), -2.9f) &&
                        frame.transform.localScale == restingScale,
                        "Fleet arrival preserves hitboxes, wrap boundaries and frame scale");
                    frame.enabled = false;
                    if (!Application.isPlaying) Invoke(frame, "OnDisable");
                    Check(frame.transform.localScale == restingScale &&
                        lines.Select((line, i) => Near(line.startWidth, widths[i])).All(value => value),
                        "Disabling the frame preserves its authored scale and rim widths");

                    var sounds = grid.GetComponent<SoundEffects>();
                    int gameOverCues = 0, shatters = 0;
                    sounds.CuePlayed += (effect, pitch) =>
                    {
                        if (effect == SoundEffect.GameOver) gameOverCues++;
                        if (effect == SoundEffect.PlayerShatter) shatters++;
                    };
                    var settings = new SerializedObject(music);
                    settings.FindProperty("volume").floatValue = .3f;
                    settings.FindProperty("muted").boolValue = true;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    music.UpdatePlayback();
                    var track = music.Source.clip;
                    float musicVolume = music.Source.volume;
                    float fadeSeconds = music.SecondsForBeats(4);
                    var playerArt = CharacterVisuals.Ensure(player.gameObject).Root;
                    var playerPosition = player.transform.position;
                    var fadeStart = VisualCenterViewport(playerArt);
                    session.Progress.Reset(9);
                    Invoke(session, "BeginPlayerDeath");
                    Check(grid.GetComponentInChildren<FatalImpactBackdrop>() == null,
                        "The fatal impact waits until the four-beat blackout completes");
                    Check(music.Source.clip == track && music.ShouldPlayMusic && Near(music.Source.volume, musicVolume) &&
                        music.Source.pitch == 1 && session.GameOver.MusicGain == 1 && session.GameOver.BlackoutOpacity == 0 && shatters == 0,
                        "Fatal hit keeps the current music intact before the four-beat collapse advances");
                    Check(!session.MenuInput.HandleKey(KeyCode.R) && !session.MenuInput.HandleKey(KeyCode.M), "Death cannot be skipped by menu keys");
                    Check(Near(session.GameOver.BlackoutSeconds, fadeSeconds), "The fade captures four mapped beats before the music stops");
                    session.Tick(session.GameOver.BlackoutSeconds / 2);
                    var fadeMid = VisualCenterViewport(playerArt);
                    Check(music.Source.clip == track && Near(music.Source.volume, musicVolume * .5f) &&
                        Near(music.Source.pitch, .2f) && music.Source.mute,
                        "Halfway through the blackout, the music runs at one fifth speed and half volume without overriding mute");
                    Check(Near(session.GameOver.BlackoutOpacity, .5f) && Near(session.GameOver.ScoreOpacity, .5f) &&
                        shatters == 0 && session.GameOver.TitleOpacity == 0 && CharacterVisuals.Ensure(player.gameObject).Body.enabled &&
                        grid.GetComponentInChildren<FatalImpactBackdrop>() == null,
                        "Scene and score fade together while the intact player stays visible without an impact");
                    Check(Vector2.Distance(fadeMid, Vector2.one * .5f) < Vector2.Distance(fadeStart, Vector2.one * .5f) &&
                        player.transform.position == playerPosition,
                        "The held player artwork moves toward centerstage without moving the gameplay object");
                    session.Tick(session.GameOver.BlackoutSeconds / 4);
                    Check(Near(session.GameOver.BlackoutOpacity, Mathf.SmoothStep(0, 1, .75f)) &&
                        CharacterVisuals.Ensure(player.gameObject).Body.enabled && shatters == 0 &&
                        grid.GetComponentInChildren<FatalImpactBackdrop>() == null && session.GameOver.TitleOpacity == 0,
                        "After three beats the player is still intact and all later death effects are waiting");
                    session.Tick(session.GameOver.BlackoutSeconds / 4);
                    Check(grid.GetComponentInChildren<FatalImpactBackdrop>() == null, "The melt never creates an impact backdrop");
                    Check(session.GameOver.BlackoutOpacity == 1 && session.GameOver.ScoreOpacity == 0 && shatters == 0,
                        "Everything behind the player reaches black before the dizzy-eye sequence");
                    Check(!music.ShouldPlayMusic && !music.Source.isPlaying && music.Source.volume == 0,
                        "The slowing track reaches silence before the dizzy eyes and melt");
                    var cover = grid.GetComponentInChildren<GameOverBlackout>().GetComponent<SpriteRenderer>();
                    Check(cover.enabled && cover.color == Color.black && cover.sortingOrder == GameOverBlackout.CoverOrder,
                        "A fully opaque black cover obscures enemies, projectiles, effects and rim");
                    if (Application.isPlaying)
                    {
                        var cue = (PresentationCue)typeof(GameOverPresentation).GetField("deathCue", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(session.GameOver);
                        Check(cue.GetComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder > GameOverBlackout.CoverOrder,
                            "Player-death artwork renders above the blackout, including replacement prefabs");
                        Check(Vector2.Distance(Camera.main.WorldToViewportPoint(cue.transform.position), Vector2.one * .5f) < .01f,
                            "Player-death artwork begins at centerstage after the blackout fade");
                        Check(cue.GetComponentInChildren<PlayerMeltDeath>() != null &&
                            cue.GetComponentsInChildren<PlayerDeathBurst>().Length == 0,
                            "Game-over death uses the eye-and-melt sequence instead of the ordinary player shatter burst");
                        Check(cue.GetComponentInChildren<PlayerMeltDeath>().GetComponentsInChildren<SpriteRenderer>().Any(sprite => sprite.enabled),
                            "The dizzy player remains visible at full scene blackout");
                    }
                    session.Tick(.0801f);
                    Check(shatters == 0 && gameOverCues == 0 && session.State == GameSession.RunState.Dying,
                        "The melt starts without an explosion or game-over sound");
                    session.Tick(.0601f);
                    session.Tick(.3f);
                    Check(shatters == 0 && session.GameOver.TitleOpacity == 0, "The silent eye-and-melt sequence finishes before the title appears");
                    session.Tick(PlayerMeltDeath.Duration - .14f - .3f);
                    Check(session.State == GameSession.RunState.GameOver && shatters == 0 && session.GameOver.TitleOpacity == 0,
                        "Finishing death does not replay a sound or snap the title into view");
                    Check(!session.MenuInput.HandleKey(KeyCode.Return) && !session.MenuInput.HandleKey(KeyCode.R) && !session.MenuInput.HandleKey(KeyCode.M),
                        "Early menu keys cannot bypass the fade");
                    Check(!session.MenuInput.ActivateTouch(new Vector2(Screen.width / 2f, Screen.height / 2f)),
                        "Touches cannot skip the title reveal");
                    Check(session.GameOver.ScoreOpacity == 0,
                        "The score display is absent from the title-only game-over screen");
                    session.Tick(GameOverPresentation.TitleFadeSeconds / 2);
                    Check(Near(session.GameOver.TitleOpacity, .5f) && !session.GameOver.TitleReady && music.Source.volume == 0 &&
                        !music.Source.isPlaying && music.Source.mute && session.GameOver.BlackoutOpacity == 1,
                        "The title fades immediately after death over black without resuming music or overriding mute");
                    float opacity = session.GameOver.TitleOpacity;
                    session.Tick(-1);
                    Check(session.GameOver.TitleOpacity == opacity, "Negative ticks cannot reverse the fade");
                    session.Pause();
                    Check(!session.IsPaused, "Pause cannot obscure the game-over transition");
                    session.Tick(GameOverPresentation.TitleFadeSeconds / 2 + .001f);
                    Check(session.GameOver.TitleReady && session.GameOver.TitleOpacity == 1, "Input unlocks only after the title is fully visible");
                    session.Tick(2);
                    Invoke(session, "EndGame");
                    Check(gameOverCues == 0 && shatters == 0 && session.GameOver.TitleReady && music.Source.volume == 0 && !music.ShouldPlayMusic &&
                        !music.Source.isPlaying, "Repeated game-over calls never replay the cue or restart the music");
                }
                finally { UnityEngine.Object.DestroyImmediate(frameRoot); }
            });
        }

        private static void UseChildPlayerArtwork(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            // Match the scene's separate artwork root so the fade can move it without moving the player.
            var original = CharacterVisuals.Ensure(player.gameObject).Body;
            var body = new GameObject("Player artwork", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            body.transform.SetParent(player.transform, false);
            EditorUtility.CopySerialized(original, body);
            UnityEngine.Object.DestroyImmediate(original);
            player.Configure(grid, tongue, body);
            CharacterVisuals.Ensure(player.gameObject).Configure(body, body.transform);
        }
        private static Vector2 VisualCenterViewport(Transform artwork)
        {
            var sprites = artwork.GetComponentsInChildren<SpriteRenderer>(true);
            if (sprites.Length == 0) return EnsureCamera().WorldToViewportPoint(artwork.position);
            var bounds = sprites[0].bounds;
            for (int i = 1; i < sprites.Length; i++) bounds.Encapsulate(sprites[i].bounds);
            return EnsureCamera().WorldToViewportPoint(bounds.center);
        }
        private static Camera EnsureCamera()
        {
            var camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Game-over check camera", typeof(Camera), typeof(GameplayFraming));
                cameraObject.tag = "MainCamera";
                camera = cameraObject.GetComponent<Camera>();
            }
            if (camera.GetComponent<GameplayFraming>() == null) camera.gameObject.AddComponent<GameplayFraming>();
            camera.orthographic = true;
            camera.orthographicSize = 5.5f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 100;
            camera.transform.SetPositionAndRotation(new Vector3(0, 0, -10), Quaternion.identity);
            return camera;
        }
        private static bool Near(float a, float b) => Mathf.Abs(a - b) < .0001f;
        private static void Invoke(object target, string method) => target.GetType()
            .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Game-over presentation check failed: " + message); }

        private static void CheckBlackoutRendering()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                UseChildPlayerArtwork(grid, player, tongue);
                ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                var cue = PresentationCue.Spawn(null, PresentationCue.Kind.PlayerMelt,
                    CharacterVisuals.Ensure(player.gameObject).Body, EnemyColor.Blue, 1);
                cue.enabled = false;
                cue.Tick(.3f);
                var cover = GameOverBlackout.Create(grid.transform, cue);
                var playerArt = CharacterVisuals.Ensure(player.gameObject).Root;
                var playerGroup = playerArt.gameObject.AddComponent<UnityEngine.Rendering.SortingGroup>();
                playerGroup.sortingOrder = 123;
                playerGroup.enabled = false;
                var camera = EnsureCamera();
                cue.transform.position = camera.ViewportToWorldPoint(new Vector3(.5f, .5f,
                    camera.WorldToViewportPoint(cue.transform.position).z));
                var framing = camera.GetComponent<GameplayFraming>();
                var previousTarget = camera.targetTexture;
                var previousActive = RenderTexture.active;
                // The cabinet is drawn above the world cover and fades through its session.
                var frame = UnityEngine.Object.FindFirstObjectByType<PlayfieldFrame>();
                var sceneSession = frame != null ? UnityEngine.Object.FindFirstObjectByType<GameSession>() : null;
                var stateProperty = typeof(GameSession).GetProperty("State");
                var deathElapsedField = typeof(GameOverPresentation).GetField("deathElapsed", BindingFlags.Instance | BindingFlags.NonPublic);
                var previousState = sceneSession != null ? sceneSession.State : default;
                var previousDeathElapsed = sceneSession != null ? deathElapsedField.GetValue(sceneSession.GameOver) : null;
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
                            Check(Near(camera.aspect, size.x / (float)size.y), "Blackout camera matches the render target at " + size);
                            Rect region = default;
                            foreach (bool holdingPlayer in new[] { true, false })
                            {
                                cue.gameObject.SetActive(!holdingPlayer);
                                foreach (var sprite in playerArt.GetComponentsInChildren<SpriteRenderer>()) sprite.enabled = holdingPlayer;
                                if (holdingPlayer) cover.HoldPlayer(playerArt);
                                else cover.ShowDeath(cue);
                                Check(holdingPlayer ? playerGroup.enabled && playerGroup.sortingOrder > GameOverBlackout.CoverOrder :
                                    !playerGroup.enabled && playerGroup.sortingOrder == 123,
                                    "Player artwork is lifted above the fade, then its authored sorting is restored");
                                foreach (float opacity in new[] { 0f, .5f, 1f })
                                {
                                    cover.Present(opacity);
                                    if (sceneSession != null)
                                    {
                                        stateProperty.SetValue(sceneSession, GameSession.RunState.Dying);
                                        deathElapsedField.SetValue(sceneSession.GameOver, opacity * sceneSession.GameOver.BlackoutSeconds);
                                        frame.Refresh(0);
                                    }
                                    var position = holdingPlayer ? playerArt.position : cue.transform.position;
                                    var center = camera.WorldToViewportPoint(position);
                                    var edge = camera.WorldToViewportPoint(position + new Vector3(1.2f, 1.2f));
                                    region = new Rect((2 * center.x - edge.x) * size.x, (2 * center.y - edge.y) * size.y,
                                        2 * (edge.x - center.x) * size.x, 2 * (edge.y - center.y) * size.y);
                                    camera.Render();
                                    RenderTexture.active = target;
                                    pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                                    pixels.Apply();
                                    int inside = 0, outside = 0;
                                    var data = pixels.GetPixels32();
                                    for (int i = 0; i < data.Length; i++)
                                    {
                                        var pixel = data[i];
                                        if (pixel.r + pixel.g + pixel.b <= 30) continue;
                                        if (region.Contains(new Vector2(i % size.x, i / size.x))) inside++;
                                        else outside++;
                                    }
                                    Check(inside > 5, "Intact player and subsequent death remain visible through the blackout at " + size +
                                        ", holding=" + holdingPlayer + ", opacity=" + opacity + ", inside=" + inside + ", outside=" + outside + ", region=" + region);
                                    Check(opacity < 1 ? outside > 100 : outside == 0,
                                        "Blackout hides all world pixels outside the player at " + size +
                                        ", holding=" + holdingPlayer + ", opacity=" + opacity + ", outside=" + outside);
                                    if (opacity == 1)
                                        System.IO.File.WriteAllBytes("TestResults/fatal-" + (holdingPlayer ? "held-player-" : "blackout-") +
                                            size.x + "x" + size.y + ".png", pixels.EncodeToPNG());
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
                    if (sceneSession != null)
                    {
                        stateProperty.SetValue(sceneSession, previousState);
                        deathElapsedField.SetValue(sceneSession.GameOver, previousDeathElapsed);
                        frame.Refresh(0);
                    }
                    cover.HoldPlayer(playerArt);
                    framing.Refresh();
                    if (!Application.isPlaying) Invoke(cover, "OnDestroy");
                    UnityEngine.Object.DestroyImmediate(cover.gameObject);
                    Check(!playerGroup.enabled && playerGroup.sortingOrder == 123,
                        "Destroying a blackout mid-fade restores the player's authored sorting");
                    UnityEngine.Object.DestroyImmediate(cue.gameObject);
                }
            });
        }

        private static void CaptureFatalMelt(bool animation = false) => PlayerMeltDeathChecks.CapturePreview(animation);

        private static void CheckShatterSpace()
        {
            var impulse = (float[])typeof(ArcadeSoundClips).GetMethod("ShatterSpace", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { new[] { 1f } });
            int leftEcho = Mathf.RoundToInt(ArcadeSoundClips.ShatterEchoSeconds * ArcadeSoundClips.SampleRate);
            int rightEcho = Mathf.RoundToInt((ArcadeSoundClips.ShatterEchoSeconds + .035f) * ArcadeSoundClips.SampleRate);
            Check(impulse[0] > .9f && impulse[1] > .9f, "Room processing preserves the immediate dry impact");
            Check(impulse[leftEcho * 2] > .3f && impulse[rightEcho * 2 + 1] > .3f,
                "Separate left and right echoes land at their configured delays");
            Check(impulse[Mathf.RoundToInt(.0311f * ArcadeSoundClips.SampleRate) * 2] > .1f,
                "Room reflections start before the distinct echo");
            int diffuse = 0;
            double middleEnergy = 0, lateEnergy = 0, stereoDifference = 0;
            int frames = impulse.Length / 2;
            for (int i = 0; i < frames; i++)
            {
                float left = impulse[i * 2], right = impulse[i * 2 + 1];
                Check(!float.IsNaN(left) && !float.IsNaN(right) && Mathf.Abs(left) < 1 && Mathf.Abs(right) < 1,
                    "Feedback stays finite and below clipping");
                stereoDifference += Mathf.Abs(left - right);
                if (i > .08f * ArcadeSoundClips.SampleRate && Mathf.Abs(left) > .00001f) diffuse++;
                if (i > .3f * ArcadeSoundClips.SampleRate && i < .6f * ArcadeSoundClips.SampleRate) middleEnergy += left * left;
                if (i > 1.5f * ArcadeSoundClips.SampleRate && i < 1.8f * ArcadeSoundClips.SampleRate) lateEnergy += left * left;
            }
            Check(diffuse > 1000 && stereoDifference > 1 && middleEnergy > lateEnergy * 10 && lateEnergy > 0,
                "Reverb forms a diffuse stereo tail that naturally decays after the original shatter");
            Check(impulse[impulse.Length - 1] == 0 && impulse[impulse.Length - 2] == 0,
                "Both reverb channels end at silence without a cutoff click");
        }
    }
}
