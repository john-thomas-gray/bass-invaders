using UnityEngine;

namespace CandyCruisers
{
    public sealed class GameOverPresentation
    {
        private readonly GameSession session;

        internal GameOverPresentation(GameSession session) => this.session = session;

        private PlayerMovement Player => session.Player;
        private GameplayMusicPlayer Music => session.MusicPlayer;
        private RunProgress Progress => session.Progress;
        private Font ComboFont => session.ComboFont;
        private static float GuiWidth => GameSession.GuiWidth;
        private static float GuiHeight => GameSession.GuiHeight;

        public const float BlackoutBeats = 4;
        public float BlackoutSeconds { get; private set; } = BlackoutBeats * FullSetCelebration.StepDuration;
        public const float TitleFadeSeconds = .65f;
        private float gameOverElapsed;
        public float MusicGain => 1 - BlackoutOpacity;
        public float BlackoutOpacity => session.State == GameSession.RunState.GameOver ? 1 : session.State == GameSession.RunState.Dying ?
            Mathf.SmoothStep(0, 1, deathElapsed / BlackoutSeconds) : 0;
        public float TitleOpacity => session.State == GameSession.RunState.GameOver ?
            Mathf.SmoothStep(0, 1, gameOverElapsed / TitleFadeSeconds) : 0;
        public float ScoreOpacity => 1 - BlackoutOpacity;
        public bool TitleReady => session.State == GameSession.RunState.GameOver && gameOverElapsed >= TitleFadeSeconds;
        private PresentationCue deathCue;
        private bool hasDeathCue;
        private float deathElapsed;
        private bool deathAnimationStarted;
        private GameOverBlackout blackout;
        internal float DeathTempoMultiplier { get; private set; } = 1;

        internal void ResetTitle() => gameOverElapsed = 0;

        internal void PrepareDeath(float tempoMultiplier)
        {
            DeathTempoMultiplier = tempoMultiplier;
            BlackoutSeconds = Music != null ? Music.SecondsForBeats(BlackoutBeats) :
                BlackoutBeats * session.CurrentBeatDuration;
            // Death runs on unscaled time; retain the accelerated song's real beat length.
            BlackoutSeconds /= DeathTempoMultiplier;
        }

        internal void BeginDeath()
        {
            deathElapsed = 0;
            deathAnimationStarted = false;
            Music?.UpdatePlayback();
            Player.Survival.PrepareFatalDefeat();
            blackout = GameOverBlackout.Create(session.transform, null);
            blackout.HoldPlayer(CharacterVisuals.Ensure(Player.gameObject).Root, BlackoutSeconds);
        }

        internal void TickTitle(float seconds)
        {
            gameOverElapsed += Mathf.Max(0, seconds);
            Music?.UpdatePlayback();
        }

        internal bool TickDying(float seconds)
        {
            float previousAnimationAge = Mathf.Max(0, deathElapsed - BlackoutSeconds);
            deathElapsed += Mathf.Max(0, seconds);
            Music?.UpdatePlayback();
            if (deathElapsed < BlackoutSeconds)
            {
                blackout?.Present(BlackoutOpacity, deathElapsed);
                return false;
            }
            if (!deathAnimationStarted)
            {
                deathAnimationStarted = true;
                blackout?.Present(1, BlackoutSeconds);
                deathCue = Player.Survival.BeginFatalDefeat(Progress.Level);
                hasDeathCue = deathCue != null;
                // The presentation owns cue time, including the remainder of a frame crossing the fade boundary.
                if (deathCue != null) deathCue.enabled = false;
                blackout.ShowDeath(deathCue);
            }
            float animationAge = Mathf.Max(0, deathElapsed - BlackoutSeconds);
            blackout?.Present(BlackoutOpacity);
            if (deathCue != null) deathCue.Tick(animationAge - previousAnimationAge);
            return hasDeathCue ? deathCue == null || deathCue.Finished : animationAge >= PlayerMeltDeath.Duration;
        }

        internal void ShowTitle()
        {
            if (blackout == null) blackout = GameOverBlackout.Create(session.transform, null);
            blackout.Present(BlackoutOpacity);
            Music?.UpdatePlayback();
        }

