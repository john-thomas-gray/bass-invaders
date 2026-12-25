using UnityEngine;

namespace CandyCruisers
{
    public sealed class GameplayBackground
    {
        private readonly GameplayFraming framing;

        internal GameplayBackground(GameplayFraming framing) => this.framing = framing;

        private Camera View => framing.View;
        private GameSession Session => framing.Session;
        private SpriteRenderer StarBackground => framing.StarBackground;
        public bool SolidBlackBackground
        {
            get => framing.SolidBlackBackgroundSetting;
            set { framing.SolidBlackBackgroundSetting = value; framing.Refresh(); }
        }

        private const int StarfieldCount = 10;
        private const int AuthoredBackgroundCount = 6;
        private static readonly int CloudFlashMask = Shader.PropertyToID("_CloudFlashMask");
        private static readonly int BeatFlash = Shader.PropertyToID("_BeatFlash");
        private static readonly int ArtworkScale = Shader.PropertyToID("_ArtworkScale");
        private SpriteRenderer crossFadeBackground;
        private Sprite[] starfields;
        private Texture2D[] starfieldTextures;
        private Vector3 backgroundHome;
        private Quaternion backgroundHomeRotation = Quaternion.identity;
        private bool backgroundHomeCaptured;
        private float backgroundPhase;
        private float spinAngle;
        private float levelCrossFadeRemaining;
        private float wavePulseRemaining;
        private int displayedLevel = -1;
        private int appliedLevelBackground = -1;
        private float levelBackgroundFadeRemaining;
        private float backgroundScrollRemaining;
        public const float BackgroundScrollSeconds = 3f;
        private Vector3 outgoingBackgroundPosition;
        private Vector3 outgoingBackgroundScale;
        private Color outgoingBackgroundColor;
        private bool zoomToPlanet;
        private Sprite incomingZoomBackground;
        private Material starColorMaterial;
        private MaterialPropertyBlock backgroundFlashProperties;
        private Texture2D firstCloudFlashMask;
        private Texture2D secondCloudFlashMask;
        private int spinDirection = 1;
        private Color transitionFrom = Color.white;
        private Color transitionTo = Color.white;
        public int DisplayedLevel => displayedLevel < 0 ? 1 : displayedLevel;
        public int DisplayedBackgroundIndex => Session != null && Session.LevelCatalog != null
            ? AuthoredBackgroundLevel(DisplayedLevel) - 1 : BackgroundIndexForLevel(DisplayedLevel);
        public int SpinDirection => spinDirection;
        public float BackgroundSpinAngle => spinAngle;
        public float LevelTransitionRemaining => Mathf.Max(levelCrossFadeRemaining,
            Mathf.Max(backgroundScrollRemaining, levelBackgroundFadeRemaining));
        public float WavePulseRemaining => wavePulseRemaining;
        public Color BackgroundTint => StarBackground != null ? StarBackground.color : Color.white;

        public void SetBackground(SpriteRenderer background)
        {
            framing.StarBackground = background;
            framing.Refresh();
        }

        internal void Dispose()
        {
            if (starColorMaterial != null)
            {
                if (Application.isPlaying) Object.Destroy(starColorMaterial);
                else Object.DestroyImmediate(starColorMaterial);
            }
            if (crossFadeBackground != null)
            {
                if (Application.isPlaying) Object.Destroy(crossFadeBackground.gameObject);
                else Object.DestroyImmediate(crossFadeBackground.gameObject);
            }
            if (starfields != null)
                foreach (var sprite in starfields)
                    if (sprite != null)
                    {
                        if (Application.isPlaying) Object.Destroy(sprite);
                        else Object.DestroyImmediate(sprite);
                    }
            if (starfieldTextures != null)
                foreach (var texture in starfieldTextures)
                    if (texture != null)
                    {
                        if (Application.isPlaying) Object.Destroy(texture);
                        else Object.DestroyImmediate(texture);
                    }
        }
        internal void Refresh()
        {
            if (Session != null && Session.LevelCatalog != null)
            {
                ApplyLevelBackground(0);
                return;
            }
            if (SolidBlackBackground)
            {
                View.clearFlags = CameraClearFlags.SolidColor;
                View.backgroundColor = Color.black;
                if (StarBackground != null) StarBackground.enabled = false;
                if (crossFadeBackground != null) crossFadeBackground.enabled = false;
                return;
            }
            if (StarBackground == null || StarBackground.sprite == null) return;
            StarBackground.enabled = true;
            CaptureBackgroundHome();
            Vector2 size = StarBackground.sprite.bounds.size;
            float scale = Mathf.Max(2f * View.orthographicSize * View.aspect / size.x,
                2f * View.orthographicSize / size.y) * BackgroundScaleMultiplier();
            ApplyBackgroundPose(scale);
        }

