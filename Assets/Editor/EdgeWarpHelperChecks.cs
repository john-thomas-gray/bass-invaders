using System;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class EdgeWarpHelperChecks
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
            var session = UnityEngine.Object.FindFirstObjectByType<GameSession>();
            var tick = typeof(PlayerMovement).GetMethod("TickEdgeWarpHelper", BindingFlags.Instance | BindingFlags.NonPublic);
            var camera = Camera.main;
            var framing = camera.GetComponent<GameplayFraming>();
            void Tick(float seconds) => tick.Invoke(player, new object[] { seconds });
            void SetX(float x) => player.transform.position = new Vector3(x, -4.6f, 0);
            SpriteRenderer Arrow() => player.transform.Find("Edge warp helper")?.GetComponent<SpriteRenderer>();
            bool Visible() => Arrow() != null && Arrow().gameObject.activeSelf;
            // Keep the reminder check in a tutorial long enough to exercise its 25-fleet interval.
            var fleets = new FleetDefinition[30];
            Array.Fill(fleets, new FleetDefinition());
            session.Progress.LevelCatalog = new LevelCatalog { levels = new[] { new LevelDefinition { fleets = fleets } } };
            session.Progress.Reset();
            player.Survival.ControlsLocked = false;
            try
            {
                SetX(0);
                Tick(.1f);
                Check(!Visible(), "Helper stays hidden away from edges");
                SetX(2.5f);
                player.Combat.SetCelebrationColor(EnemyPalette.Get(EnemyColor.Blue));
                Tick(.1f);
                Check(Visible() && Arrow().sprite.name == "arrow_0" && !Arrow().flipX &&
                    Arrow().color.a > 0 && Arrow().color.a < 1, "Right arrow fades in using supplied art");
                Color tint = Arrow().color;
                Check(tint == new Color(player.Combat.AccentColor.r, player.Combat.AccentColor.g, player.Combat.AccentColor.b, tint.a),
                    "Arrow uses the player accent color while fading in");
                float start = Arrow().transform.position.x;
                player.Combat.SetCelebrationColor(EnemyPalette.Get(EnemyColor.Red));
                Tick(.4f);
                Check(Arrow().color == player.Combat.AccentColor, "Visible arrow updates to the new accent color");
                Check(Arrow().transform.position.x > start && Arrow().color.a == 1, "Arrow moves outward and reaches full opacity");
                Tick(.4f);
                Check(Mathf.Abs(Arrow().transform.position.x - start) < .001f, "Arrow loops to its starting position");
                SetX(-2.5f);
                Tick(.1f);
                Check(Arrow().flipX && Arrow().transform.position.x < 0, "Left arrow points outward");
                player.Move(-1, .2f);
                Check(player.transform.position.x > 0 && !Visible(), "Actual wrap immediately hides the arrow");
                for (int i = 0; i < 25; i++)
                {
                    session.Progress.RegisterClear(1, true);
                    Tick(.3f);
                    Check(!Visible(), "Warp fleet and first 24 unused fleets suppress the reminder");
                }
                session.Progress.RegisterClear(1, true);
                Tick(.3f);
                Check(Visible(), "25 subsequent fleets reactivate the reminder");
                foreach (var screen in new[] { new Vector2(960, 540), new Vector2(390, 844), new Vector2(1179, 2556) })
                {
                    camera.aspect = screen.x / screen.y;
                    GameplayFraming.ForceIphoneNotchOffsetForTests = screen.y > screen.x;
                    framing.Refresh();
                    foreach (int side in new[] { -1, 1 })
                    {
                        SetX(side * 2.5f);
                        Tick(.79f);
                        var bounds = Arrow().bounds;
                        var min = camera.WorldToViewportPoint(bounds.min);
                        var max = camera.WorldToViewportPoint(bounds.max);
                        Check(min.x > 0 && min.y > 0 && max.x < 1 && max.y < .93f,
                            "Arrow stays within desktop and simulated phone safe framing");
                        Check(Mathf.Abs(bounds.center.x) + bounds.extents.x < PlayerMovement.HalfWidth,
                            "Arrow remains inside warp boundary");
                    }
                }
                session.Progress.Reset(RunProgress.FirstRegularLevel);
                Tick(.3f);
                Check(!Visible(), "Numbered levels never display tutorial arrow");
                session.Progress.Reset(RunProgress.SpecialLoopLevel);
                Tick(.3f);
                Check(!Visible(), "Special level never displays tutorial arrow");
                session.Progress.Reset();
                player.ResetForRun();
                Tick(.3f);
                Check(Visible(), "New tutorial run resets the reminder");
                player.Survival.ControlsLocked = true;
                Tick(.3f);
                Check(!Visible(), "Locked gameplay hides the helper");
            }
            finally
            {
                GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                camera.ResetAspect();
                EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            }
            Debug.Log("Edge warp helper checks passed.");
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
