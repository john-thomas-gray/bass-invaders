using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class DescentChecks
    {
        public static void Run()
        {
            var model = new GridModel();
            model.TryAdd(1, EnemyColor.Red, 0, 0);
            model.TryAdd(2, EnemyColor.Blue, GridModel.Columns - 1, GridModel.Rows - 1);
            Check(model.TryDescend(), "Disconnected bottom enemy does not prevent descent");
            Check(model.At(0, 1).Id == 1 && model.At(GridModel.Columns - 1, GridModel.Rows - 2).Id == 2,
                "Connected enemy descends while disconnected enemy retreats");
            var full = new GridModel();
            for (int row = 0; row < GridModel.Rows; row++) full.TryAdd(row + 1, EnemyColor.Red, 0, row);
            Check(!full.TryDescend() && full.At(0, 0).Id == 1 && full.Count == GridModel.Rows,
                "Connected bottom enemy blocks descent without mutation");
            full.Remove(GridModel.Rows);
            Check(full.TryDescend() && full.At(0, 1).Id == 1, "Clearing connected bottom enables descent");

            var conflict = new GridModel();
            conflict.TryAdd(1, EnemyColor.Red, 0, 0);
            conflict.TryAdd(2, EnemyColor.Blue, 0, 2);
            conflict.TryAdd(3, EnemyColor.Blue, 1, 2);
            conflict.TryAdd(4, EnemyColor.Green, 1, 3);
            conflict.TryAdd(5, EnemyColor.Red, 3, 5);
            conflict.TryAdd(6, EnemyColor.Green, 5, 1);
            Check(conflict.TryDescend(), "Opposing movements are planned together");
            Check(conflict.At(0, 1).Id == 1 && conflict.At(0, 2).Id == 2 &&
                conflict.At(1, 2).Id == 3 && conflict.At(1, 3).Id == 4,
                "A collision holds the entire disconnected group");
            Check(conflict.At(3, 4).Id == 5 && conflict.At(5, 1).Id == 6 && conflict.At(5, 0) == null,
                "Independent group retreats safely and incoming row stays clear");
            var root = new GameObject("Descent fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                var spawner = root.GetComponent<EnemyRowSpawner>();
                spawner.Configure(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Blue Enemy.prefab"),
                    AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Enemy.prefab"));
                Check(spawner.TryAdvanceAndLand() && grid.Model.Count == RunProgress.StandardRowWidth, "Empty field gets one row on turn");
                int first = grid.Model.At(0, 0).Id;
                for (int i = 1; i < GridModel.Rows; i++) Check(spawner.TryAdvanceAndLand(), "Successive rows descend");
                int standardCapacity = RunProgress.StandardRowWidth * GridModel.Rows;
                Check(grid.Model.Count == standardCapacity && grid.Model.At(0, GridModel.Rows - 1).Id == first, "Original identity reaches bottom");
                Check(!spawner.TryAdvanceAndLand() && grid.Model.Count == standardCapacity && root.transform.childCount == standardCapacity,
                    "Full field neither overwrites nor creates extra views");
                Check(grid.Model.ColorCount(EnemyColor.Red) + grid.Model.ColorCount(EnemyColor.Blue) == standardCapacity,
                    "Rows only use level-one colors");
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                {
                    Check(grid.Model.At(enemy.Column, enemy.Row).Id == enemy.Id, "Model and views agree");
                    Check(Vector3.Distance(enemy.transform.localPosition, grid.CellPosition(enemy.Column, enemy.Row)) < 0.0001f,
                        "Visual positions agree with grid");
                }
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().Where(e => e.Row == GridModel.Rows - 1))
                {
                    grid.Unregister(enemy);
                    UnityEngine.Object.DestroyImmediate(enemy.gameObject);
                }
                Check(spawner.TryAdvanceAndLand() && grid.Model.Count == standardCapacity, "Spawning resumes after bottom is cleared");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
            CheckAnimatedRetreat();
            Debug.Log("Descent checks passed: boundaries, sparse shifts, identity, row creation, colors, capacity and resume.");
        }
        private static void CheckAnimatedRetreat()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var anchored = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var blocked = ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 2);
                var blockedNeighbor = ProgressionChecks.Add(grid, EnemyColor.Green, 1, 2);
                var retreating = ProgressionChecks.Add(grid, EnemyColor.Green, 4, 5);
                var ally = ProgressionChecks.Add(grid, EnemyColor.Red, 4, 6);
                Vector3 anchoredStart = anchored.transform.localPosition;
                Vector3 blockedStart = blocked.transform.localPosition;
                Vector3 retreatStart = retreating.transform.localPosition;
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                Check(spawner.TryAdvance(true), "New row starts simultaneous descent and retreat");
                Check(anchored.Row == 1 && blocked.Row == 2 && blockedNeighbor.Row == 2 &&
                    retreating.Row == 4 && ally.Row == 5, "Logical movements preserve all group shapes");
                Check(anchored.transform.localPosition == anchoredStart && blocked.transform.localPosition == blockedStart &&
                    retreating.transform.localPosition == retreatStart, "Every group begins at its original position");
                grid.Formation.TickFormationMotion(EnemyGridFormation.DescentBeats * AbilityBeatClock.DefaultBeatSeconds / 2);
                Check(Vector3.Distance(anchored.transform.localPosition, anchoredStart + Vector3.down * grid.Spacing / 2) < .001f &&
                    blocked.transform.localPosition == blockedStart &&
                    Vector3.Distance(retreating.transform.localPosition, retreatStart + Vector3.up * grid.Spacing / 2) < .001f,
                    "Descent and safe retreat animate together while blocked enemies stay still");
                grid.Formation.FinishFormationMotion();
                Check(grid.Model.At(0, 0) != null && grid.Model.At(0, 1).Id == anchored.Id &&
                    grid.Model.At(0, 2).Id == blocked.Id && grid.Model.At(4, 4).Id == retreating.Id,
                    "New row materializes without overlapping either group");
            });
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Descent check failed: " + message); }
    }
}
