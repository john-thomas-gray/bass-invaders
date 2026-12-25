using UnityEngine;

namespace CandyCruisers
{
    // Presentation-only effects. Gameplay never depends on animation completion callbacks.
    [DefaultExecutionOrder(20)]
    public sealed class EnemyPresentation : MonoBehaviour
    {
        private SpriteRenderer body;
        private SpriteRenderer imitation;
        private LineRenderer tendril, portal;
        private const float TendrilWidth = .035f;
        private Vector2 abilityScale = Vector2.one;
        private Vector2 warpScale = Vector2.one;
        private float phaseRemaining, clock;
        public const float SpawnSeconds = .8f;
        private float phaseDuration = SpawnSeconds;
        public float SpawnSecondsRemaining => phaseRemaining;
        private GameplayMusicPlayer arrivalMusic;
        private AudioClip arrivalClip;
        private float arrivalEndSeconds, arrivalMusicSeconds;
        private EnemyColor phaseColor;
        private bool warpArrival;
        private bool growing;
        private bool beatLanding;
        private Vector3 restingBodyScale;
        public bool IsWarping => IsPhasing && warpArrival;
        public void GrowIn(EnemyColor color)
        {
            if (!growing) restingBodyScale = body.transform.localScale;
            growing = true;
            beatLanding = false;
            warpArrival = false;
            arrivalMusic = null;
            phaseDuration = SpawnSeconds;
            phaseRemaining = SpawnSeconds;
            Tick(0, color, 0);
        }
        public void SynchronizeArrival(GameplayMusicPlayer music, float finishSeconds, float duration = SpawnSeconds)
        {
            phaseDuration = Mathf.Max(.0001f, duration);
            beatLanding = true;
            arrivalMusic = music;
            arrivalClip = music.Source.clip;
            arrivalEndSeconds = finishSeconds;
            arrivalMusicSeconds = music.PlaybackSeconds;
            Tick(0, GetComponent<GridEnemy>().Color, 0);
        }
        private GridEnemy target;
        private Vector3 targetPosition;
        private float imitationRemaining;
        private Sprite oldSprite;
        private EnemyColor imitationColor;
        private float revealRemaining;
        private float movementPulseRemaining;
        private float movementPulseDuration = MovementPulseSeconds;
        public float MovementPulseDuration => movementPulseDuration;
        private GameplayMusicPlayer movementPulseMusic;
        private AudioClip movementPulseClip;
        private bool movementPulsePreview;
        private float movementPulseEndSeconds, movementPulseMusicSeconds;
        private bool tempoArrow, tempoMovementPulse;
        private EnemyGridFormation.FormationMotion descentPulse, descentCloak;
        private bool greenCloakActive, greenCloakPermanent, cloakAlphaApplied;
        private float greenCloakElapsed, greenCloakReturnDelay, greenCloakFadeSeconds, uncloakedBodyAlpha;
        private GameplayMusicPlayer greenCloakMusic;
        private AudioClip greenCloakClip;
        private bool greenCloakPreview;
        private float greenCloakStartSeconds, greenCloakMusicSeconds;
        public const float MovementPulseSeconds = .38f;
        private const float TempoTurnFraction = .3f;
        private Transform movementArrow;
        private float movementArrowWidth;
        private TextMesh tempoLabel;
        private MeshRenderer[] movementArrowLayers;
        private MaterialPropertyBlock movementArrowTint;
        private EnemyGridMovement arrowFleet;
        private int movementArrowDirection = 1, arrowFleetDirection = 1;
        private static Mesh movementArrowMesh, movementArrowGradientMesh;
        private static Color[] arrowBaseColors, arrowColors, animatedArrowColors;
        private static int arrowColorFrame = -1;
        private static bool arrowFlickering;
        private static Material movementArrowMaterial;
        public const float SummonFlashSeconds = .42f;
        private float summonFlashRemaining;
        private bool summonChannel;
        private float summonChannelProgress;
        public void SetSummonChannel(bool active, float progress)
        {
            if (active && summonGlow == null) SummonFlash();
            summonChannel = active;
            summonChannelProgress = progress;
            if (!active)
            {
                summonFlashRemaining = 0;
                if (summonGlow != null) summonGlow.enabled = summonCore.enabled = false;
            }
        }
        private LineRenderer summonGlow, summonCore;
        public void SummonFlash()
        {
            if (body == null) return;
            if (summonGlow == null)
            {
                summonGlow = Line("Purple summon flash glow", 33, .075f, worldSpace: false);
                summonCore = Line("Purple summon flash core", 33, .026f, worldSpace: false);
                summonCore.sortingOrder++;
            }
            summonFlashRemaining = SummonFlashSeconds;
            Tick(0, GetComponent<EnemyAbilities>()?.AbilityColor ?? GetComponent<GridEnemy>().Color, 0);
        }
        public void MovementPulse(int direction = 1, float? fallbackSecondsToNextBeat = null)
        {
            if (body == null) return;
            EnsureMovementArrow();
            descentPulse = null;
            movementArrowDirection = direction < 0 ? -1 : 1;
            arrowFleetDirection = arrowFleet != null ? arrowFleet.Direction : movementArrowDirection;
            var music = GetComponentInParent<GameplayMusicPlayer>();
            movementPulseMusic = music != null && music.BeatClockRunning ? music : null;
            movementPulseDuration = Mathf.Max(.0001f, fallbackSecondsToNextBeat ?? music?.BeatDuration ?? AbilityBeatClock.DefaultBeatSeconds);
            if (movementPulseMusic != null)
            {
                movementPulseClip = music.Source.clip;
                movementPulsePreview = music.PreviewTime.HasValue;
                movementPulseMusicSeconds = music.PlaybackSeconds;
                movementPulseEndSeconds = music.SecondsAtBeat(Mathf.Floor(music.BeatPosition) + 1);
                movementPulseDuration = Mathf.Max(.0001f, movementPulseEndSeconds - movementPulseMusicSeconds);
            }
            movementPulseRemaining = movementPulseDuration;
            tempoMovementPulse = tempoArrow;
            BeginGreenCloak(tempoArrow, movementPulseDuration);
            Tick(0, EnemyColor.Green, 0);
        }
        internal void BeginDescentPulse(EnemyGridFormation.FormationMotion motion)
        {
            if (body == null) return;
            EnsureMovementArrow();
            if (GetComponent<EnemyAbilities>()?.GreenTempoActive == true) TempoUp();
            descentPulse = motion;
            movementPulseMusic = null;
            var music = GetComponentInParent<GameplayMusicPlayer>();
            movementPulseDuration = Mathf.Max(.0001f, music != null ? music.SecondsForBeats(motion.Duration) :
                motion.Duration * AbilityBeatClock.DefaultBeatSeconds);
            movementPulseRemaining = movementPulseDuration * (1 - motion.Progress);
            tempoMovementPulse = tempoArrow;
            BeginGreenCloak(tempoArrow, movementPulseDuration);
            descentCloak = motion;
            greenCloakMusic = null;
            if (!tempoArrow)
            {
                // Restore the ordinary Green during the arrow's fade, by the landing frame.
                greenCloakReturnDelay = movementPulseDuration * (.8f / 1.45f);
                greenCloakFadeSeconds = movementPulseDuration - greenCloakReturnDelay;
            }
            Tick(0, EnemyColor.Green, 0);
        }
        public void TempoUp()
        {
            EnsureMovementArrow();
            if (!tempoArrow)
            {
                movementPulseMusic = null;
                tempoMovementPulse = false;
                movementPulseRemaining = movementPulseDuration = MovementPulseSeconds;
                BeginGreenCloak(true);
            }
            tempoArrow = true;
            PresentMovementArrow(EnemyColor.Green);
            ApplyGreenCloak(EnemyColor.Green);
        }

