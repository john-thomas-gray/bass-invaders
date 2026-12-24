using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class CombatChecks
    {
        public static void Run()
        {
            RunCooldownChecks();

            var image = new Texture2D(2, 2);
            image.LoadImage(File.ReadAllBytes("Assets/Art/ShieldArc.png"));
            Check(image.GetPixel(64, 2).a > .5f && image.GetPixel(64, 126).a > .5f &&
                image.GetPixel(2, 64).a > .5f && image.GetPixel(126, 64).a > .5f &&
                image.GetPixel(64, 64).a == 0,
                "Shield art is a hollow ring fully encircling the enemy");
            int left = image.width, right = -1, bottom = image.height, top = -1;
            for (int y = 0; y < image.height; y++)
            for (int x = 0; x < image.width; x++)
            {
                if (image.GetPixel(x, y).a <= .01f) continue;
                left = Mathf.Min(left, x);
                right = Mathf.Max(right, x);
                bottom = Mathf.Min(bottom, y);
                top = Mathf.Max(top, y);
                float radius = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(64, 64));
                Check(radius > 35 && radius < 64, "Shield thickens inward without extending its outer radius");
            }
            Check(image.GetPixel(64, 4).a > .99f && image.GetPixel(64, 14).a > .5f &&
                image.GetPixel(64, 24).a > 0 && image.GetPixel(64, 24).a < .15f && image.GetPixel(64, 30).a == 0 &&
                image.GetPixel(64, 124).a > .99f && image.GetPixel(14, 64).a > .5f &&
                image.GetPixel(24, 64).a > 0 && image.GetPixel(24, 64).a < .15f && image.GetPixel(30, 64).a == 0,
                "Solid outer rim fades through the enemy silhouette to a fully transparent inner edge");
            Check(left <= 2 && right >= 125 && bottom <= 2 && top >= 125,
                "Shield ring spans every cardinal side of the sprite frame");
            UnityEngine.Object.DestroyImmediate(image);
            var shield = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ShieldArc.png");
            Check(shield.rect.size == new Vector2(128, 128) && shield.pivot == new Vector2(64, 64),
                "Shield import retains the full circular frame and centered pivot");
            foreach (float step in new[] { .016f, .1f, 2f }) Magic(step);
            Debug.Log("Combat checks passed: shield ring, level-scaled basic/special cooldown ranges, level-9 baseline, level speed, magic awards, piercing, shields, charge cap and resets.");
        }

        public static void RunCooldownChecks()
        {
            foreach (EnemyColor color in Enum.GetValues(typeof(EnemyColor)))
            foreach (bool special in new[] { false, true })
            {
                var baseline = CombatBalance.CooldownRange(color, 9, special);
                var final = CombatBalance.CooldownRange(color, 10000, special);
                // These are the exact former level-1 values, now anchored at level 9.
                Vector2[] basic = { new(3.75f, 7.5f), new(2.25f, 7.5f), new(6, 9), new(6, 9), new(2.25f, 9), new(.75f, 3.75f) };
                Vector2[] upgraded = { new(3.75f, 13.5f), new(.75f, 3.75f), new(1.5f, 12), new(6, 33), new(2.25f, 7.5f), new(.75f, 3.75f) };
                Check(baseline == (special ? upgraded : basic)[(int)color], "Level 9 preserves former starting ranges: " + color);
                for (int level = 1; level <= 40; level++)
                {
                    var current = CombatBalance.CooldownRange(color, level, special);
                    var next = CombatBalance.CooldownRange(color, level + 1, special);
                    float floor = AbilityBeatClock.DefaultBeatSeconds;
                    Check(Mathf.Abs(next.x - Mathf.Max(floor, current.x * .9f)) < .0001f &&
                        Mathf.Abs(next.y - Mathf.Max(floor, current.y * .9f)) < .0001f,
                        "Each level shortens both cooldown endpoints by ten percent until the beat floor");
                    if (level < 9) Check(current.x > baseline.x && current.y > baseline.y,
                        "Levels 1 through 8 are more forgiving than level 9");
                }
                Check(final == Vector2.one * AbilityBeatClock.DefaultBeatSeconds,
                    "Extreme levels retain a positive one-beat countdown");
                Check(CombatBalance.CooldownRange(color, 0, special) == CombatBalance.CooldownRange(color, 1, special),
                    "Development and invalid lower levels use the level-1 curve");
            }
            Check(CombatBalance.FleetSpeedMultiplier(1) == 1 && Mathf.Abs(CombatBalance.FleetSpeedMultiplier(6) - 1.15f) < .001f &&
                CombatBalance.FleetSpeedMultiplier(1000) == 2, "Gentle capped fleet acceleration");

            Debug.Log("Cooldown progression checks passed: exact level-9 baseline, ten-percent level ramp, beat floor and development fallback.");
        }

        private static void Magic(float step)
        {
            var root = new GameObject("Magic fixture", typeof(EnemyGrid));
            var playerObject = new GameObject("Magic player", typeof(PlayerMovement), typeof(SpriteRenderer));
            var mouth = new GameObject("Magic tongue", typeof(LineRenderer), typeof(TongueShot));
            try
            {
                var grid = root.GetComponent<EnemyGrid>();
                grid.ConfigureAbilities(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Red Missile.prefab"),
                    AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/ShieldArc.png"));
                var player = playerObject.GetComponent<PlayerMovement>();
                var tongue = mouth.GetComponent<TongueShot>();
                mouth.transform.SetParent(playerObject.transform, false);
                playerObject.GetComponentInChildren<SpriteRenderer>().sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/PlayerPlaceholder.png");
                player.Configure(grid, tongue, playerObject.GetComponentInChildren<SpriteRenderer>());
                var redA = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                var redB = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 0);
                var blue = ProgressionChecks.Add(grid, EnemyColor.Blue, GridModel.Columns - 1, 0);
                grid.Combat.ClearMatchingChain(redA.Id, EnemyColor.Red);
                Check(player.Combat.MagicCharges == 0, "Partial color clear awards no magic");
                grid.Combat.ClearMatchingChain(redB.Id, EnemyColor.Blue);
                Check(player.Combat.MagicCharges == 0, "Mismatch awards no magic");
                int redId = redB.Id;
                grid.Combat.ClearMatchingChain(redId, EnemyColor.Red);
                Check(player.Combat.MagicCharges == 1, "Last enemy of a color grants magic");
                for (int flash = 0; flash < 5; flash++)
                {
                    player.Combat.RefreshPresentation(flash * .1f + .01f);
                    Check(player.Combat.DisplayColor == EnemyPalette.Get((EnemyColor)flash), "Magic player flashes through all five colors");
                }
                grid.Combat.ClearMatchingChain(redId, EnemyColor.Red);
                Check(player.Combat.MagicCharges == 1, "Duplicate hit cannot award twice");
                ProgressionChecks.Add(grid, EnemyColor.Green, GridModel.Columns - 1, 2);
                ProgressionChecks.Add(grid, EnemyColor.Green, GridModel.Columns - 2, 2);
                ProgressionChecks.Add(grid, EnemyColor.Purple, GridModel.Columns - 1, 4);
                var survivor = ProgressionChecks.Add(grid, EnemyColor.Red, 0, 0);
                playerObject.transform.position = new Vector3(blue.transform.position.x, -4.6f, 0);
                Check(player.Combat.Fire() && tongue.IsMagic && player.Combat.MagicCharges == 0, "Next shot consumes one magic charge");
                Check(!player.Combat.Fire() && player.Combat.MagicCharges == 0, "Rejected fire cannot consume another charge");
                for (int i = 0; i < 200 && tongue.Active; i++) tongue.Tick(step, grid);
                Check(!tongue.Active && grid.Model.Count == 1 && grid.View(survivor.Id) == survivor,
                    "Magic pierces different colors and active shields, including same-color neighbors");
                Check(player.Combat.MagicCharges == 2, "Magic earned during piercing is capped at two");
                for (int column = GridModel.Columns - 3; column < GridModel.Columns; column++)
                    ProgressionChecks.Add(grid, EnemyColor.Red, column, 2);
                Check(player.Combat.Fire() && tongue.IsMagic && player.Combat.MagicCharges == 0, "Firing consumes all stored magic");
                for (int i = 0; i < 200 && tongue.Active; i++) tongue.Tick(step, grid);
                Check(!tongue.Active && grid.Model.Count == 1 && grid.Model.ColorCount(EnemyColor.Red) == 1 &&
                    player.Combat.MagicCharges == 0, "Destroying a chain cannot retain magic while its color survives elsewhere");
                var reward = ProgressionChecks.Add(grid, EnemyColor.Yellow, 2, 0);
                grid.Combat.ClearMatchingChain(reward.Id, EnemyColor.Yellow);
                Check(player.Combat.Fire() && tongue.IsMagic && player.Combat.MagicCharges == 0, "A new complete color clear earns magic again");
                tongue.Tick(10, grid);
                Check(player.Combat.MagicCharges == 0, "A miss cannot retain magic");
                reward = ProgressionChecks.Add(grid, EnemyColor.Green, 2, 0);
                grid.Combat.ClearMatchingChain(reward.Id, EnemyColor.Green);
                Check(player.Combat.MagicCharges == 1, "Prepare stored magic before testing player damage");
                Check(player.Survival.Hit() && player.Combat.MagicCharges == 0, "Player hit resets stored magic");
                player.Survival.TickSurvival(4);
                var yellow = ProgressionChecks.Add(grid, EnemyColor.Yellow, 2, 0);
                grid.SetColor(yellow.Id, EnemyColor.Blue);
                Check(player.Combat.MagicCharges == 1 && grid.HasColorClearBar(EnemyColor.Yellow), "Final Yellow conversion earns magic and its clear bar");
                grid.Combat.ClearMatchingChain(yellow.Id, EnemyColor.Blue);
                Check(player.Combat.MagicCharges == 2, "Subsequent Blue clear earns another magic charge");
                grid.Combat.ClearMatchingChain(survivor.Id, EnemyColor.Red);
                Check(player.Combat.MagicCharges == 0 && !player.Combat.Fire(), "Fleet clear resets magic and empty field cannot fire");
                ProgressionChecks.Add(grid, EnemyColor.Blue, 1, 0);
                Check(player.Combat.Fire() && !tongue.IsMagic, "Normal shot restored after reset");
                var keys = mouth.GetComponent<LineRenderer>().colorGradient.colorKeys;
                Check(keys.Length == 2 && keys[0].color == keys[1].color, "Normal shot does not retain rainbow gradient");
                tongue.Tick(.01f);
                keys = mouth.GetComponent<LineRenderer>().colorGradient.colorKeys;
                Check(!tongue.Retracting && keys.Length == 2 && keys.All(key => key.color == EnemyPalette.Get(tongue.ShotColor)),
                    "An ordinary shot keeps its own solid gradient throughout extension after magic");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerObject);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Combat check failed: " + message); }
    }
}
