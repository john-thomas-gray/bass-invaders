#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace CandyCruisers
{
    public sealed partial class AnimationPreviewStage
    {
        public enum PerformanceIssue { None, ShieldMesh, PreparedSounds, DeathPool, MimicConnectivity, PlayerReachability }
        private static readonly PerformanceIssue[] FixedIssues = { PerformanceIssue.ShieldMesh, PerformanceIssue.PreparedSounds,
            PerformanceIssue.DeathPool, PerformanceIssue.MimicConnectivity, PerformanceIssue.PlayerReachability };
        private static readonly string[] KeyNames = { "C", "C sharp", "D", "E flat", "E", "F", "F sharp", "G", "A flat", "A", "B flat", "B" };
        private static readonly FieldInfo PreviewKeyField = typeof(GameplayMusicPlayer).GetField("customTrackRelativeMajorTonic",
            BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly object[] BoxedKeys = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
        private readonly float[] performanceFrames = new float[240];
        private readonly float[] performancePeaks = new float[5];
        private readonly List<GridEnemy> performanceActors = new List<GridEnemy>(GridModel.Columns * GridModel.Rows);
        private readonly List<GridEnemy> performanceMimics = new List<GridEnemy>(16);
        private readonly List<GridEnemy> performanceHosts = new List<GridEnemy>(16);
        private readonly List<Vector2Int> performanceHostHomes = new List<Vector2Int>(16);
        private int performanceFrameHead, performanceFrameCount, performanceSkipFrames;
        private int shieldBaseline, soundBaseline, poolBaseline, mimicBaseline, reachBaseline, weightBaseline;
        private GridEnemy shieldMovedA, shieldMovedB, poolTarget, reachBlocker, reachPromoter;
        private float performanceMotionStart;
        private int performanceMotion;
        public bool IsPerformancePreview => IsPerformanceAnimation(Selected);
        public static bool IsPerformanceAnimation(Animation animation) => animation >= Animation.PerformanceSuite &&
            animation <= Animation.PerformancePlayerReachability;
        public PerformanceIssue ActivePerformanceIssue { get; private set; }
        public string PerformancePhase { get; private set; }
        public int PerformanceCompletedMask { get; private set; }
        public float PerformanceLastFrameMilliseconds { get; private set; }
        public float PerformanceWorldLoadMilliseconds { get; private set; }
        public float PerformanceSetupMilliseconds { get; private set; }
        public int PerformanceFrameCount => performanceFrameCount;
        public int PerformanceShieldDeflections { get; private set; }
        public int PerformanceShieldChanges { get; private set; }
        public int PerformanceSoundCues { get; private set; }
        public int PerformanceClipGrowth { get; private set; }
        public int PerformancePoolClears { get; private set; }
        public int PerformanceBurstGrowth { get; private set; }
        public int PerformanceDetachedMimics { get; private set; }
        public int PerformanceConvertedMimics { get; private set; }
        public int PerformanceReachabilityEvents { get; private set; }
        public float PerformancePeak(PerformanceIssue issue) => issue == PerformanceIssue.None ? 0 : performancePeaks[(int)issue - 1];
        public float PerformanceFrame(int index) => performanceFrames[(performanceFrameHead - performanceFrameCount + index + performanceFrames.Length) % performanceFrames.Length];
        public string PerformanceCounters
        {
            get
            {
                if (!Ready) return "";
                switch (ActivePerformanceIssue)
                {
                    case PerformanceIssue.ShieldMesh: return $"Shield rebuilds: {Grid.GroupShield.RebuildCount - shieldBaseline}   Deflections: {PerformanceShieldDeflections}";
                    case PerformanceIssue.PreparedSounds: return $"Cues played: {PerformanceSoundCues}   New clips: {Grid.GetComponent<SoundEffects>().GeneratedClipCount - soundBaseline}";
                    case PerformanceIssue.DeathPool:
                        var pool = Grid.GetComponent<EnemyDeathBurstPool>();
                        return $"Bursts in flight: {pool.AllocationCount - pool.AvailableCount}   Extra burst objects: {pool.AllocationCount - poolBaseline}";
                    case PerformanceIssue.MimicConnectivity:
                        int attached = 0;
                        foreach (var mimic in performanceMimics) if (mimic != null && Grid.Model.IsAttached(mimic.Id)) attached++;
                        return $"Attached: {attached}   Resolution passes: {Grid.MimicCoverageBuildCount - mimicBaseline}";
                    case PerformanceIssue.PlayerReachability:
                        return $"Reachability builds: {Player.Combat.Colors.ColorReachabilityBuildCount - reachBaseline}   Weight builds: {Player.Combat.Colors.ColorWeightBuildCount - weightBaseline}";
                    default: return "";
                }
            }
        }

        private void ResetPerformancePreview()
        {
            ActivePerformanceIssue = PerformanceIssue.None;
            PerformancePhase = "Preparing preview";
            PerformanceCompletedMask = 0;
            PerformanceLastFrameMilliseconds = PerformanceSetupMilliseconds = PerformanceWorldLoadMilliseconds = 0;
            performanceFrameHead = performanceFrameCount = performanceSkipFrames = 0;
            Array.Clear(performancePeaks, 0, performancePeaks.Length);
            PerformanceShieldDeflections = PerformanceShieldChanges = PerformanceSoundCues = PerformanceClipGrowth = 0;
            PerformancePoolClears = PerformanceBurstGrowth = PerformanceDetachedMimics = PerformanceConvertedMimics = 0;
            PerformanceReachabilityEvents = performanceMotion = 0;
            performanceMimics.Clear(); performanceHosts.Clear(); performanceHostHomes.Clear();
        }

        private void RecordPerformanceFrame()
        {
            if (performanceSkipFrames > 0) { performanceSkipFrames--; return; }
            if (ActivePerformanceIssue == PerformanceIssue.None) return;
            float milliseconds = Time.unscaledDeltaTime * 1000;
            PerformanceLastFrameMilliseconds = milliseconds;
            performanceFrames[performanceFrameHead] = milliseconds;
            performanceFrameHead = (performanceFrameHead + 1) % performanceFrames.Length;
            performanceFrameCount = Mathf.Min(performanceFrameCount + 1, performanceFrames.Length);
            int index = (int)ActivePerformanceIssue - 1;
            performancePeaks[index] = Mathf.Max(performancePeaks[index], milliseconds);
        }

        private void PreparePerformanceScenarios()
        {
            Session.Progress.Reset(19);
            spawner.enabled = false;
            Player.Tongue.Deflected += () => { if (ActivePerformanceIssue == PerformanceIssue.ShieldMesh) PerformanceShieldDeflections++; };
            Grid.GetComponent<SoundEffects>().CuePlayed += (effect, pitch) =>
            { if (ActivePerformanceIssue == PerformanceIssue.PreparedSounds) PerformanceSoundCues++; };
            float start = .25f;
            if (Selected == Animation.PerformanceSuite)
            {
                foreach (var issue in FixedIssues) start = SchedulePerformanceIssue(issue, start) + 1;
                ScenarioSeconds = start;
            }
            else
            {
                var issue = (PerformanceIssue)((int)Selected - (int)Animation.PerformanceShieldMesh + 1);
                ScenarioSeconds = SchedulePerformanceIssue(issue, start) + .25f;
            }
        }

        private float SchedulePerformanceIssue(PerformanceIssue issue, float start)
        {
            float duration = issue == PerformanceIssue.ShieldMesh ? 26 : issue == PerformanceIssue.PreparedSounds ? 20 :
                issue == PerformanceIssue.DeathPool ? 30 : issue == PerformanceIssue.MimicConnectivity ?
                16 + 2 * music.SecondsForBeats(EnemyAbilities.ImitationBeats) : 24;
            At(start, () => BeginPerformanceIssue(issue));
            switch (issue)
            {
                case PerformanceIssue.ShieldMesh:
                    float firstDeflection = Mathf.Max(2, music.SecondsForBeats(EnemyAbilities.ShieldTraceBeats) + .15f);
                    for (int i = 0; i < 4; i++) At(start + firstDeflection + i * 6, FirePerformanceShieldShot);
                    At(start + 6, () => { PerformancePhase = "Move one shield cell: open an interior hole"; Grid.TryMove(shieldMovedA.Id, 0, 8); });
                    At(start + 12, () => { PerformancePhase = "Move a second cell: reshape the same shield"; Grid.TryMove(shieldMovedB.Id, 1, 8); });
                    At(start + 18, () => { PerformancePhase = "Restore the shield, then repeat the collision queries";
                        Grid.TryMove(shieldMovedA.Id, 2, 3); Grid.TryMove(shieldMovedB.Id, 3, 3); });
                    break;
                case PerformanceIssue.PreparedSounds:
                    var effects = (SoundEffect[])Enum.GetValues(typeof(SoundEffect));
                    var playable = new List<SoundEffect>();
                    foreach (var effect in effects) if (SoundEffects.IsPlayableEffect(effect)) playable.Add(effect);
                    for (int key = 0; key < 12; key++)
                    {
                        int tonic = key;
                        float time = start + 2 + key * 1.25f;
                        string phase = "Prepared key " + (key + 1) + "/12: " + KeyNames[key];
                        At(time, () => { PerformancePhase = phase; PreviewKeyField.SetValue(music, BoxedKeys[tonic]);
                            Player.Combat.SetCelebrationSource(new PaletteBlend(GamePalette.GetBaseColor((EnemyColor)(tonic % 6))));
                            var sounds = Grid.GetComponent<SoundEffects>();
                            sounds.PlayCue(playable[tonic * 2 % playable.Count]);
                            sounds.PlayCue(playable[(tonic * 2 + 1) % playable.Count]); });
                        for (int note = 1; note <= 6; note++)
                        {
                            int step = note;
                            At(time + .1f + (note - 1) * .15f, () => { var sounds = Grid.GetComponent<SoundEffects>();
                                sounds.PlayCue(SoundEffect.EnemyDefeat, SoundEffects.DefeatPitch(step));
                                sounds.PlayCue(SoundEffect.ColorClear, ColorClearBarAnimation.TonePitch(step));
                                sounds.PlayCue(SoundEffect.BarPowerUp, ColorClearBarAnimation.TonePitch(step)); });
                        }
                    }
                    break;
                case PerformanceIssue.DeathPool:
                    At(start + 2, () => ClearPerformancePool("Ordinary chain: twelve shard bursts"));
                    At(start + 6, PrepareHeavyPoolFixture);
                    At(start + 8, () => ClearPerformancePool("First 65-enemy color clear: watch creation and return"));
                    At(start + 18, PrepareHeavyPoolFixture);
                    At(start + 20, () => ClearPerformancePool("Repeat 65-enemy clear: reuse the same burst objects"));
                    break;
                case PerformanceIssue.MimicConnectivity:
                    float windup = music.SecondsForBeats(EnemyAbilities.ImitationBeats);
                    At(start + 2, BeginPerformanceImitations);
                    At(start + 3 + windup, () => PerformancePhase = "Hold fifteen regular mimics: steady cached connectivity");
                    At(start + 6 + windup, () => { PerformancePhase = "Move host bridges: detach every unsupported mimic";
                        for (int i = 0; i < performanceHosts.Count; i++) { var home = performanceHostHomes[i];
                            Grid.TryMove(performanceHosts[i].Id, home.x, home.y + 1); }
                        Grid.RefreshMimicCoverage();
                        foreach (var mimic in performanceMimics) if (!Grid.Model.IsAttached(mimic.Id)) PerformanceDetachedMimics++; });
                    At(start + 9 + windup, () => { PerformancePhase = "Restore hosts and repeat live imitation";
                        for (int i = 0; i < performanceHosts.Count; i++) { var home = performanceHostHomes[i];
                            Grid.TryMove(performanceHosts[i].Id, home.x, home.y); }
                        BeginPerformanceImitations(); });
                    At(start + 12 + 2 * windup, PrepareConversionFixture);
                    At(start + 13 + 2 * windup, BeginPerformanceImitations);
                    // Conversion needs its own live windup; extend the final hold at slow tempos.
                    duration = 16 + 3 * windup;
                    break;
                case PerformanceIssue.PlayerReachability:
                    At(start + 2, () => { PerformancePhase = "Continuous fleet motion: reuse unchanged column weights"; performanceMotion = 1; performanceMotionStart = Elapsed; });
                    At(start + 6, () => { performanceMotion = 0; Grid.transform.position = new Vector3(0, 4, 0);
                        PerformancePhase = "Continuous player motion: update reachable origins"; performanceMotion = 2; performanceMotionStart = Elapsed; PerformanceReachabilityEvents++; });
                    At(start + 10, PrepareReachLaneFixture);
                    At(start + 13, () => { PerformancePhase = "Open a movement lane: the distant target becomes reachable";
                        Grid.TryMove(reachBlocker.Id, 1, 3); PerformanceReachabilityEvents++; });
                    At(start + 16, PrepareReachPromotionFixture);
                    At(start + 18, () => { PerformancePhase = "Third Blue arrives: promotion blocks the held Red"; reachPromoter = Add(EnemyColor.Blue, 2, 5);
                        Grid.RefreshSpecials(); Player.Combat.RefreshColor(); PerformanceReachabilityEvents++; });
                    At(start + 21, () => { PerformancePhase = "Change the blocking shield color: Red is exposed again";
                        Grid.SetColor(Grid.Model.At(0, 5).Id, EnemyColor.Purple);
                        Player.Combat.Colors.PrepareNextWave(new[] { EnemyColor.Red }, EnemyColor.Red); PerformanceReachabilityEvents++; });
                    break;
            }
            At(start + duration, () => CompletePerformanceIssue(issue));
            return start + duration;
        }

        private void BeginPerformanceIssue(PerformanceIssue issue)
        {
            ActivePerformanceIssue = issue;
            performanceFrameHead = performanceFrameCount = 0;
            performanceMotion = 0;
            performanceMimics.Clear(); performanceHosts.Clear(); performanceHostHomes.Clear();
            SetupPerformanceFixture(() =>
            {
                Player.ResetForRun(); Player.Combat.SetCelebrationColor(null);
                Player.transform.position = new Vector3(0, -4.6f, 0);
                Grid.transform.position = new Vector3(0, 4, 0);
                PreviewKeyField.SetValue(music, BoxedKeys[0]);
                switch (issue)
                {
                    case PerformanceIssue.ShieldMesh:
                        for (int row = 0; row < 8; row++) for (int column = 0; column < 6; column++) Add(EnemyColor.Blue, column, row);
                        Add(EnemyColor.Red, 5, 8);
                        shieldMovedA = Grid.View(Grid.Model.At(2, 3).Id); shieldMovedB = Grid.View(Grid.Model.At(3, 3).Id);
                        break;
                    case PerformanceIssue.PreparedSounds:
                    case PerformanceIssue.PlayerReachability:
                        for (int row = 0; row < 8; row++) for (int column = 0; column < 6; column++)
                            Add((row + column) % 2 == 0 ? EnemyColor.Red : EnemyColor.Blue, column, row);
                        break;
                    case PerformanceIssue.DeathPool:
                        for (int row = 0; row < 2; row++) for (int column = 0; column < 6; column++) Add(EnemyColor.Blue, column, row);
                        Add(EnemyColor.Blue, 0, 5); Add(EnemyColor.Red, 5, 5);
                        poolTarget = Grid.View(Grid.Model.At(0, 0).Id);
                        break;
                    case PerformanceIssue.MimicConnectivity:
                        for (int row = 0; row < 10; row++)
                        {
                            if (row % 2 == 0) { AddPerformanceMimic(0, 1, row); AddPerformanceMimic(5, 4, row); }
                            else AddPerformanceMimic(2, 3, row);
                        }
                        break;
                }
            });
            shieldBaseline = Grid.GroupShield.RebuildCount;
            soundBaseline = Grid.GetComponent<SoundEffects>().GeneratedClipCount;
            poolBaseline = Grid.GetComponent<EnemyDeathBurstPool>().AllocationCount;
            mimicBaseline = Grid.MimicCoverageBuildCount;
            reachBaseline = Player.Combat.Colors.ColorReachabilityBuildCount;
            weightBaseline = Player.Combat.Colors.ColorWeightBuildCount;
            PerformancePhase = "Settling, then steady baseline";
        }

        private void SetupPerformanceFixture(Action populate)
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            PerformancePhase = "Fixture setup (excluded from live-play peak)";
            performanceMotion = 0;
            Player.Tongue.Cancel();
            ClearEnemies();
            populate();
            Grid.RefreshSpecials(); Grid.RefreshMimicCoverage(); Player.Combat.RefreshColor();
            spawner.enabled = false; Player.Survival.ControlsLocked = true;
            PerformanceSetupMilliseconds = (float)timer.Elapsed.TotalMilliseconds;
            // Scene/fixture construction and its first render are identified separately.
            performanceSkipFrames = 2;
        }

        private void FirePerformanceShieldShot()
        {
            PerformancePhase = "Fire a Red tongue into the shield: repeat cached collision queries";
            Player.Combat.Colors.PrepareNextWave(new[] { EnemyColor.Red }, EnemyColor.Red);
            Player.Survival.ControlsLocked = false;
            if (Player.Combat.Fire()) ShotsFired++;
            Player.Survival.ControlsLocked = true;
        }

        private void PrepareHeavyPoolFixture()
        {
            SetupPerformanceFixture(() =>
            {
                for (int row = 0; row < GridModel.Rows; row++) for (int column = 0; column < GridModel.Columns; column++)
                    Add(column == 5 && row == 0 ? EnemyColor.Red : EnemyColor.Blue, column, row);
                poolTarget = Grid.View(Grid.Model.At(0, 0).Id);
            });
        }

        private void ClearPerformancePool(string phase)
        {
            PerformancePhase = phase;
            Grid.Combat.ClearMatchingChain(poolTarget.Id, EnemyColor.Blue);
            PerformancePoolClears++;
        }

        private void AddPerformanceMimic(int hostColumn, int mimicColumn, int row)
        {
            performanceHosts.Add(Add(EnemyColor.Blue, hostColumn, row));
            performanceHostHomes.Add(new Vector2Int(hostColumn, row));
            performanceMimics.Add(Add(EnemyColor.Yellow, mimicColumn, row));
        }

        private void BeginPerformanceImitations()
        {
            PerformancePhase = "Start live Yellow copying across the formation";
            for (int i = 0; i < performanceMimics.Count; i++)
            {
                var ability = performanceMimics[i].GetComponent<EnemyAbilities>();
                ability.Suspended = false;
                if (ability.BeginImitation(performanceHosts[i])) ImitationsShown++;
            }
        }

        private void PrepareConversionFixture()
        {
            performanceMimics.Clear(); performanceHosts.Clear(); performanceHostHomes.Clear();
            SetupPerformanceFixture(() =>
            {
                for (int row = 0; row < 10; row += 2)
                {
                    AddPerformanceMimic(0, 1, row); Add(EnemyColor.Blue, 2, row);
                    AddPerformanceMimic(3, 4, row); Add(EnemyColor.Blue, 5, row);
                }
            });
            PerformancePhase = "Ten copying junctions: prepare opposite-side conversion";
        }

        private void PrepareReachLaneFixture()
        {
            SetupPerformanceFixture(() =>
            {
                Grid.transform.position = Vector3.zero; Player.transform.position = new Vector3(0, -4.6f, 0);
                Add(EnemyColor.Red, 5, 0);
                reachBlocker = Add(EnemyColor.Red, 1, 6); Add(EnemyColor.Red, 4, 6);
            });
            PerformancePhase = "Narrow movement lane: distant targets are unreachable";
            PerformanceReachabilityEvents++;
        }

        private void PrepareReachPromotionFixture()
        {
            SetupPerformanceFixture(() =>
            {
                Grid.transform.position = new Vector3(0, 4, 0); Player.transform.position = new Vector3(0, -4.6f, 0);
                Add(EnemyColor.Red, 0, 2); Player.Combat.RefreshColor();
                Add(EnemyColor.Blue, 0, 5); Add(EnemyColor.Blue, 1, 5);
            });
            PerformancePhase = "Hold Red behind two ordinary Blues; wait for promotion";
            PerformanceReachabilityEvents++;
        }

        private void TickPerformanceScenario()
        {
            if (performanceMotion == 1) Grid.transform.position = new Vector3(Mathf.Sin((Elapsed - performanceMotionStart) * 2) * .2f, 4, 0);
            if (performanceMotion == 2) Player.transform.position = new Vector3(Mathf.Sin((Elapsed - performanceMotionStart) * 2) * 1.7f, -4.6f, 0);
            Grid.RefreshMimicCoverage();
        }

        private void PresentPerformanceAbilities()
        {
            Grid.GetComponentsInChildren(false, performanceActors);
            foreach (var enemy in performanceActors)
            {
                var ability = enemy.GetComponent<EnemyAbilities>();
                bool live = ActivePerformanceIssue == PerformanceIssue.ShieldMesh && enemy.Color == EnemyColor.Blue ||
                    ActivePerformanceIssue == PerformanceIssue.MimicConnectivity &&
                    (enemy.Color == EnemyColor.Blue || ability.IsTransforming || Grid.Model.IsAttached(enemy.Id));
                ability.Suspended = !live;
                if (!live) enemy.GetComponent<EnemyPresentation>().Tick(Time.deltaTime, ability.AbilityColor, 0);
            }
        }

        private void CompletePerformanceIssue(PerformanceIssue issue)
        {
            PerformanceCompletedMask |= 1 << ((int)issue - 1);
            PerformancePhase = "Sequence complete";
            performanceMotion = 0;
            switch (issue)
            {
                case PerformanceIssue.ShieldMesh: PerformanceShieldChanges = Grid.GroupShield.RebuildCount - shieldBaseline; break;
                case PerformanceIssue.PreparedSounds: PerformanceClipGrowth = Grid.GetComponent<SoundEffects>().GeneratedClipCount - soundBaseline; break;
                case PerformanceIssue.DeathPool: PerformanceBurstGrowth = Grid.GetComponent<EnemyDeathBurstPool>().AllocationCount - poolBaseline; break;
                case PerformanceIssue.MimicConnectivity:
                    foreach (var mimic in performanceMimics) if (mimic != null && mimic.Color != EnemyColor.Yellow) PerformanceConvertedMimics++;
                    break;
            }
        }
    }
}
#endif