        public void Tick(float seconds)
        {
            framing.RefreshCamera();
            seconds = Mathf.Max(0, seconds);
            int level = Session != null ? Session.Transition.BackgroundLevel : 1;
            if (Session != null && Session.LevelCatalog != null)
            {
                displayedLevel = level;
                wavePulseRemaining = levelCrossFadeRemaining = 0;
                ApplyLevelBackground(seconds);
                return;
            }
            if (displayedLevel < 0) InitializeDisplayedLevel(level);
            else if (level != displayedLevel) StartLevelCrossFade(level);
            if (SolidBlackBackground)
            {
                wavePulseRemaining = levelCrossFadeRemaining = 0;
                Refresh();
                return;
            }
            if (StarBackground == null) return;
            EnsureStarfields();
            CaptureBackgroundHome();

            backgroundPhase += seconds * framing.BackgroundCyclesPerSecond;
            spinAngle += seconds * spinDirection * SpinSpeedForLevel(displayedLevel);
            wavePulseRemaining = Mathf.Max(0, wavePulseRemaining - seconds);
            if (levelCrossFadeRemaining > 0)
            {
                levelCrossFadeRemaining = Mathf.Max(0, levelCrossFadeRemaining - seconds);
                float progress = 1f - levelCrossFadeRemaining / framing.LevelCrossFadeSeconds;
                float smooth = progress * progress * (3f - 2f * progress);
                StarBackground.color = WithAlpha(PulsedColor(transitionTo), smooth);
                if (crossFadeBackground != null)
                {
                    crossFadeBackground.enabled = levelCrossFadeRemaining > 0;
                    crossFadeBackground.color = WithAlpha(PulsedColor(transitionFrom), 1f - smooth);
                }
            }
            else
            {
                StarBackground.color = PulsedColor(transitionTo);
                if (crossFadeBackground != null) crossFadeBackground.enabled = false;
            }
            Refresh();
        }

        private void AdvanceLevelTransition(float seconds)
        {
            if (Session.IsPaused || seconds <= 0) return;
            levelBackgroundFadeRemaining = Mathf.Max(0, levelBackgroundFadeRemaining - seconds);
            backgroundScrollRemaining = Mathf.Max(0, backgroundScrollRemaining - seconds);
        }

