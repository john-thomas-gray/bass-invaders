using System;
using System.Collections;
using System.IO;
using UnityEngine;

namespace CandyCruisers
{
    // Only attached by the isolated validation build, never by the game scene.
    public sealed class PerformancePlatformProbe : MonoBehaviour
    {
        public GameObject BluePrefab;
        public GameObject Missile;
        public Sprite Shield;
        public Sprite PlayerSprite;
        private EnemyGrid grid;
        private EnemyDeathBurstPool pool;
        private GridEnemy[] fleet;
        private int allocations;
        private string summary;
        private string ResultPath => Path.Combine(Application.persistentDataPath, "performance-result.txt");

        private IEnumerator Start()
        {
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            try { RunChecks(); }
            catch (Exception error) { Fail(error); yield break; }
            yield return null;
            Capture("performance-shields.png");
            yield return null;
            foreach (var enemy in fleet) EnemyDeathBurst.Create(enemy.Visuals.Body, EnemyColor.Blue, 1, 3, true);
            foreach (var enemy in fleet) enemy.gameObject.SetActive(false);
            yield return new WaitForSecondsRealtime(.5f);
            Capture("performance-dust.png");
            float timeout = Time.realtimeSinceStartup + 8;
            while (pool.AvailableCount != allocations && Time.realtimeSinceStartup < timeout) yield return null;
            try
            {
                Require(pool.AvailableCount == allocations && pool.AllocationCount == allocations,
                    "Live Update returns a complete clear without growing the pool");
                summary += "; live full-formation clear completed without new burst allocation";
                File.WriteAllText(ResultPath, "PASS: " + summary);
                Debug.Log("PASS: " + summary);
            }
            catch (Exception error) { Fail(error); yield break; }
            yield return null;
            Application.Quit(0);
        }

        private void RunChecks()
        {
            grid = new GameObject("Performance test fleet", typeof(EnemyGrid)).GetComponent<EnemyGrid>();
            grid.transform.position = Vector3.up * 3.6f;
            grid.ConfigureAbilities(Missile, Shield);
            fleet = new GridEnemy[GridModel.Columns * GridModel.Rows];
            for (int i = 0; i < fleet.Length; i++)
            {
                var instance = Instantiate(BluePrefab);
                var enemy = instance.GetComponent<GridEnemy>() ?? instance.AddComponent<GridEnemy>();
                enemy.Configure(EnemyColor.Blue, i % GridModel.Columns, i / GridModel.Columns);
                instance.transform.SetParent(grid.transform, false);
                grid.Register(enemy);
                fleet[i] = enemy;
            }
            grid.RefreshSpecials();
            foreach (var enemy in fleet)
            {
                var ability = enemy.GetComponent<EnemyAbilities>();
                ability.Tick(1);
                ability.Suspended = true;
            }
            grid.RefreshSpecials();
            var shield = grid.GroupShield;
            Require(shield.EdgeCount == (GridModel.Columns + GridModel.Rows) * 2 && shield.ContourCount == 1,
                "A full shielded formation has exactly one exterior contour");
            int rebuilds = shield.RebuildCount;
            for (int i = 0; i < 100; i++) shield.Refresh(grid);
            Require(shield.RebuildCount == rebuilds, "Repeated queries reuse the shield mesh");
            var playerRoot = new GameObject("Performance test player", typeof(SpriteRenderer), typeof(PlayerMovement));
            playerRoot.transform.position = Vector3.down * 4.6f;
            var body = playerRoot.GetComponent<SpriteRenderer>();
            body.sprite = PlayerSprite;
            var tongue = new GameObject("Performance test tongue", typeof(LineRenderer), typeof(TongueShot));
            tongue.transform.SetParent(playerRoot.transform, false);
            var player = playerRoot.GetComponent<PlayerMovement>();
            player.Configure(grid, tongue.GetComponent<TongueShot>(), body);
            player.ControlsLocked = true;
            CheckDecisionCaches(player);
            int reachabilityBuilds = player.ColorReachabilityBuildCount;
            int weightBuilds = player.ColorWeightBuildCount;
            int mimicBuilds = grid.MimicCoverageBuildCount;
            pool = grid.gameObject.AddComponent<EnemyDeathBurstPool>();
            pool.Prepare(fleet.Length);
            allocations = pool.AllocationCount;
            var bursts = new EnemyDeathBurst[fleet.Length];
            foreach (int rate in new[] { 30, 60, 120 })
            {
                for (int i = 0; i < bursts.Length; i++)
                    bursts[i] = EnemyDeathBurst.Create(fleet[i].Visuals.Body, EnemyColor.Blue, 1, i + 1, true);
                for (int frame = 0; frame < rate * 7; frame++)
                {
                    player.RefreshColor();
                    grid.RefreshMimicCoverage();
                    foreach (var burst in bursts) if (!burst.Finished) burst.Tick(1f / rate);
                }
                Require(pool.AvailableCount == allocations && pool.AllocationCount == allocations,
                    "Full-formation clears recycle at " + rate + " frames per second");
            }
            Require(player.ColorReachabilityBuildCount == reachabilityBuilds && player.ColorWeightBuildCount == weightBuilds &&
                grid.MimicCoverageBuildCount == mimicBuilds, "Unchanged decisions stay cached at every tested frame rate");
            var sounds = grid.gameObject.AddComponent<SoundEffects>();
            sounds.Muted = true;
            var timer = System.Diagnostics.Stopwatch.StartNew();
            sounds.PrepareGameplay();
            timer.Stop();
            int clips = sounds.GeneratedClipCount;
            for (int i = 1; i <= 6; i++)
            {
                sounds.PlayCue(SoundEffect.EnemyDefeat, SoundEffects.DefeatPitch(i));
                sounds.PlayCue(SoundEffect.ColorClear, ColorClearBarAnimation.TonePitch(i));
                sounds.PlayCue(SoundEffect.BarPowerUp, ColorClearBarAnimation.TonePitch(i));
            }
            Require(clips == 350 && sounds.GeneratedClipCount == clips, "Built-in pitches use prepared clips");
            summary = Application.platform + "; mimic connectivity and color reachability caches verified at 30/60/120 frames per second; 100 shield queries without rebuild; 66-enemy clears at 30/60/120 frames per second without burst allocation; " +
                clips + " prepared clips, " + timer.ElapsedMilliseconds + " ms synthesis, " + sounds.GeneratedSampleBytes + " sample bytes";
        }