        public void TempoDown()
        {
            if (!tempoArrow || movementArrow == null || !movementArrowLayers[0].enabled) return;
            // The departing arrow lives independently of the destroyed enemy.
            var copy = Instantiate(movementArrow.gameObject, movementArrow.position, Quaternion.Euler(0, 0, -90));
            copy.name = "Green tempo down arrow";
            copy.transform.localScale = new Vector3(movementArrowWidth, movementArrowWidth, movementArrow.lossyScale.z);
            var copies = copy.GetComponentsInChildren<MeshRenderer>();
            for (int i = 0; i < movementArrowLayers.Length; i++)
            {
                movementArrowLayers[i].GetPropertyBlock(movementArrowTint);
                copies[i].SetPropertyBlock(movementArrowTint);
            }
            GreenTempoFall.Create(copy, GetComponentInParent<GameplayMusicPlayer>()?.BeatDuration ?? AbilityBeatClock.DefaultBeatSeconds);
        }

        private Quaternion restingRotation;
        private bool aimingApplied;

        public void AimRed(Vector3 direction, bool aiming, float seconds, bool firing = false)
        {
            if (body == null || !aiming && !aimingApplied) return;
            if (!aimingApplied) restingRotation = body.transform.localRotation;
            aimingApplied = true;
            float angle = aiming ? Vector3.SignedAngle(Vector3.down, direction, Vector3.forward) : 0;
            var desired = restingRotation * Quaternion.Euler(0, 0, angle);
            body.transform.localRotation = firing ? desired : Quaternion.RotateTowards(
                body.transform.localRotation, desired, 540f * Mathf.Max(0, seconds));
            if (!aiming && Quaternion.Angle(body.transform.localRotation, restingRotation) < .001f)
            { body.transform.localRotation = restingRotation; aimingApplied = false; }
        }
        private GridEnemy attachmentHost;
        private Material attachmentMaterial;
        private Material originalMaterial;
        public Material EffectMaterial => attachmentMaterial != null ? originalMaterial : TextureFlicker.SourceMaterial(body);
        public static Material StableEffectMaterial(SpriteRenderer source) =>
            source.GetComponentInParent<EnemyPresentation>()?.EffectMaterial ?? TextureFlicker.SourceMaterial(source);
        public bool HalfHostColor => attachmentHost != null;
        public Vector2 HostSide { get; private set; }
        public int HostMask { get; private set; }
        public void SetHostAttachment(GridEnemy host, bool half)
        {
            if (!half || host == null) return;
            attachmentHost = host;
            originalMaterial = TextureFlicker.SourceMaterial(body);
            attachmentMaterial = new Material(Resources.Load<Shader>("YellowAttachment"));
            body.sharedMaterial = attachmentMaterial;
            PresentHostAttachment();
        }
        private void PresentHostAttachment()
        {
            if (attachmentHost == null || attachmentMaterial == null) return;
            var owner = GetComponent<GridEnemy>();
            HostMask = GetComponentInParent<EnemyGrid>().Model.HostCoverage(owner.Id);
            HostSide = (HostMask & 1) != 0 ? Vector2.left : (HostMask & 2) != 0 ? Vector2.right :
                (HostMask & 4) != 0 ? Vector2.up : Vector2.down;
            attachmentMaterial.SetVector("_HostSides", new Vector4((HostMask & 1) != 0 ? 1 : 0,
                (HostMask & 2) != 0 ? 1 : 0, (HostMask & 4) != 0 ? 1 : 0, (HostMask & 8) != 0 ? 1 : 0));
            attachmentMaterial.SetVector("_SpriteCenter", body.sprite.bounds.center);
            attachmentMaterial.SetColor("_HostColor", body.color);
            attachmentMaterial.SetColor("_YellowColor", GamePalette.Get(EnemyColor.Yellow));
        }
        private void ClearHostAttachment()
        {
            attachmentHost = null;
            HostMask = 0;
            HostSide = Vector2.zero;
            if (attachmentMaterial == null) return;
            body.sharedMaterial = originalMaterial;
            if (Application.isPlaying) Destroy(attachmentMaterial); else DestroyImmediate(attachmentMaterial);
            attachmentMaterial = null;
        }
        public void BeginImitation(GridEnemy neighbor, Sprite previousSprite)
        {
            target = neighbor;
            targetPosition = neighbor.transform.position;
            oldSprite = previousSprite;
            imitationRemaining = EnemyAbilities.DefaultImitationSeconds;
            imitationColor = GetComponentInParent<EnemyGrid>().Model.CopiedColor(GetComponent<GridEnemy>().Id) ?? neighbor.Color;
            body.sprite = previousSprite;
        }
        public void SetImitationProgress(float progress)
        {
            imitationRemaining = EnemyAbilities.DefaultImitationSeconds * (1 - Mathf.Clamp01(progress));
        }
        public void FreezeImitationTarget() => target = null;

