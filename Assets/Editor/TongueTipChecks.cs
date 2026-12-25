using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class TongueTipChecks
    {
        public static void Run()
        {
            CheckCollisions();
            CheckImpact();
            CheckLifecycle();
            CheckRendering();
            Debug.Log("Tongue tip checks passed: visible bulb, endpoint tracking, normal/magic shots, restart, recovery, fatal hit and cleanup.");
        }

        public static void CheckCollisions()
        {
            foreach (bool magic in new[] { false, true })
            foreach (bool reverse in new[] { false, true })
            foreach (bool matchRight in new[] { false, true })
            foreach (float offset in new[] { -.01f, 0, .01f })
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120, .5f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                GridEnemy left, right;
                if (reverse)
                {
                    right = ProgressionChecks.Add(grid, matchRight ? EnemyColor.Red : EnemyColor.Blue, 2, 2);
                    left = ProgressionChecks.Add(grid, matchRight ? EnemyColor.Blue : EnemyColor.Red, 1, 2);
                }
                else
                {
                    left = ProgressionChecks.Add(grid, matchRight ? EnemyColor.Blue : EnemyColor.Red, 1, 2);
                    right = ProgressionChecks.Add(grid, matchRight ? EnemyColor.Red : EnemyColor.Blue, 2, 2);
                }
                ProgressionChecks.Add(grid, EnemyColor.Purple, 4, 0);
                float center = (left.HitBounds.center.x + right.HitBounds.center.x) * .5f;
                Check(TongueShot.NormalHitRadius * 2 > right.HitBounds.min.x - left.HitBounds.max.x,
                    "Default collision width bridges the gutter");
                player.transform.position = new Vector3(center + offset, -4.6f, 0);
                int expected = !magic || offset == 0 ? (matchRight ? right.Id : left.Id) :
                    (offset < 0 ? left.Id : right.Id);
                int contacts = 0;
                grid.Combat.MatchCleared += (count, all, weight) => contacts++;
                tongue.TryFire(EnemyColor.Red, 10, magic);
                for (int i = 0; tongue.Active && i < 1000; i++) tongue.Tick(step, grid);
                Check(!tongue.Active && grid.Model.Find(expected) == null && grid.Model.Count == 2 && contacts == 1,
                    "Gutter shot picks one target across frames, preferring matching color at center; magic=" + magic +
                    ", reverse=" + reverse + ", matchRight=" + matchRight + ", offset=" + offset + ", step=" + step);
                if (magic)
                {
                    tongue.TryFire(EnemyColor.Red, 10, true);
                    tongue.Tick(1, grid);
                    Check(grid.Model.Count == 1 && contacts == 2, "A new magic shot can hit the surviving neighbor");
                }
            });
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120, .5f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var lower = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
                ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                player.transform.position = new Vector3(lower.transform.position.x, -4.6f, 0);
                tongue.TryFire(EnemyColor.Red, 10, true);
                for (int i = 0; tongue.Active && i < 1000; i++) tongue.Tick(step, grid);
                Check(grid.Model.Count == 0, "Magic still pierces successive rows, including during long frames");
            });
            Debug.Log("Tongue collision checks passed: shared width, gutters, color ties, registration order, one target per row, refire and piercing at 30/60/120 Hz and long frames.");
        }

        private static void CheckImpact()
        {
            using var palette = new PaletteCheckSettings();
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
            foreach (bool magic in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
                int id = target.Id;
                ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
                player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
                tongue.TryFire(EnemyColor.Red, 10, magic);
                for (int i = 0; grid.Model.Find(id) != null && i < 600; i++) tongue.Tick(step, grid);
                var bulb = tongue.TipBulb.transform;
                float diameter = tongue.GetComponent<LineRenderer>().endWidth * TongueShot.TipBulbWidthMultiplier;
                Check(grid.Model.Find(id) == null && tongue.Active && bulb.localScale.x > diameter * 1.3f &&
                    bulb.localScale.y < diameter * .7f,
                    "Contact compresses the bulb vertically and widens it horizontally");
                Check(Mathf.Abs(bulb.localPosition.y + bulb.localScale.y / 2 - tongue.Length - diameter * .7f) < .0001f,
                    "The squash keeps its leading edge anchored at the contact reach");
                var compressed = bulb.localScale;
                tongue.Tick(0); tongue.Tick(-1); tongue.Draw();
                Check(bulb.localScale == compressed, "Pause and redraw preserve the impact pose");
                tongue.Tick(.05f);
                Check(bulb.localScale.y > compressed.y && bulb.localScale.x < compressed.x,
                    "The impact eases back toward the existing tongue shape");
                tongue.Tick(TongueShot.BulbImpactSeconds - .05f);
                Check(!tongue.Active || Mathf.Abs(bulb.localScale.x - tongue.GetComponent<LineRenderer>().endWidth *
                    TongueShot.TipBulbWidthMultiplier) < .0001f,
                    "The bulb completes recovery at the configured impact duration");
                tongue.Cancel();
                tongue.TryFire(EnemyColor.Red, 10);
                tongue.Tick(.01f);
                Check(Mathf.Abs(bulb.localScale.x - tongue.GetComponent<LineRenderer>().endWidth * TongueShot.TipBulbWidthMultiplier) < .0001f,
                    "A fresh shot does not inherit the previous impact squash");
                tongue.Cancel();
            });
            Debug.Log("Tongue bulb impact checks passed: normal and piercing contacts, anchored reach, recovery, pause, refire and frame rates.");
        }

        private static void CheckLifecycle()
        {
            bool invincible = DeveloperOptions.PlayerInvincible;
            DeveloperOptions.PlayerInvincible = false;
            try
            {
                foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120, .5f })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                    tongue.Draw();
                    var bulb = tongue.TipBulb;
                    player.ResetForRun();
                    Check(!bulb.enabled, "Starting a run cannot enable an idle tongue bulb");
                    foreach (bool magic in new[] { false, true })
                    {
                        Check(tongue.TryFire(EnemyColor.Red, 3, magic), "A fresh shot can fire");
                        tongue.Tick(.02f);
                        Check(bulb.enabled && bulb.transform.localPosition.y > tongue.Length,
                            "The bulb follows the extending endpoint");
                        tongue.Tick(0);
                        Check(bulb.enabled, "Pausing preserves an active bulb");
                        tongue.Tick(10);
                        Check(!tongue.Active && !bulb.enabled, "A completed return removes the bulb");
                        tongue.TryFire(EnemyColor.Red, 3, magic);
                        tongue.Tick(.02f);
                        Check(player.Survival.Hit(true), "A recoverable hit interrupts the shot");
                        Check(!tongue.Active && !bulb.enabled, "Damage cancels the bulb immediately");
                        for (float time = 0; time < 4; time += step)
                        {
                            player.Survival.TickSurvival(step);
                            Check(!bulb.enabled, "Respawn and invulnerability flashing cannot resurrect the canceled bulb");
                        }
                        Check(player.Survival.Alive && !player.Survival.Invulnerable, "Recovery still completes");
                    }
                    tongue.TryFire(EnemyColor.Red, 3);
                    tongue.Tick(.05f);
                    player.Survival.PrepareFatalDefeat();
                    Check(!tongue.Active && !bulb.enabled && CharacterVisuals.Ensure(player.gameObject).Body.enabled,
                        "The fatal fade keeps player artwork but not the canceled tongue");
                    player.ResetForRun();
                    Check(!bulb.enabled, "Restart cannot leave a colored circle at the previous endpoint");
                });
            }
            finally { DeveloperOptions.PlayerInvincible = invincible; }
        }

        public static void CheckRendering()
        {
            foreach (var size in new[] { new Vector2Int(1280, 720), new Vector2Int(390, 844), new Vector2Int(1206, 2622) })
            foreach (bool magic in new[] { false, true })
            foreach (bool returning in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var line = tongue.GetComponent<LineRenderer>();
                line.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Tongue.mat");
                line.useWorldSpace = false;
                line.startWidth = .075f;
                line.endWidth = .11f;
                line.sortingOrder = 19;
                tongue.TryFire(EnemyColor.Red, 4, magic);
                if (returning)
                {
                    tongue.Tick(4f / (magic ? 56 : 14));
                    tongue.SetReturnColor(EnemyColor.Red, true);
                    tongue.Tick(tongue.RemainingReturnSeconds * .75f);
                    tongue.Draw();
                }
                else tongue.Tick(magic ? .025f : .1f);
                foreach (var child in tongue.GetComponentsInChildren<Transform>()) child.gameObject.layer = 31;
                var cameraObject = new GameObject("Tongue tip render camera", typeof(Camera));
                var view = cameraObject.GetComponent<Camera>();
                view.enabled = false;
                view.orthographic = true;
                view.orthographicSize = 6;
                view.transform.position = new Vector3(0, 0, -10);
                view.clearFlags = CameraClearFlags.SolidColor;
                view.backgroundColor = Color.black;
                view.cullingMask = 1 << 31;
                var target = new RenderTexture(size.x, size.y, 24);
                var pixels = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                var previous = RenderTexture.active;
                try
                {
                    view.targetTexture = target;
                    view.aspect = (float)size.x / size.y;
                    view.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                    pixels.Apply();
                    var center = view.WorldToScreenPoint(tongue.TipBulb.transform.position);
                    int row = Mathf.RoundToInt(center.y);
                    Check(pixels.GetPixel(Mathf.RoundToInt(center.x), row).maxColorComponent > .85f,
                        "The bulb has an opaque center instead of a faint translucent disc");
                    int width = 0;
                    for (int x = Mathf.RoundToInt(center.x) - 60; x <= center.x + 60; x++)
                        if (pixels.GetPixel(x, row).maxColorComponent > .3f) width++;
                    float shaftPixels = line.endWidth * size.y / (2 * view.orthographicSize);
                    Directory.CreateDirectory("TestResults");
                    File.WriteAllBytes("TestResults/tongue-tip-" + size.x + "x" + size.y + (magic ? "-magic" : "") +
                        (returning ? "-returning-rainbow" : "") + ".png",
                        pixels.EncodeToPNG());
                    Check(width >= shaftPixels * 1.7f,
                        "Rendered bulb is visibly wider than the shaft at " + size + ", magic=" + magic + ": " + width);
                    if (returning)
                    {
                        var midpoint = view.WorldToScreenPoint(tongue.transform.position + Vector3.up * (tongue.Length * .5f));
                        var tint = pixels.GetPixel(Mathf.RoundToInt(midpoint.x), Mathf.RoundToInt(midpoint.y));
                        Check(tint.g > tint.r + .2f && tint.g > tint.b + .2f,
                            "At 75% retraction the tongue visibly renders the new rainbow's green midpoint at " + size);
                    }
                    tongue.Cancel();
                    player.ResetForRun();
                    view.Render();
                    pixels.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                    pixels.Apply();
                    Check(Array.TrueForAll(pixels.GetPixels32(), pixel => pixel.r == 0 && pixel.g == 0 && pixel.b == 0),
                        "No tongue pixels survive cancellation and restart");
                }
                finally
                {
                    view.targetTexture = null;
                    RenderTexture.active = previous;
                    UnityEngine.Object.DestroyImmediate(pixels);
                    UnityEngine.Object.DestroyImmediate(target);
                    UnityEngine.Object.DestroyImmediate(cameraObject);
                }
            });
        }

        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Tongue tip check failed: " + message); }
    }
}
