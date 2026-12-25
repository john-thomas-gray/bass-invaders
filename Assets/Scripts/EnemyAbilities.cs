using UnityEngine;

namespace CandyCruisers
{
    public sealed class EnemyAbilities : MonoBehaviour
    {
        private GridEnemy enemy;
        private GameObject missilePrefab;
        private SpriteRenderer shield;
        private SpriteRenderer body;
        private EnemyColor currentColor;
        private readonly AbilityBeatClock beatClock = new AbilityBeatClock();
        private float cooldownBeat;
        private float castBeat;
        private float? regularDeadline;
        private bool tutorialSpecial;

        private GameplayMusicPlayer music;
        private bool AbilityClockHeld => grid?.Formation.FormationMoving == true;
        private float cooldown => beatClock.SecondsUntil(cooldownBeat, music != null && (Application.isPlaying || music.PreviewTime.HasValue) ? music : null, AbilityClockHeld);
        private EnemyGrid grid;
        private EnemyPresentation presentation;
        private float castRemaining;
        private long orangeCastRevision;
        private SummonPortal summonPortal;
        private const int WarningBeats = 1;
        public const int ImitationBeats = 2;
        public const float DefaultImitationSeconds = ImitationBeats * AbilityBeatClock.DefaultBeatSeconds;
        private float imitationEndBeat;
        private float imitationRemaining;
        private bool reversingImitation;
        public EnemyColor AbilityColor => enemy == null ? currentColor :
            grid != null && grid.Model.IsAttached(enemy.Id) ? grid.Model.CopiedColor(enemy.Id).Value : enemy.Color;
        public bool YellowBlueShield => IsDisguised && AbilityColor == EnemyColor.Blue;
        public Color ShieldTint => YellowBlueShield ? MimicAbilityVisuals.ShieldYellow :
            GamePalette.Tint(new Color(.82f, 1, 1), PaletteCategory.Shields);
        public bool IsMimicking => enemy != null && grid != null && grid.Model.IsAttached(enemy.Id);
        public int MimicHostMask => IsMimicking ? grid.Model.HostCoverage(enemy.Id) : 0;
        public EnemyColor EffectColor => IsDisguised ? EnemyColor.Yellow : AbilityColor;
        public bool IsDisguised => enemy != null && grid != null && grid.Model.IsAttached(enemy.Id) && grid.Model.IsSpecialImitation(enemy.Id);
        public bool IsTransforming => imitationRemaining > 0;
        public const int ShieldTraceBeats = 4;
        public const float DefaultShieldTraceSeconds = ShieldTraceBeats * AbilityBeatClock.DefaultBeatSeconds;
        private float? shieldTraceStart;
        private ShieldTrace circleTrace;
        internal bool IsTracingShield => shieldTraceStart.HasValue;
        internal float ShieldTraceProgress => shieldTraceStart.HasValue
            ? Mathf.Clamp01((beatClock.Position - shieldTraceStart.Value) / ShieldTraceBeats) : 0;
        private bool shieldSpent;
        private bool awaitingSpawnShield;
        private Vector3 shieldFullScale;
        private Vector3 lastShieldShape = Vector3.one;
        private bool groupShielded;
        private Material originalShieldMaterial;
        private MaterialPropertyBlock shieldTint;
        public void SetGroupShielded(bool value)
        {
            groupShielded = value;
            if (shield != null) RefreshShield();
        }
        public bool IsCasting => castRemaining > 0;
        public bool Suspended { get; set; }
        public bool ShieldActive { get; private set; }
        public float CooldownRemaining => Mathf.Max(0, cooldown);

