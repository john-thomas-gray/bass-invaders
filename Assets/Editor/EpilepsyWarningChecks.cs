using System.Reflection;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class EpilepsyWarningChecks
    {
        public static void Run()
        {
            Check(OpeningWarning.EpilepsyWarningTitle.Contains("WARNING") &&
                OpeningWarning.EpilepsyWarningMessage.Contains("photosensitive epilepsy") &&
                OpeningWarning.EpilepsyWarningMessage.Contains("consult a doctor"),
                "Opening warning uses standard photosensitive-epilepsy language");
            foreach (var size in new[] { new Vector2(237, 356), new Vector2(289, 625), new Vector2(625, 289),
                new Vector2(540, 960), new Vector2(1280, 720), new Vector2(1920, 1080) })
            {
                var warning = OpeningWarning.EpilepsyWarningRect(size.x, size.y);
                var title = OpeningWarning.EpilepsyWarningTitleRect(size.x, size.y);
                var message = OpeningWarning.EpilepsyWarningMessageRect(size.x, size.y);
                var proceed = OpeningWarning.EpilepsyWarningButtonRect(size.x, size.y, false);
                var disable = OpeningWarning.EpilepsyWarningButtonRect(size.x, size.y, true);
                Check(warning.xMin >= 0 && warning.xMax <= size.x && warning.yMin >= 0 && warning.yMax <= size.y &&
                    title.x == warning.x && title.width == warning.width && title.y == warning.y &&
                    message.x == warning.x && message.width == warning.width && message.yMin > title.yMax &&
                    message.yMax < proceed.yMin && proceed.yMax < disable.yMin && disable.yMax == warning.yMax &&
                    proceed.x == warning.x && disable.x == warning.x &&
                    proceed.width == warning.width && disable.width == warning.width &&
                    proceed.height >= 44 && disable.height >= 44,
                    "Opening warning stays centered and fits portrait and landscape canvases: " + size);
            }
            Debug.Log("Epilepsy warning checks passed: standard text and both buttons fit portrait and landscape canvases.");
        }

        public static void RunRuntime(GameSession session)
        {
            Check(Application.isPlaying && session.State == GameSession.RunState.MainMenu,
                "Warning checks run in the live opening menu");
            var shown = typeof(OpeningWarning).GetField("epilepsyWarningShown", BindingFlags.NonPublic | BindingFlags.Static);
            var music = session.GetComponent<GameplayMusicPlayer>();
            float menuElapsed = session.Menu.TitleIntroElapsed;
            void ResetWarning()
            {
                shown.SetValue(null, false);
                Check(session.Warning.Active && !music.ShouldPlayMusic, "Warning blocks playback before dismissal");
            }
            void CheckDismissed()
            {
                Check(!session.Warning.Active && session.State == GameSession.RunState.MainMenu &&
                    !session.Menu.Arriving && session.Menu.TitleIntroElapsed == menuElapsed && session.BlocksGameplayInput &&
                    music.ShouldPlayMusic, "Dismissal releases music without starting the menu or gameplay");
                // Returning players can skip the intro, so a leaked dismissal event is visible here.
                var firstLaunch = session.Menu.FirstLaunchIntro;
                var firstLaunchProperty = typeof(MainMenu).GetProperty("FirstLaunchIntro");
                try
                {
                    firstLaunchProperty.SetValue(session.Menu, false);
                    foreach (var key in new[] { KeyCode.Space, KeyCode.Return, KeyCode.KeypadEnter })
                        session.MenuInput.HandleKey(key);
                    session.MenuInput.ActivateTouch(Vector2.zero);
                    Check(session.Menu.TitleIntroElapsed == menuElapsed && !session.Menu.Arriving,
                        "Warning dismissal cannot also skip the title intro or start gameplay in the same frame");
                }
                finally { firstLaunchProperty.SetValue(session.Menu, firstLaunch); }
            }
            foreach (var key in new[] { KeyCode.Space, KeyCode.Return, KeyCode.KeypadEnter })
            {
                ResetWarning();
                Check(!session.MenuInput.HandleKey(KeyCode.P) && !session.MenuInput.HandleKey(KeyCode.R) &&
                    !session.MenuInput.HandleKey(KeyCode.Escape) && session.Warning.Active, "Other menu shortcuts leave the warning visible");
                session.Tick(.1f);
                Check(session.MenuInput.HandleKey(key), "Skip key is consumed: " + key);
                CheckDismissed();
            }
            bool previousMobile = GameSession.ForceMobileMenuForTests;
            try
            {
                foreach (bool mobile in new[] { false, true })
                {
                    GameSession.ForceMobileMenuForTests = mobile;
                    float scale = GameSession.GuiScaleFor(mobile, Screen.width, Screen.height);
                    var safe = Screen.safeArea;
                    var origin = new Vector2(safe.x, Screen.height - safe.yMax) / scale;
                    foreach (var point in new[] { Vector2.zero, new Vector2(Screen.width - 1, Screen.height - 1) })
                    {
                        ResetWarning();
                        Check(session.MenuInput.ActivateTouch(point) && session.Warning.Active,
                            "Clicks and taps outside the buttons leave the warning visible");
                    }
                    foreach (bool disable in new[] { false, true })
                    {
                        ResetWarning();
                        var button = OpeningWarning.EpilepsyWarningButtonRect(safe.width / scale, safe.height / scale, disable);
                        var guiPoint = (origin + button.center) * scale;
                        var point = new Vector2(guiPoint.x, Screen.height - guiPoint.y);
                        var metronome = MetronomeSettings.VisualEnabled;
                        Check(session.MenuInput.ActivateTouch(point), "Both buttons consume pointer input");
                        CheckDismissed();
                        var flicker = new FlickerSettings { enabled = true };
                        Check(OpeningWarning.FlickerDisabled == disable &&
                            (flicker.SampleAt(.5) == Vector2.one) == disable && MetronomeSettings.VisualEnabled == metronome,
                            "Disable Flashing Effects suppresses texture flicker and leaves the metronome alone");
                    }
                }
            }
            finally { GameSession.ForceMobileMenuForTests = previousMobile; }
            ResetWarning();
            session.Tick(3600);
            Check(session.Warning.Active && session.Menu.TitleIntroElapsed == menuElapsed,
                "Warning waits indefinitely without advancing the main screen");
            session.MenuInput.HandleKey(KeyCode.Return);
            CheckDismissed();
            session.Tick(0);
            Check(!session.Warning.Active, "Completed warning stays dismissed");
            Debug.Log("Epilepsy warning runtime checks passed: both choices, desktop and mobile pointer input, input isolation, music release and no timeout.");
        }

        private const string PendingKey = "CandyCruisers.EpilepsyWarningChecks";
        private static int dismissedFrame = -1;
        private static float introAtDismissal;

        static EpilepsyWarningChecks() => EditorApplication.update += Poll;

        public static void RunInPlayMode()
        {
            Run();
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            SessionState.SetBool(PendingKey, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Poll()
        {
            if (!SessionState.GetBool(PendingKey, false) || !EditorApplication.isPlaying || Time.timeSinceLevelLoad < .1f) return;
            try
            {
                var session = Object.FindFirstObjectByType<GameSession>();
                if (dismissedFrame < 0)
                {
                    RunRuntime(session);
                    dismissedFrame = Time.frameCount;
                    introAtDismissal = session.Menu.TitleIntroElapsed;
                    return;
                }
                if (Time.frameCount <= dismissedFrame) return;
                if (Time.frameCount == dismissedFrame + 1)
                {
                    float age = session.Menu.TitleIntroElapsed;
                    session.MenuInput.HandleKey(KeyCode.Return);
                    session.MenuInput.ActivateTouch(Vector2.zero);
                    Check(session.Menu.TitleIntroElapsed == age && !session.Menu.Arriving,
                        "The next frame also consumes lingering dismissal input without skipping the animation");
                    return;
                }
                Check(session.Menu.TitleIntroElapsed > introAtDismissal &&
                    session.Menu.TitleIntroElapsed < MainMenu.MenuWordIntroDuration && !session.Menu.Arriving,
                    "Title animation advances normally after the warning closes");
                var firstLaunch = session.Menu.FirstLaunchIntro;
                try
                {
                    typeof(MainMenu).GetProperty("FirstLaunchIntro").SetValue(session.Menu, false);
                    session.MenuInput.HandleKey(KeyCode.Return);
                    Check(session.Menu.TitleIntroElapsed == MainMenu.MenuWordIntroDuration && !session.Menu.Arriving,
                        "A fresh activation can still intentionally skip the intro after the guard expires");
                }
                finally { typeof(MainMenu).GetProperty("FirstLaunchIntro").SetValue(session.Menu, firstLaunch); }
                Debug.Log("Warning-to-title frame checks passed: dismissal isolated, intro advances, intentional skip preserved.");
                SessionState.SetBool(PendingKey, false);
                EditorApplication.Exit(0);
            }
            catch (System.Exception error)
            {
                SessionState.SetBool(PendingKey, false);
                Debug.LogException(error);
                EditorApplication.Exit(1);
            }
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new System.Exception("Epilepsy warning check failed: " + message); }
    }
}