        private void CheckDecisionCaches(PlayerMovement player)
        {
            var model = new GridModel();
            model.TryAdd(1, EnemyColor.Blue, 0, 0);
            model.TryAdd(2, EnemyColor.Yellow, 1, 0);
            model.TryAdd(3, EnemyColor.Yellow, 2, 0);
            model.BeginImitation(2, 1); model.CompleteImitation(2);
            model.BeginImitation(3, 2); model.CompleteImitation(3);
            int initialTraversals = model.HostConnectivityBuildCount;
            for (int i = 0; i < 100; i++)
                Require(model.HasHostConnection(2) && model.HasHostConnection(3), "Both mimics retain a host connection");
            Require(model.HostConnectivityBuildCount == initialTraversals + 1, "Connected mimics share one component traversal per revision");
            model.TryMove(2, 1, 1);
            Require(!model.HasHostConnection(2) && !model.HasHostConnection(3), "Movement invalidates both cached connections immediately");
            model.TryMove(2, 1, 0);
            Require(model.HasHostConnection(2) && model.HasHostConnection(3), "Reconnection invalidates cached negative answers");
            player.RefreshColor(); grid.RefreshMimicCoverage();
            int reach = player.ColorReachabilityBuildCount, weights = player.ColorWeightBuildCount;
            int mimics = grid.MimicCoverageBuildCount;
            for (int i = 0; i < 100; i++) { player.RefreshColor(); grid.RefreshMimicCoverage(); }
            Require(player.ColorReachabilityBuildCount == reach && player.ColorWeightBuildCount == weights &&
                grid.MimicCoverageBuildCount == mimics, "Idle decisions reuse reachability, weights and mimic resolution");
            grid.transform.position += Vector3.right * .05f;
            player.RefreshColor();
            Require(player.ColorReachabilityBuildCount == reach + 1, "World-space movement invalidates reachability immediately");
            grid.transform.position -= Vector3.right * .05f;
            player.RefreshColor();
        }

        private static void Capture(string name)
        {
            // The iPhone screenshot API resolves relative names inside persistentDataPath.
            ScreenCapture.CaptureScreenshot(Application.platform == RuntimePlatform.IPhonePlayer ? name :
                Path.Combine(Application.persistentDataPath, name));
        }

        private void Fail(Exception error)
        {
            File.WriteAllText(ResultPath, "FAIL: " + error);
            Debug.LogException(error);
            Application.Quit(1);
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new Exception(message); }
    }
}
