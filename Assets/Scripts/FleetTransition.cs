using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class FleetTransition
    {
        private readonly GameSession session;

        internal FleetTransition(GameSession session) => this.session = session;

        private PlayerMovement Player => session.Player;
        private EnemyGrid Grid => session.Grid;
        private EnemyRowSpawner Spawner => session.Spawner;
        private EnemyGridMovement Movement => session.Movement;
        private GameplayMusicPlayer Music => session.MusicPlayer;
        private SoundEffects AudioEffects => session.AudioEffects;
        private FleetState Fleet => session.Fleet;
        private GameplayHud Hud => session.Hud;
        private GameplayFraming Framing => session.Framing;
        private float CurrentBeatDuration => session.CurrentBeatDuration;
        private static float GuiScale => GameSession.GuiScale;

        private float refillRemaining;
        private int? heldBackgroundLevel;
        private bool waitingForBackground;
        internal int BackgroundLevel => heldBackgroundLevel ?? session.Progress.BackgroundLevel;
        private readonly HashSet<EnemyColor> encounteredColors = new HashSet<EnemyColor>();
        private EnemyColor? refillTintTarget;
        private Color refillTintFrom;
        private float refillTintElapsed;
        private bool refillTintTransition;

        private AudioClip refillMusicClip;
        private float refillMusicSeconds;
        private float refillSpawnSeconds;
        public FullSetCelebration Celebration { get; } = new FullSetCelebration();
        private bool partialClearCelebration;
        private bool lifeRewardMiniGame;
        public bool LifeRewardActive => lifeRewardMiniGame || Celebration.Active && !partialClearCelebration &&
            Player != null && Player.Survival.LifeIcons.Gain.Active;
        private bool tutorialGraduationPending;
        private int refillPostBarBeats = 1;
        private int spikedBarCount;

        internal void Subscribe()
        {
            Grid.Combat.FleetCleared += BeginRefill;
            Celebration.BarSpiked += OnCelebrationBarSpiked;
        }

        internal void UnsubscribeAndReset()
        {
            lifeRewardMiniGame = false;
            Celebration.Reset();
            Fleet?.Reserve(null);
            Hud.ResetBarAnimations();
            Celebration.BarSpiked -= OnCelebrationBarSpiked;
            if (Grid != null) Grid.Combat.FleetCleared -= BeginRefill;
            if (Player != null) Player.Combat.SetCelebrationColor(null);
        }

        internal void ResetForRun()
        {
            heldBackgroundLevel = null;
            waitingForBackground = false;
            Fleet.ResetCycle();
            Hud.ResetBarLayout();
            encounteredColors.Clear();
            Spawner.ResetSequences();
            Hud.ResetBarAnimations();
            lifeRewardMiniGame = false;
            tutorialGraduationPending = false;
        }

        internal void OnLevelAdvanced(int previousBackground)
        {
            heldBackgroundLevel = previousBackground;
            if (Player != null && Player.Survival.TutorialMode && !session.Progress.IsTutorialLevel)
                tutorialGraduationPending = true;
        }

        internal FleetPlan PrepareOpeningFleet()
        {
            var openingFleet = Spawner.PlanNextFleet();
            Fleet.Reserve(openingFleet);
            Player.Combat.Colors.PrepareNextWave(openingFleet);
            Player.Combat.Colors.CommitNextWaveColor();
            return openingFleet;
        }

        private void OnCelebrationBarSpiked(EnemyColor color, float duration)
        {
            if (partialClearCelebration) return;
            bool finalBar = Celebration.LastColor == color;
            bool miniGame = lifeRewardMiniGame;
            if (miniGame && Grid.HasColorClearBar(color))
                AudioEffects?.PlayCue(SoundEffect.BarPowerUp, ColorClearBarAnimation.TonePitch(++spikedBarCount));
            float bounceDuration = miniGame ? Mathf.Clamp(duration, .35f, .7f) : duration;
            bool bounced = BouncePlayerFromBar(color, bounceDuration);
            if (!miniGame)
            {
                if (finalBar && Player.Survival.ExtraLives == PlayerSurvival.MaxExtraLives)
                    Player.Survival.LifeIcons.Choreography.BeginFlip(Music != null ? Music.SecondsForBeats(1) : FullSetCelebration.StepDuration);
                return;
            }
            if (!bounced && Camera.main != null)
            {
                float powerDownDuration = CurrentBeatDuration;
                if (refillMusicClip != null && Music != null)
                {
                    float beat = Music.BeatPositionAtTime(refillMusicSeconds);
                    refillSpawnSeconds = Music.SecondsAtBeat(beat + 1);
                    powerDownDuration = Mathf.Max(.0001f, refillSpawnSeconds - refillMusicSeconds);
                }
                partialClearCelebration = true;
                refillPostBarBeats = 0;
                refillTintFrom = Player.Combat.AccentFor(PaletteCategory.Original);
                refillTintTransition = refillTintTarget.HasValue;
                Celebration.PowerDownRemaining(color, powerDownDuration);
                AudioEffects?.PlayCueForDuration(SoundEffect.BarPowerDown, powerDownDuration);
                // Keep the presentation active until the missed bars finish powering down.
                return;
            }
            if (!finalBar) return;
            float rewardPhaseDuration = Music != null ? Music.SecondsForBeats(2) : 2 * CurrentBeatDuration;
            Player.Survival.BeginLifeRewardHandoff(rewardPhaseDuration, rewardPhaseDuration);
        }

        private bool BouncePlayerFromBar(EnemyColor color, float duration)
        {
            if (Player == null || !Player.Survival.Alive || Player.Survival.LifeIcons.Gain.Active || Camera.main == null) return false;
            var colors = Hud.DisplayedColorClearBarColors;
            var camera = Camera.main;
            float left = camera.WorldToScreenPoint(new Vector3(-3, 0, 0)).x + 10 * GuiScale;
            float right = camera.WorldToScreenPoint(new Vector3(3, 0, 0)).x - 10 * GuiScale;
            int index = colors.IndexOf(color);
            if (index < 0 || colors.Count == 0) return false;
            var bar = Hud.PresentedColorClearBarSlotRect(new Rect(left / GuiScale, 0, (right - left) / GuiScale, 5), color);
            bar = PlayerCelebrationFlip.BounceSupportRect(bar);
            var body = CharacterVisuals.Ensure(Player.gameObject).HitBounds;
            if (!PlayerCelebrationFlip.TryDirection(camera.WorldToScreenPoint(body.min).x,
                camera.WorldToScreenPoint(body.max).x, bar.xMin * GuiScale, bar.xMax * GuiScale,
                Player.HorizontalDirection, out bool clockwise)) return false;
            var flip = Player.GetComponent<PlayerCelebrationFlip>();
            if (flip == null) flip = Player.gameObject.AddComponent<PlayerCelebrationFlip>();
            flip.Begin(duration, clockwise);
            return true;
        }

        internal void Tick(float seconds)
        {
            if (waitingForBackground)
            {
                if (Framing != null && Framing.isActiveAndEnabled && Framing.Background.LevelTransitionRemaining > 0) return;
                waitingForBackground = false;
                SpawnReservedFleet();
                return;
            }
            float celebrationSeconds = Mathf.Max(0, seconds);
            float musicElapsed = 0;
            bool musicTimed = refillMusicClip != null && Music != null &&
                Music.TryAdvancePlayback(refillMusicClip, ref refillMusicSeconds, out musicElapsed);
            if (musicTimed)
            {
                celebrationSeconds = musicElapsed;
            }
            else if (refillMusicClip != null)
            {
                // A stopped, replaced or rewound song releases the old clock without stalling the wave.
                refillMusicClip = null;
                if (Celebration.Finished) refillRemaining = refillPostBarBeats * CurrentBeatDuration;
            }
            Player.Survival.TickLifeRewardHandoff(celebrationSeconds);
            if (Celebration.Active)
            {
                bool wasFinished = Celebration.Finished;
                Celebration.Tick(celebrationSeconds);
                if (Celebration.NextBarColor.HasValue)
                    Player.Combat.SetCelebrationSource(Celebration.SourceColor);
                else if (refillTintTransition)
                    Player.Combat.SetCelebrationSource(new PaletteBlend(refillTintFrom, GamePalette.GetBaseColor(refillTintTarget.Value),
                        Celebration.EndingColorProgress));
                if (!Celebration.Finished) return;
                if (!wasFinished)
                {
                    lifeRewardMiniGame = false;
                    if (!musicTimed) refillRemaining = Music != null && Music.BeatClockRunning ?
                        Music.SecondsAtBeat(Mathf.Floor(Music.BeatPosition) + refillPostBarBeats) -
                            Music.PlaybackSeconds : refillPostBarBeats * CurrentBeatDuration;
                    if (refillPostBarBeats > 0 && !musicTimed) return;
                }
            }
            if (!Celebration.Active && refillTintTransition)
            {
                refillTintElapsed += celebrationSeconds;
                float blend = Mathf.SmoothStep(0, 1, refillTintElapsed / FullSetCelebration.ColorTransitionSeconds);
                Player.Combat.SetCelebrationSource(new PaletteBlend(refillTintFrom, GamePalette.GetBaseColor(refillTintTarget.Value), blend));
                if (blend < 1) return;
            }
            if (musicTimed)
            {
                if (refillMusicSeconds < refillSpawnSeconds) return;
            }
            else
            {
                refillRemaining -= Mathf.Max(0, seconds);
                if (refillRemaining > 0) return;
            }
            if (Player.Survival.LifeIcons.Gain.Active) return;
            if (tutorialGraduationPending)
            {
                tutorialGraduationPending = false;
                float duration = Music != null ? Music.SecondsForBeats(2) : 2 * CurrentBeatDuration;
                Player.Survival.CompleteTutorial(duration, duration);
                if (Player.Survival.LifeIcons.Gain.Active) return;
            }
            if (Celebration.Active) Player.Combat.FinishWaveReturn();
            else if (Player.Combat.ShotActive || Grid.Combat.HasDeathEffects) return;
            if (heldBackgroundLevel.HasValue)
            {
                heldBackgroundLevel = null;
                if (Framing != null && Framing.isActiveAndEnabled)
                {
                    Framing.Background.Tick(0);
                    waitingForBackground = Framing.Background.LevelTransitionRemaining > 0;
                    if (waitingForBackground) return;
                }
            }
            SpawnReservedFleet();
        }

        internal void SpawnReservedFleet()
        {
            Player.Combat.Colors.CommitNextWaveColor();
            var outgoingBarColors = Fleet.CopyColors();
            Movement.ResetSweep();
            if (!Spawner.SpawnBatch(Fleet.PendingPlan))
            {
                Debug.LogError("Cannot create the next fleet batch.", session);
                session.EndGame();
                return;
            }
            Hud.BeginFleetLayout(outgoingBarColors, Fleet.Colors, CurrentBeatDuration);
            encounteredColors.UnionWith(Fleet.Colors);
            session.EnterPlayingAfterFleetSpawn();
            Hud.ResetBarAnimations();
            session.Suspend(false);
            Grid.RefreshSpecials();
            Celebration.Reset();
            refillMusicClip = null;
            Player.Combat.SetCelebrationColor(null);
            Player.Combat.RefreshColor();
            session.NotifyWaveSpawned();
        }

        private void BeginRefill()
        {
            foreach (var missile in Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
                missile.ClearWithBurst();
            if (session.CurrentLevelDefinition != null) Music?.UpdatePlayback();
            var reservation = Spawner.PlanNextFleet();
            var plan = reservation?.OccupiedColors();
            if (session.State == GameSession.RunState.Playing)
            {
                partialClearCelebration = !Grid.AllColorClearBarsFilled;
                lifeRewardMiniGame = !partialClearCelebration && Player.Survival.ExtraLives < PlayerSurvival.MaxExtraLives;
                bool miniGame = lifeRewardMiniGame;
                bool automaticCelebration = !partialClearCelebration && !miniGame;
                refillPostBarBeats = miniGame ? 1 : 0;
                spikedBarCount = 0;
                var earned = Fleet.CopyClearedColors();
                float barBeatCount = partialClearCelebration ? Mathf.Min(1, earned.Count) :
                    automaticCelebration ? earned.Count * .5f :
                    MinimumColorClearBarSequenceBeats(earned.Count,
                        encounteredColors.Contains(EnemyColor.Orange) || Fleet.Colors.Contains(EnemyColor.Orange));
                float barStepBeats = ColorClearBarStepBeats(barBeatCount, earned.Count);
                float holdDuration = miniGame ? FullSetCelebration.FirstJumpDelayBeats * CurrentBeatDuration : 0;
                var removalBeatDurations = new float[earned.Count];
                var buildupDurations = new float[earned.Count];
                for (int i = 0; i < earned.Count; i++)
                {
                    float beats = barStepBeats;
                    removalBeatDurations[i] = Mathf.Max(.0001f, beats * CurrentBeatDuration);
                    buildupDurations[i] = (i == 0 ? FullSetCelebration.FirstJumpDelayBeats : FullSetCelebration.BuildupBeats) * CurrentBeatDuration;
                }
                refillMusicClip = null;
                if (Music != null && earned.Count > 0 && Music.BeatClockRunning)
                {
                    float now = Music.PlaybackSeconds;
                    float beat = Music.BeatPositionAtTime(now);
                    float arrivalBeat = RefillArrivalBeat(beat, barBeatCount, miniGame);
                    float spawnBeat = automaticCelebration ? beat + barBeatCount :
                        arrivalBeat - (partialClearCelebration ? 1 : FullSetFleetArrivalBeats);
                    refillSpawnSeconds = Music.SecondsAtBeat(spawnBeat);
                    // The mini-game has a three-beat countdown. Automatic celebrations and partial sets start immediately.
                    if (partialClearCelebration)
                        barBeatCount = ColorClearBarSequenceBeats(beat, spawnBeat, 0);
                    barStepBeats = ColorClearBarStepBeats(barBeatCount, earned.Count);
                    float removalStartBeat = (miniGame ? arrivalBeat : spawnBeat) - barBeatCount;
                    refillMusicClip = Music.Source.clip;
                    refillMusicSeconds = now;
                    holdDuration = Mathf.Max(0, Music.SecondsAtBeat(removalStartBeat) - now);
                    removalBeatDurations = new float[earned.Count];
                    for (int i = 0; i < earned.Count; i++)
                    {
                        float stepStart = removalStartBeat + i * barStepBeats;
                        float stepEnd = Mathf.Min(stepStart + barStepBeats, spawnBeat);
                        removalBeatDurations[i] = Music.SecondsAtBeat(stepEnd) -
                            Music.SecondsAtBeat(stepStart);
                        buildupDurations[i] = Music.SecondsAtBeat(stepStart) -
                            Music.SecondsAtBeat(stepStart - (i == 0 ? FullSetCelebration.FirstJumpDelayBeats : FullSetCelebration.BuildupBeats));
                    }
                }
                float refillDuration = holdDuration + FullSetCelebration.DurationForBars(barBeatCount, CurrentBeatDuration);
                if (removalBeatDurations != null)
                {
                    refillDuration = holdDuration;
                    for (int i = 0; i < removalBeatDurations.Length; i++)
                        refillDuration += Mathf.Max(.0001f, removalBeatDurations[i]);
                }
                if (earned.Count > 0)
                {
                    Celebration.Begin(earned, plan, refillDuration, removalBeatDurations, holdDuration, partialClearCelebration,
                        FullSetCelebration.BarOrder.ClearOrder, buildupDurations);
                    refillDuration = Celebration.PlaybackDuration;
                    if (partialClearCelebration) AudioEffects?.PlayCueForDuration(SoundEffect.BarPowerDown, refillDuration);
                    else AudioEffects?.PlayCue(SoundEffect.Jackpot);
                }
                else Celebration.Reset();
                BeginBatch(reservation, refillDuration);
                return;
            }
            BeginBatch(reservation, 0);
        }

        public static float SecondsToNextBeat(float beatPosition, float beatDuration) =>
            (Mathf.Floor(beatPosition) + 1 - beatPosition) * Mathf.Max(.0001f, beatDuration);

        public const float FullSetFleetArrivalBeats = .5f;

        public static float RefillArrivalBeat(float clearBeat, float barBeats, bool allBarsFull) =>
            clearBeat + Mathf.Max(0, barBeats) + (allBarsFull ? FullSetCelebration.FirstJumpDelayBeats : 1);

        public static float RefillArrivalBeat(GameplayMusicPlayer music, float clearBeat, float barBeats,
            bool allBarsFull) => RefillArrivalBeat(clearBeat, barBeats, allBarsFull);

        public static float MinimumColorClearBarSequenceBeats(int earnedBars, bool orangeIntroduced = false) =>
            Mathf.Max(0, earnedBars) * (orangeIntroduced ? 1.5f : FullSetCelebration.JumpIntervalBeats);

        public static float ColorClearBarSequenceBeats(float clearBeat, float spawnBeat, int postBarBeats) =>
            Mathf.Max(0, spawnBeat - clearBeat - Mathf.Max(0, postBarBeats));

        public static float ColorClearBarStepBeats(float sequenceBeats, int earnedBars) =>
            earnedBars > 0 ? Mathf.Max(.0001f, sequenceBeats) / earnedBars : 0;

        internal void BeginBatch(FleetPlan reservation, float duration, bool playerPrepared = false)
        {
            if (!session.TryEnterRefilling()) return;
            refillRemaining = Mathf.Max(0, duration);
            if (Celebration.Active) refillRemaining = 0;
            else if (Music != null && Music.BeatClockRunning && Music.Source.clip != null)
            {
                float now = Music.PlaybackSeconds;
                float downbeat = RefillArrivalBeat(Music, Music.BeatPositionAtTime(now), 0, false);
                refillMusicClip = Music.Source.clip;
                refillMusicSeconds = now;
                refillSpawnSeconds = Music.SecondsAtBeat(downbeat - 1);
            }
            Fleet.Reserve(reservation);
            encounteredColors.UnionWith(Fleet.Colors);
            EnemyColor? preferred = null;
            bool outgoing = Fleet.Colors.Count > 0;
            bool removed = outgoing && reservation != null && Fleet.Colors.Any(color => !reservation.Contains(color));
            if (outgoing && reservation != null)
            {
                // Introductions take priority, including Orange's first actual spawn.
                foreach (var color in reservation.Colors)
                    if (!encounteredColors.Contains(color)) { preferred = color; break; }
                if (!preferred.HasValue && removed)
                    foreach (var color in reservation.Colors)
                        if (!Fleet.Colors.Contains(color)) { preferred = color; break; }
                if (!preferred.HasValue && Celebration.NextBarColor.HasValue &&
                    reservation.Contains(Celebration.LastColor.Value)) preferred = Celebration.LastColor;
            }
            refillTintFrom = Player.Combat.AccentFor(PaletteCategory.Original);
            if (!playerPrepared) Player.Combat.Colors.PrepareNextWave(reservation, preferred);
            refillTintTarget = Player.Combat.Colors.PlannedWaveColor;
            refillTintElapsed = 0;
            refillTintTransition = outgoing && refillTintTarget.HasValue && (removed || preferred.HasValue &&
                !encounteredColors.Contains(preferred.Value));
            if (Celebration.NextBarColor.HasValue)
            {
                Celebration.EndingColor = refillTintTarget;
                Player.Combat.SetCelebrationSource(Celebration.SourceColor);
            }
            else Player.Combat.SetCelebrationSource(refillTintTransition ? new PaletteBlend(refillTintFrom) : (PaletteBlend?)null);
            session.Suspend(true);
        }

    }
}
