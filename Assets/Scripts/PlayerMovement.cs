using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerMovement : MonoBehaviour
    {
        public const float HalfWidth = 3f;
        [SerializeField, Min(0.1f)] private float speed = 5f;
        [SerializeField, Min(0.1f)] private float touchSpeed = 12f;
        [SerializeField, Range(.01f, .25f), Tooltip("Horizontal shooting range as a fraction of the current screen width.")]
        private float touchFireScreenWidthFraction = PlayerInput.TouchFireScreenWidthFraction;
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
        public float HorizontalDirection => Survival.Alive && !Survival.Stunned && !Survival.ControlsLocked &&
            Time.frameCount - horizontalMovementFrame <= 1 ? horizontalDirection : 0;
        private PlayerCombat combat;
        public PlayerCombat Combat => combat ??= new PlayerCombat(this);
        private PlayerSurvival survival;
        public PlayerSurvival Survival => survival ??= new PlayerSurvival(this);
        private PlayerInput input;
        public PlayerInput Input => input ??= new PlayerInput(this);
        internal EnemyGrid Grid => grid;
        internal float TouchFireWidthFraction => touchFireScreenWidthFraction;
        public float MovementSpeedFor(bool touch) => touch ? Mathf.Min(touchSpeed, speed) : speed;
        public FleetState Fleet => grid != null ? grid.Fleet : null;
        public bool HasColorClearBar(EnemyColor color) => grid != null && grid.HasColorClearBar(color);
        public GameplayMusicPlayer Music => grid != null ? grid.GetComponent<GameplayMusicPlayer>() : null;
        public TongueShot Tongue => tongue;
        internal SpriteRenderer Body => body;
        public event System.Action<float> HorizontalAction;
        public event System.Action<float> HorizontalTravelled;
        public bool AutonomousControl { get; internal set; }
        private void OnEnable() => Combat.SubscribeToGrid();
        private void OnDisable() { combat?.UnsubscribeFromGrid(); survival?.ClearRecoveryCue(); HideEdgeWarpHelper(); }
        private void OnDestroy() { combat?.UnsubscribeFromGrid(); survival?.ClearRecoveryCue(); survival?.LifeIcons.Dispose(); }
        public void StopActions()
        {
            tongue.Cancel();
            GetComponent<PlayerConsumeAnimation>()?.Cancel();
            Input.CancelPointer();
        }
        public Bounds HitBounds
        {
            get
            {
                var bounds = CharacterVisuals.Ensure(gameObject).HitBounds;
                bounds.size = new Vector3(bounds.size.x * HitboxScale, bounds.size.y * HitboxScale, bounds.size.z);
                return bounds;
            }
        }

        public void ResetForRun(bool tutorial = false)
        {
            GetComponent<PlayerConsumeAnimation>()?.Cancel();
            Survival.ResetForRun(tutorial);
            edgeWarpReminderAt = 0;
            HideEdgeWarpHelper();
            horizontalDirection = 0;
            horizontalMovementFrame = -10;
            Input.CancelPointer();
            Combat.ResetForRun();
            Survival.ShowPlayer(true);
            Combat.RefreshColor(true);
        }

        public void Configure(EnemyGrid enemyGrid, TongueShot shot, SpriteRenderer bodyRenderer)
        { grid = enemyGrid; tongue = shot; body = bodyRenderer;
            CharacterVisuals.Ensure(gameObject).Configure(bodyRenderer); Combat.SubscribeToGrid(); PrepareConsumeAnimation(); }

        private void PrepareConsumeAnimation()
        {
            var consume = GetComponent<PlayerConsumeAnimation>();
            if (consume == null) consume = gameObject.AddComponent<PlayerConsumeAnimation>();
            consume.Configure(this, tongue);
        }

        private void Start()
        {
            PrepareConsumeAnimation();
            Input.Initialize();
            Combat.SubscribeToGrid();
            Combat.RefreshColor();
        }
        public static float Wrap(float x) => Mathf.Repeat(x + HalfWidth, 2 * HalfWidth) - HalfWidth;
        public static float MoveTowardWrapped(float x, float target, float distance)
        {
            float delta = Wrap(target - x);
            return Wrap(x + Mathf.Clamp(delta, -distance, distance));
        }

        public void Move(float axis, float seconds)
        {
            if (Survival.ControlsLocked || Survival.Stunned || !Survival.Alive) return;
            MoveHorizontal(Mathf.Clamp(axis, -1, 1) * speed * seconds);
        }

        internal void MoveHorizontal(float distance)
        {
            HorizontalAction?.Invoke(distance);
            horizontalDirection = 0;
            horizontalMovementFrame = Time.frameCount;
            var session = grid != null ? grid.GetComponent<GameSession>() : null;
            // Wrap is a teleport, not a sweep through the middle of the field.
            while (Mathf.Abs(distance) > .000001f && !Survival.ControlsLocked)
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
                    input?.NotifyHorizontalMovement();
                }
                if (session != null) session.FinishContactMove(fraction);
                if (Survival.ControlsLocked) return;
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
                session.Settings.SongSelection.IsOpen || Survival.ControlsLocked || Survival.Stunned || !Survival.Alive || Survival.ReplacementFalling ||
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
                Shake.Bind(arrow.transform, PaletteCategory.Player);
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
            Color tint = Combat.AccentColor;
            tint.a *= Mathf.Clamp01(edgeWarpHelperElapsed / EdgeWarpHelperFadeSeconds);
            edgeWarpHelper.color = tint;
        }

        private void Update()
        {
            if (Survival.ControlsLocked || grid != null && grid.GetComponent<GameSession>()?.BlocksGameplayInput == true) return;
            Survival.TickSurvival(Time.deltaTime);
            if (!Survival.Alive) return;
            if (grid != null && grid.GetComponent<GameSession>()?.CheckPlayerContact() == true) return;
            Combat.Tick(Time.deltaTime);
            if (Survival.Stunned || AutonomousControl) return;
            Input.Tick(Time.deltaTime);
        }
        private void OnApplicationFocus(bool focused)
        { if (!focused) Input.CancelPointer(); }
    }
}
