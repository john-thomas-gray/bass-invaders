using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class TongueWiggleChecks
    {
        public static void Run()
        {
            using var fixture = new PaletteCheckSettings();
            foreach (int fps in new[] { 30, 60, 120 })
            foreach (bool magic in new[] { false, true })
            {
                SpecialEnemyChecks.Fixture((_, _, tongue) => Extension(tongue, magic, 1f / fps));
                SpecialEnemyChecks.Fixture((grid, player, tongue) => Contact(grid, player, tongue, magic, 1f / fps));
            }
            SpecialEnemyChecks.Fixture(LiveDimensions);
            SpecialEnemyChecks.Fixture(Override);
            Debug.Log("Tongue wiggle checks passed: wave decay, final stretch, contact, piercing, replay and channel overrides.");
        }

        private static LineRenderer Prepare(TongueShot tongue)
        {
            var line = tongue.GetComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.startWidth = .075f;
            line.endWidth = .11f;
            return line;
        }

        private static float Amplitude(LineRenderer line)
        {
            float peak = 0;
            for (int i = 0; i < line.positionCount; i++)
                peak = Mathf.Max(peak, Mathf.Abs(line.GetPosition(i).x));
            return peak;
        }

        private static float Stretch(TongueShot tongue)
        {
            var scale = tongue.TipBulb.transform.localScale;
            return scale.y / scale.x;
        }

        private static void Extension(TongueShot tongue, bool magic, float step)
        {
            var line = Prepare(tongue);
            tongue.TryFire(EnemyColor.Red, 10, magic);
            float rate = magic ? 56 : 14;
            float At(float length)
            {
                while (length - tongue.Length > rate * step) tongue.Tick(step);
                tongue.Tick((length - tongue.Length) / rate);
                Check(Mathf.Abs(tongue.Length - length) < .0001f && line.GetPosition(0) == Vector3.zero &&
                    line.GetPosition(line.positionCount - 1) == Vector3.up * tongue.Length &&
                    tongue.TipBulb.transform.localPosition.x == 0, "Wave preserves both endpoints and flight speed");
                return Amplitude(line);
            }
            float early = At(1.5f), middle = At(4.5f), late = At(8);
            Check(early > .17f && middle > .09f && middle < early && late > 0 && late < (magic ? .02f : .01f),
                $"Wave fades with distance (magic={magic}, amplitudes={early}, {middle}, {late})");
            Check(At(9) < .00001f && Stretch(tongue) == 1, "Straight at 90 percent");
            Check(At(9.5f) == 0 && Mathf.Approximately(Stretch(tongue), 1.125f), "Stretch grows over the final tenth");
            Check(At(9.99f) == 0 && Stretch(tongue) > 1.24f &&
                line.widthCurve.Evaluate(.5f) < (line.startWidth + line.endWidth) * .48f, "The shaft narrows under tension");
            float leadingEdge = tongue.TipBulb.transform.localPosition.y + tongue.TipBulb.transform.localScale.y * .5f;
            Check(Mathf.Approximately(leadingEdge, tongue.Length + line.endWidth * TongueShot.TipBulbWidthMultiplier * .7f),
                "The tip stretches toward the mouth without gaining reach");
            tongue.Tick(.05f);
            Check(tongue.Retracting && (magic ? Amplitude(line) == 0 : Amplitude(line) > .05f) && Stretch(tongue) < 1.25f,
                "A normal miss wiggles while relaxing; magic retains its return shape");
            tongue.Cancel();
            tongue.TryFire(EnemyColor.Red, 10);
            Check(AtStart() && Stretch(tongue) == 1, "New shot restores shape after cancellation");
            bool AtStart() => line.widthCurve.length == 2 && Mathf.Approximately(line.startWidth, .075f);
        }

        private static void Contact(EnemyGrid grid, PlayerMovement player, TongueShot tongue, bool magic, float step)
        {
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            int id = target.Id;
            ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 0);
            player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
            var line = Prepare(tongue);
            var effect = tongue.gameObject.AddComponent<TongueWiggle>();
            effect.wiggle.wiggleOnRetract = true;
            effect.WiggleFor(0);
            tongue.TryFire(EnemyColor.Red, 10, magic);
            for (int i = 0; i < 120 && grid.Model.Find(id) != null; i++) tongue.Tick(step, grid);
            Check(grid.Model.Find(id) == null && tongue.Active && !tongue.Retracting && tongue.PullingEnemy != magic &&
                Amplitude(line) == 0 && Stretch(tongue) < 1, "A real hit straightens the shaft and squashes the bulb, including piercing magic");
            while (tongue.Active && !tongue.Retracting) tongue.Tick(step, grid);
            tongue.Tick(tongue.RemainingReturnSeconds * .5f, grid);
            Check(tongue.Retracting && Amplitude(line) == 0,
                "Hit stays taut even with Wiggle on Retract enabled");
            tongue.Tick(1, grid);
            tongue.TryFire(EnemyColor.Red, 10);
            tongue.Tick(.1f);
            Check(Amplitude(line) > .16f && Stretch(tongue) == 1, "Contact state is per shot");
        }

        private static void LiveDimensions(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            using var palette = new PaletteCheckSettings();
            using var data = new SerializedObject(GamePalette.EditorSettings);
            var reach = data.FindProperty("tongueMaxLength");
            var start = data.FindProperty("tongueBaseWidth");
            var end = data.FindProperty("tongueEndWidth");
            var line = Prepare(tongue);
            ProgressionChecks.Add(grid, EnemyColor.Red, 1, 2);
            player.Combat.RefreshColor(true);
            int turns = 0;
            tongue.RetractionStarted += () => turns++;
            Check(player.Combat.Fire(), "Gameplay can launch a live shot");
            tongue.Tick(.2f);
            reach.floatValue = 2;
            data.ApplyModifiedPropertiesWithoutUndo();
            tongue.Draw();
            Check(tongue.Length == 2 && turns == 0 && new PlaytestObservation(grid, player).Best == 0,
                "A shorter reach clips the frozen preview and excludes unreachable targets without firing events");
            tongue.Tick(.02f);
            Check(turns == 1 && tongue.Retracting && Mathf.Approximately(tongue.Length, 1.6f),
                "Shortening an extending shot produces one return from the new limit");
            reach.floatValue = 10;
            data.ApplyModifiedPropertiesWithoutUndo();
            tongue.Tick(.02f);
            Check(turns == 1 && Mathf.Approximately(tongue.Length, 1.2f),
                "A length edit cannot move a returning tongue back out");
            tongue.Cancel();
            tongue.TryFire(EnemyColor.Red, true);
            tongue.Tick(10f / 56 + .1875f);
            start.floatValue = .12f;
            end.floatValue = .18f;
            data.ApplyModifiedPropertiesWithoutUndo();
            tongue.Draw();
            Check(Mathf.Approximately(line.startWidth, .132f) && Mathf.Approximately(line.endWidth, .198f),
                "Width edits retain the current magic-to-normal blend");
            tongue.Cancel();
            tongue.TryFire(EnemyColor.Red, 3);
            Check(Mathf.Approximately(tongue.RemainingReturnSeconds * tongue.ReturnSpeed, 3),
                "A deliberately sized preview shot keeps its specified length");
        }

        private static void Override(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            // Isolate the optional palette wave from the ordinary missed-shot feedback.
            using (var shot = new SerializedObject(tongue))
            {
                shot.FindProperty("returnMovementWiggle").floatValue = 0;
                shot.ApplyModifiedPropertiesWithoutUndo();
            }
            var line = Prepare(tongue);
            var effect = player.gameObject.AddComponent<TongueWiggle>();
            effect.wiggle.amplitude = .04f;
            effect.wiggle.pinTip = false;
            effect.wiggle.frequency = 1.25f;
            effect.wiggle.wiggleOnRetract = true;
            tongue.TryFire(EnemyColor.Red, 10);
            tongue.Tick(.1f);
            effect.BeginWiggle();
            tongue.Draw();
            float tip = line.GetPosition(line.positionCount - 1).x;
            Check(effect.IsActive && Mathf.Abs(tip) > .03f && tip == tongue.TipBulb.transform.localPosition.x,
                "The object override follows the unpinned tip");
            using var data = new SerializedObject(GamePalette.EditorSettings);
            var channel = data.FindProperty("channels").GetArrayElementAtIndex(0).FindPropertyRelative("wiggle");
            channel.FindPropertyRelative("amplitude").floatValue = .12f;
            data.FindProperty("wiggleChannel").intValue = 1;
            data.ApplyModifiedPropertiesWithoutUndo();
            effect.EndWiggle();
            tongue.Draw();
            float linked = Amplitude(line);
            effect.wiggleChannel = 1;
            effect.WiggleFor(0);
            tongue.Draw();
            Check(linked > .09f && linked < .12f && Amplitude(line) == linked, "Same-channel event joins the wave once");
            effect.wiggleChannel = 0;
            tongue.Tick(10f / 14 - .1f + .04f);
            Check(tongue.Retracting && Amplitude(line) > .005f, "Optional wave returns after a miss");
            effect.EndWiggle();
            tongue.Draw();
            Check(Amplitude(line) == 0, "Ending an event resumes Player Shot settings");
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new System.Exception("Tongue wiggle check failed: " + message);
        }
    }
}