        public void RevealDisguise() => revealRemaining = .5f;
        public void RefreshSpriteFrame(float beatPosition)
        {
            if (imitation != null)
                imitation.sprite = EnemyBeatSprites.FrameAt(imitation.sprite, beatPosition);
        }
        public void Configure(SpriteRenderer renderer)
        {
            body = renderer;
            if (tendril != null) return;
            restingBodyScale = body.transform.localScale;
            tendril = Line("Assimilation tendril", 17, TendrilWidth);
            portal = Line("Summoning rift", 33, .045f, category: PaletteCategory.Warp);
            var overlay = new GameObject("Imitation overlay", typeof(SpriteRenderer));
            overlay.transform.SetParent(GetComponent<GridEnemy>().Visuals.Root, false);
            imitation = overlay.GetComponent<SpriteRenderer>();
            imitation.sortingOrder = body.sortingOrder + 2;
            imitation.enabled = false;
        }
        private LineRenderer Line(string name, int count, float width, bool worldSpace = true,
            PaletteCategory category = PaletteCategory.Abilities)
        {
            var child = new GameObject(name, typeof(LineRenderer));
            child.transform.SetParent(GetComponent<GridEnemy>().Visuals.Root, false);
            var line = child.GetComponent<LineRenderer>();
            line.sharedMaterial = EffectMaterial;
            line.useWorldSpace = worldSpace;
            line.positionCount = count;
            line.startWidth = line.endWidth = width;
            line.sortingOrder = body.sortingOrder + 3;
            line.numCapVertices = 3;
            line.enabled = false;
            Shake.Bind(child.transform, category);
            return line;
        }
        public bool IsPhasing => phaseRemaining > 0;
        public float SpawnOpacity => 1 - phaseRemaining / phaseDuration;
        public void PhaseIn(EnemyColor color, EnemyColor? effectColor = null)
        {
            if (growing) body.transform.localScale = restingBodyScale;
            growing = false;
            beatLanding = false;
            restingBodyScale = body.transform.localScale;
            warpArrival = true;
            phaseColor = effectColor ?? color;
            arrivalMusic = null;
            phaseDuration = SpawnSeconds;
            phaseRemaining = SpawnSeconds;
            Tick(0, color, 0);
        }
        public void Tick(float seconds, EnemyColor color, float warning)
        {
            if (body == null) return;
            RestoreCloakAlpha();
            TickGreenCloak(seconds);
            clock += seconds;
            if (arrivalMusic != null && arrivalMusic.TryAdvancePlayback(arrivalClip, ref arrivalMusicSeconds, out _))
            {
                phaseRemaining = Mathf.Clamp(arrivalEndSeconds - arrivalMusicSeconds, 0, phaseDuration);
            }
            else
            {
                // Track changes and seeks fall back to the remaining visual time without stalling.
                arrivalMusic = null;
                phaseRemaining = Mathf.Max(0, phaseRemaining - Mathf.Max(0, seconds));
            }
            if (phaseRemaining <= 0) arrivalMusic = null;
            revealRemaining = Mathf.Max(0, revealRemaining - seconds);
            TickMovementPulse(seconds);
            summonFlashRemaining = Mathf.Max(0, summonFlashRemaining - seconds);
            Present(color, warning, false);
        }

        private bool AbilityShapeChanged => abilityScale != GamePalette.SquashScale(PaletteCategory.Abilities);
        private bool WarpShapeChanged => warpScale != GamePalette.SquashScale(PaletteCategory.Warp);
        internal bool NeedsEffectRefresh =>
            IsWarping && (GamePalette.FlickerActive(PaletteCategory.Warp) || WarpShapeChanged) ||
            (imitationRemaining > 0 || summonChannel || summonFlashRemaining > 0) &&
            (GamePalette.FlickerActive(PaletteCategory.Abilities) || AbilityShapeChanged);

