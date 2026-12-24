using System;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class AbilityBeatChecks
    {
        public static void Run()
        {
            var clock = new AbilityBeatClock();
            clock.Advance(0, 12.37f, 1);
            float due = clock.AfterBeats(4);
            Check(due == 4, "Spawn phase aligns deadlines to whole soundtrack beats");
            clock.Advance(50, 15.99f, 1);
            Check(!clock.Reached(due), "Wall time cannot trigger an ability ahead of the soundtrack beat");
            clock.Advance(.001f, 16, 1);
            Check(clock.Reached(due), "Ability becomes due on the exact music beat");
            due = clock.AfterBeats(3);
            clock.Advance(100, 16, 1);
            Check(!clock.Reached(due), "A paused music clock cannot advance cooldowns");
            clock.Advance(0, .73f, 2);
            Check(!clock.Reached(due), "Song changes do not trigger an off-beat ability");
            clock.Advance(0, 2.99f, 2);
            Check(!clock.Reached(due), "Remaining beats survive song changes");
            clock.Advance(0, 3, 2);
            Check(clock.Reached(due), "Pending ability lands on the new song's beat");
            due = clock.AfterBeats(2);
            clock.Advance(0, .25f, 2);
            Check(!clock.Reached(due), "Backward seeks preserve pending intervals");
            clock.Advance(0, 2, 2);
            Check(clock.Reached(due), "Seeked track remains beat aligned");
            foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
            foreach (bool special in new[] { false, true })
            {
                var previous = CombatBalance.CooldownBeats(color, 1, special);
                for (int level = 2; level <= 100; level++)
                {
                    var beats = CombatBalance.CooldownBeats(color, level, special);
                    Check(beats.x >= 1 && beats.y >= beats.x, "All ability ranges contain positive whole beats");
                    Check(beats.x <= previous.x && beats.y <= previous.y,
                        "Whole-beat rounding never makes a later level easier");
                    previous = beats;
                }
                Check(CombatBalance.CooldownBeats(color, 1, special).y > CombatBalance.CooldownBeats(color, 9, special).y &&
                    CombatBalance.CooldownBeats(color, 10, special).y < CombatBalance.CooldownBeats(color, 9, special).y,
                    "Scheduled countdowns get harder before and immediately after level 9");
                Check(CombatBalance.CooldownBeats(color, int.MaxValue, special) == Vector2Int.one,
                    "Extreme levels stay at one beat without overflow");
            }
            CheckLevelSchedules();
            CheckTutorialTimers();
            CheckSharedWarnings();
            CheckYellowBeats();
            CheckShieldBeats();
            CheckRetreatBeats();
            if (Application.isPlaying) CheckAudioDrivenRed();
            Debug.Log("Ability beat checks passed: phase alignment, pause, track changes, seeks and cooldown ranges.");
        }
        private static void CheckLevelSchedules()
        {
            foreach (int level in new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 12 })
            foreach (float tempo in new[] { 60f, 180f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Progress.Reset(level);
                var music = grid.GetComponent<GameplayMusicPlayer>();
                if (music == null) music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTime = 0;
                music.PreviewTempo = tempo;
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                var ability = red.GetComponent<EnemyAbilities>();
                var range = CombatBalance.CooldownBeats(EnemyColor.Red, level);
                float due = ability.CooldownRemaining;
                float beats = due * tempo / 60;
                Check(beats >= range.x - .0001f && beats <= range.y + .0001f,
                    "Enemy scheduling reads the session's current level at either tempo");
                foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
                {
                    ability.Tick(step);
                    Check(Mathf.Abs(ability.CooldownRemaining - due) < .0001f,
                        "Frame rate cannot advance a paused soundtrack countdown");
                }
                int missiles = UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length;
                music.PreviewTime = due - .001f;
                ability.Tick(100);
                Check(UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == missiles,
                    "Level-scaled countdown cannot fire before its scheduled music beat");
                music.PreviewTime = due;
                ability.Tick(0);
                Check(UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == missiles + 1,
                    "Level-scaled countdown fires on its scheduled music beat");
            });
        }
        private static void CheckTutorialTimers()
        {
            foreach (int level in new[] { 0, 1, 2, 3, 4, 5 })
            foreach (float tempo in new[] { 60f, 180f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var session = grid.gameObject.AddComponent<GameSession>();
                session.Progress.Reset(level);
                var music = grid.GetComponent<GameplayMusicPlayer>() ?? grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = tempo;
                music.PreviewTime = .17f;
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var red = EnemyColor.Red;
                var plan = new FleetPlan(new EnemyColor?[] { red, red, red, null, red, red }, 6,
                    lineSpawns: Array.Empty<string>());
                for (int fleet = 0; fleet < 2; fleet++)
                {
                    Check(spawner.SpawnBatch(plan), "Tutorial fixture spawns a fresh fleet");
                    grid.RefreshSpecials();
                    music.PreviewTime = music.PlaybackSeconds + EnemyGridFormation.FleetEntranceBeats * music.BeatDuration;
                    grid.Formation.TickFormationMotion(0);
                    var enemies = grid.GetComponentsInChildren<GridEnemy>();
                    int basic = 0, special = 0;
                    foreach (var enemy in enemies)
                    {
                        var ability = enemy.GetComponent<EnemyAbilities>();
                        float delay = ability.CooldownRemaining;
                        if (delay > 3.0001f) continue;
                        Check(delay >= .9999f, "Tutorial cooldown waits at least one second");
                        if (enemy.IsSpecial) special++;
                        else basic++;
                    }
                    int expected = level >= 1 && level <= 4 ? 1 : 0;
                    Check(basic == expected && special == expected, "One early timer per tier only on levels 1 through 4");
                    if (expected == 1)
                    {
                        var chosen = Array.Find(enemies, e => !e.IsSpecial && e.GetComponent<EnemyAbilities>().CooldownRemaining <= 3.0001f);
                        float due = music.PlaybackSeconds + chosen.GetComponent<EnemyAbilities>().CooldownRemaining;
                        music.PreviewTime = due - .1f;
                        chosen.GetComponent<EnemyAbilities>().Tick(0);
                        grid.Unregister(chosen);
                        float beat = 60f / tempo;
                        // Exercise both a near-expiry handoff and an already overdue one.
                        music.PreviewTime = due + (fleet == 0 ? -.05f : .05f);
                        float warningStart = fleet == 0 ? due : due + beat;
                        float fireTime = warningStart + beat;
                        UnityEngine.Object.DestroyImmediate(chosen.gameObject);
                        grid.RefreshSpecials();
                        var survivor = Array.Find(enemies, e => e != null && !e.IsSpecial).GetComponent<EnemyAbilities>();
                        Check(Mathf.Abs(survivor.CooldownRemaining - (fireTime - music.PlaybackSeconds)) < .0001f,
                            "The replacement adds a full warning beat to the inherited wait");
                        int missiles = UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length;
                        survivor.Tick(0);
                        Check(!survivor.Warning, "The replacement waits for its warning beat");
                        music.PreviewTime = warningStart;
                        survivor.Tick(0);
                        Check(survivor.Warning, "The replacement begins telegraphing before firing");
                        music.PreviewTime = fireTime - .001f;
                        survivor.Tick(0);
                        Check(survivor.Warning && UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == missiles,
                            "The replacement warns for the entire beat without firing");
                        music.PreviewTime = fireTime;
                        survivor.Tick(0);
                        Check(!survivor.Warning && UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == missiles + 1,
                            "The replacement fires once after its warning");
                        grid.RefreshSpecials();
                        Check(survivor.CooldownRemaining > 3, "First shot restores regular scheduling for this fleet");
                    }
                    foreach (var enemy in enemies)
                    {
                        if (enemy == null) continue;
                        grid.Unregister(enemy);
                        UnityEngine.Object.DestroyImmediate(enemy.gameObject);
                    }
                }
            });
        }
        private static void CheckSharedWarnings()
        {
            foreach (float tempo in new[] { 60f, 180f })
            foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTime = 0;
                music.PreviewTempo = tempo;
                var actor = ProgressionChecks.Add(grid, color, 2, 0);
                if (color == EnemyColor.Green)
                {
                    ProgressionChecks.Add(grid, color, 1, 0);
                    ProgressionChecks.Add(grid, color, 3, 0);
                    grid.RefreshSpecials();
                }
                else ProgressionChecks.Add(grid, EnemyColor.Red, 3, 0);
                if (color == EnemyColor.Orange) ProgressionChecks.Add(grid, EnemyColor.Red, 5, 0);
                var ability = actor.GetComponent<EnemyAbilities>();
                ability.Tick(0);
                float beatSeconds = 60 / tempo;
                bool cast = color == EnemyColor.Green || color == EnemyColor.Purple || color == EnemyColor.Orange;
                float trigger = ability.CooldownRemaining / beatSeconds + (cast ? 1 : 0);
                float completion = trigger + (color == EnemyColor.Purple ? 2 : 0);
                music.PreviewTime = (trigger - 1.01f) * beatSeconds;
                ability.Tick(0);
                Check(!ability.Warning, color + " does not warn more than one beat early at " + tempo);
                music.PreviewTime = (trigger - 1) * beatSeconds;
                ability.Tick(0);
                Check(ability.Warning, color + " warns on the preceding beat at " + tempo);
                ability.Tick(100);
                Check(ability.Warning, color + " warning follows paused soundtrack rather than wall time");
                music.PreviewTime = (trigger - .01f) * beatSeconds;
                ability.Tick(0);
                Check(ability.Warning, color + " warning lasts until activation");
                music.PreviewTime = completion * beatSeconds;
                ability.Tick(0);
                Check(!ability.Warning, color + " warning ends on activation");
            });
        }
        private static void CheckYellowBeats()
        {
            foreach (bool special in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTime = 0;
                music.PreviewTempo = 60;
                var yellow = ProgressionChecks.Add(grid, EnemyColor.Yellow, 2, 0);
                var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 1);
                if (special)
                {
                    ProgressionChecks.Add(grid, EnemyColor.Yellow, 1, 0);
                    ProgressionChecks.Add(grid, EnemyColor.Yellow, 3, 0);
                    grid.RefreshSpecials();
                }
                var ability = yellow.GetComponent<EnemyAbilities>();
                Check(ability.BeginImitation(target), "Yellow starts copying");
                if (special)
                {
                    Check(!ability.IsTransforming && ability.IsDisguised && ability.AbilityColor == EnemyColor.Red && yellow.Color == EnemyColor.Yellow,
                        "Special Yellow copies immediately while retaining Yellow identity");
                    return;
                }
                music.PreviewTime = 1;
                ability.Tick(100);
                Check(ability.IsTransforming, "One beat cannot complete Yellow despite a long frame");
                music.PreviewTempo = 180;
                music.PreviewTime = 1f / 3;
                ability.Tick(100);
                Check(ability.IsTransforming, "Tempo changes and a paused soundtrack preserve remaining beats");
                music.PreviewTime = 1.99f / 3;
                ability.Tick(0);
                Check(ability.IsTransforming, "Yellow remains transforming until its second beat");
                music.PreviewTime = 2f / 3;
                ability.Tick(0);
                Check(!ability.IsTransforming && (yellow.Color == EnemyColor.Yellow && ability.AbilityColor == EnemyColor.Red),
                    "Regular conversion and special disguise finish exactly at two beats");
            });
        }
        private static void CheckRetreatBeats()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = 60;
                music.PreviewTime = .25f;
                var enemy = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 8);
                grid.TickRetreat(0);
                music.PreviewTime = .99f;
                grid.TickRetreat(100);
                Check(enemy.Row == 8, "Retreat waits for the next soundtrack beat");
                music.PreviewTime = 1;
                grid.TickRetreat(0);
                Check(enemy.Row == 7, "Retreat moves one space on a beat");
                grid.TickRetreat(100);
                Check(enemy.Row == 7, "Paused soundtrack cannot repeat a retreat step");
                music.PreviewTempo = 180;
                music.PreviewTime = 2f / 3;
                grid.TickRetreat(0);
                Check(enemy.Row == 6, "Retreat follows a faster tempo");
                music.PreviewTime = 4f / 3;
                grid.TickRetreat(0);
                Check(enemy.Row == 4, "A long frame catches up exactly one space per missed beat");
            });
        }
        private static void CheckShieldBeats()
        {
            foreach (float tempo in new[] { 60f, 180f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = tempo;
                music.PreviewTime = .1f;
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                var ability = blue.GetComponent<EnemyAbilities>();
                float due = music.PlaybackSeconds + ability.CooldownRemaining;
                float beat = music.BeatDuration;
                music.PreviewTime = due + 2 * beat;
                ability.Tick(0);
                var line = blue.Visuals.Root.Find("Circular shield trace core").GetComponent<LineRenderer>();
                Check(line.enabled && (line.GetPosition(0) + line.GetPosition(line.positionCount - 1)).magnitude < .001f,
                    "A tick landing two beats after the cooldown shows a semicircle");
                ability.Tick(100);
                Check(line.enabled && !ability.ShieldActive && !ability.Absorb(EnemyColor.Red),
                    "Wall time leaves the partial shield frozen when music is paused");
                music.PreviewTime = due + 4 * beat - .001f;
                ability.Tick(0);
                Check(!ability.ShieldActive, "A shield remains inactive just before its fourth soundtrack beat");
                music.PreviewTime = due + 4 * beat;
                ability.Tick(0);
                Check(ability.ShieldActive && !line.enabled, "Four soundtrack beats complete the shield at either tempo");
            });
        }

        private static void CheckAudioDrivenRed()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                var clip = AudioClip.Create("Ability beat fixture", 44100 * 30, 1, 44100, false);
                try
                {
                    music.Source.clip = clip;
                    music.Source.timeSamples = 44100;
                    var red = ProgressionChecks.Add(grid, EnemyColor.Red, 1, 0);
                    var ability = red.GetComponent<EnemyAbilities>();
                    float due = music.PlaybackSeconds + ability.CooldownRemaining;
                    Check(Mathf.Abs(music.BeatPositionAtTime(due) - Mathf.Round(music.BeatPositionAtTime(due))) < .0001f,
                        "Real enemy deadline is on a soundtrack beat despite a fractional spawn time");
                    int before = UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length;
                    music.Source.timeSamples = Mathf.FloorToInt((due - .002f) * clip.frequency);
                    ability.Tick(100);
                    Check(UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == before,
                        "Red cannot fire before its song beat even with a large frame delta");
                    music.Source.timeSamples = Mathf.CeilToInt(due * clip.frequency);
                    ability.Tick(.001f);
                    Check(UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == before + 1,
                        "Red fires when audio playback crosses its scheduled beat");
                    ability.Tick(100);
                    Check(UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None).Length == before + 1,
                        "Repeated ticks on the same audio beat never duplicate a shot");
                }
                finally { music.Source.clip = null; UnityEngine.Object.DestroyImmediate(clip); }
            });
        }
        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Ability beat check failed: " + message); }
    }
}