        internal void TryScheduleTutorialTimer()
        {
            // Basic green is passive. Special blue already traces on arrival.
            if (regularDeadline.HasValue || IsCasting || IsTransforming || currentColor != AbilityColor ||
                currentColor == EnemyColor.Green && !CanCastGreen ||
                currentColor == EnemyColor.Blue && (enemy.IsSpecial || ShieldActive || shieldSpent || IsTracingShield) ||
                !grid.Fleet.ClaimTutorialTimer(currentColor, enemy.IsSpecial, out var inheritedBeat)) return;

            AdvanceBeatClock(0);
            tutorialSpecial = enemy.IsSpecial;
            regularDeadline = cooldownBeat;
            // Casts already play their windup after cooldown. Other abilities warn before it ends.
            cooldownBeat = inheritedBeat.HasValue
                ? beatClock.InheritedTutorialDeadline(inheritedBeat.Value, UsesCast ? 0 : WarningBeats)
                : beatClock.TutorialDeadline(music);
            wasGreenCaster = CanCastGreen;
        }

        // Only an untriggered timer can pass to another member of the same fleet.
        internal void CancelTutorialTimer()
        {
            if (!regularDeadline.HasValue) return;
            grid.TutorialTimersDirty = true;
            AdvanceBeatClock(0);
            grid.Fleet.ReleaseTutorialTimer(currentColor, tutorialSpecial, beatClock.ToSharedBeat(cooldownBeat));
            cooldownBeat = regularDeadline.Value;
            regularDeadline = null;
        }

        internal void OnPromoted()
        {
            grid.TutorialTimersDirty = true;
            CancelTutorialTimer();
            if (grid.Model.PromoteImitation(enemy.Id))
            {
                ResetAbility();
                return;
            }
            if (enemy == null || AbilityColor != EnemyColor.Blue) return;
            awaitingSpawnShield = presentation.IsPhasing;
            ShieldActive = false;
            shieldTraceStart = null;
            shieldSpent = false;
            AdvanceBeatClock(0);
            if (!awaitingSpawnShield) StartShieldTrace(beatClock.Position);
            RefreshShield();
        }
        private bool wasGreenCaster;
        private bool greenTempoTriggered;
        public bool GreenTempoActive => greenTempoTriggered && enemy != null && enemy.IsSpecial && AbilityColor == EnemyColor.Green;
        private bool CanCastGreen => enemy != null && AbilityColor == EnemyColor.Green &&
            enemy.IsSpecial && !greenTempoTriggered;
        private bool UsesCast => enemy != null && (AbilityColor == EnemyColor.Green ||
            AbilityColor == EnemyColor.Purple || AbilityColor == EnemyColor.Orange);
        private float TriggerBeat => IsCasting ? castBeat : cooldownBeat + (UsesCast ? WarningBeats : 0);
        public bool Warning => (AbilityColor == EnemyColor.Purple && IsCasting) || enemy != null && !IsTransforming &&
            (AbilityColor != EnemyColor.Green || CanCastGreen) &&
            (AbilityColor != EnemyColor.Orange || IsCasting) &&
            (AbilityColor != EnemyColor.Blue || !ShieldActive && !shieldSpent && !awaitingSpawnShield && !IsTracingShield) &&
            beatClock.Reached(TriggerBeat - WarningBeats) && !beatClock.Reached(TriggerBeat);
        public Bounds ShieldBounds => new Bounds(enemy.HitBounds.center, enemy.HitBounds.size * 1.25f);
        public void BeginSpawnEffect(EnemyColor? effectColor = null, bool warp = false)
        {
            if (warp) presentation.PhaseIn(AbilityColor, effectColor);
            else presentation.GrowIn(AbilityColor);
            if (AbilityColor == EnemyColor.Blue)
            {
                ShieldActive = false;
                awaitingSpawnShield = true;
                shieldTraceStart = null;
                if (!enemy.IsSpecial) ScheduleCooldown();
            }
            RefreshShield();
        }