        // Repaint suspended actors without advancing their timers.
        internal void RefreshColors(EnemyColor color, float warning)
        {
            if (body == null) return;
            RestoreCloakAlpha();
            Present(color, warning, true);
        }

        private void Present(EnemyColor color, float warning, bool colorsOnly)
        {
            float assimilation = 1 - imitationRemaining / EnemyAbilities.DefaultImitationSeconds;
            var baseTint = GamePalette.StaticColor(color, PaletteCategory.Enemy);
            var tint = baseTint;
            if (warning > 0)
            {
                var brilliant = color == EnemyColor.Purple ? new Color(1, .3f, 1) :
                    color == EnemyColor.Green ? new Color(.65f, 1, .75f) : Color.white;
                var music = GetComponentInParent<GameplayMusicPlayer>();
                float pulsePhase = music != null && music.InGameplayRun ? music.BeatPosition * Mathf.PI * 4 : clock * 28;
                tint = Color.Lerp(tint, GamePalette.StaticTint(brilliant, PaletteCategory.Enemy),
                    warning * (.6f + .4f * Mathf.Cos(pulsePhase)));
            }
            if (color == EnemyColor.Green && movementPulseRemaining > 0)
                tint = Color.Lerp(tint, GamePalette.StaticTint(new Color(.85f, 1, .9f), PaletteCategory.Enemy),
                    Mathf.Min(1, movementPulseRemaining * 8));
            if (!colorsOnly) PresentMovementArrow(color);
            bool keepShape = colorsOnly && !AbilityShapeChanged;
            abilityScale = GamePalette.SquashScale(PaletteCategory.Abilities);
            PresentSummonFlash(color, keepShape, ref tint);
            if (phaseRemaining > 0) tint.a *= SpawnOpacity;
            if (growing && !colorsOnly)
            {
                float t = SpawnOpacity - 1;
                float scale = beatLanding ? Mathf.Pow(SpawnOpacity, 3) : 1 + 2.2f * t * t * t + 1.2f * t * t;
                body.transform.localScale = restingBodyScale * Mathf.Max(0, scale);
                if (phaseRemaining <= 0) { body.transform.localScale = restingBodyScale; growing = false; }
            }
            portal.enabled = phaseRemaining > 0 && warpArrival;
            if (portal.enabled)
            {
                Color riftColor = GamePalette.Tint(Color.Lerp(GamePalette.GetBaseColor(phaseColor), Color.white, .25f),
                    PaletteCategory.Warp);
                riftColor.a *= Mathf.Min(1, phaseRemaining * 3);
                portal.startColor = portal.endColor = riftColor;
                if (!colorsOnly || WarpShapeChanged) UpdatePortalShape();
            }
            tendril.enabled = imitationRemaining > 0;
            imitation.enabled = imitationRemaining > 0;
            if (imitationRemaining > 0)
            {
                Color destination = GamePalette.StaticColor(imitationColor, PaletteCategory.Enemy);
                Color yellow = GamePalette.StaticColor(EnemyColor.Yellow, PaletteCategory.Enemy);
                tint = Color.Lerp(yellow, destination, assimilation);
                yellow.a *= 1 - assimilation;
                imitation.color = GamePalette.ApplyFlicker(yellow, PaletteCategory.Enemy);
                tendril.startColor = GamePalette.Get(EnemyColor.Yellow, PaletteCategory.Abilities);
                tendril.endColor = GamePalette.Get(imitationColor, PaletteCategory.Abilities);
                if (!keepShape) UpdateImitationShape(assimilation);
            }
            if (revealRemaining > 0)
                tint = Color.Lerp(GamePalette.StaticColor(EnemyColor.Yellow, PaletteCategory.Enemy),
                    GamePalette.StaticTint(Color.white, PaletteCategory.Enemy),
                    .5f + .5f * Mathf.Cos((.5f - revealRemaining) * Mathf.PI * 12));
            // Apply the pulse to the finished blend. Ordinary enemies share the cached animated swatch.
            body.color = tint.Equals(baseTint) ? GamePalette.Get(color) : GamePalette.ApplyFlicker(tint, PaletteCategory.Enemy);
            ApplyGreenCloak(color);
            PresentHostAttachment();
        }

        private void UpdatePortalShape()
        {
            warpScale = GamePalette.SquashScale(PaletteCategory.Warp);
            for (int i = 0; i < portal.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / (portal.positionCount - 1);
                float radius = .36f + .045f * Mathf.Sin(i * 7 + clock * 36);
                portal.SetPosition(i, transform.position + new Vector3(Mathf.Cos(angle) * radius * .7f * warpScale.x,
                    Mathf.Sin(angle) * radius * warpScale.y, 0));
            }
        }

        private void UpdateImitationShape(float assimilation)
        {
            imitation.sprite = oldSprite;
            float size = body.sprite.bounds.size.x / imitation.sprite.bounds.size.x;
            imitation.transform.localScale = Vector3.one * size;
            if (target != null && target.isActiveAndEnabled) targetPosition = target.transform.position;
            Vector3 delta = targetPosition - transform.position;
            Vector3 side = Vector3.Cross(delta.normalized, Vector3.forward);
            tendril.startWidth = tendril.endWidth = TendrilWidth * abilityScale.x;
            float reach = Mathf.Min(1, assimilation * 4);
            for (int i = 0; i < tendril.positionCount; i++)
            {
                float t = (float)i / (tendril.positionCount - 1);
                float ripple = Mathf.Sin(t * 24 - assimilation * EnemyAbilities.DefaultImitationSeconds * 9) *
                    Mathf.Sin(t * Mathf.PI) * .06f * reach;
                tendril.SetPosition(i, transform.position + delta * t * reach + side * (ripple * abilityScale.y));
            }
        }

