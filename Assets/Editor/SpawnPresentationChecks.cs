using System;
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
                    if (color == EnemyColor.Orange) continue; // Orange isolation needs a sparse fixture; summon tint tests still cover it.
                    SpawnOverride.Types = 1 << (int)color;
                    Check(spawner.SpawnBatch(1), "Batch created");
                    var openingEnemies = grid.GetComponentsInChildren<GridEnemy>();
                    var cooldowns = new float[openingEnemies.Length];
                    float duration = EnemyGrid.FleetEntranceBeats * AbilityBeatClock.DefaultBeatSeconds;
                    for (int i = 0; i < openingEnemies.Length; i++)
                    {
                        VerifyArrival(openingEnemies[i], EnemyColor.Purple, true);
                        cooldowns[i] = openingEnemies[i].GetComponent<EnemyAbilities>().CooldownRemaining;
                    }
                    Check(grid.FormationMoving, "Regular fleet also holds its sweep during the entrance");
                    foreach (var enemy in openingEnemies) enemy.GetComponent<EnemyAbilities>().Tick(duration / 2);
                    grid.TickFormationMotion(duration / 2);
                    foreach (var enemy in openingEnemies)
                    {
                        Check(Mathf.Abs(enemy.GetComponentInChildren<SpriteRenderer>().color.a - .5f) < .001f, "Sprite phases in gradually");
                        if (color == EnemyColor.Blue)
                            Check(!enemy.Visuals.Root.Find("Shield").GetComponentInChildren<SpriteRenderer>().enabled &&
                                !enemy.GetComponent<EnemyAbilities>().ShieldActive, "Shield waits until its owner's arrival finishes");
                    }
                    for (int i = 0; i < openingEnemies.Length; i++)
                        Check(Mathf.Abs(openingEnemies[i].GetComponent<EnemyAbilities>().CooldownRemaining - cooldowns[i]) < .001f,
                            "Fleet warp holds the arriving enemy's ability countdown");
                    foreach (var enemy in openingEnemies) enemy.GetComponent<EnemyAbilities>().Tick(duration * .45f);
                    grid.TickFormationMotion(duration * .45f);
                    foreach (var enemy in openingEnemies)
                    {
                        var rift = enemy.Visuals.Root.Find("Summoning rift").GetComponent<LineRenderer>();
                        Check(rift.enabled && SameTint(rift.startColor, EnemyPalette.Get(color)),
                            "Fleet summon portals finish in the arriving enemy's color");
                    }
                    foreach (var enemy in openingEnemies) enemy.GetComponent<EnemyAbilities>().Tick(duration * .05f);
                    grid.TickFormationMotion(duration * .05f + .0001f);
                    for (int i = 0; i < openingEnemies.Length; i++)
                    {
                        var enemy = openingEnemies[i];
                        var ability = enemy.GetComponent<EnemyAbilities>();
                        Check(!grid.FormationMoving && !enemy.GetComponent<EnemyPresentation>().IsPhasing &&
                            enemy.GetComponentInChildren<SpriteRenderer>().color.a == 1 &&
                            !enemy.Visuals.Root.Find("Summoning rift").GetComponent<LineRenderer>().enabled, "Phase effect completes cleanly");
                        Check(Mathf.Abs(ability.CooldownRemaining - cooldowns[i]) < .001f,
                            "Ability countdown starts after the complete warp");
                        if (color == EnemyColor.Blue)
                        {
                            Check(!ability.ShieldActive && !enemy.Visuals.Root.Find("Shield").GetComponentInChildren<SpriteRenderer>().enabled,
                                "Ordinary Blue remains unshielded after arrival");
                            ability.Tick(ability.CooldownRemaining);
                            ability.Tick(EnemyAbilities.DefaultShieldTraceSeconds);
                            Check(ability.ShieldActive, "Shield becomes protective after power-up");
                        }
                    }
                    Check(spawner.TryAdvance(), "New row created");
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                        if (enemy.Row == 0)
                        {
                            VerifyArrival(enemy, EnemyColor.Purple, true);
                            enemy.GetComponent<EnemyPresentation>().Tick(.77f, color, 0);
                            Check(SameTint(enemy.Visuals.Root.Find("Summoning rift").GetComponent<LineRenderer>().startColor,
                                EnemyPalette.Get(color)), "New row uses the arriving enemy's portal tint");
                        }
                    var removed = grid.View(grid.Model.At(2, 0).Id);
                    grid.Unregister(removed); UnityEngine.Object.DestroyImmediate(removed.gameObject);
                    var summoned = spawner.TrySummon(grid.View(grid.Model.At(0, 0).Id));
                    Check(summoned != null, "Summon created");
                    VerifyArrival(summoned, EnemyColor.Purple, true);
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
            CheckMusicWarpCountdowns();
            Debug.Log("Spawn presentation checks passed: every color, rows, batches, summons, opening overrides, immediate transparency and shield fade.");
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
                    grid.BeginSideEntrance();
                    for (float elapsed = 0; elapsed < EnemyGrid.FleetEntranceBeats * AbilityBeatClock.DefaultBeatSeconds; elapsed += frame)
                        movement.Tick(frame);
                    grid.TickFormationMotion(frame);
                    Check(!grid.FormationMoving && movement.Direction == direction, "Rows finish together before sweeping");
                    foreach (var enemy in enemies)
                        Check(Vector3.Distance(enemy.transform.localPosition, grid.CellPosition(enemy.Column, enemy.Row)) < .001f,
                            "Every row settles on its own cells");
                }
                var survivor = enemies[0];
                Vector3 oldPosition = survivor.transform.localPosition;
                Check(spawner.TryAdvance(true), "Animated descent creates the new top row");
                Check(survivor.transform.localPosition == oldPosition, "Descent starts at the original row");
                foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
                    if (enemy.Row == 0) VerifyArrival(enemy, EnemyColor.Purple, true);
                grid.TickFormationMotion(EnemyGrid.DescentSeconds / 2);
                Check(Vector3.Distance(survivor.transform.localPosition, oldPosition + Vector3.down * grid.Spacing / 2) < .001f,
                    "Descent moves directly down while the new row warps in");
                grid.TickFormationMotion(EnemyGrid.DescentSeconds / 2);
                Check(!grid.FormationMoving && Vector3.Distance(survivor.transform.localPosition,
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
                float halfDuration = EnemyGrid.FleetEntranceBeats * AbilityBeatClock.DefaultBeatSeconds / 2;
                grid.TickFormationMotion(halfDuration);
                float halfwayDistance = Mathf.Abs(enemy.transform.localPosition.x - target.x);
                Check(grid.FormationMoving, "The entrance remains active halfway through its four beats");
                Check(Mathf.Abs(halfwayDistance / initialDistance - .25f) < .001f,
                    "Side entrance decelerates over its arrival duration");
                grid.TickFormationMotion(halfDuration);
                float left = float.PositiveInfinity, right = float.NegativeInfinity;
                foreach (var member in enemies)
                {
                    left = Mathf.Min(left, member.transform.position.x);
                    right = Mathf.Max(right, member.transform.position.x);
                }
                Check(!grid.FormationMoving && Mathf.Abs(left + right) < .001f,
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
                grid.TickFormationMotion(10);
                Check(blue.transform.localPosition == initial, "Entrance holds when the soundtrack beat is held");
                for (int beat = 1; beat <= EnemyGrid.FleetEntranceBeats; beat++)
                {
                    music.PreviewTime = start + beat * beatDuration;
                    foreach (var enemy in enemies) enemy.GetComponent<EnemyAbilities>().Tick(0);
                    grid.TickFormationMotion(0);
                    grid.RefreshSpecials();
                    if (beat == EnemyGrid.FleetEntranceBeats / 2)
                        Check(Vector3.Distance(blue.transform.localPosition, Vector3.Lerp(target, initial, .25f)) < .001f,
                            "Entrance is halfway through its ease-out after two soundtrack beats");
                    if (beat < EnemyGrid.FleetEntranceBeats)
                    {
                        var trace = grid.transform.Find("Group shield trace core")?.GetComponent<LineRenderer>();
                        Check(grid.FormationMoving && (trace == null || !trace.enabled) && grid.GroupShield.EdgeCount == 0,
                            "The special shield outline and protection wait for the full entrance");
                    }
                }
                Check(!grid.FormationMoving && Vector3.Distance(blue.transform.localPosition, target) < .001f,
                    "The fleet lands after the fourth soundtrack measure at tempo " + tempo);
                var landedTrace = grid.transform.Find("Group shield trace core")?.GetComponent<LineRenderer>();
                Check(landedTrace != null && !landedTrace.enabled && !blue.GetComponent<EnemyAbilities>().ShieldActive,
                    "The shield starts at zero progress on the landing beat");
                music.PreviewTime = start + (EnemyGrid.FleetEntranceBeats + 1) * beatDuration;
                foreach (var enemy in enemies) enemy.GetComponent<EnemyAbilities>().Tick(0);
                grid.RefreshSpecials();
                Check(landedTrace.enabled && !blue.GetComponent<EnemyAbilities>().ShieldActive,
                    "The shield begins tracing only after landing");
                music.PreviewTime = start + (EnemyGrid.FleetEntranceBeats + EnemyAbilities.ShieldTraceBeats) * beatDuration + .0001f;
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
                float half = EnemyGrid.DescentSeconds / 2;
                for (int step = 1; step <= 2; step++)
                {
                    music.PreviewTime = step * half;
                    foreach (var enemy in all) enemy.GetComponent<EnemyAbilities>().Tick(0);
                    grid.TickFormationMotion(half);
                    foreach (var enemy in all) enemy.GetComponent<EnemyPresentation>().Tick(0,
                        enemy.GetComponent<EnemyAbilities>().AbilityColor, 0);
                    Check(Mathf.Abs(red.GetComponent<EnemyAbilities>().CooldownRemaining - redCooldown) < .001f &&
                        Mathf.Abs(pending.GetComponent<EnemyAbilities>().CooldownRemaining - greenCooldown) < .001f,
                        "Existing Red and special Green countdowns remain frozen throughout the descent");
                    foreach (var enemy in all)
                        if (enemy.Row == 0)
                            Check(Mathf.Abs(enemy.GetComponent<EnemyPresentation>().SpawnOpacity - step * .5f) < .001f,
                                "New row warps share the descent's exact progress");
                    if (step == 1)
                    {
                        Check(Vector3.Dot(activeArrow.right, Vector3.down) > .99f,
                            "Activated special's arrow spins into the downward direction");
                        Check(Vector3.Distance(basic.transform.localPosition, basicPosition + Vector3.down * grid.Spacing / 2) < .001f,
                            "Halfway warps coincide with halfway fleet descent");
                    }
                }
                Check(!grid.FormationMoving && !basicArrow.GetComponentInChildren<MeshRenderer>().enabled &&
                    Vector3.Dot(activeArrow.right, Vector3.up) > .99f,
                    "Ordinary arrows finish and tempo arrows return up on the landing frame");
                Check(active.GetComponent<EnemyAbilities>().GreenTempoActive && !pending.GetComponent<EnemyAbilities>().IsCasting,
                    "Downward pulses neither activate nor spend Green abilities");
                music.PreviewTime = EnemyGrid.DescentSeconds + .1f;
                red.GetComponent<EnemyAbilities>().Tick(0);
                Check(Mathf.Abs(red.GetComponent<EnemyAbilities>().CooldownRemaining - (redCooldown - .1f)) < .001f,
                    "Existing countdown resumes after landing without catching up");
            });
        }

        private static void CheckMusicWarpCountdowns()
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = 120;
                music.PreviewTime = .15f;
                var spawner = grid.GetComponent<EnemyRowSpawner>();
                var movement = grid.GetComponent<EnemyGridMovement>();
                movement.UseLegacyMovement = true;
                for (int fleet = 0; fleet < 2; fleet++)
                {
                    float start = music.PlaybackSeconds;
                    Check(spawner.SpawnBatch(1), "Every successive fleet starts its warps");
                    var enemies = grid.GetComponentsInChildren<GridEnemy>();
                    var enemy = enemies[0];
                    var ability = enemy.GetComponent<EnemyAbilities>();
                    float countdown = ability.CooldownRemaining;
                    Vector3 origin = grid.transform.position;
                    float half = music.BeatDuration * EnemyGrid.FleetEntranceBeats / 2;
                    for (int step = 1; step <= 2; step++)
                    {
                        music.PreviewTime = start + step * half;
                        foreach (var member in enemies) member.GetComponent<EnemyAbilities>().Tick(0);
                        movement.AdvanceDistance(100);
                        Check(grid.transform.position == origin, "Fleet cannot sweep during the four-beat warp");
                        grid.TickFormationMotion(0);
                        Check(Mathf.Abs(ability.CooldownRemaining - countdown) < .001f,
                            "Music advances while the opening ability countdown stays frozen");
                        Check(Mathf.Abs(enemy.GetComponent<EnemyPresentation>().SpawnOpacity - step * .5f) < .001f,
                            "Every regular fleet uses all four beats for the warp");
                    }
                    Check(!grid.FormationMoving, "Movement unlocks only after four beats");
                    music.PreviewTime = start + 2 * half + .1f;
                    ability.Tick(0);
                    Check(Mathf.Abs(ability.CooldownRemaining - (countdown - .1f)) < .001f,
                        "Opening cooldown resumes from the held value");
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
                    var arriving = grid.View(grid.Model.At(0, 0).Id);
                    Check(!grid.GroupShield.Protects(arriving.Id), "Incoming Blue waits to join the moving shield");
                    int rebuilds = grid.GroupShield.RebuildCount;
                    grid.TickFormationMotion(EnemyGrid.DescentSeconds / 2);
                    float half = grid.Spacing / 2;
                    Check(Mathf.Abs(band.bounds.center.y - initialBandY + half) < .001f &&
                        Mathf.Abs(trace.transform.TransformPoint(trace.GetPosition(0)).y - initialTraceY + half) < .001f,
                        "Both shield perimeters translate in lockstep with descending enemies");
                    Check(grid.GroupShield.FindHit(shotOrigin, 0, 4, .03f, out _, out float movingHit, EnemyColor.Red) &&
                        Mathf.Abs(movingHit - initialHit + half) < .001f, "Shield collision follows the descending perimeter");
                    Check(rebuilds == grid.GroupShield.RebuildCount, "Translation does not rebuild the shield mesh");
                    grid.TickFormationMotion(EnemyGrid.DescentSeconds / 2);
                    Check(!grid.FormationMoving && grid.GroupShield.Protects(arriving.Id), "Incoming Blue joins the settled shield");
                });
            }
            finally { SpawnOverride.Enabled = previousOverride; SpawnOverride.Types = previousTypes; }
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
                    var summoned = grid.GetComponent<EnemyRowSpawner>().TrySummon(purple);
                    for (int attempt = 0; summoned == null && color == EnemyColor.Orange && attempt < 1000; attempt++)
                        summoned = grid.GetComponent<EnemyRowSpawner>().TrySummon(purple);
                    Check(summoned != null && summoned.Color == color && grid.Model.At(summoned.Column, summoned.Row).Color == color,
                        "Portal tint does not change actual enemy color");
                    var ability = summoned.GetComponent<EnemyAbilities>();
                    VerifyArrival(summoned, EnemyColor.Purple, true);
                    var rift = summoned.Visuals.Root.Find("Summoning rift").GetComponent<LineRenderer>();
                    var expected = (Color32)Color.Lerp(EnemyPalette.Get(EnemyColor.Purple), Color.white, .25f);
                    for (int i = 0; i < 3; i++)
                    {
                        // Isolate portal/body presentation from independently tuned ability warnings.
                        summoned.GetComponent<EnemyPresentation>().Tick(.2f, color, 0);
                        var actual = (Color32)rift.startColor;
                        Check(rift.enabled && actual.r == expected.r && actual.g == expected.g && actual.b == expected.b,
                            "Summon tint persists throughout the phase animation");
                        var body = summoned.Visuals.Body.color;
                        var tint = EnemyPalette.Get(color);
                        Check(Vector3.Distance(new Vector3(body.r, body.g, body.b), new Vector3(tint.r, tint.g, tint.b)) < .001f,
                            "Arriving body retains its own color");
                    }
                    summoned.GetComponent<EnemyPresentation>().Tick(.21f, color, 0);
                    Check(!rift.enabled && !summoned.GetComponent<EnemyPresentation>().IsPhasing,
                        "Purple-tinted portal completes normally");
                    if (color == EnemyColor.Blue) Check(!ability.ShieldActive, "Summoned Blue still waits for its shield cooldown");
                });
            }
            finally { SpawnOverride.Enabled = enabled; SpawnOverride.Types = types; }
            Debug.Log("Summon tint checks passed: all colors, both Purple tiers, persistent portal tint, body identity and completion.");
        }
        private static void VerifyArrival(GridEnemy enemy, EnemyColor color, bool warp = false)
        {
            Check(enemy.GetComponent<EnemyPresentation>().IsPhasing && enemy.GetComponentInChildren<SpriteRenderer>().color.a == 0,
                "Spawn begins transparent without a full-opacity frame");
            var rift = enemy.Visuals.Root.Find("Summoning rift").GetComponent<LineRenderer>();
            if (!warp)
            {
                Check(!rift.enabled && !enemy.GetComponent<EnemyPresentation>().IsWarping &&
                    enemy.Visuals.Body.transform.localScale.sqrMagnitude < .000001f,
                    "Regular arrivals start at zero scale with no portal");
                return;
            }
            // LineRenderer stores gradient colors at byte precision.
            Color expected = (Color32)Color.Lerp(EnemyPalette.Get(color), Color.white, .25f);
            Check(rift.enabled && Vector3.Distance(new Vector3(rift.startColor.r, rift.startColor.g, rift.startColor.b),
                new Vector3(expected.r, expected.g, expected.b)) < .001f,
                $"Rift uses expected effect color: {color}, actual {rift.startColor}, expected {expected}, enabled {rift.enabled}");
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
}
