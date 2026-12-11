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
            Check(GameSession.EpilepsyWarningTitle.Contains("WARNING") &&
                GameSession.EpilepsyWarningMessage.Contains("photosensitive epilepsy") &&
                GameSession.EpilepsyWarningMessage.Contains("consult a doctor"),
                "Opening warning uses standard photosensitive-epilepsy language");
            foreach (var size in new[] { new Vector2(237, 356), new Vector2(289, 625), new Vector2(625, 289),
                new Vector2(540, 960), new Vector2(1280, 720), new Vector2(1920, 1080) })
            {
                var warning = GameSession.EpilepsyWarningRect(size.x, size.y);
                var title = GameSession.EpilepsyWarningTitleRect(size.x, size.y);
                var message = GameSession.EpilepsyWarningMessageRect(size.x, size.y);
                var proceed = GameSession.EpilepsyWarningButtonRect(size.x, size.y, false);
                var disable = GameSession.EpilepsyWarningButtonRect(size.x, size.y, true);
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
            var flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var shown = typeof(GameSession).GetField("epilepsyWarningShown", BindingFlags.NonPublic | BindingFlags.Static);
            var pointer = typeof(GameSession).GetMethod("ActivateMenuTouch", flags);
            var music = session.GetComponent<GameplayMusicPlayer>();
            float menuElapsed = session.MenuTitleIntroElapsed;
            void ResetWarning()
            {
                shown.SetValue(null, false);
                Check(session.OpeningWarningActive && !music.ShouldPlayMusic, "Warning blocks playback before dismissal");
            }
            void CheckDismissed()
            {
                Check(!session.OpeningWarningActive && session.State == GameSession.RunState.MainMenu &&
                    !session.MenuArriving && session.MenuTitleIntroElapsed == menuElapsed && session.BlocksGameplayInput &&
                    music.ShouldPlayMusic, "Dismissal releases music without starting the menu or gameplay");
                // Returning players can skip the intro, so a leaked dismissal event is visible here.
                var firstLaunch = session.FirstLaunchIntro;
                var firstLaunchProperty = typeof(GameSession).GetProperty("FirstLaunchIntro");
                try
                {
                    firstLaunchProperty.SetValue(session, false);
                    foreach (var key in new[] { KeyCode.Space, KeyCode.Return, KeyCode.KeypadEnter })
                        session.HandleMenuKey(key);
                    pointer.Invoke(session, new object[] { Vector2.zero });
                    Check(session.MenuTitleIntroElapsed == menuElapsed && !session.MenuArriving,
                        "Warning dismissal cannot also skip the title intro or start gameplay in the same frame");
                }
                finally { firstLaunchProperty.SetValue(session, firstLaunch); }
            }
            foreach (var key in new[] { KeyCode.Space, KeyCode.Return, KeyCode.KeypadEnter })
            {
                ResetWarning();
                Check(!session.HandleMenuKey(KeyCode.P) && !session.HandleMenuKey(KeyCode.R) &&
                    !session.HandleMenuKey(KeyCode.Escape) && session.OpeningWarningActive, "Other menu shortcuts leave the warning visible");
                session.Tick(.1f);
                Check(session.HandleMenuKey(key), "Skip key is consumed: " + key);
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
                        Check((bool)pointer.Invoke(session, new object[] { point }) && session.OpeningWarningActive,
                            "Clicks and taps outside the buttons leave the warning visible");
                    }
                    foreach (bool disable in new[] { false, true })
                    {
                        ResetWarning();
                        var button = GameSession.EpilepsyWarningButtonRect(safe.width / scale, safe.height / scale, disable);
                        var guiPoint = (origin + button.center) * scale;
                        var point = new Vector2(guiPoint.x, Screen.height - guiPoint.y);
                        var metronome = MetronomeSettings.VisualEnabled;
                        Check((bool)pointer.Invoke(session, new object[] { point }), "Both buttons consume pointer input");
                        CheckDismissed();
                        Check(MetronomeSettings.VisualEnabled == metronome,
                            "Neither choice changes the visual effects setting");
                    }
                }
            }
            finally { GameSession.ForceMobileMenuForTests = previousMobile; }
            ResetWarning();
            session.Tick(3600);
            Check(session.OpeningWarningActive && session.MenuTitleIntroElapsed == menuElapsed,
                "Warning waits indefinitely without advancing the main screen");
            session.HandleMenuKey(KeyCode.Return);
            CheckDismissed();
            session.Tick(0);
            Check(!session.OpeningWarningActive, "Completed warning stays dismissed");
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
                    introAtDismissal = session.MenuTitleIntroElapsed;
                    return;
                }
                if (Time.frameCount <= dismissedFrame) return;
                if (Time.frameCount == dismissedFrame + 1)
                {
                    float age = session.MenuTitleIntroElapsed;
                    session.HandleMenuKey(KeyCode.Return);
                    typeof(GameSession).GetMethod("ActivateMenuTouch", BindingFlags.NonPublic | BindingFlags.Instance)
                        .Invoke(session, new object[] { Vector2.zero });
                    Check(session.MenuTitleIntroElapsed == age && !session.MenuArriving,
                        "The next frame also consumes lingering dismissal input without skipping the animation");
                    return;
                }
                Check(session.MenuTitleIntroElapsed > introAtDismissal &&
                    session.MenuTitleIntroElapsed < GameSession.MenuWordIntroDuration && !session.MenuArriving,
                    "Title animation advances normally after the warning closes");
                var firstLaunch = session.FirstLaunchIntro;
                try
                {
                    typeof(GameSession).GetProperty("FirstLaunchIntro").SetValue(session, false);
                    session.HandleMenuKey(KeyCode.Return);
                    Check(session.MenuTitleIntroElapsed == GameSession.MenuWordIntroDuration && !session.MenuArriving,
                        "A fresh activation can still intentionally skip the intro after the guard expires");
                }
                finally { typeof(GameSession).GetProperty("FirstLaunchIntro").SetValue(session, firstLaunch); }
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