        internal static void RefreshArrowPalette()
        {
            if (movementArrowGradientMesh == null) return;
            for (int v = 0; v < arrowColors.Length; v++)
                arrowColors[v] = GamePalette.StaticTint(arrowBaseColors[v], PaletteCategory.Abilities);
            AnimateArrowPalette(true);
        }

        // Every rising and falling arrow shares this mesh. Update its gradient at most once per frame.
        internal static void AnimateArrowPalette(bool force = false)
        {
            if (movementArrowGradientMesh == null || (!force && arrowColorFrame == Time.frameCount)) return;
            arrowColorFrame = Time.frameCount;
            bool active = GamePalette.FlickerActive(PaletteCategory.Abilities);
            if (!force && !active && !arrowFlickering) return;
            arrowFlickering = active;
            if (!active) { movementArrowGradientMesh.colors = arrowColors; return; }
            for (int v = 0; v < arrowColors.Length; v++)
                animatedArrowColors[v] = GamePalette.ApplyFlicker(arrowColors[v], PaletteCategory.Abilities);
            movementArrowGradientMesh.colors = animatedArrowColors;
        }

        internal static Color ArrowLayerTint(int layer, float opacity)
        {
            // The rim and core are already colored by their vertices or the copied ability shader.
            var tint = layer == 0 ? GamePalette.Tint(new Color(.13f, .12f, .12f), PaletteCategory.Abilities) :
                layer == 2 ? GamePalette.Tint(Color.white, PaletteCategory.Abilities) : Color.white;
            // The two gradient layers already carry the palette alpha on their vertices.
            tint.a *= opacity;
            return tint;
        }

        private void EnsureMovementArrow()
        {
            if (movementArrow != null) return;
            if (movementArrowMesh == null)
            {
                movementArrowMesh = new Mesh { name = "Green rhythm arrow" };
                // Chamfered dance-pad silhouette. Authored upward, then rotated to
                // the right so movement, tempo-up and tempo-down share one graphic.
                var outline = new[] {
                    new Vector2(-.5f, -.06f), new Vector2(-.5f, .06f),
                    new Vector2(-.016f, .5f), new Vector2(.016f, .5f),
                    new Vector2(.5f, .06f), new Vector2(.5f, -.06f),
                    new Vector2(.4f, -.16f), new Vector2(.25f, -.16f),
                    new Vector2(.17f, -.08f), new Vector2(.17f, -.35f),
                    new Vector2(.03f, -.5f), new Vector2(-.03f, -.5f),
                    new Vector2(-.17f, -.35f), new Vector2(-.17f, -.08f),
                    new Vector2(-.25f, -.16f), new Vector2(-.4f, -.16f)
                };
                var vertices = new Vector3[outline.Length];
                var colors = new Color[outline.Length];
                for (int i = 0; i < outline.Length; i++)
                {
                    vertices[i] = new Vector3(outline[i].y, -outline[i].x);
                    colors[i] = Color.white;
                }
                movementArrowMesh.vertices = vertices;
                movementArrowMesh.triangles = TriangulateArrow(vertices);
                movementArrowMesh.colors = colors;
                movementArrowMesh.RecalculateBounds();
            }
            if (movementArrowMaterial == null)
                movementArrowMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Green rhythm arrow" };
            movementArrow = new GameObject("Green movement arrow").transform;
            movementArrow.SetParent(GetComponent<GridEnemy>().Visuals.Root, false);
            Shake.Bind(movementArrow, PaletteCategory.Abilities);
            arrowFleet = GetComponentInParent<EnemyGridMovement>();
            movementArrowTint = new MaterialPropertyBlock();
            movementArrowLayers = new MeshRenderer[4];
            string[] names = { "outline", "green rim", "white inset", "green core" };
            float[] scales = { 1.12f, 1, .78f, .53f };
            for (int i = 0; i < movementArrowLayers.Length; i++)
            {
                var child = new GameObject("Green arrow " + names[i], typeof(MeshFilter), typeof(MeshRenderer));
                child.transform.SetParent(movementArrow, false);
                child.transform.localScale = Vector3.one * scales[i];
                child.GetComponent<MeshFilter>().sharedMesh = movementArrowMesh;
                if (i == 1 || i == 3)
                {
                    if (movementArrowGradientMesh == null)
                    {
                        movementArrowGradientMesh = Instantiate(movementArrowMesh);
                        movementArrowGradientMesh.MarkDynamic();
                        var vertices = movementArrowGradientMesh.vertices;
                        arrowBaseColors = new Color[vertices.Length];
                        arrowColors = new Color[vertices.Length];
                        animatedArrowColors = new Color[vertices.Length];
                        for (int v = 0; v < vertices.Length; v++)
                            arrowBaseColors[v] = Color.Lerp(new Color(.1f, 1, .45f), new Color(.08f, .48f, .15f), vertices[v].x + .5f);
                        RefreshArrowPalette();
                    }
                    child.GetComponent<MeshFilter>().sharedMesh = movementArrowGradientMesh;
                }
                var renderer = movementArrowLayers[i] = child.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = movementArrowMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sortingLayerID = body.sortingLayerID;
                renderer.sortingOrder = body.sortingOrder + 4 + i;
                renderer.enabled = false;
            }
        }

