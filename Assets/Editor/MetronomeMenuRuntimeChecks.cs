using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class MetronomeMenuRuntimeChecks
    {
        private const string Pending = "CandyCruisers.MetronomeMenuChecks";
        private static int stage;
        private static double began, changed;
        private static double pausedSeconds;
        static MetronomeMenuRuntimeChecks() => EditorApplication.update += Poll;
        public static void RunDesktop() => RunSized(960, 640, false);
        public static void RunPhone() => RunSized(440, 900, true);
        private static void RunSized(int width, int height, bool phone)
        {
            MetronomeCheckSettings.BeginRuntime(Pending);
            SessionState.SetBool(Pending + ".HadArtwork", PlayerPrefs.HasKey(PlayerArtwork.PreferenceKey));
            SessionState.SetInt(Pending + ".Artwork", PlayerPrefs.GetInt(PlayerArtwork.PreferenceKey));
            PlayerPrefs.DeleteKey(PlayerArtwork.PreferenceKey);
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            foreach (var existing in Resources.FindObjectsOfTypeAll(type)) ((EditorWindow)existing).Close();
            var window = (EditorWindow)ScriptableObject.CreateInstance(type);
            window.ShowUtility(); window.position = new Rect(40, 40, width, height); window.Focus();
            type.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .SetValue(window, 0); // Free aspect keeps the requested desktop or phone dimensions.
            SessionState.SetBool(Pending + ".Phone", phone);
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        private static void Poll()
        {
            if (!SessionState.GetBool(Pending, false) || !EditorApplication.isPlaying) return;
            try
            {
                Application.runInBackground = true;
                if (began == 0) began = EditorApplication.timeSinceStartup;
                Check(EditorApplication.timeSinceStartup - began < 45, "Options playback timed out at stage " + stage);
                bool phone = SessionState.GetBool(Pending + ".Phone", false);
                GameSession.ForceMobileMenuForTests = phone;
                GameplayFraming.ForceIphoneNotchOffsetForTests = phone;
                var session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
                if (session == null) return;
                if (session.IsPaused && (stage == 0 || stage == 1 || stage == 2 || stage == 5 || stage == 8)) session.Resume();
                var music = session.GetComponent<GameplayMusicPlayer>();
                var screen = new Vector2(Screen.width, Screen.height);
                float scale = GameSession.GuiScaleFor(phone, screen.x, screen.y);
                var entry = SettingsMenu.MetronomeMenuButtonRect(screen, Screen.safeArea, scale, phone);
                var panel = SettingsMenu.MetronomeMenuRect(screen, Screen.safeArea, scale, phone);
                string prefix = "TestResults/metronome-menu-" + (phone ? "phone-" : "desktop-");
                if (stage == 0)
                {
                    if (session.State != GameSession.RunState.MainMenu) return;
                    session.LevelCatalog = null;
                    if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                    if (!music.Source.isPlaying || session.Menu.TitleIntroElapsed < MainMenu.MenuWordIntroDuration) return;
                    DeveloperOptions.PlayerInvincible = true;
                    Check(!MetronomeSettings.VoiceEnabled && !MetronomeSettings.VisualEnabled && !MetronomeSettings.RoundClockEnabled &&
                        session.ElapsedRoundSeconds == 0 && music.ContainsTrack(music.Source.clip.name),
                        "Fresh playback uses regular music with both metronomes off");
                    SoundEffectsChecks.CheckTongueToggle();
                    Directory.CreateDirectory("TestResults");
                    ScreenCapture.CaptureScreenshot(prefix + "main.png");
                    Next(1);
                }
                else if (stage == 1 && Ready())
                {
                    Check(!session.Settings.MetronomeAvailable && !session.Settings.MetronomeOpen &&
                        !session.MenuInput.HandleKey(KeyCode.F9) && !session.MenuInput.HandleKey(KeyCode.F10),
                        "Main menu has neither visible metronome controls nor active shortcuts");
                    session.StartRun();
                    Next(2);
                }
                else if (stage == 2 && session.State == GameSession.RunState.Playing && !session.GetComponent<EnemyGrid>().Formation.FormationMoving)
                {
                    foreach (var presentation in session.GetComponentsInChildren<EnemyPresentation>())
                        if (presentation.IsPhasing) return;
                    session.Pause();
                    pausedSeconds = session.ElapsedRoundSeconds;
                    Tap(session, entry, screen, scale);
                    Check(session.Settings.MetronomeOpen && session.IsPaused, "Pause opens the metronome options");
                    Check(PlayerArtwork.Label == "Bumbus 16" && PlayerVisuals.Body.sprite.name == "Bumbus16Body",
                        "A fresh game starts with Bumbus 16");
                    ScreenCapture.CaptureScreenshot(prefix + "off.png");
                    Next(3);
                }
                else if (stage == 3 && Ready())
                {
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 0), screen, scale);
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 1), screen, scale);
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 2), screen, scale);
                    Check(session.IsPaused && MetronomeSettings.VoiceEnabled && MetronomeSettings.VisualEnabled &&
                        MetronomeSettings.RoundClockEnabled && !session.Hud.RoundClockVisible &&
                        session.ElapsedRoundSeconds == pausedSeconds && !music.ShouldPlayMusic,
                        "All options can be enabled while pause freezes elapsed round time");
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 3), screen, scale);
                    var sfxLayout = new SongSelectionMenu.Layout(screen, Screen.safeArea, scale, phone);
                    Tap(session, sfxLayout.Row(0), screen, scale);
                    Tap(session, sfxLayout.Back, screen, scale);
                    Check(!TongueSoundSettings.Enabled && PlayerPrefs.GetInt(TongueSoundSettings.EnabledKey) == 0 &&
                        session.IsPaused && session.Settings.MetronomeOpen, "Touch disables and saves tongue sound");
                    CycleArtwork(session, panel, screen, scale, 1, "Bumbus 32", "BumbusBody");
                    ScreenCapture.CaptureScreenshot(prefix + "on.png");
                    Next(4);
                }
                else if (stage == 4 && Ready())
                {
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 5), screen, scale);
                    Check(session.IsPaused && !session.Settings.MetronomeOpen, "Back returns to pause without resuming");
                    session.Resume();
                    Next(5);
                }
                else if (stage == 5 && EditorApplication.timeSinceStartup - changed > 1.25 && music.Source.isPlaying)
                {
                    Check(session.Hud.VisualMetronomeVisible && session.Hud.RoundClockVisible && session.ElapsedRoundSeconds > pausedSeconds && music.Source.loop &&
                        music.Source.clip.name == GameplayMusicPlayer.CountingResourceName && !session.Settings.MetronomeAvailable,
                        "The enabled voice and visual metronomes play after resume");
                    ScreenCapture.CaptureScreenshot(prefix + "game.png");
                    Next(6);
                }
                else if (stage == 6 && Ready())
                {
                    session.Pause();
                    pausedSeconds = session.ElapsedRoundSeconds;
                    Tap(session, entry, screen, scale);
                    Check(session.Settings.MetronomeOpen && session.IsPaused, "Pause reopens the saved options");
                    Check(PlayerArtwork.Label == "Bumbus 32" && PlayerVisuals.Body.sprite.name == "BumbusBody",
                        "The chosen player survives resume and reopening settings");
                    CycleArtwork(session, panel, screen, scale, 2, "Original", "Original");
                    Check(!TongueSoundSettings.Enabled, "Tongue sound stays disabled after resume and reopening settings");
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 3), screen, scale);
                    var sfxLayout = new SongSelectionMenu.Layout(screen, Screen.safeArea, scale, phone);
                    Tap(session, sfxLayout.Row(0), screen, scale);
                    Tap(session, sfxLayout.Back, screen, scale);
                    Check(TongueSoundSettings.Enabled, "Touch enables tongue sound again");
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 0), screen, scale);
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 1), screen, scale);
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 2), screen, scale);
                    Check(session.IsPaused && !music.ShouldPlayMusic && !MetronomeSettings.VoiceEnabled && !MetronomeSettings.VisualEnabled &&
                        !MetronomeSettings.RoundClockEnabled,
                        "Disabling the metronomes preserves pause");
                    ScreenCapture.CaptureScreenshot(prefix + "pause-off.png");
                    Next(7);
                }
                else if (stage == 7 && Ready())
                {
                    Check(session.ElapsedRoundSeconds == pausedSeconds, "Rendered options do not advance the paused clock");
                    CycleArtwork(session, panel, screen, scale, 0, "Bumbus 16", "Bumbus16Body");
                    Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 5), screen, scale);
                    session.Resume();
                    Next(8);
                }
                else if (stage == 8 && Ready() && music.Source.isPlaying)
                {
                    Check(music.ContainsTrack(music.Source.clip.name) && music.Source.clip.name != GameplayMusicPlayer.CountingResourceName &&
                        !session.Hud.VisualMetronomeVisible && !session.Hud.RoundClockVisible && !session.IsPaused && session.ElapsedRoundSeconds > pausedSeconds,
                        "Turning the options off restores regular playback and hides the counter");
                    session.Pause();
                    Check(session.MenuInput.HandleKey(KeyCode.F7), "The paused clock shortcut is available");
                    session.Resume();
                    Next(9);
                }
                else if (stage == 9 && Ready())
                {
                    Check(session.Hud.RoundClockVisible && !session.Hud.VisualMetronomeVisible && !MetronomeSettings.VoiceEnabled,
                        "The round clock can appear independently of both metronomes");
                    ScreenCapture.CaptureScreenshot(prefix + "clock-only.png");
                    Next(10);
                }
                else if (stage == 10 && Ready())
                {
                    Debug.Log("Metronome menu runtime checks passed: " + (phone ? "phone" : "desktop") +
                        ", clean main menu, pause-only controls, player artwork, voice playback, visual counter, saved switches and restored music.");
                    Finish(0);
                }
            }
            catch (Exception error) { Debug.LogException(error); Finish(1); }
        }
        private static CharacterVisuals PlayerVisuals => GameObject.Find("Player").GetComponent<CharacterVisuals>();
        private static void CycleArtwork(GameSession session, Rect panel, Vector2 screen, float scale,
            int choice, string label, string spriteName)
        {
            var visuals = PlayerVisuals;
            var bounds = visuals.HitBounds;
            Tap(session, SettingsMenu.MetronomeMenuRowRect(panel, 4), screen, scale);
            Check(PlayerPrefs.GetInt(PlayerArtwork.PreferenceKey, -1) == choice && PlayerArtwork.Label == label &&
                visuals.Body.sprite.name == spriteName, "The player setting saves and immediately displays " + label);
            Check(session.IsPaused && session.Settings.MetronomeOpen && session.ElapsedRoundSeconds == pausedSeconds &&
                visuals.HitBounds == bounds, "Changing artwork preserves pause and collision bounds");
        }
        private static bool Ready() => EditorApplication.timeSinceStartup - changed > .35;
        private static void Next(int next) { stage = next; changed = EditorApplication.timeSinceStartup; }
        private static void Tap(GameSession session, Rect rect, Vector2 screen, float scale) => session.MenuInput.ActivateTouch(new Vector2(rect.center.x * scale, screen.y - rect.center.y * scale));
        private static void Finish(int code)
        {
            if (SessionState.GetBool(Pending + ".HadArtwork", false))
                PlayerPrefs.SetInt(PlayerArtwork.PreferenceKey, SessionState.GetInt(Pending + ".Artwork", 0));
            else PlayerPrefs.DeleteKey(PlayerArtwork.PreferenceKey);
            MetronomeCheckSettings.EndRuntime(Pending);
            SessionState.SetBool(Pending, false);
            EditorApplication.Exit(code);
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Metronome menu runtime check failed: " + message); }
    }
}
