using System;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class WaveChecks
    {
        public static void Run()
        {
            var root = new GameObject("Wave fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                var movement = root.GetComponent<EnemyGridMovement>();
                var spawner = root.GetComponent<EnemyRowSpawner>();
                spawner.Configure(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Blue Enemy.prefab"),
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Enemy.prefab"));
                int blocked = 0;
                spawner.BottomReached += () => blocked++;
                Check(!spawner.SpawnBatchAndLand(0) && !spawner.SpawnBatchAndLand(GridModel.Rows + 1), "Invalid batch sizes rejected");
                Check(spawner.SpawnBatchAndLand(3) && grid.Model.Count == 3 * RunProgress.StandardRowWidth, "Fresh batch has three complete rows");
                Check(!spawner.SpawnBatchAndLand(3) && grid.Model.Count == 3 * RunProgress.StandardRowWidth, "Cannot duplicate batch in occupied grid");
                grid.SetColor(grid.Model.At(0, 0).Id, EnemyColor.Green);
                movement.ResetSweep();
                movement.Tick(AbilityBeatClock.DefaultBeatSeconds);
                Check(root.transform.localPosition.x > 0, "Green fleet moves on a beat");
                movement.ResetSweep();
                Check(root.transform.localPosition == Vector3.zero, "Reset restores starting position");
                int turns = 0;
                movement.SweepEnded += () => turns++;
                movement.Tick(AbilityBeatClock.DefaultBeatSeconds * .5);
                Check(turns == 0 && root.transform.localPosition == Vector3.zero, "Reset gives fresh beat timer");
                grid.OccupiedHorizontalBounds(out _, out float right);
                movement.AdvanceDistance(PlayerMovement.HalfWidth - right);
                grid.Formation.FinishFormationMotion();
                Check(turns == 1, "First post-reset sweep ends normally");
                for (int i = grid.Model.Count / RunProgress.StandardRowWidth; i < GridModel.Rows; i++) Check(spawner.TryAdvanceAndLand(), "Fill grid toward bottom");
                int standardCapacity = RunProgress.StandardRowWidth * GridModel.Rows;
                Check(!spawner.TryAdvanceAndLand() && blocked == 1 && grid.Model.Count == standardCapacity, "Blocked descent signals bottom without mutation");
                int clears = 0;
                grid.Combat.FleetCleared += () => clears++;
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) grid.SetColor(enemy.Id, EnemyColor.Red);
                int id = grid.Model.At(0, 0).Id;
                Check(grid.Combat.ClearMatchingChain(id, EnemyColor.Red) == standardCapacity && clears == 1, "One fleet-clear event for final group");
                Check(grid.Combat.ClearMatchingChain(id, EnemyColor.Red) == 0 && clears == 1, "Repeated hit cannot schedule another batch");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            Debug.Log("Wave checks passed: batches, reset, boundary event and exactly-once fleet clear.");
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Wave check failed: " + message); }
    }
}
