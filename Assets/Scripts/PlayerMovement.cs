using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerMovement : MonoBehaviour
    {
        public const int MaxExtraLives = 4;
        public const int StartingExtraLives = 2;
        public const int StartingLives = StartingExtraLives + 1;
        public const int MaxLives = MaxExtraLives + 1;
        public const float HalfWidth = 3f;
        public const float TouchFireScreenWidthFraction = .08f;
        [SerializeField, Min(0.1f)] private float speed = 5f;
        [SerializeField, Min(0.1f)] private float touchSpeed = 12f;
        [SerializeField, Range(.01f, .25f), Tooltip("Horizontal shooting range as a fraction of the current screen width.")]
        private float touchFireScreenWidthFraction = TouchFireScreenWidthFraction;
        [SerializeField] private EnemyGrid grid;
        [SerializeField] private TongueShot tongue;
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Sprite edgeWarpArrow;
        private const int EdgeWarpReminderFleets = 25;
        private const float EdgeWarpHelperRange = .9f;
        private const float EdgeWarpHelperLoopSeconds = .8f;
        private const float EdgeWarpHelperFadeSeconds = .25f;
        private SpriteRenderer edgeWarpHelper;
        private long edgeWarpReminderAt;
        private float edgeWarpHelperElapsed;
        private int edgeWarpHelperSide;
        private const float HitboxScale = 0.72f;
        private float horizontalDirection;
        private int horizontalMovementFrame = -10;
        public float HorizontalDirection => Alive && !Stunned && !ControlsLocked &&
            Time.frameCount - horizontalMovementFrame <= 1 ? horizontalDirection : 0;
        private Camera view;
        private int finger = -1;
        private Vector2 pointerStart;
        private float pointerTime;
        private float pointerTravel;
        private float targetX;
        private bool movingToTarget, fireOnArrival;
        private bool pointerActive, touchPointer, nearTouchStart, pointerDragging, pointerMovedCharacter;
        public int Lives { get; private set; } = StartingLives;
        public bool TutorialMode { get; private set; }
        public float MovementSpeedFor(bool touch) => touch ? Mathf.Min(touchSpeed, speed) : speed;
        public int ExtraLives => Mathf.Max(0, Lives - 1);
        public PlayerLifeIcons LifeIcons { get; } = new PlayerLifeIcons();
        public EnemyColor? ReadyColor { get; private set; }
        public int MagicCharges { get; private set; }
        public bool MagicPowerActive => MagicCharges > 0 && pendingMagicAbsorptions == 0 ||
            tongue != null && tongue.Active && tongue.IsMagic;
        public int ActiveMagicBars => MagicPowerActive && Fleet != null ? Fleet.ClearedColorCount : 0;
        public FleetState Fleet => grid != null ? grid.Fleet : null;
        public bool HasColorClearBar(EnemyColor color) => grid != null && grid.HasColorClearBar(color);
        public Color? CelebrationColor { get; private set; }
        public GameplayMusicPlayer Music => grid != null ? grid.GetComponent<GameplayMusicPlayer>() : null;
        public TongueShot Tongue => tongue;
        public Transform MagicAbsorptionTarget => body != null ? body.transform : transform;
        public void SetCelebrationColor(Color? color)
        {
            CelebrationColor = color;
            if (tongue != null) tongue.SetCelebrationColor(color);
            RefreshPresentation(Time.time);
        }
        private EnemyColor? nextWaveColor;
        private EnemyColor? returnColor;
        private bool returnColorPrepared;
        private Color returnAccentFrom;
        private bool reservedCelebrationColor;
        public bool ShotActive => tongue != null && tongue.Active;
        public bool HasFleet => grid != null && grid.Fleet.Count > 0;
        public void FinishWaveReturn() { if (tongue != null && tongue.Active) tongue.Cancel(true); }
        public bool Stunned { get; private set; }
        public void PrepareNextWave(EnemyColor[] plan, EnemyColor? reservedColor = null)
        {
            if (plan == null || plan.Length == 0) return;
            int rowWidth = grid != null ? grid.GetComponent<EnemyRowSpawner>()?.RowWidthForPlan(plan) ?? plan.Length : plan.Length;
            if (rowWidth == 0) rowWidth = plan.Length;
            PrepareNextWave(new FleetPlan(plan, rowWidth), reservedColor);
        }

        public void PrepareNextWave(FleetPlan plan, EnemyColor? reservedColor = null)
        {
            if (plan == null) return;
            var weights = plan.PlayerColorWeights();
            if (weights.Count > 1 && ReadyColor.HasValue) weights.Remove(ReadyColor.Value);
            nextWaveColor = reservedColor.HasValue && plan.Contains(reservedColor.Value) ? reservedColor : ChooseColor(weights);
            reservedCelebrationColor = reservedColor.HasValue && nextWaveColor == reservedColor;
            RefreshColor(reservedColor.HasValue);
        }

        public EnemyColor? PlannedWaveColor => nextWaveColor;

        public void CommitNextWaveColor()
        {
            if (!nextWaveColor.HasValue) return;
            FinishWaveReturn();
            ReadyColor = nextWaveColor;
            RefreshPresentation(Time.time);
        }

        private static EnemyColor? ChooseColor(Dictionary<EnemyColor, int> weights, EnemyColor? excluded = null)
        {
            int total = 0;
            foreach (var choice in weights)
                if (choice.Key != excluded) total += choice.Value;
            if (total == 0) return null;
            int ticket = Random.Range(0, total);
            foreach (var choice in weights)
            {
                if (choice.Key == excluded) continue;
                if (ticket < choice.Value) return choice.Key;
                ticket -= choice.Value;
            }
            return null;
        }
        public Color DisplayColor => body != null ? body.color : Color.gray;
        public EnemyColor? ReturnColorPreview => returnColorPrepared || tongue != null && tongue.ReturnPreviewFading ?
            returnColor ?? ReadyColor ?? (tongue != null && tongue.Active ? tongue.ShotColor : (EnemyColor?)null) : null;
        public Color AccentColor => CelebrationColor ?? (
            ReturnColorPreview.HasValue ? Color.Lerp(returnAccentFrom, EnemyPalette.Get(ReturnColorPreview.Value),
                tongue.ReturnPreviewProgress) : DisplayColor);
        public void RefreshPresentation(float time)
        {
            if (body == null) return;
            if (CelebrationColor.HasValue) { body.color = CelebrationColor.Value; return; }
            var shock = GetComponent<PlayerShockVisual>();
            if (shock != null && shock.BodyTint.HasValue) { body.color = shock.BodyTint.Value; return; }
            if (Stunned) { if (tongue == null || !tongue.ShockActive) body.color = Color.gray; return; }
            bool magic = MagicPowerActive;
            var music = Music;
            float flashPhase = music != null && music.InGameplayRun ? Mathf.Max(0, music.BeatPosition) * 4 : time * 10;
            var magicColor = EnemyPalette.Get(EnemyPalette.CycleColor(Mathf.FloorToInt(flashPhase)));
            if (tongue != null && tongue.Retracting && returnColorPrepared)
            {
                body.color = tongue.PlayerReturnColor(magicColor);
                return;
            }
            body.color = magic ? magicColor :
                tongue != null && tongue.Active ? EnemyPalette.Get(tongue.ShotColor) :
                ReadyColor.HasValue ? EnemyPalette.Get(ReadyColor.Value) : Color.gray;
        }
        private EnemyGrid subscribedGrid;
        private TongueShot subscribedTongue;
        private bool shotClearedColor;
        private bool shotHitEnemy;
        private int pendingMagicAbsorptions;
        public event System.Action ShotAccepted;
        public event System.Action<bool> ShotCompleted;
        public event System.Action<bool> ShotRetractionStarted;
        public event System.Action PlayerHit;
        public event System.Action FatalHit;
        public event System.Action<bool> MagicChargeAwarded;
        public event System.Action<float> HorizontalAction;
        public event System.Action<float> HorizontalTravelled;
        public bool AutonomousControl { get; internal set; }
        private void OnEnable() => SubscribeToGrid();
        private void OnDisable() { UnsubscribeFromGrid(); ClearRecoveryCue(); HideEdgeWarpHelper(); }
        private void OnDestroy() { UnsubscribeFromGrid(); ClearRecoveryCue(); LifeIcons.Dispose(); }
        private void SubscribeToGrid()
        {
            if (grid == subscribedGrid && tongue == subscribedTongue) return;
            UnsubscribeFromGrid();
            subscribedTongue = tongue;
            if (subscribedTongue != null) subscribedTongue.Finished += OnShotFinished;
            if (subscribedTongue != null) subscribedTongue.ExtensionStarted += OnExtensionStarted;
            if (subscribedTongue != null) subscribedTongue.RetractionStarted += OnRetractionStarted;
            if (subscribedTongue != null) subscribedTongue.Deflected += OnDeflected;
            if (subscribedTongue != null) subscribedTongue.ShieldShockArrived += OnShieldShockArrived;
            subscribedGrid = grid;
            if (subscribedGrid == null) return;
            subscribedGrid.ColorCleared += AwardMagic;
            subscribedGrid.MatchCleared += OnMatchCleared;
            subscribedGrid.FleetCleared += ResetMagic;
        }
        private void UnsubscribeFromGrid()
        {
            if (subscribedTongue != null) subscribedTongue.Finished -= OnShotFinished;
            if (subscribedTongue != null) subscribedTongue.ExtensionStarted -= OnExtensionStarted;
            if (subscribedTongue != null) subscribedTongue.RetractionStarted -= OnRetractionStarted;
            if (subscribedTongue != null) subscribedTongue.Deflected -= OnDeflected;
            if (subscribedTongue != null) subscribedTongue.ShieldShockArrived -= OnShieldShockArrived;
            subscribedTongue = null;
            if (subscribedGrid == null) return;
            subscribedGrid.ColorCleared -= AwardMagic;
            subscribedGrid.MatchCleared -= OnMatchCleared;
            subscribedGrid.FleetCleared -= ResetMagic;
            subscribedGrid = null;
        }
        private void AwardMagic(EnemyColor color)
        {
            int previous = MagicCharges;
            MagicCharges = Mathf.Min(2, MagicCharges + 1);
            MagicChargeAwarded?.Invoke(MagicCharges > previous);
            if (!ShotActive) return;
            shotClearedColor = true;
            if (Application.isPlaying && MagicCharges > previous) pendingMagicAbsorptions++;
        }
        public void CompleteMagicAbsorption()
        {
            if (pendingMagicAbsorptions > 0) pendingMagicAbsorptions--;
            RefreshPresentation(Time.time);
        }
        private void OnMatchCleared(int count, bool fleetCleared, int scoreWeight)
        {
            if (ShotActive) shotHitEnemy = true;
        }
        private void OnShotFinished()
        {
            GetComponent<PlayerShockVisual>()?.BeginRecovery();
            Stunned = false;
            pendingMagicAbsorptions = 0;
            ReadyColor = SelectColor(returnColorPrepared ? returnColor : ReadyColor, !returnColorPrepared, tongue.ShotColor) ?? ReadyColor;
            returnColorPrepared = false;
            RefreshPresentation(Time.time);
            if (!shotClearedColor && grid != null) grid.ResetColorClearStreak();
            ShotCompleted?.Invoke(shotHitEnemy);
            shotClearedColor = false;
            shotHitEnemy = false;
        }
        private void OnExtensionStarted() => PrepareReturnColor(true);

        private void OnRetractionStarted()
        {
            PrepareReturnColor(false);
            ShotRetractionStarted?.Invoke(shotHitEnemy);
        }

        private void PrepareReturnColor(bool reroll)
        {
            var previousAccent = AccentColor;
            var selected = SelectColor(returnColorPrepared ? returnColor : ReadyColor, reroll, tongue.ShotColor);
            returnColor = selected;
            returnColorPrepared = true;
            // A magic shot spends the held charges when fired; only a new clear renews them.
            bool nextMagic = MagicCharges > 0 && (!tongue.IsMagic || shotClearedColor);
            if (tongue.SetReturnColor(returnColor ?? ReadyColor ?? tongue.ShotColor, nextMagic))
                returnAccentFrom = previousAccent;
        }
        private void OnDeflected()
        {
            Stunned = true;
            CancelPointer();
            RefreshPresentation(Time.time);
        }
        private void OnShieldShockArrived()
        {
            var shock = GetComponent<PlayerShockVisual>();
            if (shock == null) shock = gameObject.AddComponent<PlayerShockVisual>();
            shock.Begin();
            RefreshPresentation(Time.time);
        }
        private void ResetMagic() { MagicCharges = 0; pendingMagicAbsorptions = 0; }
        private float recoveryRemaining;
        private float recoveryElapsed;
        private bool awaitingRespawn;
        private bool selectingHitColor;
        private bool replacementJump;
        private Vector3 replacementApex;
        private Vector3 entranceLandingPosition;
        private Quaternion entranceLandingRotation;
        private Bounds entranceLandingBounds;
        private float replacementLandingY, replacementLandingX, replacementLastX;
        public bool ReplacementFalling => replacementJump && !awaitingRespawn;
        public Bounds LandingHitBounds
        {
            get
            {
                var bounds = HitBounds;
                if (replacementJump) bounds.center += Vector3.up * (replacementLandingY - transform.position.y);
                return bounds;
            }
        }
        private PresentationCue recoveryCue;
        private void ClearRecoveryCue()
        {
            if (recoveryCue == null) return;
            recoveryCue.gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(recoveryCue.gameObject);
            else DestroyImmediate(recoveryCue.gameObject);
            recoveryCue = null;
        }
        private bool controlsLocked;
        public bool ControlsLocked
        {
            get => controlsLocked || LifeIcons.Gain.Active;
            set => controlsLocked = value;
        }
        public void CancelPointer() { finger = -1; movingToTarget = false; fireOnArrival = false; pointerActive = false; }
        public void CancelShot() => tongue.Cancel();
        public void StopActions()
        {
            tongue.Cancel();
            CancelPointer();
        }
        public bool FatallyDefeated { get; private set; }
        private bool fatalAnimationStarted;
        public bool Alive => !FatallyDefeated && !awaitingRespawn;
        public bool RespawnProtectionActive => !replacementJump && recoveryRemaining > 0;
        public bool Invulnerable => LifeIcons.Gain.Active || ReplacementFalling || RespawnProtectionActive;
        public Bounds HitBounds
        {
            get
            {
                var bounds = CharacterVisuals.Ensure(gameObject).HitBounds;
                bounds.size = new Vector3(bounds.size.x * HitboxScale, bounds.size.y * HitboxScale, bounds.size.z);
                return bounds;
            }
        }

        public void PrepareFatalDefeat()
        {
            GetComponent<PlayerShockVisual>()?.ResetEffect();
            CharacterVisuals.Ensure(gameObject).ResetJumpPose();
            if (FatallyDefeated) return;
            grid?.ResetColorClearStreak();
            Lives = 0;
            LifeIcons.Reset();
            FatallyDefeated = true;
            ControlsLocked = true;
            ClearRecoveryCue();
            StopActions();
            ShowPlayer(true);
        }

        public PresentationCue BeginFatalDefeat(int level = RunProgress.MinLevel)
        {
            if (fatalAnimationStarted) return null;
            PrepareFatalDefeat();
            fatalAnimationStarted = true;
            var cue = CharacterVisuals.Ensure(gameObject).PlayerFatalDefeat(ReadyColor ?? EnemyColor.Blue, level);
            ShowPlayer(false);
            return cue;
        }

        public void ResetForRun(bool tutorial = false)
        {
            if (LifeIcons.Gain.Active) RestoreEntranceLanding();
            GetComponent<PlayerShockVisual>()?.ResetEffect();
            CharacterVisuals.Ensure(gameObject).ResetJumpPose();
            edgeWarpReminderAt = 0;
            HideEdgeWarpHelper();
            horizontalDirection = 0;
            horizontalMovementFrame = -10;
            if (replacementJump) transform.position = new Vector3(transform.position.x, replacementLandingY, transform.position.z);
            replacementJump = false;
            CelebrationColor = null;
            TutorialMode = tutorial;
            Lives = StartingLives;
            LifeIcons.Reset();
            FatallyDefeated = false;
            fatalAnimationStarted = false;
            recoveryRemaining = 0;
            recoveryElapsed = 0;
            awaitingRespawn = false;
            Stunned = false;
            CancelPointer();
            ReadyColor = null;
            nextWaveColor = null;
            reservedCelebrationColor = false;
            ClearRecoveryCue();
            ResetMagic();
            if (tongue != null) tongue.Cancel();
            returnColorPrepared = false;
            returnColor = null;
            ShowPlayer(true);
            RefreshColor(true);
        }

        public bool GrantLife()
        {
            if (Lives >= MaxLives || FatallyDefeated) return false;
            Lives++;
            grid?.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.OneUp);
            return true;
        }

        public bool BeginLifeRewardHandoff(float flightDuration, float entranceDuration)
        {
            if (!GrantLife()) return false;
            BeginRewardHandoff(ExtraLives - 1, 1, flightDuration, entranceDuration);
            return true;
        }

        public void CompleteTutorial(float flightDuration, float entranceDuration)
        {
            if (!TutorialMode) return;
            TutorialMode = false;
            int firstSlot = ExtraLives;
            int missing = StartingExtraLives - firstSlot;
            if (missing <= 0) return;
            Lives += missing;
            grid?.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.OneUp);
            BeginRewardHandoff(firstSlot, missing, flightDuration, entranceDuration);
        }

        private void BeginRewardHandoff(int slot, int count, float flightDuration, float entranceDuration)
        {
            var visuals = CharacterVisuals.Ensure(gameObject);
            LifeIcons.BeginRewardHandoff(slot, visuals.HitBounds, AccentColor, flightDuration, entranceDuration, count);
            ClearRecoveryCue();
            PrepareReplacementEntrance(visuals);
        }

        private void PrepareReplacementEntrance(CharacterVisuals visuals)
        {
            FinishWaveReturn();
            CancelPointer();
            GetComponent<PlayerCelebrationFlip>()?.Cancel();
            visuals.ResetJumpPose();
            // The replacement enters at the center, independently of the departing player.
            transform.position = new Vector3(0, replacementJump ? replacementLandingY : transform.position.y, transform.position.z);
            entranceLandingPosition = transform.position;
            entranceLandingRotation = transform.rotation;
            entranceLandingBounds = visuals.HitBounds;
            replacementJump = awaitingRespawn = false;
            Stunned = false;
            GetComponent<PlayerShockVisual>()?.ResetEffect();
            recoveryRemaining = recoveryElapsed = 0;
            ShowPlayer(false);
        }

        public void TickLifeRewardHandoff(float seconds)
        {
            if (!LifeIcons.Gain.Active || grid != null && grid.GetComponent<GameSession>()?.IsPaused == true) return;
            if (recoveryCue != null) recoveryCue.Tick(seconds);
            LifeIcons.Tick(seconds, Music);
            LifeIcons.Gain.Tick(seconds);
            if (LifeIcons.Gain.Entering)
            {
                PresentReplacementEntrance();
                ShowPlayer(true);
            }
            else if (!LifeIcons.Gain.Active)
            {
                RestoreEntranceLanding();
                if (TutorialMode && LifeIcons.Gain.Count == 0) recoveryRemaining = 1.5f;
                ShowPlayer(true);
            }
        }

        private void RestoreEntranceLanding()
        {
            transform.SetPositionAndRotation(entranceLandingPosition, entranceLandingRotation);
            CharacterVisuals.Ensure(gameObject).ResetJumpPose();
        }

        private void PresentReplacementEntrance()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var lower = camera.WorldToScreenPoint(entranceLandingBounds.min);
            var upper = camera.WorldToScreenPoint(entranceLandingBounds.max);
            var landing = Rect.MinMaxRect(lower.x, Screen.height - upper.y, upper.x, Screen.height - lower.y);
            var session = grid != null ? grid.GetComponent<GameSession>() : null;
            float rightEdge = session != null && session.Border != null
                ? session.Border.InteriorGuiRect(camera, 1, Screen.height).xMax
                : camera.WorldToScreenPoint(new Vector3(HalfWidth, 0, 0)).x;
            var pose = LifeIcons.Gain.ReplacementPose(landing, rightEdge);
            float depth = camera.WorldToScreenPoint(entranceLandingBounds.center).z;
            var center = camera.ScreenToWorldPoint(new Vector3(pose.Body.center.x, Screen.height - pose.Body.center.y, depth));
            var rotation = Quaternion.Euler(0, 0, -pose.Rotation);
            var offset = rotation * (entranceLandingBounds.center - entranceLandingPosition);
            transform.SetPositionAndRotation(center - offset, rotation * entranceLandingRotation);
            CharacterVisuals.Ensure(gameObject).SetJumpStretch(pose.Body.height / Mathf.Max(.001f, landing.height));
        }

        public bool Hit(bool ignoreInvulnerability = false)
        {
            if (DeveloperOptions.PlayerInvincible) return false;
            if (ControlsLocked || FatallyDefeated || !Alive || (!ignoreInvulnerability && Invulnerable)) return false;
            GetComponent<PlayerShockVisual>()?.ResetEffect();
            CharacterVisuals.Ensure(gameObject).ResetJumpPose();
            grid?.ResetColorClearStreak();
            ClearRecoveryCue();
            bool unlimitedReplacement = TutorialMode && ExtraLives == 0;
            if (!unlimitedReplacement) Lives = Mathf.Max(0, Lives - 1);
            ResetMagic();
            selectingHitColor = true;
            try
            {
                bool hadActiveShot = tongue.Active;
                tongue.Cancel();
                // Cancelling commits the prepared return color; idle hits select once here.
                if (!hadActiveShot) RefreshColor(true);
            }
            finally { selectingHitColor = false; }
            PlayerHit?.Invoke();
            CancelPointer();
            if (unlimitedReplacement)
            {
                var visuals = CharacterVisuals.Ensure(gameObject);
                recoveryCue = visuals.PlayerDefeat(ReadyColor ?? EnemyColor.Blue);
                if (recoveryCue != null) recoveryCue.enabled = false;
                float entrance = Music != null ? Music.SecondsForBeats(2) : 2 * FullSetCelebration.StepDuration;
                LifeIcons.Gain.BeginReplacement(entrance, PlayerDeathBurst.ShatterSeconds);
                PrepareReplacementEntrance(visuals);
                return true;
            }
            if (Lives == 0)
            {
                FatalHit?.Invoke();
                if (!FatallyDefeated) BeginFatalDefeat();
                return true;
            }
            if (!replacementJump) replacementLandingY = transform.position.y;
            replacementLandingX = transform.position.x;
            replacementJump = true;
            recoveryRemaining = 0;
            recoveryElapsed = 0;
            awaitingRespawn = true;
            LifeIcons.BeginLoss(ExtraLives);
            replacementApex = LifeIcons.ApexWorldPosition(this);
            replacementLastX = replacementApex.x;
            recoveryCue = CharacterVisuals.Ensure(gameObject).PlayerDefeat(ReadyColor ?? EnemyColor.Blue);
            if (recoveryCue != null) recoveryCue.enabled = false;
            ShowPlayer(false);
            return true;
        }

        public void TickSurvival(float seconds)
        {
            if (FatallyDefeated || grid != null && grid.GetComponent<GameSession>()?.IsPaused == true) return;
            seconds = Mathf.Max(0, seconds);
            LifeIcons.Tick(seconds, Music);
            if (LifeIcons.Gain.Active) return;
            if (recoveryRemaining <= 0 && !replacementJump && !LifeIcons.Animating && (recoveryCue == null || recoveryCue.Finished)) return;
            if (recoveryCue != null) recoveryCue.Tick(seconds);
            if (replacementJump)
            {
                bool waitingForLanding = recoveryElapsed >= PlayerLifeIcons.Duration;
                recoveryElapsed += seconds;
                if (awaitingRespawn && recoveryElapsed >= PlayerLifeIcons.ApexSeconds)
                {
                    awaitingRespawn = false;
                    LifeIcons.HandOffLoss();
                    transform.position = replacementApex;
                }
                if (!awaitingRespawn)
                {
                    bool landed = recoveryElapsed >= PlayerLifeIcons.Duration;
                    float fall = landed ? 1 : Mathf.Clamp01((recoveryElapsed - PlayerLifeIcons.ApexSeconds) /
                        (PlayerLifeIcons.Duration - PlayerLifeIcons.ApexSeconds));
                    float travel = fall * fall;
                    float plannedX = Mathf.Lerp(replacementApex.x, replacementLandingX, fall);
                    float x = Wrap(transform.position.x + plannedX - replacementLastX);
                    replacementLastX = plannedX;
                    transform.position = new Vector3(x, Mathf.Lerp(replacementApex.y, replacementLandingY, travel), transform.position.z);
                    if (landed)
                    {
                        if (TryPlaceRespawn())
                        {
                            replacementJump = false;
                            CharacterVisuals.Ensure(gameObject).BeginLanding(waitingForLanding ? 0 :
                                Mathf.Max(0, recoveryElapsed - PlayerLifeIcons.Duration));
                            recoveryRemaining = waitingForLanding ? 1.5f :
                                Mathf.Max(0, 1.5f - Mathf.Max(0, recoveryElapsed - PlayerLifeIcons.Duration));
                        }
                        else
                        {
                            // Airborne protection is untimed; landing starts the flashing recovery interval.
                            transform.position += Vector3.up * .8f;
                            recoveryElapsed = PlayerLifeIcons.Duration;
                        }
                    }
                }
            }
            else recoveryRemaining = Mathf.Max(0, recoveryRemaining - seconds);
            CharacterVisuals.Ensure(gameObject).SetJumpStretch(ReplacementFalling
                ? PlayerLifeIcons.LossVerticalScale(recoveryElapsed / PlayerLifeIcons.Duration) : 1);
            ShowPlayer(Alive && (!RespawnProtectionActive || Mathf.FloorToInt(recoveryRemaining * 8) % 2 == 0));
        }

        private bool TryPlaceRespawn()
        {
            if (grid == null) return true;
            var playerBounds = HitBounds;
            float leftOffset = playerBounds.min.x - transform.position.x;
            float rightOffset = playerBounds.max.x - transform.position.x;
            var spaces = new List<Vector2> { new Vector2(-HalfWidth - leftOffset, HalfWidth - rightOffset) };
            bool occupiedRow = false;
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = grid.Model.At(column, row);
                var enemy = cell != null ? grid.View(cell.Id) : null;
                if (enemy == null || !enemy.isActiveAndEnabled) continue;
                var bounds = enemy.HitBounds;
                if (bounds.max.y < playerBounds.min.y || bounds.min.y > playerBounds.max.y) continue;
                occupiedRow = true;
                // Exclude player-origin positions that leave less than one enemy width of clear space.
                float left = bounds.min.x - bounds.size.x - rightOffset - .001f;
                float right = bounds.max.x + bounds.size.x - leftOffset + .001f;
                for (int i = spaces.Count - 1; i >= 0; i--)
                {
                    var space = spaces[i];
                    if (right <= space.x || left >= space.y) continue;
                    spaces.RemoveAt(i);
                    if (left > space.x) spaces.Add(new Vector2(space.x, left));
                    if (right < space.y) spaces.Add(new Vector2(right, space.y));
                }
            }
            if (!occupiedRow) return true;
            if (spaces.Count == 0) return false;
            float best = transform.position.x, distance = float.PositiveInfinity;
            foreach (var space in spaces)
            {
                float candidate = Mathf.Clamp(transform.position.x, space.x, space.y);
                float travel = Mathf.Abs(candidate - transform.position.x);
                if (travel < distance) { best = candidate; distance = travel; }
            }
            transform.position = new Vector3(best, transform.position.y, transform.position.z);
            CancelPointer();
            return true;
        }

        private void ShowPlayer(bool visible)
        {
            // Projectile visibility belongs to TongueShot, not respawn flashing.
            foreach (var visual in GetComponentsInChildren<SpriteRenderer>())
                if (visual.GetComponentInParent<TongueShot>() == null) visual.enabled = visible;
        }

        public void Configure(EnemyGrid enemyGrid, TongueShot shot, SpriteRenderer bodyRenderer)
        { grid = enemyGrid; tongue = shot; body = bodyRenderer;
            CharacterVisuals.Ensure(gameObject).Configure(bodyRenderer); SubscribeToGrid(); }

        private void Start()
        {
            Input.simulateMouseWithTouches = false;
            view = Camera.main;
            SubscribeToGrid();
            RefreshColor();
        }
        public void RefreshColor(bool reroll = false)
        {
            if (tongue != null && tongue.Active)
            {
                PrepareReturnColor(false);
                return;
            }
            // Fleet changes affect the next roll while the current shot color stays loaded.
            if (reroll || !ReadyColor.HasValue)
                ReadyColor = SelectColor(ReadyColor, reroll) ?? ReadyColor;
            else if (grid != null)
            {
                RefreshColorChoices();
                if (HasFleet && nextWaveColor == ReadyColor)
                {
                    nextWaveColor = null;
                    reservedCelebrationColor = false;
                }
            }
            RefreshPresentation(Time.time);
        }

        private EnemyColor? SelectColor(EnemyColor? current, bool reroll, EnemyColor? shotColor = null)
        {
            if (grid == null) return current;
            RefreshColorChoices();
            // A collision can leave no reachable shooting position, and the replacement
            // crosses enemy rows while falling. Neither should invalidate the hit color.
            var weights = selectingHitColor || replacementJump || RespawnProtectionActive
                ? grid.PlayerColorWeights() : cachedColorWeights;
            // Exclude the fired color whenever another eligible color exists.
            EnemyColor? excluded = shotColor.HasValue &&
                (weights.Count > 1 || weights.Count == 1 && !weights.ContainsKey(shotColor.Value))
                ? shotColor : null;
            if (nextWaveColor.HasValue)
            {
                var chosen = nextWaveColor;
                if (grid.Fleet.Count > 0)
                {
                    if (chosen == excluded || !reservedCelebrationColor && !weights.ContainsKey(chosen.Value))
                        chosen = ChooseColor(weights, excluded);
                    nextWaveColor = null;
                    reservedCelebrationColor = false;
                }
                return chosen;
            }
            if (grid.Fleet.Count == 0) return current;
            // A Yellow preview can stay reserved while it has a globally exposed target.
            if (!reroll && current != excluded && current == EnemyColor.Yellow && HeldYellowEligible()) return current;
            if (weights.Count == 0) return null;
            // Reserve the preview using the same reachable colors as the next shot.
            return reroll || !current.HasValue || current == excluded || !weights.ContainsKey(current.Value)
                ? ChooseColor(weights, excluded) : current;
        }

        private EnemyGrid colorCacheGrid;
        private long colorCacheRevision = -1;
        private Bounds colorCachePlayerBounds;
        private Vector3 colorCachePlayerPosition;
        private readonly Bounds[] colorCacheEnemyBounds = new Bounds[GridModel.Columns * GridModel.Rows];
        private readonly bool[] colorCacheEnemyActive = new bool[GridModel.Columns * GridModel.Rows];
        private readonly bool[] colorCacheSpecialShields = new bool[GridModel.Columns * GridModel.Rows];
        private readonly bool[] cachedAllowedColumns = new bool[GridModel.Columns];
        private readonly List<Vector2> shotIntervals = new List<Vector2>(GridModel.Columns * GridModel.Rows + 1);
        private readonly List<Vector2> cachedReachableOrigins = new List<Vector2>(2);
        private Dictionary<EnemyColor, int> cachedColorWeights;
        private bool cachedYellowEligible;
        private bool yellowEligibilityDirty = true;
        private int cachedAllowedMask;
        public int ColorReachabilityBuildCount { get; private set; }
        public int ColorWeightBuildCount { get; private set; }

        private void RefreshColorChoices()
        {
            var playerBounds = HitBounds;
            var position = transform.position;
            bool modelChanged = colorCacheGrid != grid || colorCacheRevision != grid.Model.Revision;
            bool geometryChanged = modelChanged || !colorCachePlayerBounds.Equals(playerBounds) ||
                !colorCachePlayerPosition.Equals(position);
            bool shieldsChanged = false;
            // Exact world-space collision bounds also catch direct transform/scale changes
            // made by tests, previews or platform tuning, without relying on frame numbers.
            for (int column = 0; column < GridModel.Columns; column++)
            for (int row = 0; row < GridModel.Rows; row++)
            {
                int index = row * GridModel.Columns + column;
                var cell = grid.Model.At(column, row);
                var enemy = cell != null ? grid.View(cell.Id) : null;
                bool active = enemy != null && enemy.isActiveAndEnabled;
                var bounds = active ? enemy.HitBounds : default;
                bool specialShield = grid.HasSpecialShield(cell);
                geometryChanged |= colorCacheEnemyActive[index] != active || !colorCacheEnemyBounds[index].Equals(bounds);
                shieldsChanged |= colorCacheSpecialShields[index] != specialShield;
                colorCacheEnemyActive[index] = active;
                colorCacheEnemyBounds[index] = bounds;
                colorCacheSpecialShields[index] = specialShield;
            }
            if (!geometryChanged && !shieldsChanged) return;
            int allowedMask = cachedAllowedMask;
            if (geometryChanged)
            {
                ColorReachabilityBuildCount++;
                shotIntervals.Clear();
                shotIntervals.Add(new Vector2(-HalfWidth, HalfWidth));
                float leftOffset = playerBounds.min.x - position.x;
                float rightOffset = playerBounds.max.x - position.x;
                for (int i = 0; i < colorCacheEnemyBounds.Length; i++)
                {
                    if (!colorCacheEnemyActive[i]) continue;
                    var bounds = colorCacheEnemyBounds[i];
                    if (bounds.max.y < playerBounds.min.y || bounds.min.y > playerBounds.max.y) continue;
                    SubtractInterval(shotIntervals, bounds.min.x - rightOffset - .001f,
                        bounds.max.x - leftOffset + .001f);
                }
                ReachableComponent(shotIntervals, Wrap(position.x), cachedReachableOrigins);
                System.Array.Clear(cachedAllowedColumns, 0, cachedAllowedColumns.Length);
                allowedMask = 0;
                for (int column = 0; column < GridModel.Columns; column++)
                for (int row = 0; row < GridModel.Rows; row++)
                {
                    int index = row * GridModel.Columns + column;
                    if (!colorCacheEnemyActive[index]) continue;
                    var bounds = colorCacheEnemyBounds[index];
                    if (!IntersectsAny(cachedReachableOrigins, bounds.min.x - TongueShot.NormalHitRadius,
                        bounds.max.x + TongueShot.NormalHitRadius)) continue;
                    cachedAllowedColumns[column] = true;
                    allowedMask |= 1 << column;
                    break;
                }
            }
            if (modelChanged || shieldsChanged || allowedMask != cachedAllowedMask)
            {
                cachedColorWeights = grid.PlayerColorWeights(cachedAllowedColumns);
                ColorWeightBuildCount++;
            }
            if (modelChanged || shieldsChanged) yellowEligibilityDirty = true;
            cachedAllowedMask = allowedMask;
            colorCacheGrid = grid;
            colorCacheRevision = grid.Model.Revision;
            colorCachePlayerBounds = playerBounds;
            colorCachePlayerPosition = position;
        }

        private bool HeldYellowEligible()
        {
            if (yellowEligibilityDirty)
            {
                cachedYellowEligible = cachedColorWeights.ContainsKey(EnemyColor.Yellow) ||
                    grid.Model.ColorCount(EnemyColor.Yellow) > 0 && grid.PlayerColorWeights().ContainsKey(EnemyColor.Yellow);
                yellowEligibilityDirty = false;
            }
            return cachedYellowEligible;
        }

        public List<Vector2> ReachableShotOrigins()
        {
            if (grid == null) return new List<Vector2> { new Vector2(-HalfWidth, HalfWidth) };
            RefreshColorChoices();
            // Public callers retain their own mutable result; the gameplay path uses the buffers.
            return new List<Vector2>(cachedReachableOrigins);
        }

        private static void SubtractInterval(List<Vector2> intervals, float left, float right)
        {
            left = Mathf.Max(-HalfWidth, left);
            right = Mathf.Min(HalfWidth, right);
            if (right <= left) return;
            for (int i = intervals.Count - 1; i >= 0; i--)
            {
                var interval = intervals[i];
                if (right <= interval.x || left >= interval.y) continue;
                intervals.RemoveAt(i);
                if (left > interval.x) intervals.Add(new Vector2(interval.x, left));
                if (right < interval.y) intervals.Add(new Vector2(right, interval.y));
            }
        }

        private static void ReachableComponent(List<Vector2> intervals, float origin, List<Vector2> result)
        {
            result.Clear();
            if (intervals.Count == 0) return;
            intervals.Sort((a, b) => a.x.CompareTo(b.x));
            int current = -1;
            for (int i = 0; i < intervals.Count; i++)
                if (origin >= intervals[i].x && origin <= intervals[i].y)
                { current = i; break; }
            if (current < 0) return;
            var first = intervals[0];
            var last = intervals[intervals.Count - 1];
            bool wraps = first.x <= -HalfWidth + .0001f && last.y >= HalfWidth - .0001f;
            if (wraps && (current == 0 || current == intervals.Count - 1))
            {
                result.Add(first);
                if (intervals.Count > 1) result.Add(last);
            }
            else result.Add(intervals[current]);
        }

        private static bool IntersectsAny(List<Vector2> intervals, float left, float right)
        {
            foreach (var interval in intervals)
                if (right >= interval.x && left <= interval.y) return true;
            return false;
        }

        public bool Fire()
        {
            if (ControlsLocked || Stunned || !Alive || grid.SpecialFleetEntering || grid.Fleet.Count == 0 || tongue.Active) return false;
            if (!ReadyColor.HasValue) RefreshColor();
            shotClearedColor = false;
            shotHitEnemy = false;
            bool magic = MagicCharges > 0;
            if (!ReadyColor.HasValue || !tongue.TryFire(ReadyColor.Value,
                Mathf.Max(0.1f, 5.3f - tongue.transform.position.y), magic)) return false;
            ShotAccepted?.Invoke();
            // Only a new color clear during this shot can renew magic.
            if (magic) ResetMagic();
            CharacterVisuals.Ensure(gameObject).Fire(ReadyColor.Value);
            return true;
        }

        public static float Wrap(float x) => Mathf.Repeat(x + HalfWidth, 2 * HalfWidth) - HalfWidth;
        public static float MoveTowardWrapped(float x, float target, float distance)
        {
            float delta = Wrap(target - x);
            return Wrap(x + Mathf.Clamp(delta, -distance, distance));
        }

        public void Move(float axis, float seconds)
        {
            if (ControlsLocked || Stunned || !Alive) return;
            MoveHorizontal(Mathf.Clamp(axis, -1, 1) * speed * seconds);
        }

        private void MoveHorizontal(float distance)
        {
            HorizontalAction?.Invoke(distance);
            horizontalDirection = 0;
            horizontalMovementFrame = Time.frameCount;
            var session = grid != null ? grid.GetComponent<GameSession>() : null;
            // Wrap is a teleport, not a sweep through the middle of the field.
            while (Mathf.Abs(distance) > .000001f && !ControlsLocked)
            {
                float direction = Mathf.Sign(distance);
                float edge = direction * HalfWidth;
                float segment = direction * Mathf.Min(Mathf.Abs(distance), Mathf.Abs(edge - transform.position.x));
                float fraction = session != null ? session.ContactFraction(-segment) : 1;
                transform.position += Vector3.right * (segment * fraction);
                HorizontalTravelled?.Invoke(Mathf.Abs(segment * fraction));
                if (Mathf.Abs(segment * fraction) > .000001f)
                {
                    horizontalDirection = direction;
                    if (pointerActive) pointerMovedCharacter = true;
                }
                if (session != null) session.FinishContactMove(fraction);
                if (ControlsLocked) return;
                distance -= segment;
                if (Mathf.Abs(transform.position.x - edge) < .000001f && (direction > 0 || Mathf.Abs(distance) > .000001f))
                {
                    var position = transform.position;
                    position.x = -edge;
                    transform.position = position;
                    if (session != null)
                    {
                        // The fleet containing this warp does not count as a fleet without a warp.
                        edgeWarpReminderAt = (long)session.Progress.TotalFleetsCleared + 1 + EdgeWarpReminderFleets;
                        HideEdgeWarpHelper();
                        if (session.CheckPlayerContact()) return;
                    }
                }
            }
        }

        public void BeginPointer(Vector2 position, bool isTouch = false)
        {
            var session = grid != null ? grid.GetComponent<GameSession>() : null;
            if (session != null && session.PointerOverMenu(position)) { session.Pause(); CancelPointer(); return; }
            if (Stunned || ControlsLocked || !Alive) { CancelPointer(); return; }
            if (view == null) view = Camera.main;
            if (view == null) { CancelPointer(); return; }
            pointerActive = true;
            touchPointer = isTouch;
            pointerDragging = false;
            pointerMovedCharacter = false;
            nearTouchStart = (grid == null || !grid.SpecialFleetEntering) &&
                IsTouchShootPosition(position, view.WorldToScreenPoint(transform.position),
                    CurrentTouchFireRangePixels(), TouchShootUpperScreenY());
            movingToTarget = false;
            fireOnArrival = false;
            pointerStart = position;
            pointerTime = Time.unscaledTime;
            pointerTravel = 0;
            UpdatePointer(position);
        }
        public void UpdatePointer(Vector2 position)
        {
            if (!pointerActive || Stunned || ControlsLocked || !Alive) return;
            pointerTravel = Mathf.Max(pointerTravel, Vector2.Distance(position, pointerStart));
            pointerDragging |= pointerTravel > Mathf.Min(Screen.width, Screen.height) * .025f;
            if (touchPointer && nearTouchStart && !pointerDragging) return;
            if (view == null) view = Camera.main;
            targetX = Mathf.Clamp(view.ScreenToWorldPoint(position).x, -HalfWidth + 0.01f, HalfWidth - 0.01f);
            movingToTarget = true;
        }
        public static bool IsTap(float duration, float travel, float screenShortSide) =>
            duration <= 0.3f && travel <= screenShortSide * 0.025f;
        public static float TouchFireRangePixels(float screenWidth) =>
            TouchFireRangePixels(screenWidth, TouchFireScreenWidthFraction);
        public static float TouchFireRangePixels(float screenWidth, float screenWidthFraction) =>
            Mathf.Max(0, screenWidth) * Mathf.Max(0, screenWidthFraction);
        public static bool IsTouchShootPosition(Vector2 position, Vector2 playerPosition, float radius) =>
            IsTouchShootPosition(position, playerPosition, radius, float.PositiveInfinity);
        public static bool IsTouchShootPosition(Vector2 position, Vector2 playerPosition, float radius, float upperScreenY)
        {
            Vector2 offset = position - playerPosition;
            radius = Mathf.Max(0, radius) + .001f;
            return Mathf.Abs(offset.x) <= radius && position.y <= upperScreenY + .001f;
        }
        private float TouchShootUpperScreenY()
        {
            if (grid == null || view == null) return float.PositiveInfinity;
            return view.WorldToScreenPoint(grid.transform.TransformPoint(grid.CellPosition(0, 0))).y;
        }
        private float CurrentTouchFireRangePixels()
        {
            float screenWidth = view != null && view.pixelWidth > 0 ? view.pixelWidth : Screen.width;
            return TouchFireRangePixels(screenWidth, touchFireScreenWidthFraction);
        }
        public void EndPointer(Vector2 position, bool canceled)
        {
            if (!pointerActive) return;
            if (canceled || ControlsLocked || Stunned || !Alive) { CancelPointer(); return; }
            if (grid != null && grid.GetComponent<GameSession>()?.PointerOverMenu(position) == true) { CancelPointer(); return; }
            UpdatePointer(position);
            pointerActive = false;
            bool tap = IsTap(Time.unscaledTime - pointerTime, pointerTravel, Mathf.Min(Screen.width, Screen.height));
            if (tap && TryPointerFire(position)) return;
            if (!touchPointer) movingToTarget = false;
        }

        private bool TryPointerFire(Vector2 screenPosition)
        {
            // A tap during entry can still move the player, but must not queue a shot for landing.
            if (grid != null && grid.SpecialFleetEntering) return false;
            if (!PointerFireTarget(screenPosition, out float fireX)) return false;
            if (touchPointer || Application.isMobilePlatform)
            {
                targetX = fireX;
                if (Mathf.Abs(Wrap(targetX - transform.position.x)) >= .0001f)
                {
                    movingToTarget = true;
                    fireOnArrival = true;
                    return true;
                }
            }
            else MoveHorizontal(Wrap(fireX - transform.position.x));
            if (ControlsLocked || Stunned || !Alive) return false;
            if (!Fire()) return false;
            movingToTarget = false;
            return true;
        }

        private bool PointerFireTarget(Vector2 screenPosition, out float fireX)
        {
            fireX = transform.position.x;
            if (view == null) view = Camera.main;
            if (view == null) return false;
            float depth = view.WorldToScreenPoint(transform.position).z;
            var world = view.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, depth));
            if (grid != null)
            {
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                {
                    if (enemy == null || !enemy.isActiveAndEnabled) continue;
                    if (!enemy.HitBounds.Contains(world)) continue;
                    fireX = Mathf.Clamp(enemy.HitBounds.center.x, -HalfWidth + .01f, HalfWidth - .01f);
                    return true;
                }
            }
            if (world.y > HitBounds.max.y + .001f && screenPosition.y <= TouchShootUpperScreenY() + .001f)
            {
                fireX = Mathf.Clamp(world.x, -HalfWidth + .01f, HalfWidth - .01f);
                return true;
            }
            // Moving into the character's shooting zone must not turn a movement tap
            // into a shot. Enemy and above-player playfield taps retain their alignment rule.
            if (pointerMovedCharacter) return false;
            float radius = view != null ? CurrentTouchFireRangePixels() : 0;
            if (IsTouchShootPosition(screenPosition, view.WorldToScreenPoint(transform.position), radius, TouchShootUpperScreenY()))
                return true;
            return false;
        }

        public void TickPointerMovement(float seconds)
        {
            if (!movingToTarget || ControlsLocked || Stunned || !Alive ||
                grid != null && grid.GetComponent<GameSession>()?.BlocksGameplayInput == true) return;
            float distance = MovementSpeedFor(true) * Mathf.Max(0, seconds);
            MoveHorizontal(Mathf.Clamp(Wrap(targetX - transform.position.x), -distance, distance));
            if (Mathf.Abs(Wrap(targetX - transform.position.x)) >= .0001f) return;
            movingToTarget = false;
            if (!fireOnArrival) return;
            fireOnArrival = false;
            Fire();
        }

        private void HideEdgeWarpHelper()
        {
            edgeWarpHelperSide = 0;
            edgeWarpHelperElapsed = 0;
            if (edgeWarpHelper != null) edgeWarpHelper.gameObject.SetActive(false);
        }

        private void LateUpdate() => TickEdgeWarpHelper(Time.deltaTime);

        private void TickEdgeWarpHelper(float seconds)
        {
            var session = grid != null ? grid.GetComponent<GameSession>() : null;
            float x = transform.position.x;
            if (edgeWarpArrow == null || session == null || session.BlocksGameplayInput ||
                session.SongSelection.IsOpen || ControlsLocked || Stunned || !Alive || ReplacementFalling ||
                session.Progress.Level < RunProgress.MinLevel || session.Progress.Level > RunProgress.TutorialCount ||
                session.Progress.TotalFleetsCleared < edgeWarpReminderAt || Mathf.Abs(x) < HalfWidth - EdgeWarpHelperRange)
            {
                HideEdgeWarpHelper();
                return;
            }

            int side = x < 0 ? -1 : 1;
            if (edgeWarpHelperSide != side) HideEdgeWarpHelper();
            edgeWarpHelperSide = side;
            if (edgeWarpHelper == null)
            {
                var arrow = new GameObject("Edge warp helper", typeof(SpriteRenderer));
                arrow.transform.SetParent(transform, false);
                edgeWarpHelper = arrow.GetComponent<SpriteRenderer>();
                edgeWarpHelper.sprite = edgeWarpArrow;
                edgeWarpHelper.sortingOrder = 23;
            }
            edgeWarpHelper.gameObject.SetActive(true);
            edgeWarpHelper.enabled = true;
            edgeWarpHelper.flipX = side < 0;
            edgeWarpHelperElapsed += Mathf.Max(0, seconds);
            float phase = Mathf.Repeat(edgeWarpHelperElapsed, EdgeWarpHelperLoopSeconds) / EdgeWarpHelperLoopSeconds;
            float arrowX = side * Mathf.Lerp(HalfWidth - .84f, HalfWidth - .24f, phase);
            edgeWarpHelper.transform.position = new Vector3(arrowX, transform.position.y + .48f, transform.position.z);
            Color tint = AccentColor;
            tint.a = Mathf.Clamp01(edgeWarpHelperElapsed / EdgeWarpHelperFadeSeconds);
            edgeWarpHelper.color = tint;
        }

        private void Update()
        {
            if (ControlsLocked || grid != null && grid.GetComponent<GameSession>()?.BlocksGameplayInput == true) return;
            TickSurvival(Time.deltaTime);
            if (!Alive) return;
            if (grid != null && grid.GetComponent<GameSession>()?.CheckPlayerContact() == true) return;
            tongue.Tick(Time.deltaTime, grid);
            RefreshColor();
            RefreshPresentation(Time.time);
            if (Stunned || AutonomousControl) return;
            float axis = (Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D) ? 1 : 0)
                - (Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A) ? 1 : 0);
            if (axis != 0) { CancelPointer(); Move(axis, Time.deltaTime); }

            if (Input.touchCount > 0)
            {
                foreach (Touch touch in Input.touches)
                {
                    if (finger == -1 && touch.phase == TouchPhase.Began)
                    { finger = touch.fingerId; BeginPointer(touch.position, true); }
                    if (touch.fingerId != finger) continue;
                    if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled)
                    { EndPointer(touch.position, touch.phase == TouchPhase.Canceled); finger = -1; }
                    else UpdatePointer(touch.position);
                }
            }
            else if (finger != -1) CancelPointer();
            else
            {
                if (Input.GetMouseButtonDown(0)) BeginPointer(Input.mousePosition);
                else if (Input.GetMouseButton(0)) UpdatePointer(Input.mousePosition);
                if (Input.GetMouseButtonUp(0)) EndPointer(Input.mousePosition, false);
            }
            if (axis == 0) TickPointerMovement(Time.deltaTime);
            if (Input.GetKeyDown(KeyCode.Space)) Fire();
        }
        private void OnApplicationFocus(bool focused)
        { if (!focused) CancelPointer(); }
    }
}
