using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class GameplayFramingChecks
    {
        [MenuItem("Candy Cruisers/Run Framing Checks")]
        public static void Run()
        {
            EditorSceneManager.OpenScene(GameplaySetup.ScenePath);
            CheckIphoneNotchOffset();
            CheckMissingBackground();
            CheckScreenShake();
            Debug.Log("Gameplay framing checks passed: single camera refresh, missing background, iPhone safe-area clearance, desktop framing, screenshake and unchanged gameplay geometry.");
        }

        internal static void CheckScreenShake()
        {
            var icons = new PlayerLifeIcons();
            try
            {
                Check(ScreenShake.ForLifeLoss(icons, .06f, .2f) == Vector3.zero, "An idle player produces no shake");
                Check(ScreenShake.Sample(.05f, 0, .2f) == Vector3.zero, "Zero strength disables shake");
                Check(ScreenShake.Sample(0, .06f, 0) == Vector3.zero, "Zero duration disables shake");
                Check(ScreenShake.Sample(.2f, .06f, .2f) == Vector3.zero, "Shake ends at its configured duration");

                foreach (var (strength, duration) in new[] { (.06f, .2f), (1.06f, .19f) })
                foreach (int rate in new[] { 30, 60, 120 })
                {
                    icons.BeginLoss(0, false);
                    string context = $"at {rate} frames per second with strength {strength} and duration {duration}";
                    bool movedLeft = false, movedRight = false, movedVertically = false;
                    float peak = 0;
                    for (int frame = 0; frame < rate / 2; frame++)
                    {
                        icons.Tick(1f / rate);
                        var offset = ScreenShake.ForLifeLoss(icons, strength, duration);
                        float elapsed = icons.Age - PlayerDeathBurst.ShatterSeconds;
                        if (elapsed < 0 || elapsed >= duration)
                            Check(offset == Vector3.zero, $"Shake stays within the shatter window {context}, age {icons.Age}");

                        movedLeft |= offset.x < -.001f;
                        movedRight |= offset.x > .001f;
                        movedVertically |= Mathf.Abs(offset.y) > .001f;
                        peak = Mathf.Max(peak, Mathf.Abs(offset.x));
                        Check(Mathf.Abs(offset.x) <= strength + .0001f &&
                            Mathf.Abs(offset.y) <= strength * .5f + .0001f && offset.z == 0,
                            $"Shake stays within its movement limits {context}, offset {offset}");
                    }
                    Check(movedLeft && movedRight && movedVertically, $"Shake oscillates horizontally and moves vertically {context}");
                    Check(Mathf.Approximately(peak, strength), $"Shake reaches full impact {context}, peak {peak}");
                    Check(icons.Active && ScreenShake.ForLifeLoss(icons, strength, duration) == Vector3.zero,
                        $"Shake settles before the life-loss animation finishes {context}");
                }
            }
            finally { icons.Dispose(); }
        }

        private static void CheckLateUpdate(GameplayFraming framing)
        {
            int before = framing.CameraRefreshCount;
            framing.SendMessage("LateUpdate");
            Check(framing.CameraRefreshCount == before + 1, "LateUpdate refreshes the camera exactly once");
        }

        private static void CheckMissingBackground()
        {
            var root = new GameObject("Camera without background artwork");
            try
            {
                root.SetActive(false);
                var camera = root.AddComponent<Camera>();
                camera.orthographic = true;
                var framing = root.AddComponent<GameplayFraming>();
                framing.SetSession(root.AddComponent<GameSession>());
                root.SetActive(true);
                framing.Background.SolidBlackBackground = false;
                camera.aspect = .4f;
                CheckLateUpdate(framing);
                Check(Mathf.Approximately(camera.orthographicSize, 8f), "Camera resizes without a background renderer");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        private static void CheckIphoneNotchOffset()
        {
            var camera = Camera.main;
            var framing = camera.GetComponent<GameplayFraming>();
            var border = GameObject.Find("Playfield Border").GetComponent<LineRenderer>();
            var player = GameObject.Find("Player").GetComponent<PlayerMovement>();
            Vector3 originalCameraPosition = camera.transform.position;
            Vector3 originalPlayerPosition = player.transform.position;
            var previousTarget = camera.targetTexture;
            var previousActive = RenderTexture.active;
            RenderTexture target = null;
            Texture2D pixels = null;
            try
            {
                target = new RenderTexture(1206, 2622, 24);
                pixels = new Texture2D(1206, 2622, TextureFormat.RGB24, false);
                camera.targetTexture = target;
                camera.aspect = 1206f / 2622f;
                GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                framing.Refresh();
                float centeredTop = camera.WorldToViewportPoint(border.transform.TransformPoint(border.GetPosition(2))).y;

                foreach (var screen in new[] { new Vector3(390, 844, .055f), new Vector3(1179, 2556, .07f),
                    new Vector3(1206, 2622, .07f) })
                {
                    camera.aspect = screen.x / screen.y;
                    GameplayFraming.ForceIphoneNotchOffsetForTests = true;
                    GameplayFraming.SimulatedIphoneTopInsetRatioForTests = screen.z;
                    CheckLateUpdate(framing);
                    float safeTop = 1 - screen.z;
                    float outerTop = camera.WorldToViewportPoint(new Vector3(0,
                        PlayfieldFrame.OuterTopY + PlayfieldFrame.OutlineLineWidth / 2)).y;
                    float bottom = camera.WorldToViewportPoint(new Vector3(0, -PlayfieldFrame.OuterTopY)).y;
                    Check(outerTop < safeTop && (safeTop - outerTop) * 2 * camera.orthographicSize >=
                        PlayfieldFrame.BoundaryLineWidth - .0001f, "Entire outer rim clears the notch with a border-width margin");
                    Check(bottom > .1f, "Lower rim leaves room above the phone home indicator");
                    var position = camera.transform.position;
                    framing.Refresh();
                    Check(Vector3.Distance(position, camera.transform.position) < .0001f,
                        "Repeated framing does not accumulate camera drift");
                    Check(player.transform.position == originalPlayerPosition, "Safe-area framing does not move the player object");
                }

                Directory.CreateDirectory("TestResults");
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1206, 2622), 0, 0);
                pixels.Apply();
                File.WriteAllBytes("TestResults/iphone-notch-framing.png", pixels.EncodeToPNG());
                GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                framing.Refresh();
                Check(Mathf.Abs(camera.WorldToViewportPoint(border.transform.TransformPoint(border.GetPosition(2))).y - centeredTop) < .001f,
                    "Desktop framing returns to its original centered position");
                GameplayFraming.ForceIphoneNotchOffsetForTests = true;
                foreach (var screen in new[] { new Vector3(750, 1334, 0), new Vector3(844, 390, .055f) })
                {
                    camera.aspect = screen.x / screen.y;
                    GameplayFraming.SimulatedIphoneTopInsetRatioForTests = screen.z;
                    framing.Refresh();
                    Check(Mathf.Abs(framing.PlayfieldViewportLiftForIphoneNotch()) < .001f,
                        "Non-notched and landscape displays keep their existing framing");
                }
            }
            finally
            {
                GameplayFraming.ForceIphoneNotchOffsetForTests = false;
                GameplayFraming.SimulatedIphoneTopInsetRatioForTests = GameplayFraming.IphoneNotchDefaultTopInsetRatio;
                camera.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                if (pixels != null) UnityEngine.Object.DestroyImmediate(pixels);
                if (target != null)
                {
                    target.Release();
                    UnityEngine.Object.DestroyImmediate(target);
                }
                camera.ResetAspect();
                camera.transform.position = originalCameraPosition;
                player.transform.position = originalPlayerPosition;
                framing.Refresh();
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Gameplay framing check failed: " + message);
        }
    }
}
