using System;
using System.Diagnostics;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CandyCruisers.Editor
{
    public static class PerformanceChecks
    {
        public static void Run()
        {
            using var soundSettings = new MetronomeCheckSettings();
            DecisionCacheChecks.Run();
            CheckShieldCache();
            CheckPreparedSounds();
            CheckBurstReuse();
            CheckFullFormationPool();
            Debug.Log("Performance checks passed: shield invalidation, prepared sound variants, pooled effect ownership and reset.");
        }

        private static bool runtimeChecked;
        public static void RunRuntime()
        {
            if (runtimeChecked) return;
            runtimeChecked = true;
            DecisionCacheChecks.Run();
            CheckShieldCache();
            CheckBurstReuse();
            CheckSharedSoundBank();
            Debug.Log("Runtime performance checks passed: same-frame shield state and pooled effect cancellation.");
        }

        private static void CheckSharedSoundBank()
        {
            var first = new GameObject("First prepared bank", typeof(SoundEffects));
            var second = new GameObject("Second prepared bank", typeof(SoundEffects));
            try
            {
                var a = first.GetComponent<SoundEffects>();
                var b = second.GetComponent<SoundEffects>();
                a.PrepareGameplay(); b.PrepareGameplay();
                var clip = a.GetClip(SoundEffect.EnemyDefeat);
                Check(clip == b.GetClip(SoundEffect.EnemyDefeat), "Sessions share immutable prepared clips");
                UnityEngine.Object.DestroyImmediate(first);
                Check(clip != null && b.GetClip(SoundEffect.EnemyDefeat) == clip,
                    "Closing one session cannot invalidate another session's prepared clips");
            }
            finally
            {
                if (first != null) UnityEngine.Object.DestroyImmediate(first);
                UnityEngine.Object.DestroyImmediate(second);
            }
        }

        private static void CheckShieldCache()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var first = ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 0);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 1, 0);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                grid.RefreshSpecials();
                SpecialEnemyChecks.FinishSpecialShields(grid);
                var shield = grid.GroupShield;
                int rebuilds = shield.RebuildCount;
                int edges = shield.EdgeCount;
                for (int i = 0; i < 100; i++) shield.Refresh(grid);
                Check(shield.RebuildCount == rebuilds && shield.EdgeCount == edges,
                    "Unchanged shield queries do not rebuild or upload geometry");
                grid.transform.position += Vector3.right;
                shield.Refresh(grid);
                Check(shield.RebuildCount == rebuilds, "Moving the formation preserves its local shield mesh");
                grid.SetColor(first.Id, EnemyColor.Red);
                shield.Refresh(grid);
                Check(shield.RebuildCount == rebuilds + 1, "Same-frame identity changes invalidate shield geometry");
                Check(!shield.Protects(first.Id), "Cached protection cannot survive a color change");
                rebuilds = shield.RebuildCount;
                grid.Unregister(first);
                shield.Refresh(grid);
                Check(shield.RebuildCount == rebuilds + 1, "Removal invalidates the exact state snapshot");
            });
        }

        private static void CheckPreparedSounds()
        {
            var root = new GameObject("Prepared sound fixture", typeof(SoundEffects), typeof(GameplayMusicPlayer));
            var custom = AudioClip.Create("Prepared custom key", 4410, 1, 44100, false);
            try
            {
                var sounds = root.GetComponent<SoundEffects>();
                root.GetComponent<GameplayMusicPlayer>().Source.clip = custom;
                var music = new SerializedObject(root.GetComponent<GameplayMusicPlayer>());
                var timer = Stopwatch.StartNew();
                sounds.PrepareGameplay();
                timer.Stop();
                int count = sounds.GeneratedClipCount;
                Check(count > 0, "Preparation creates the generated bank");
                for (int tonic = 0; tonic < 12; tonic++)
                {
                    music.FindProperty("customTrackRelativeMajorTonic").intValue = tonic;
                    music.ApplyModifiedPropertiesWithoutUndo();
                    foreach (SoundEffect effect in Enum.GetValues(typeof(SoundEffect)))
                    {
                        if (!SoundEffects.IsPlayableEffect(effect)) continue;
                        Check(sounds.PlayCue(effect), "Prepared default cue plays: " + effect);
                    }
                    for (int i = 1; i <= 6; i++)
                    {
                        sounds.PlayCue(SoundEffect.EnemyDefeat, SoundEffects.DefeatPitch(i));
                        sounds.PlayCue(SoundEffect.ColorClear, ColorClearBarAnimation.TonePitch(i));
                        sounds.PlayCue(SoundEffect.BarPowerUp, ColorClearBarAnimation.TonePitch(i));
                    }
                }
                sounds.PrepareGameplay();
                Check(sounds.GeneratedClipCount == count, "All built-in cue/key/pitch variants hit the prepared cache");
                Debug.Log($"Prepared sound bank: {count} clips, {timer.ElapsedMilliseconds} ms startup work, {sounds.GeneratedSampleBytes / (1024.0 * 1024):F2} MiB sample data.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(custom); }
        }

        private static void CheckBurstReuse()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var enemy = ProgressionChecks.Add(grid, EnemyColor.Purple, 0, 0);
                var pool = grid.gameObject.AddComponent<EnemyDeathBurstPool>();
                pool.Prepare(2);
                int allocations = pool.AllocationCount;
                var first = EnemyDeathBurst.Create(enemy.Visuals.Body, EnemyColor.Purple, 3, 4, true, true);
                first.Tick(10);
                Check(first.Finished && pool.AvailableCount == 3, "A finished burst stays leased until its cue releases it");
                var other = EnemyDeathBurst.Create(enemy.Visuals.Body, EnemyColor.Red, 1, 1, true);
                Check(first != other, "Another kill cannot reuse a burst before cue completion");
                first.Release();
                first.Release();
                var reused = EnemyDeathBurst.Create(enemy.Visuals.Body, EnemyColor.Blue, 1, 2, true);
                Check(first == reused && !reused.Finished && reused.Exploded && reused.Multiplier == 2,
                    "A pooled burst resets completion, age, depth and multiplier");
                Check(pool.AllocationCount == allocations, "A prewarmed overlapping clear allocates no new bursts");
                other.Tick(10); reused.Tick(10);
                Check(pool.AvailableCount == 4, "Every lease returns exactly once");
                var cue = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, enemy.Visuals.Body, EnemyColor.Purple, 1, 2, true);
                if (Application.isPlaying) UnityEngine.Object.DestroyImmediate(cue.gameObject);
                else { cue.Finish(); UnityEngine.Object.DestroyImmediate(cue.gameObject); }
                Check(pool.AvailableCount == 4, "Completing or cancelling a cue returns its burst lease");
                var closing = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, enemy.Visuals.Body, EnemyColor.Purple, 1, 2, true);
                var storageField = typeof(EnemyDeathBurstPool).GetField("storage",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var storage = (Transform)storageField.GetValue(pool);
                UnityEngine.Object.DestroyImmediate(storage.gameObject);
                closing.Finish();
                Check((Transform)storageField.GetValue(pool) == null,
                    "Returning a lease after storage destruction never recreates objects during scene teardown");
                UnityEngine.Object.DestroyImmediate(closing.gameObject);
            });
        }

        private static void CheckFullFormationPool()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var enemy = ProgressionChecks.Add(grid, EnemyColor.Purple, 0, 0);
                var pool = grid.gameObject.AddComponent<EnemyDeathBurstPool>();
                int capacity = GridModel.Columns * GridModel.Rows;
                var timer = Stopwatch.StartNew();
                pool.Prepare(capacity);
                timer.Stop();
                var bursts = new EnemyDeathBurst[capacity];
                for (int cycle = 0; cycle < 2; cycle++)
                {
                    for (int i = 0; i < capacity; i++)
                        bursts[i] = EnemyDeathBurst.Create(enemy.Visuals.Body, EnemyColor.Purple, i + 1, i + 1, true);
                    Check(pool.AllocationCount == capacity * 2, "Full-formation clears reuse prewarmed effects");
                    foreach (var burst in bursts) burst.Tick(20);
                    Check(pool.AvailableCount == capacity * 2, "Full-formation clears return every effect");
                }
                Debug.Log($"Death effect pool: {capacity} normal and {capacity} color-clear bursts, {timer.ElapsedMilliseconds} ms startup work; two full clears without additional burst allocation.");
            });
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Performance check failed: " + message); }
    }
}