        public void Configure(GridEnemy owner, GameObject projectile, Sprite shieldSprite)
        {
            bool retainGreenTempo = enemy == owner && GreenTempoActive;
            enemy = owner;
            missilePrefab = projectile;
            body = enemy.Visuals.Body;
            grid = GetComponentInParent<EnemyGrid>();
            music = grid.GetComponent<GameplayMusicPlayer>();
            AdvanceBeatClock(0);
            presentation = GetComponent<EnemyPresentation>();
            if (presentation == null) presentation = gameObject.AddComponent<EnemyPresentation>();
            presentation.Configure(body);
            if (shield == null)
            {
                var visual = new GameObject("Shield", typeof(SpriteRenderer));
                visual.transform.SetParent(enemy.Visuals.Root, false);
                Shake.Bind(visual.transform, PaletteCategory.Shields);
                shield = visual.GetComponent<SpriteRenderer>();
                shield.sprite = shieldSprite;
                shield.sortingOrder = body.sortingOrder + 1;
                originalShieldMaterial = shield.sharedMaterial;
                shieldTint = new MaterialPropertyBlock();
            }
            ResetAbility();
            greenTempoTriggered = retainGreenTempo;
            if (GreenTempoActive) presentation.TempoUp();
        }

        private void CancelSummon()
        {
            if (summonPortal != null) summonPortal.Disperse();
            summonPortal = null;
            presentation?.SetSummonChannel(false, 0);
        }

        private void ResetAbility()
        {
            grid.TutorialTimersDirty = true;
            CancelTutorialTimer();
            CancelSummon();
            grid.GetComponent<EnemyRowSpawner>()?.ApplyAppearance(enemy);
            currentColor = AbilityColor;
            castRemaining = 0;
            imitationRemaining = 0;
            reversingImitation = false;
            presentation.Clear();
            ShieldActive = false;
            awaitingSpawnShield = false;
            shieldTraceStart = null;
            shieldSpent = false;
            greenTempoTriggered = false;
            ScheduleCooldown();
            wasGreenCaster = CanCastGreen;
            if (shield != null && shield.sprite != null)
                shieldFullScale = Vector3.one *
                    (Mathf.Max(body.sprite.bounds.size.x, body.sprite.bounds.size.y) * 1.25f / shield.sprite.bounds.size.x);
            if (currentColor == EnemyColor.Blue && enemy.IsSpecial) StartShieldTrace(beatClock.Position);
            RefreshVisuals();
        }

        private void ScheduleCooldown(bool noEffect = false)
        {
            regularDeadline = null;
            var range = CombatBalance.CooldownBeats(currentColor, grid.GetComponent<GameSession>()?.Progress.Level ?? 1,
                enemy.IsSpecial);
            float beats = Random.Range(Mathf.RoundToInt(range.x), Mathf.RoundToInt(range.y) + 1);
            if (noEffect) beats = Mathf.Max(1, Mathf.Round(beats * .5f));
            cooldownBeat = beatClock.AfterBeats(Mathf.RoundToInt(beats));
        }

        private bool UsesMusicClock => music != null &&
            (music.PreviewTime.HasValue || Application.isPlaying && music.Source.clip != null);

        private void AdvanceBeatClock(float seconds)
        {
            if (music == null) music = grid.GetComponent<GameplayMusicPlayer>();
            bool held = AbilityClockHeld;
            if (UsesMusicClock)
                beatClock.Advance(seconds, music.BeatPosition, music.Source.clip != null ? music.Source.clip.GetInstanceID() : 0, held);
            else beatClock.Advance(seconds, held: held);
        }