        private void ApplyLevelBackground(float seconds)
        {
            View.clearFlags = CameraClearFlags.SolidColor;
            View.backgroundColor = Color.black;
            if (crossFadeBackground != null) crossFadeBackground.enabled = false;
            if (StarBackground == null)
            {
                AdvanceLevelTransition(seconds);
                return;
            }
            if (Session.State == GameSession.RunState.MainMenu && !Session.Menu.Arriving)
            {
                StarBackground.enabled = false;
                appliedLevelBackground = -1;
                backgroundScrollRemaining = levelBackgroundFadeRemaining = 0;
                return;
            }

            int runLevel = Session.Transition.BackgroundLevel;
            int level = AuthoredBackgroundLevel(runLevel);
            var image = Session.LevelCatalog.ForLevel(level)?.backgroundImage;
            if (appliedLevelBackground != runLevel)
            {
                backgroundScrollRemaining = 0;
                if (appliedLevelBackground > 0 && runLevel == appliedLevelBackground + 1 &&
                    StarBackground.enabled && image != null && StarBackground.sprite != image)
                {
                    EnsureCrossFadeBackground();
                    int previousLevel = AuthoredBackgroundLevel(appliedLevelBackground);
                    zoomToPlanet = previousLevel == 3 && level == 4 || previousLevel == 4 && level == 5;
                    var outgoingImage = Session.LevelCatalog.ForLevel(previousLevel)?.backgroundImage ?? StarBackground.sprite;
                    crossFadeBackground.sprite = zoomToPlanet ? ZoomBackground(outgoingImage) : StarBackground.sprite;
                    incomingZoomBackground = zoomToPlanet ? ZoomBackground(image) : null;
                    crossFadeBackground.sharedMaterial = StarBackground.sharedMaterial;
                    crossFadeBackground.color = StarBackground.color;
                    crossFadeBackground.transform.position = StarBackground.transform.position;
                    crossFadeBackground.transform.rotation = StarBackground.transform.rotation;
                    crossFadeBackground.transform.localScale = StarBackground.transform.localScale;
                    outgoingBackgroundPosition = crossFadeBackground.transform.position;
                    outgoingBackgroundScale = crossFadeBackground.transform.localScale;
                    outgoingBackgroundColor = crossFadeBackground.color;
                    backgroundScrollRemaining = BackgroundScrollSeconds;
                }
                appliedLevelBackground = runLevel;
                levelBackgroundFadeRemaining = backgroundScrollRemaining <= 0 && level == 3 && image != null && !Session.Menu.Arriving ? framing.LevelCrossFadeSeconds : 0;
            }
            // Start a new transition before consuming this frame's elapsed time.
            AdvanceLevelTransition(seconds);
            StarBackground.enabled = image != null;
            if (image == null) return;
            StarBackground.sprite = image;
            float fade = levelBackgroundFadeRemaining > 0
                ? 1f - levelBackgroundFadeRemaining / framing.LevelCrossFadeSeconds : 1f;
            var player = Session.Player;
            var color = player != null ? player.Combat.AccentFor(PaletteCategory.Background) : Color.gray;
            // A gray tint can be an intentional palette choice, not just a missing accent.
            if (color == Color.clear || color == Color.gray &&
                (player == null || player.Combat.AccentFor(PaletteCategory.Original) == Color.gray))
                color = TintForLevel(Session.Progress.Level);
            var music = Session.MusicPlayer;
            float pulse = GameplayMusicPlayer.BeatPulse(music != null ? music.BeatPosition : 0f);
            if (player != null && player.Combat.MagicPowerActive)
                color = GamePalette.MagicFlashColor(music, Time.time, PaletteCategory.Background);
            if (starColorMaterial == null)
            {
                var shader = Resources.Load<Shader>("StarColors");
                if (shader != null) starColorMaterial = new Material(shader);
                firstCloudFlashMask = Resources.Load<Texture2D>("bg-level-1-flash-mask");
                secondCloudFlashMask = Resources.Load<Texture2D>("bg-level-2-flash-mask");
            }
            if (starColorMaterial != null) StarBackground.sharedMaterial = starColorMaterial;
            color = Color.Lerp(Color.black, color, Mathf.SmoothStep(0, 1, fade));
            StarBackground.color = color;
            bool sliding = backgroundScrollRemaining > 0 && !zoomToPlanet;
            ApplyBeatFlash(StarBackground, pulse, sliding);
            StarBackground.sortingOrder = -100;
            StarBackground.transform.rotation = Quaternion.identity;
            var position = View.transform.position;
            position.z = StarBackground.transform.position.z;
            StarBackground.transform.position = position;
            var size = image.bounds.size;
            // Keep the complete authored background inside the fixed gameplay frame.
            // The camera is wider on desktop, but the playfield border remains the limiting area.
            float frameWidth = 2f * (PlayerMovement.HalfWidth - PlayfieldFrame.BoundaryLineWidth);
            float frameHeight = 2f * (PlayfieldFrame.OuterTopY - PlayfieldFrame.BoundaryLineWidth);
            float scale = Mathf.Min(frameWidth / Mathf.Max(.001f, size.x),
                frameHeight / Mathf.Max(.001f, size.y));
            // Fit the sprite's bounds even when its artist chose an off-center pivot.
            StarBackground.transform.localScale = Vector3.one * scale;
            StarBackground.transform.position -= (Vector3)image.bounds.center * scale;
            if (backgroundScrollRemaining > 0 && crossFadeBackground != null)
            {
                // Both layers follow the same live tint, pulse and shared magic palette.
                outgoingBackgroundColor = StarBackground.color;
                crossFadeBackground.sharedMaterial = starColorMaterial;
                crossFadeBackground.color = outgoingBackgroundColor;
                ApplyBeatFlash(crossFadeBackground, pulse, sliding);
                float progress = Mathf.SmoothStep(0, 1, 1 - backgroundScrollRemaining / BackgroundScrollSeconds);
                if (zoomToPlanet)
                {
                    // These wider sprites share the screen's center and pixel scale, exposing
                    // the surrounding artwork when the zoom moves outside the resting crop.
                    StarBackground.sprite = incomingZoomBackground;
                    if (level == 5)
                    {
                        var smallPlanet = BackgroundPixelPoint(crossFadeBackground.sprite, new Vector2(802, 825));
                        var largePlanet = BackgroundPixelPoint(StarBackground.sprite, new Vector2(1335, 780));
                        var startAnchor = outgoingBackgroundPosition + Vector3.Scale(smallPlanet, outgoingBackgroundScale);
                        var endAnchor = StarBackground.transform.TransformPoint(largePlanet);
                        var control = startAnchor + new Vector3(-2.5f, 3f, 0);
                        var anchor = (1 - progress) * (1 - progress) * startAnchor +
                            2 * (1 - progress) * progress * control + progress * progress * endAnchor;
                        var incomingScale = StarBackground.transform.localScale * Mathf.Lerp(1f / 12f, 1, progress);
                        StarBackground.transform.localScale = incomingScale;
                        StarBackground.transform.position = anchor - Vector3.Scale(largePlanet, incomingScale);
                        var outgoingScale = outgoingBackgroundScale * Mathf.Lerp(1, 12, progress);
                        crossFadeBackground.transform.localScale = outgoingScale;
                        crossFadeBackground.transform.position = anchor - Vector3.Scale(smallPlanet, outgoingScale);
                        float planetFade = 1 - Mathf.Pow(backgroundScrollRemaining / BackgroundScrollSeconds, 2);
                        crossFadeBackground.color = outgoingBackgroundColor;
                        StarBackground.color = WithAlpha(StarBackground.color, StarBackground.color.a * planetFade);
                        crossFadeBackground.enabled = true;
                        return;
                    }
                    // Anchors are measured in pixels from the top-left of each 1080 x 1920 section.
                    var starAnchor = BackgroundPixelPoint(crossFadeBackground.sprite, new Vector2(791, 832));
                    var planetAnchor = BackgroundPixelPoint(StarBackground.sprite, new Vector2(802, 825));
                    // Begin the curved approach early, settling at the authored framing.
                    float curveProgress = Mathf.InverseLerp(.15f, 1f, progress);
                    float curveOffset = .3f * Mathf.Pow(Mathf.Sin(Mathf.PI * curveProgress), 2);
                    StarBackground.transform.position += Vector3.left * curveOffset;
                    var destination = StarBackground.transform.TransformPoint(planetAnchor);
                    var zoomScale = outgoingBackgroundScale * Mathf.Lerp(1, 4, progress);
                    crossFadeBackground.transform.localScale = zoomScale;
                    crossFadeBackground.transform.position = destination - Vector3.Scale(starAnchor, zoomScale);
                    float elapsedFraction = Mathf.Clamp01(1 - backgroundScrollRemaining / BackgroundScrollSeconds);
                    // Begin revealing the planet immediately, then ease gently into full opacity.
                    float fadeProgress = 1 - Mathf.Pow(1 - elapsedFraction, 2);
                    crossFadeBackground.color = WithAlpha(outgoingBackgroundColor, outgoingBackgroundColor.a * (1 - fadeProgress));
                    StarBackground.color = WithAlpha(StarBackground.color, StarBackground.color.a * fadeProgress);
                    crossFadeBackground.enabled = true;
                    return;
                }
                // Opaque adjoining slices avoid a dark alpha-blended seam; overlap one source texel.
                StarBackground.color = WithAlpha(StarBackground.color, 1);
                crossFadeBackground.color = WithAlpha(StarBackground.color, 1);
                float distance = (size.y - 1f / image.pixelsPerUnit) * scale;
                StarBackground.transform.position += Vector3.up * distance * (1 - progress);
                crossFadeBackground.transform.position = outgoingBackgroundPosition - Vector3.up * distance * progress;
                crossFadeBackground.enabled = true;
            }
        }

