using System;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class JackpotChecks
    {
        public static void Run()
        {
            using var soundSettings = new MetronomeCheckSettings();
            var celebration = new FullSetCelebration();
            var colors = ((EnemyColor[])Enum.GetValues(typeof(EnemyColor))).ToList();
            celebration.Begin(colors);
            var resting = new Rect(0, 100, 40, 5);
            var visited = new System.Collections.Generic.HashSet<EnemyColor>();
            for (int i = 0; i < colors.Count; i++)
            {
                var animating = colors[i];
                var next = colors[Math.Min(i + 1, colors.Count - 1)];
                Check(celebration.NextBarColor == next, "Every earned-bar beat targets the upcoming bar while its displayed tint eases");
                celebration.Tick(FullSetCelebration.StepDuration * .75f);
                visited.Add(animating);
                Check(celebration.Color == EnemyPalette.Get(next) && celebration.Visible(animating),
                    "The moving bar remains visible while the next-bar accent holds");
                if (i == colors.Count - 1) Check(celebration.LastColor == animating, "The final bar keeps its own accent");
                else Check(celebration.Visible(celebration.LastColor.Value), "Final bar remains until the last flash");
                celebration.Tick(FullSetCelebration.StepDuration * .25f + .00001f);
                Check(!celebration.Visible(animating), "Each beat removes exactly its animating bar");
            }
            Check(visited.Count == colors.Count && colors.All(c => !celebration.Visible(c)), "All earned colors cycle and all bars are removed");
            Check(celebration.Finished && celebration.Color == EnemyPalette.Get(celebration.LastColor.Value), "Transition finishes on the reserved color, never white");
            int simultaneousRemovals = 0;
            celebration.ColorRemoved += _ => simultaneousRemovals++;
            celebration.Begin(colors.Take(3).ToList(), duration: 2, simultaneousPowerDown: true);
            var early = celebration.Present(colors[0], resting);
            Check(celebration.SimultaneousPowerDown && celebration.PowerDownProgress == 0,
                "Partial power-down exposes a non-pulsing shared progress value");
            Check(SameColor(GameplayHud.ColorClearBarPowerDownTint(colors[0], 0), GameplayHud.ColorClearBarTint(colors[0], true)) &&
                SameColor(GameplayHud.ColorClearBarPowerDownTint(colors[0], 1), GameplayHud.ColorClearBarTint(colors[0], false)),
                "Partial power-down fades back to the default unpowered bar color instead of disappearing");
            celebration.Tick(.3f);
            var redSpike = celebration.Present(colors[0], resting);
            var blueSpike = celebration.Present(colors[1], resting);
            Check(celebration.Color == Color.white && redSpike.height > early.height && redSpike == blueSpike &&
                redSpike.x == resting.x && redSpike.width == resting.width && celebration.PowerDownProgress > 0,
                "Partial wave clears spike every earned bar vertically while the player flash stays white");
            celebration.Tick(1.1f);
            Check(celebration.Present(colors[0], resting).height < redSpike.height && colors.Take(3).All(celebration.Visible),
                "Simultaneous partial bars power down together before disappearing");
            celebration.Tick(.61f);
            Check(simultaneousRemovals == 3 && colors.Take(3).All(c => !celebration.Visible(c)),
                "Simultaneous partial bars all disappear on the shared downbeat");
            for (int count = 1; count <= colors.Count; count++)
            {
                celebration.Begin(colors.Take(count).ToList());
                celebration.Tick(FullSetCelebration.StepDuration * count - .001f);
                Check(!celebration.Finished, "Standalone celebration defaults use one fallback beat per supplied bar");
                celebration.Tick(.002f);
                Check(celebration.Finished, "Every bar count completes at its beat-count deadline");
            }
            celebration.Reset();
            Check(!celebration.Active && colors.All(celebration.Visible), "Reset restores ordinary bar presentation");
            celebration.Begin(colors, new[] { EnemyColor.Green });
            Check(celebration.LastColor == colors.OrderBy(color => color).Last(),
                "Full-set wave finishes on the rightmost bar independently of the next fleet");
            foreach (bool magic in new[] { false, true })
            foreach (bool fullLives in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                var sounds = grid.GetComponent<SoundEffects>();
                int jackpots = 0;
                sounds.CuePlayed += (effect, pitch) => { if (effect == SoundEffect.Jackpot) jackpots++; };
                var clip = sounds.GetClip(SoundEffect.Jackpot);
                var samples = new float[clip.samples]; clip.GetData(samples, 0);
                Check(clip.length > 1.5f && clip.length < 2 && samples.All(s => Mathf.Abs(s) < 1) &&
                    samples.Take(samples.Length / 2).Any(s => Mathf.Abs(s) > .1f) &&
                    samples.Skip(samples.Length / 2).Any(s => Mathf.Abs(s) > .05f), "Jackpot has an unclipped bell run and sustained finale");
                SpecialEnemyChecks.FillExtraLives(player);
                if (!fullLives) { player.Survival.Hit(); player.Survival.TickSurvival(4); }
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                long fleetBonus = session.Progress.FleetBonus;
                long enemyPoints = session.Progress.EnemyPoints;
                if (magic) grid.Combat.ClearMagicChain(red.Id, 0); else grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                Check(jackpots == 0, "Partial bar set is not a jackpot");
                Check(session.Progress.Score == enemyPoints, "Clearing a single color awards only its enemy points");
                if (magic) grid.Combat.ClearMagicChain(blue.Id, 0); else grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                Check(jackpots == 1 && grid.AllColorClearBarsFilled && player.Survival.Lives == (fullLives ? PlayerSurvival.MaxLives : PlayerSurvival.MaxLives - 1),
                    "Completing the bars sounds once, including at maximum lives");
                Check(session.Progress.Score == 2 * enemyPoints + 2 * fleetBonus,
                    "A full-bar fleet clear doubles its fleet bonus immediately, regardless of spare lives");
                Check(session.Transition.Celebration.Active && player.Combat.CelebrationColor == session.Transition.Celebration.Color &&
                    player.Combat.Colors.ReadyColor == session.Transition.Celebration.LastColor &&
                    player.Combat.DisplayColor == session.Transition.Celebration.Color,
                    "Full fleet clear follows the upcoming bar while reserving its final color as the next loaded shot");
                session.Pause();
                var heldColor = player.Combat.DisplayColor;
                session.Tick(10);
                Check(player.Combat.DisplayColor == heldColor && !session.Transition.Celebration.Finished, "Pause freezes the celebration");
                session.Resume();
                session.Tick(.05f); session.Tick(.05f);
                Check(jackpots == 1, "The full set does not retrigger on later frames");
            });
            Debug.Log("Jackpot checks passed: full sets, partial sets, ordinary/magic kills, full lives, exactly-once sound and bell samples.");
            CheckRemovalTones(true);
            CheckRemovalTones(false);
            CheckBurstBonus();
        }

        private static void CheckBurstBonus()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Configure(player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var orange = ProgressionChecks.Add(grid, EnemyColor.Orange, 2, 0);
                long fleetBonus = session.Progress.FleetBonus;
                long enemyPoints = session.Progress.EnemyPoints;
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                grid.Combat.ClearMatchingChain(orange.Id, EnemyColor.Orange, orangeBurst: true);
                Check(grid.AllColorClearBarsFilled && session.Progress.Score == 6 * enemyPoints + 2 * fleetBonus,
                    "An Orange burst finishing a full bar set also doubles the fleet bonus");
            });
        }

        private static void CheckRemovalTones(bool partial)
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                RewardWaveChecks.FollowCelebrationBars(session, player);
                if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                player.Survival.Hit(); player.Survival.TickSurvival(4);
                var sounds = grid.GetComponent<SoundEffects>();
                var pitches = new System.Collections.Generic.List<float>();
                var expectedEffect = partial ? SoundEffect.BarPowerDown : SoundEffect.BarPowerUp;
                int wrongTones = 0;
                int jackpots = 0;
                sounds.CuePlayed += (effect, pitch) =>
                {
                    if (effect == expectedEffect) pitches.Add(pitch);
                    else if (effect == SoundEffect.BarPowerDown || effect == SoundEffect.BarPowerUp) wrongTones++;
                    if (effect == SoundEffect.Jackpot) jackpots++;
                };
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                var green = ProgressionChecks.Add(grid, EnemyColor.Green, 4, 0);
                grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                if (partial)
                {
                    grid.ResetColorClearStreak();
                    Check(pitches.Count == 1, "Losing the earned bar plays its own power-down cue");
                    pitches.Clear();
                }
                grid.Combat.ClearMatchingChain(blue.Id, EnemyColor.Blue);
                grid.Combat.ClearMatchingChain(green.Id, EnemyColor.Green);
                Check(session.Transition.Celebration.Active && grid.AllColorClearBarsFilled == !partial && jackpots == (partial ? 0 : 1),
                    "Both complete and partial sets transition, with a jackpot only for complete sets");
                var earned = partial ? new[] { EnemyColor.Blue, EnemyColor.Green } : new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green };
                var powerDownVoice = partial ? grid.GetComponentsInChildren<AudioSource>()
                    .LastOrDefault(source => source.clip == sounds.GetClip(SoundEffect.BarPowerDown)) : null;
                Check(session.Progress.Score == 30 + (partial ? 1200 : 2400),
                    "Partial sets award the ordinary fleet bonus, while full sets double it");
                long scoreAfterClear = session.Progress.Score;
                int hidden = 0;
                int spikes = 0;
                session.Transition.Celebration.BarSpiked += (color, duration) =>
                {
                    spikes++;
                    Check(pitches.Count == spikes, "Every full-set apex sounds even without a player bounce");
                };
                float transitionDuration = session.Transition.Celebration.PlaybackDuration;
                if (partial)
                    Check(pitches.Count == 1 && powerDownVoice != null &&
                        Mathf.Abs(powerDownVoice.clip.length / powerDownVoice.pitch - transitionDuration) < .001f,
                        "Partial sets play one power-down tone stretched across the whole transition");
                for (int i = 0; i < 120; i++)
                {
                    session.Transition.Celebration.Tick(transitionDuration / 120 + .000001f);
                    hidden = earned.Count(c => !session.Transition.Celebration.Visible(c));
                    Check(partial ? hidden == 0 || hidden == earned.Length : pitches.Count == spikes,
                        "Complete-set cues play only at the bar apex");
                }
                Check(pitches.Count == (partial ? 1 : earned.Length) && wrongTones == 0,
                    "Partial sets use one directed tone; complete sets keep one tone per bar");
                for (int i = 1; i < pitches.Count; i++)
                    Check(pitches[i] > pitches[i - 1], "Complete sets ascend");
                session.Transition.Celebration.Tick(10);
                Check(pitches.Count == (partial ? 1 : earned.Length), "No repeated removal tones after completion");
                Check(session.Progress.Score == scoreAfterClear, "Celebration playback cannot change awarded fleet points");
                Check(sounds.GetClip(expectedEffect).length > .2f, "Replaceable removal cue has an audio clip");
            });
        }
        private static bool SameColor(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < .0001f && Mathf.Abs(a.g - b.g) < .0001f &&
            Mathf.Abs(a.b - b.b) < .0001f && Mathf.Abs(a.a - b.a) < .0001f;
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Jackpot check failed: " + message); }
    }
}
