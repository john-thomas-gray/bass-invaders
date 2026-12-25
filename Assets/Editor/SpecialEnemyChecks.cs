using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class SpecialEnemyChecks
    {
        public static void CaptureShockPreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
            var art = CharacterVisuals.Ensure(player.gameObject);
            player.gameObject.AddComponent<PlayerSlimeVisual>().Configure(art);
            player.transform.position = Vector3.zero;
            player.Combat.SetCelebrationColor(GamePalette.Get(EnemyColor.Green));
            GameObject.Find("Playfield Border").GetComponent<PlayfieldFrame>().RefreshPlayerClip();
            var camera = Camera.main;
            camera.GetComponent<GameplayFraming>().enabled = false;
            camera.transform.position = new Vector3(0, .1f, -10);
            camera.orthographicSize = .8f; camera.aspect = 1;
            camera.backgroundColor = new Color(.07f, .07f, .09f);
            camera.ResetProjectionMatrix();
            var effect = player.gameObject.AddComponent<PlayerShockVisual>();
            effect.Begin(); effect.Tick(.04f); CaptureShockFrame(camera, "shock-impact");
            effect.Tick(.15f); CaptureShockFrame(camera, "shock-soot");
            effect.BeginRecovery(); effect.Tick(.07f); CaptureShockFrame(camera, "shock-blink");
            effect.Tick(.3f); CaptureShockFrame(camera, "shock-cinders");
            Debug.Log("Shock presentation previews captured.");
        }
        private static void CaptureShockFrame(Camera camera, string name)
        {
            var target = new RenderTexture(512, 512, 24);
            var pixels = new Texture2D(512, 512, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target; camera.Render(); RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 512, 512), 0, 0); pixels.Apply();
                System.IO.Directory.CreateDirectory("TestResults");
                System.IO.File.WriteAllBytes("TestResults/" + name + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null; RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }
        public static void CapturePreview()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var grid = GameObject.Find("Enemy Grid").GetComponent<EnemyGrid>();
            var effects = new System.Collections.Generic.List<EnemyDeathBurst>();
            try
            {
                Add(grid, EnemyColor.Blue, 0, 0);
                Add(grid, EnemyColor.Blue, 1, 0);
                Add(grid, EnemyColor.Blue, 1, 1);
                Add(grid, EnemyColor.Red, 3, 0);
                Add(grid, EnemyColor.Red, 4, 0);
                Add(grid, EnemyColor.Red, 4, 1);
                grid.RefreshSpecials();
                FinishSpecialShields(grid);
                for (int x = 0; x < 5; x++)
                {
                    var enemy = Add(grid, EnemyColor.Purple, x, 4);
                    var effect = EnemyDeathBurst.Create(enemy.GetComponentInChildren<SpriteRenderer>(), EnemyColor.Purple, Mathf.Abs(x - 2) + 1);
                    effect.Tick(.18f);
                    effects.Add(effect);
                    grid.Unregister(enemy);
                    UnityEngine.Object.DestroyImmediate(enemy.gameObject);
                }
                var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
                player.Combat.RefreshColor();
                GameplayChecks.Capture(540, 960, "special-enemies-portrait");
                GameplayChecks.Capture(960, 540, "special-enemies-landscape");
                GameplayChecks.Capture(390, 844, "special-enemies-phone");
                foreach (var effect in effects)
                {
                    var text = effect.GetComponentInChildren<TextMesh>();
                    Check(text.text == "" || text.GetComponent<MeshRenderer>().bounds.size.x > .05f, "Visible death digit has renderable glyph geometry");
                }
            }
            finally
            {
                foreach (var effect in effects) UnityEngine.Object.DestroyImmediate(effect.gameObject);
            }
            Debug.Log("Special enemy previews rendered in portrait, landscape and tall phone views.");
        }

        internal static void FinishSpecialShields(EnemyGrid grid, float seconds = EnemyAbilities.DefaultShieldTraceSeconds)
        {
            foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
            {
                var ability = enemy.GetComponent<EnemyAbilities>();
                if (enemy.IsSpecial && ability.AbilityColor == EnemyColor.Blue) ability.Tick(seconds);
            }
            grid.GroupShield.Refresh(grid);
        }

        public static void Run()
        {
            CheckShieldPalettes();
            CheckFeedingTendrils();
            CheckShockVisual();
            var model = new GridModel();
            model.TryAdd(1, EnemyColor.Red, 2, 2);
            model.TryAdd(2, EnemyColor.Red, 1, 2);
            model.TryAdd(3, EnemyColor.Red, 3, 2);
            model.TryAdd(4, EnemyColor.Red, 2, 1);
            model.TryAdd(5, EnemyColor.Red, 1, 1);
            model.TryAdd(6, EnemyColor.Yellow, 3, 1);
            model.TryAdd(7, EnemyColor.Yellow, 4, 1);
            model.BeginImitation(6, 3);
            Check(!model.MatchingDepths(1, EnemyColor.Red).ContainsKey(6),
                "Death digits exclude Yellows still in the copying windup");
            model.CompleteImitation(6);
            var depths = model.MatchingDepths(1, EnemyColor.Red);
            Check(depths[1] == 1 && depths[2] == 2 && depths[3] == 2 && depths[4] == 2 && depths[5] == 3 && depths[6] == 3 && !depths.ContainsKey(7),
                "Death digits include host-dependent Yellows without crossing into unrelated Yellow neighbors");
            Check(model.MatchingDepths(1, EnemyColor.Blue).Count == 0 && model.Count == 7, "Depth preview neither kills nor accepts a mismatch");
            Check(model.ClearMatchingChain(1, EnemyColor.Red).Count == 6 && model.Count == 1 && model.Find(7) != null, "Every planned branch clears exactly once");

            Fixture((grid, player, tongue) =>
            {
                var red = Add(grid, EnemyColor.Red, 4, 0);
                player.Combat.RefreshColor();
                var blue = Add(grid, EnemyColor.Blue, 0, 0);
                Add(grid, EnemyColor.Blue, 1, 0);
                grid.RefreshSpecials();
                Check(!blue.IsSpecial && grid.GroupShield.EdgeCount == 0, "A Blue pair remains ordinary");
                var lower = Add(grid, EnemyColor.Blue, 1, 1);
                grid.RefreshSpecials();
                FinishSpecialShields(grid);
                Check(blue.Tier == 2 && lower.Tier == 2 && !red.IsSpecial && grid.GroupShield.EdgeCount == 8,
                    "Three connected Blues upgrade and produce only the eight exterior edges of an L group");
                Check(blue.GetComponentInChildren<SpriteRenderer>().sprite == grid.GetComponent<EnemyRowSpawner>().SpecialSprite &&
                    !blue.Visuals.Root.Find("Shield").GetComponentInChildren<SpriteRenderer>().enabled,
                    "Tier two uses special art and replaces individual shields with a group perimeter");
                player.transform.position = new Vector3(lower.transform.position.x, -4.6f, 0);
                Check(player.Combat.Fire(), "Fire a mismatched ordinary shot at the rigid shield");
                var beforeShock = player.Combat.DisplayColor;
                int shockArrivals = 0;
                tongue.ShieldShockArrived += () => shockArrivals++;
                for (int i = 0; i < 1000 && !player.Survival.Stunned; i++) tongue.Tick(.001f, grid);
                Check(tongue.ShockActive && player.Survival.Stunned && player.Combat.DisplayColor == beforeShock && shockArrivals == 0,
                    "Shield contact launches electricity without graying the player before arrival");
                var core = tongue.transform.Find("Shield shock core").GetComponent<LineRenderer>();
                var glow = tongue.transform.Find("Shield shock glow").GetComponent<LineRenderer>();
                float firstY = core.GetPosition(0).y;
                float phase = tongue.ShockProgress;
                tongue.Tick(0, grid); tongue.Tick(-1, grid);
                Check(tongue.ShockProgress == phase, "Paused and negative ticks cannot advance the shield shock");
                tongue.Tick(tongue.ShockDuration / 2, grid);
                Check(tongue.ShockActive && core.enabled && glow.enabled && core.GetPosition(0).y < firstY &&
                    core.startColor.b > .9f && glow.startWidth > core.startWidth && player.Combat.DisplayColor == beforeShock,
                    "Blue-white electricity travels from the shield toward the still-colored player");
                var trail = tongue.GetComponent<LineRenderer>().colorGradient;
                Check(trail.Evaluate(.95f) == Color.gray && trail.Evaluate(.05f) != Color.gray,
                    "Only the tongue behind the traveling shock becomes gray");
                tongue.Tick(tongue.ShockDuration / 2, grid);
                Check(!tongue.ShockActive && !core.enabled && !glow.enabled && shockArrivals == 1,
                    "The electrical pulse arrives once and cleans up both visual layers");
                Check(tongue.Active && tongue.Retracting && player.Survival.Stunned && player.Combat.DisplayColor == Color.white && grid.Model.Count == 4,
                    "Rigid shield survives and flashes the player white on electrical impact");
                player.GetComponent<PlayerShockVisual>().Tick(PlayerShockVisual.FlashSeconds + .01f);
                Check(player.Combat.DisplayColor == Color.black, "Electrical impact leaves the player soot black");
                var position = player.transform.position;
                player.Move(1, 1);
                player.Input.BeginPointer(Vector2.zero);
                Check(player.transform.position == position && !player.Combat.Fire(), "Stun blocks movement and firing");
                tongue.Tick(1, grid);
                Check(!player.Survival.Stunned && !tongue.Active && player.Combat.DisplayColor != Color.gray && player.Survival.Alive && !player.Survival.Invulnerable,
                    "Retraction restores color and controls without a death or invulnerability period");
                player.Move(1, .1f);
                Check(player.transform.position != position, "Movement resumes after tongue return");
                player.transform.position = position;
                // The return now selects a new ready color; explicitly repeat the mismatched shot.
                tongue.TryFire(EnemyColor.Red, 10); tongue.Tick(.26f, grid);
                Check(player.Survival.Stunned, "Second mismatch also deflects without breaking shield");
                player.Combat.CancelShot();
                Check(!player.Survival.Stunned && !tongue.ShockActive && !core.enabled && !glow.enabled,
                    "Cancellation cannot strand the player in grey stun or leave electricity visible");
                tongue.TryFire(EnemyColor.Blue, 10);
                tongue.Tick(1, grid);
                Check(grid.Model.ColorCount(EnemyColor.Blue) == 0 && grid.GroupShield.EdgeCount == 0 && !player.Survival.Stunned && !tongue.ShockActive,
                    "Matching Blue passes through and clears the shielded group and outline");
            });

            Fixture((grid, player, tongue) =>
            {
                var a = Add(grid, EnemyColor.Blue, 0, 0);
                Add(grid, EnemyColor.Blue, 1, 0);
                Add(grid, EnemyColor.Blue, 2, 0);
                var separate = Add(grid, EnemyColor.Blue, 4, 2);
                grid.RefreshSpecials();
                FinishSpecialShields(grid);
                Check(!grid.GroupShield.Protects(separate.Id), "Disconnected Blue group is not shielded by another group");
                foreach (var ability in grid.GetComponentsInChildren<EnemyAbilities>()) ability.BeginSpawnEffect();
                grid.RefreshSpecials();
                Check(grid.GroupShield.EdgeCount == 0, "Rigid shield waits for arrival and power-up");
                foreach (var ability in grid.GetComponentsInChildren<EnemyAbilities>())
                    ability.Tick(.8f + EnemyAbilities.DefaultShieldTraceSeconds / 2);
                grid.RefreshSpecials();
                var trace = grid.transform.Find("Group shield trace core").GetComponent<LineRenderer>();
                Check(trace.enabled && trace.positionCount >= 5 && grid.GroupShield.EdgeCount == 0 &&
                    !grid.GroupShield.Protects(a.Id) && !grid.GroupShield.FindHit(a.transform.position + Vector3.down * 2,
                        0, 4, .03f, out _, out _, EnemyColor.Red),
                    "Halfway through the trace only the visual perimeter is present");
                for (int point = 1; point < trace.positionCount; point++)
                {
                    var segment = trace.GetPosition(point) - trace.GetPosition(point - 1);
                    Check(Mathf.Abs(segment.x * segment.y) < .00001f, "The group trace follows axis-aligned grid edges");
                }
                FinishSpecialShields(grid, EnemyAbilities.DefaultShieldTraceSeconds / 2);
                Check(!trace.enabled && grid.GroupShield.EdgeCount == 8, "Three-cell line has only its exterior perimeter after power-up");
                var perimeter = grid.GetComponentInChildren<MeshFilter>().sharedMesh;
                Check(grid.GroupShield.ContourCount == 1 && perimeter.vertexCount == grid.GroupShield.EdgeCount * 9,
                    "Horizontal perimeter joins share vertices instead of overlapping edge ends");
                player.transform.position = new Vector3(a.transform.position.x, -4.6f, 0);
                tongue.TryFire(EnemyColor.Red, 10, true);
                tongue.Tick(1, grid);
                Check(grid.Model.ColorCount(EnemyColor.Blue) == 1 && !player.Survival.Stunned, "Magic retains its shield bypass");
            });

            Fixture((grid, player, tongue) =>
            {
                var red = Add(grid, EnemyColor.Red, 1, 0);
                Add(grid, EnemyColor.Red, 2, 0);
                Add(grid, EnemyColor.Red, 3, 0);
                Add(grid, EnemyColor.Green, 0, 3);
                Add(grid, EnemyColor.Green, 1, 3);
                Add(grid, EnemyColor.Green, 2, 3);
                grid.RefreshSpecials();
                Check(red.IsSpecial && grid.GetComponentsInChildren<GridEnemy>().Where(e => e.Color == EnemyColor.Green).All(e => e.IsSpecial),
                    "Red and Green groups both receive tier two");
            });

            Fixture((grid, player, tongue) =>
            {
                var ordinary = new GameObject("Straight missile", typeof(EnemyMissile)).GetComponent<EnemyMissile>();
                ordinary.SetTarget(player);
                StartAtCruiseSpeed(ordinary);
                Check(ordinary.SmokeTrail != null && !ordinary.SmokeTrail.enabled, "Ordinary missile smoke trail starts empty");
                ordinary.transform.position = new Vector3(-2, 2, 0);
                ordinary.Tick(.5f);
                Check(Vector3.Distance(ordinary.transform.position, new Vector3(-2, -.5f, 0)) < .001f,
                    "Ordinary missile flies straight down at 5 units per second");
                var smoke = ordinary.SmokeTrail;
                Check(smoke != null && smoke.enabled && smoke.positionCount > 4, "Missiles draw a sampled smoke trail");
                Check(Mathf.Abs(smoke.startWidth - smoke.endWidth) < .001f &&
                    Mathf.Abs(smoke.startWidth - EnemyMissile.FallbackMissileWidth * EnemyMissile.SmokeTrailWidthRatio) < .001f,
                    "Missile smoke trail keeps a uniform half-missile width");
                Vector3 smokeTail = smoke.GetPosition(0), smokeHead = smoke.GetPosition(smoke.positionCount - 1);
                float screenThird = (Camera.main != null && Camera.main.orthographic ?
                    Camera.main.orthographicSize * 2 : EnemyMissile.FallbackViewHeight) * EnemyMissile.SmokeTrailScreenRatio;
                Check(Vector3.Distance(smokeTail, smokeHead) < screenThird &&
                    Mathf.Abs(Vector3.Distance(smokeTail, smokeHead) - 2.5f) < .02f,
                    "Ordinary missile smoke trail grows from flight distance before reaching full length");
                ordinary.Tick(.4f);
                smokeTail = smoke.GetPosition(0); smokeHead = smoke.GetPosition(smoke.positionCount - 1);
                Check(Mathf.Abs(Vector3.Distance(smokeTail, smokeHead) - screenThird) < .02f,
                    "Missile smoke trail reaches about one third of the screen");
                Check(Vector3.Angle(smokeHead - smokeTail, Vector3.down) < .05f,
                    "Ordinary missile smoke trail follows its heading");
                var points = new Vector3[smoke.positionCount];
                smoke.GetPositions(points);
                Check(points.Any(point => Mathf.Abs(point.x - smokeHead.x) > .01f) &&
                    points.Where(point => point.y < Mathf.Lerp(smokeTail.y, smokeHead.y, .6f))
                        .All(point => Mathf.Abs(point.x - smokeHead.x) < .001f),
                    "Only the fading end of the smoke trail has a sine wave");
                ordinary.Suspended = true;
                ordinary.Tick(.5f);
                Check(points.Select((point, index) => point == smoke.GetPosition(index)).All(equal => equal),
                    "Suspension freezes the smoke wave as well as the missile");
                UnityEngine.Object.DestroyImmediate(ordinary.gameObject);
                var flashing = new GameObject("Flashing missile", typeof(SpriteRenderer), typeof(EnemyMissile));
                var renderer = flashing.GetComponentInChildren<SpriteRenderer>();
                renderer.color = GamePalette.Get(EnemyColor.Red);
                var original = renderer.color;
                var pulse = flashing.GetComponent<EnemyMissile>();
                StartAtCruiseSpeed(pulse);
                // This fallback-tempo check must not borrow the live scene's song clock.
                var flashClock = flashing.AddComponent<GameplayMusicPlayer>();
                flashClock.enabled = false;
                flashClock.StopPlayback();
                flashClock.Source.clip = null;
                pulse.ConfigureFlashClock(flashClock);
                flashing.transform.position = Vector3.up * 4.5f;
                pulse.LaunchAimed(null, Vector3.down);
                float halfFlash = 30f / GameplayMusicPlayer.DefaultBeatsPerMinute * EnemyMissile.DefaultFarFlashBeats;
                pulse.Tick(halfFlash);
                Check(renderer.color.g > original.g + .5f && renderer.color.a == original.a,
                    "Aimed missile brightens on its beat flash without becoming transparent");
                var bright = renderer.color;
                pulse.Suspended = true;
                pulse.Tick(1);
                Check(renderer.color == bright, "Suspension freezes the flash with the missile");
                pulse.Suspended = false;
                pulse.Tick(halfFlash);
                Check(Vector4.Distance(renderer.color, original) < .02f, "Beat pulse returns to its original color after one far flash cycle");
                pulse.SetTarget(null);
                pulse.Tick(halfFlash);
                Check(renderer.color.g > original.g + .5f, "Ordinary missiles share the beat flash");
                UnityEngine.Object.DestroyImmediate(flashing);
            });

            foreach (var color in new[] { EnemyColor.Green, EnemyColor.Purple, EnemyColor.Yellow })
                Fixture((grid, player, tongue) =>
                {
                    var first = Add(grid, color, 0, 0);
                    Add(grid, color, 1, 0);
                    var diagonal = Add(grid, color, 2, 1);
                    grid.RefreshSpecials();
                    Check(!first.IsSpecial && !diagonal.IsSpecial, "Pairs and diagonals do not promote " + color);
                    Add(grid, color, 1, 1);
                    grid.RefreshSpecials();
                    var specialSprite = grid.GetComponent<EnemyRowSpawner>().SpecialSprite;
                    Check(grid.GetComponentsInChildren<GridEnemy>().All(e => e.IsSpecial &&
                        e.GetComponentInChildren<SpriteRenderer>().sprite == specialSprite), "Connected group promotes every " + color);
                    grid.SetColor(first.Id, EnemyColor.Red);
                    Check(!first.IsSpecial, "Changing color resets the upgraded tier");
                });

            Fixture((grid, player, tongue) =>
            {
                var source = Add(grid, EnemyColor.Red, 0, 0).GetComponentInChildren<SpriteRenderer>();
                var first = EnemyDeathBurst.Create(source, EnemyColor.Red, 1);
                var third = EnemyDeathBurst.Create(source, EnemyColor.Blue, 3);
                try
                {
                    Check(first.Exploded && !third.Exploded, "Impact explodes before the outer branches");
                    third.Tick(EnemyDeathBurst.RingDelay * 2);
                    Color digitColor = third.GetComponentInChildren<TextMesh>().color;
                    Check(third.Exploded && third.GetComponentInChildren<TextMesh>().text == "3" &&
                        Vector4.Distance(digitColor, GamePalette.Get(EnemyColor.Blue)) < .01f, "Branch becomes its own colored digit");
                    Check(third.GetComponentInChildren<GridEnemy>() == null && third.GetComponentInChildren<EnemyAbilities>() == null,
                        "Death placeholders cannot fire, be hit or score again");
                    first.Tick(1); third.Tick(1);
                    Check(first.Finished && third.Finished, "Death effects cleanly finish");
                }
                finally
                {
                    if (first != null) UnityEngine.Object.DestroyImmediate(first.gameObject);
                    if (third != null) UnityEngine.Object.DestroyImmediate(third.gameObject);
                }
            });
            CheckGreenTempoActivation();
            Debug.Log("Special enemy checks passed: branching digits, cascade timing, promotion, Green tempo activation, contours, deflection, stun recovery, matching/magic bypass and missile visuals.");
        }

        private static void CheckFeedingTendrils()
        {
            Fixture((grid, player, tongue) =>
            {
                var yellow = Add(grid, EnemyColor.Yellow, 0, 0);
                Add(grid, EnemyColor.Yellow, 1, 0); Add(grid, EnemyColor.Yellow, 2, 0);
                var target = Add(grid, EnemyColor.Purple, 0, 1);
                grid.RefreshSpecials();
                var ability = yellow.GetComponent<EnemyAbilities>();
                Check(ability.BeginImitation(target) && !ability.IsTransforming && ability.IsDisguised &&
                    ability.AbilityColor == EnemyColor.Purple && yellow.Color == EnemyColor.Yellow,
                    "Special Yellow copies Purple immediately, keeping its true Yellow identity");
                Check(ability.RevealDisguise(EnemyColor.Purple) && !ability.IsDisguised,
                    "Host-color hit reveals and detaches the special mimic");
            });
        }

        private static void CheckGreenTempoActivation()
        {
            Fixture((grid, player, tongue) =>
            {
                var green = Add(grid, EnemyColor.Green, 0, 0);
                var ability = green.GetComponent<EnemyAbilities>();
                ability.Tick(100);
                Check(!ability.IsCasting && !ability.Warning && !ability.GreenTempoActive,
                    "Ordinary Greens remain passive until promotion");

                Add(grid, EnemyColor.Green, 1, 0);
                Add(grid, EnemyColor.Green, 2, 0);
                grid.RefreshSpecials();
                ability.Tick(0);
                Check(ability.CooldownRemaining > 0 && !ability.IsCasting && !ability.Warning,
                    "Promotion starts a fresh tempo cooldown");
                ability.Tick(ability.CooldownRemaining);
                Check(ability.IsCasting && ability.Warning, "Special Green warns before its tempo boost");
                ability.Suspended = true;
                ability.Tick(5);
                Check(ability.IsCasting && ability.Warning, "Suspension freezes the warning");
                ability.Suspended = false;

                var bounds = green.HitBounds;
                ability.Tick(AbilityBeatClock.DefaultBeatSeconds);
                Check(!ability.IsCasting && ability.GreenTempoActive, "Special Green activates tempo after one beat");
                Check(green.HitBounds == bounds, "Tempo feedback preserves placement and collision bounds");
                Check(green.GetComponentsInChildren<MeshRenderer>().Any(renderer => renderer.enabled),
                    "Activation displays the tempo indicator");
                grid.SetColor(green.Id, EnemyColor.Red);
                ability.Tick(0);
                Check(!ability.GreenTempoActive && !green.GetComponentsInChildren<MeshRenderer>().Any(renderer => renderer.enabled),
                    "Changing color removes the persistent tempo indicator");
            });
        }

        private static GridEnemy Add(EnemyGrid grid, EnemyColor color, int x, int y) => ProgressionChecks.Add(grid, color, x, y);

        private static void CheckShieldPalettes()
        {
            using var palette = new PaletteCheckSettings();
            using var data = new SerializedObject(GamePalette.EditorSettings);
            foreach (bool darkGroup in new[] { true, false })
            {
                var categories = data.FindProperty("categories");
                categories.GetArrayElementAtIndex((int)PaletteCategory.RegularShields)
                    .FindPropertyRelative("valueMultiplier").floatValue = darkGroup ? 1 : 0;
                categories.GetArrayElementAtIndex((int)PaletteCategory.SpecialShields)
                    .FindPropertyRelative("valueMultiplier").floatValue = darkGroup ? 0 : 1;
                data.ApplyModifiedPropertiesWithoutUndo();
                Fixture((grid, player, tongue) =>
                {
                    var group = Add(grid, EnemyColor.Blue, 0, 0);
                    Add(grid, EnemyColor.Blue, 1, 0);
                    Add(grid, EnemyColor.Blue, 2, 0);
                    var single = Add(grid, EnemyColor.Blue, 4, 2);
                    grid.RefreshSpecials();
                    var circle = single.GetComponent<EnemyAbilities>();
                    float half = EnemyAbilities.DefaultShieldTraceSeconds * .5f;
                    circle.Tick(circle.CooldownRemaining + half);
                    FinishSpecialShields(grid, half);
                    var ring = single.Visuals.Root.Find("Circular shield trace core").GetComponent<LineRenderer>();
                    var perimeter = grid.transform.Find("Group shield trace core").GetComponent<LineRenderer>();
                    Check(ring.enabled && perimeter.enabled && (ring.startColor.maxColorComponent > 0) == darkGroup &&
                        (perimeter.startColor.maxColorComponent > 0) != darkGroup,
                        "Circular and group traces use their own palette, including the bright core");
                    circle.Tick(half + .01f);
                    FinishSpecialShields(grid, half + .01f);
                    var sprite = single.Visuals.Root.Find("Shield").GetComponent<SpriteRenderer>();
                    var mesh = grid.transform.Find("Rigid Blue perimeter").GetComponent<MeshFilter>().sharedMesh;
                    Check(sprite.enabled && (sprite.color.maxColorComponent > 0) == darkGroup &&
                        mesh.colors.Any(c => c.maxColorComponent > 0) != darkGroup && grid.GroupShield.Protects(group.Id) &&
                        !grid.GroupShield.Protects(single.Id), "Completed shields keep independent colors and protection");
                });
            }
        }

        private static void CheckShockVisual()
        {
            Fixture((grid, player, tongue) =>
            {
                VisualUpgrade.Upgrade(player.gameObject);
                var art = CharacterVisuals.Ensure(player.gameObject);
                player.Configure(grid, tongue, art.Body);
                var eye = new GameObject("Eye", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                var pupil = new GameObject("Pupil", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                eye.transform.SetParent(art.Root, false); pupil.transform.SetParent(art.Root, false);
                eye.sprite = pupil.sprite = art.Body.sprite;
                eye.sortingOrder = art.Body.sortingOrder + 1;
                pupil.sortingOrder = art.Body.sortingOrder + 2;
                eye.transform.localScale = Vector3.one * .2f; pupil.transform.localScale = Vector3.one * .08f;
                var eyeScale = eye.transform.localScale; var pupilScale = pupil.transform.localScale;
                var bounds = player.HitBounds; var position = player.transform.position;
                var shock = player.gameObject.AddComponent<PlayerShockVisual>();
                shock.Begin();
                Check(player.Combat.DisplayColor == Color.white && pupil.transform.localScale.x < pupilScale.x * .4f,
                    "Shock impact flashes brightly and contracts pupils");
                shock.Tick(.13f);
                Check(player.Combat.DisplayColor == Color.black && shock.GetComponentsInChildren<LineRenderer>().Length >= 4,
                    "Blackened player has an impact outline and smoke trails");
                shock.BeginRecovery(); shock.Tick(.07f);
                Check(eye.transform.localScale.y < eyeScale.y * .1f,
                    "The soot recovery begins with a blink");
                shock.Tick(.2f);
                var pieces = player.GetComponentsInChildren<SpriteRenderer>().Where(part => part.name == "Soot cinder").ToArray();
                Check(pieces.Length == 30 && pieces.Any(part => part.color.a < 1) && pieces.Any(part => part.color.a == 1),
                    "Soot breaks off in staggered pieces while some still cover the new color");
                Check(pieces.All(part => part.transform.IsChildOf(art.Root) && part.sortingOrder < eye.sortingOrder &&
                    part.sortingOrder < pupil.sortingOrder), "All soot shares the player's rendering group and stays behind the face");
                var lifeArt = new LifeSlimeArtwork(); lifeArt.Bind(art);
                Check(lifeArt.PartCount == 3, "Temporary soot never becomes part of extra-life artwork");
                lifeArt.Dispose();
                var pose = pieces[0].transform.position;
                shock.Tick(0); shock.Tick(-1);
                Check(pieces[0].transform.position == pose, "Pause cannot advance the cinders");
                shock.Tick(1);
                Check(!shock.Active && pupil.transform.localScale == pupilScale && eye.transform.localScale == eyeScale &&
                    player.HitBounds == bounds && player.transform.position == position,
                    "Recovery restores the face without changing physics or movement");
                Check(eye.sortingOrder == art.Body.sortingOrder + 1 && pupil.sortingOrder == art.Body.sortingOrder + 2,
                    "Recovery restores the authored eye and pupil draw orders");
                shock.Begin(); player.ResetForRun();
                Check(!shock.Active && pupil.transform.localScale == pupilScale, "Restart clears soot, smoke and pupil changes");
            });
        }

        internal static void StartAtCruiseSpeed(EnemyMissile missile)
        {
            // Boundary and trail checks isolate cruising behavior.
            // AimedRedChecks covers the prefab's backward launch and acceleration.
            var settings = new SerializedObject(missile);
            settings.FindProperty("launchSpeedRatio").floatValue = 1;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void FillExtraLives(PlayerMovement player)
        {
            while (player.Survival.GrantLife()) { }
        }

        internal static void Fixture(Action<EnemyGrid, PlayerMovement, TongueShot> check)
        {
            var random = UnityEngine.Random.state;
            var existingMissiles = UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None);
            var root = new GameObject("Special fixture", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner));
            var controller = new GameObject("Special test player", typeof(PlayerMovement), typeof(SpriteRenderer));
            var mouth = new GameObject("Special test tongue", typeof(LineRenderer), typeof(TongueShot));
            mouth.transform.SetParent(controller.transform, false);
            controller.transform.position = Vector3.down * 4.6f;
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                var spawner = root.GetComponent<EnemyRowSpawner>();
                spawner.Configure(Prefab(EnemyColor.Blue), Prefab(EnemyColor.Red));
                spawner.ConfigureNewTypes(Prefab(EnemyColor.Green), Prefab(EnemyColor.Purple), Prefab(EnemyColor.Yellow), Prefab(EnemyColor.Orange));
                spawner.ConfigureSpecialSprite(AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/space-invader-sentinel.png"));
                grid.ConfigureAbilities(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Missile.prefab"),
                    AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ShieldArc.png"));
                var body = controller.GetComponentInChildren<SpriteRenderer>();
                body.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/PlayerPlaceholder.png");
                var player = controller.GetComponent<PlayerMovement>();
                player.Configure(grid, mouth.GetComponent<TongueShot>(), body);
                check(grid, player, mouth.GetComponent<TongueShot>());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(controller);
                UnityEngine.Object.DestroyImmediate(root);
                foreach (var missile in UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (!existingMissiles.Contains(missile)) UnityEngine.Object.DestroyImmediate(missile.gameObject);
                UnityEngine.Random.state = random;
            }
        }
        private static GameObject Prefab(EnemyColor color) => AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/" + color + " Enemy.prefab");
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Special enemy check failed: " + message); }
    }
}
