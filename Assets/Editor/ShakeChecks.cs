using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class ShakeChecks
    {
        public static void Run()
        {
            using var fixture = new PaletteCheckSettings();
            CheckSamples();
            CheckRendering();
            Debug.Log("Shake checks passed: timing, ranges, curve, channel phase, event lifetime and render restoration.");
        }

        private static void CheckSamples()
        {
            var shake = new ShakeSettings { milliseconds = 500, xRange = .25f, yRange = .12f };
            Check(shake.SampleAt(.1) == Vector2.zero, "Disabled by default");
            shake.enabled = true;
            var random = JsonUtility.ToJson(Random.state);
            var from = shake.SampleAt(0);
            var to = shake.SampleAt(.5);
            Check(from != to && shake.SampleAt(.125) == Vector2.Lerp(from, to, shake.curve.Evaluate(.25f)),
                "Curve maps elapsed time between destinations");
            shake.curve = AnimationCurve.Linear(0, 0, 1, 1);
            Check(shake.SampleAt(.125) == Vector2.Lerp(from, to, .25f), "Linear travel");
            shake.curve = AnimationCurve.Linear(0, -2, 1, 3);
            foreach (int fps in new[] { 30, 60, 120 })
            for (int frame = 0; frame < fps * 4; frame++)
            {
                var point = shake.SampleAt((double)frame / fps);
                Check(Mathf.Abs(point.x) <= .25f && Mathf.Abs(point.y) <= .12f, "An overshooting curve stays in bounds");
            }
            Check(JsonUtility.ToJson(Random.state) == random, "Shake does not consume gameplay randomness");
            shake.curve = ShakeSettings.DefaultCurve;
            shake.milliseconds = 0;
            Check(shake.SampleAt(0) == Vector2.zero, "Zero milliseconds disables fixed timing");
            shake.timing = FlickerTiming.BPM;
            foreach (FlickerBeatLength length in System.Enum.GetValues(typeof(FlickerBeatLength)))
            {
                shake.beatLength = length;
                double beats = System.Math.Pow(2, (int)length - 2);
                Check(shake.SampleAt(40, 0) == from && shake.SampleAt(90, beats) == to &&
                    shake.SampleAt(0, beats * .5) == Vector2.Lerp(from, to, .5f), "Beat step " + length);
            }
            shake.xRange = 0;
            Check(shake.SampleAt(0, 0) == new Vector2(0, from.y), "Only vertical");
            shake.xRange = .25f;
            shake.yRange = 0;
            Check(shake.SampleAt(0, 0) == new Vector2(from.x, 0), "Only horizontal");
        }

        private static void CheckRendering()
        {
            var camera = new GameObject("Shake camera").AddComponent<Camera>();
            var previous = RenderTexture.active;
            var texture = RenderTexture.GetTemporary(96, 96, 16);
            var actor = new GameObject("Shake actor");
            var art = actor.AddComponent<CharacterVisuals>();
            var body = new GameObject("Shake artwork").AddComponent<SpriteRenderer>();
            body.transform.SetParent(actor.transform, false);
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 2, 2), Vector2.one * .5f, 2);
            body.sprite = sprite;
            art.Configure(body, body.transform);
            var hits = art.HitBounds;
            var trail = new GameObject("World line").AddComponent<LineRenderer>();
            trail.transform.SetParent(body.transform, false);
            trail.useWorldSpace = true;
            trail.positionCount = 2;
            trail.SetPosition(0, Vector3.left);
            trail.SetPosition(1, Vector3.right);
            var effect = actor.AddComponent<Shake>();
            var other = trail.gameObject.AddComponent<Shake>();
            Vector3 bodyDuring = default, pointDuring = default, childDuring = default;
            void Observe(Camera view)
            {
                if (view != camera) return;
                bodyDuring = body.transform.position;
                childDuring = trail.transform.position;
                pointDuring = trail.GetPosition(0);
            }
            try
            {
                camera.targetTexture = texture;
                camera.transform.position = Vector3.back * 5;
                camera.orthographic = true;
                Camera.onPreRender += Observe;
                effect.shakeChannel = other.shakeChannel = 1;
                art.Fired.AddListener(effect.BeginShake);
                art.AnimationFinished.AddListener(effect.EndShake);
                double now = Time.unscaledTimeAsDouble;
                Check(!effect.IsActive, "Waits for the trigger");
                effect.duration = 0;
                art.Fired.Invoke();
                other.continuous = true;
                effect.Tick(now + 3);
                other.Tick(now + 3);
                Check(effect.IsActive && other.IsActive && effect.Offset != Vector2.zero && effect.Offset == other.Offset,
                    "An event joins the same step as a continuous subscriber");
                for (int i = 0; i < 3; i++)
                {
                    var rest = body.transform.position = new Vector3(i * .1f, i * -.05f, 0);
                    camera.Render();
                    Check(bodyDuring == rest + (Vector3)effect.Offset && childDuring == bodyDuring &&
                        pointDuring == Vector3.left + (Vector3)other.Offset,
                        "Nested artwork and a world-space line move exactly once during rendering");
                    Check(actor.transform.position == Vector3.zero && body.transform.position == rest &&
                        trail.GetPosition(0) == Vector3.left && art.HitBounds == hits,
                        "Each render restores the latest animated pose and hit bounds");
                }
                art.OnAnimationFinished();
                Check(!effect.IsActive && other.IsActive, "Stopping an event leaves the continuous subscriber active");
                effect.ShakeFor(.2f);
                effect.Tick(now + .1);
                Check(effect.IsActive, "Timed shake starts");
                effect.Tick(now + .3);
                Check(!effect.IsActive && effect.Offset == Vector2.zero, "Timed shake expires");
                using var data = new SerializedObject(GamePalette.EditorSettings);
                var shared = data.FindProperty("channels").GetArrayElementAtIndex(0).FindPropertyRelative("shake");
                shared.FindPropertyRelative("enabled").boolValue = false;
                data.ApplyModifiedPropertiesWithoutUndo();
                other.Tick(now + .4);
                Check(!other.IsActive, "Disabled channel releases continuous motion");
                other.shakeChannel = 999;
                other.shake.yRange = 0;
                other.Tick(now + .5);
                Check(other.IsActive && other.Offset.y == 0, "Missing channel falls back to local settings");
                other.continuous = false;
                other.Tick(now + .6);
                camera.Render();
                Check(!other.IsActive && bodyDuring == body.transform.position && pointDuring == Vector3.left,
                    "Turning off continuous motion leaves no displacement");
            }
            finally
            {
                Camera.onPreRender -= Observe;
                effect.EndShake();
                other.continuous = false;
                other.EndShake();
                RenderTexture.active = previous;
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(camera.gameObject);
                RenderTexture.ReleaseTemporary(texture);
            }
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new System.Exception("Shake check failed: " + message);
        }
    }
}