        private void ApplyBeatFlash(SpriteRenderer layer, float pulse, bool opaque)
        {
            if (starColorMaterial == null) return;
            var mask = layer.sprite.name switch
            {
                "bg-level-1" => firstCloudFlashMask,
                "bg-level-2" => secondCloudFlashMask,
                _ => null
            };
            backgroundFlashProperties ??= new MaterialPropertyBlock();
            layer.GetPropertyBlock(backgroundFlashProperties);
            backgroundFlashProperties.SetTexture(CloudFlashMask, mask != null ? mask : Texture2D.whiteTexture);
            backgroundFlashProperties.SetVector(BeatFlash, new Vector4(pulse, opaque ? 1f : .72f, 0, 0));
            var scale = GamePalette.SquashScale(PaletteCategory.Background);
            var offset = GamePalette.ShakeOffset(PaletteCategory.Background);
            float width = 2 * (PlayerMovement.HalfWidth - PlayfieldFrame.BoundaryLineWidth);
            float height = 2 * (PlayfieldFrame.OuterTopY - PlayfieldFrame.BoundaryLineWidth);
            backgroundFlashProperties.SetVector(ArtworkScale, new Vector4(scale.x, scale.y, offset.x / width, offset.y / height));
            layer.SetPropertyBlock(backgroundFlashProperties);
        }

