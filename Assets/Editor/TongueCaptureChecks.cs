using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    [InitializeOnLoad]
    public static class TongueCaptureChecks
    {
        private const string PlayPending = "CandyCruisers.TongueCaptureChecks";
        static TongueCaptureChecks() => EditorApplication.update += Poll;

        public static void RunInPlayMode()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            SessionState.SetBool(PlayPending, true);
            EditorApplication.EnterPlaymode();
        }

        private static void Poll()
        {
            if (!SessionState.GetBool(PlayPending, false) || !EditorApplication.isPlaying) return;
            SessionState.SetBool(PlayPending, false);
            try { Run(); EditorApplication.Exit(0); }
            catch (Exception error) { Debug.LogException(error); EditorApplication.Exit(1); }
        }

        public static void Run()
        {
            using var palette = new PaletteCheckSettings();
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120, .5f })
            foreach (bool lastEnemy in new[] { false, true })
                SpecialEnemyChecks.Fixture((grid, player, tongue) => CheckPull(grid, player, tongue, step, lastEnemy));
            SpecialEnemyChecks.Fixture(CheckMagic);
            foreach (float step in new[] { 1f / 30, 1f / 60, 1f / 120 })
                SpecialEnemyChecks.Fixture((grid, player, tongue) => CheckHeldPresentation(grid, player, tongue, step));
            SpecialEnemyChecks.Fixture(CheckPausedImpact);
            SpecialEnemyChecks.Fixture(CheckLiveSettings);
            Debug.Log("Tongue capture checks passed: direct target only, linked clears, push distance, return, pause, cancellation, last enemy, magic exclusion, single white flash, eased scale pulse and held presentation lifecycle.");
        }

        private static float Contact(EnemyGrid grid, PlayerMovement player, TongueShot tongue, GridEnemy target)
        {
            player.transform.position = new Vector3(target.transform.position.x, -4.6f, 0);
            Check(grid.Combat.FindMatchingHit(tongue.transform.position, 0, 14, target.Color,
                TongueShot.NormalHitRadius, out int id, out float length) && id == target.Id,
                "Fixture finds the intended direct enemy");
            return length;
        }

        private static void CheckPull(EnemyGrid grid, PlayerMovement player, TongueShot tongue, float step, bool lastEnemy)
        {
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            int id = target.Id;
            int linkedId = ProgressionChecks.Add(grid, EnemyColor.Red, 3, 2).Id;
            int otherId = lastEnemy ? 0 : ProgressionChecks.Add(grid, EnemyColor.Purple, 4, 0).Id;
            float contact = Contact(grid, player, tongue, target);
            int turns = 0, finishes = 0;
            float peak = 0;
            tongue.RetractionStarted += () => { turns++; peak = tongue.Length; };
            tongue.Finished += () => finishes++;
            Check(tongue.TryFire(EnemyColor.Red, 14), "Normal shot fires");
            tongue.Tick(contact / 14 + .000001f, grid);
            Check(grid.Model.Find(id) == null && grid.Model.Find(linkedId) == null &&
                (lastEnemy || grid.Model.Find(otherId) != null), "Linked enemies clear normally without clearing unrelated enemies");
            Check(tongue.PullingEnemy && !tongue.Retracting && turns == 0, "Only normal contact starts the push before return");
            var carried = tongue.PulledEnemy;
            var offset = carried != null ? carried.localPosition - Vector3.up * tongue.Length : Vector3.zero;
            if (Application.isPlaying)
            {
                Check(carried != null && tongue.GetComponentsInChildren<PresentationCue>().Length == 1,
                    "Exactly the directly contacted enemy is held");
                var previous = carried.position;
                float beforeX = player.transform.position.x;
                player.transform.position = new Vector3(PlayerMovement.Wrap(beforeX + 7), -4.6f, 0);
                Check(Mathf.Abs(carried.position.x - previous.x - player.transform.position.x + beforeX) < .001f,
                    "The carried enemy follows player movement and wrapping immediately");
            }
            float held = tongue.Length;
            tongue.Tick(0, grid); tongue.Tick(-1, grid); tongue.Draw();
            Check(tongue.Length == held, "Pause and redraw do not advance the captured target");
            tongue.Tick(.03f, grid);
            Check(Mathf.Abs(tongue.Length - contact - .125f) < .001f && !tongue.Retracting,
                "The enemy and tongue push another quarter unit over sixty milliseconds");
            for (int i = 0; tongue.Active && i < 1000; i++)
            {
                tongue.Tick(step, grid);
                if (carried != null && tongue.Active)
                {
                    float fraction = tongue.Retracting ? tongue.Length / peak : 1;
                    var line = tongue.GetComponent<LineRenderer>();
                    Check(Vector3.Distance(carried.localPosition, line.GetPosition(line.positionCount - 1) + offset * fraction) < .001f,
                        "The contacted body follows the endpoint through both phases");
                }
            }
            Check(!tongue.Active && !tongue.PullingEnemy && turns == 1 && finishes == 1 &&
                Mathf.Abs(peak - contact - .25f) < .001f, "Return starts at the pushed peak and completes even for the last enemy or a long frame");
            if (carried != null)
                Check(carried.parent == null && Vector3.Distance(carried.position, tongue.transform.position) < .001f,
                    "The contacted enemy is delivered to the mouth before its defeat effect resumes");

            target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            contact = Contact(grid, player, tongue, target);
            tongue.TryFire(EnemyColor.Red, 14);
            tongue.Tick(contact / 14 + .000001f, grid);
            Check(tongue.PullingEnemy, "A subsequent shot can capture again");
            tongue.Cancel();
            Check(!tongue.PullingEnemy && !tongue.Active && tongue.PulledEnemy == null, "Cancellation clears the held target");
            tongue.TryFire(EnemyColor.Red, 1);
            tongue.Tick(1);
            Check(!tongue.Active && !tongue.PullingEnemy, "A miss after cancellation has no captured target");
        }

        private static void CheckMagic(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            ProgressionChecks.Add(grid, EnemyColor.Red, 3, 2);
            float contact = Contact(grid, player, tongue, target);
            tongue.TryFire(EnemyColor.Red, 14, true);
            tongue.Tick(contact / 56 + .000001f, grid);
            Check(grid.Model.Count == 0 && tongue.Retracting && !tongue.PullingEnemy && tongue.PulledEnemy == null &&
                Mathf.Abs(tongue.Length - contact) < .001f, "Magic retains its existing clear and return with no push or attached enemy");
            tongue.Tick(1, grid);
        }

        private static void CheckHeldPresentation(EnemyGrid grid, PlayerMovement player, TongueShot tongue, float step)
        {
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            var pool = grid.gameObject.AddComponent<EnemyDeathBurstPool>();
            pool.Prepare(1);
            var cue = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, target.Visuals.Body, EnemyColor.Red, 1);
            try
            {
                cue.HoldForTongue();
                var burst = cue.GetComponentInChildren<EnemyDeathBurst>();
                Check(burst.transform.parent == cue.transform, "Held snapshots reuse the existing defeat effect and its pool lease");
                var snapshot = burst.transform.Find("Dying body").GetComponent<SpriteRenderer>();
                var originalScale = snapshot.transform.localScale;
                Check(snapshot.color == Color.white, "Contact flashes the directly held enemy white immediately");
                burst.Tick(0); burst.Tick(-1);
                Check(snapshot.color == Color.white && snapshot.transform.localScale == originalScale,
                    "Pause and negative ticks preserve the initial flash and scale");
                burst.Tick(EnemyDeathBurst.TonguePulseSeconds * .25f);
                Check(Vector3.Distance(snapshot.transform.localScale, originalScale * 1.1f) < .0001f &&
                    snapshot.color == Color.Lerp(Color.white, GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy), .5f),
                    "The first half eases up in scale as the single white flash fades");
                burst.Tick(EnemyDeathBurst.TonguePulseSeconds * .25f);
                Check(Vector3.Distance(snapshot.transform.localScale, originalScale * EnemyDeathBurst.TonguePulseScale) < .0001f &&
                    snapshot.color == GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy),
                    "The scale reaches its peak once and the flash returns to the enemy color");
                burst.Tick(EnemyDeathBurst.TonguePulseSeconds * .25f);
                Check(Vector3.Distance(snapshot.transform.localScale, originalScale * 1.1f) < .0001f,
                    "The second half eases back down symmetrically");
                for (float time = 0; time < .5f; time += step) burst.Tick(step);
                Check(snapshot.transform.localScale == originalScale && snapshot.color == GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy),
                    "The flash and scale pulse finish once without repeating while the enemy remains attached");
                cue.Tick(10); burst.Tick(10);
                Check(!cue.Finished && !burst.Finished && snapshot.enabled &&
                    !burst.GetComponentInChildren<TextMesh>(true).gameObject.activeSelf,
                    "The contacted body stays visible without aging or exploding while held");
                cue.transform.position = tongue.transform.position;
                cue.ReleaseFromTongue();
                Check(cue.transform.parent == null && !snapshot.enabled && !burst.Finished,
                    "Delivery starts the usual defeat effect at the mouth");
                burst.Tick(10); cue.Tick(10);
                Check(cue.Finished && pool.AvailableCount == 2, "Defeat completion returns the held effect to its original pool");
                var reused = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, target.Visuals.Body, EnemyColor.Red, 1);
                try
                {
                    reused.HoldForTongue();
                    var fresh = reused.GetComponentInChildren<EnemyDeathBurst>().transform.Find("Dying body").GetComponent<SpriteRenderer>();
                    Check(fresh.color == Color.white && fresh.transform.localScale == originalScale,
                        "Reusing the pooled effect starts one fresh flash and resets the pulse scale");
                    reused.Finish();
                }
                finally { UnityEngine.Object.DestroyImmediate(reused.gameObject); }
            }
            finally { UnityEngine.Object.DestroyImmediate(cue.gameObject); }
        }

        private static void CheckPausedImpact(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            var session = grid.gameObject.AddComponent<GameSession>();
            session.Configure(player);
            void Lifecycle(string name) => typeof(GameSession).GetMethod(name,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
            if (!Application.isPlaying) Lifecycle("OnEnable");
            PresentationCue cue = null;
            try
            {
                var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
                cue = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, target.Visuals.Body, EnemyColor.Red, 1);
                cue.HoldForTongue();
                var burst = cue.GetComponentInChildren<EnemyDeathBurst>();
                var snapshot = burst.transform.Find("Dying body").GetComponent<SpriteRenderer>();
                burst.Tick(.025f);
                session.Pause();
                Check(session.IsPaused, "The impact fixture pauses the real game session");
                var scale = snapshot.transform.localScale;
                var color = snapshot.color;
                burst.Tick(.05f);
                Check(snapshot.transform.localScale == scale && snapshot.color == color,
                    "Pausing freezes contact feedback even if the current frame still carries a positive delta");
                session.Resume();
                burst.Tick(.025f);
                Check(snapshot.transform.localScale.x > scale.x && snapshot.color != color,
                    "Resuming continues the interrupted flash and pulse");
                cue.Finish();
            }
            finally
            {
                if (session.IsPaused) session.Resume();
                if (cue != null) UnityEngine.Object.DestroyImmediate(cue.gameObject);
                if (!Application.isPlaying) Lifecycle("OnDisable");
            }
        }

        private static void Check(bool value, string message)
        { if (!value) throw new Exception("Tongue capture check failed: " + message); }

        private static void CheckLiveSettings(EnemyGrid grid, PlayerMovement player, TongueShot tongue)
        {
            var target = ProgressionChecks.Add(grid, EnemyColor.Red, 2, 2);
            var sourceRotation = target.Visuals.Body.transform.rotation;
            var cue = PresentationCue.Spawn(null, PresentationCue.Kind.Defeat, target.Visuals.Body, EnemyColor.Red, 1);
            try
            {
                cue.HoldForTongue();
                var burst = cue.GetComponentInChildren<EnemyDeathBurst>();
                var body = burst.transform.Find("Dying body").GetComponent<SpriteRenderer>();
                var sourceScale = body.transform.localScale;
                var firstRotation = body.transform.localRotation;
                float Angle() => Mathf.DeltaAngle(sourceRotation.eulerAngles.z, body.transform.localEulerAngles.z);
                Check(Mathf.Abs(Angle()) <= 150, "Contact chooses a rotation inside minus to plus 150 degrees");
                var settings = grid.ContactFeedback;
                settings.rotationDegrees = 0;
                burst.Tick(0);
                Check(Quaternion.Angle(body.transform.localRotation, sourceRotation) < .001f,
                    "Editing the rotation range updates the current contact pose");
                settings.rotationDegrees = 150;
                burst.Tick(0);
                Check(Quaternion.Angle(body.transform.localRotation, firstRotation) < .001f,
                    "Changing a value does not reroll the current enemy's random angle");
                settings.pulseSeconds = .8f;
                settings.peakScale = 1.8f;
                settings.flashSeconds = .6f;
                burst.Tick(.4f);
                Check(Vector3.Distance(body.transform.localScale, sourceScale * 1.8f) < .0001f &&
                    body.color != GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy),
                    "Live duration and scale values control the same captured body");
                settings.peakScale = 1.4f;
                settings.flashSeconds = .2f;
                burst.Tick(0);
                Check(Vector3.Distance(body.transform.localScale, sourceScale * 1.4f) < .0001f &&
                    body.color == GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy), "Live edits redraw without advancing time");
                settings.pulseSeconds = .4f;
                settings.flashSeconds = 2;
                burst.Tick(1);
                Check(body.transform.localScale == sourceScale && body.color != GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy),
                    "A long flash keeps its own clock after the scale pulse has ended");
                burst.Tick(1);
                Check(body.color == GamePalette.Get(EnemyColor.Red, PaletteCategory.Enemy), "An edited long flash still completes");
                bool clockwise = false, counterclockwise = false;
                var random = UnityEngine.Random.state;
                for (int i = 0; i < 64; i++)
                {
                    burst.HoldForTongue();
                    Check(Mathf.Abs(Angle()) <= 150.001f, "Every contact rotation remains in range");
                    clockwise |= Angle() > 0;
                    counterclockwise |= Angle() < 0;
                }
                Check(clockwise && counterclockwise && UnityEngine.Random.state.Equals(random),
                    "New contacts vary in both directions without advancing gameplay randomness");
                burst.ReleaseFromTongue();
                Check(Quaternion.Angle(body.transform.localRotation, sourceRotation) < .001f,
                    "Delivery resets the contact rotation before the effect is reused");
                cue.Finish();
            }
            finally { UnityEngine.Object.DestroyImmediate(cue.gameObject); }
        }
    }
}