        private void Update() => Tick(Time.deltaTime);
        public void Tick(float seconds)
        {
            if (enemy == null || !isActiveAndEnabled) return;
            bool held = AbilityClockHeld;
            if ((Suspended || held) && !enemy.IsSpecial && !groupShielded && (ShieldActive || IsTracingShield) &&
                (GamePalette.FlickerActive(PaletteCategory.Shields) || lastShieldShape != ShieldShape())) RefreshShield();
            if (Suspended)
            {
                if (GamePalette.FlickerActive(PaletteCategory.Enemy) ||
                    presentation.HasAbilityEffects && (GamePalette.FlickerActive(PaletteCategory.Abilities) ||
                        presentation.AbilityShapeChanged))
                    presentation.RefreshColors(AbilityColor, !held && Warning ? 1 : 0);
                return;
            }
            float previousBeat = beatClock.Position;
            AdvanceBeatClock(seconds);
            if (held)
            {
                float arrivalRemaining = presentation.SpawnSecondsRemaining;
                presentation.Tick(seconds, AbilityColor, 0);
                if (AbilityColor == EnemyColor.Blue && awaitingSpawnShield && !presentation.IsPhasing)
                    TickShield(0, arrivalRemaining, previousBeat);
                return;
            }
            // The grid resolves each model revision once, before any ability reads its identity.
            grid.RefreshMimicCoverage();
            if (currentColor != AbilityColor)
            {
                ResetAbility();
                if (grid.Model.IsAttached(enemy.Id) && grid.Model.TryGetImitationTarget(enemy.Id, out var attachedHost))
                    presentation.SetHostAttachment(grid.View(attachedHost.Id), !grid.Model.IsSpecialImitation(enemy.Id));
            }
            if (CanCastGreen && !wasGreenCaster) ScheduleCooldown();
            wasGreenCaster = CanCastGreen;
            seconds = Mathf.Max(0, seconds);
            if (IsTransforming)
            {
                if (!reversingImitation && !grid.Model.TryGetImitationTarget(enemy.Id, out _))
                    BeginImitationReversal();
                if (reversingImitation)
                {
                    imitationRemaining = Mathf.Min(ImitationBeats,
                        imitationRemaining + Mathf.Max(0, beatClock.Position - previousBeat));
                    if (imitationRemaining >= ImitationBeats - .000001f)
                        ResetAbility();
                    else
                        presentation.SetImitationProgress(1 - imitationRemaining / ImitationBeats);
                    presentation.Tick(seconds, enemy.Color, 0);
                    return;
                }
                imitationRemaining = Mathf.Max(0, imitationEndBeat - beatClock.Position);
                presentation.SetImitationProgress(1 - imitationRemaining / ImitationBeats);
                presentation.Tick(seconds, AbilityColor, 0);
                if (imitationRemaining <= .000001f)
                {
                    grid.Model.CompleteImitation(enemy.Id);
                    ResetAbility();
                    presentation.SetHostAttachment(grid.View(grid.Model.TryGetImitationTarget(enemy.Id, out var host) ? host.Id : 0), !grid.Model.IsSpecialImitation(enemy.Id));
                    grid.RefreshSpecials();
                    grid.RefreshMimicCoverage();
                }
                return;
            }
            float spawnSeconds = presentation.SpawnSecondsRemaining;
            if (!CanCastGreen && AbilityColor == EnemyColor.Green) castRemaining = 0;
            if (summonPortal != null && !summonPortal.IsValid)
            {
                CancelSummon();
                castRemaining = 0;
                ScheduleCooldown(true);
            }
            if (IsCasting && AbilityColor == EnemyColor.Orange && orangeCastRevision != grid.Model.Revision)
            {
                orangeCastRevision = grid.Model.Revision;
                if (grid.Model.OrangeSwapTargets(enemy.Id).Count == 0)
                {
                    castRemaining = 0;
                    ScheduleCooldown(true);
                }
            }
            bool castSucceeded = false;
            if (IsCasting)
            {
                if (beatClock.Reached(castBeat))
                {
                    castRemaining = 0;
                    castSucceeded = CompleteCast();
                    ScheduleCooldown((AbilityColor == EnemyColor.Purple || AbilityColor == EnemyColor.Orange) && !castSucceeded);
                }
            }
            bool isRed = AbilityColor == EnemyColor.Red;
            bool firingRed = isRed && beatClock.Reached(cooldownBeat);
            bool aimingRed = isRed && enemy.IsSpecial && (Warning || firingRed);
            var player = aimingRed || firingRed ? grid.Player : null;
            var heading = Vector3.down;
            if (aimingRed && player != null && player.Survival.Alive && !player.Survival.ReplacementFalling)
            {
                var offset = player.transform.position - transform.position;
                offset.z = 0;
                if (offset.sqrMagnitude > .000001f) heading = offset.normalized;
            }
            presentation.AimRed(heading, aimingRed, seconds, aimingRed && cooldown <= 0);
            if (firingRed)
            {
                var missile = Instantiate(missilePrefab, transform.position + heading * 0.3f, Quaternion.identity);
                var projectile = missile.GetComponent<EnemyMissile>();
                if (enemy.IsSpecial) projectile.LaunchAimed(player, heading);
                else projectile.SetTarget(player);
                if (IsDisguised) projectile.SetTint(GamePalette.GetBaseColor(EnemyColor.Yellow));
                var flightSound = projectile.GetComponent<MissileFlightSound>();
                if (flightSound == null) flightSound = projectile.gameObject.AddComponent<MissileFlightSound>();
                flightSound.Configure(projectile, grid.GetComponent<SoundEffects>());
                enemy.Visuals.Fire(EffectColor);
                ScheduleCooldown();
            }
            else if (AbilityColor >= EnemyColor.Green && (AbilityColor != EnemyColor.Green || CanCastGreen) && beatClock.Reached(cooldownBeat) && !IsCasting)
            {
                ScheduleCooldown();
                if (AbilityColor == EnemyColor.Yellow)
                {
                    var targets = grid.Model.ImitationTargets(enemy.Id);
                    if (targets.Count > 0)
                    {
                        BeginImitation(grid.View(targets[Random.Range(0, targets.Count)].Id));
                        return;
                    }
                    ScheduleCooldown(true);
                }
                else if (AbilityColor == EnemyColor.Purple)
                {
                    if (!BeginSummoning()) ScheduleCooldown(true);
                }
                else if (AbilityColor == EnemyColor.Orange)
                {
                    if (grid.Model.OrangeSwapTargets(enemy.Id).Count == 0) ScheduleCooldown(true);
                    else
                    {
                        orangeCastRevision = grid.Model.Revision;
                        castRemaining = 1;
                        castBeat = beatClock.AfterBeats(1);
                    }
                }
                else { castRemaining = 1; castBeat = beatClock.AfterBeats(1); }
            }
            RefreshVisuals();
            if (GreenTempoActive) presentation.TempoUp();
            if (summonPortal != null && IsCasting)
            {
                float progress = Mathf.Clamp01(1 - (castBeat - beatClock.Position) / SummonPortal.WarpBeats);
                summonPortal.SetProgress(progress);
                presentation.SetSummonChannel(true, progress);
            }
            presentation.Tick(seconds, AbilityColor, Warning ? 1 : 0);
            if (AbilityColor == EnemyColor.Blue) TickShield(seconds, spawnSeconds, previousBeat);
        }

