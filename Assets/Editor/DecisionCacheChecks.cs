using System;
using System.Collections.Generic;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class DecisionCacheChecks
    {
        public static void Run()
        {
            CheckConnectivityMutations();
            CheckCentralResolution();
            CheckColorInvalidation();
            CheckPromotionInvalidation();
            CheckYellowPromotion();
            CheckHeldYellowFallback();
            Debug.Log("Decision cache checks passed: connectivity across mutations, shared mimic resolution, geometry and promotion invalidation, immutable public results.");
        }

        private static void CheckConnectivityMutations()
        {
            var model = new GridModel();
            model.TryAdd(1, EnemyColor.Blue, 0, 0);
            model.TryAdd(2, EnemyColor.Yellow, 1, 0);
            model.TryAdd(3, EnemyColor.Yellow, 2, 0);
            model.TryAdd(4, EnemyColor.Blue, 3, 0);
            model.BeginImitation(2, 1); model.CompleteImitation(2);
            model.BeginImitation(3, 4); model.CompleteImitation(3);
            Check(model.HasHostConnection(2) && model.HasHostConnection(3) && model.HostConnectivityBuildCount == 1,
                "One copied-color component answers both host links");
            long revision = model.Revision;
            model.TryMove(1, 0, 0); model.TryShiftColumns(0); model.SetColor(1, EnemyColor.Blue);
            model.CompleteImitation(2); model.CancelImitation(999);
            Check(model.Revision == revision, "Successful no-ops do not invalidate derived state");
            var random = new System.Random(7831);
            int lastId = 4;
            for (int step = 0; step < 500; step++)
            {
                int id = random.Next(1, lastId + 1);
                int column = random.Next(GridModel.Columns), row = random.Next(GridModel.Rows);
                var color = (EnemyColor)random.Next(6);
                switch (random.Next(14))
                {
                    case 0: model.TryAdd(++lastId, color, column, row); break;
                    case 1: model.Remove(id); break;
                    case 2: model.TryMove(id, column, row); break;
                    case 3: model.SetColor(id, color); break;
                    case 4: model.TryDescend(); break;
                    case 5: model.RetreatStep(); break;
                    case 6: model.TryShiftColumns(random.Next(2) == 0 ? -1 : 1); break;
                    case 7:
                        var targets = model.ImitationTargets(id);
                        if (targets.Count > 0) model.BeginImitation(id, targets[random.Next(targets.Count)].Id, random.Next(2) == 0);
                        break;
                    case 8: model.CompleteImitation(id); break;
                    case 9: model.PromoteImitation(id); break;
                    case 10: model.CancelImitation(id); break;
                    case 11:
                        var swaps = model.OrangeSwapTargets(id);
                        if (swaps.Count > 0) model.TryOrangeSwap(id, swaps[0].Id);
                        break;
                    case 12: model.ConvertIfCovered(id); break;
                    case 13: model.ClearMatchingChain(id, color); break;
                }
                for (int candidate = 1; candidate <= lastId; candidate++)
                    Check(model.HasHostConnection(candidate) == ReferenceConnection(model, candidate),
                        "Cached connectivity agrees with independent traversal after mutation " + step);
            }
        }

        private static bool ReferenceConnection(GridModel model, int id)
        {
            if (!model.IsAttached(id) || !model.TryGetImitationTarget(id, out var host) ||
                model.CopiedColor(id) != host.Color) return false;
            var seen = new HashSet<int> { id };
            var pending = new Stack<GridModel.Occupant>();
            pending.Push(model.Find(id));
            while (pending.Count > 0)
            {
                var current = pending.Pop();
                foreach (var next in model.Neighbors(current.Column, current.Row))
                {
                    if (next.Id == host.Id) return true;
                    if (next.Color != host.Color && (!model.IsAttached(next.Id) || model.CopiedColor(next.Id) != host.Color)) continue;
                    if (seen.Add(next.Id)) pending.Push(next);
                }
            }
            return false;
        }

        private static void CheckCentralResolution()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var host = ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 0);
                var first = ProgressionChecks.Add(grid, EnemyColor.Yellow, 1, 0);
                var second = ProgressionChecks.Add(grid, EnemyColor.Yellow, 2, 0);
                grid.Model.BeginImitation(first.Id, host.Id); grid.Model.CompleteImitation(first.Id);
                grid.Model.BeginImitation(second.Id, first.Id); grid.Model.CompleteImitation(second.Id);
                var a = first.GetComponent<EnemyAbilities>(); var b = second.GetComponent<EnemyAbilities>();
                a.Tick(0); b.Tick(0); grid.RefreshMimicCoverage();
                int resolutions = grid.MimicCoverageBuildCount, traversals = grid.Model.HostConnectivityBuildCount;
                for (int i = 0; i < 100; i++) { a.Tick(0); b.Tick(0); grid.RefreshMimicCoverage(); }
                Check(grid.MimicCoverageBuildCount == resolutions && grid.Model.HostConnectivityBuildCount == traversals,
                    "All abilities share unchanged mimic resolution and component connectivity");
                Check(grid.TryMove(first.Id, 1, 1), "Disconnect the supporting mimic bridge");
                b.Tick(0);
                Check(!grid.Model.IsAttached(first.Id) && !grid.Model.IsAttached(second.Id) &&
                    grid.MimicCoverageBuildCount == resolutions + 1,
                    "A same-frame bridge removal resolves every dependent detachment once");
                grid.RefreshMimicCoverage();
                Check(grid.MimicCoverageBuildCount == resolutions + 1, "Resolution caches the final post-detachment revision");
            });
        }

        private static void CheckColorInvalidation()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                int initialCalculations = grid.PlayerWeightCalculationCount;
                player.Combat.RefreshColor();
                Check(grid.PlayerWeightCalculationCount == initialCalculations + 1,
                    "Non-Yellow selection calculates only reachable weights, without an unused global fallback");
                int reach = player.Combat.Colors.ColorReachabilityBuildCount, weights = player.Combat.Colors.ColorWeightBuildCount;
                for (int i = 0; i < 100; i++) player.Combat.RefreshColor();
                Check(player.Combat.Colors.ColorReachabilityBuildCount == reach && player.Combat.Colors.ColorWeightBuildCount == weights,
                    "Idle frames reuse reachability and color weights");
                grid.transform.position += Vector3.right * .05f;
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ColorReachabilityBuildCount == ++reach && player.Combat.Colors.ColorWeightBuildCount == weights,
                    "Direct formation movement updates reachability but reuses unchanged column weights");
                player.transform.position += Vector3.right * .05f;
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ColorReachabilityBuildCount == ++reach, "Player motion invalidates reachable movement components");
                red.transform.localScale *= 1.1f;
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ColorReachabilityBuildCount == ++reach, "Collision scale changes invalidate geometry");
                var publicResult = player.Combat.Colors.ReachableShotOrigins(); publicResult.Clear();
                Check(player.Combat.Colors.ReachableShotOrigins().Count > 0 && player.Combat.Colors.ColorReachabilityBuildCount == reach,
                    "Callers cannot corrupt cached reachable intervals");
                ProgressionChecks.Add(grid, EnemyColor.Blue, 1, 0);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ColorWeightBuildCount == weights + 1, "Registration updates cached weights immediately");
                grid.Unregister(red); UnityEngine.Object.DestroyImmediate(red.gameObject);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red && player.Combat.Fire() && player.Combat.ReturnColorPreview == EnemyColor.Blue,
                    "Removing the held color updates the next choice while the shot still fires Red");
            });
        }

        private static void CheckPromotionInvalidation()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                ProgressionChecks.Add(grid, EnemyColor.Red, 0, 2);
                player.Combat.RefreshColor();
                var first = ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 5);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 1, 5);
                grid.RefreshSpecials();
                Check(!first.IsSpecial, "Two Blues wait for a third group member");
                int scans = grid.PromotionScanCount;
                ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 5);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red, "A held Red is valid before the shield group promotes");
                long revision = grid.Model.Revision;
                int weights = player.Combat.Colors.ColorWeightBuildCount;
                grid.RefreshSpecials();
                Check(first.IsSpecial && grid.PromotionScanCount == scans + 1, "A new group member triggers one promotion scan");
                for (int i = 0; i < 100; i++) grid.RefreshSpecials();
                Check(grid.PromotionScanCount == scans + 1, "An unchanged grid skips repeated promotion scans");
                Check(grid.Model.Revision == revision, "Ordinary Blue promotion does not alter model topology");
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red && player.Combat.Colors.ColorWeightBuildCount == weights,
                    "Promotion leaves the held color reachable during the trace");
                SpecialEnemyChecks.FinishSpecialShields(grid);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Red && player.Combat.Colors.ColorWeightBuildCount == weights + 1 &&
                    player.Combat.Fire() && player.Combat.ReturnColorPreview == EnemyColor.Blue,
                    "Shield completion invalidates eligibility for the next choice and leaves the held color loaded");
            });
        }

        private static void CheckYellowPromotion()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var first = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var host = ProgressionChecks.Add(grid, EnemyColor.Red, 1, 0);
                var mimic = ProgressionChecks.Add(grid, EnemyColor.Yellow, 2, 0);
                Check(mimic.GetComponent<EnemyAbilities>().BeginImitation(host), "Yellow starts copying a Red");
                ProgressionChecks.Add(grid, EnemyColor.Yellow, 3, 0);
                ProgressionChecks.Add(grid, EnemyColor.Yellow, 4, 0);
                long revision = grid.Model.Revision;
                grid.RefreshSpecials();
                Check(grid.Model.IsSpecialImitation(mimic.Id) && grid.Model.Revision > revision,
                    "Promoting Yellow completes the pending imitation during the scan");
                int scans = grid.PromotionScanCount;
                grid.RefreshSpecials();
                Check(first.IsSpecial && host.IsSpecial && grid.PromotionScanCount == scans + 1,
                    "The next refresh counts the new imitation toward the Red group");
                grid.RefreshSpecials();
                Check(grid.PromotionScanCount == scans + 1, "Promotion scans stop when the imitation settles");
            });
        }

        private static void CheckHeldYellowFallback()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                ProgressionChecks.Add(grid, EnemyColor.Yellow, 5, 0);
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Yellow, "Hold Yellow before the movement lane closes");
                ProgressionChecks.Add(grid, EnemyColor.Red, 1, 6);
                ProgressionChecks.Add(grid, EnemyColor.Red, 4, 6);
                int calculations = grid.PlayerWeightCalculationCount;
                player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Yellow && grid.PlayerWeightCalculationCount == calculations + 1,
                    "A held Yellow stays loaded outside the reachable movement component");
                calculations = grid.PlayerWeightCalculationCount;
                for (int i = 0; i < 100; i++) player.Combat.RefreshColor();
                Check(player.Combat.Colors.ReadyColor == EnemyColor.Yellow && grid.PlayerWeightCalculationCount == calculations,
                    "Idle frames with a held Yellow reuse reachable weights");
            });
        }

        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Decision cache check failed: " + message); }
    }
}
