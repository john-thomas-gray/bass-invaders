using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class FleetTickChecks
    {
        private static void CheckSpecialOnlyMovement()
        {
            foreach (int rate in new[] { 1, 30, 60, 120 })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var greens = Enumerable.Range(0, 3).Select(column =>
                        ProgressionChecks.Add(grid, EnemyColor.Green, column, 0)).ToArray();
                    grid.RefreshSpecials();
                    SpecialGreenTempoChecks.Activate(greens[0]);
                    var movement = grid.GetComponent<EnemyGridMovement>();
                    var pulses = new List<int>();
                    movement.GreenPulsed += pulses.Add;
                    double duration = AbilityBeatClock.DefaultBeatSeconds * 6;
                    int frames = rate == 1 ? 1 : (int)Math.Ceiling(duration * rate);
                    float expected = movement.CurrentSpeed * (float)duration;
                    for (int frame = 0; frame < frames; frame++) movement.Tick(duration / frames);
                    Check(Mathf.Abs(grid.transform.position.x - expected) < .0001f &&
                        pulses.SequenceEqual(Enumerable.Range(0, 6).Select(i => greens[i % 3].Id)),
                        "Special-only fleets retain ordinary movement and fair beat rotation across frame rates");
                    Check(greens[0].GetComponent<EnemyAbilities>().GreenTempoActive,
                        "Movement preserves the special tempo activation");
                    grid.SetColor(greens[0].Id, EnemyColor.Red);
                    greens[0].GetComponent<EnemyAbilities>().Tick(0);
                    Check(grid.MovementGreenCount == 2 && movement.CurrentSpeed > 0,
                        "Recolored Greens leave the movement roster");
                    foreach (var green in greens.Skip(1))
                    {
                        grid.SetColor(green.Id, EnemyColor.Red);
                        green.GetComponent<EnemyAbilities>().Tick(0);
                    }
                    var position = grid.transform.position;
                    int count = pulses.Count;
                    movement.Tick(duration);
                    Check(movement.CurrentSpeed == 0 && grid.transform.position == position && pulses.Count == count,
                        "Removing the last Green stops movement and pulses");
                });
        }

        public static void Run()
        {
            CheckSpecialOnlyMovement();
            foreach (int frames in new[] { 1, 60, 600 })
            {
                var root = new GameObject("Fleet tick fixture", typeof(EnemyGrid), typeof(EnemyGridMovement));
                try
                {
                    var grid = root.GetComponent<EnemyGrid>();
                    var movement = root.GetComponent<EnemyGridMovement>();
                    grid.Model.TryAdd(1, EnemyColor.Green, 0, 0);
                    grid.Model.TryAdd(2, EnemyColor.Green, 1, 0);
                    grid.Model.TryAdd(3, EnemyColor.Green, 2, 0);
                    var pulses = new List<int>();
                    movement.GreenPulsed += pulses.Add;
                    float beat = FullSetCelebration.StepDuration;
                    movement.Tick(beat * .5);
                    Check(root.transform.position.x == 0 && pulses.Count == 0, "Fleet holds still between beats");
                    for (int i = 0; i < frames; i++) movement.Tick(12.0 * beat / frames);
                    float expectedTravel = movement.CurrentSpeed * beat * 12;
                    Check(Mathf.Abs(root.transform.position.x - expectedTravel) < .0001f,
                        $"Every-beat movement preserves full travel across frame sizes: expected {expectedTravel}, got {root.transform.position.x}");
                    Check(pulses.SequenceEqual(Enumerable.Range(0, 12).Select(i => i % 3 + 1)), "Every Green pulses once before any repeats");
                    grid.Model.Remove(1);
                    grid.Model.SetColor(2, EnemyColor.Blue);
                    movement.Tick(beat);
                    Check(pulses.Last() == 3 && pulses.Count == 13, "Dead and converted Greens leave the rotation");
                    movement.Tick(beat * .25);
                    movement.enabled = false;
                    movement.Tick(100);
                    Check(pulses.Count == 13, "Pause cannot accrue movement");
                    movement.enabled = true;
                    movement.Tick(beat * 1.75);
                    Check(pulses.Count == 15, "Resume preserves partial beat progress");
                    movement.Tick(beat * .25);
                    movement.ResetSweep();
                    movement.Tick(beat * .5);
                    Check(root.transform.position.x == 0 && pulses.Count == 15, "New wave discards previous partial movement");
                    grid.Model.TryAdd(4, EnemyColor.Green, 0, 0);
                    movement.Tick(4 * beat);
                    Check(pulses.Skip(15).SequenceEqual(new[] { 4, 3, 4, 3 }), "New Greens join deterministic row order after reset");
                    Check(grid.Model.TryAdd(5, EnemyColor.Green, 3, 0), "New Green occupies an empty cell");
                    movement.Tick(2 * beat);
                    Check(pulses.Skip(19).SequenceEqual(new[] { 5, 4 }), "A joining Green gets a turn before an earlier Green repeats");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            foreach (int frames in new[] { 1, 30, 60, 120 })
            {
                var root = new GameObject("Slower full-distance fixture", typeof(EnemyGrid), typeof(EnemyGridMovement));
                try
                {
                    root.GetComponent<EnemyGrid>().Model.TryAdd(1, EnemyColor.Green, 0, 0);
                    var movement = root.GetComponent<EnemyGridMovement>();
                    int ticks = 0;
                    movement.GreenPulsed += _ => ticks++;
                    float beat = FullSetCelebration.StepDuration;
                    movement.Tick(beat);
                    Check(ticks == 1 && Mathf.Abs(root.transform.position.x - .03f * beat * .8f) < .0001f,
                        "Original beat cadence moves only 80 percent of the previous distance");
                    for (int frame = 0; frame < frames; frame++) movement.Tick(4.0 * beat / frames);
                    Check(ticks == 5 && Mathf.Abs(root.transform.position.x - .03f * beat * 4) < .0001f,
                        "Five beats now cover four original steps of distance, taking 25 percent longer");
                    // Shorter steps must still reach the original occupied boundary exactly.
                    movement.ResetSweep();
                    root.GetComponent<EnemyGrid>().OccupiedHorizontalBounds(out _, out float right);
                    float sweepDistance = PlayerMovement.HalfWidth - right;
                    int contacts = 0;
                    movement.SweepEnded += () => contacts++;
                    double ticksToEdge = System.Math.Ceiling(sweepDistance / (movement.CurrentSpeed * beat));
                    movement.Tick((ticksToEdge - 1) * beat);
                    Check(contacts == 0 && movement.Direction == 1, "Slower steps defer the sweep boundary");
                    movement.Tick(beat);
                    Check(contacts == 1 && movement.Direction == -1 &&
                        root.transform.position.x <= sweepDistance + .0001f,
                        "Additional ticks reach the same full sweep distance and turn at the original boundary");
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            var cadenceRoot = new GameObject("Every beat fixture", typeof(EnemyGrid), typeof(EnemyGridMovement));
            try
            {
                var grid = cadenceRoot.GetComponent<EnemyGrid>();
                grid.Model.TryAdd(1, EnemyColor.Green, 0, 0);
                var movement = cadenceRoot.GetComponent<EnemyGridMovement>();
                float beat = FullSetCelebration.StepDuration;
                movement.Tick(beat * .99);
                Check(cadenceRoot.transform.position.x == 0, "Count one holds the fleet still");
                movement.Tick(beat * .01);
                float onTwo = cadenceRoot.transform.position.x;
                Check(Mathf.Abs(onTwo - movement.CurrentSpeed * beat) < .0001f,
                    "Count two moves the fleet by 80 percent of the original single-beat distance");
                movement.Tick(beat);
                Check(Mathf.Abs(cadenceRoot.transform.position.x - 2 * onTwo) < .0001f, "Count three moves the fleet again");
                movement.Tick(beat);
                Check(Mathf.Abs(cadenceRoot.transform.position.x - 3 * onTwo) < .0001f,
                    "Count four moves the fleet again");
                movement.Tick(beat);
                Check(Mathf.Abs(cadenceRoot.transform.position.x - 4 * onTwo) < .0001f,
                    "The next downbeat also moves the fleet");
            }
            finally { UnityEngine.Object.DestroyImmediate(cadenceRoot); }
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var green = ProgressionChecks.Add(grid, EnemyColor.Green, 0, 0);
                var visual = green.GetComponent<EnemyPresentation>();
                visual.Tick(1, EnemyColor.Green, 0);
                Color resting = green.Visuals.Body.color;
                var hitBounds = green.HitBounds;
                var random = UnityEngine.Random.state;
                visual.MovementPulse();
                Check(green.Visuals.Body.color != resting, "Selected Green visibly flashes");
                var arrow = green.Visuals.Root.Find("Green movement arrow");
                var layers = arrow.GetComponentsInChildren<MeshRenderer>();
                Check(layers.Length == 4 && layers.All(layer => layer.enabled) &&
                    layers[0].GetComponent<MeshFilter>().sharedMesh == layers[2].GetComponent<MeshFilter>().sharedMesh &&
                    layers[1].GetComponent<MeshFilter>().sharedMesh == layers[3].GetComponent<MeshFilter>().sharedMesh,
                    "Dance arrow shares silhouette and gradient meshes across its black, green and white layers");
                float enemySize = Mathf.Max(green.Visuals.Body.bounds.size.x, green.Visuals.Body.bounds.size.y);
                Check(Mathf.Abs(layers[0].bounds.size.x / enemySize - .3f) < .001f &&
                    arrow.TransformDirection(Vector3.right).x > .99f,
                    "Regular arrow begins at 30 percent of the enemy size and points right");
                Check(Vector3.Distance(arrow.position, green.Visuals.Body.bounds.center) < .0001f,
                    "Regular arrow starts at the enemy center");
                Check(layers[1].GetComponent<MeshFilter>().sharedMesh.colors.All(color => color.g > color.r && color.g > color.b),
                    "Both ends of the arrow gradient are green");
                Check(!green.GetComponentsInChildren<LineRenderer>().Any(line => line.name.StartsWith("Green surge")),
                    "The movement arrow replaces every electrical branch");
                Vector3 point = arrow.position, scale = arrow.lossyScale;
                visual.Tick(.06f, EnemyColor.Green, 0);
                Check(arrow.position == point && arrow.lossyScale.x > scale.x,
                    "The arrow grows while remaining centered on the enemy");
                point = arrow.position; scale = arrow.lossyScale;
                visual.Tick(0, EnemyColor.Green, 0);
                Check(arrow.position == point && arrow.lossyScale == scale, "Pause holds the arrow pose");
                visual.MovementPulse(-1);
                Check(layers.All(layer => layer.enabled) && arrow.TransformDirection(Vector3.right).x < -.99f,
                    "Leftward movement flips the entire arrow silhouette");
                var tint = new MaterialPropertyBlock();
                visual.Tick(visual.MovementPulseDuration * (.8f / 1.45f), EnemyColor.Green, 0);
                layers[2].GetPropertyBlock(tint);
                Check(Mathf.Abs(layers[0].bounds.size.x / enemySize - 1.1f) < .001f &&
                    Mathf.Abs(tint.GetColor("_Color").a - 1) < .001f,
                    "Regular arrow stays fully opaque through 110 percent size");
                visual.Tick(visual.MovementPulseDuration * (.1625f / 1.45f), EnemyColor.Green, 0);
                layers[2].GetPropertyBlock(tint);
                Check(Mathf.Abs(layers[0].bounds.size.x / enemySize - 1.2625f) < .001f &&
                    Mathf.Abs(tint.GetColor("_Color").a - .84375f) < .001f,
                    "Regular arrow eases out slowly at the start of its fade");
                visual.Tick(visual.MovementPulseDuration * (.1625f / 1.45f), EnemyColor.Green, 0);
                layers[2].GetPropertyBlock(tint);
                Check(Mathf.Abs(layers[0].bounds.size.x / enemySize - 1.425f) < .001f &&
                    Mathf.Abs(tint.GetColor("_Color").a - .5f) < .001f,
                    "Regular arrow is half transparent at 142.5 percent size");
                visual.Tick(visual.MovementPulseDuration, EnemyColor.Green, 0);
                layers[2].GetPropertyBlock(tint);
                Check(Mathf.Abs(layers[0].bounds.size.x / enemySize - 1.75f) < .001f &&
                    tint.GetColor("_Color").a < .001f && layers.All(layer => !layer.enabled),
                    "Regular arrow finishes at 175 percent size with zero opacity");
                visual.Tick(AbilityBeatClock.DefaultBeatSeconds, EnemyColor.Green, 0);
                Check(green.Visuals.Body.color == resting, "Pulse and one-beat return fade restore original color without changing geometry");
                visual.MovementPulse();
                visual.Clear();
                Check(layers.All(layer => !layer.enabled), "Clearing presentation cannot leave the arrow behind");
                visual.MovementPulse();
                visual.Tick(0, EnemyColor.Blue, 0);
                Check(layers.All(layer => !layer.enabled), "Recoloring hides the movement arrow");

                Vector3 referencePosition = default, referenceScale = default;
                foreach (int rate in new[] { 30, 60, 120 })
                {
                    visual.MovementPulse();
                    float elapsed = 0;
                    while (elapsed < .15f - .000001f)
                    {
                        float step = Mathf.Min(1f / rate, .15f - elapsed);
                        visual.Tick(step, EnemyColor.Green, 0);
                        elapsed += step;
                    }
                    if (rate == 30) { referencePosition = arrow.position; referenceScale = arrow.lossyScale; }
                    else Check(Vector3.Distance(referencePosition, arrow.position) < .0001f &&
                        Vector3.Distance(referenceScale, arrow.lossyScale) < .0001f,
                        "Arrow motion agrees at 30, 60 and 120 frames per second");
                }
                grid.GetComponent<EnemyRowSpawner>().enabled = false;
                var movement = grid.GetComponent<EnemyGridMovement>();
                visual.MovementPulse();
                grid.OccupiedHorizontalBounds(out _, out float right);
                movement.AdvanceDistance(PlayerMovement.HalfWidth - right);
                visual.Tick(0, EnemyColor.Green, 0);
                Check(movement.Direction == -1 && arrow.TransformDirection(Vector3.right).x < -.99f &&
                    Vector3.Distance(arrow.position, green.Visuals.Body.bounds.center) < .0001f,
                    "A right-edge reversal turns the centered arrow left");
                grid.OccupiedHorizontalBounds(out float left, out _);
                movement.AdvanceDistance(left + PlayerMovement.HalfWidth);
                visual.Tick(0, EnemyColor.Green, 0);
                Check(movement.Direction == 1 && arrow.TransformDirection(Vector3.right).x > .99f &&
                    Vector3.Distance(arrow.position, green.Visuals.Body.bounds.center) < .0001f,
                    "A left-edge reversal turns the centered arrow right");
                Check(green.HitBounds.size == hitBounds.size && UnityEngine.Random.state.Equals(random),
                    "Arrow animation changes neither collision size nor gameplay randomness");
            });
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var green = ProgressionChecks.Add(grid, EnemyColor.Green, 0, 0);
                var visual = green.GetComponent<EnemyPresentation>();
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                foreach (float tempo in new[] { 75f, 115.03f, 180f })
                foreach (int frames in new[] { 30, 60, 120 })
                {
                    music.PreviewTempo = tempo;
                    float beat = 60f / tempo;
                    float start = beat * 2.25f, end = beat * 3;
                    music.PreviewTime = start;
                    visual.MovementPulse();
                    var layers = green.GetComponentsInChildren<MeshRenderer>();
                    Check(Mathf.Abs(visual.MovementPulseDuration - beat * .75f) < .0001f,
                        "A late pulse uses only the time until the next beat");
                    var scale = layers[0].transform.parent.lossyScale;
                    visual.Tick(100, EnemyColor.Green, 0);
                    Check(layers[0].transform.parent.lossyScale == scale,
                        "Paused soundtrack holds arrow growth despite a large local delta");
                    for (int frame = 1; frame < frames; frame++)
                    {
                        music.PreviewTime = Mathf.Lerp(start, end, (float)frame / frames);
                        visual.Tick(1f / frames, EnemyColor.Green, 0);
                        Check(layers.All(layer => layer.enabled), "Arrow remains active before the next beat");
                    }
                    music.PreviewTime = end;
                    visual.Tick(0, EnemyColor.Green, 0);
                    var tint = new MaterialPropertyBlock();
                    layers[0].GetPropertyBlock(tint);
                    float size = Mathf.Max(green.Visuals.Body.bounds.size.x, green.Visuals.Body.bounds.size.y);
                    Check(layers.All(layer => !layer.enabled) && tint.GetColor("_Color").a == 0 &&
                        Mathf.Abs(layers[0].bounds.size.x / size - 1.75f) < .001f,
                        "Growth and fade complete together on the next beat at every tempo and frame rate");
                }
                music.PreviewTime = .2f;
                visual.MovementPulse();
                music.PreviewTime = null;
                visual.Tick(visual.MovementPulseDuration, EnemyColor.Green, 0);
                Check(green.GetComponentsInChildren<MeshRenderer>().All(layer => !layer.enabled),
                    "Clock changes cannot strand an arrow");
            });
            if (Application.isPlaying) CheckMixedFleetClockTransitions();
            Debug.Log("Fleet tick checks passed: every-beat cadence, 80-percent speed and full sweep distance, Green rotation, removals, pause, directional rhythm arrows, reversals, fade, frame timing and edge framing.");
        }
        private static void CheckMixedFleetClockTransitions()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var special = ProgressionChecks.Add(grid, EnemyColor.Green, 0, 0);
                ProgressionChecks.Add(grid, EnemyColor.Green, 1, 0);
                ProgressionChecks.Add(grid, EnemyColor.Green, 2, 0);
                var regular = ProgressionChecks.Add(grid, EnemyColor.Green, 4, 2);
                grid.RefreshSpecials();
                SpecialGreenTempoChecks.Activate(special);
                Check(grid.RegularGreenCount == 1 && grid.SpecialGreenCount == 3 && grid.MovementGreenCount == 4,
                    "Mixed fleet counts ordinary and special Greens toward movement");
                var movement = grid.GetComponent<EnemyGridMovement>();
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = 120;
                var pulses = new List<int>();
                movement.GreenPulsed += pulses.Add;
                music.PreviewTime = 20;
                movement.Tick(.01);
                for (int beat = 1; beat <= 4; beat++)
                {
                    music.PreviewTime = 20 + beat * .5f;
                    movement.Tick(.01);
                }
                Check(pulses.Count == 4 && pulses[0] == special.Id && pulses[3] == regular.Id && pulses.Distinct().Count() == 4,
                    "Activated specials, unactivated specials and ordinary Greens each get a turn");

                // A gap between songs can temporarily release movement to its fallback clock.
                music.PreviewTime = null;
                music.Source.Stop();
                movement.Tick(music.BeatDuration * .25);
                int before = pulses.Count;
                movement.Tick(music.BeatDuration);
                Check(pulses.Count == before + 1,
                    "Fallback movement resumes immediately instead of waiting for the previous song's beat count");

                // A replacement song may start at a later beat than the fallback clock.
                before = pulses.Count;
                music.PreviewTime = 10;
                movement.Tick(.01);
                Check(pulses.Count == before, "Acquiring a new song does not replay its earlier beats");
                music.PreviewTime = 10.5f;
                movement.Tick(.01);
                Check(pulses.Count == before + 1 && pulses.All(id => grid.View(id)?.GetComponent<EnemyAbilities>().AbilityColor == EnemyColor.Green),
                    "All Greens keep pulsing on the replacement song");

                var firstClip = AudioClip.Create("Movement clock A", 44100 * 40, 1, 44100, false);
                var secondClip = AudioClip.Create("Movement clock B", 44100 * 40, 1, 44100, false);
                try
                {
                    foreach (float pitch in new[] { 1f, 1.09f })
                    {
                        music.PreviewTime = null;
                        music.Source.Stop();
                        music.Source.clip = firstClip;
                        music.Source.pitch = pitch;
                        music.Source.Play();
                        music.Source.timeSamples = 44100 * 20;
                        before = pulses.Count;
                        movement.Tick(.01);
                        Check(pulses.Count == before, "Acquiring live audio does not replay previous beats");
                        AdvanceAudioBeat();
                        Check(pulses.Count == before + 1, "Live audio drives a mixed fleet at normal and boosted tempo");

                        music.Source.Stop();
                        movement.Tick(music.BeatDuration * .25);
                        music.Source.Play();
                        music.Source.timeSamples = 44100;
                        before = pulses.Count;
                        movement.Tick(.01);
                        AdvanceAudioBeat();
                        Check(pulses.Count == before + 1,
                            "Green movement and arrows resume while the restarted music continues");

                        var position = grid.transform.position;
                        before = pulses.Count;
                        music.Source.Stop();
                        music.Source.clip = secondClip;
                        music.Source.Play();
                        music.Source.timeSamples = 44100 * 30;
                        movement.Tick(.01);
                        Check(pulses.Count == before && grid.transform.position == position,
                            "A later position in a replacement clip cannot fast-forward fleet movement");
                        AdvanceAudioBeat();
                        Check(pulses.Count == before + 1 && pulses.All(id => grid.View(id)?.GetComponent<EnemyAbilities>().AbilityColor == EnemyColor.Green),
                            "Clip replacement preserves every-beat movement and excludes specials from the rotation");
                    }
                }
                finally
                {
                    music.Source.Stop();
                    music.Source.clip = null;
                    UnityEngine.Object.DestroyImmediate(firstClip);
                    UnityEngine.Object.DestroyImmediate(secondClip);
                }

                void AdvanceAudioBeat()
                {
                    float next = music.SecondsAtBeat(Mathf.Floor(music.BeatPosition) + 1) + .01f;
                    music.Source.timeSamples = Mathf.RoundToInt(next * music.Source.clip.frequency);
                    movement.Tick(.01);
                }
            });
        }

        public static void CapturePreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var grid = GameObject.Find("Enemy Grid").GetComponent<EnemyGrid>();
            for (int col = 0; col < 5; col++)
                ProgressionChecks.Add(grid, col == 2 ? EnemyColor.Green : EnemyColor.Blue, col, 2);
            var green = grid.GetComponentsInChildren<GridEnemy>().First(enemy => enemy.Color == EnemyColor.Green);
            foreach (int direction in new[] { 1, -1 })
            {
                var visual = green.GetComponent<EnemyPresentation>();
                visual.MovementPulse(direction);
                visual.Tick(.055f, EnemyColor.Green, 0);
                string side = direction > 0 ? "right" : "left";
                GameplayChecks.Capture(540, 960, "green-arrow-" + side + "-portrait");
                GameplayChecks.Capture(960, 540, "green-arrow-" + side + "-landscape");
                GameplayChecks.Capture(390, 844, "green-arrow-" + side + "-phone");
            }
            green.GetComponent<EnemyPresentation>().Clear();
            var purple = ProgressionChecks.Add(grid, EnemyColor.Purple, 2, 1);
            purple.GetComponent<EnemyPresentation>().SummonFlash();
            GameplayChecks.Capture(540, 960, "purple-summon-flash");
            GameplayChecks.Capture(960, 540, "purple-summon-flash-landscape");
        }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Fleet tick check failed: " + message); }
    }
}