        private void StartShieldTrace(float startBeat)
        {
            if (enemy.IsSpecial && grid.Formation.FormationMoving)
            {
                awaitingSpawnShield = true;
                return;
            }
            regularDeadline = null;
            shieldTraceStart = startBeat;
            grid.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.ShieldPower);
        }

        internal void OnFormationLanded()
        {
            if (!isActiveAndEnabled || !awaitingSpawnShield || !enemy.IsSpecial || AbilityColor != EnemyColor.Blue || presentation.IsPhasing) return;
            AdvanceBeatClock(0);
            awaitingSpawnShield = false;
            StartShieldTrace(beatClock.Position);
            RefreshShield();
        }

        private void TickShield(float seconds, float spawnSeconds, float previousBeat)
        {
            float readyBeat = cooldownBeat;
            if (awaitingSpawnShield && !presentation.IsPhasing && (!enemy.IsSpecial || !grid.Formation.FormationMoving))
            {
                awaitingSpawnShield = false;
                float elapsed = Mathf.Max(0, seconds - spawnSeconds);
                float elapsedBeats = UsesMusicClock
                    ? music.BeatPosition - music.BeatPositionAtTime(music.PlaybackSeconds - elapsed)
                    : elapsed / AbilityBeatClock.DefaultBeatSeconds;
                float advancedBeats = Mathf.Max(0, beatClock.Position - previousBeat);
                float arrivalBeat = beatClock.Position - Mathf.Clamp(elapsedBeats, 0, advancedBeats);
                readyBeat = enemy.IsSpecial ? arrivalBeat : Mathf.Max(cooldownBeat, arrivalBeat);
            }
            if (!shieldSpent && !ShieldActive && !awaitingSpawnShield && !IsTracingShield && beatClock.Reached(readyBeat))
                StartShieldTrace(readyBeat);
            if (shieldTraceStart.HasValue && beatClock.Reached(shieldTraceStart.Value + ShieldTraceBeats))
            {
                shieldTraceStart = null;
                ShieldActive = true;
            }
            RefreshShield();
        }

