using UnityEngine;
using UnityEngine.Serialization;

namespace CandyCruisers
{
    [ExecuteAlways, RequireComponent(typeof(Camera))]
    public sealed class GameplayFraming : MonoBehaviour
    {
        public const float PlayfieldBoundaryTopY = 5.5f;
        public const float IphoneNotchDefaultTopInsetRatio = .055f;
        public const float IphoneNotchMinimumTopInsetRatio = .025f;
        public const float IphoneNotchMaxPlayfieldTopViewportY = .955f;
        public const float IphoneNotchPortraitAspectLimit = .75f;
        public const float IphoneNotchFallbackAspectLimit = .52f;
#if UNITY_EDITOR
        public int CameraRefreshCount { get; private set; }
        public static bool ForceIphoneNotchOffsetForTests { get; set; }
        public static float SimulatedIphoneTopInsetRatioForTests { get; set; } = IphoneNotchDefaultTopInsetRatio;
#endif

        [SerializeField, FormerlySerializedAs("solidWhiteBackground")] private bool solidBlackBackground = true;
        [SerializeField] private SpriteRenderer starBackground;
        [SerializeField, Min(0f)] private float backgroundDrift = 0.16f;
        [SerializeField, Min(0f)] private float backgroundCyclesPerSecond = 0.035f;
        [SerializeField, Min(0f)] private float baseSpinDegreesPerSecond = 2f;
        [SerializeField, Min(0f)] private float spinDegreesPerLevel = 1.25f;
        [SerializeField, Min(0.01f)] private float levelCrossFadeSeconds = 1.2f;
        [SerializeField, Min(0.01f)] private float wavePulseSeconds = 1.2f;
        [Header("Screen Shake")]

        [SerializeField, Range(0f, 3f)]
        private float hitShakeStrength = 1f;

        [SerializeField, Range(.01f, 3f)]
        private float hitShakeDuration = .20f;

        private Vector3 cameraBeforeShake;
        private Vector3 borderBeforeShake;

        private PlayfieldFrame shakenBorder;
        private bool shakeApplied;
        private Camera view;
        private GameSession session;
        private GameSession subscribedSession;
        private Vector3 cameraHome;
        private bool cameraHomeCaptured;
        private GameplayBackground background;
        private PaletteBloom bloom;
        public GameplayBackground Background => background ??= new GameplayBackground(this);

        internal Camera View => view;
        internal GameSession Session => session;
        internal SpriteRenderer StarBackground { get => starBackground; set => starBackground = value; }
        internal bool SolidBlackBackgroundSetting { get => solidBlackBackground; set => solidBlackBackground = value; }
        internal float BackgroundDrift => backgroundDrift;
        internal float BackgroundCyclesPerSecond => backgroundCyclesPerSecond;
        internal float BaseSpinDegreesPerSecond => baseSpinDegreesPerSecond;
        internal float SpinDegreesPerLevel => spinDegreesPerLevel;
        internal float LevelCrossFadeSeconds => levelCrossFadeSeconds;
        internal float WavePulseSeconds => wavePulseSeconds;

        public void SetSession(GameSession gameSession)
        {
            BindSession(gameSession);
            Background.Tick(0);
        }

        private void OnEnable() => Refresh();
        private void OnDisable()
        {
            bloom?.Dispose();
            bloom = null;
            RestoreShake();

            BindSession(null);

            if (view != null && cameraHomeCaptured)
            {
                view.transform.position = cameraHome;
            }
        }
        private void OnDestroy()
        {
            BindSession(null);
            background?.Dispose();
        }

        private void LateUpdate() => Background.Tick(Time.deltaTime);
        private void OnPreCull()
        {
            RestoreShake();

            if (!Application.isPlaying ||
                session == null ||
                !session.isActiveAndEnabled ||
                session.IsPaused ||
                session.Player == null ||
                session.Border == null ||
                !session.Border.isActiveAndEnabled)
            {
                return;
            }

            if (session.State != GameSession.RunState.Playing &&
                session.State != GameSession.RunState.Refilling)
            {
                return;
            }

            var lifeIcons = session.Player.Survival.LifeIcons;

            Vector3 offset = ScreenShake.ForLifeLoss(
                lifeIcons,
                hitShakeStrength,
                hitShakeDuration
            );

            if (offset == Vector3.zero)
            {
                return;
            }

            // Remember the original positions.
            shakenBorder = session.Border;

            cameraBeforeShake = transform.position;
            borderBeforeShake = shakenBorder.transform.position;

            shakeApplied = true;

            // Move the camera and border together.
            transform.position = cameraBeforeShake + offset;
            shakenBorder.transform.position = borderBeforeShake + offset;

            shakenBorder.RefreshPlayerClip();
        }

