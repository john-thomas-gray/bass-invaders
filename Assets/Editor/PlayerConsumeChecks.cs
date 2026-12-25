using System;
using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayerConsumeChecks
    {
        public static void Run()
        {
            using var palette = new PaletteCheckSettings();
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
                SpecialEnemyChecks.Fixture((grid, player, tongue) => CheckArrival(grid, player, tongue, step));
            SpecialEnemyChecks.Fixture(CheckPause);
            Debug.Log("Player consume checks passed: real delivery, white flash, 130 percent scale, queued next color, stable hitboxes and feet, pause, reset, cancellation and magic exclusion.");
        }

        private static void CheckArrival(EnemyGrid grid, PlayerMovement player, TongueShot tongue, float step)
        {
            VisualUpgrade.Upgrade(player.gameObject);
            var art = CharacterVisuals.Ensure(player.gameObject);
            GameplayUpgrade.AddBumbusArtwork(art.Body, PlayerArtwork.Style.Bumbus32).Apply(PlayerArtwork.Style.Bumbus32);
            player.Configure(grid, tongue, art.Body);
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            ProgressionChecks.Add(grid, EnemyColor.Red, 4, 2);
            ProgressionChecks.Add(grid, EnemyColor.Blue, 0, 0);
            player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
            var bounds = player.HitBounds;
            var foot = art.Body.transform.TransformPoint(new Vector3(0, art.Body.sprite.bounds.min.y));
            int arrivals = 0;
            tongue.EnemyDelivered += () => arrivals++;
            tongue.TryFire(EnemyColor.Red, 10);
            for (int i = 0; tongue.Active && i < 1000; i++) tongue.Tick(step, grid);
            var consume = player.GetComponent<PlayerConsumeAnimation>();
            Check(arrivals == 1 && consume.Active && consume.Flashing && art.Body.color == Color.white,
                "A delivered enemy starts one white arrival flash: arrivals=" + arrivals + ", active=" + consume.Active +
                ", flashing=" + consume.Flashing + ", tint=" + art.Body.color);
            Check(player.Combat.Colors.ReadyColor == EnemyColor.Blue, "The queued next color is committed without another roll");
            consume.Tick(PlayerConsumeAnimation.DefaultPulseSeconds * .3f);
            Check(Mathf.Abs(consume.Scale - 1.3f) < .0001f && art.Body.color == Color.white,
                "The player reaches 130 percent scale during the white flash");
            Check(player.HitBounds == bounds && Vector3.Distance(foot,
                art.Body.transform.TransformPoint(new Vector3(0, art.Body.sprite.bounds.min.y))) < .0001f,
                "The pulse keeps the feet anchored and the gameplay hitbox unchanged");
            consume.Tick(PlayerConsumeAnimation.DefaultFlashSeconds - PlayerConsumeAnimation.DefaultPulseSeconds * .3f + .001f);
            Check(!consume.Flashing && art.Body.color == GamePalette.Get(EnemyColor.Blue, PaletteCategory.Player),
                "After the flash, the renderer reveals the queued next color");
            consume.Tick(1);
            Check(!consume.Active && consume.Scale == 1 && player.HitBounds == bounds, "The arrival pulse eases back to rest");
            tongue.TryFire(EnemyColor.Red, 10);
            for (int i = 0; !tongue.PullingEnemy && tongue.Active && i < 1000; i++) tongue.Tick(step, grid);
            tongue.Cancel();
            Check(arrivals == 1 && !consume.Active, "Canceling a caught enemy does not play a false arrival");
            tongue.TryFire(EnemyColor.Blue, 10, true);
            for (int i = 0; tongue.Active && i < 1000; i++) tongue.Tick(step, grid);
            Check(arrivals == 1 && !consume.Active, "Magic shots retain their existing return behavior");
            consume.Begin(); consume.Tick(.05f);
            player.ResetForRun();
            Check(!consume.Active && consume.Scale == 1, "Restart clears the arrival effect");
        }

        private static void CheckPause(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            var session = grid.gameObject.AddComponent<GameSession>();
            session.Configure(player);
            void Lifecycle(string name) => typeof(GameSession).GetMethod(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
            if (!Application.isPlaying) Lifecycle("OnEnable");
            var consume = player.GetComponent<PlayerConsumeAnimation>();
            try
            {
                consume.Begin(); consume.Tick(.03f);
                session.Pause();
                float scale = consume.Scale;
                consume.Tick(.5f);
                Check(session.IsPaused && consume.Scale == scale && consume.Flashing, "Pause freezes the player arrival effect immediately");
                session.Resume(); consume.Tick(1);
                Check(!consume.Active && consume.Scale == 1, "The arrival effect finishes after resuming");
            }
            finally
            {
                if (session.IsPaused) session.Resume();
                if (!Application.isPlaying) Lifecycle("OnDisable");
            }
        }

        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Player consume check failed: " + message); }
    }
}