        public bool BeginSummoning()
        {
            if (Suspended || AbilityClockHeld || !isActiveAndEnabled || AbilityColor != EnemyColor.Purple || IsCasting) return false;
            AdvanceBeatClock(0);
            summonPortal = grid.GetComponent<EnemyRowSpawner>()?.BeginSummon(enemy);
            if (summonPortal == null) return false;
            castRemaining = SummonPortal.WarpBeats;
            castBeat = beatClock.AfterBeats(SummonPortal.WarpBeats);
            presentation.SetSummonChannel(true, 0);
            return true;
        }

#if UNITY_EDITOR
        internal void PreviewActiveGreenTempo()
        {
            CompleteCast();
            if (GreenTempoActive) presentation.TempoUp();
        }
#endif

        private bool CompleteCast()
        {
            if (AbilityColor == EnemyColor.Green && CanCastGreen)
            {
                greenTempoTriggered = true;
                return false;
            }
            else if (AbilityColor == EnemyColor.Purple)
            {
                bool spawned = grid.GetComponent<EnemyRowSpawner>()?.CompleteSummon(summonPortal) != null;
                CancelSummon();
                return spawned;
            }
            else if (AbilityColor == EnemyColor.Orange) return grid.TryOrangeSwap(enemy.Id);
            return false;
        }

        public bool BeginImitation(GridEnemy target)
        {
            if (Suspended || AbilityClockHeld || !isActiveAndEnabled || enemy == null || enemy.Color != EnemyColor.Yellow ||
                target == null || IsTransforming || grid.Model.IsAttached(enemy.Id) || grid.View(target.Id) != target) return false;
            if (!grid.Model.BeginImitation(enemy.Id, target.Id, enemy.IsSpecial)) return false;
            if (enemy.IsSpecial)
            {
                ResetAbility();
                grid.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.YellowHide);
                grid.RefreshSpecials();
                return true;
            }
            AdvanceBeatClock(0);
            imitationRemaining = ImitationBeats;
            imitationEndBeat = beatClock.Position + ImitationBeats;
            presentation.BeginImitation(target, body.sprite);
            grid.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.YellowTransform);
            presentation.Tick(0, AbilityColor, 0);
            return true;
        }

        internal void RefreshIdentity() => ResetAbility();

        private void BeginImitationReversal()
        {
            reversingImitation = true;
            presentation.FreezeImitationTarget();
        }

        internal void OnHostKilled()
        {
            if (IsTransforming)
            {
                BeginImitationReversal();
                return;
            }
            if (greenTempoTriggered) presentation.TempoDown();
            ResetAbility();
            presentation.RevealDisguise();
            grid.GetComponent<SoundEffects>()?.PlayCue(SoundEffect.YellowReveal);
            presentation.Tick(0, enemy.Color, 0);
        }

        internal void OnDemoted()
        {
            if (greenTempoTriggered) presentation.TempoDown();
            ResetAbility();
        }

        public bool CanRevealDisguise(EnemyColor shotColor) => IsDisguised && shotColor == AbilityColor &&
            !(YellowBlueShield && ShieldActive);

        public bool RevealDisguise(EnemyColor shotColor) => CanRevealDisguise(shotColor) && grid.RevealImitation(enemy.Id);

        public bool Absorb(EnemyColor shotColor)
        {
            if (enemy == null || AbilityColor != EnemyColor.Blue || !ShieldActive || shotColor == EnemyColor.Blue || shotColor == enemy.Color) return false;
            if (enemy.IsSpecial) return true;
            ShieldActive = false;
            shieldSpent = true;
            shieldTraceStart = null;
            RefreshVisuals();
            return true;
        }

