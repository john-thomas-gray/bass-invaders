using UnityEngine;
using UnityEngine.SceneManagement;

namespace CandyCruisers
{
    // Load the real gameplay scene so this test always uses the same art, tuning and level map.
    [DefaultExecutionOrder(-1000)]
    public sealed class PaletteTestScene : MonoBehaviour
    {
        public const string ScenePath = "Assets/Scenes/PaletteTest.unity";
        private const string GameplayPath = "Assets/Scenes/Gameplay.unity";
        public GameSession Session { get; private set; }
        public PaletteTestControls Controls { get; private set; }
        private Camera view;
        private bool previousInvincible;
#if UNITY_EDITOR
        private bool previousOverride;
#endif

        private void Awake()
        {
            previousInvincible = DeveloperOptions.PlayerInvincible;
            DeveloperOptions.PlayerInvincible = false;
#if UNITY_EDITOR
            previousOverride = SpawnOverride.Enabled;
            SpawnOverride.Enabled = false;
#endif
        }

        private void Start()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            SceneManager.LoadScene(GameplayPath, LoadSceneMode.Additive);
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != GameplayPath || mode != LoadSceneMode.Additive) return;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.SetActiveScene(scene);
            foreach (var root in scene.GetRootGameObjects())
            {
                Session = root.GetComponentInChildren<GameSession>();
                if (Session != null) break;
            }
            Controls = new PaletteTestControls(Session);
            Session.PaletteTest = this;
            view = Camera.main;
            FitCamera();
        }

        private void FitCamera()
        {
            Controls.Current = PaletteTestControls.Calculate(new Vector2(Screen.width, Screen.height),
                Screen.safeArea, GameSession.MobileMenuActive);
            var viewport = Controls.Current.Gameplay;
            if (view.pixelRect != viewport) view.pixelRect = viewport;
        }

        private bool ShowControls => Session != null && (!Session.IsPaused || Controls.Frozen) &&
            (Session.State == GameSession.RunState.Playing || Session.State == GameSession.RunState.Refilling);

        private void Update()
        {
            if (view != null) FitCamera();
            if (ShowControls) Controls.TickInput();
        }

        private void OnGUI()
        {
            if (ShowControls) Controls.Draw();
        }

        private void LateUpdate()
        {
            if (Session == null || Session.IsPaused || Session.State != GameSession.RunState.Playing) return;
            var grid = Session.Grid;
            // Logical rows advance before the visible descent finishes. Summons can also reach the floor.
            if (grid.Formation.FormationMoving || grid.Fleet.ActivePlan == null) return;
            for (int column = 0; column < GridModel.Columns; column++)
            {
                if (grid.Model.At(column, GridModel.Rows - 1) == null) continue;
                ResetFleet(immediate: false);
                break;
            }
        }

        internal void ResetFleet(bool immediate = true)
        {
            var grid = Session.Grid;
            // A reset during the opening countdown or between fleets uses the reserved formation.
            var plan = grid.Fleet.PendingPlan ?? grid.Fleet.ActivePlan;
            if (plan == null) return;
            Session.Player.Combat.CancelShot();
            Session.Player.Combat.ResetMagic();
            foreach (var missile in FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
                if (missile.gameObject.scene == Session.gameObject.scene) missile.ClearWithBurst();
            foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
            {
                enemy.gameObject.SetActive(false);
                Destroy(enemy.gameObject);
            }
            grid.BeginColorCycle();
            grid.RefreshSpecials();
            Session.Hud.ResetBarAnimations();
            if (Session.State == GameSession.RunState.Playing) Session.Transition.BeginBatch(plan, 0);
            else grid.Fleet.Reserve(plan);

            // Only automatic resets wait for the normal refill beat.
            if (!immediate) return;
            Session.Transition.SpawnReservedFleet();
            // Scaled time and the beat clock both stop while frozen. Complete the
            // entrance now so the replacement fleet can be inspected immediately.
            if (!Controls.Frozen) return;
            grid.Formation.FinishFormationMotion();
            Session.Suspend(true);
        }

        internal void Restart()
        {
#if UNITY_EDITOR
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            SceneManager.LoadScene(ScenePath);
#endif
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            DeveloperOptions.PlayerInvincible = previousInvincible;
#if UNITY_EDITOR
            SpawnOverride.Enabled = previousOverride;
#endif
        }
    }
}
