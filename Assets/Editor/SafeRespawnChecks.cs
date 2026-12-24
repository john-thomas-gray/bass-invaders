using System;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class SafeRespawnChecks
    {
        public static void Run()
        {
            foreach (float x in new[] { -2.8f, 0, 2.8f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                grid.transform.position = Vector3.up * 3;
                var enemy = ProgressionChecks.Add(grid, EnemyColor.Red, 2, GridModel.Rows - 1);
                player.transform.position = new Vector3(x, -4.6f, 0);
                Check(player.Survival.Hit(), "Start recovery");
                // Placement uses the live fleet position at respawn, not at death.
                grid.transform.position += Vector3.right * (x - enemy.transform.position.x);
                player.Survival.TickSurvival(1.5f);
                Check(player.Survival.Alive && player.Survival.Invulnerable, "Respawn with protection: x=" + x + " position=" + player.transform.position +
                    " alive=" + player.Survival.Alive + " falling=" + player.Survival.ReplacementFalling + " bounds=" + player.HitBounds);
                CheckClearance(grid, player);
                Check(player.HitBounds.min.x >= -3 && player.HitBounds.max.x <= 3, "Respawn fully inside the field");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                grid.transform.position = Vector3.up * 3;
                for (int col = 0; col < GridModel.Columns; col++)
                    ProgressionChecks.Add(grid, EnemyColor.Blue, col, GridModel.Rows - 1);
                player.transform.position = new Vector3(0, -4.6f, 0);
                player.Survival.Hit(); player.Survival.TickSurvival(10);
                Check(player.Survival.Alive && player.Survival.ReplacementFalling && player.Survival.Lives == PlayerSurvival.StartingLives - 1,
                    "Blocked landing remains controllable without spending another life");
                player.Survival.TickSurvival(10);
                Check(player.Survival.Alive && player.Survival.Invulnerable && !player.Survival.RespawnProtectionActive && !player.Survival.Hit(),
                    "Blocked landing stays invincible without beginning the flashing protection timer");
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                    if (enemy.Column >= 3) { grid.Unregister(enemy); UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
                player.Survival.TickSurvival(10);
                Check(player.Survival.Alive && player.Survival.Invulnerable && player.Survival.RespawnProtectionActive && !player.Survival.ReplacementFalling,
                    "A newly opened gap starts fresh landing protection even after a long blocked frame");
                CheckClearance(grid, player);
                player.Survival.TickSurvival(1.49f);
                Check(player.Survival.Invulnerable, "A delayed landing retains the full protection interval");
                player.Survival.TickSurvival(.02f);
                Check(!player.Survival.Invulnerable, "Delayed landing protection expires normally");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                var position = player.transform.position;
                player.Survival.Hit(); player.Survival.TickSurvival(1.5f);
                Check(player.Survival.Alive && player.transform.position == position, "Other rows do not relocate respawn");
            });
            Debug.Log("Safe respawn checks passed: live enemy clearance, both edges, blocked rows, delayed protection and unrelated rows.");
        }
        private static void CheckClearance(EnemyGrid grid, PlayerMovement player)
        {
            foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
            {
                var bounds = enemy.HitBounds;
                float gap = Mathf.Max(player.HitBounds.min.x - bounds.max.x, bounds.min.x - player.HitBounds.max.x);
                Check(gap >= bounds.size.x, "At least one enemy width separates the bodies");
            }
        }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Safe respawn check failed: " + message); }
    }
}