#if UNITY_EDITOR
        internal void RefreshPalette()
        {
            if (enemy == null || !isActiveAndEnabled) return;
            RefreshShield();
            presentation.RefreshColors(AbilityColor, !AbilityClockHeld && Warning ? 1 : 0);
        }
#endif

        private void RefreshVisuals()
        {
            RefreshShield();
            var tint = GamePalette.Get(AbilityColor);
            body.color = Warning ? Color.Lerp(tint, GamePalette.Tint(Color.white, PaletteCategory.Enemy), .65f) : tint;
        }
        private Vector3 ShieldShape()
        {
            var shape = GamePalette.SquashScale3(PaletteCategory.Shields);
            // The shield shares the enemy's beat pivot, but has its own category.
            if (enemy.Visuals.Root == enemy.transform) return shape;
            var inherited = GamePalette.SquashScale(PaletteCategory.Enemy);
            return new Vector3(shape.x / inherited.x, shape.y / inherited.y, 1);
        }

        private void RefreshShield()
        {
            shield.enabled = !groupShielded && !enemy.IsSpecial && AbilityColor == EnemyColor.Blue && ShieldActive;
            lastShieldShape = shield.enabled || IsTracingShield ? ShieldShape() : Vector3.one;
            shield.transform.localScale = Vector3.Scale(shieldFullScale, lastShieldShape);
            shield.color = ShieldTint;
            if (!enemy.IsSpecial && !groupShielded && IsTracingShield && ShieldTraceProgress > 0)
            {
                if (circleTrace == null)
                {
                    circleTrace = new ShieldTrace(enemy.Visuals.Root, originalShieldMaterial, shield.sortingOrder, "Circular shield trace");
                    const int segments = 64;
                    var circle = new Vector3[segments + 1];
                    for (int i = 0; i <= segments; i++)
                    {
                        float angle = i * (2 * Mathf.PI / segments);
                        circle[i] = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0);
                    }
                    circleTrace.SetPath(circle);
                }
                circleTrace.Draw(ShieldTraceProgress, GamePalette.StaticColor(EnemyColor.Blue, PaletteCategory.Shields),
                    shield.sprite.bounds.extents.x * shieldFullScale.x, lastShieldShape);
            }
            else circleTrace?.Draw(0, ShieldTint);
            shield.sharedMaterial = IsMimicking ? MimicAbilityVisuals.Material : originalShieldMaterial;
            if (IsMimicking)
            {
                shieldTint.SetColor("_Color", Color.white);
                MimicAbilityVisuals.Configure(shieldTint, this, shield.bounds.center, false);
                shield.SetPropertyBlock(shieldTint);
            }
            else shield.SetPropertyBlock(null);
        }
        private void OnDisable()
        {
            CancelSummon();
            if (grid != null && enemy != null) grid.Model.CancelImitation(enemy.Id);
            ShieldActive = false;
            awaitingSpawnShield = false;
            shieldTraceStart = null;
            if (shield != null) shield.enabled = false;
            circleTrace?.Draw(0, ShieldTint);
            if (body != null && enemy != null) body.color = GamePalette.Get(AbilityColor);
            castRemaining = 0;
            imitationRemaining = 0;
            reversingImitation = false;
            if (presentation != null) presentation.Clear();
        }
    }
}
