using System;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class TongueReturnChecks
    {
        public static void Run()
        {
            using var palette = new PaletteCheckSettings();
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
            {
                SpecialEnemyChecks.Fixture((grid, player, tongue) => Follow(player, tongue, step));
                SpecialEnemyChecks.Fixture((grid, player, tongue) => Capture(grid, player, tongue, step));
                SpecialEnemyChecks.Fixture((grid, player, tongue) => Miss(player, tongue, step));
            }
            SpecialEnemyChecks.Fixture(WrapAndMagic);
            Debug.Log("Tongue return checks passed: progressive movement delay, bulb alignment, movement wiggle, settling, pause, wrapping, delivery, cancellation and magic exclusion at 30/60/120 frames per second.");
        }

        private static LineRenderer Prepare(PlayerMovement player, TongueShot tongue)
        {
            player.transform.position = Vector3.zero;
            var effect = tongue.gameObject.AddComponent<TongueWiggle>();
            effect.wiggle.enabled = false;
            effect.wiggle.frequency = 1.75f;
            // Use the override's geometry without an unrelated extension wave.
            typeof(TongueShot).GetProperty("WiggleOverride", System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance).SetValue(tongue, effect);
            var line = tongue.GetComponent<LineRenderer>();
            line.useWorldSpace = false;
            Set(tongue, "returnMovementWiggle", 0);
            return line;
        }

        private static void Set(TongueShot tongue, string property, float value)
        {
            using var data = new SerializedObject(tongue);
            data.FindProperty(property).floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Follow(PlayerMovement player, TongueShot tongue, float step)
        {
            var line = Prepare(player, tongue);
            tongue.TryFire(EnemyColor.Red, 12);
            tongue.Tick(12f / 14 + .001f);
            Check(tongue.Retracting, "The fixture is returning");
            float elapsed = 0;
            while (elapsed < .12f - .000001f)
            {
                float dt = Mathf.Min(step, .12f - elapsed);
                player.transform.position += Vector3.right * (5 * dt);
                tongue.Tick(dt);
                elapsed += dt;
            }
            Check(line.GetPosition(0) == Vector3.zero && Mathf.Abs(line.GetPosition(8).x + .15f) < .002f &&
                Mathf.Abs(line.GetPosition(16).x + .3f) < .002f && Mathf.Abs(line.GetPosition(32).x + .6f) < .002f,
                "Each segment follows a progressively older position, with the longest delay at the bulb");
            Check(Mathf.Abs(tongue.TipBulb.transform.localPosition.x - line.GetPosition(32).x) < .0001f,
                "The bulb stays on the delayed shaft endpoint");
            Set(tongue, "returnFollowDelay", .06f); tongue.Draw();
            Check(Mathf.Abs(line.GetPosition(32).x + .3f) < .002f, "Live delay edits resample the existing movement history");
            Set(tongue, "returnFollowDelay", 0); tongue.Draw();
            for (int i = 0; i < line.positionCount; i++) Check(line.GetPosition(i).x == 0, "Zero delay disables trailing");
            Set(tongue, "returnFollowDelay", .12f);
            Set(tongue, "returnMovementWiggle", .1f);
            tongue.Draw();
            float extra = 0;
            for (int i = 1; i < 32; i++) extra += Mathf.Abs(line.GetPosition(i).x + .6f * i / 32);
            Check(extra > .1f && line.GetPosition(0) == Vector3.zero, "Movement adds shaft wiggle without detaching the mouth");
            player.transform.position += Vector3.right * .1f;
            tongue.Draw();
            Check(Mathf.Abs(line.GetPosition(32).x + .7f) < .002f,
                "Movement after the combat tick updates the final rendered mouth and delayed bulb");
            var frozen = new Vector3[line.positionCount];
            line.GetPositions(frozen);
            tongue.Tick(0); tongue.Tick(-1); tongue.Draw();
            for (int i = 0; i < frozen.Length; i++) Check(line.GetPosition(i) == frozen[i], "Pause and redraw preserve the delayed shape");
            Set(tongue, "returnMovementWiggle", 0);
            elapsed = 0;
            while (elapsed < .14f) { tongue.Tick(step); elapsed += step; }
            for (int i = 0; i < line.positionCount; i++) Check(Mathf.Abs(line.GetPosition(i).x) < .0001f,
                "Lag and extra wiggle settle after the player stops");
            // Close to the mouth, the trail converges to the player's current position.
            tongue.Tick((tongue.Length - .35f) / tongue.ReturnSpeed);
            player.transform.position += Vector3.right * .2f;
            tongue.Draw();
            Check(Mathf.Abs(line.GetPosition(line.positionCount - 1).x) < .015f, "The bulb converges before delivery");
            tongue.Cancel();
            tongue.TryFire(EnemyColor.Blue, 12);
            tongue.Tick(12f / 14 + .01f);
            Check(Mathf.Abs(line.GetPosition(line.positionCount - 1).x) < .0001f, "A new shot clears movement history");
            tongue.Tick(2);
            Check(!tongue.Active, "A long frame still completes the return");
        }

        private static void Capture(EnemyGrid grid, PlayerMovement player, TongueShot tongue, float step)
        {
            var line = Prepare(player, tongue);
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
            player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
            tongue.TryFire(EnemyColor.Red, 12);
            for (int i = 0; !tongue.Retracting && i < 1000; i++) tongue.Tick(step, grid);
            Check(tongue.Retracting && tongue.PullingEnemy, "The movement fixture captured its direct target");
            for (int i = 0; tongue.Active && i < 100; i++)
            {
                player.transform.position += Vector3.right * (2 * step);
                tongue.Tick(step, grid);
                if (!tongue.Active || !Application.isPlaying) continue;
                Check(tongue.PulledEnemy != null && Mathf.Abs(tongue.PulledEnemy.localPosition.x -
                    line.GetPosition(line.positionCount - 1).x) < .001f, "The carried enemy follows the delayed bulb");
            }
            Check(!tongue.Active && !tongue.PullingEnemy, "The delayed return delivers the enemy");
        }

        private static void Miss(PlayerMovement player, TongueShot tongue, float step)
        {
            var line = Prepare(player, tongue);
            Set(tongue, "returnMovementWiggle", .1f);
            Set(tongue, "returnFollowDelay", 0);
            tongue.TryFire(EnemyColor.Red, 10);
            tongue.Tick(10f / 14);
            tongue.Tick(step);
            float Peak()
            {
                float peak = 0;
                for (int i = 0; i < line.positionCount; i++) peak = Mathf.Max(peak, Mathf.Abs(line.GetPosition(i).x));
                return peak;
            }
            Check(tongue.Retracting && Peak() > .08f && line.GetPosition(0) == Vector3.zero &&
                line.GetPosition(line.positionCount - 1).x == 0 && tongue.TipBulb.transform.localPosition.x == 0,
                "A stationary missed shot wiggles on return even with follow delay disabled, preserving both attachments");
            var frozen = new Vector3[line.positionCount];
            line.GetPositions(frozen);
            tongue.Tick(0); tongue.Draw();
            for (int i = 0; i < frozen.Length; i++) Check(line.GetPosition(i) == frozen[i], "A frozen miss holds its wiggle phase");
            tongue.Tick(.037f);
            float change = 0;
            for (int i = 0; i < frozen.Length; i++) change += Vector3.Distance(line.GetPosition(i), frozen[i]);
            Check(change > .1f && player.transform.position == Vector3.zero, "The miss animation advances without player movement");
            tongue.Tick((tongue.Length - .02f) / tongue.ReturnSpeed);
            Check(Peak() < .006f, "The miss wiggle shrinks safely as the tongue reaches the mouth");
            Set(tongue, "returnMovementWiggle", 0); tongue.Draw();
            Check(Peak() == 0, "The live return wiggle control also controls stationary misses");
            tongue.Tick(1);
            Check(!tongue.Active, "A wiggling miss completes normally");
        }

        private static void WrapAndMagic(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            var line = Prepare(player, tongue);
            player.transform.position = Vector3.right * 2.9f;
            tongue.TryFire(EnemyColor.Blue, 12);
            tongue.Tick(12f / 14 + .001f);
            player.transform.position = Vector3.right * -2.9f;
            tongue.Tick(.02f);
            Check(Mathf.Abs(line.GetPosition(line.positionCount - 1).x + .2f) < .001f,
                "Wrapping preserves the short movement path instead of stretching across the screen");
            tongue.Cancel();
            tongue.TryFire(EnemyColor.Blue, 12, true);
            tongue.Tick(12f / 56 + .01f);
            player.transform.position += Vector3.right * .3f;
            tongue.Tick(.01f);
            for (int i = 0; i < line.positionCount; i++) Check(Mathf.Abs(line.GetPosition(i).x) < .0001f,
                "Magic shots retain their current movement");
        }

        private static void Check(bool passed, string message)
        { if (!passed) throw new Exception("Tongue return check failed: " + message); }
    }
}