        private static int[] TriangulateArrow(Vector3[] vertices)
        {
            var remaining = new System.Collections.Generic.List<int>();
            var triangles = new System.Collections.Generic.List<int>();
            // The outline is clockwise. Clip convex ears, excluding concave notches.
            for (int i = 0; i < vertices.Length; i++) remaining.Add(i);
            while (remaining.Count > 2)
            {
                bool clipped = false;
                for (int i = 0; i < remaining.Count; i++)
                {
                    int a = remaining[(i + remaining.Count - 1) % remaining.Count];
                    int b = remaining[i], c = remaining[(i + 1) % remaining.Count];
                    if (Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[b]).z >= 0) continue;
                    bool contains = false;
                    foreach (int v in remaining)
                    {
                        if (v == a || v == b || v == c) continue;
                        if (Vector3.Cross(vertices[b] - vertices[a], vertices[v] - vertices[a]).z <= 0 &&
                            Vector3.Cross(vertices[c] - vertices[b], vertices[v] - vertices[b]).z <= 0 &&
                            Vector3.Cross(vertices[a] - vertices[c], vertices[v] - vertices[c]).z <= 0)
                        { contains = true; break; }
                    }
                    if (contains) continue;
                    triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    remaining.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) throw new System.InvalidOperationException("Invalid rhythm arrow outline");
            }
            return triangles.ToArray();
        }

        private void RefreshMovementArrowDirection(float tempoTurn)
        {
            // Follow a reversal during the pulse while retaining explicit preview directions.
            if (arrowFleet != null && arrowFleet.Direction != arrowFleetDirection)
                movementArrowDirection = arrowFleetDirection = arrowFleet.Direction;
            float direction = descentPulse != null ? -90 : movementArrowDirection < 0 ? 180 : 0;
            movementArrow.rotation = Quaternion.Euler(0, 0, tempoArrow ? Mathf.Lerp(90, direction, tempoTurn) : direction);
        }

        private void BeginGreenCloak(bool permanent, float? secondsToNextBeat = null)
        {
            RestoreCloakAlpha();
            descentCloak = null;
            greenCloakActive = true;
            greenCloakPermanent = permanent;
            greenCloakElapsed = 0;
            var music = GetComponentInParent<GameplayMusicPlayer>();
            float beat = music != null ? music.BeatDuration : AbilityBeatClock.DefaultBeatSeconds;
            greenCloakFadeSeconds = Mathf.Max(.001f, beat);
            greenCloakMusic = music != null && music.BeatClockRunning ? music : null;
            greenCloakReturnDelay = secondsToNextBeat ?? beat;
            if (greenCloakMusic == null) return;
            greenCloakClip = music.Source.clip;
            greenCloakPreview = music.PreviewTime.HasValue;
            greenCloakStartSeconds = greenCloakMusicSeconds = music.PlaybackSeconds;
        }

        private void TickGreenCloak(float seconds)
        {
            if (!greenCloakActive) return;
            if (descentCloak != null)
            {
                greenCloakElapsed = descentCloak.Progress * movementPulseDuration;
                if (!descentCloak.Active) descentCloak = null;
            }
            else if (greenCloakMusic != null)
            {
                float now = greenCloakMusic.PlaybackSeconds;
                if (greenCloakMusic.Source.clip == greenCloakClip &&
                    greenCloakMusic.PreviewTime.HasValue == greenCloakPreview && now >= greenCloakMusicSeconds - .05f)
                {
                    greenCloakMusicSeconds = Mathf.Max(greenCloakMusicSeconds, now);
                    greenCloakElapsed = greenCloakMusicSeconds - greenCloakStartSeconds;
                }
                else greenCloakMusic = null;
            }
            if (greenCloakMusic == null && descentCloak == null) greenCloakElapsed += Mathf.Max(0, seconds);
            if (!greenCloakPermanent && greenCloakElapsed + .00001f >= greenCloakReturnDelay + greenCloakFadeSeconds)
            {
                greenCloakActive = false;
                greenCloakMusic = null;
            }
        }

        private void RestoreCloakAlpha()
        {
            if (!cloakAlphaApplied || body == null) return;
            var tint = body.color;
            tint.a = uncloakedBodyAlpha;
            body.color = tint;
            cloakAlphaApplied = false;
        }

        private void ApplyGreenCloak(EnemyColor color)
        {
            RestoreCloakAlpha();
            if (color != EnemyColor.Green)
            {
                greenCloakActive = false;
                greenCloakMusic = null;
            }
            if (!greenCloakActive || body == null) return;
            var tint = body.color;
            uncloakedBodyAlpha = tint.a;
            tint.a *= greenCloakPermanent ? 0 : Mathf.SmoothStep(0, 1,
                (greenCloakElapsed - greenCloakReturnDelay) / greenCloakFadeSeconds);
            body.color = tint;
            cloakAlphaApplied = true;
        }

