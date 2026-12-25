using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CandyCruisers
{
    [RequireComponent(typeof(EnemyGrid), typeof(EnemyRowSpawner), typeof(EnemyGridMovement))]
    public sealed class GameSession : MonoBehaviour
    {
        public enum RunState { Playing, Refilling, GameOver, MainMenu, Dying }
        private GameOverPresentation gameOver;
        public GameOverPresentation GameOver => gameOver ??= new GameOverPresentation(this);
        private static bool startAfterReload;
        private static int rememberedStartLevel = RunProgress.MinLevel;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStartup()
        {
            startAfterReload = false;
            OpeningWarning.ResetStartup();
            rememberedStartLevel = RunProgress.MinLevel;
        }
        private float previousTimeScale = 1;
        private float appliedTempoMultiplier = 1;
        private float greenTempoMultiplier = 1, greenTempoTarget = 1, greenTempoStart = 1;
        private float greenTempoElapsed, greenTempoDuration;
        public float TempoMultiplier => isActiveAndEnabled && !PresentationPreview && !Warning.Active &&
            (State == RunState.Playing || State == RunState.Refilling) ?
            greenTempoMultiplier : 1;
        public float MusicTempoMultiplier => State == RunState.Dying ? GameOver.DeathTempoMultiplier : TempoMultiplier;
        private int inputBlockedThrough = -1;
        internal void BlockGameplayInput() => inputBlockedThrough = Time.frameCount + 1;
        private bool started;
        public bool IsPaused { get; private set; }
        private SettingsMenu settings;
        public SettingsMenu Settings => settings ??= new SettingsMenu(this);
        public double ElapsedRoundSeconds { get; private set; }
        public string RoundClockText => FormatRoundTime(ElapsedRoundSeconds);
        public static string FormatRoundTime(double seconds)
        {
            long wholeSeconds = (long)System.Math.Floor(System.Math.Max(0, seconds));
            return (wholeSeconds / 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture) + ":" +
                (wholeSeconds % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
        }
        public bool PresentationPreview { get; set; }
#if UNITY_EDITOR
        internal bool PlayerOnlyPreview { get; set; }
#endif
        internal PaletteTestScene PaletteTest { get; set; }
        internal bool IsPreview => PresentationPreview || PaletteTest != null;
        private bool PreviewFrozen => PaletteTest != null && (PaletteTest.Controls.Frozen || PaletteTest.AnimationLoop.Active);
        public bool BlocksGameplayInput => PresentationPreview || IsPaused || State == RunState.MainMenu || State == RunState.Dying ||
            State == RunState.GameOver || Warning.Active || Time.frameCount <= inputBlockedThrough;
        [SerializeField] private PlayerMovement player;
        private EnemyGrid grid;
        private EnemyRowSpawner spawner;
        private EnemyGridMovement movement;
        private PlayerMovement subscribedPlayer;
        private SoundEffects soundEffects;
        private GameplayMusicPlayer musicPlayer;
        internal GameplayFraming Framing { get; set; }
        internal PlayfieldFrame Border { get; set; }
        private bool restarting;
        private bool leaderboardRecorded;
        private MenuInput menuInput;
        public MenuInput MenuInput => menuInput ??= new MenuInput(this);
        private PauseMenu pauseMenu;
        public PauseMenu PauseMenu => pauseMenu ??= new PauseMenu(this);
        private OpeningWarning warning;
        public OpeningWarning Warning => warning ??= new OpeningWarning(this);
        private MainMenu menu;
        public MainMenu Menu => menu ??= new MainMenu(this);
        private GameplayHud hud;
        public GameplayHud Hud => hud ??= new GameplayHud(this);
        private FleetTransition transition;
        public FleetTransition Transition => transition ??= new FleetTransition(this);
        public const string HighestReachedLevelKey = "CandyCruisers.HighestReachedLevel";
        public const string LastRunStartLevelKey = "CandyCruisers.LastRunStartLevel";
        [SerializeField, Range(RunProgress.SpecialLoopLevel, RunProgress.MaxMenuStartLevel)] private int startLevel = RunProgress.MinLevel;
        public RunState State { get; private set; }
        public RunProgress Progress { get; } = new RunProgress();
        public bool IsAutomatedPlaytest { get; internal set; }
        public bool PlaytestPanelOpen { get; internal set; }
        public FleetState Fleet => (grid != null ? grid : GetComponent<EnemyGrid>())?.Fleet;
        [SerializeField, HideInInspector] private TextAsset levelMap;
        private LevelCatalog levelCatalog;
        private bool levelMapOverridden;
        private string levelMapError;
        public LevelCatalog LevelCatalog
        {
            get => levelCatalog;
            set { levelCatalog = value; Progress.LevelCatalog = value; levelMapOverridden = true; levelMapError = null; }
        }
        public LevelDefinition CurrentLevelDefinition => levelCatalog != null ? levelCatalog.ForLevel(Progress.Level) : null;
        public event System.Action WaveSpawned;
        public event System.Action<int, int, bool, bool> CombatResolved;
        public int LastLeaderboardRank { get; private set; }
        public const float LargePhoneGuiScale = 2f;
        public const float MediumPhoneGuiScale = 1.6f;
        public const float SmallPhoneGuiScale = 1.35f;
        private Font gameplayFont;
        public Font ComboFont => gameplayFont != null ? gameplayFont :
            gameplayFont = Resources.Load<Font>("Fonts/Bungee-Regular");
        public int StartLevel
        {
            get => startLevel;
            set
            {
                startLevel = value <= RunProgress.SpecialLoopLevel ? RunProgress.SpecialLoopLevel : RunProgress.ClampMenuStartLevel(value);
                rememberedStartLevel = startLevel;
            }
        }
        public static int HighestReachedLevel
        {
            get
            {
                int highest = PlayerPrefs.GetInt(HighestReachedLevelKey, RunProgress.MinLevel);
                foreach (var entry in LocalLeaderboard.Entries())
                    highest = Mathf.Max(highest, entry.Level);
                return RunProgress.ClampMenuStartLevel(highest);
            }
        }
        public int SelectableMaxStartLevel => SelectableMaxStartLevelFor(HighestReachedLevel);
        public static void RecordReachedLevel(int level)
        {
            int reached = RunProgress.ClampMenuStartLevel(level);
            if (reached <= HighestReachedLevel) return;
            PlayerPrefs.SetInt(HighestReachedLevelKey, reached);
            PlayerPrefs.Save();
        }

        public static int SelectableMaxStartLevelFor(int highestReachedLevel) =>
            RunProgress.ClampMenuStartLevel(Mathf.Max(RunProgress.MinLevel, highestReachedLevel));

        private int ClampSelectableStartLevel(int level) =>
            Mathf.Clamp(level, RunProgress.SpecialLoopLevel, SelectableMaxStartLevel);

        internal void SetSelectableStartLevel(int level)
        {
            StartLevel = ClampSelectableStartLevel(level);
        }
        private void OnColorCleared(EnemyColor color)
        {
            Hud.BeginColorClear(color);
            int bars = Fleet.ClearedColorCount;
            soundEffects?.PlayCue(SoundEffect.ColorClear, ColorClearBarAnimation.TonePitch(bars));
        }
        private void OnColorClearStreakReset(List<EnemyColor> colors)
        {
            if (State != RunState.Playing || colors.Count == 0) return;
            float duration = CurrentBeatDuration;
            Hud.BeginBarPowerDown(colors, duration);
            soundEffects?.PlayCueForDuration(SoundEffect.BarPowerDown, duration);
        }
        private void OnMatchCleared(int count, bool fleetCleared, int scoreWeight)
            => AwardClear(count, fleetCleared, scoreWeight, true);
        private void OnMatchColorScored(EnemyColor color)
        {
            if (Progress.RegisterShotColor(color)) Hud.ObserveComboStreak();
        }
        private void OnOrangeBurstCleared(int count, bool fleetCleared, int scoreWeight)
            => AwardClear(count, fleetCleared, scoreWeight, false);
        private void AwardClear(int count, bool fleetCleared, int scoreWeight, bool applyCombo)
        {
            int before = Progress.Level;
            bool allBarsFilled = fleetCleared && grid != null && grid.AllColorClearBarsFilled;
            int previousBackground = Progress.BackgroundLevel;
            Progress.RegisterClear(count, fleetCleared, scoreWeight, applyCombo, ElapsedRoundSeconds, allBarsFilled);
            if (Progress.Level > before)
            {
                Transition.OnLevelAdvanced(previousBackground);
            }
            CombatResolved?.Invoke(before, count, fleetCleared, applyCombo);
            if (Progress.Level > before)
            {
                if (!IsPreview && !IsAutomatedPlaytest)
                {
                    RecordReachedLevel(Progress.Level);
                    if (before >= RunProgress.MinLevel && before <= RunProgress.TutorialCount &&
                        Progress.Level >= RunProgress.FirstRegularLevel)
                        RememberMenuStartLevel(RunProgress.FirstRegularLevel);
                }
                soundEffects?.PlayCue(SoundEffect.LevelUp);
            }
        }

        public void Configure(PlayerMovement controller)
        {
            player = controller;
            SubscribeToPlayer();
        }
        internal PlayerMovement Player => player;
        internal EnemyGrid Grid => grid;
        internal EnemyRowSpawner Spawner => spawner;
        internal EnemyGridMovement Movement => movement;
        internal SoundEffects AudioEffects => soundEffects;
        internal GameplayMusicPlayer MusicPlayer => musicPlayer;
        public float MagicTextGrowthScale => MagicGrowthScale();
        public float MagicGrowthScale(bool offbeat = false) => State == RunState.Playing || State == RunState.Refilling ?
            MagicPowerPresentation.TextGrowthScale(player != null ? player.Combat.ActiveMagicBars : 0,
                musicPlayer != null ? musicPlayer.BeatPosition : Time.time / FullSetCelebration.StepDuration, offbeat) : 1;
        private void Start()
        {
            started = true;
            // Keep synthesis and effect allocation out of combat frames on both targets.
            if (Application.isPlaying)
            {
                soundEffects?.PrepareGameplay();
                var pool = GetComponent<EnemyDeathBurstPool>();
                if (pool == null) pool = gameObject.AddComponent<EnemyDeathBurstPool>();
                pool.Prepare(GridModel.Columns * GridModel.Rows);
            }
            if (Camera.main != null)
            {
                var magic = Camera.main.GetComponent<MagicPowerPresentation>();
                if (magic == null) magic = Camera.main.gameObject.AddComponent<MagicPowerPresentation>();
                magic.Configure(this, player);
            }
            if (PaletteTest != null)
            {
                startLevel = RunProgress.MenuLevelFromNumber(9);
                State = RunState.MainMenu;
                StartRun();
                return;
            }
            if (Application.isPlaying && DeveloperOptions.Available) PlaytestHarness.Attach(this, player);
            if (grid.Fleet.RemainingCount == 0 && State == RunState.Playing)
            {
                bool start = startAfterReload;
                startAfterReload = false;
                if (PresentationPreview) StartLevel = rememberedStartLevel;
                else if (start) SetSelectableStartLevel(rememberedStartLevel);
                else SetSelectableStartLevel(PlayerPrefs.GetInt(LastRunStartLevelKey,
                    RunProgress.DefaultStartLevel(HighestReachedLevel)));
                State = RunState.MainMenu;
                Menu.Initialize();
                Suspend(true);
                musicPlayer?.UpdatePlayback();
                if (start) StartRun();
            }
        }

        public void StartRun()
        {
            if (State != RunState.MainMenu) return;
            if (!Menu.Arriving && !PrepareRun()) return;
            var openingFleet = Menu.Arriving ? Menu.OpeningFleet : spawner.PlanNextFleet();
            bool prepared = Menu.Arriving;
            Menu.FinishArrival();
            BlockGameplayInput();
            GetComponent<PlaytestHarness>()?.BeginRecording();
            State = RunState.Playing;
            if (!IsPreview && !IsAutomatedPlaytest) RememberMenuStartLevel(Progress.StartingLevel);
            musicPlayer?.UpdatePlayback();
            Transition.BeginBatch(openingFleet, musicPlayer != null ? musicPlayer.SecondsForBeats(1) : CurrentBeatDuration, prepared);
        }

        private static void RememberMenuStartLevel(int level)
        {
            PlayerPrefs.SetInt(LastRunStartLevelKey, level);
            PlayerPrefs.Save();
        }

        private bool PrepareRun()
        {
            greenTempoMultiplier = greenTempoTarget = greenTempoStart = 1;
            greenTempoElapsed = 0;
            RefreshGameplayTempo();
            Settings.CloseAll();
            LoadLevelMap();
            if (levelMapError != null) { Debug.LogError(levelMapError, this); return false; }
            Progress.LevelCatalog = levelCatalog;
            if (levelCatalog != null)
            {
                var errors = levelCatalog.ValidationErrors();
                if (errors.Count > 0)
                {
                    Debug.LogError("Cannot start level progression: " + string.Join(" ", errors), this);
                    return false;
                }
            }
            BlockGameplayInput();
            leaderboardRecorded = false;
            GameOver.ResetTitle();
            ElapsedRoundSeconds = 0;
            LastLeaderboardRank = 0;
            Menu.ResetLevelDigits();
            if (!IsPreview && !IsAutomatedPlaytest) SetSelectableStartLevel(StartLevel);
            GetComponent<PlaytestHarness>()?.PrepareRun();
            Progress.Reset(StartLevel);
            Transition.ResetForRun();
            Hud.ResetComboPresentation();
            if (player != null) player.ResetForRun(Progress.IsTutorialLevel);
            return true;
        }

        internal bool PrepareMenuOpeningFleet(out FleetPlan openingFleet)
        {
            openingFleet = null;
            if (!PrepareRun()) return false;
            openingFleet = Transition.PrepareOpeningFleet();
            return true;
        }

        private void TickGreenTempo(float seconds)
        {
            float target = 1 + CombatBalance.SpecialGreenTempoIncrease *
                ((grid != null ? grid : GetComponent<EnemyGrid>())?.ActiveGreenTempoCount ?? 0);
            if (!Mathf.Approximately(target, greenTempoTarget))
            {
                // A fresh activation still raises tempo while earlier losses are easing out.
                if (target > greenTempoTarget)
                    greenTempoMultiplier = Mathf.Min(1 + CombatBalance.SpecialGreenTempoIncrease * GridModel.Columns * GridModel.Rows,
                        greenTempoMultiplier + target - greenTempoTarget);
                greenTempoTarget = target;
                greenTempoStart = greenTempoMultiplier;
                greenTempoElapsed = 0;
                greenTempoDuration = Mathf.Max(.0001f, CurrentBeatDuration);
                if (target >= greenTempoMultiplier) greenTempoMultiplier = target;
            }
            if (greenTempoMultiplier > greenTempoTarget && !IsPaused && !Settings.SongSelection.IsOpen)
            {
                greenTempoElapsed += Mathf.Max(0, seconds);
                greenTempoMultiplier = Mathf.Lerp(greenTempoStart, greenTempoTarget,
                    Mathf.SmoothStep(0, 1, greenTempoElapsed / greenTempoDuration));
            }
        }

        private void RefreshGameplayTempo()
        {
            // Edit-mode previews and checks must not rewrite the project's time settings.
            if (Application.isPlaying) ApplyGameplayTempo(TempoMultiplier);
        }

        private void ApplyGameplayTempo(float multiplier)
        {
            if (Mathf.Approximately(appliedTempoMultiplier, multiplier)) return;
            float change = multiplier / appliedTempoMultiplier;
            if (IsPaused) previousTimeScale *= change;
            else Time.timeScale *= change;
            appliedTempoMultiplier = multiplier;
        }

        public void Pause()
        {
            if (IsPaused || State == RunState.MainMenu || State == RunState.GameOver || State == RunState.Dying) return;
            RefreshGameplayTempo();
            IsPaused = true;
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0;
            if (soundEffects != null) soundEffects.SetPaused(true);
            musicPlayer?.UpdatePlayback();
            player.Input.CancelPointer();
            Suspend(true);
        }
        public void Resume()
        {
            Settings.CloseAll();
            if (!IsPaused) return;
            RefreshGameplayTempo();
            IsPaused = false;
            Time.timeScale = previousTimeScale;
            if (soundEffects != null) soundEffects.SetPaused(false);
            BlockGameplayInput();
            Suspend(State != RunState.Playing);
            musicPlayer?.UpdatePlayback();
        }
        private void OnApplicationFocus(bool focused) { if (!IsPreview && started && !focused && !IsAutomatedPlaytest) Pause(); }
        private void OnApplicationPause(bool paused) { if (!IsPreview && started && paused) Pause(); }

        private void LoadLevelMap()
        {
            if (levelMapOverridden || levelMap == null) return;
            try { levelCatalog = LevelCatalog.Load(levelMap); levelMapError = null; }
            catch (System.FormatException error) { levelCatalog = null; levelMapError = error.Message; }
        }

        private void OnEnable()
        {
            LoadLevelMap();
            Progress.LevelCatalog = levelCatalog;
            soundEffects = GetComponent<SoundEffects>();
            if (soundEffects == null) soundEffects = gameObject.AddComponent<SoundEffects>();
            musicPlayer = GetComponent<GameplayMusicPlayer>();
            if (musicPlayer == null) musicPlayer = gameObject.AddComponent<GameplayMusicPlayer>();
            musicPlayer.Configure(this);
            EffectBeatClock.Bind(musicPlayer);
            grid = GetComponent<EnemyGrid>();
            spawner = GetComponent<EnemyRowSpawner>();
            movement = GetComponent<EnemyGridMovement>();
            Transition.Subscribe();
            grid.Combat.MatchCleared += OnMatchCleared;
            grid.Combat.MatchColorScored += OnMatchColorScored;
            grid.Combat.OrangeBurstCleared += OnOrangeBurstCleared;
            grid.Combat.ColorCleared += OnColorCleared;
            grid.ColorClearStreakReset += OnColorClearStreakReset;
            SubscribeToPlayer();
        }
        private void OnDisable()
        {
            EffectBeatClock.Unbind(musicPlayer);
            Menu.RestorePlayerRendering();
            Transition.UnsubscribeAndReset();
            ApplyGameplayTempo(1);
            if (IsPaused) { Time.timeScale = previousTimeScale; IsPaused = false; }
            if (soundEffects != null) soundEffects.SetPaused(false);
            if (grid != null) grid.Combat.MatchCleared -= OnMatchCleared;
            if (grid != null) grid.Combat.MatchColorScored -= OnMatchColorScored;
            if (grid != null) grid.Combat.OrangeBurstCleared -= OnOrangeBurstCleared;
            if (grid != null) grid.Combat.ColorCleared -= OnColorCleared;
            if (grid != null) grid.ColorClearStreakReset -= OnColorClearStreakReset;
            UnsubscribeFromPlayer();
            musicPlayer?.StopPlayback();
        }

        private void SubscribeToPlayer()
        {
            if (player != null && soundEffects != null)
            {
                var shot = player.GetComponentInChildren<TongueShot>();
                if (shot != null)
                {
                    var audio = shot.GetComponent<TongueSoundEffects>();
                    if (audio == null) audio = shot.gameObject.AddComponent<TongueSoundEffects>();
                    audio.Configure(shot, soundEffects);
                }
            }
            if (player == subscribedPlayer) return;
            UnsubscribeFromPlayer();
            subscribedPlayer = player;
            if (subscribedPlayer == null) return;
            subscribedPlayer.Combat.ShotAccepted += OnShotAccepted;
            subscribedPlayer.Combat.ShotCompleted += OnShotCompleted;
            subscribedPlayer.Combat.ShotRetractionStarted += OnShotRetractionStarted;
            subscribedPlayer.Survival.PlayerHit += OnPlayerHit;
            subscribedPlayer.Survival.FatalHit += BeginPlayerDeath;
        }

        private void UnsubscribeFromPlayer()
        {
            if (subscribedPlayer == null) return;
            subscribedPlayer.Combat.ShotAccepted -= OnShotAccepted;
            subscribedPlayer.Combat.ShotCompleted -= OnShotCompleted;
            subscribedPlayer.Combat.ShotRetractionStarted -= OnShotRetractionStarted;
            subscribedPlayer.Survival.PlayerHit -= OnPlayerHit;
            subscribedPlayer.Survival.FatalHit -= BeginPlayerDeath;
            subscribedPlayer = null;
        }

        private void OnShotAccepted()
        {
            Progress.BeginShot();
        }

        private bool ShotPreservesCombo => player != null && player.Tongue != null &&
            player.Tongue.HitRegularShield && !player.Tongue.RevealedYellow && !player.Tongue.LastCompletionCancelled;

        private void OnShotRetractionStarted(bool hit)
        {
            if (hit || ShotPreservesCombo) return;
            Progress.ResetCombo();
            Hud.ObserveComboStreak();
        }

        private void OnShotCompleted(bool hit)
        {
            Progress.FinishShot(hit || ShotPreservesCombo);
            Hud.ObserveComboStreak();
        }

        private void OnPlayerHit()
        {
            BreakComboOnDeath();
        }

#if UNITY_EDITOR
        private int paletteRevision;

        // Inspector edits should also reach suspended actors, without advancing their simulation.
        private void RefreshPalette()
        {
            paletteRevision = GamePalette.Revision;
            if (player == null || grid == null || State != RunState.Playing && State != RunState.Refilling) return;
            foreach (var enemy in grid.Views.Values)
                if (enemy != null) enemy.GetComponent<EnemyAbilities>()?.RefreshPalette();
            grid.GroupShield?.RefreshPalette();
            EnemyPresentation.RefreshArrowPalette();
            foreach (var missile in FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None)) missile.RefreshPalette();
            foreach (var portal in grid.GetComponentsInChildren<SummonPortal>()) portal.RefreshPalette();
            player.Combat.RefreshPalette();
            Border?.Refresh();
        }
#endif

        private void Update()
        {
#if UNITY_EDITOR
            if (paletteRevision != GamePalette.Revision) RefreshPalette();
            if (PlayerOnlyPreview) return;
#endif
            // Keep time-based tints visible while the simulation and its normal player updates are stopped.
            if (player != null && (IsPaused || State == RunState.Refilling) &&
                (GamePalette.FlickerActive(PaletteCategory.Player) ||
                 player.Combat.ShotActive && GamePalette.FlickerActive(PaletteCategory.PlayerShot)))
                player.Combat.RefreshPalette();
            if (PreviewFrozen) return;
            if (PresentationPreview || PlaytestPanelOpen) { Tick(Time.deltaTime); return; }
            if (MenuInput.TryHandleFrame()) return;
            Tick(Warning.Active || State == RunState.GameOver || State == RunState.Dying ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        public void Tick(float seconds)
        {
            TickGreenTempo(seconds);
            RefreshGameplayTempo();
            if (IsPaused || Settings.SongSelection.IsOpen) return;
            if (Warning.Active) return;
            if (State == RunState.MainMenu)
            {
                Menu.Tick(seconds);
                return;
            }
            if (State == RunState.GameOver)
            {
                GameOver.TickTitle(seconds);
                return;
            }
            Hud.Tick(seconds);
            if (State == RunState.Dying)
            {
                if (GameOver.TickDying(seconds)) EndGame();
                return;
            }
            ElapsedRoundSeconds += Mathf.Max(0, seconds);
            if (State == RunState.Playing) player?.Survival.TickLifeRewardHandoff(seconds);
            if (CheckPlayerContact()) return;
            if (State == RunState.Refilling) Transition.Tick(seconds);
        }

        internal float CurrentBeatDuration => musicPlayer != null ? musicPlayer.BeatDuration : FullSetCelebration.StepDuration;

        internal bool TryEnterRefilling()
        {
            if (State != RunState.Playing) return false;
            State = RunState.Refilling;
            return true;
        }

        internal void EnterPlayingAfterFleetSpawn() => State = RunState.Playing;
        internal void NotifyWaveSpawned() => WaveSpawned?.Invoke();

        public float ContactFraction(float enemyTravelRelativeToPlayer)
        {
            if (PaletteTest != null || grid == null || State != RunState.Playing || IsPaused || player == null || !player.Survival.Alive ||
                player.Survival.Invulnerable || DeveloperOptions.PlayerInvincible) return 1;
            var target = player.HitBounds;
            float fraction = 1;
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = grid.Model.At(column, GridModel.Rows - 1);
                if (cell == null) continue;
                var enemy = grid.View(cell.Id);
                if (enemy == null || !enemy.isActiveAndEnabled) continue;
                var body = enemy.HitBounds;
                if (body.max.y < target.min.y || body.min.y > target.max.y) continue;
                if (body.max.x >= target.min.x && body.min.x <= target.max.x) return 0;
                if (Mathf.Abs(enemyTravelRelativeToPlayer) < .000001f) continue;
                float a = (target.min.x - body.max.x) / enemyTravelRelativeToPlayer;
                float b = (target.max.x - body.min.x) / enemyTravelRelativeToPlayer;
                float enter = Mathf.Min(a, b), leave = Mathf.Max(a, b);
                if (leave >= 0 && enter <= 1) fraction = Mathf.Min(fraction, Mathf.Max(0, enter));
            }
            return fraction;
        }

        public bool CheckPlayerContact()
        {
            // In the palette scene a landed row restarts the fleet instead of hitting the player.
            if (PaletteTest != null) return false;
            if (State == RunState.Playing && !IsPaused && player != null && !DeveloperOptions.PlayerInvincible &&
                (!player.Survival.TutorialMode || !player.Survival.Invulnerable) && PlayerRowIsFull())
            {
                if (player.Survival.TutorialMode) return player.Survival.Hit();
                BeginPlayerDeath();
                return true;
            }
            if (ContactFraction(0) != 0) return false;
            return player != null && player.Survival.Hit();
        }

        private bool PlayerRowIsFull()
        {
            if (grid == null || spawner == null) return false;
            var target = player.Survival.LandingHitBounds;
            for (int row = 0; row < GridModel.Rows; row++)
            {
                int occupied = 0;
                for (int column = 0; column < GridModel.Columns; column++)
                {
                    var cell = grid.Model.At(column, row);
                    var enemy = cell != null ? grid.View(cell.Id) : null;
                    if (enemy == null || !enemy.isActiveAndEnabled) continue;
                    var bounds = enemy.HitBounds;
                    if (bounds.max.y >= target.min.y && bounds.min.y <= target.max.y) occupied++;
                }
                if (occupied >= spawner.CurrentRowWidth) return true;
            }
            return false;
        }

        public void FinishContactMove(float fraction)
        {
            if (fraction < 1) player.Survival.Hit();
            else CheckPlayerContact();
        }

        private void BeginPlayerDeath()
        {
            if (DeveloperOptions.PlayerInvincible) return;
            if (State != RunState.Playing && State != RunState.Refilling) return;
            BreakComboOnDeath();
            GameOver.PrepareDeath(TempoMultiplier);
            State = RunState.Dying;
            RefreshGameplayTempo();
            GameOver.BeginDeath();
            Suspend(true);
        }

        private void OnDestroy()
        {
            PaletteGui.Shutdown();
            MenuBacklight.Shutdown();
            MenuIntroAnimation.Shutdown();
            hud?.Dispose();
            gameOver?.Dispose();
        }

        internal void EndGame()
        {
            if (State == RunState.GameOver) return;
            State = RunState.GameOver;
            GameOver.ResetTitle();
            RecordLeaderboard();
            Suspend(true);
            GameOver.ShowTitle();
        }

        private void RecordLeaderboard()
        {
            if (leaderboardRecorded || IsPreview || IsAutomatedPlaytest || Progress.IsEndlessLevel) return;
            leaderboardRecorded = true;
            LastLeaderboardRank = LocalLeaderboard.Submit(Progress.Score, Progress.Level);
        }

        internal void Suspend(bool suspended)
        {
            movement.enabled = !suspended;
            grid.enabled = !suspended;
            spawner.enabled = !suspended;
            player.Survival.ControlsLocked = IsPaused || State == RunState.MainMenu || State == RunState.GameOver || State == RunState.Dying;
            if (State == RunState.GameOver) player.StopActions();
            foreach (var ability in GetComponentsInChildren<EnemyAbilities>()) ability.Suspended = suspended;
            foreach (var missile in FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
                missile.Suspended = IsPaused || State == RunState.MainMenu || State == RunState.GameOver || State == RunState.Dying;
        }

        public void Restart()
        { Reload(true); }
        public void ReturnToMenu() => Reload(false);
        private void Reload(bool start)
        {
            if (restarting) return;
            restarting = true;
            if (IsPaused) { Time.timeScale = previousTimeScale; IsPaused = false; }
            if (PaletteTest != null && start) { PaletteTest.Restart(); return; }
            startAfterReload = start;
            rememberedStartLevel = StartLevel;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        private void OnGUI()
        {
#if UNITY_EDITOR
            if (PlayerOnlyPreview) return;
#endif
            var playtesting = GetComponent<PlaytestHarness>();
            if (PlaytestPanelOpen) { playtesting?.DrawMenu(); return; }
            var previousMatrix = GUI.matrix;
            float scale = GuiScale;
            if (!Mathf.Approximately(scale, 1))
                GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1));
            var developmentMatrix = GUI.matrix;
            try
            {
                if (PreviewFrozen) { Hud.Draw(GameOver.ScoreOpacity); return; }
                DrawGui();
                GUI.matrix = developmentMatrix;
                Settings.DrawButtons(scale);
                Hud.DrawDeveloperOverlays();
            }
            finally { GUI.matrix = previousMatrix; }
            if (!Settings.SongSelection.IsOpen) playtesting?.DrawMenu();
        }

        internal static Rect SafeAreaRect(Vector2 screen, Rect safeArea, float scale) =>
            new Rect(safeArea.x / scale, (screen.y - safeArea.yMax) / scale, safeArea.width / scale, safeArea.height / scale);


        private void DrawGui()
        {
            if (Warning.Active) { Warning.Draw(); return; }
            if (Settings.DrawModal()) return;
            if (State == RunState.MainMenu) { Menu.Draw(); return; }
            if (State == RunState.GameOver) { GameOver.Draw(); return; }
            Hud.Draw(GameOver.ScoreOpacity);
            PauseMenu.Draw();
        }

        internal static int FitTextToRect(GUIStyle style, Rect rect, string text)
        {
            var content = new GUIContent(text);
            while (style.fontSize > 8 &&
                (style.CalcSize(content).x > rect.width || style.CalcHeight(content, rect.width) > rect.height))
                style.fontSize--;
            return style.fontSize;
        }


        public static float GuiScaleFor(bool mobilePlatform, float screenWidth, float screenHeight)
        {
            if (!mobilePlatform) return 1;
            float shortest = Mathf.Min(screenWidth, screenHeight);
            if (shortest >= 900) return LargePhoneGuiScale;
            if (shortest >= 700) return MediumPhoneGuiScale;
            return SmallPhoneGuiScale;
        }
#if UNITY_EDITOR
        public static bool ForceMobileMenuForTests { get; set; }
        internal static bool MobileMenuActive => Application.isMobilePlatform || ForceMobileMenuForTests;
#else
        internal static bool MobileMenuActive => Application.isMobilePlatform;
#endif
        internal static float GuiScale => GuiScaleFor(MobileMenuActive, Screen.width, Screen.height);
        internal static float GuiWidth => Screen.width / GuiScale;
        internal static float GuiHeight => Screen.height / GuiScale;
        public static Vector2 MenuPointFromScreen(Vector2 point, Vector2 screen, bool mobile) =>
            new Vector2(point.x, screen.y - point.y) / GuiScaleFor(mobile, screen.x, screen.y);


        internal static void DrawThinLine(Vector2 start, Vector2 end, float thickness, Color color, PaletteCategory category)
        {
            var delta = end - start;
            if (delta.sqrMagnitude <= .0001f) return;
            var previousColor = GUI.color;
            var previousMatrix = GUI.matrix;
            GUI.color = color;
            GUI.matrix = previousMatrix * MenuLineTransform(start, end);
            PaletteGui.Fill(new Rect(0, -thickness / 2, delta.magnitude, thickness), category);
            GUI.matrix = previousMatrix;
            GUI.color = previousColor;
        }

        public static Matrix4x4 MenuLineTransform(Vector2 start, Vector2 end) =>
            Matrix4x4.TRS(start, Quaternion.Euler(0, 0, Mathf.Atan2(end.y - start.y, end.x - start.x) * Mathf.Rad2Deg),
                Vector3.one);


        private void BreakComboOnDeath()
        {
            Hud.ShowComboBreakOnDeath();
            Progress.ResetCombo();
        }

    }
}
