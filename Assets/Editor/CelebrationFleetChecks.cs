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
                foreach (bool orangeIntroduced in new[] { false, true })
                foreach (var next in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    SpawnOverride.Types = 1 << (int)next;
                    var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                    RewardWaveChecks.FollowCelebrationBars(session, player);
                    if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
                    session.LevelCatalog = null; session.Progress.Reset(level);
                    var music = session.GetComponent<GameplayMusicPlayer>(); music.StopPlayback(); music.Source.clip = null;
                    player.Survival.Hit(); player.Survival.TickSurvival(4);
                    var firstColor = orangeIntroduced ? EnemyColor.Orange : EnemyColor.Green;
                    var clearOrder = new[] { firstColor, EnemyColor.Blue, EnemyColor.Red };
                    var enemies = clearOrder.Select((color, index) => ProgressionChecks.Add(grid, color, index * 2, 0)).ToArray();
                    foreach (var enemy in enemies) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                    Check(session.Transition.Celebration.LastColor == EnemyColor.Red && session.Transition.Celebration.NextBarColor == firstColor,
                        "Celebrations follow the original kill order rather than left-to-right slot order or the next fleet");
                    Check(session.Progress.EnemiesCleared == 3 && session.Progress.TotalFleetsCleared == 1 &&
                        session.GameOver.EnemiesText == "ENEMIES CLEARED 3" && session.GameOver.FleetsText == "FLEETS CLEARED 1",
                        "Actual chain clears feed the run totals and game-over labels");
                    float interval = orangeIntroduced ? 1.5f : 2;
                    float expected = (FullSetCelebration.FirstJumpDelayBeats + 3 * interval) * music.BeatDuration;
                    Check(Mathf.Abs(session.Transition.Celebration.PlaybackDuration - expected) < .001f,
                        "Bar spacing changes on Orange’s first appearance while keeping the three-beat opening wait");
                    var started = new List<float>();
                    float elapsed = 0;
                    session.Transition.Celebration.BarStarted += _ => started.Add(elapsed);
                    for (int frame = 0; session.State == GameSession.RunState.Refilling && frame < rate * 30; frame++)
                    { elapsed += 1f / rate; session.Tick(1f / rate); }
                    Check(started.Count == 3 && Math.Abs(started[1] - started[0] - interval * music.BeatDuration) <= 2f / rate &&
                        Math.Abs(started[2] - started[1] - interval * music.BeatDuration) <= 2f / rate,
                        "Live bar starts use the correct spacing at desktop and phone frame rates");
                    grid.Formation.FinishFormationMotion();
                    Check(session.State == GameSession.RunState.Playing && player.Combat.Colors.ReadyColor == next &&
                        player.Combat.DisplayColor == EnemyPalette.Get(next) && grid.Fleet.ColorCount(next) > 0,
                        "The celebration ends on a color in the next fleet");
                    player.Combat.RefreshColor(); player.Combat.RefreshColor();
                    Check(player.Combat.Colors.ReadyColor == next && player.Combat.Fire() && tongue.ShotColor == next,
                        "The final color remains stable until the player shoots");
                    tongue.Cancel();
                    player.Survival.Hit(); player.Survival.TickSurvival(4);
                    // The next fleet contains no Orange; the faster cadence persists within the run.
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                        if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                    Check(Mathf.Abs(session.Transition.Celebration.PlaybackDuration -
                        (FullSetCelebration.FirstJumpDelayBeats + interval) * music.BeatDuration) < .001f,
                        "Bar cadence persists after Orange leaves the fleet");
                });

            }
            finally { SpawnOverride.Enabled = enabled; SpawnOverride.Types = types; UnityEngine.Random.state = random; }
            CheckAuthoredFleetTransitions();
            Debug.Log("Celebration fleet checks passed: restored clear order, matching next-fleet colors, Orange-dependent beat spacing, run totals and frame rates.");
        }
        private static void CheckAuthoredFleetTransitions()
        {
            bool previousOverride = SpawnOverride.Enabled;
            try
            {
                SpawnOverride.Enabled = false;
                foreach (bool celebration in new[] { true, false })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var session = grid.gameObject.AddComponent<GameSession>(); session.Configure(player);
                    RewardWaveChecks.FollowCelebrationBars(session, player);
                    session.LevelCatalog = LevelCatalog.Load(Resources.Load<TextAsset>("LevelMap"));
                    session.PresentationPreview = true;
                    var lifecycle = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    if (!Application.isPlaying) typeof(GameSession).GetMethod("OnEnable", lifecycle).Invoke(session, null);
                    typeof(GameSession).GetMethod("Start", lifecycle).Invoke(session, null);
                    var music = session.GetComponent<GameplayMusicPlayer>();
                    session.StartLevel = 1; session.StartRun();
                    music.StopPlayback();
                    session.Tick(100);
                    grid.Formation.FinishFormationMotion();
                    if (!celebration)
                        grid.Combat.MatchCleared += (_, empty, _) => { if (empty) grid.ResetColorClearStreak(); };
                    var seen = new HashSet<EnemyColor>(grid.Fleet.Colors);
                    while (session.Progress.Level < 9)
                    {
                        var outgoing = grid.Fleet.CopyColors();
                        foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>().ToArray())
                            if (grid.View(enemy.Id) != null) grid.Combat.ClearMatchingChain(enemy.Id, enemy.Color);
                        var incoming = session.Fleet.PendingPlan;
                        Check(incoming != null && session.State == GameSession.RunState.Refilling,
                            "Every authored clear reserves the next exact fleet");
                        var introduced = incoming.Colors.Where(color => !seen.Contains(color)).ToArray();
                        var replacements = incoming.Colors.Where(color => !outgoing.Contains(color)).ToArray();
                        bool removed = outgoing.Any(color => !incoming.Contains(color));
                        if (introduced.Length > 0)
                            Check(player.Combat.Colors.PlannedWaveColor == introduced[0], "First appearances select the newly introduced color");
                        else if (removed && replacements.Length > 0)
                            Check(player.Combat.Colors.PlannedWaveColor == replacements[0], "Removed colors use their incoming replacement");
                        Check(celebration == session.Transition.Celebration.Active, "Exercise both earned celebrations and uncelebrated clears");
                        if (!celebration && (removed || introduced.Length > 0))
                        {
                            var before = player.Combat.DisplayColor;
                            var target = EnemyPalette.Get(player.Combat.Colors.PlannedWaveColor.Value);
                            session.Tick(FullSetCelebration.ColorTransitionSeconds / 2);
                            Check(grid.Fleet.Count == 0 && Vector4.Distance(player.Combat.DisplayColor, Color.Lerp(before, target, .5f)) < .001f &&
                                player.Combat.AccentColor == player.Combat.DisplayColor, "An uncelebrated palette change eases the player and shared accents before spawning");
                        }
                        for (int frame = 0; frame < 6 && session.State == GameSession.RunState.Refilling; frame++) session.Tick(100);
                        grid.Formation.FinishFormationMotion();
                        Check(session.State == GameSession.RunState.Playing && player.Combat.Colors.ReadyColor.HasValue &&
                            incoming.Contains(player.Combat.Colors.ReadyColor.Value) && player.Combat.DisplayColor == EnemyPalette.Get(player.Combat.Colors.ReadyColor.Value),
                            "Every authored refill starts with a matching loaded and displayed player color");
                        seen.UnionWith(incoming.Colors);
                    }
                    Check(seen.Contains(EnemyColor.Purple) && seen.Contains(EnemyColor.Yellow) && seen.Contains(EnemyColor.Green) &&
                        seen.Contains(EnemyColor.Orange), "The authored transitions include Purple, Yellow, Green and Orange introductions");
                });
            }
            finally { SpawnOverride.Enabled = previousOverride; }
        }
        private static void Check(bool value, string message) { if (!value) throw new Exception(message); }
    }
}
