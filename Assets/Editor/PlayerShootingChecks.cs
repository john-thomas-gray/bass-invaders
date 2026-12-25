using System;
using UnityEngine;
using UnityEditor.SceneManagement;

namespace CandyCruisers.Editor
{
    public static class PlayerShootingChecks
    {
        public static void RunStandalone()
        {
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            Run();
            Capture();
        }

        public static void Run()
        {
            CheckRespawnVisibility();
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
            foreach (bool magic in new[] { false, true })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                VisualUpgrade.Upgrade(player.gameObject);
                var art = CharacterVisuals.Ensure(player.gameObject);
                var options = GameplayUpgrade.AddBumbusArtwork(art.Body, PlayerArtwork.Style.Bumbus32);
                options.Apply(PlayerArtwork.Style.Bumbus32);
                var animation = player.GetComponent<PlayerShootingAnimation>();
                var bounds = art.HitBounds;
                var source = art.Body.sprite;
                Require(tongue.TryFire(EnemyColor.Green, 14, magic), "The test shot starts");
                Require(animation.Active && animation.FrameIndex == 0, "Zero extension keeps the mouth closed");
                animation.Tick(0); animation.Tick(-1);
                animation.Tick(10);
                Require(animation.FrameIndex == 0, "Elapsed time without extension cannot open the mouth");
                float speed = magic ? 56 : 14;
                tongue.Tick(.5f / speed);
                animation.Tick(0);
                Require(animation.FrameIndex == 1, "Half a unit of extension selects the first opening pose");
                animation.Tick(10);
                Require(animation.FrameIndex == 1, "Holding a partial extension cannot advance the opening pose");
                tongue.Tick(1f / speed);
                animation.Tick(0);
                Require(animation.FrameIndex == 2, "One and a half units selects the second opening pose at either shot speed");
                tongue.Tick(1f / speed);
                animation.Tick(0);
                Require(animation.FrameIndex == 3, "Full extension enters the final-two-pose loop");
                foreach (int expected in new[] { 4, 3, 4, 3 })
                {
                    animation.Tick(.1f);
                    Require(animation.FrameIndex == expected, "The opening leads into the last-two-frame loop");
                }
                using (var copy = new ArtworkScope(art))
                    Require(copy.Art.PartCount == 5 && copy.Art.PartSprite(0) == source,
                        "Spare lives keep their neutral sprite pieces while the player shoots");
                bool closing = false, returningLoop = false;
                int previous = 5, closingPoses = 0;
                for (int i = 0; i < 600 && tongue.Active; i++)
                {
                    tongue.Tick(step);
                    animation.Tick(step);
                    if (animation.Active && tongue.Length < animation.FullOpenDistance)
                        Require(animation.FrameIndex == (tongue.Length < animation.FullOpenDistance / 2 ? 1 : 2),
                            "The same extension distance selects the same pose in either direction");
                    if (animation.Closing)
                    {
                        closing = true;
                        Require(animation.FrameIndex <= previous, "The final return plays backward without reopening");
                        if (animation.FrameIndex != previous) closingPoses++;
                        previous = animation.FrameIndex;
                    }
                    else if (tongue.Retracting && animation.Active) returningLoop = true;
                    Require(art.HitBounds == bounds && art.Body.sprite == source, "The animation preserves collision bounds and neutral artwork");
                }
                Require(closing && closingPoses >= 2 && (magic || returningLoop),
                    "The tongue stays fully open until its length falls below the full-open distance");
                Require(!animation.Active && animation.FrameIndex == 0 && !art.Body.forceRenderingOff,
                    "Finishing the return restores the resting player immediately");
                tongue.TryFire(EnemyColor.Blue, 10);
                Require(animation.FrameIndex == 0, "A new shot restarts closed at zero extension");
                tongue.Cancel();
                Require(!animation.Active && !art.Body.forceRenderingOff, "Cancelling restores the resting pose");
                foreach (float shortLength in new[] { .5f, 1.5f })
                {
                    tongue.TryFire(EnemyColor.Green, shortLength, magic);
                    for (int i = 0; i < 600 && tongue.Active; i++)
                    {
                        tongue.Tick(step);
                        animation.Tick(step);
                        Require(animation.FrameIndex <= (shortLength < 1 ? 1 : 2),
                            "An early turn cannot force a short shot's mouth fully open");
                    }
                }
                foreach (var style in new[] { PlayerArtwork.Style.Bumbus16, PlayerArtwork.Style.Original })
                {
                    options.Apply(style);
                    tongue.TryFire(EnemyColor.Blue, 10);
                    Require(!animation.Active && !art.Body.forceRenderingOff, "Other player designs keep their artwork");
                    tongue.Cancel();
                }
            });
            Debug.Log("Player shooting checks passed: distance-driven opening and closing, speed independence, early turns, fully-open flutter, cancellation, refire, neutral lives and 30/60/120 frame rates.");
        }

        private static void CheckRespawnVisibility()
        {
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                VisualUpgrade.Upgrade(player.gameObject);
                var art = CharacterVisuals.Ensure(player.gameObject);
                GameplayUpgrade.AddBumbusArtwork(art.Body, PlayerArtwork.Style.Bumbus32).Apply(PlayerArtwork.Style.Bumbus32);
                var animation = player.GetComponent<PlayerShootingAnimation>();
                bool invincible = DeveloperOptions.PlayerInvincible;
                DeveloperOptions.PlayerInvincible = false;
                try
                {
                    Require(player.Survival.Hit(true), "The visibility fixture enters recovery");
                    for (int i = 0; !player.Survival.RespawnProtectionActive && i < 1000; i++)
                        player.Survival.TickSurvival(step);
                    Require(player.Survival.RespawnProtectionActive, "Recovery starts the flashing interval");
                    for (int i = 0; !art.Body.enabled && i < 1000; i++) player.Survival.TickSurvival(step);
                    tongue.TryFire(EnemyColor.Red, 14);
                    tongue.Tick(.01f);
                    animation.Tick(0);
                    // End a shot during the hidden half of a respawn flash.
                    for (int i = 0; art.Body.enabled && i < 1000; i++) player.Survival.TickSurvival(step);
                    Require(!art.Body.enabled, "Respawn flashing hides the active shooting pose");
                    Require(animation.Active && !art.Root.Find("Shooting poses/Shooting body").GetComponent<SpriteRenderer>().enabled,
                        "The shot stays active while its pose is disabled by flashing");
                    tongue.Cancel();
                    player.Survival.TickSurvival(3);
                    Require(art.Body.enabled && !player.Survival.Invulnerable, "Recovery restores the resting player");
                    foreach (bool magic in new[] { false, true })
                    {
                        tongue.TryFire(EnemyColor.Red, 14, magic);
                        tongue.Tick(.01f);
                        animation.Tick(0);
                        var body = art.Root.Find("Shooting poses/Shooting body").GetComponent<SpriteRenderer>();
                        Require(body.enabled && !body.forceRenderingOff && body.gameObject.activeInHierarchy && body.sprite != null,
                            "Firing after a hidden respawn frame keeps the shooting body visible, magic=" + magic + ", step=" + step);
                        tongue.Cancel();
                    }
                }
                finally { DeveloperOptions.PlayerInvincible = invincible; }
            });
        }

        private sealed class ArtworkScope : IDisposable
        {
            public readonly LifeSlimeArtwork Art = new LifeSlimeArtwork();
            public ArtworkScope(CharacterVisuals source) => Art.Bind(source);
            public void Dispose() => Art.Dispose();
        }

        private static void Capture()
        {
            using var palette = new PaletteCheckSettings();
            var source = GameObject.Find("Player");
            var camera = new GameObject("Shooting preview camera").AddComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = .32f;
            camera.aspect = 5;
            camera.cullingMask = 1 << 30;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.03f, .05f, .07f);
            camera.transform.position = new Vector3(1.28f, .09f, -10);
            for (int frame = 0; frame < 5; frame++)
            {
                var player = UnityEngine.Object.Instantiate(source);
                player.transform.position = Vector3.right * frame * .64f;
                player.GetComponent<PlayerArtwork>().Apply(PlayerArtwork.Style.Bumbus32);
                var art = player.GetComponent<CharacterVisuals>();
                art.Body.color = GamePalette.Get(EnemyColor.Green);
                if (frame > 0)
                {
                    player.GetComponent<PlayerMovement>().Tongue.TryFire(EnemyColor.Green, 14);
                    player.GetComponent<PlayerMovement>().Tongue.Tick((frame == 1 ? .5f : frame == 2 ? 1.5f : 2.5f) / 14);
                    player.GetComponent<PlayerShootingAnimation>().Tick(0);
                    if (frame == 4) player.GetComponent<PlayerShootingAnimation>().Tick(.1f);
                }
                foreach (var part in art.Root.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    part.gameObject.layer = 30;
                    part.maskInteraction = SpriteMaskInteraction.None;
                }
            }
            var target = new RenderTexture(800, 160, 24);
            var pixels = new Texture2D(800, 160, TextureFormat.RGB24, false);
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            pixels.ReadPixels(new Rect(0, 0, 800, 160), 0, 0);
            pixels.Apply();
            System.IO.Directory.CreateDirectory("TestResults/Shooting");
            System.IO.File.WriteAllBytes("TestResults/Shooting/poses.png", pixels.EncodeToPNG());
            RenderTexture.active = null;
            camera.targetTexture = null;
            target.Release();
            UnityEngine.Object.DestroyImmediate(pixels);
            UnityEngine.Object.DestroyImmediate(camera.gameObject);
        }

        private static void Require(bool condition, string message)
        { if (!condition) throw new Exception("Player shooting check failed: " + message); }
    }
}
