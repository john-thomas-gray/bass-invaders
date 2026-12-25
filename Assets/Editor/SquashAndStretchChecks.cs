using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    internal static class SquashAndStretchChecks
    {
        public static void Run()
        {
            using var palette = new PaletteCheckSettings();
            CheckTiming();
            var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 2, 2), Vector2.one * .5f, 2);
            try
            {
                CheckCharacter(sprite);
                CheckRenderedSprite(sprite);
            }
            finally { Object.DestroyImmediate(sprite); }
        }

        private static void CheckTiming()
        {
            var pulse = new SquashStretchSettings { squashAmount = .36f, stretchAmount = .44f };
            Check(pulse.SampleAt(.25) == Vector2.one, "Categories start neutral");
            pulse.enabled = true;
            pulse.milliseconds = 500;
            var wide = new Vector2(1.25f, .64f);
            var tall = new Vector2(1 / 1.2f, 1.44f);
            Check(pulse.SampleAt(0) == Vector2.one && pulse.SampleAt(.125) == wide &&
                pulse.SampleAt(.375) == tall && pulse.SampleAt(.5) == Vector2.one, "Fixed cycle and width compensation");
            pulse.milliseconds = 0;
            Check(pulse.SampleAt(.25) == Vector2.one, "Zero milliseconds turns off a fixed cycle");
            pulse.timing = FlickerTiming.BPM;
            foreach (FlickerBeatLength length in System.Enum.GetValues(typeof(FlickerBeatLength)))
            {
                pulse.beatLength = length;
                double beats = System.Math.Pow(2, (int)length - 2);
                Check(pulse.SampleAt(0, beats) == wide && pulse.SampleAt(0, beats * 1.25) == Vector2.one &&
                    pulse.SampleAt(0, beats * 1.5) == tall, "On-beat compression and offbeat extension for " + length);
            }
        }

        private static void CheckCharacter(Sprite sprite)
        {
            var actor = new GameObject("Character event check");
            try
            {
                var body = new GameObject("Art").AddComponent<SpriteRenderer>();
                body.transform.SetParent(actor.transform);
                body.sprite = sprite;
                var art = actor.AddComponent<CharacterVisuals>();
                art.Configure(body, body.transform);
                var bounds = art.HitBounds;
                var effect = actor.AddComponent<SquashAndStretch>();
                art.Fired.AddListener(effect.BeginSquashAndStretch);
                art.AnimationFinished.AddListener(effect.EndSquashAndStretch);
                effect.duration = 0;
                effect.squash.squashAmount = .4f;
                art.BeginLanding(CharacterVisuals.LandingSeconds * .2f);
                var landing = body.transform.lossyScale;
                float foot = body.bounds.min.y;
                Check(!effect.IsActive, "An event component waits for its trigger");
                double now = Time.unscaledTimeAsDouble;
                art.Fired.Invoke();
                effect.Tick(now + 3.25);
                Check(effect.IsActive && Mathf.Approximately(body.transform.lossyScale.y, landing.y * .6f) &&
                    Mathf.Approximately(body.bounds.min.y, foot) && art.HitBounds == bounds &&
                    actor.transform.localScale == Vector3.one, "Indefinite pulse stacks over landing, keeping feet and hits fixed");
                art.OnAnimationFinished();
                Check(!effect.IsActive && body.transform.lossyScale == landing, "Stop restores the landing pose");
                art.ResetJumpPose();
                effect.SquashAndStretchFor(.4f);
                effect.Tick(now + .25);
                art.SetJumpStretch(1.1f);
                effect.Tick(now + .5);
                Check(!effect.IsActive && Mathf.Approximately(body.transform.lossyScale.y, 1.1f),
                    "Expiry preserves a jump that began during the event");
                art.ResetJumpPose();
                effect.squashChannel = 1;
                effect.BeginSquashAndStretch();
                effect.Tick(.25);
                Check(Mathf.Approximately(body.transform.lossyScale.y, .8f), "Linked events use absolute channel phase");
                using var data = new SerializedObject(GamePalette.EditorSettings);
                var channel = data.FindProperty("channels").GetArrayElementAtIndex(0).FindPropertyRelative("squash");
                channel.FindPropertyRelative("squashAmount").floatValue = .3f;
                data.ApplyModifiedPropertiesWithoutUndo();
                effect.Tick(.25);
                Check(Mathf.Approximately(body.transform.lossyScale.y, .7f), "The live channel controls an active event");
                channel.FindPropertyRelative("enabled").boolValue = false;
                data.ApplyModifiedPropertiesWithoutUndo();
                effect.Tick(.25);
                Check(!effect.IsActive && body.transform.lossyScale == Vector3.one, "Disabling a channel ends its events");
                effect.squashChannel = 999;
                effect.BeginSquashAndStretch();
                effect.Tick(now + .25);
                Check(Mathf.Approximately(body.transform.lossyScale.y, .6f), "Missing channels fall back to local settings");
                effect.EndSquashAndStretch();
            }
            finally { Object.DestroyImmediate(actor); }
        }

        private static void CheckRenderedSprite(Sprite sprite)
        {
            var camera = new GameObject("Squash camera").AddComponent<Camera>();
            var body = new GameObject("Standalone object").AddComponent<SpriteRenderer>();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(96, 96, 16);
            var pixels = new Texture2D(96, 96);
            var effect = body.gameObject.AddComponent<SquashAndStretch>();
            try
            {
                body.sprite = sprite;
                body.gameObject.layer = 31;
                camera.cullingMask = 1 << body.gameObject.layer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.transform.position = Vector3.back * 5;
                camera.orthographic = true;
                camera.orthographicSize = 1.5f;
                camera.targetTexture = target;
                void Measure(int width, int height)
                {
                    camera.Render();
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 96, 96), 0, 0);
                    int w = 0, h = 0;
                    for (int i = 0; i < 96; i++)
                    {
                        if (pixels.GetPixel(i, 48).r > .5f) w++;
                        if (pixels.GetPixel(48, i).r > .5f) h++;
                    }
                    Check(Mathf.Abs(w - width) <= 1 && Mathf.Abs(h - height) <= 1 &&
                        body.transform.localScale == Vector3.one, $"Rendered {w} by {h}, expected {width} by {height} and a restored transform");
                }
                effect.squash.squashAmount = .36f;
                effect.squash.stretchAmount = .44f;
                double now = Time.unscaledTimeAsDouble;
                effect.BeginSquashAndStretch();
                effect.Tick(now + .25);
                Measure(40, 20);
                effect.Tick(now + .75);
                Measure(27, 46);
                effect.EndSquashAndStretch();
                Measure(32, 32);
            }
            finally
            {
                effect.EndSquashAndStretch();
                RenderTexture.active = previous;
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(body.gameObject);
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new System.Exception("Squash and stretch check failed: " + message);
        }
    }
}
