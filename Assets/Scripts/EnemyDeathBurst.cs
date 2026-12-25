using UnityEngine;

namespace CandyCruisers
{
    // A detached visual snapshot: no occupancy, ability, scoring or collision behavior.
    public sealed class EnemyDeathBurst : MonoBehaviour
    {
        public const float RingDelay = .065f;
        public const float BurstSeconds = .5f;
        public const float ColorClearScatterSeconds = .4f;
        public const float ColorClearStreamStaggerSeconds = .45f;
        public const float ColorClearReturnSpeed = 11f;
        public const float ColorClearMaxSeconds = 6f;
        public const float TongueFlashSeconds = EnemyContactSettings.DefaultFlashSeconds;
        public const float TonguePulseSeconds = EnemyContactSettings.DefaultPulseSeconds;
        public const float TonguePulseScale = EnemyContactSettings.DefaultPeakScale;
        private static readonly EnemyContactSettings DefaultContact = new EnemyContactSettings();
        private static readonly System.Random ContactRandom = new System.Random();
        private SpriteRenderer snapshot;
        private TextMesh digit;
        private SpriteRenderer[] shards;
        private float[] dustSizes;
        private bool[] dustReturning;
        private bool[] dustAbsorbed;
        private EnemyColor colorKey;
        private float age;
        private bool appliedAbsorption;
        private EnemyDeathBurstPool pool;
        private bool retainedByCue;
        private bool returnedToPool;
        private bool heldByTongue;
        private GameSession session;
        private float tongueImpactAge;
        private Vector3 snapshotScale;
        private Quaternion snapshotRotation;
        private float contactRotation;
        private EnemyContactSettings contactSettings;
        private PlayerMovement colorClearPlayer;
        private Transform colorClearTarget;
        public int Depth { get; private set; }
        public int Multiplier { get; private set; }
        public bool ColorClear { get; private set; }
        public float Duration => ColorClear ? 1.15f : BurstSeconds;
        public bool Exploded => age >= (Depth - 1) * RingDelay;
        public bool Finished { get; private set; }
        public bool IsPooled => pool != null;

        public static EnemyDeathBurst Create(SpriteRenderer source, EnemyColor color, int depth, int? multiplier = null,
            bool colorClear = false, bool retainUntilCueFinishes = false)
        {
            var grid = source.GetComponentInParent<EnemyGrid>();
            var owner = grid != null ? grid.GetComponent<EnemyDeathBurstPool>() : null;
            var effect = owner != null ? owner.Rent(colorClear) : Allocate(colorClear);
            effect.session = grid != null ? grid.GetComponent<GameSession>() : null;
            effect.contactSettings = grid != null ? grid.ContactFeedback : DefaultContact;
            effect.pool = owner;
            effect.retainedByCue = retainUntilCueFinishes;
            effect.returnedToPool = false;
            effect.heldByTongue = false;
            effect.transform.SetParent(null, false);
            effect.transform.position = source.transform.position;
            effect.transform.rotation = Quaternion.identity;
            effect.transform.localScale = Vector3.one;
            effect.age = 0;
            effect.Finished = false;
            effect.appliedAbsorption = false;
            effect.colorClearPlayer = null;
            effect.colorClearTarget = null;
            effect.Depth = Mathf.Max(1, depth);
            effect.Multiplier = Mathf.Max(1, multiplier ?? effect.Depth);
            effect.colorKey = color;
            effect.snapshotScale = source.transform.lossyScale;
            effect.snapshot.transform.localScale = effect.snapshotScale;
            effect.snapshotRotation = source.transform.rotation;
            effect.snapshot.transform.localRotation = effect.snapshotRotation;
            effect.snapshot.sprite = source.sprite;
            var material = EnemyPresentation.StableEffectMaterial(source);
            effect.snapshot.sharedMaterial = material;
            effect.snapshot.sortingLayerID = source.sortingLayerID;
            effect.snapshot.sortingOrder = source.sortingOrder;
            effect.digit.text = effect.Multiplier == 1 ? "" : effect.Multiplier.ToString();
            effect.digit.transform.localScale = Vector3.one;
            effect.digit.transform.localPosition = Vector3.zero;
            var renderer = effect.digit.GetComponent<MeshRenderer>();
            renderer.sortingLayerID = source.sortingLayerID;
            renderer.sortingOrder = source.sortingOrder + 6;
            for (int i = 0; i < effect.shards.Length; i++)
            {
                var sprite = effect.shards[i];
                sprite.sprite = colorClear ? EnemyPlaceholderArt.SpaceDust : EnemyPlaceholderArt.Triangle;
                sprite.sharedMaterial = material;
                sprite.sortingLayerID = source.sortingLayerID;
                sprite.sortingOrder = colorClear ? source.sortingOrder - 5 : source.sortingOrder + 5;
                sprite.transform.localPosition = Vector3.zero;
                sprite.transform.localRotation = Quaternion.identity;
                sprite.transform.localScale = Vector3.one;
                if (colorClear)
                {
                    effect.dustSizes[i] = EnemyPlaceholderArt.RandomDustSize(.55f);
                    effect.dustReturning[i] = effect.dustAbsorbed[i] = false;
                }
            }
            if (colorClear) effect.BindColorClearTarget();
            effect.gameObject.SetActive(true);
            effect.Tick(0);
            return effect;
        }