        private void OnPreRender()
        {
            if (!Application.isPlaying) return;
            if (GamePalette.AnyBloom) (bloom ??= new PaletteBloom(view)).Prepare(Background);
            else if (bloom != null)
            {
                bloom.Dispose();
                bloom = null;
            }
        }

        private void OnPostRender()
        {
            RestoreShake();
        }

        private void RestoreShake()
        {
            if (!shakeApplied)
            {
                return;
            }

            transform.position = cameraBeforeShake;

            if (shakenBorder != null)
            {
                shakenBorder.transform.position = borderBeforeShake;
                shakenBorder.RefreshPlayerClip();
            }

            shakenBorder = null;
            shakeApplied = false;
        }

        public void Refresh()
        {
            RefreshCamera();
            Background.Refresh();
        }

        internal void RefreshCamera()
        {
#if UNITY_EDITOR
            CameraRefreshCount++;
#endif
            if (view == null) view = GetComponent<Camera>();
            CaptureCameraHome();
            view.orthographicSize = Mathf.Max(6f, 3.2f / Mathf.Max(0.01f, view.aspect));
            ApplyIphoneNotchOffset();
            if (session == null) BindSession(FindFirstObjectByType<GameSession>());
        }

        public float PlayfieldViewportLiftForIphoneNotch()
        {
            if (view == null) view = GetComponent<Camera>();
            CaptureCameraHome();
            if (!ShouldApplyIphoneNotchOffset()) return 0;
            float currentTop = .5f + (PlayfieldBoundaryTopY - cameraHome.y) / (2f * view.orthographicSize);
            float topInset = Mathf.Max(TopUnsafeInsetRatio(), IphoneNotchDefaultTopInsetRatio);
            float rimClearance = PlayfieldFrame.OuterTopY + PlayfieldFrame.OutlineLineWidth / 2 - PlayfieldBoundaryTopY +
                PlayfieldFrame.BoundaryLineWidth;
            float targetTop = Mathf.Min(1f - topInset - rimClearance / (2f * view.orthographicSize),
                IphoneNotchMaxPlayfieldTopViewportY);
            return targetTop - currentTop;
        }

        private void BindSession(GameSession gameSession)
        {
            if (subscribedSession == gameSession)
            {
                session = gameSession;
                return;
            }
            if (subscribedSession != null)
            {
                subscribedSession.WaveSpawned -= Background.TriggerWaveSpawnEffect;
                if (subscribedSession.Framing == this) subscribedSession.Framing = null;
            }
            subscribedSession = gameSession;
            session = gameSession;
            if (subscribedSession != null)
            {
                subscribedSession.Framing = this;
                subscribedSession.WaveSpawned += Background.TriggerWaveSpawnEffect;
            }
        }

        private void CaptureCameraHome()
        {
            if (cameraHomeCaptured) return;
            cameraHome = view.transform.position;
            cameraHomeCaptured = true;
        }

        private void ApplyIphoneNotchOffset()
        {
            if (!cameraHomeCaptured) return;
            var position = cameraHome;
            position.y -= PlayfieldViewportLiftForIphoneNotch() * view.orthographicSize * 2f;
            view.transform.position = position;
        }

        private bool ShouldApplyIphoneNotchOffset()
        {
            // The palette test camera already fits inside the safe area.
            if (session != null && session.PaletteTest != null) return false;
            if (!IphoneFramingActive() || view == null || view.aspect > IphoneNotchPortraitAspectLimit)
                return false;
            float topInset = TopUnsafeInsetRatio();
            return topInset >= IphoneNotchMinimumTopInsetRatio || view.aspect <= IphoneNotchFallbackAspectLimit;
        }

        private static bool IphoneFramingActive()
        {
#if UNITY_EDITOR
            if (ForceIphoneNotchOffsetForTests) return true;
#endif
#if UNITY_IOS
            return Application.platform == RuntimePlatform.IPhonePlayer;
#else
            return false;
#endif
        }

        private static float TopUnsafeInsetRatio()
        {
#if UNITY_EDITOR
            if (ForceIphoneNotchOffsetForTests)
                return Mathf.Clamp01(SimulatedIphoneTopInsetRatioForTests);
#endif
            float height = Screen.height;
            if (height <= 0) return 0;
            return Mathf.Clamp01((height - Screen.safeArea.yMax) / height);
        }

    }
}
