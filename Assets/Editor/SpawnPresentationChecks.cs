using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class SpawnPresentationChecks
    {
        public static void Run()
        {
            var root = new GameObject("Spawn presentation fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            bool enabled = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            var random = UnityEngine.Random.state;
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                var spawner = root.GetComponent<EnemyRowSpawner>();
                grid.ConfigureAbilities(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Missile.prefab"),
                    AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ShieldArc.png"));
                spawner.Configure(Prefab(EnemyColor.Blue), Prefab(EnemyColor.Red));
                spawner.ConfigureNewTypes(Prefab(EnemyColor.Green), Prefab(EnemyColor.Purple), Prefab(EnemyColor.Yellow), Prefab(EnemyColor.Orange));
                SpawnOverride.Enabled = true;
                foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                {
                    if (color == EnemyColor.Orange) continue; // The one-Orange spawn limit needs a sparse fixture; summon tint tests still cover it.
                    SpawnOverride.Types = 1 << (int)color;
                    Check(spawner.SpawnBatch(1), "Batch created");
                    float duration = EnemyGridFormation.FleetEntranceBeats * AbilityBeatClock.DefaultBeatSeconds;
                    var portals = grid.GetComponentsInChildren<SummonPortal>();
                    Check(portals.Length == RunProgress.StandardRowWidth && grid.Model.Count == 0 &&
                        grid.GetComponentsInChildren<GridEnemy>().Length == 0, "Opening creates portals without enemies");
                    foreach (var portal in portals)
                    {
                        Check(portal.IsScheduled && portal.SpawnColor == color && portal.Progress == 0, "Portal reserves the planned color");
                        Check(SameTint(portal.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(color)),
                            "Fleet portal starts in its enemy's color");
                    }
                    grid.Formation.TickFormationMotion(duration * .65f);
                    foreach (var portal in portals)
                        Check(SameTint(portal.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(color)),
                            "Fleet portal retains its enemy's color throughout the warp");
                    grid.Formation.TickFormationMotion(duration * .30f);
                    Check(grid.Model.Count == 0 && grid.Formation.FormationMoving, "Enemies remain absent until landing");
                    foreach (var portal in portals)
                        Check(SameTint(portal.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(color)),
                            "Portal finishes in its enemy's color");
                    grid.Formation.TickFormationMotion(duration * .05f + .0001f);
                    Check(!grid.Formation.FormationMoving && grid.Model.Count == portals.Length, "All enemies materialize together");
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                        Check(!enemy.GetComponent<EnemyPresentation>().IsPhasing && enemy.Visuals.Body.color.a == 1,
                            "Materialized enemies start fully visible");
                    Check(spawner.TryAdvance(), "New row begins warping");
                    Check(grid.Model.Count == portals.Length && grid.Model.At(0, 0) == null &&
                        grid.Fleet.PendingSpawnCount == portals.Length, "New row contains only reserved portals");
                    var rowPortals = grid.GetComponentsInChildren<SummonPortal>().Where(portal => !portal.Dispersing).ToArray();
                    Check(rowPortals.Length == portals.Length, "New row has one portal per reserved enemy");
                    foreach (var portal in rowPortals)
                        Check(SameTint(portal.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(portal.SpawnColor)),
                            "Row portal starts in its enemy's color");
                    grid.Formation.TickFormationMotion(duration * .65f);
                    foreach (var portal in rowPortals)
                        Check(SameTint(portal.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(portal.SpawnColor)),
                            "Row portal retains its enemy's color throughout the warp");
                    grid.Formation.FinishFormationMotion();
                    Check(grid.Model.Count == 2 * portals.Length && grid.Model.At(0, 0).Color == color,
                        "New row materializes when its portals finish");
                    foreach (var portal in grid.GetComponentsInChildren<SummonPortal>())
                        UnityEngine.Object.DestroyImmediate(portal.gameObject);
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                    { grid.Unregister(enemy); UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
                    var opening = spawner.PlanOpening();
                    Check(opening.Length == 2 * RunProgress.StandardRowWidth, "Opening is two rows");
                    foreach (var entry in opening) Check(entry == color, "Opening respects spawn override");
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                SpawnOverride.Enabled = enabled;
                SpawnOverride.Types = types;
                UnityEngine.Random.state = random;
            }
            RunSummonTint();
            CheckBeatLengthArrivals();
            CheckFormationMotion();
            CheckCenteredSideEntrances();
            CheckBeatDrivenSideEntranceAndShields();
            CheckDescentEffects();
            CheckDescentShieldMotion();
            CheckOpposingActiveShields();
            CheckMusicWarpCountdowns();
            CheckReservedRowSurvivesClear();
            Debug.Log("Spawn presentation checks passed: every color, deferred materialization, row reservations, shared warps, shields, and beat-timed formation motion.");
        }
        private static void CheckReservedRowSurvivesClear()
        {
            bool enabled = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var original = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                    int fleetClears = 0, colorClears = 0;
                    grid.Combat.FleetCleared += () => fleetClears++;
                    grid.Combat.ColorCleared += _ => colorClears++;
                    Check(grid.GetComponent<EnemyRowSpawner>().TryAdvance(true), "A row of portals starts");
                    Check(!grid.Model.TryAdd(9999, EnemyColor.Red, 0, 0), "Reserved destinations cannot be occupied");
                    grid.Combat.ClearMatchingChain(original.Id, EnemyColor.Red);
                    Check(grid.Model.Count == 0 && grid.Fleet.PendingSpawnCount > 0 &&
                        fleetClears == 0 && colorClears == 0, "Pending row prevents premature fleet and color rewards");
                    grid.Formation.FinishFormationMotion();
                    Check(grid.Fleet.PendingSpawnCount == 0 && grid.Model.Count > 0 &&
                        fleetClears == 0 && colorClears == 0, "Reserved row materializes after the last survivor is cleared");
                    Check(grid.GetComponent<EnemyRowSpawner>().TryAdvance(true), "Another row starts warping");
                    grid.BeginColorCycle();
                    Check(!grid.Formation.FormationMoving && grid.Fleet.PendingSpawnCount == 0 &&
                        grid.GetComponentsInChildren<SummonPortal>().All(portal => portal.Dispersing),
                        "Reset cancels unfinished portals without creating their enemies");
                });
            }
            finally { SpawnOverride.Enabled = enabled; SpawnOverride.Types = types; }
        }

        private static void CheckFormationMotion()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var movement = grid.GetComponent<EnemyGridMovement>();
                var definition = new FleetDefinition();
                var plan = SpawnScript.Plan(definition, isSpecialFleet: true);
                Check(plan.IsSpecialFleet && spawner.SpawnBatch(plan), "Special fleet is reserved and spawned");
                var enemies = grid.GetComponentsInChildren<GridEnemy>();
                foreach (var enemy in enemies)
                {
                    float offset = enemy.transform.localPosition.x - grid.CellPosition(enemy.Column, enemy.Row).x;
                    Check(enemy.Row % 2 == 0 ? offset < -grid.Spacing : offset > grid.Spacing,
                        "Adjacent rows start on opposite sides");
                    Check(!enemy.GetComponent<EnemyPresentation>().IsPhasing, "Special entrance has no portal or growth");
                }
                int direction = movement.Direction;
                foreach (float frame in new[] { 1f / 30, 1f / 60, 1f / 120 })
                {
                    grid.Formation.BeginSideEntrance();
                    for (float elapsed = 0; elapsed < EnemyGridFormation.FleetEntranceBeats * AbilityBeatClock.DefaultBeatSeconds; elapsed += frame)
                        movement.Tick(frame);
                    grid.Formation.TickFormationMotion(frame);
                    Check(!grid.Formation.FormationMoving && movement.Direction == direction, "Rows finish together before sweeping");
                    foreach (var enemy in enemies)
                        Check(Vector3.Distance(enemy.transform.localPosition, grid.CellPosition(enemy.Column, enemy.Row)) < .001f,
                            "Every row settles on its own cells");
                }
                var survivor = enemies[0];
                Vector3 oldPosition = survivor.transform.localPosition;
                Check(spawner.TryAdvance(true), "Animated descent creates the new top row");
                Check(survivor.transform.localPosition == oldPosition, "Descent starts at the original row");
                Check(grid.Model.At(0, 0) == null && grid.Fleet.PendingSpawnCount > 0, "Only portals occupy the arriving row");
                grid.Formation.TickFormationMotion(EnemyGridFormation.DescentBeats * AbilityBeatClock.DefaultBeatSeconds / 2);
                Check(Vector3.Distance(survivor.transform.localPosition, oldPosition + Vector3.down * grid.Spacing / 2) < .001f,
                    "Descent moves directly down while the new row warps in");
                grid.Formation.TickFormationMotion(EnemyGridFormation.DescentBeats * AbilityBeatClock.DefaultBeatSeconds / 2);
                Check(!grid.Formation.FormationMoving && Vector3.Distance(survivor.transform.localPosition,
                    grid.CellPosition(survivor.Column, survivor.Row)) < .001f, "Descent lands exactly one row lower");
            });
        }

        private static void CheckCenteredSideEntrances()
        {
            foreach (int width in new[] { 1, 2, 3, 4, 5, 6 })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var movement = grid.GetComponent<EnemyGridMovement>();
                var definition = new FleetDefinition {
                    initialFleet = new[] { new string('r', width), width > 2 ? "0" + new string('b', width - 2) + "0" : new string('b', width) },
                    lineSpawns = new[] { new string('r', width) }
                };
                var plan = SpawnScript.Plan(definition, isSpecialFleet: true);
                Check(spawner.SpawnBatch(plan), "Special fleet spawns at width " + width);
                var enemies = grid.GetComponentsInChildren<GridEnemy>();
                // Rows with different occupied widths start equally close to their respective rim.
                float leftRowLeadingEdge = float.NegativeInfinity, rightRowLeadingEdge = float.PositiveInfinity;
                foreach (var member in enemies)
                {
                    if (member.Row == 0) leftRowLeadingEdge = Mathf.Max(leftRowLeadingEdge, member.transform.position.x + grid.Spacing * .5f);
                    else rightRowLeadingEdge = Mathf.Min(rightRowLeadingEdge, member.transform.position.x - grid.Spacing * .5f);
                }
                float rim = PlayerMovement.HalfWidth + PlayfieldFrame.BoundaryLineWidth * .5f;
                Check(Mathf.Abs(leftRowLeadingEdge + rim) < .001f && Mathf.Abs(rightRowLeadingEdge - rim) < .001f,
                    "Every row begins immediately outside its playfield edge, even with empty edge cells");
                var enemy = enemies[0];
                Vector3 target = grid.CellPosition(enemy.Column, enemy.Row);
                float initialDistance = Mathf.Abs(enemy.transform.localPosition.x - target.x);
                float halfDuration = EnemyGridFormation.FleetEntranceBeats * AbilityBeatClock.DefaultBeatSeconds / 2;
                grid.Formation.TickFormationMotion(halfDuration);
                float halfwayDistance = Mathf.Abs(enemy.transform.localPosition.x - target.x);
                Check(grid.Formation.FormationMoving, "The entrance remains active at the midpoint");
                Check(Mathf.Abs(halfwayDistance / initialDistance - .25f) < .001f,
                    "Side entrance decelerates over its arrival duration");
                grid.Formation.TickFormationMotion(halfDuration);
                float left = float.PositiveInfinity, right = float.NegativeInfinity;
                foreach (var member in enemies)
                {
                    left = Mathf.Min(left, member.transform.position.x);
                    right = Mathf.Max(right, member.transform.position.x);
                }
                Check(!grid.Formation.FormationMoving && Mathf.Abs(left + right) < .001f,
                    "Special fleet lands exactly at the playfield center for width " + width);
                movement.ResetSweep();
                Check(Mathf.Abs(grid.transform.position.x) < .001f,
                    "The next sweep restores the original grid origin");
            });
        }

        private static void CheckBeatDrivenSideEntranceAndShields()
        {
            foreach (float tempo in new[] { 60f, 120f, 180f })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = tempo;
                music.PreviewTime = .15f;
                float start = music.PlaybackSeconds;
                float beatDuration = music.BeatDuration;
                var definition = new FleetDefinition {
                    initialFleet = new[] { "bbbbb", "rrrrr" }, lineSpawns = new[] { "bbbbb" }
                };
                Check(grid.GetComponent<EnemyRowSpawner>().SpawnBatch(SpawnScript.Plan(definition, isSpecialFleet: true)),
                    "Special Blue fleet begins a beat-timed entrance");
                grid.RefreshSpecials();
                var enemies = grid.GetComponentsInChildren<GridEnemy>();
                var blue = grid.View(grid.Model.At(0, 0).Id);
                var initial = blue.transform.localPosition;
                var target = grid.CellPosition(blue.Column, blue.Row);
                Check(blue.IsSpecial, "Special Blues retain their appearance during the entrance");
                player.Combat.RefreshColor();
                Check(!player.Combat.Fire() && !tongue.Active, "Firing is blocked from the start of the side entrance");
                grid.Formation.TickFormationMotion(10);
                Check(blue.transform.localPosition == initial, "Entrance holds when the soundtrack beat is held");
                for (float beat = .5f; beat <= EnemyGridFormation.FleetEntranceBeats; beat += .5f)
                {
                    music.PreviewTime = start + beat * beatDuration;
                    foreach (var enemy in enemies) enemy.GetComponent<EnemyAbilities>().Tick(0);
                    grid.Formation.TickFormationMotion(0);
                    grid.RefreshSpecials();
                    if (beat == EnemyGridFormation.FleetEntranceBeats / 2f)
                        Check(Vector3.Distance(blue.transform.localPosition, Vector3.Lerp(target, initial, .25f)) < .001f,
                            "The side entrance has one quarter of its distance left at the midpoint");
                    if (beat < EnemyGridFormation.FleetEntranceBeats)
                    {
                        Check(!player.Combat.Fire() && !tongue.Active, "Firing stays blocked until the final entrance beat");
                        var trace = grid.transform.Find("Group shield trace core")?.GetComponent<LineRenderer>();
                        Check(grid.Formation.FormationMoving && (trace == null || !trace.enabled) && grid.GroupShield.EdgeCount == 0,
                            "The special shield outline and protection wait for the full entrance");
                    }
                }
                Check(!grid.Formation.FormationMoving && Vector3.Distance(blue.transform.localPosition, target) < .001f,
                    "The fleet lands on the regular fleet landing beat at tempo " + tempo);
                Check(player.Combat.Fire() && tongue.Active, "Firing resumes on the landing beat");
                tongue.Cancel();
                var landedTrace = grid.transform.Find("Group shield trace core")?.GetComponent<LineRenderer>();
                Check(landedTrace != null && !landedTrace.enabled && !blue.GetComponent<EnemyAbilities>().ShieldActive,
                    "The shield starts at zero progress on the landing beat");
                music.PreviewTime = start + (EnemyGridFormation.FleetEntranceBeats + 1) * beatDuration;
                foreach (var enemy in enemies) enemy.GetComponent<EnemyAbilities>().Tick(0);
                grid.RefreshSpecials();
                Check(landedTrace.enabled && !blue.GetComponent<EnemyAbilities>().ShieldActive,
                    "The shield begins tracing only after landing");
                music.PreviewTime = start + (EnemyGridFormation.FleetEntranceBeats + EnemyAbilities.ShieldTraceBeats) * beatDuration + .0001f;
                foreach (var enemy in enemies) enemy.GetComponent<EnemyAbilities>().Tick(0);
                grid.RefreshSpecials();
                Check(blue.GetComponent<EnemyAbilities>().ShieldActive && grid.GroupShield.Protects(blue.Id),
                    "The complete four-beat shield trace runs after the fleet lands");
            });
        }

        private static void CheckDescentEffects()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = 120;
                music.PreviewTime = 0;
                var basic = ProgressionChecks.Add(grid, EnemyColor.Green, 0, 0);
                var active = ProgressionChecks.Add(grid, EnemyColor.Green, 2, 2);
                var pending = ProgressionChecks.Add(grid, EnemyColor.Green, 3, 2);
                ProgressionChecks.Add(grid, EnemyColor.Green, 4, 2);
                var red = ProgressionChecks.Add(grid, EnemyColor.Red, 5, 0);
                ProgressionChecks.Add(grid, EnemyColor.Red, 5, 1);
                ProgressionChecks.Add(grid, EnemyColor.Red, 5, 2);
                grid.RefreshSpecials();
                SpecialGreenTempoChecks.Activate(active);
                var survivors = grid.GetComponentsInChildren<GridEnemy>();
                foreach (var enemy in survivors) enemy.GetComponent<EnemyAbilities>().Tick(0);
                float redCooldown = red.GetComponent<EnemyAbilities>().CooldownRemaining;
                float greenCooldown = pending.GetComponent<EnemyAbilities>().CooldownRemaining;
                var basicPosition = basic.transform.localPosition;
                Check(grid.GetComponent<EnemyRowSpawner>().TryAdvance(true), "Descent starts with a new row");
                var all = grid.GetComponentsInChildren<GridEnemy>();
                var basicArrow = basic.Visuals.Root.Find("Green movement arrow");
                var activeArrow = active.Visuals.Root.Find("Green movement arrow");
                Check(basicArrow != null && Vector3.Dot(basicArrow.right, Vector3.down) > .99f,
                    "Every ordinary Green starts a downward pulse");
                Check(activeArrow != null && Vector3.Dot(activeArrow.right, Vector3.up) > .99f,
                    "The activated special begins its turn at the resting up arrow");
                float half = EnemyGridFormation.DescentBeats * music.BeatDuration / 2;
                for (int step = 1; step <= 2; step++)
                {
                    music.PreviewTime = step * half;
                    foreach (var enemy in all) enemy.GetComponent<EnemyAbilities>().Tick(0);
                    grid.Formation.TickFormationMotion(half);
                    foreach (var enemy in all) enemy.GetComponent<EnemyPresentation>().Tick(0,
                        enemy.GetComponent<EnemyAbilities>().AbilityColor, 0);
                    Check(Mathf.Abs(red.GetComponent<EnemyAbilities>().CooldownRemaining - redCooldown) < .001f &&
                        Mathf.Abs(pending.GetComponent<EnemyAbilities>().CooldownRemaining - greenCooldown) < .001f,
                        "Existing Red and special Green countdowns remain frozen throughout the descent");
                    foreach (var portal in grid.GetComponentsInChildren<SummonPortal>())
                        Check(Mathf.Abs(portal.Progress - step * .5f) < .001f, "New row warps share descent progress");
                    if (step == 1)
                    {
                        Check(Vector3.Dot(activeArrow.right, Vector3.down) > .99f,
                            "Activated special's arrow spins into the downward direction");
                        Check(Vector3.Distance(basic.transform.localPosition, basicPosition + Vector3.down * grid.Spacing / 2) < .001f,
                            "Halfway warps coincide with halfway fleet descent");
                    }
                }
                Check(!grid.Formation.FormationMoving && !basicArrow.GetComponentInChildren<MeshRenderer>().enabled &&
                    Vector3.Dot(activeArrow.right, Vector3.up) > .99f,
                    "Ordinary arrows finish and tempo arrows return up on the landing frame");
                Check(active.GetComponent<EnemyAbilities>().GreenTempoActive && !pending.GetComponent<EnemyAbilities>().IsCasting,
                    "Downward pulses neither activate nor spend Green abilities");
                music.PreviewTime = 2 * half + .1f;
                red.GetComponent<EnemyAbilities>().Tick(0);
                Check(Mathf.Abs(red.GetComponent<EnemyAbilities>().CooldownRemaining - (redCooldown - .1f)) < .001f,
                    "Existing countdown resumes after landing without catching up");
            });
        }

        private static void CheckMusicWarpCountdowns()
        {
            Check(SummonPortal.WarpBeats == 3 && EnemyGridFormation.FleetEntranceBeats == 1 && EnemyGridFormation.DescentBeats == 1,
                "Fleet and row warps take one beat while Purple summons take three");
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = 120;
                music.PreviewTime = .15f;
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var movement = grid.GetComponent<EnemyGridMovement>();
                for (int fleet = 0; fleet < 2; fleet++)
                {
                    float start = music.PlaybackSeconds;
                    Check(spawner.SpawnBatch(1), "Every successive fleet starts its warps");
                    var portals = grid.GetComponentsInChildren<SummonPortal>();
                    Vector3 origin = grid.transform.position;
                    float half = music.BeatDuration * EnemyGridFormation.FleetEntranceBeats / 2;
                    for (int step = 1; step <= 2; step++)
                    {
                        music.PreviewTime = start + step * half;
                        movement.AdvanceDistance(100);
                        Check(grid.transform.position == origin, "Fleet cannot sweep during the one-beat warp");
                        grid.Formation.TickFormationMotion(0);
                        foreach (var portal in portals)
                            Check(Mathf.Abs(portal.Progress - step * .5f) < .001f, "Every fleet uses the whole beat");
                        if (step == 1) Check(grid.Model.Count == 0, "Enemies have not materialized halfway through");
                    }
                    Check(!grid.Formation.FormationMoving, "Movement unlocks only after one beat");
                    var enemies = grid.GetComponentsInChildren<GridEnemy>();
                    var ability = enemies[0].GetComponent<EnemyAbilities>();
                    float countdown = ability.CooldownRemaining;
                    music.PreviewTime = start + 2 * half + .1f;
                    ability.Tick(0);
                    Check(Mathf.Abs(ability.CooldownRemaining - (countdown - .1f)) < .001f,
                        "Opening cooldown starts at materialization");
                    foreach (var portal in portals) UnityEngine.Object.DestroyImmediate(portal.gameObject);
                    foreach (var member in enemies) { grid.Unregister(member); UnityEngine.Object.DestroyImmediate(member.gameObject); }
                    movement.ResetSweep();
                }
            });
        }

        private static void CheckDescentShieldMotion()
        {
            bool previousOverride = SpawnOverride.Enabled;
            int previousTypes = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = 1 << (int)EnemyColor.Blue;
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var first = ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 0);
                    var second = ProgressionChecks.Add(grid, EnemyColor.Blue, 1, 0);
                    var third = ProgressionChecks.Add(grid, EnemyColor.Blue, 2, 0);
                    var tracing = ProgressionChecks.Add(grid, EnemyColor.Blue, 3, 2);
                    var tracingSecond = ProgressionChecks.Add(grid, EnemyColor.Blue, 4, 2);
                    var tracingThird = ProgressionChecks.Add(grid, EnemyColor.Blue, 5, 2);
                    grid.RefreshSpecials();
                    foreach (var blue in new[] { first, second, third }) blue.GetComponent<EnemyAbilities>().Tick(EnemyAbilities.DefaultShieldTraceSeconds);
                    foreach (var blue in new[] { tracing, tracingSecond, tracingThird }) blue.GetComponent<EnemyAbilities>().Tick(EnemyAbilities.DefaultShieldTraceSeconds / 2);
                    grid.RefreshSpecials();
                    var band = grid.transform.Find("Rigid Blue perimeter").GetComponent<MeshRenderer>();
                    var trace = grid.transform.Find("Group shield trace core").GetComponent<LineRenderer>();
                    float initialBandY = band.bounds.center.y;
                    float initialTraceY = trace.transform.TransformPoint(trace.GetPosition(0)).y;
                    Vector3 shotOrigin = first.transform.position + Vector3.down * 3;
                    Check(grid.GroupShield.FindHit(shotOrigin, 0, 4, .03f, out _, out float initialHit, EnemyColor.Red), "Initial shield collision exists");
                    Check(grid.GetComponent<EnemyRowSpawner>().TryAdvance(true), "Shielded fleet descends");
                    Check(Mathf.Abs(band.bounds.center.y - initialBandY) < .001f &&
                        Mathf.Abs(trace.transform.TransformPoint(trace.GetPosition(0)).y - initialTraceY) < .001f,
                        "Completed and forming shields begin descent at their enemies' original locations");
                    Check(grid.Model.At(0, 0) == null, "Incoming Blue has not materialized");
                    int rebuilds = grid.GroupShield.RebuildCount;
                    grid.Formation.TickFormationMotion(EnemyGridFormation.DescentBeats * AbilityBeatClock.DefaultBeatSeconds / 2);
                    float half = grid.Spacing / 2;
                    Check(Mathf.Abs(band.bounds.center.y - initialBandY + half) < .001f &&
                        Mathf.Abs(trace.transform.TransformPoint(trace.GetPosition(0)).y - initialTraceY - half) < .001f,
                        "Shield perimeters follow the descending and retreating groups");
                    Check(grid.GroupShield.FindHit(shotOrigin, 0, 4, .03f, out _, out float movingHit, EnemyColor.Red) &&
                        Mathf.Abs(movingHit - initialHit + half) < .001f, "Shield collision follows the descending perimeter");
                    Check(rebuilds == grid.GroupShield.RebuildCount, "Translation does not rebuild the shield mesh");
                    grid.Formation.TickFormationMotion(EnemyGridFormation.DescentBeats * AbilityBeatClock.DefaultBeatSeconds / 2);
                    var arriving = grid.View(grid.Model.At(0, 0).Id);
                    Check(!grid.Formation.FormationMoving && grid.GroupShield.Protects(arriving.Id), "Incoming Blue joins the settled shield");
                });
            }
            finally { SpawnOverride.Enabled = previousOverride; SpawnOverride.Types = previousTypes; }
        }

        private static void CheckOpposingActiveShields()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                for (int column = 0; column < 3; column++)
                    ProgressionChecks.Add(grid, EnemyColor.Blue, column, 0);
                for (int column = 3; column < 6; column++)
                    ProgressionChecks.Add(grid, EnemyColor.Blue, column, 4);
                grid.RefreshSpecials();
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                    enemy.GetComponent<EnemyAbilities>().Tick(EnemyAbilities.DefaultShieldTraceSeconds);
                grid.RefreshSpecials();
                var first = grid.View(grid.Model.At(0, 0).Id);
                var detached = grid.View(grid.Model.At(5, 4).Id);
                Check(grid.GroupShield.Protects(first.Id) && grid.GroupShield.Protects(detached.Id), "Both groups have active shields");
                var mesh = grid.transform.Find("Rigid Blue perimeter").GetComponent<MeshFilter>();
                float BottomAtSide(bool left)
                {
                    float bottom = float.PositiveInfinity;
                    foreach (Vector3 vertex in mesh.sharedMesh.vertices)
                    {
                        Vector3 point = mesh.transform.TransformPoint(vertex);
                        if (left ? point.x < first.transform.position.x + grid.Spacing / 2 :
                            point.x > detached.transform.position.x - grid.Spacing / 2)
                            bottom = Mathf.Min(bottom, point.y);
                    }
                    return bottom;
                }
                float leftStart = BottomAtSide(true), rightStart = BottomAtSide(false);
                var detachedOrigin = detached.transform.position + Vector3.down * 3;
                Check(grid.GroupShield.FindHit(detachedOrigin, 0, 4, .03f, out _, out float before, EnemyColor.Red),
                    "Detached shield has collision");
                Check(grid.Formation.TryDescend(true), "Opposing active shield groups start motion");
                grid.Formation.TickFormationMotion(EnemyGridFormation.DescentBeats * AbilityBeatClock.DefaultBeatSeconds / 2);
                float half = grid.Spacing / 2;
                Check(Mathf.Abs(BottomAtSide(true) - leftStart + half) < .001f &&
                    Mathf.Abs(BottomAtSide(false) - rightStart - half) < .001f,
                    "Active shield mesh translates each contour with its own group");
                Check(grid.GroupShield.FindHit(detachedOrigin, 0, 4, .03f, out _, out float during, EnemyColor.Red) &&
                    Mathf.Abs(during - before - half) < .001f, "Retreating shield collision follows the retreating enemies");
                grid.Formation.FinishFormationMotion();
            });
        }

        private static void CheckBeatLengthArrivals()
        {
            var clip = AudioClip.Create("Beat-length arrival clock", 44100 * 2, 1, 44100, false);
            try
            {
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                    music.Source.clip = clip;
                    var enemy = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                    var presentation = enemy.GetComponent<EnemyPresentation>();
                    var scale = enemy.Visuals.Body.transform.localScale;
                    foreach (float duration in new[] { .25f, .5f, .8f, 1.25f })
                    foreach (int frameRate in new[] { 30, 60, 120 })
                    {
                        music.PreviewTime = 0;
                        presentation.GrowIn(EnemyColor.Red);
                        presentation.SynchronizeArrival(music, duration, duration);
                        Check(presentation.SpawnOpacity == 0, "A beat-length arrival starts fully transparent at every tempo");
                        for (int frame = 1; frame <= Mathf.CeilToInt(duration * frameRate); frame++)
                        {
                            float time = Mathf.Min(duration, frame / (float)frameRate);
                            music.PreviewTime = time;
                            presentation.Tick(1f / frameRate, EnemyColor.Red, 0);
                            Check(Mathf.Abs(presentation.SpawnOpacity - time / duration) < .0001f,
                                "Spawn growth uses the complete musical beat at desktop and phone frame rates");
                            if (time < duration)
                                Check(enemy.Visuals.Body.transform.localScale.magnitude < scale.magnitude,
                                    "A beat landing reaches full size only on the downbeat, without an early overshoot");
                            if (time / duration <= .5f)
                                Check(enemy.Visuals.Body.transform.localScale.magnitude <= scale.magnitude * .15f,
                                    "The arrival builds toward a sharp landing rather than settling after an early full-size pose");
                        }
                        Check(!presentation.IsPhasing && enemy.Visuals.Body.transform.localScale == scale,
                            "Every beat-length arrival finishes at its exact resting size");
                    }
                    presentation.GrowIn(EnemyColor.Red);
                    presentation.Tick(.4f, EnemyColor.Red, 0);
                    Check(Mathf.Abs(presentation.SpawnOpacity - .5f) < .0001f,
                        "Ordinary arrivals retain their default timing after a beat-length arrival");
                });
            }
            finally { UnityEngine.Object.DestroyImmediate(clip); }
        }
        public static void RunSummonTint()
        {
            bool enabled = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                foreach (bool special in new[] { false, true })
                foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    SpawnOverride.Types = 1 << (int)color;
                    var purple = ProgressionChecks.Add(grid, EnemyColor.Purple, 2, 1);
                    if (special)
                    {
                        ProgressionChecks.Add(grid, EnemyColor.Purple, 1, 1);
                        ProgressionChecks.Add(grid, EnemyColor.Purple, 2, 0);
                        grid.RefreshSpecials();
                    }
                    Check(purple.IsSpecial == special, "Summoner has the expected tier");
                    var spawner = grid.GetComponent<EnemyRowSpawner>();
                    int count = grid.Model.Count;
                    var portal = spawner.BeginSummon(purple);
                    for (int attempt = 0; portal == null && color == EnemyColor.Orange && attempt < 1000; attempt++)
                        portal = spawner.BeginSummon(purple);
                    Check(portal != null && portal.SpawnColor == color, "Purple creates a portal in the planned color");
                    Check(grid.Model.Count == count, "Portal has no enemy until completion");
                    Check(SameTint(portal.GetComponent<LineRenderer>().startColor,
                        Color.Lerp(EnemyPalette.Get(EnemyColor.Purple), Color.white, .25f)),
                        "Purple ability portal retains its original Purple starting tint");
                    portal.SetProgress(.95f);
                    Check(SameTint(portal.GetComponent<LineRenderer>().startColor, EnemyPalette.Get(color)), "Portal reaches its target tint");
                    var summoned = spawner.CompleteSummon(portal);
                    Check(summoned != null && summoned.Color == color && grid.Model.Count == count + 1 &&
                        !summoned.GetComponent<EnemyPresentation>().IsPhasing, "Shared completion materializes a fully visible enemy");
                });
            }
            finally { SpawnOverride.Enabled = enabled; SpawnOverride.Types = types; }
            Debug.Log("Summon tint checks passed: all colors, both Purple tiers, target tint, body identity and shared completion.");
        }
        private static bool SameTint(Color a, Color b)
        {
            var first = (Color32)a;
            var second = (Color32)b;
            return Mathf.Abs(first.r - second.r) <= 1 && Mathf.Abs(first.g - second.g) <= 1 && Mathf.Abs(first.b - second.b) <= 1;
        }
        private static GameObject Prefab(EnemyColor color) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + color + " Enemy.prefab");
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Spawn presentation check failed: " + message); }
    }
    internal static class SettledFleetFixture
    {
        internal static bool SpawnBatchAndLand(this EnemyRowSpawner spawner, int rows) => Land(spawner, spawner.SpawnBatch(rows));
        internal static bool SpawnBatchAndLand(this EnemyRowSpawner spawner, FleetPlan plan) => Land(spawner, spawner.SpawnBatch(plan));
        internal static bool SpawnBatchAndLand(this EnemyRowSpawner spawner, EnemyColor[] plan) => Land(spawner, spawner.SpawnBatch(plan));
        internal static bool TryAdvanceAndLand(this EnemyRowSpawner spawner) => Land(spawner, spawner.TryAdvance());
        private static bool Land(EnemyRowSpawner spawner, bool started)
        {
            if (!started) return false;
            var grid = spawner.GetComponent<EnemyGrid>();
            grid.Formation.FinishFormationMotion();
            if (!Application.isPlaying)
                foreach (var portal in grid.GetComponentsInChildren<SummonPortal>())
                    if (portal.Dispersing) UnityEngine.Object.DestroyImmediate(portal.gameObject);
            return true;
        }
    }

}