        internal void Dispose()
        {
            if (blackout != null)
            {
                if (Application.isPlaying) Object.Destroy(blackout.gameObject);
                else Object.DestroyImmediate(blackout.gameObject);
            }
            if (deathCue == null) return;
            if (Application.isPlaying) Object.Destroy(deathCue.gameObject);
            else Object.DestroyImmediate(deathCue.gameObject);
        }

        public const string Title = "GAME OVER";
        public static Rect TitleRect(float screenWidth, float screenHeight)
        {
            float width = Mathf.Min(560, screenWidth - 32), height = Mathf.Min(screenHeight < 400 ? 64 : 96, screenHeight - 32);
            float top = Mathf.Max(16, screenHeight * .4f - height / 2);
            return new Rect((screenWidth - width) / 2, top, width, height);
        }

        public static Rect SummaryRect(float screenWidth, float screenHeight)
        {
            var title = TitleRect(screenWidth, screenHeight);
            return new Rect(title.x, title.yMax + 8, title.width, 26);
        }

        public static Rect SurvivalRect(float screenWidth, float screenHeight)
        {
            var summary = SummaryRect(screenWidth, screenHeight);
            return new Rect(summary.x, summary.yMax + 4, summary.width, 26);
        }

        public static Rect ClearsRect(float screenWidth, float screenHeight, bool fleets)
        {
            var survival = SurvivalRect(screenWidth, screenHeight);
            if (screenHeight < 280)
            {
                float width = (survival.width - 12) / 2;
                return new Rect(survival.x + (fleets ? width + 12 : 0), survival.yMax + 4, width, 26);
            }
            return new Rect(survival.x, survival.yMax + 4 + (fleets ? 30 : 0), survival.width, 26);
        }

        public string EnemiesText => "ENEMIES CLEARED " + Progress.EnemiesCleared.ToString("N0");
        public string FleetsText => "FLEETS CLEARED " + Progress.TotalFleetsCleared.ToString("N0");

        public static string SummaryText(int level, long score) =>
            "LEVEL " + RunProgress.LevelLabel(level) + "    SCORE " + score.ToString("N0");
        public string SurvivalText => "SURVIVED " + session.RoundClockText;
        public static int FitTitle(GUIStyle style, Rect rect) => GameSession.FitTextToRect(style, rect, Title);

        internal void Draw()
        {
            float opacity = TitleOpacity;
            var previousColor = GUI.color;
            GUI.color = GamePalette.Tint(new Color(1, 1, 1, opacity), PaletteCategory.Text);
            var title = CreateTitleStyle();
            var rect = TitleRect(GuiWidth, GuiHeight);
            FitTitle(title, rect);
            PaletteGui.Label(rect, Title, title);
            var summary = new GUIStyle(GUI.skin.label)
            {
                fontSize = GuiHeight < 400 ? 12 : GuiHeight < 600 ? 15 : 18,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                padding = new RectOffset()
            };
            summary.normal.textColor = Color.white;
            PaletteGui.Label(SummaryRect(GuiWidth, GuiHeight),
                SummaryText(Progress.Level, Progress.Score), summary);
            PaletteGui.Label(SurvivalRect(GuiWidth, GuiHeight), SurvivalText, summary);
            var enemiesRect = ClearsRect(GuiWidth, GuiHeight, false);
            var fleetsRect = ClearsRect(GuiWidth, GuiHeight, true);
            foreach (string text in new[] { EnemiesText, FleetsText })
                while (summary.fontSize > 8 && summary.CalcSize(new GUIContent(text)).x > enemiesRect.width) summary.fontSize--;
            PaletteGui.Label(enemiesRect, EnemiesText, summary);
            PaletteGui.Label(fleetsRect, FleetsText, summary);
            GUI.color = previousColor;
        }
        private GUIStyle CreateTitleStyle()
        {
            var title = new GUIStyle(GUI.skin.label)
            {
                font = ComboFont,
                fontSize = 48,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Clip,
                padding = new RectOffset()
            };
            title.normal.textColor = Color.white;
            return title;
        }

    }
}