        private static Sprite ZoomBackground(Sprite screen)
        {
            return Resources.Load<Sprite>(screen.name + "-transition") ?? screen;
        }

        private static Vector3 BackgroundPixelPoint(Sprite sprite, Vector2 pixel)
        {
            // Zoom assets are centered on the same 1080 x 1920 screen as the resting sprites.
            if (sprite.name.EndsWith("-transition", System.StringComparison.Ordinal))
                pixel += (sprite.rect.size - new Vector2(1080, 1920)) * .5f;
            return new Vector3((pixel.x - sprite.pivot.x) / sprite.pixelsPerUnit,
                (sprite.rect.height - pixel.y - sprite.pivot.y) / sprite.pixelsPerUnit, 0);
        }

        public void TriggerWaveSpawnEffect()
        {
            if (SolidBlackBackground) return;
            wavePulseRemaining = framing.WavePulseSeconds;
        }

        public static Color TintForLevel(int level)
        {
            var color = GamePalette.Get(GamePalette.CycleColor(Mathf.Abs(level - 1)), PaletteCategory.Background);
            return Color.Lerp(Color.white, color, .28f);
        }

        public static int BackgroundIndexForLevel(int level) =>
            (Mathf.Max(1, level) - 1) % StarfieldCount;

        private static int AuthoredBackgroundLevel(int runLevel) =>
            (Mathf.Max(1, runLevel) - 1) % AuthoredBackgroundCount + 1;

        private void StartLevelCrossFade(int level)
        {
            int previous = displayedLevel;
            displayedLevel = level;
            if (Mathf.Abs(level - previous) % 2 == 1) spinDirection = -spinDirection;
            transitionFrom = TintForLevel(previous);
            transitionTo = TintForLevel(level);
            if (SolidBlackBackground || StarBackground == null)
            {
                levelCrossFadeRemaining = 0;
                return;
            }
            EnsureCrossFadeBackground();
            if (crossFadeBackground != null)
            {
                crossFadeBackground.sprite = StarBackground.sprite;
                crossFadeBackground.sortingLayerID = StarBackground.sortingLayerID;
                crossFadeBackground.sortingOrder = StarBackground.sortingOrder - 1;
                crossFadeBackground.enabled = true;
            }
            levelCrossFadeRemaining = framing.LevelCrossFadeSeconds;
            StarBackground.sprite = StarfieldForLevel(level);
            StarBackground.color = WithAlpha(transitionTo, 0);
        }

        private void InitializeDisplayedLevel(int level)
        {
            displayedLevel = level;
            spinDirection = level % 2 == 0 ? -1 : 1;
            transitionFrom = transitionTo = TintForLevel(level);
            if (StarBackground == null || SolidBlackBackground) return;
            EnsureStarfields();
            StarBackground.sprite = StarfieldForLevel(level);
            StarBackground.color = transitionTo;
        }

        private void CaptureBackgroundHome()
        {
            if (backgroundHomeCaptured || StarBackground == null) return;
            backgroundHome = StarBackground.transform.localPosition;
            backgroundHomeRotation = StarBackground.transform.localRotation;
            backgroundHomeCaptured = true;
        }

        private float BackgroundScaleMultiplier()
        {
            if (wavePulseRemaining <= 0 || framing.WavePulseSeconds <= 0) return 1.12f;
            float progress = 1f - wavePulseRemaining / framing.WavePulseSeconds;
            return 1.12f + Mathf.Sin(progress * Mathf.PI) * .04f;
        }

        private float SpinSpeedForLevel(int level) =>
            framing.BaseSpinDegreesPerSecond + Mathf.Max(0, level - 1) * framing.SpinDegreesPerLevel;