        private void TickMovementPulse(float seconds)
        {
            if (descentPulse != null)
            {
                movementPulseRemaining = movementPulseDuration * (1 - descentPulse.Progress);
                if (!descentPulse.Active) descentPulse = null;
                return;
            }
            if (movementPulseMusic != null)
            {
                float now = movementPulseMusic.PlaybackSeconds;
                if (movementPulseMusic.Source.clip == movementPulseClip &&
                    movementPulseMusic.PreviewTime.HasValue == movementPulsePreview && now >= movementPulseMusicSeconds - .05f)
                {
                    // Use soundtrack position, including pauses and tempo changes. A late
                    // movement frame shortens the pulse instead of moving its ending off beat.
                    movementPulseMusicSeconds = Mathf.Max(movementPulseMusicSeconds, now);
                    movementPulseRemaining = Mathf.Clamp(movementPulseEndSeconds - movementPulseMusicSeconds, 0, movementPulseDuration);
                    return;
                }
                // A changed track or a backwards seek finishes on the remaining local time.
                movementPulseMusic = null;
            }
            movementPulseRemaining = Mathf.Max(0, movementPulseRemaining - Mathf.Max(0, seconds));
        }

        private void LateUpdate()
        {
            if (descentPulse != null)
                Tick(0, GetComponent<EnemyAbilities>()?.AbilityColor ?? GetComponent<GridEnemy>().Color, 0);
            RestoreCloakAlpha();
            TickGreenCloak(0);
            // Resolve placement after fleet movement and the actor's beat-scale animation.
            if (movementArrow != null && (movementPulseRemaining > 0 || tempoArrow))
            {
                TickMovementPulse(0);
                PresentMovementArrow(GetComponent<EnemyAbilities>()?.AbilityColor ?? GetComponent<GridEnemy>().Color);
            }
            if (body != null) ApplyGreenCloak(GetComponent<EnemyAbilities>()?.AbilityColor ?? GetComponent<GridEnemy>().Color);
        }

        private float BodySizeBeforeSquash()
        {
            // The category controls the effect independently of the actor's beat and spawn animation.
            var inherited = GamePalette.SquashScale(PaletteCategory.Enemy);
            var size = body.bounds.size;
            return Mathf.Max(size.x / inherited.x, size.y / inherited.y);
        }

        private void PresentMovementArrow(EnemyColor color)
        {
            if (movementArrow == null) return;
            bool active = color == EnemyColor.Green && (movementPulseRemaining > 0 || tempoArrow);
            foreach (var renderer in movementArrowLayers) renderer.enabled = active;
            if (tempoLabel != null) tempoLabel.gameObject.SetActive(active && tempoArrow);
            if (color != EnemyColor.Green) return;
            float progress = Mathf.Clamp01(1 - movementPulseRemaining / movementPulseDuration);
            float tempoTurn = tempoMovementPulse
                ? Mathf.SmoothStep(0, 1, Mathf.Min(progress, 1 - progress) / TempoTurnFraction)
                : 0;
            RefreshMovementArrowDirection(tempoTurn);
            float growthProgress = tempoMovementPulse
                ? Mathf.InverseLerp(TempoTurnFraction, 1 - TempoTurnFraction, progress)
                : progress;
            float sizeRatio = Mathf.Lerp(.3f, 1.75f, growthProgress);
            float fade = 1 - Mathf.SmoothStep(0, 1, (sizeRatio - 1.1f) / .65f);
            float enemySize = BodySizeBeforeSquash();
            // Include the outer outline when measuring the regular arrow's percentage.
            float width = enemySize * sizeRatio / 1.12f;
            if (tempoArrow)
            {
                float beatScale = GetComponent<GridEnemy>().Visuals.BeatScale;
                // Clamp the resting size before applying the same beat scale as the enemy.
                float tempoWidth = Mathf.Min(Mathf.Clamp(enemySize / beatScale * 1.8f, 1.05f, 1.35f),
                    (GetComponentInParent<EnemyGrid>()?.Spacing ?? .75f) * .78f);
                tempoWidth *= beatScale * (1 + .12f * Mathf.Sin(progress * Mathf.PI));
                width = Mathf.Lerp(tempoWidth, width, tempoTurn);
                fade = Mathf.Lerp(1, fade, tempoTurn);
            }
            var parentScale = movementArrow.parent.lossyScale;
            if (!Mathf.Approximately(parentScale.x, parentScale.y))
            {
                // Vertical arrows exchange axes under a nonuniformly scaled parent.
                var rotation = movementArrow.localRotation;
                parentScale.x = movementArrow.parent.TransformVector(rotation * Vector3.right).magnitude;
                parentScale.y = movementArrow.parent.TransformVector(rotation * Vector3.up).magnitude;
            }
            movementArrowWidth = width;
            var shape = GamePalette.SquashScale(PaletteCategory.Abilities);
            movementArrow.localScale = new Vector3(width * shape.x / Mathf.Max(.001f, Mathf.Abs(parentScale.x)),
                width * shape.y / Mathf.Max(.001f, Mathf.Abs(parentScale.y)), 1);
            movementArrow.position = body.bounds.center;
            if (tempoArrow) PresentTempoLabel(width, 1 - tempoTurn);
            if (active) AnimateArrowPalette();
            var ability = GetComponent<EnemyAbilities>();
            for (int i = 0; i < movementArrowLayers.Length; i++)
            {
                movementArrowTint.SetColor("_Color", ArrowLayerTint(i, fade));
                bool copiedColorLayer = (i == 1 || i == 3) && ability != null && ability.IsMimicking;
                movementArrowLayers[i].sharedMaterial = copiedColorLayer ? MimicAbilityVisuals.Material : movementArrowMaterial;
                if (copiedColorLayer) MimicAbilityVisuals.Configure(movementArrowTint, ability, body.bounds.center, true);
                movementArrowLayers[i].SetPropertyBlock(movementArrowTint);
            }
        }

