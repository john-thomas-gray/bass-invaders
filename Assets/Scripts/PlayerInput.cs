using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerInput
    {
        private readonly PlayerMovement player;

        internal PlayerInput(PlayerMovement player) => this.player = player;

        private EnemyGrid Grid => player.Grid;
        private Transform Transform => player.transform;
        private const float HalfWidth = PlayerMovement.HalfWidth;

        public const float TouchFireScreenWidthFraction = .08f;
        private Camera view;
        private int finger = -1;
        private Vector2 pointerStart;
        private float pointerTime;
        private float pointerTravel;
        private float targetX;
        private bool movingToTarget, fireOnArrival;
        private bool pointerActive, touchPointer, nearTouchStart, pointerDragging, pointerMovedCharacter;

        internal void Initialize()
        {
            UnityEngine.Input.simulateMouseWithTouches = false;
            view = Camera.main;
        }

        public void CancelPointer() { finger = -1; movingToTarget = false; fireOnArrival = false; pointerActive = false; }


        internal void NotifyHorizontalMovement()
        {
            if (pointerActive) pointerMovedCharacter = true;
        }

        public void BeginPointer(Vector2 position, bool isTouch = false)
        {
            var session = Grid != null ? Grid.GetComponent<GameSession>() : null;
            if (session != null && session.MenuInput.PointerOverMenu(position)) { session.Pause(); CancelPointer(); return; }
            if (player.Survival.Stunned || player.Survival.ControlsLocked || !player.Survival.Alive) { CancelPointer(); return; }
            if (view == null) view = Camera.main;
            if (view == null) { CancelPointer(); return; }
            pointerActive = true;
            touchPointer = isTouch;
            pointerDragging = false;
            pointerMovedCharacter = false;
            nearTouchStart = (Grid == null || !Grid.Formation.SpecialFleetEntering) &&
                IsTouchShootPosition(position, view.WorldToScreenPoint(Transform.position),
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
            if (!pointerActive || player.Survival.Stunned || player.Survival.ControlsLocked || !player.Survival.Alive) return;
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
            if (Grid == null || view == null) return float.PositiveInfinity;
            return view.WorldToScreenPoint(Grid.transform.TransformPoint(Grid.CellPosition(0, 0))).y;
        }
        private float CurrentTouchFireRangePixels()
        {
            float screenWidth = view != null && view.pixelWidth > 0 ? view.pixelWidth : Screen.width;
            return TouchFireRangePixels(screenWidth, player.TouchFireWidthFraction);
        }
        public void EndPointer(Vector2 position, bool canceled)
        {
            if (!pointerActive) return;
            if (canceled || player.Survival.ControlsLocked || player.Survival.Stunned || !player.Survival.Alive) { CancelPointer(); return; }
            if (Grid != null && Grid.GetComponent<GameSession>()?.MenuInput.PointerOverMenu(position) == true) { CancelPointer(); return; }
            UpdatePointer(position);
            pointerActive = false;
            bool tap = IsTap(Time.unscaledTime - pointerTime, pointerTravel, Mathf.Min(Screen.width, Screen.height));
            if (tap && TryPointerFire(position)) return;
            if (!touchPointer) movingToTarget = false;
        }

        private bool TryPointerFire(Vector2 screenPosition)
        {
            // A tap during entry can still move the player, but must not queue a shot for landing.
            if (Grid != null && Grid.Formation.SpecialFleetEntering) return false;
            if (!PointerFireTarget(screenPosition, out float fireX)) return false;
            if (touchPointer || Application.isMobilePlatform)
            {
                targetX = fireX;
                if (Mathf.Abs(PlayerMovement.Wrap(targetX - Transform.position.x)) >= .0001f)
                {
                    movingToTarget = true;
                    fireOnArrival = true;
                    return true;
                }
            }
            else player.MoveHorizontal(PlayerMovement.Wrap(fireX - Transform.position.x));
            if (player.Survival.ControlsLocked || player.Survival.Stunned || !player.Survival.Alive) return false;
            if (!player.Combat.Fire()) return false;
            movingToTarget = false;
            return true;
        }

        private bool PointerFireTarget(Vector2 screenPosition, out float fireX)
        {
            fireX = Transform.position.x;
            if (view == null) view = Camera.main;
            if (view == null) return false;
            float depth = view.WorldToScreenPoint(Transform.position).z;
            var world = view.ScreenToWorldPoint(new Vector3(screenPosition.x, screenPosition.y, depth));
            if (Grid != null)
            {
                foreach (var enemy in Grid.GetComponentsInChildren<GridEnemy>())
                {
                    if (enemy == null || !enemy.isActiveAndEnabled) continue;
                    if (!enemy.HitBounds.Contains(world)) continue;
                    fireX = Mathf.Clamp(enemy.HitBounds.center.x, -HalfWidth + .01f, HalfWidth - .01f);
                    return true;
                }
            }
            if (world.y > player.HitBounds.max.y + .001f && screenPosition.y <= TouchShootUpperScreenY() + .001f)
            {
                fireX = Mathf.Clamp(world.x, -HalfWidth + .01f, HalfWidth - .01f);
                return true;
            }
            // Moving into the character's shooting zone must not turn a movement tap
            // into a shot. Enemy and above-player playfield taps retain their alignment rule.
            if (pointerMovedCharacter) return false;
            float radius = view != null ? CurrentTouchFireRangePixels() : 0;
            if (IsTouchShootPosition(screenPosition, view.WorldToScreenPoint(Transform.position), radius, TouchShootUpperScreenY()))
                return true;
            return false;
        }

        public void TickPointerMovement(float seconds)
        {
            if (!movingToTarget || player.Survival.ControlsLocked || player.Survival.Stunned || !player.Survival.Alive ||
                Grid != null && Grid.GetComponent<GameSession>()?.BlocksGameplayInput == true) return;
            float distance = player.MovementSpeedFor(true) * Mathf.Max(0, seconds);
            player.MoveHorizontal(Mathf.Clamp(PlayerMovement.Wrap(targetX - Transform.position.x), -distance, distance));
            if (Mathf.Abs(PlayerMovement.Wrap(targetX - Transform.position.x)) >= .0001f) return;
            movingToTarget = false;
            if (!fireOnArrival) return;
            fireOnArrival = false;
            player.Combat.Fire();
        }

        internal void Tick(float seconds)
        {
            float axis = (UnityEngine.Input.GetKey(KeyCode.RightArrow) || UnityEngine.Input.GetKey(KeyCode.D) ? 1 : 0)
                - (UnityEngine.Input.GetKey(KeyCode.LeftArrow) || UnityEngine.Input.GetKey(KeyCode.A) ? 1 : 0);
            if (axis != 0) { CancelPointer(); player.Move(axis, seconds); }

            if (UnityEngine.Input.touchCount > 0)
            {
                foreach (Touch touch in UnityEngine.Input.touches)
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
                if (UnityEngine.Input.GetMouseButtonDown(0)) BeginPointer(UnityEngine.Input.mousePosition);
                else if (UnityEngine.Input.GetMouseButton(0)) UpdatePointer(UnityEngine.Input.mousePosition);
                if (UnityEngine.Input.GetMouseButtonUp(0)) EndPointer(UnityEngine.Input.mousePosition, false);
            }
            if (axis == 0) TickPointerMovement(seconds);
            if (UnityEngine.Input.GetKeyDown(KeyCode.Space)) player.Combat.Fire();
        }
    }
}
