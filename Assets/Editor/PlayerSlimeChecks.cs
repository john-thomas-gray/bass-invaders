using System;
using System.Linq;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class PlayerSlimeChecks
    {
        public static void Run()
        {
            CheckSavedArtwork();
            CheckMissileGaze(PlayerArtwork.Style.Bumbus16, .04f);
            CheckMissileGaze(PlayerArtwork.Style.Bumbus32, .04f);
            foreach (float lean in new[] { -24f, -18, 0, 18, 24 })
                Check(PlayerSlimeVisual.JellyOffset(0, lean) == 0, "Bottom row is pinned at every lean");
            Check(PlayerSlimeVisual.JellyOffset(1, 18) < PlayerSlimeVisual.JellyOffset(.5f, 18),
                "Upper body bends farther opposite motion than the lower body");
            CheckBody(PlayerArtwork.Style.Bumbus16, 16, 12, 156);
            CheckBody(PlayerArtwork.Style.Bumbus32, 32, 23, 616);
            Debug.Log("Player slime checks passed: both Bumbus sprites, original dome, missile gaze, neutral life copies, pinned base, deformation, stable hitboxes, grounded beat and settling.");
        }

        private static void CheckBody(PlayerArtwork.Style style, int width, int height, int solidPixels)
        {
            SpecialEnemyChecks.Fixture((grid, player, tongue) =>
            {
                VisualUpgrade.Upgrade(player.gameObject);
                var art = CharacterVisuals.Ensure(player.gameObject);
                var artwork = GameplayUpgrade.AddBumbusArtwork(art.Body, style);
                var source = art.Body.sprite.texture;
                var hitBounds = art.HitBounds;
                var rootRotation = art.Root.rotation;
                var slime = player.gameObject.AddComponent<PlayerSlimeVisual>();
                slime.Configure(art);
                var texture = art.Body.sprite.texture;
                var baseline = texture.GetPixels32();
                Check(texture != source && texture.width == width && texture.height == height &&
                    texture.filterMode == FilterMode.Point && baseline.SequenceEqual(source.GetPixels32()) &&
                    baseline.Count(pixel => pixel.a == 255) == solidPixels,
                    "Bumbus uses the unaltered pixel silhouette at rest");
                var copy = new LifeSlimeArtwork(); copy.Bind(art);
                CheckFace(copy, style == PlayerArtwork.Style.Bumbus16);
                var stationary = copy.BodyTexture(0);
                Check(stationary != texture && stationary.GetPixels32().SequenceEqual(baseline),
                    "The miniature starts from the same artwork with its own texture");
                var sprites = art.Root.GetComponentsInChildren<SpriteRenderer>(true);
                Check(copy.PartCount == sprites.Length, "Life copies include every original sprite piece");
                for (int i = 0; i < copy.PartCount; i++)
                    Check(Array.Exists(sprites, part => part.sprite == copy.PartSprite(i)),
                        "Life copies use original sprites rather than separately drawn eyes");
                var neutralBounds = copy.Bounds;
                float floor = art.Body.bounds.min.y;
                for (int step = 0; step < 20; step++) slime.TickMotion(.12f, .02f);
                var deformed = texture.GetPixels32();
                bool changed = false;
                for (int pixel = 0; pixel < baseline.Length; pixel++)
                {
                    if (pixel < texture.width) Check(baseline[pixel].Equals(deformed[pixel]), "Base pixels never move");
                    else changed |= !baseline[pixel].Equals(deformed[pixel]);
                }
                Check(changed && art.Root.rotation == rootRotation && art.HitBounds == hitBounds,
                    "Jelly bends without rotating the whole body or changing collision bounds");
                Check(stationary.GetPixels32().SequenceEqual(baseline) && source.GetPixels32().SequenceEqual(baseline),
                    "Player deformation cannot mutate independent icon pixels or the source sprite");
                foreach (float lean in new[] { -24f, 24f })
                {
                    var bent = copy.BodyTexture(lean).GetPixels32();
                    Check(bent.Count(pixel => pixel.a == 255) == solidPixels && !bent.SequenceEqual(baseline),
                        "The whole silhouette stays in frame at maximum lean");
                }
                Check(texture.GetPixels32().SequenceEqual(deformed), "Life animation cannot mutate the live player");
                var movingCopy = new LifeSlimeArtwork(); movingCopy.Bind(art);
                Check(Vector2.Distance(movingCopy.Bounds.size, neutralBounds.size) < .0001f,
                    "Life proportions ignore the live player's current jelly lean");
                for (int i = 0; i < copy.PartCount; i++)
                    Check(Vector2.Distance(copy.PartRect(i).position, movingCopy.PartRect(i).position) < .0001f,
                        "Copied eyes retain their neutral positions while the player moves");
                var fitted = copy.Fit(new Rect(0, 0, 25, 18));
                Check(Mathf.Abs(fitted.width / fitted.height - neutralBounds.width / neutralBounds.height) < .0001f,
                    "Miniatures retain the player's exact proportions at small sizes");
                copy.Dispose(); movingCopy.Dispose();
                art.RefreshBeat(.5f, true);
                Check(Mathf.Abs(art.Body.bounds.min.y - floor) < .0001f,
                    "Even peak beat growth keeps the base on the ground");
                var neutralSize = art.Body.bounds.size;
                foreach (float scale in new[] { .84f, 1.13f, 1f })
                {
                    art.SetJumpStretch(scale);
                    Check(Mathf.Abs(art.Body.bounds.size.y - neutralSize.y * scale) < .0001f &&
                        Mathf.Abs(art.Body.bounds.min.y - floor) < .0001f && art.HitBounds == hitBounds,
                        "Jump squash and stretch affects art from its feet, never collision bounds");
                }
                for (int step = 0; step < 300; step++) slime.TickMotion(0, .02f);
                art.BeginLanding(); art.TickLanding(CharacterVisuals.LandingSeconds * .2f);
                Check(art.LandingActive && art.Body.bounds.size.y < neutralSize.y * .8f &&
                    Mathf.Abs(art.Body.bounds.min.y - floor) < .0001f && art.HitBounds == hitBounds,
                    "Landing compresses from the feet without changing collision bounds");
                var pausedSize = art.Body.bounds.size;
                art.TickLanding(0); art.TickLanding(-1);
                Check(art.Body.bounds.size == pausedSize, "Pause and negative ticks preserve landing pose");
                art.SetJumpStretch(1);
                Check(art.Body.bounds.size == pausedSize, "Ordinary movement presentation cannot overwrite landing squash");
                art.TickLanding(CharacterVisuals.LandingSeconds * .5f);
                Check(art.Body.bounds.size.y > neutralSize.y * 1.09f, "Landing rebounds into a short vertical stretch");
                art.TickLanding(1);
                Check(!art.LandingActive && Vector3.Distance(art.Body.bounds.size, neutralSize) < .0001f,
                    "Landing settles exactly back to neutral even after a long frame");
                art.BeginLanding(); art.TickLanding(.05f); player.ResetForRun();
                Check(!art.LandingActive && Vector3.Distance(art.Body.bounds.size, neutralSize) < .0001f,
                    "Restart cancels any unfinished landing deformation");
                var settled = texture.GetPixels32();
                for (int pixel = 0; pixel < baseline.Length; pixel++)
                    Check(Mathf.Abs(baseline[pixel].a - settled[pixel].a) <= 1, "Jelly settles back to its resting silhouette");

                copy.Bind(art);
                artwork.Apply(PlayerArtwork.Style.Original);
                copy.Bind(art);
                var dome = copy.BodyTexture(0);
                Check(dome.width == 128 && dome.filterMode == FilterMode.Bilinear &&
                    dome.GetPixel(64, 0).a == 1 && dome.GetPixel(0, 127).a == 0 &&
                    // The original eye whites protrude .035 above the .46-high dome.
                    Vector2.Distance(copy.Bounds.size, new Vector2(.64f, .495f)) < .0001f &&
                    Mathf.Abs(art.Body.bounds.min.y - floor) < .0001f && art.HitBounds == hitBounds,
                    "The original smooth dome and spare return at the same floor with unchanged bounds");
                artwork.Apply(style);
                copy.Bind(art);
                Check(art.Body.sprite.texture == texture && copy.BodyTexture(0).GetPixels32().SequenceEqual(baseline),
                    "Switching back restores the original pixels on the reused player and its spare");
                copy.Dispose();
            });
        }

        private static void CheckSavedArtwork()
        {
            var art = GameObject.Find("Player").GetComponent<CharacterVisuals>();
            var options = art.GetComponent<PlayerArtwork>();
            Check(options != null && options.Bumbus16.Body != null && options.Bumbus32.Body != null && options.Original != null &&
                Vector2.Distance(art.HitBounds.size, new Vector2(.64f, .46f)) < .0001f,
                "The gameplay scene includes all three players with the original collision bounds");
            bool small = art.Body.sprite.name == "Bumbus16Body";
            if (Application.isPlaying && art.Body.sprite.name == "Original") return;
            Check(small && art.Body.sprite.pixelsPerUnit == 25 || Application.isPlaying &&
                art.Body.sprite.name == "BumbusBody" && art.Body.sprite.pixelsPerUnit == 50,
                "The scene defaults to Bumbus 16, with Bumbus 32 available at the same world size");
            var copy = new LifeSlimeArtwork();
            copy.Bind(art);
            var rect = copy.FromHitRect(new Rect(0, 0, 64, 46));
            // Both versions' eyes extend .04 world units above their bodies.
            Check(Vector2.Distance(rect.size, new Vector2(64, small ? 52 : 50)) < .001f && Mathf.Abs(rect.yMax - 46) < .001f,
                "The life handoff preserves square pixels and the original floor");
            CheckFace(copy, small);
            copy.Dispose();
        }

        private static void CheckFace(LifeSlimeArtwork copy, bool small)
        {
            foreach (int side in new[] { -1, 1 })
            {
                bool At(string name, float x, float y, float size) => Enumerable.Range(0, copy.PartCount).Any(i =>
                    copy.PartSprite(i).name == name && Vector2.Distance(copy.PartRect(i).center, new Vector2(side * x, y)) < .0001f &&
                    Vector2.Distance(copy.PartRect(i).size, Vector2.one * size) < .0001f);
                Check(small ? At("Bumbus16Eye", .16f, .17f, .24f) && At("Bumbus16Pupil", .16f, .21f, .08f) :
                    At("BumbusEye", .18f, .17f, .20f) && At("BumbusPupil", .18f, .21f, .08f),
                    "The eye and pupil layers retain their authored pixel positions");
            }
        }

        private static void CheckMissileGaze(PlayerArtwork.Style style, float travel)
        {
            var existing = UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None);
            var enabled = existing.Select(missile => missile.enabled).ToArray();
            foreach (var missile in existing) missile.enabled = false;
            try
            {
                SpecialEnemyChecks.Fixture((grid, player, tongue) =>
                {
                    VisualUpgrade.Upgrade(player.gameObject);
                    var art = CharacterVisuals.Ensure(player.gameObject);
                    GameplayUpgrade.AddBumbusArtwork(art.Body, style);
                    var slime = player.gameObject.AddComponent<PlayerSlimeVisual>(); slime.Configure(art);
                    var pupils = art.Root.GetComponentsInChildren<SpriteRenderer>().Where(part => part.name == "Pupil").ToArray();
                    var eyes = art.Root.GetComponentsInChildren<SpriteRenderer>().Where(part => part.name == "Eye").ToArray();
                    var eyeCenter = (eyes[0].transform.position + eyes[1].transform.position) / 2;
                    var neutral = pupils.Select(part => part.transform.localPosition).ToArray();
                    var eyePositions = eyes.Select(part => part.transform.localPosition).ToArray();
                    Check(neutral.All(p => Mathf.Abs(p.y - .21f) < .0001f &&
                        Mathf.Abs(Mathf.Abs(p.x) - (style == PlayerArtwork.Style.Bumbus16 ? .16f : .18f)) < .0001f),
                        "The live resting gaze matches the authored pupils");
                    var bounds = art.HitBounds;
                    var neutralCopy = new LifeSlimeArtwork(); neutralCopy.Bind(art);
                    var near = new GameObject("Near missile", typeof(EnemyMissile)).GetComponent<EnemyMissile>();
                    var far = new GameObject("Far missile", typeof(EnemyMissile)).GetComponent<EnemyMissile>();
                    near.transform.position = eyeCenter + Vector3.right;
                    far.transform.position = player.transform.position + Vector3.left * 3;
                    slime.TickGaze(.02f);
                    Check(slime.GazeTarget == near && pupils.All(part => part.transform.localPosition.x >
                        neutral[Array.IndexOf(pupils, part)].x && part.transform.localPosition.x < neutral[Array.IndexOf(pupils, part)].x + travel),
                        "Both pupils begin easing toward the nearest missile without snapping");
                    var first = pupils[0].transform.localPosition;
                    slime.TickGaze(0); slime.TickGaze(-1);
                    Check(pupils[0].transform.localPosition == first, "Paused and negative time leave the gaze fixed");
                    slime.TickGaze(1);
                    Check(Mathf.Abs(pupils[0].transform.localPosition.x - neutral[0].x - travel) < .0001f &&
                        eyes.Select(part => part.transform.localPosition).SequenceEqual(eyePositions) && art.HitBounds == bounds,
                        "Gaze settles within the eye without moving the eye whites or collision bounds");
                    far.transform.position = player.transform.position + Vector3.left * .5f;
                    slime.TickGaze(.02f);
                    Check(slime.GazeTarget == far && pupils[0].transform.localPosition.x > neutral[0].x,
                        "A closer missile changes the target immediately but not the pupil position abruptly");
                    slime.TickGaze(.5f);
                    Check(pupils[0].transform.localPosition.x < neutral[0].x, "Pupils continue smoothly toward the new side");
                    slime.TickMotion(.12f, .02f);
                    var lookingCopy = new LifeSlimeArtwork(); lookingCopy.Bind(art);
                    for (int i = 0; i < neutralCopy.PartCount; i++)
                        Check(Vector2.Distance(neutralCopy.PartRect(i).position, lookingCopy.PartRect(i).position) < .0001f,
                            "Spare-life artwork never inherits the live player's gaze or jelly deformation");
                    neutralCopy.Dispose(); lookingCopy.Dispose();
                    far.enabled = false; slime.TickGaze(.02f);
                    Check(slime.GazeTarget == near, "Disabled missiles are not gaze targets");
                    far.enabled = true; far.gameObject.SetActive(false); slime.TickGaze(.02f);
                    Check(slime.GazeTarget == near, "Inactive missiles are not gaze targets");
                    UnityEngine.Object.DestroyImmediate(near.gameObject);
                    slime.TickGaze(.02f);
                    Check(slime.GazeTarget == null, "Destroying the last active missile clears the target safely");
                    for (int i = 0; i < 300; i++) slime.TickMotion(0, .02f);
                    slime.TickGaze(2);
                    Check(pupils.Select((part, i) => Vector3.Distance(part.transform.localPosition, neutral[i])).All(distance => distance < .0001f),
                        "No missiles returns the eyes smoothly to their authored resting gaze");
                    far.gameObject.SetActive(true); far.transform.position = player.transform.position + Vector3.right;
                    slime.TickGaze(.1f);
                    var coarse = pupils[0].transform.localPosition;
                    far.gameObject.SetActive(false); slime.TickGaze(2); far.gameObject.SetActive(true);
                    for (int i = 0; i < 10; i++) slime.TickGaze(.01f);
                    Check(Vector3.Distance(pupils[0].transform.localPosition, coarse) < .0001f,
                        "Gaze smoothing agrees across large and small frames");
                    eyeCenter = (eyes[0].transform.position + eyes[1].transform.position) / 2;
                    far.transform.position = eyeCenter + Vector3.up * .5f;
                    slime.TickGaze(1);
                    var upward = pupils[0].transform.localPosition;
                    far.transform.position = eyeCenter + Vector3.down * .08f;
                    Check(far.transform.position.y > player.transform.position.y,
                        "Downward regression target lies below the eyes but above the body origin");
                    slime.TickGaze(.02f);
                    Check(pupils[0].transform.localPosition.y < upward.y &&
                        pupils[0].transform.localPosition.y > eyePositions[0].y,
                        "An upward-to-downward gaze eases through the eye instead of snapping");
                    slime.TickGaze(1);
                    Check(pupils.All(part => part.transform.position.y < eyeCenter.y),
                        "Missiles below eye level move both pupils into the lower halves of the eyes");
                    for (int angle = 0; angle < 360; angle += 45)
                    {
                        var direction = new Vector3(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad), 0);
                        far.transform.position = eyeCenter + direction * .5f;
                        slime.TickGaze(1);
                        for (int i = 0; i < pupils.Length; i++)
                        {
                            var offset = pupils[i].transform.localPosition - (neutral[i] - Vector3.up * travel);
                            Check(Vector3.Angle(offset, direction) < .1f && Mathf.Abs(offset.magnitude - travel) < .0001f &&
                                eyes[i].bounds.Contains(pupils[i].bounds.min) && eyes[i].bounds.Contains(pupils[i].bounds.max),
                                "Pupils track the entire 360-degree circle within the eye boundary");
                        }
                    }
                    var remaining = new GameObject("In-field gaze fallback", typeof(EnemyMissile)).GetComponent<EnemyMissile>();
                    foreach (var outward in new[] { Vector3.left, Vector3.right, Vector3.up, Vector3.down })
                    {
                        var edge = outward * (outward.x != 0 ? PlayerMovement.HalfWidth : 5.5f);
                        player.transform.position = edge - outward * .2f;
                        remaining.transform.position = edge - outward * 1.5f;
                        remaining.gameObject.SetActive(true);
                        far.transform.position = edge;
                        slime.TickGaze(.02f);
                        Check(slime.GazeTarget == far, "A missile on the playfield boundary remains a gaze target");
                        far.transform.position = edge + outward * .05f;
                        slime.TickGaze(.02f);
                        Check(slime.GazeTarget == remaining && far.isActiveAndEnabled && !far.Finished,
                            "Crossing any rim drops the closer current target while the off-field missile awaits cleanup");
                        remaining.gameObject.SetActive(false);
                        slime.TickGaze(.02f);
                        Check(slime.GazeTarget == null, "A still-active off-field missile cannot be selected again");
                        slime.TickGaze(2);
                        Check(pupils.Select((part, i) => Vector3.Distance(part.transform.localPosition, neutral[i])).All(distance => distance < .0001f),
                            "With no in-field missiles the pupils return to their resting gaze");
                        far.transform.position = edge - outward * .05f;
                        slime.TickGaze(.02f);
                        Check(slime.GazeTarget == far, "A missile inside the rim becomes eligible again");
                    }
                });
            }
            finally
            {
                for (int i = 0; i < existing.Length; i++)
                    if (existing[i] != null) existing[i].enabled = enabled[i];
            }
        }
        private static void Check(bool condition, string message)
        { if (!condition) throw new Exception("Player slime check failed: " + message); }
    }
}