        private void PresentTempoLabel(float arrowWidth, float opacity)
        {
            if (tempoLabel == null)
            {
                tempoLabel = new GameObject("Green arrow TEMPO", typeof(TextMesh)).GetComponent<TextMesh>();
                tempoLabel.transform.SetParent(GetComponent<GridEnemy>().Visuals.Root, false);
                Shake.Bind(tempoLabel.transform, PaletteCategory.Text);
                tempoLabel.text = "TEMPO";
                tempoLabel.font = Resources.Load<Font>("Fonts/Bungee-Regular");
                tempoLabel.fontSize = 64;
                tempoLabel.characterSize = 1;
                tempoLabel.anchor = TextAnchor.MiddleCenter;
                tempoLabel.alignment = TextAlignment.Center;
                var renderer = tempoLabel.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = tempoLabel.font.material;
                renderer.sortingLayerID = body.sortingLayerID;
                renderer.sortingOrder = body.sortingOrder + 8;
            }
            tempoLabel.gameObject.SetActive(true);
            tempoLabel.color = GamePalette.Tint(new Color(1, 1, 1, opacity), PaletteCategory.Text);
            // Keep the caption upright and centered across the arrow's bottom third.
            tempoLabel.transform.rotation = Quaternion.identity;
            tempoLabel.transform.localScale = Vector3.one;
            var bounds = tempoLabel.GetComponent<MeshRenderer>().bounds;
            float scale = arrowWidth * .92f / Mathf.Max(.001f, bounds.size.x);
            var shape = GamePalette.SquashScale3(PaletteCategory.Text);
            var inherited = GamePalette.SquashScale(PaletteCategory.Enemy);
            shape.y *= inherited.x / inherited.y;
            tempoLabel.transform.localScale = shape * scale;
            tempoLabel.transform.position = movementArrow.position + Vector3.down * (arrowWidth * .34f);
        }

        private void PresentSummonFlash(EnemyColor color, bool colorsOnly, ref Color bodyTint)
        {
            if (summonGlow == null) return;
            bool active = color == EnemyColor.Purple && (summonChannel || summonFlashRemaining > 0);
            summonGlow.enabled = summonCore.enabled = active;
            if (!active) return;
            float age = summonChannel ? Mathf.Repeat(summonChannelProgress * 3, 1) * SummonFlashSeconds : SummonFlashSeconds - summonFlashRemaining;
            // A brief white hold makes the source readable before the violet afterglow fades.
            float flash = 1 - Mathf.Clamp01((age - .08f) / (SummonFlashSeconds - .08f));
            bool yellow = GetComponent<EnemyAbilities>()?.IsDisguised == true;
            var original = yellow ? GamePalette.GetBaseColor(EnemyColor.Yellow) : new Color(1, .15f, 1);
            var glow = GamePalette.Tint(original, PaletteCategory.Abilities);
            var core = GamePalette.Tint(yellow ? Color.Lerp(original, Color.white, .65f) : new Color(1, .9f, 1),
                PaletteCategory.Abilities);
            var highlight = yellow ? Color.Lerp(original, Color.white, .12f) : Color.white;
            bodyTint = Color.Lerp(bodyTint, GamePalette.StaticTint(highlight, PaletteCategory.Enemy), flash);
            glow.a *= flash * .9f; core.a *= flash;
            summonGlow.startColor = summonGlow.endColor = glow;
            summonCore.startColor = summonCore.endColor = core;
            if (colorsOnly) return;
            float radius = BodySizeBeforeSquash() * .5f *
                Mathf.Lerp(1.15f, 1.8f, age / SummonFlashSeconds);
            for (int i = 0; i < summonGlow.positionCount; i++)
            {
                float angle = i * Mathf.PI * 2 / (summonGlow.positionCount - 1);
                float flicker = 1 + .07f * Mathf.Sin(i * 7 + age * 50);
                Vector3 point = summonGlow.transform.InverseTransformPoint(body.bounds.center +
                    new Vector3(Mathf.Cos(angle) * abilityScale.x, Mathf.Sin(angle) * abilityScale.y) * (radius * flicker));
                summonGlow.SetPosition(i, point);
                summonCore.SetPosition(i, point);
            }
        }

        public void Clear()
        {
            summonChannel = false;
            ClearHostAttachment();
            RestoreCloakAlpha();
            greenCloakActive = greenCloakPermanent = false;
            greenCloakMusic = null;
            descentCloak = descentPulse = null;
            if (growing && body != null) body.transform.localScale = restingBodyScale;
            growing = false;
            tempoArrow = tempoMovementPulse = false;
            if (tempoLabel != null) tempoLabel.gameObject.SetActive(false);
            movementPulseMusic = null;
            if (aimingApplied && body != null) body.transform.localRotation = restingRotation;
            aimingApplied = false;
            phaseRemaining = imitationRemaining = revealRemaining = movementPulseRemaining = summonFlashRemaining = 0;
            target = null;
            if (tendril == null) return;
            tendril.enabled = portal.enabled = imitation.enabled = false;
            if (movementArrowLayers != null)
                foreach (var renderer in movementArrowLayers) renderer.enabled = false;
            if (summonGlow != null) summonGlow.enabled = summonCore.enabled = false;
        }
        private void OnDisable() => Clear();
    }
}
