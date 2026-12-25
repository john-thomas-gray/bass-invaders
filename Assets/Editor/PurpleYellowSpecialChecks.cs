using System;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PurpleYellowSpecialChecks
    {
        public static void CapturePreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var grid = GameObject.Find("Enemy Grid").GetComponent<EnemyGrid>();
            var yellow = Add(grid, EnemyColor.Yellow, 0, 0);
            Add(grid, EnemyColor.Yellow, 0, 1);
            Add(grid, EnemyColor.Yellow, 1, 1);
            var red = Add(grid, EnemyColor.Red, 1, 0);
            Add(grid, EnemyColor.Red, 2, 0);
            var purple = Add(grid, EnemyColor.Purple, 3, 2);
            Add(grid, EnemyColor.Purple, 4, 2);
            Add(grid, EnemyColor.Purple, 4, 3);
            grid.RefreshSpecials();
            var ability = yellow.GetComponent<EnemyAbilities>();
            ability.BeginImitation(red);
            ability.Tick(2);
            for (int attempt = 0; attempt < 128; attempt++)
            {
                var summoned = grid.GetComponent<EnemyRowSpawner>().TrySummon(purple);
                if (summoned == null) continue;
                if (summoned.Row == 4) { summoned.GetComponent<EnemyAbilities>().Tick(.25f); break; }
                Remove(grid, summoned);
            }
            GameObject.Find("Player").GetComponent<PlayerMovement>().Combat.RefreshColor();
            GameplayChecks.Capture(540, 960, "special-disguise-portrait");
            GameplayChecks.Capture(960, 540, "special-disguise-landscape");
            ability.RevealDisguise(EnemyColor.Red);
            ability.Tick(.12f);
            GameplayChecks.Capture(540, 960, "special-reveal-portrait");
            GameplayChecks.Capture(390, 844, "special-reveal-phone");
            Debug.Log("Purple/Yellow special previews rendered: independent disguise, forward summon and reveal.");
        }

        public static void Run()
        {
            bool previous = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                CheckWaveWidth();
                foreach (bool special in new[] { false, true })
                    SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                    {
                        var purple = Add(grid, EnemyColor.Purple, 2, 1);
                        if (special)
                        {
                            Add(grid, EnemyColor.Purple, 1, 1);
                            Add(grid, EnemyColor.Purple, 1, 0);
                            grid.RefreshSpecials();
                        }
                        var presentation = purple.GetComponent<EnemyPresentation>();
                        var scale = purple.Visuals.Body.transform.localScale;
                        var summoned = grid.GetComponent<EnemyRowSpawner>().TrySummon(purple);
                        Check(summoned != null && purple.Visuals.Body.color == Color.white,
                            "Successful ordinary and special summons flash the source Purple white");
                        var halo = purple.GetComponentsInChildren<LineRenderer>()
                            .Where(line => line.name.StartsWith("Purple summon flash")).ToArray();
                        Check(halo.Length == 2 && halo.All(line => line.enabled && !line.useWorldSpace),
                            "Summoning Purple has a bright local electric halo");
                        presentation.Tick(.06f, EnemyColor.Purple, 0);
                        Check(purple.Visuals.Body.color == Color.white, "Summon flash holds white long enough to read");
                        presentation.Tick(EnemyPresentation.SummonFlashSeconds, EnemyColor.Purple, 0);
                        Check(purple.Visuals.Body.color == GamePalette.Get(EnemyColor.Purple) &&
                            halo.All(line => !line.enabled) && purple.Visuals.Body.transform.localScale == scale,
                            "Summon flash fades to Purple without changing geometry");
                        var ability = purple.GetComponent<EnemyAbilities>();
                        ability.Tick(ability.CooldownRemaining + .01f);
                        Check(ability.IsCasting && ability.Warning, "Purple warns while materializing its portal");
                        ability.Tick(AbilityBeatClock.DefaultBeatSeconds * 3);
                        Check(!ability.IsCasting && halo.All(line => !line.enabled),
                            "The caster stops flashing when the enemy appears on beat four");
                        grid.SetColor(purple.Id, EnemyColor.Blue);
                        presentation.Tick(0, EnemyColor.Blue, 0);
                        Check(halo.All(line => !line.enabled), "Recoloring cancels the summon halo");
                        presentation.Clear();
                    });
                foreach (int rows in new[] { 3, GridModel.Rows - 2, GridModel.Rows - 1, GridModel.Rows })
                    SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                    {
                        // Capacity fixtures explicitly exercise a six-column wave.
                        var capacitySpawner = grid.GetComponent<EnemyRowSpawner>();
                        var capacityPlan = new FleetPlan(Enumerable.Repeat<EnemyColor?>(EnemyColor.Red, GridModel.Columns).ToArray(),
                            GridModel.Columns, lineSpawns: Array.Empty<string>());
                        Check(capacitySpawner.SpawnBatchAndLand(capacityPlan), "Configure the full-width capacity fixture");
                        foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) Remove(grid, enemy);
                        for (int y = 0; y < rows; y++)
                        for (int x = 0; x < GridModel.Columns; x++) Add(grid, EnemyColor.Purple, x, y);
                        var source = grid.View(grid.Model.At(0, 0).Id);
                        var spawner = grid.GetComponent<EnemyRowSpawner>();
                        Check(spawner.TrySummon(source) == null, "Ordinary Purple cannot extend full existing rows");
                        grid.RefreshSpecials();
                        var candidates = spawner.SummonCandidates(grid.Model, true).Values.SelectMany(cells => cells).ToArray();
                        Check(candidates.All(cell => cell.y == rows && cell.y < GridModel.Rows),
                            "Special candidates are one row ahead, including the bottom row, within grid bounds");
                        var summoned = spawner.TrySummon(source);
                        if (rows < GridModel.Rows)
                            Check(summoned != null && summoned.Row == rows && summoned.Color == EnemyColor.Red,
                                "Special Purple spawns an eligible color into the next row, including the bottom row");
                        else Check(summoned == null && candidates.Length == 0, "Special Purple cannot spawn beyond the grid");
                    });

                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var source = Add(grid, EnemyColor.Purple, 0, 0);
                    Add(grid, EnemyColor.Purple, 1, 0);
                    Add(grid, EnemyColor.Purple, 2, 0);
                    var red = Add(grid, EnemyColor.Red, 4, 2);
                    grid.RefreshSpecials();
                    grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                    Check(grid.GetComponent<EnemyRowSpawner>().TrySummon(source) == null,
                        "Special forward-row summons still respect color-clear locks and override restrictions");
                });

                CheckPortalChannel();
                CheckPortalDestinations();
                CheckSummonColorTiming();
                CheckPortalColorFade();
                YellowTransformationChecks.RunHostRules();
            }
            finally { SpawnOverride.Enabled = previous; SpawnOverride.Types = types; }
            Debug.Log("Purple/Yellow special checks passed: safe forward rows, spawn locks, persistent host attachments and reversion.");
        }
        private static void CheckWaveWidth()
        {
            foreach (int width in new[] { 5, 6 })
            foreach (bool special in new[] { false, true })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var spawner = grid.GetComponent<EnemyRowSpawner>();
                    // Explicit map dimensions override the usual five-column opening.
                    var plan = new FleetPlan(Enumerable.Repeat<EnemyColor?>(EnemyColor.Red, width).ToArray(),
                        width, lineSpawns: Array.Empty<string>());
                    Check(spawner.SpawnBatchAndLand(plan), "Capture the original scripted wave width");
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) Remove(grid, enemy);
                    Add(grid, EnemyColor.Purple, 1, 1);
                    Add(grid, EnemyColor.Purple, 2, 1);
                    Add(grid, EnemyColor.Purple, 3, 1);
                    Add(grid, EnemyColor.Purple, 2, 2);
                    var gaps = spawner.SummonCandidates(grid.Model, special).Values.SelectMany(cells => cells).ToArray();
                    Check(gaps.Contains(new Vector2Int(0, 1)) && gaps.Contains(new Vector2Int(4, 1)),
                        "A narrowed wave can expand on either side of its surviving columns");
                    Add(grid, EnemyColor.Purple, 4, 0);
                    gaps = spawner.SummonCandidates(grid.Model, special).Values.SelectMany(cells => cells).ToArray();
                    Check(gaps.Contains(new Vector2Int(5, 0)),
                        "Three surviving columns can regain two columns on the right");
                    Add(grid, EnemyColor.Purple, 0, 2);
                    gaps = spawner.SummonCandidates(grid.Model, special).Values.SelectMany(cells => cells).ToArray();
                    Check(gaps.Any(cell => cell.x == 5) == (width == 6),
                        "Only an explicitly six-wide wave can add a sixth column, even across different rows");
                    foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>()) Remove(grid, enemy);
                    Add(grid, EnemyColor.Purple, 3, 1);
                    Add(grid, EnemyColor.Purple, 4, 1);
                    Add(grid, EnemyColor.Purple, 5, 1);
                    Add(grid, EnemyColor.Purple, 2, 0);
                    Add(grid, EnemyColor.Purple, 3, 2);
                    gaps = spawner.SummonCandidates(grid.Model, special).Values.SelectMany(cells => cells).ToArray();
                    Check(gaps.Contains(new Vector2Int(1, 0)),
                        "A shifted wave can regain two columns on the left without using fixed original coordinates");
                });
        }

        public static void RunWithPortalPreview()
        {
            GameplayChecks.Run();
            CapturePortalPreview();
        }

        public static void CapturePortalPreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene);
            bool previous = SpawnOverride.Enabled;
            int types = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    var cameraObject = new GameObject("Portal preview camera", typeof(Camera));
                    var camera = cameraObject.GetComponent<Camera>();
                    camera.orthographic = true;
                    camera.orthographicSize = 2.8f;
                    camera.transform.position = new Vector3(0, -1, -10);
                    camera.clearFlags = CameraClearFlags.SolidColor;
                    camera.backgroundColor = new Color(.025f, .018f, .06f);
                    try
                    {
                        var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                        music.PreviewTime = 0;
                        music.PreviewTempo = 120;
                        var source = Add(grid, EnemyColor.Purple, 2, 1);
                        Add(grid, EnemyColor.Red, 3, 1);
                        var ability = source.GetComponent<EnemyAbilities>();
                        Check(ability.BeginSummoning(), "Preview starts the real summon channel");
                        for (int beat = 0; beat <= 3; beat++)
                        {
                            music.PreviewTime = beat * .5f;
                            ability.Tick(0);
                            RenderPortal(camera, 960, 540, "purple-portal-desktop-beat-" + (beat + 1));
                            RenderPortal(camera, 390, 844, "purple-portal-phone-beat-" + (beat + 1));
                        }
                        var portal = grid.GetComponentInChildren<SummonPortal>();
                        portal.Tick(.4f);
                        Check(ability.BeginSummoning(), "Preview can start another portal");
                        music.PreviewTime = 2.5f;
                        ability.Tick(0);
                        portal = grid.GetComponentInChildren<SummonPortal>();
                        var blocker = Add(grid, EnemyColor.Blue, 0, 0);
                        grid.TryMove(blocker.Id, portal.Cell.x, portal.Cell.y);
                        portal.Tick(.15f);
                        ability.Tick(0);
                        RenderPortal(camera, 960, 540, "purple-portal-cancelled");
                    }
                    finally { UnityEngine.Object.DestroyImmediate(cameraObject); }
                });
            }
            finally { SpawnOverride.Enabled = previous; SpawnOverride.Types = types; }
            Debug.Log("Purple portal previews captured: beats one through four in desktop and phone layouts, plus cancellation.");
        }

        private static void RenderPortal(Camera camera, int width, int height, string name)
        {
            var target = new RenderTexture(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                pixels.Apply();
                System.IO.Directory.CreateDirectory("TestResults");
                System.IO.File.WriteAllBytes("TestResults/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static void CheckPortalChannel()
        {
            foreach (float tempo in new[] { 60f, 180f })
            foreach (string outcome in new[] { "spawn", "rebase", "occupied", "killed", "recolored" })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                music.PreviewTempo = tempo;
                music.PreviewTime = 0;
                var source = Add(grid, EnemyColor.Purple, 2, 1);
                Add(grid, EnemyColor.Red, 3, 1);
                var ability = source.GetComponent<EnemyAbilities>();
                ability.Tick(0);
                float beatSeconds = 60 / tempo;
                float start = ability.CooldownRemaining;
                music.PreviewTime = start;
                ability.Tick(0);
                var portal = grid.GetComponentInChildren<SummonPortal>();
                Check(portal != null && portal.IsValid && ability.IsCasting && grid.Model.Count == 2,
                    "First beat creates only a portal at an empty destination");
                var line = portal.GetComponent<LineRenderer>();
                Check(line.enabled && line.startColor.a > 0 &&
                    portal.transform.localPosition == grid.CellPosition(portal.Cell.x, portal.Cell.y),
                    "Portal is visible at the selected grid cell");
                float initialWidth = line.startWidth;
                ability.Tick(100);
                Check(grid.Model.Count == 2 && ability.IsCasting, "Paused soundtrack cannot complete a summon");
                for (int beat = 1; beat <= 2; beat++)
                {
                    music.PreviewTime = start + beat * beatSeconds;
                    ability.Tick(0);
                    Check(grid.Model.Count == 2 && ability.IsCasting &&
                        source.GetComponentsInChildren<LineRenderer>().Any(l => l.name == "Purple summon flash glow" && l.enabled),
                        "Second and third beats keep the caster flashing without spawning");
                }
                Check(line.startWidth > initialWidth, "Portal materializes progressively over the buildup");
                if (outcome == "rebase")
                {
                    var position = portal.transform.position;
                    Check(grid.Model.TryShiftColumns(1), "Grid can rebase its column origin");
                    grid.transform.position -= grid.CellPosition(1, 0) - grid.CellPosition(0, 0);
                    Check(portal.IsValid && Vector3.Distance(position, portal.transform.position) < .0001f,
                        "Column rebasing preserves the portal's world destination without cancelling");
                }
                if (outcome == "occupied")
                {
                    var falling = Add(grid, EnemyColor.Blue, 0, 0);
                    Check(grid.TryMove(falling.Id, portal.Cell.x, portal.Cell.y), "An enemy can fall into the portal cell");
                    Check(portal.Dispersing, "Occupation immediately disperses the portal");
                    Remove(grid, falling);
                }
                else if (outcome == "killed")
                {
                    Remove(grid, source);
                    Check(portal.Dispersing, "Caster death immediately disperses its independent portal");
                }
                else if (outcome == "recolored") grid.SetColor(source.Id, EnemyColor.Blue);
                music.PreviewTime = start + 3 * beatSeconds;
                if (source != null) ability.Tick(0);
                if (outcome == "spawn" || outcome == "rebase")
                {
                    var spawned = grid.Model.At(portal.Cell.x, portal.Cell.y);
                    Check(spawned != null && grid.Model.Count == 3 && !ability.IsCasting &&
                        !grid.View(spawned.Id).GetComponent<EnemyPresentation>().IsPhasing,
                        "Enemy appears fully on the fourth beat at the telegraphed destination");
                    ability.Tick(100);
                    Check(grid.Model.Count == 3, "Fourth beat spawns only once");
                }
                else Check(grid.Model.At(portal.Cell.x, portal.Cell.y) == null,
                    "Interrupted portal never spawns, even after its destination becomes empty again");
                portal.Tick(.18f);
                Check(portal.Dispersing && line.startColor.a < 1, "Interrupted or completed portal disperses outward");
                portal.Tick(.2f);
                Check(!portal.gameObject.activeSelf, "Dispersed portal cleans up");
            });
        }

        public static void CheckPortalDestinations()
        {
            bool previousOverride = SpawnOverride.Enabled;
            int previousTypes = SpawnOverride.Types;
            try
            {
                SpawnOverride.Enabled = true;
                SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                foreach (bool special in new[] { false, true })
                foreach (int seed in new[] { 0, 27, 83 })
                    SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                    {
                        UnityEngine.Random.InitState(seed);
                        var sources = new[] { Add(grid, EnemyColor.Purple, 2, 1), Add(grid, EnemyColor.Purple, 3, 1) };
                        if (special)
                        {
                            Add(grid, EnemyColor.Purple, 2, 2);
                            grid.RefreshSpecials();
                        }
                        var spawner = grid.GetComponent<EnemyRowSpawner>();
                        var cells = spawner.SummonCandidates(grid.Model, special).Values.SelectMany(gaps => gaps).Distinct().ToArray();
                        Check(cells.Length > 1 && sources.All(source => source.IsSpecial == special),
                            "Portal overlap fixture has multiple gaps and the requested caster tier");
                        var portals = new System.Collections.Generic.List<SummonPortal>();
                        for (int i = 0; i < cells.Length; i++)
                        {
                            var portal = spawner.BeginSummon(sources[i % sources.Length]);
                            Check(portal != null && portal.IsValid && portals.All(existing => existing.Cell != portal.Cell),
                                "Concurrent casters always choose distinct empty portal destinations");
                            portals.Add(portal);
                        }
                        Check(spawner.BeginSummon(sources[0]) == null && spawner.TrySummon(sources[1]) == null,
                            "Summoning stops when every eligible gap already contains a portal");
                        Check(grid.Fleet.PendingSpawnCount == 0 && grid.Model.TryShiftColumns(1),
                            "Purple portal placement leaves fleet reservations and column rebasing unchanged");
                        Check(portals.Select(portal => portal.Cell).Distinct().Count() == cells.Length && portals.All(portal => portal.IsValid) &&
                            spawner.BeginSummon(sources[0]) == null,
                            "Rebased portals continue to exclude their shifted destinations");

                        var first = portals[0];
                        var summoned = spawner.CompleteSummon(first);
                        Check(summoned != null && first.Dispersing && portals.Skip(1).All(portal => portal.IsValid),
                            "A portal can materialize its own enemy without cancelling other casters");
                        Remove(grid, summoned);
                        Check(spawner.BeginSummon(sources[0]) == null,
                            "A completed portal still excludes its destination while visibly dispersing");
                        first.Tick(.36f);
                        var replacement = spawner.BeginSummon(sources[0]);
                        Check(replacement != null && replacement.Cell == first.Cell,
                            "A destination becomes available after its previous portal disappears");
                        replacement.Disperse();
                        Check(spawner.BeginSummon(sources[1]) == null,
                            "A cancelled portal also excludes its destination throughout dispersal");
                        replacement.Tick(.36f);
                        replacement = spawner.BeginSummon(sources[1]);
                        Check(replacement != null && replacement.IsValid && replacement.Cell == first.Cell,
                            "A cancelled portal releases its destination after dispersal");
                        UnityEngine.Object.DestroyImmediate(replacement.gameObject);
                        Check(spawner.BeginSummon(sources[0]) != null,
                            "Destroying a portal leaves no stale destination exclusion");
                    });
                foreach (bool dispersing in new[] { false, true })
                    SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                    {
                        var source = Add(grid, EnemyColor.Purple, 2, 1);
                        var spawner = grid.GetComponent<EnemyRowSpawner>();
                        var portal = spawner.BeginSummon(source);
                        if (portal.Cell.y != 0) portal = spawner.BeginSummon(source);
                        Check(portal != null && portal.Cell == new Vector2Int(2, 0), "A Purple portal occupies the incoming row");
                        if (dispersing) portal.Disperse();
                        Check(spawner.TryAdvance(), "An incoming row can start while a Purple portal occupies its destination");
                        var visible = grid.GetComponentsInChildren<SummonPortal>();
                        Check(visible.Select(item => item.Cell).Distinct().Count() == visible.Length,
                            "Incoming row portals never overlap active or dispersing Purple portals");
                        Check(grid.Fleet.PendingSpawnCount == spawner.CurrentRowWidth,
                            "Replacing an old portal preserves every incoming row reservation");
                        grid.Formation.FinishFormationMotion();
                        Check(grid.Model.Count == spawner.CurrentRowWidth + 1,
                            "Replacing an old portal preserves every incoming enemy");
                    });
            }
            finally { SpawnOverride.Enabled = previousOverride; SpawnOverride.Types = previousTypes; }
            Debug.Log("Portal destination checks passed: concurrent regular and special casters, exhausted gaps, rebasing, completion, cancellation and cleanup.");
        }

        private static bool PortalTintMatches(Color a, Color b) =>
            Mathf.Max(Mathf.Abs(a.r - b.r), Mathf.Abs(a.g - b.g), Mathf.Abs(a.b - b.b)) < .0041f;

        private static void CheckPortalColorFade()
        {
            int previousTypes = SpawnOverride.Types;
            try
            {
                foreach (var color in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green, EnemyColor.Yellow })
                foreach (int frameRate in new[] { 30, 60, 120 })
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    SpawnOverride.Types = 1 << (int)color;
                    var source = Add(grid, EnemyColor.Purple, 2, 1);
                    Add(grid, EnemyColor.Red, 3, 1);
                    var spawner = grid.GetComponent<EnemyRowSpawner>();
                    var portal = spawner.BeginSummon(source);
                    Check(portal != null && portal.SpawnColor == color, "A portal advertises a reserved spawn color from its first frame");
                    var line = portal.GetComponent<LineRenderer>();
                    var initial = line.startColor;
                    Check(PortalTintMatches(initial, Color.Lerp(GamePalette.Get(EnemyColor.Purple), Color.white, .25f)),
                        "The portal starts Purple before fading toward its reserved spawn color");
                    portal.SetProgress(.5f);
                    Check(PortalTintMatches(line.startColor, initial), "The portal remains Purple through the first half of its animation");
                    float progress = .5f;
                    while (progress < .725f - .000001f)
                    {
                        progress = Mathf.Min(.725f, progress + 1f / frameRate);
                        portal.SetProgress(progress);
                    }
                    Check(PortalTintMatches(line.startColor, Color.Lerp(initial, GamePalette.Get(color), .5f)),
                        "Portal color reaches the smooth halfway blend halfway through the delayed fade to the 95% deadline at every frame rate");
                    portal.SetProgress(.95f);
                    Check(PortalTintMatches(line.startColor, GamePalette.Get(color)), "The portal fully matches its spawn color at 95%");
                    portal.SetProgress(.98f);
                    Check(PortalTintMatches(line.startColor, GamePalette.Get(color)), "The committed spawn tint holds until materialization");
                    var summoned = spawner.CompleteSummon(portal);
                    Check(summoned != null && summoned.Color == color && portal.Dispersing,
                        "The materialized enemy always matches the advertised portal color");
                });
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                    var source = Add(grid, EnemyColor.Purple, 2, 1);
                    var red = Add(grid, EnemyColor.Red, 3, 1);
                    var spawner = grid.GetComponent<EnemyRowSpawner>();
                    var portal = spawner.BeginSummon(source); portal.SetProgress(.98f);
                    grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                    SpawnOverride.Types = 1 << (int)EnemyColor.Purple;
                    portal.Tick(0);
                    Check(portal.Dispersing && spawner.CompleteSummon(portal) == null,
                        "A color locked after the portal commits cancels rather than spawning a different unadvertised enemy");
                });
            }
            finally { SpawnOverride.Types = previousTypes; }
        }

        private static void CheckSummonColorTiming()
        {
            int previousTypes = SpawnOverride.Types;
            try
            {
                foreach (float tempo in new[] { 60f, 180f })
                {
                    SpawnOverride.Types = 1 << (int)EnemyColor.Red;
                    SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                    {
                        var music = grid.gameObject.AddComponent<GameplayMusicPlayer>();
                        music.PreviewTempo = tempo;
                        music.PreviewTime = 0;
                        var source = Add(grid, EnemyColor.Purple, 2, 1);
                        var red = Add(grid, EnemyColor.Red, 3, 1);
                        var ability = source.GetComponent<EnemyAbilities>();
                        Check(ability.BeginSummoning(), "A portal starts while Red is the only spawnable color");
                        var portal = grid.GetComponentInChildren<SummonPortal>();
                        music.PreviewTime = 60 / tempo;
                        ability.Tick(0);
                        grid.Combat.ClearMatchingChain(red.Id, EnemyColor.Red);
                        SpawnOverride.Types = 1 << (int)EnemyColor.Purple;
                        Check(grid.IsColorCleared(EnemyColor.Red) && grid.View(source.Id) == source && portal.IsValid,
                            "Clearing the originally available color leaves the living caster's portal intact");
                        music.PreviewTime = 120 / tempo;
                        ability.Tick(0);
                        Check(ability.IsCasting && grid.Model.Count == 1 && portal.IsValid,
                            "The portal continues through beat three with an updated target color");
                        portal.SetProgress(.95f);
                        Check(portal.SpawnColor == EnemyColor.Purple &&
                            PortalTintMatches(portal.GetComponent<LineRenderer>().startColor, GamePalette.Get(EnemyColor.Purple)),
                            "An early palette change finishes retargeting the portal by the original 95% deadline");
                        music.PreviewTime = 180 / tempo;
                        ability.Tick(0);
                        var spawned = grid.Model.At(portal.Cell.x, portal.Cell.y);
                        Check(spawned != null && spawned.Color == EnemyColor.Purple && grid.Model.Count == 2 &&
                            !ability.IsCasting && portal.Dispersing,
                            "Beat four materializes the retargeted Purple advertised by the portal");
                    });
                }
            }
            finally { SpawnOverride.Types = previousTypes; }
        }

        private static GridEnemy Add(EnemyGrid grid, EnemyColor color, int x, int y) => ProgressionChecks.Add(grid, color, x, y);
        private static void Remove(EnemyGrid grid, GridEnemy enemy)
        { grid.Unregister(enemy); UnityEngine.Object.DestroyImmediate(enemy.gameObject); }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Purple/Yellow special check failed: " + message); }
    }
}
