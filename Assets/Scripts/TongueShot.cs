using UnityEngine;

namespace CandyCruisers
{
    [RequireComponent(typeof(LineRenderer))]
    public sealed class TongueShot : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float extendSpeed = 14f;
        [SerializeField, Min(0.1f)] private float retractSpeed = 20f;
        [SerializeField, Min(0), Tooltip("Extra reach after a normal shot catches an enemy.")]
        private float hitPushDistance = .25f;
        [SerializeField, Min(.01f), Tooltip("Seconds spent pushing the caught enemy before pulling it back.")]
        private float hitPushSeconds = .06f;
        [SerializeField, Range(0, .5f), Tooltip("Delay in following horizontal player movement during a normal return. Increases from zero at the mouth to this many seconds at the bulb.")]
        private float returnFollowDelay = .12f;
        [SerializeField, Range(0, .4f), Tooltip("Extra shaft wiggle on missed returns, or while a caught return trails behind a moving player.")]
        private float returnMovementWiggle = .1f;
        private readonly TongueReturnTrail returnTrail = new TongueReturnTrail();
        private Vector3 visualTip;

        public void CopyReturnSettingsFrom(TongueShot source)
        {
            if (source == null || source == this) return;
            returnFollowDelay = source.returnFollowDelay;
            returnMovementWiggle = source.returnMovementWiggle;
        }
        // The .17-unit gutter between .58-unit enemies needs at least .085 on each side.
        // Collision width is independent of the larger magic artwork.
        public const float NormalHitRadius = .1f;
        public const float MagicHitRadius = NormalHitRadius;
        private readonly System.Collections.Generic.HashSet<int> magicHitRows = new System.Collections.Generic.HashSet<int>();
        public const float TipBulbWidthMultiplier = 2.2f;
        private LineRenderer line;
        private SpriteRenderer tipBulb;
        private static Sprite tipBulbSprite;
        private float travel;
        private float maximumLength;
        private bool useLiveLength;
        private float retractionStartLength;
        private bool contactedEnemy;
        public const float BulbImpactSeconds = .12f;
        public const float BulbImpactHeight = .55f;
        private float bulbImpactAge = BulbImpactSeconds;
        private PresentationCue pulledEnemy;
        private Vector3 pullOffset;
        private float pendingContactLength;
        private bool pullingEnemy, pushingEnemy;
        public bool PullingEnemy => pullingEnemy;
        public Transform PulledEnemy => pulledEnemy != null ? pulledEnemy.transform : null;
        private double waveSeconds;
        private AnimationCurve restingWidth, stretchedWidth;
        private readonly Keyframe[] tensionKeys = new Keyframe[4];
        private bool tapered;
        internal TongueWiggle WiggleOverride { get; set; }
        private float widthScale, returnPreviewWidthScale;
        private float deflectedRetractSpeed;
        private bool magicMissReturn;
        private Color? celebrationColor;
        private readonly Gradient celebrationGradient = new Gradient();
        private readonly GradientColorKey[] solidKeys = new GradientColorKey[2];
        public const float ShieldShockSeconds = 60f / GameplayMusicPlayer.DefaultBeatsPerMinute;
        private const float GlowWidth = .15f, CoreWidth = .045f;
        private float shockAge, shockDuration;
        private LineRenderer shockGlow, shockCore;
        private readonly GradientColorKey[] shockKeys = new GradientColorKey[4];
        public bool ShockActive => Active && shockAge < shockDuration;
        public float ShockProgress => shockDuration > 0 ? Mathf.Clamp01(shockAge / shockDuration) : 1;
        public float ShockDuration => shockDuration;
        public event System.Action ShieldShockArrived;
        private EnemyColor? returnPreviewColor;
        private bool returnPreviewMagic;
        private float returnPreviewElapsed, returnPreviewDuration;
        private float returnPreviewStartDistance;
        public const float ReturnColorCompletionFraction = .75f;
        private static readonly EnemyColor[] Rainbow = {
            EnemyColor.Red, EnemyColor.Yellow, EnemyColor.Green, EnemyColor.Blue, EnemyColor.Purple };
        // Store untinted stops so a retarget or Inspector edit can be rendered independently for the player and shot.
        private readonly Color[] returnPreviewFrom = new Color[Rainbow.Length];
        private bool returnStartsRainbow;
        private readonly Gradient returnPreviewBlend = new Gradient();
        private readonly GradientColorKey[] returnPreviewKeys = new GradientColorKey[Rainbow.Length];
        private readonly GradientAlphaKey[] previewAlpha = {
            new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) };
        public float ReturnPreviewProgress => returnPreviewDuration > 0 ?
            Mathf.Clamp01(returnPreviewElapsed / returnPreviewDuration) : 1;
        public float TongueReturnColorProgress
        {
            get
            {
                if (!Active || !returnPreviewColor.HasValue) return 1;
                if (!Retracting) return 0;
                float fadeDistance = retractionStartLength * ReturnColorCompletionFraction - returnPreviewStartDistance;
                if (fadeDistance <= .00001f) return 1;
                float retracted = Mathf.Max(0, retractionStartLength - Length);
                return Mathf.Clamp01((retracted - returnPreviewStartDistance) / fadeDistance);
            }
        }
        public bool ReturnPreviewFading => returnPreviewColor.HasValue && ReturnPreviewProgress < 1;
        public Color PlayerReturnColor(Color magicColor, PaletteCategory category = PaletteCategory.Original)
        {
            // Retain the player's beat-driven magic colors while sharing the tongue's fade.
            Color from = IsMagic ? magicColor : returnPreviewFrom[0];
            Color to = returnPreviewMagic ? magicColor : GamePalette.GetBaseColor(returnPreviewColor ?? ShotColor);
            return GamePalette.Tint(Color.Lerp(from, to, TongueReturnColorProgress), category);
        }
        public bool IsDeflected => Active && deflectedRetractSpeed > 0;
        // legacy-v1 Tongue.cs: maxSpeed 20, speedFactor = -0.25 + 0.01 * level.
        public static float DeflectedReturnSpeed(int level) => 20f * Mathf.Max(.01f, .25f - .01f * Mathf.Max(1, level));
        public bool Active { get; private set; }
        public bool LastCompletionCancelled { get; private set; }
        public bool HitRegularShield { get; private set; }
        public bool RevealedYellow { get; private set; }
        public bool Retracting => Active && travel >= maximumLength;
        // During a freeze, preview a shorter limit without advancing the simulation.
        // Once the shot turns, keep the actual point of contact for the entire return.
        private float ExtensionLimit => useLiveLength && !Retracting ? GamePalette.TongueMaxLength : maximumLength;
        public float Length => Active ? (Retracting ? Mathf.Max(0, 2 * maximumLength - travel) : Mathf.Min(travel, ExtensionLimit)) : 0;
        public float ReturnSpeed => deflectedRetractSpeed > 0 ? deflectedRetractSpeed : retractSpeed * (IsMagic && !magicMissReturn ? 4 : 1);
        internal float NormalShotSeconds => GamePalette.TongueMaxLength * (1 / extendSpeed + 1 / retractSpeed);
        public float RemainingReturnSeconds => !Active ? 0 :
            Mathf.Max(0, Retracting ? 2 * maximumLength - travel : ExtensionLimit) / Mathf.Max(.0001f, ReturnSpeed);
        public EnemyColor ShotColor { get; private set; }
        public bool IsMagic { get; private set; }
        public int MagicMultiplier { get; private set; }
        public event System.Action ExtensionStarted;
        public event System.Action RetractionStarted;
        public event System.Action MotionUpdated;
        public event System.Action Finished;
        public event System.Action EnemyDelivered;
        public event System.Action Deflected;
        public SpriteRenderer TipBulb => tipBulb;

        private void Awake()
        {
            Shake.Bind(transform, PaletteCategory.PlayerShot);
            line = GetComponent<LineRenderer>();
            line.enabled = false;
            EnsureTipBulb();
        }

        private void EnsureTipBulb()
        {
            if (tipBulb != null) return;
            var existing = transform.Find("Tongue tip bulb");
            var bulbObject = existing != null ? existing.gameObject : new GameObject("Tongue tip bulb");
            bulbObject.transform.SetParent(transform, false);
            tipBulb = bulbObject.GetComponent<SpriteRenderer>();
            if (tipBulb == null) tipBulb = bulbObject.AddComponent<SpriteRenderer>();
            tipBulb.sprite = TipBulbSprite;
            tipBulb.sharedMaterial = line.sharedMaterial;
            tipBulb.sortingLayerID = line.sortingLayerID;
            tipBulb.sortingOrder = line.sortingOrder + 1;
            tipBulb.enabled = false;
        }

        private static Sprite TipBulbSprite
        {
            get
            {
                if (tipBulbSprite != null) return tipBulbSprite;
                const int size = 64;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Tongue tip bulb", wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
                };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float radius = new Vector2((x + .5f) / size * 2 - 1,
                        (y + .5f) / size * 2 - 1).magnitude;
                    float alpha = Mathf.Clamp01((1 - radius) * size * .5f);
                    texture.SetPixel(x, y, new Color(1, 1, 1, alpha));
                }
                texture.Apply(false, true);
                tipBulbSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size,
                    0, SpriteMeshType.FullRect);
                tipBulbSprite.name = texture.name;
                tipBulbSprite.hideFlags = HideFlags.HideAndDontSave;
                return tipBulbSprite;
            }
        }

        public bool TryFire(EnemyColor color, bool magic = false) =>
            StartShot(color, GamePalette.TongueMaxLength, magic, true);

        // Explicitly sized shots retain the caller's reach throughout the flight.
        public bool TryFire(EnemyColor color, float length, bool magic = false) =>
            StartShot(color, length, magic, false);

        private bool StartShot(EnemyColor color, float length, bool magic, bool liveLength)
        {
            if (Active || length <= 0) return false;
            if (line == null) line = GetComponent<LineRenderer>();
            restingWidth ??= line.widthCurve;
            useLiveLength = liveLength;
            widthScale = magic ? 1.2f : 1;
            ShotColor = color;
            IsMagic = magic;
            MagicMultiplier = 0;
            magicMissReturn = false;
            celebrationColor = null;
            magicHitRows.Clear();
            deflectedRetractSpeed = 0;
            ResetShock();
            returnPreviewColor = null;
            returnPreviewDuration = 0;
            returnPreviewStartDistance = 0;
            maximumLength = length;
            retractionStartLength = 0;
            contactedEnemy = false;
            bulbImpactAge = BulbImpactSeconds;
            waveSeconds = 0;
            returnTrail.Reset(transform.position.x);
            travel = 0;
            Active = true;
            LastCompletionCancelled = false;
            HitRegularShield = false;
            RevealedYellow = false;
            returnStartsRainbow = magic;
            returnPreviewMagic = false;
            for (int i = 0; i < Rainbow.Length; i++)
                returnPreviewFrom[i] = GamePalette.GetBaseColor(magic ? Rainbow[i] : color);
            RefreshReturnPreview();
            Draw();
            ExtensionStarted?.Invoke();
            return true;
        }

        public bool SetReturnColor(EnemyColor color, bool magic)
        {
            if (!Active || returnPreviewColor == color && returnPreviewMagic == magic) return false;
            float remainingFade = ReturnPreviewFading ? returnPreviewDuration - returnPreviewElapsed : 0;
            float progress = TongueReturnColorProgress;
            if (returnPreviewColor.HasValue && progress > 0)
            {
                for (int i = 0; i < Rainbow.Length; i++) returnPreviewFrom[i] = ReturnStop(i, progress);
                returnStartsRainbow = returnPreviewMagic || returnStartsRainbow && progress < 1;
            }
            returnPreviewWidthScale = widthScale;
            returnPreviewColor = color;
            returnPreviewMagic = magic;
            // Retarget smoothly from the current tint, keeping the 75%-retracted deadline.
            returnPreviewStartDistance = Retracting ? Mathf.Max(0, retractionStartLength - Length) : 0;
            var music = GetComponentInParent<PlayerMovement>()?.Music;
            returnPreviewDuration = Mathf.Max(.0001f, remainingFade > 0 ? remainingFade :
                music != null ? music.SecondsForBeats(1) : AbilityBeatClock.DefaultBeatSeconds);
            returnPreviewElapsed = 0;
            RefreshReturnPreview();
            return true;
        }

        private Color ReturnStop(int index, float progress)
        {
            if (progress <= 0) return returnPreviewFrom[index];
            var key = returnPreviewMagic ? Rainbow[index] : returnPreviewColor.Value;
            return Color.Lerp(returnPreviewFrom[index], GamePalette.GetBaseColor(key), progress);
        }

        internal void RefreshPalette(Color? celebration = null)
        {
            if (!Active) return;
            if (celebration.HasValue) celebrationColor = celebration;
            RefreshReturnPreview();
            ApplyShotShape();
            if (ShockActive) DrawShock();
            // A tint change does not move the shot or emit a motion event.
            if (tipBulb != null) tipBulb.color = line.colorGradient.Evaluate(1);
        }

        public void SetCelebrationColor(Color? color)
        {
            celebrationColor = color;
            if (!Active) return;
            RefreshReturnPreview();
            Draw();
        }

        // Unity stores gradient opacity separately from the color stops.
        private void SetGradient(Gradient gradient, GradientColorKey[] keys)
        {
            previewAlpha[0].alpha = previewAlpha[1].alpha = keys[0].color.a;
            gradient.SetKeys(keys, previewAlpha);
            line.colorGradient = gradient;
        }

        private void ApplyCelebrationColor()
        {
            if (!celebrationColor.HasValue) return;
            solidKeys[0] = new GradientColorKey(celebrationColor.Value, 0);
            solidKeys[1] = new GradientColorKey(celebrationColor.Value, 1);
            SetGradient(celebrationGradient, solidKeys);
        }

        private void RefreshReturnPreview()
        {
            float progress = returnPreviewColor.HasValue ? TongueReturnColorProgress : 0;
            if (magicMissReturn && returnPreviewColor.HasValue)
                widthScale = Mathf.Lerp(returnPreviewWidthScale, 1, progress);
            if (celebrationColor.HasValue) { ApplyCelebrationColor(); return; }
            if (IsDeflected)
            {
                if (!ShockActive) line.startColor = line.endColor = GamePalette.Tint(Color.gray, PaletteCategory.PlayerShot);
                return;
            }
            bool rainbow = returnStartsRainbow && progress < 1 || returnPreviewMagic && progress > 0;
            var keys = rainbow ? returnPreviewKeys : solidKeys;
            for (int i = 0; i < keys.Length; i++)
            {
                var color = GamePalette.Tint(ReturnStop(i, progress), PaletteCategory.PlayerShot);
                keys[i] = new GradientColorKey(color, i / (float)(keys.Length - 1));
            }
            SetGradient(returnPreviewBlend, keys);
        }

        public void Tick(float seconds, EnemyGrid grid = null)
        {
            if (seconds <= 0) return;
            // The accent preview retains its independent one-beat fade from firing.
            if (ReturnPreviewFading) returnPreviewElapsed += seconds;
            if (!Active) return;
            returnTrail.Advance(seconds, transform.position.x);
            bulbImpactAge = Mathf.Min(BulbImpactSeconds, bulbImpactAge + seconds);
            waveSeconds += seconds;
            bool wasRetracting = Retracting;
            bool wasPushing = pushingEnemy;
            if (!wasRetracting && useLiveLength && !wasPushing)
            {
                maximumLength = GamePalette.TongueMaxLength;
                travel = Mathf.Min(travel, maximumLength);
            }
            float extensionRate = extendSpeed * (IsMagic ? 4 : 1);
            if (grid != null && grid.Fleet.Count == 0 && !Retracting && !wasPushing)
            {
                maximumLength = Mathf.Max(.0001f, Length);
                travel = maximumLength;
            }
            if (!Retracting && !wasPushing)
            {
                float remaining = (maximumLength - travel) / extensionRate;
                float extending = Mathf.Min(seconds, remaining);
                float nextLength = travel + extending * extensionRate;
                if (IsMagic && grid != null)
                {
                    // Pierce successive rows, but never directly hit both sides of a gutter.
                    // Keep the selected rows across frames; chain clears still propagate normally.
                    bool clearedFleet = false;
                    while (grid.Combat.FindMatchingHit(transform.position, travel, nextLength,
                        ShotColor, MagicHitRadius, out int magicId, out float magicHitLength, true, magicHitRows))
                    {
                        RegisterEnemyContact();
                        magicHitRows.Add(grid.View(magicId).Row);
                        MagicMultiplier += grid.Combat.ClearMagicChain(magicId, MagicMultiplier);
                        if (!Active) return;
                        if (grid.Fleet.Count == 0)
                        {
                            seconds -= (magicHitLength - travel) / extensionRate;
                            maximumLength = Mathf.Max(.0001f, magicHitLength);
                            travel = maximumLength;
                            clearedFleet = true;
                            break;
                        }
                    }
                    if (!clearedFleet)
                    {
                        travel = nextLength;
                        seconds -= extending;
                    }
                }
                else
                {
                    bool stopped = false;
                    // Reveals do not stop extension; keep sweeping for a real matching enemy.
                    while (grid != null && grid.Combat.FindMatchingHit(transform.position, travel, nextLength,
                        ShotColor, NormalHitRadius, out int id, out float hitLength))
                    {
                        pendingContactLength = hitLength;
                        var result = grid.Combat.ResolveTongueHit(id, ShotColor, rootDefeat: CaptureEnemy);
                        if (!Active) return;
                        if (result == EnemyGridCombat.TongueHitResult.PassThrough) continue;
                        RegisterEnemyContact();
                        RevealedYellow |= result == EnemyGridCombat.TongueHitResult.Revealed;
                        if (result == EnemyGridCombat.TongueHitResult.Revealed) continue;
                        HitRegularShield = result == EnemyGridCombat.TongueHitResult.ShieldAbsorbed;
                        seconds -= (hitLength - travel) / extensionRate;
                        if (result == EnemyGridCombat.TongueHitResult.Deflected)
                        {
                            deflectedRetractSpeed = DeflectedReturnSpeed(grid.GetComponent<GameSession>()?.Progress.Level ?? 1);
                            BeginShock(hitLength, grid.GetComponent<GameplayMusicPlayer>());
                            Deflected?.Invoke();
                        }
                        if (!Active) return;
                        TurnAtContact(hitLength);
                        stopped = true;
                        break;
                    }
                    if (!stopped)
                    {
                        travel = nextLength;
                        seconds -= extending;
                    }
                }
            }
            if (pushingEnemy)
            {
                float speed = hitPushDistance / Mathf.Max(.01f, hitPushSeconds);
                float push = Mathf.Min(seconds, (maximumLength - travel) / speed);
                travel += push * speed;
                seconds -= push;
                if (travel >= maximumLength - .000001f) { travel = maximumLength; pushingEnemy = false; }
            }
            if (!wasRetracting && Retracting)
            {
                // Capture the actual turning-point length, including early hits and fleet clears.
                retractionStartLength = Length;
                magicMissReturn = IsMagic && magicHitRows.Count == 0;
                RetractionStarted?.Invoke();
                if (magicMissReturn) SetReturnColor(returnPreviewColor ?? ShotColor, false);
            }
            if (!Active) return;
            float returnRate = ReturnSpeed;
            AdvanceShock(seconds);
            if (seconds > 0 && Retracting) travel += seconds * returnRate;
            RefreshReturnPreview();
            if (travel >= 2 * maximumLength)
            {
                LastCompletionCancelled = false;
                ReleaseEnemy(true);
                Active = false;
                Finished?.Invoke();
            }
            Draw();
        }

        private void BeginShock(float length, GameplayMusicPlayer music)
        {
            shockAge = 0;
            float beat = music != null ? music.SecondsForBeats(1) : ShieldShockSeconds;
            shockDuration = Mathf.Min(Mathf.Max(.0001f, beat), Mathf.Max(.0001f, length / ReturnSpeed));
            if (shockGlow == null) shockGlow = CreateShockLine("Shield shock glow", GlowWidth, 1);
            if (shockCore == null) shockCore = CreateShockLine("Shield shock core", CoreWidth, 2);
        }

        private void RegisterEnemyContact()
        {
            contactedEnemy = true;
            bulbImpactAge = 0;
        }

        private void TurnAtContact(float hitLength)
        {
            pushingEnemy = pullingEnemy && hitPushDistance > 0;
            maximumLength = Mathf.Max(.0001f, hitLength + (pushingEnemy ? hitPushDistance : 0));
            travel = Mathf.Max(.0001f, hitLength);
            if (pullingEnemy) useLiveLength = false;
        }

        // Isolated previews sweep a visual target, then use the gameplay push and pull.
        // No grid clear, scoring, color-clear particles or player combat callbacks are involved.
        public PresentationCue TickPreview(float seconds, SpriteRenderer target, EnemyContactSettings settings)
        {
            if (seconds > 0 && Active && !IsMagic && !Retracting && !pullingEnemy && target != null && target.enabled)
            {
                var bounds = target.bounds;
                float nextLength = Mathf.Min(ExtensionLimit, travel + extendSpeed * seconds);
                float near = bounds.min.y - transform.position.y;
                float far = bounds.max.y - transform.position.y;
                if (transform.position.x + NormalHitRadius >= bounds.min.x &&
                    transform.position.x - NormalHitRadius <= bounds.max.x && far >= travel && near <= nextLength)
                {
                    float hitLength = Mathf.Max(travel, near);
                    float extending = Mathf.Clamp((hitLength - travel) / extendSpeed, 0, seconds);
                    // Stop just before contact so an enemy at maximum reach cannot turn the shot twice.
                    if (extending > 0) Tick(Mathf.Max(0, extending - .000001f));
                    pendingContactLength = hitLength;
                    var cue = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, target, ShotColor, 1);
                    cue.enabled = false;
                    CaptureEnemy(cue, settings);
                    var burst = cue.GetComponentInChildren<EnemyDeathBurst>();
                    if (burst != null) burst.enabled = false;
                    target.enabled = false;
                    RegisterEnemyContact();
                    TurnAtContact(hitLength);
                    Tick(Mathf.Max(0, seconds - extending));
                    Draw();
                    return cue;
                }
            }
            Tick(seconds);
            return null;
        }

        private void CaptureEnemy(PresentationCue cue) => CaptureEnemy(cue, null);

        private void CaptureEnemy(PresentationCue cue, EnemyContactSettings settings)
        {
            pullingEnemy = true;
            pulledEnemy = cue;
            if (cue == null) return;
            pullOffset = transform.InverseTransformPoint(cue.transform.position) - Vector3.up * pendingContactLength;
            cue.transform.SetParent(transform, true);
            cue.HoldForTongue(settings);
        }

        private void OnDestroy() => ReleaseEnemy(false);

        private void MovePulledEnemy()
        {
            if (!pullingEnemy || pulledEnemy == null) return;
            float offsetScale = Retracting && retractionStartLength > 0 ? Mathf.Clamp01(Length / retractionStartLength) : 1;
            pulledEnemy.transform.localPosition = visualTip + pullOffset * offsetScale;
        }

        private void ReleaseEnemy(bool delivered)
        {
            bool arrived = delivered && pullingEnemy;
            if (pulledEnemy != null)
            {
                if (delivered)
                {
                    pulledEnemy.transform.localPosition = Vector3.zero;
                    pulledEnemy.ReleaseFromTongue();
                }
                else pulledEnemy.Finish();
            }
            pulledEnemy = null;
            pullingEnemy = pushingEnemy = false;
            if (arrived) EnemyDelivered?.Invoke();
        }
        private LineRenderer CreateShockLine(string name, float width, int order)
        {
            var child = new GameObject(name, typeof(LineRenderer));
            child.transform.SetParent(transform, false);
            var renderer = child.GetComponent<LineRenderer>();
            renderer.sharedMaterial = line.sharedMaterial;
            renderer.useWorldSpace = false;
            renderer.positionCount = 11;
            renderer.startWidth = renderer.endWidth = width;
            renderer.sortingLayerID = line.sortingLayerID;
            renderer.sortingOrder = line.sortingOrder + order;
            renderer.numCapVertices = 3;
            renderer.enabled = false;
            return renderer;
        }
        private void AdvanceShock(float seconds)
        {
            if (!ShockActive) return;
            shockAge = Mathf.Min(shockDuration, shockAge + Mathf.Max(0, seconds));
            if (shockAge >= shockDuration)
            {
                line.startColor = line.endColor = GamePalette.Tint(Color.gray, PaletteCategory.PlayerShot);
                ShieldShockArrived?.Invoke();
            }
        }
        private void DrawShock()
        {
            if (shockGlow == null || shockCore == null) return;
            bool visible = ShockActive && !celebrationColor.HasValue;
            shockGlow.enabled = shockCore.enabled = visible;
            if (!visible) return;
            shockGlow.startColor = shockGlow.endColor = GamePalette.Tint(new Color(.2f, .65f, 1, .85f), PaletteCategory.PlayerShot);
            shockCore.startColor = shockCore.endColor = GamePalette.Tint(new Color(.88f, .97f, 1), PaletteCategory.PlayerShot);
            float front = Mathf.Clamp01(1 - ShockProgress);
            var shot = GamePalette.Get(ShotColor, PaletteCategory.PlayerShot);
            shockKeys[0] = new GradientColorKey(shot, 0);
            shockKeys[1] = new GradientColorKey(shot, Mathf.Max(0, front - .015f));
            var gray = GamePalette.Tint(Color.gray, PaletteCategory.PlayerShot);
            shockKeys[2] = new GradientColorKey(gray, Mathf.Min(1, front + .015f));
            shockKeys[3] = new GradientColorKey(gray, 1);
            SetGradient(returnPreviewBlend, shockKeys);
            float head = Length * (1 - ShockProgress);
            float tail = Mathf.Min(Length, head + .8f);
            for (int i = 0; i < 11; i++)
            {
                float t = i / 10f;
                float zigzag = i == 0 || i == 10 ? 0 : (i % 2 == 0 ? 1 : -1) *
                    (.035f + .025f * Mathf.Sin(i * 7 + ShockProgress * 40));
                float along = Length > 0 ? Mathf.Clamp01(Mathf.Lerp(head, tail, t) / Length) * (line.positionCount - 1) : 0;
                int vertex = Mathf.FloorToInt(along);
                var point = Vector3.Lerp(line.GetPosition(vertex), line.GetPosition(Mathf.Min(vertex + 1, line.positionCount - 1)), along - vertex);
                point += new Vector3(zigzag, 0, -.01f);
                shockGlow.SetPosition(i, point); shockCore.SetPosition(i, point);
            }
        }
        private void ResetShock()
        {
            shockAge = shockDuration = 0;
            if (shockGlow != null) shockGlow.enabled = false;
            if (shockCore != null) shockCore.enabled = false;
        }

        private void LateUpdate()
        {
            if (!Active) return;
            // Input moves the player after combat ticks. Redraw against the final mouth position.
            if (Time.timeScale != 0) { Draw(); return; }
            waveSeconds += Time.unscaledDeltaTime;
            ApplyShotShape();
        }

        private WiggleSettings CurrentWiggle(out double seconds)
        {
            if (WiggleOverride != null) return WiggleOverride.Settings(out seconds);
            var settings = GamePalette.ShotWiggle(out bool linked);
            seconds = linked ? Time.unscaledTimeAsDouble : waveSeconds;
            return settings;
        }

        // Stretch the middle of the shaft while preserving both authored attachment widths.
        // A width curve is sampled at the line vertices, including on a straight return.
        private void SetTension(float start, float end, float stretch)
        {
            if (stretch <= 0)
            {
                if (tapered) line.widthCurve = restingWidth;
                tapered = false;
                line.startWidth = start;
                line.endWidth = end;
                return;
            }
            var factor = SquashStretchSettings.ScaleForHeight(1 + stretch).x;
            float multiplier = line.widthMultiplier;
            if (multiplier == 0) return;
            start /= multiplier;
            end /= multiplier;
            tensionKeys[0] = new Keyframe(0, start);
            tensionKeys[1] = new Keyframe(.18f, Mathf.SmoothStep(start, end, .18f) * factor);
            tensionKeys[2] = new Keyframe(.82f, Mathf.SmoothStep(start, end, .82f) * factor);
            tensionKeys[3] = new Keyframe(1, end);
            stretchedWidth ??= new AnimationCurve();
            stretchedWidth.keys = tensionKeys;
            line.widthCurve = stretchedWidth;
            tapered = true;
        }

        private void ApplyShotShape()
        {
            float length = Length;
            if (Active) returnTrail.Record(transform.position.x);
            var settings = CurrentWiggle(out double seconds);
            float wave = 0, stretch = 0;
            if (Active && settings != null)
            {
                float returnSeconds = Retracting ? (retractionStartLength - length) / ReturnSpeed : 0;
                settings.Sample(length / ExtensionLimit, contactedEnemy, Retracting, returnSeconds, out wave, out stretch);
                if (IsMagic) wave *= 2f;
                // Avoid folding a full-size wave over itself as it first leaves the mouth.
                wave = Mathf.Min(wave, length * .45f / Mathf.Max(.25f, settings.frequency));
            }
            float phase = wave > 0 ? settings.Phase(seconds) : 0;
            float delay = Retracting && !IsMagic ? Mathf.Clamp(returnFollowDelay, 0, .5f) : 0;
            float followFade = delay > 0 ? Mathf.SmoothStep(0, 1, length / Mathf.Max(.001f, ReturnSpeed * delay)) : 0;
            float movementWave = Mathf.Min(Mathf.Clamp(returnMovementWiggle, 0, .4f),
                Mathf.Abs(returnTrail.Offset(delay)) * .3f) * followFade;
            if (Retracting && !IsMagic && !contactedEnemy)
                movementWave = Mathf.Max(movementWave, Mathf.Min(Mathf.Clamp(returnMovementWiggle, 0, .4f),
                    length * .45f / Mathf.Max(.25f, settings?.frequency ?? WiggleSettings.DefaultFrequency)));
            float movementPhase = settings != null ? settings.Phase(returnTrail.Seconds) : 0;
            int count = IsMagic || Active && returnPreviewMagic || ShockActive || wave > 0 || stretch > 0 || delay > 0 || movementWave > 0 ? 33 : 2;
            line.positionCount = count;
            float x = 0;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / (count - 1);
                x = wave > 0 ? wave * settings.Offset(t, phase) : 0;
                if (movementWave > 0 && settings != null) x += movementWave * settings.Offset(t, movementPhase);
                var trailing = delay > 0 ? transform.InverseTransformVector(Vector3.right *
                    (returnTrail.Offset(delay * t) * followFade)) : Vector3.zero;
                visualTip = new Vector3(x, length * t, 0) + trailing;
                line.SetPosition(i, visualTip);
            }
            if (!Active) return;
            var scale = GamePalette.SquashScale3(PaletteCategory.PlayerShot);
            var widths = GamePalette.TongueWidths * widthScale;
            SetTension(widths.x * scale.x, widths.y * scale.x, stretch);
            float diameter = widths.y * TipBulbWidthMultiplier;
            // Elongate toward the mouth so the leading edge stays at its normal reach.
            tipBulb.transform.localPosition = visualTip + new Vector3(0, diameter * scale.y * (.2f - stretch * .5f), -.001f);
            scale.y *= 1 + stretch;
            float impactHeight = Mathf.Lerp(BulbImpactHeight, 1,
                Mathf.SmoothStep(0, 1, bulbImpactAge / BulbImpactSeconds));
            var impact = SquashStretchSettings.ScaleForHeight(impactHeight);
            // Compress toward the contact edge without changing collision reach or shaft width.
            tipBulb.transform.localPosition += Vector3.up * (diameter * scale.y * (1 - impact.y) * .5f);
            tipBulb.transform.localScale = Vector3.Scale(scale, new Vector3(impact.x, impact.y, 1)) * diameter;
            if (ShockActive)
            {
                shockGlow.startWidth = shockGlow.endWidth = GlowWidth * scale.x;
                shockCore.startWidth = shockCore.endWidth = CoreWidth * scale.x;
            }
        }

        public void Draw()
        {
            if (line == null) line = GetComponent<LineRenderer>();
            EnsureTipBulb();
            line.enabled = Active;
            tipBulb.enabled = Active;
            ApplyShotShape();
            DrawShock();
            if (Active) ApplyCelebrationColor();
            if (Active) tipBulb.color = line.colorGradient.Evaluate(1);
            MovePulledEnemy();
            MotionUpdated?.Invoke();
        }
        public void Cancel(bool completed = false)
        {
            ReleaseEnemy(completed);
            bool wasActive = Active;
            LastCompletionCancelled = wasActive && !completed;
            Active = false;
            returnTrail.Reset(transform.position.x);
            celebrationColor = null;
            if (!completed) returnPreviewDuration = 0;
            deflectedRetractSpeed = 0;
            ResetShock();
            if (line != null) line.enabled = false;
            if (tipBulb != null) tipBulb.enabled = false;
            if (wasActive) Finished?.Invoke();
        }
        private void OnDisable() => Cancel();
    }
}
