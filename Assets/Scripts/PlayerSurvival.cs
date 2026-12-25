using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerSurvival
    {
        private readonly PlayerMovement player;
        private GameSession Session => player.Grid != null ? player.Grid.GetComponent<GameSession>() : null;
        private bool ReplacingLastTestLife => replacementJump && ExtraLives == 0 && Session?.PaletteTest != null;

        internal PlayerSurvival(PlayerMovement player) => this.player = player;

        public const int MaxExtraLives = 4;
        public const int StartingExtraLives = 2;
        public const int StartingLives = StartingExtraLives + 1;
        public const int MaxLives = MaxExtraLives + 1;

        public int Lives { get; private set; } = StartingLives;
        public bool TutorialMode { get; private set; }
        public int ExtraLives => Mathf.Max(0, Lives - 1);
        public PlayerLifeIcons LifeIcons { get; } = new PlayerLifeIcons();
        public bool Stunned { get; internal set; }

        public event System.Action PlayerHit;
        public event System.Action FatalHit;

        private float recoveryRemaining;
        private float recoveryElapsed;
        private bool awaitingRespawn;
        private bool selectingHitColor;
        internal bool UseUnrestrictedColorWeights => selectingHitColor || replacementJump || RespawnProtectionActive;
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
                var bounds = player.HitBounds;
                if (replacementJump) bounds.center += Vector3.up * (replacementLandingY - player.transform.position.y);
                return bounds;
            }
        }
        private PresentationCue recoveryCue;
        internal void ClearRecoveryCue()
        {
            if (recoveryCue == null) return;
            recoveryCue.gameObject.SetActive(false);
            if (Application.isPlaying) Object.Destroy(recoveryCue.gameObject);
            else Object.DestroyImmediate(recoveryCue.gameObject);
            recoveryCue = null;
        }
        private bool controlsLocked;
        public bool ControlsLocked
        {
            get => controlsLocked || LifeIcons.Gain.Active;
            set => controlsLocked = value;
        }
        public bool FatallyDefeated { get; private set; }
        private bool fatalAnimationStarted;
        public bool Alive => !FatallyDefeated && !awaitingRespawn;
        public bool RespawnProtectionActive => !replacementJump && recoveryRemaining > 0;
        public bool Invulnerable => LifeIcons.Gain.Active || ReplacementFalling || RespawnProtectionActive;
        public void PrepareFatalDefeat()
        {
            player.GetComponent<PlayerShockVisual>()?.ResetEffect();
            CharacterVisuals.Ensure(player.gameObject).ResetJumpPose();
            if (FatallyDefeated) return;
            player.Grid?.ResetColorClearStreak();
            Lives = 0;
            LifeIcons.Reset();
            FatallyDefeated = true;
            ControlsLocked = true;
            ClearRecoveryCue();
            player.StopActions();
            ShowPlayer(true);
        }

        public PresentationCue BeginFatalDefeat(int level = RunProgress.MinLevel)
        {
            if (fatalAnimationStarted) return null;
            PrepareFatalDefeat();
            fatalAnimationStarted = true;
            var cue = CharacterVisuals.Ensure(player.gameObject).PlayerFatalDefeat(player.Combat.Colors.ReadyColor ?? EnemyColor.Blue, level);
            ShowPlayer(false);
            return cue;
        }

        internal void ResetForRun(bool tutorial)
        {
            if (LifeIcons.Gain.Active) RestoreEntranceLanding();
            player.GetComponent<PlayerShockVisual>()?.ResetEffect();
            CharacterVisuals.Ensure(player.gameObject).ResetJumpPose();
            if (replacementJump) player.transform.position = new Vector3(player.transform.position.x, replacementLandingY, player.transform.position.z);
            replacementJump = false;
            TutorialMode = tutorial;
            Lives = StartingLives;
            LifeIcons.Reset();
            FatallyDefeated = false;
            fatalAnimationStarted = false;
            recoveryRemaining = 0;
            recoveryElapsed = 0;
            awaitingRespawn = false;
            Stunned = false;
            ClearRecoveryCue();
        }

        public bool GrantLife()
        {
            if (Lives >= MaxLives || FatallyDefeated) return false;
            Lives++;
            player.Grid?.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.OneUp);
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
            player.Grid?.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.OneUp);
            BeginRewardHandoff(firstSlot, missing, flightDuration, entranceDuration);
        }

        private void BeginRewardHandoff(int slot, int count, float flightDuration, float entranceDuration)
        {
            var visuals = CharacterVisuals.Ensure(player.gameObject);
            LifeIcons.BeginRewardHandoff(slot, visuals.HitBounds, player.Combat.AccentFor(PaletteCategory.LifeIndicators), flightDuration, entranceDuration, count);
            ClearRecoveryCue();
            PrepareReplacementEntrance(visuals);
        }

        private void PrepareReplacementEntrance(CharacterVisuals visuals)
        {
            player.Combat.FinishWaveReturn();
            player.Input.CancelPointer();
            player.GetComponent<PlayerCelebrationFlip>()?.Cancel();
            visuals.ResetJumpPose();
            // The replacement enters at the center, independently of the departing player.
            player.transform.position = new Vector3(0, replacementJump ? replacementLandingY : player.transform.position.y, player.transform.position.z);
            entranceLandingPosition = player.transform.position;
            entranceLandingRotation = player.transform.rotation;
            entranceLandingBounds = visuals.HitBounds;
            replacementJump = awaitingRespawn = false;
            Stunned = false;
            player.GetComponent<PlayerShockVisual>()?.ResetEffect();
            recoveryRemaining = recoveryElapsed = 0;
            ShowPlayer(false);
        }

        public void TickLifeRewardHandoff(float seconds)
        {
            if (!LifeIcons.Gain.Active || Session?.IsPaused == true) return;
            if (recoveryCue != null) recoveryCue.Tick(seconds);
            LifeIcons.Tick(seconds, player.Music);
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
            player.transform.SetPositionAndRotation(entranceLandingPosition, entranceLandingRotation);
            CharacterVisuals.Ensure(player.gameObject).ResetJumpPose();
        }

        private void PresentReplacementEntrance()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var lower = camera.WorldToScreenPoint(entranceLandingBounds.min);
            var upper = camera.WorldToScreenPoint(entranceLandingBounds.max);
            var landing = Rect.MinMaxRect(lower.x, Screen.height - upper.y, upper.x, Screen.height - lower.y);
            var session = Session;
            float rightEdge = session != null && session.Border != null
                ? session.Border.InteriorGuiRect(camera, 1, Screen.height).xMax
                : camera.WorldToScreenPoint(new Vector3(PlayerMovement.HalfWidth, 0, 0)).x;
            var pose = LifeIcons.Gain.ReplacementPose(landing, rightEdge);
            float depth = camera.WorldToScreenPoint(entranceLandingBounds.center).z;
            var center = camera.ScreenToWorldPoint(new Vector3(pose.Body.center.x, Screen.height - pose.Body.center.y, depth));
            var rotation = Quaternion.Euler(0, 0, -pose.Rotation);
            var offset = rotation * (entranceLandingBounds.center - entranceLandingPosition);
            player.transform.SetPositionAndRotation(center - offset, rotation * entranceLandingRotation);
            CharacterVisuals.Ensure(player.gameObject).SetJumpStretch(pose.Body.height / Mathf.Max(.001f, landing.height));
        }

        public bool Hit(bool ignoreInvulnerability = false)
        {
            if (DeveloperOptions.PlayerInvincible) return false;
            if (ControlsLocked || FatallyDefeated || !Alive || (!ignoreInvulnerability && Invulnerable)) return false;
            if (ReplacingLastTestLife) return false;
            player.GetComponent<PlayerConsumeAnimation>()?.Cancel();
            player.GetComponent<PlayerShockVisual>()?.ResetEffect();
            CharacterVisuals.Ensure(player.gameObject).ResetJumpPose();
            player.Grid?.ResetColorClearStreak();
            ClearRecoveryCue();
            bool unlimitedReplacement = TutorialMode && ExtraLives == 0;
            if (!unlimitedReplacement) Lives = Mathf.Max(0, Lives - 1);
            player.Combat.ResetMagic();
            selectingHitColor = true;
            try
            {
                bool hadActiveShot = player.Tongue.Active;
                player.Tongue.Cancel();
                // Cancelling commits the prepared return color; idle hits select once here.
                if (!hadActiveShot) player.Combat.RefreshColor(true);
            }
            finally { selectingHitColor = false; }
            PlayerHit?.Invoke();
            player.Input.CancelPointer();
            if (unlimitedReplacement)
            {
                var visuals = CharacterVisuals.Ensure(player.gameObject);
                recoveryCue = visuals.PlayerDefeat(player.Combat.Colors.ReadyColor ?? EnemyColor.Blue);
                if (recoveryCue != null) recoveryCue.enabled = false;
                float entrance = player.Music != null ? player.Music.SecondsForBeats(2) : 2 * FullSetCelebration.StepDuration;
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
            if (!replacementJump) replacementLandingY = player.transform.position.y;
            replacementLandingX = player.transform.position.x;
            replacementJump = true;
            recoveryRemaining = 0;
            recoveryElapsed = 0;
            awaitingRespawn = true;
            LifeIcons.BeginLoss(ExtraLives);
            replacementApex = LifeIcons.ApexWorldPosition(player);
            replacementLastX = replacementApex.x;
            recoveryCue = CharacterVisuals.Ensure(player.gameObject).PlayerDefeat(player.Combat.Colors.ReadyColor ?? EnemyColor.Blue);
            if (recoveryCue != null) recoveryCue.enabled = false;
            ShowPlayer(false);
            return true;
        }

        public void TickSurvival(float seconds)
        {
            if (FatallyDefeated || Session?.IsPaused == true) return;
            seconds = Mathf.Max(0, seconds);
            LifeIcons.Tick(seconds, player.Music);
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
                    player.transform.position = replacementApex;
                }
                if (!awaitingRespawn)
                {
                    bool landed = recoveryElapsed >= PlayerLifeIcons.Duration;
                    float fall = landed ? 1 : Mathf.Clamp01((recoveryElapsed - PlayerLifeIcons.ApexSeconds) /
                        (PlayerLifeIcons.Duration - PlayerLifeIcons.ApexSeconds));
                    float travel = fall * fall;
                    float plannedX = Mathf.Lerp(replacementApex.x, replacementLandingX, fall);
                    float x = PlayerMovement.Wrap(player.transform.position.x + plannedX - replacementLastX);
                    replacementLastX = plannedX;
                    player.transform.position = new Vector3(x, Mathf.Lerp(replacementApex.y, replacementLandingY, travel), player.transform.position.z);
                    if (landed)
                    {
                        if (TryPlaceRespawn())
                        {
                            // Refill the empty slot on landing without playing a life reward.
                            if (ReplacingLastTestLife) Lives++;
                            replacementJump = false;
                            CharacterVisuals.Ensure(player.gameObject).BeginLanding(waitingForLanding ? 0 :
                                Mathf.Max(0, recoveryElapsed - PlayerLifeIcons.Duration));
                            recoveryRemaining = waitingForLanding ? 1.5f :
                                Mathf.Max(0, 1.5f - Mathf.Max(0, recoveryElapsed - PlayerLifeIcons.Duration));
                        }
                        else
                        {
                            // Airborne protection is untimed; landing starts the flashing recovery interval.
                            player.transform.position += Vector3.up * .8f;
                            recoveryElapsed = PlayerLifeIcons.Duration;
                        }
                    }
                }
            }
            else recoveryRemaining = Mathf.Max(0, recoveryRemaining - seconds);
            CharacterVisuals.Ensure(player.gameObject).SetJumpStretch(ReplacementFalling
                ? PlayerLifeIcons.LossVerticalScale(recoveryElapsed / PlayerLifeIcons.Duration) : 1);
            ShowPlayer(Alive && (!RespawnProtectionActive || Mathf.FloorToInt(recoveryRemaining * 8) % 2 == 0));
        }

        private bool TryPlaceRespawn()
        {
            if (player.Grid == null) return true;
            var playerBounds = player.HitBounds;
            float leftOffset = playerBounds.min.x - player.transform.position.x;
            float rightOffset = playerBounds.max.x - player.transform.position.x;
            var spaces = new List<Vector2> { new Vector2(-PlayerMovement.HalfWidth - leftOffset, PlayerMovement.HalfWidth - rightOffset) };
            bool occupiedRow = false;
            for (int row = 0; row < GridModel.Rows; row++)
            for (int column = 0; column < GridModel.Columns; column++)
            {
                var cell = player.Grid.Model.At(column, row);
                var enemy = cell != null ? player.Grid.View(cell.Id) : null;
                if (enemy == null || !enemy.isActiveAndEnabled) continue;
                var bounds = enemy.HitBounds;
                if (bounds.max.y < playerBounds.min.y || bounds.min.y > playerBounds.max.y) continue;
                occupiedRow = true;
                // Exclude player-origin positions that leave less than one enemy width of clear space.
                float left = bounds.min.x - bounds.size.x - rightOffset - .001f;
                float right = bounds.max.x + bounds.size.x - leftOffset + .001f;
                HorizontalIntervals.Subtract(spaces, left, right);
            }
            if (!occupiedRow) return true;
            if (spaces.Count == 0) return false;
            float best = player.transform.position.x, distance = float.PositiveInfinity;
            foreach (var space in spaces)
            {
                float candidate = Mathf.Clamp(player.transform.position.x, space.x, space.y);
                float travel = Mathf.Abs(candidate - player.transform.position.x);
                if (travel < distance) { best = candidate; distance = travel; }
            }
            player.transform.position = new Vector3(best, player.transform.position.y, player.transform.position.z);
            player.Input.CancelPointer();
            return true;
        }

        internal void ShowPlayer(bool visible)
        {
            // Projectile visibility belongs to TongueShot, not respawn flashing.
            foreach (var visual in player.GetComponentsInChildren<SpriteRenderer>())
                if (visual.GetComponentInParent<TongueShot>() == null) visual.enabled = visible;
        }

    }
}