        private Color PulsedColor(Color color)
        {
            if (wavePulseRemaining <= 0 || framing.WavePulseSeconds <= 0) return color;
            float progress = 1f - wavePulseRemaining / framing.WavePulseSeconds;
            return Color.Lerp(color, Color.white, Mathf.Sin(progress * Mathf.PI) * .35f);
        }

        private static Color WithAlpha(Color color, float alpha)
        {
            color.a = Mathf.Clamp01(alpha);
            return color;
        }

        private void ApplyBackgroundPose(float scale)
        {
            Vector3 position = backgroundHome +
                Vector3.up * Mathf.Sin(backgroundPhase * Mathf.PI * 2f) * framing.BackgroundDrift +
                (Vector3)GamePalette.ShakeOffset(PaletteCategory.Background);
            Quaternion rotation = backgroundHomeRotation * Quaternion.Euler(0, 0, spinAngle);
            StarBackground.transform.localPosition = position;
            StarBackground.transform.localRotation = rotation;
            var artworkScale = GamePalette.SquashScale3(PaletteCategory.Background) * scale;
            StarBackground.transform.localScale = artworkScale;
            if (crossFadeBackground == null) return;
            crossFadeBackground.transform.localPosition = position;
            crossFadeBackground.transform.localRotation = rotation;
            crossFadeBackground.transform.localScale = artworkScale;
        }

        private void EnsureCrossFadeBackground()
        {
            if (crossFadeBackground != null || StarBackground == null) return;
            var clone = new GameObject(StarBackground.name + " Crossfade", typeof(SpriteRenderer));
            clone.hideFlags = HideFlags.DontSave;
            clone.transform.SetParent(StarBackground.transform.parent, false);
            crossFadeBackground = clone.GetComponent<SpriteRenderer>();
            crossFadeBackground.enabled = false;
            crossFadeBackground.sharedMaterial = StarBackground.sharedMaterial;
        }

        private Sprite StarfieldForLevel(int level)
        {
            EnsureStarfields();
            return starfields[BackgroundIndexForLevel(level)];
        }

        private void EnsureStarfields()
        {
            if (starfields != null) return;
            starfields = new Sprite[StarfieldCount];
            starfieldTextures = new Texture2D[StarfieldCount];
            for (int i = 0; i < StarfieldCount; i++)
                CreateStarfield(i);
        }

        private void CreateStarfield(int index)
        {
            const int size = 384;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Generated Starfield " + (index + 1),
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };
            var random = new System.Random(7301 + index * 137);
            var pixels = new Color32[size * size];
            Color nebulaA = Color.HSVToRGB((index * .103f) % 1f, .52f, .35f);
            Color nebulaB = Color.HSVToRGB((index * .103f + .34f) % 1f, .45f, .28f);
            Vector2 centerA = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            Vector2 centerB = new Vector2((float)random.NextDouble(), (float)random.NextDouble());
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 uv = new Vector2((float)x / (size - 1), (float)y / (size - 1));
                float da = Mathf.Clamp01(1f - Vector2.Distance(uv, centerA) * 1.8f);
                float db = Mathf.Clamp01(1f - Vector2.Distance(uv, centerB) * 2.2f);
                float dust = Mathf.Sin((uv.x * (6.3f + index) + uv.y * (3.8f + index * .4f)) * Mathf.PI);
                Color color = new Color(.01f, .012f, .025f, 1f);
                color += nebulaA * da * da * .55f;
                color += nebulaB * db * db * .42f;
                color += Color.white * Mathf.Max(0, dust) * .012f;
                pixels[y * size + x] = color;
            }
            for (int i = 0; i < 850; i++)
            {
                int x = random.Next(size), y = random.Next(size);
                float value = .55f + (float)random.NextDouble() * .45f;
                var star = new Color(value, value, value, 1f);
                if (random.NextDouble() < .32)
                    star = Color.Lerp(star, Color.HSVToRGB((index * .103f + (float)random.NextDouble() * .18f) % 1f, .35f, value), .55f);
                pixels[y * size + x] = star;
                if (random.NextDouble() < .09 && x + 1 < size) pixels[y * size + x + 1] = Color.Lerp(pixels[y * size + x + 1], star, .65f);
                if (random.NextDouble() < .09 && y + 1 < size) pixels[(y + 1) * size + x] = Color.Lerp(pixels[(y + 1) * size + x], star, .65f);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            starfieldTextures[index] = texture;
            starfields[index] = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 128);
            starfields[index].name = texture.name;
            starfields[index].hideFlags = HideFlags.DontSave;
        }
    }
}
