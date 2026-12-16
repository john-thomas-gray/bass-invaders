using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class CelebrationFleetChecks
    {
        public static void Run()
        {
            var random = UnityEngine.Random.state;
            bool enabled = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                foreach (int level in new[] { 1, 8, 9, 10 })
                foreach (int rate in new[] { 30, 60, 120 })
                foreach (var next in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    SpawnOverride.Types = 1 << (int)next;
                    var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                    if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                    session.LevelCatalog = null; session.Progress.Reset(level);
                    var music = session.GetComponent<GameplayMusicPlayer>(); music.StopPlayback(); music.Source.clip = null;
                    var clearOrder = new[] { EnemyColor.Green, EnemyColor.Blue, EnemyColor.Red };
                    var enemies = clearOrder.Select((color, index) => ProgressionChecks.Add(grid, color, index * 2, 0)).ToArray();
                    foreach (var enemy in enemies) grid.ClearMatchingChain(enemy.Id, enemy.Color);
                    Check(session.ClearCelebration.LastColor == EnemyColor.Red && session.ClearCelebration.NextBarColor == EnemyColor.Green,
                        "Celebrations follow the original kill order rather than left-to-right slot order or the next fleet");
                    Check(session.Progress.EnemiesCleared == 3 && session.Progress.TotalFleetsCleared == 1 &&
                        session.GameOverEnemiesText == "ENEMIES CLEARED 3" && session.GameOverFleetsText == "FLEETS CLEARED 1",
                        "Actual chain clears feed the run totals and game-over labels");
                    float interval = 2;
                    float expected = (FullSetCelebration.FirstJumpDelayBeats + 3 * interval) * music.BeatDuration;
                    Check(Mathf.Abs(session.ClearCelebration.PlaybackDuration - expected) < .001f,
                        "Every level keeps two beats between jumps and the three-beat opening wait");
                    var started = new List<float>();
                    float elapsed = 0;
                    session.ClearCelebration.BarStarted += _ => started.Add(elapsed);
                    for (int frame = 0; session.State == GameSession.RunState.Refilling && frame < rate * 30; frame++)
                    { elapsed += 1f / rate; session.Tick(1f / rate); }
                    Check(started.Count == 3 && Math.Abs(started[1] - started[0] - interval * music.BeatDuration) <= 2f / rate &&
                        Math.Abs(started[2] - started[1] - interval * music.BeatDuration) <= 2f / rate,
                        "Live bar starts use the correct spacing at desktop and phone frame rates");
                    Check(session.State == GameSession.RunState.Playing && player.ReadyColor == EnemyColor.Red &&
                        player.DisplayColor == EnemyPalette.Get(EnemyColor.Red) && grid.Fleet.ColorCount(next) > 0,
                        "The original celebration keeps its final color even when the next fleet differs");
                    player.RefreshColor(); player.RefreshColor();
                    Check(player.ReadyColor == EnemyColor.Red && player.Fire() && tongue.ShotColor == EnemyColor.Red,
                        "The final color remains stable until the player shoots");
                    tongue.Cancel();
                });

            }
            finally { SpawnOverride.Enabled = enabled; SpawnOverride.Types = types; UnityEngine.Random.state = random; }
            Debug.Log("Celebration fleet checks passed: restored clear order, retained colors, fixed two-beat spacing, run totals and frame rates.");
        }
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    }
}