        internal static EnemyDeathBurst Allocate(bool colorClear)
        {
            var root = new GameObject("Enemy death burst");
            Shake.Bind(root.transform, PaletteCategory.Particles);
            var effect = root.AddComponent<EnemyDeathBurst>();
            effect.ColorClear = colorClear;
            effect.snapshot = new GameObject("Dying body", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
            effect.snapshot.transform.SetParent(root.transform, false);
            Shake.Bind(effect.snapshot.transform, PaletteCategory.Enemy);
            effect.digit = new GameObject("Connection depth", typeof(TextMesh)).GetComponent<TextMesh>();
            effect.digit.transform.SetParent(root.transform, false);
            Shake.Bind(effect.digit.transform, PaletteCategory.Text);
            effect.digit.font = Resources.Load<Font>("Fonts/Bungee-Regular");
            effect.digit.fontSize = 64;
            effect.digit.characterSize = .08f;
            effect.digit.fontStyle = FontStyle.Normal;
            effect.digit.anchor = TextAnchor.MiddleCenter;
            effect.digit.alignment = TextAlignment.Center;
            effect.digit.GetComponent<MeshRenderer>().sharedMaterial = effect.digit.font.material;
            effect.shards = new SpriteRenderer[colorClear ? 32 : 7];
            effect.dustSizes = new float[effect.shards.Length];
            if (colorClear)
            {
                effect.dustReturning = new bool[effect.shards.Length];
                effect.dustAbsorbed = new bool[effect.shards.Length];
            }
            for (int i = 0; i < effect.shards.Length; i++)
            {
                var sprite = new GameObject(colorClear ? "Color-clear spacedust" : "Shard", typeof(SpriteRenderer))
                    .GetComponent<SpriteRenderer>();
                sprite.transform.SetParent(root.transform, false);
                effect.shards[i] = sprite;
            }
            root.SetActive(false);
            return effect;
        }

        // The cue keeps its lease until it has observed Finished. Returning in the burst's
        // Update would let another kill reuse it before the original cue sees completion.
        public void Release()
        {
            if (pool == null || returnedToPool) return;
            returnedToPool = true;
            colorClearPlayer = null;
            colorClearTarget = null;
            pool.Return(this);
        }

        private void Update() => Tick(Time.deltaTime);
        public void HoldForTongue(EnemyContactSettings settings = null)
        {
            if (settings != null) contactSettings = settings;
            heldByTongue = true;
            tongueImpactAge = 0;
            // Visual variation has its own random stream, independent of formation planning.
            contactRotation = (float)(ContactRandom.NextDouble() * 2 - 1);
            snapshot.enabled = true;
            PresentTongueImpact();
            digit.gameObject.SetActive(false);
            foreach (var shard in shards) shard.enabled = false;
        }

        private void PresentTongueImpact()
        {
            var settings = contactSettings ?? DefaultContact;
            float progress = Mathf.Clamp01(tongueImpactAge / settings.PulseSeconds);
            float pulse = progress < .5f ? Mathf.SmoothStep(0, 1, progress * 2) :
                Mathf.SmoothStep(1, 0, (progress - .5f) * 2);
            snapshot.transform.localScale = snapshotScale * Mathf.Lerp(1, settings.PeakScale, pulse);
            snapshot.transform.localRotation = snapshotRotation * Quaternion.Euler(0, 0, contactRotation * settings.RotationDegrees);
            var tint = GamePalette.Get(colorKey, PaletteCategory.Enemy);
            var white = new Color(1, 1, 1, tint.a);
            snapshot.color = Color.Lerp(white, tint, Mathf.SmoothStep(0, 1, tongueImpactAge / settings.FlashSeconds));
        }

        public void ReleaseFromTongue()
        {
            heldByTongue = false;
            snapshot.transform.localScale = snapshotScale;
            snapshot.transform.localRotation = snapshotRotation;
            age = 0;
            Tick(0);
        }
        public void Tick(float seconds)
        {
            if (Finished) return;
            if (heldByTongue)
            {
                if (session != null && session.IsPaused) return;
                tongueImpactAge += Mathf.Max(0, seconds);
                PresentTongueImpact();
                return;
            }
            float previousBurstAge = age - (Depth - 1) * RingDelay;
            age += Mathf.Max(0, seconds);
            float burstAge = age - (Depth - 1) * RingDelay;
            snapshot.enabled = burstAge < 0;
            if (snapshot.enabled) snapshot.color = GamePalette.Get(colorKey, PaletteCategory.Enemy);
            digit.gameObject.SetActive(burstAge >= 0);
            float progress = Mathf.Clamp01(burstAge / BurstSeconds);
            float dustProgress = Mathf.Clamp01(burstAge / Duration);
            var label = GamePalette.Get(colorKey, PaletteCategory.Text);
            label.a *= 1 - progress * progress;
            digit.color = label;
            var tint = GamePalette.Get(colorKey, PaletteCategory.Particles);
            var dustScale = GamePalette.SquashScale3(PaletteCategory.Particles);
            digit.transform.localScale = GamePalette.SquashScale3(PaletteCategory.Text) *
                Mathf.Lerp(.5f, 1.15f, Mathf.Min(1, progress * 5));
            digit.transform.localPosition = Vector3.up * progress * .12f;
            bool allAbsorbed = ColorClear;
            for (int i = 0; i < shards.Length; i++)
            {
                var shard = shards[i];
                shard.enabled = burstAge >= 0;
                if (ColorClear)
                {
                    UpdateDustTravel(i, previousBurstAge, burstAge, dustProgress);
                    shard.enabled = burstAge >= 0 && !dustAbsorbed[i];
                    allAbsorbed &= dustAbsorbed[i];
                    float shimmer = .5f + .5f * Mathf.Sin(burstAge * (8 + i % 5) + i * 2.399963f);
                    float size = dustSizes[i] * Mathf.Lerp(.9f, 1.1f, shimmer);
                    shard.transform.localScale = new Vector3(size * dustScale.x, size * dustScale.y, 1);
                    var color = GamePalette.Get(GamePalette.CycleColor(i), PaletteCategory.Particles);
                    // Shimmer without fading or shrinking away before reaching the player.
                    float alpha = Mathf.Lerp(.7f, 1, shimmer);
                    shard.color = new Color(color.r, color.g, color.b, color.a * alpha);
                    continue;
                }
                float angle = i * Mathf.PI * 2 / shards.Length;
                shard.transform.localPosition = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * (.06f + progress * .3f);
                shard.transform.localScale = dustScale * (.07f * (1 - progress));
                shard.transform.localRotation = Quaternion.Euler(0, 0, i * 51 + progress * 120);
                shard.color = new Color(tint.r, tint.g, tint.b, tint.a * (1 - progress));
            }
            if (ColorClear && colorClearTarget != null)
            {
                if (!allAbsorbed && burstAge < ColorClearMaxSeconds) return;
            }
            else if (burstAge < Duration) return;
            if (ColorClear) CompleteAbsorption();
            Finished = true;
            gameObject.SetActive(false);
            if (pool != null)
            {
                if (!retainedByCue) Release();
            }
            else if (Application.isPlaying) Destroy(gameObject);
        }

        private void BindColorClearTarget()
        {
            colorClearPlayer = FindFirstObjectByType<PlayerMovement>();
            if (colorClearPlayer == null) return;
            colorClearTarget = colorClearPlayer.Combat.MagicAbsorptionTarget != null ?
                colorClearPlayer.Combat.MagicAbsorptionTarget : colorClearPlayer.transform;
        }

        private Vector3 DriftPosition(int index, float dustProgress)
        {
            float dustAngle = index * 2.399963f;
            float speed = .65f + (index * 7 % 13) * .065f;
            float spread = (1 - Mathf.Pow(1 - dustProgress, 3)) * speed;
            return new Vector3(Mathf.Cos(dustAngle), Mathf.Sin(dustAngle), 0) * spread
                + Vector3.down * dustProgress * dustProgress * .16f;
        }

        private void UpdateDustTravel(int index, float previousBurstAge, float burstAge, float dustProgress)
        {
            if (dustAbsorbed[index]) return;
            var shard = shards[index].transform;
            float returnAt = ColorClearScatterSeconds + (index * 13 % shards.Length) /
                (float)(shards.Length - 1) * ColorClearStreamStaggerSeconds;
            if (colorClearTarget == null || burstAge < returnAt)
            {
                shard.localPosition = DriftPosition(index, dustProgress);
                return;
            }
            if (!dustReturning[index])
            {
                dustReturning[index] = true;
                shard.localPosition = DriftPosition(index, returnAt / Duration);
            }
            // Each grain covers the same distance per second, without a shared arrival deadline.
            float travelSeconds = Mathf.Max(0, burstAge - Mathf.Max(previousBurstAge, returnAt));
            var target = colorClearTarget.position;
            shard.position = Vector3.MoveTowards(shard.position, target, ColorClearReturnSpeed * travelSeconds);
            dustAbsorbed[index] = (shard.position - target).sqrMagnitude < .000001f;
        }

        private void CompleteAbsorption()
        {
            if (appliedAbsorption) return;
            appliedAbsorption = true;
            colorClearPlayer?.Combat.CompleteMagicAbsorption();
        }
    }
}
