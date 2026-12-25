using UnityEditor;
using UnityEngine;

namespace CandyCruisers.Editor
{
    public static class TextureFlickerChecks
    {
        public static void Run()
        {
            var actor = new GameObject("Flicker event fixture");
            var body = new GameObject("Artwork").AddComponent<SpriteRenderer>();
            body.transform.SetParent(actor.transform);
            actor.AddComponent<CharacterVisuals>().Configure(body);
            var effect = actor.AddComponent<TextureFlicker>();
            var texel = new Color(.78f, .24f, .46f);
            var texture = new Texture2D(2, 2);
            texture.SetPixels(new[] { texel, texel, texel, texel });
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), Vector2.one * .5f, 1);
            var shared = new Material(Shader.Find("Sprites/Default"));
            var block = new MaterialPropertyBlock();
            try
            {
                body.sprite = sprite;
                body.sharedMaterial = shared;
                var authored = shared.color = new Color(.85f, .9f, 1f);
                var tinted = body.color = new Color(.95f, 1f, .8f);
                var baseline = texel * authored * tinted;
                double now = Time.unscaledTimeAsDouble;
                effect.Tick(now);
                Check(!effect.IsFlickering, "No autoplay");
                effect.BeginFlicker();
                effect.Tick(now + .5);
                var replacement = body.sharedMaterial;
                Check(replacement != shared && shared.color == authored && body.color == tinted,
                    "The event leaves the original material and sprite color unchanged");
                CheckRenderedSprite(body, GamePalette.AdjustColor(baseline, 0, .5f, .65f));

                var gameplay = new Color(.8f, .2f, .7f, .65f);
                block.SetColor("_Color", gameplay);
                block.SetFloat("_Probe", .3f);
                body.SetPropertyBlock(block);
                effect.Tick(now + .5);
                effect.Tick(now + .5);
                body.GetPropertyBlock(block, 0);
                Check(block.GetColor("_Color") == gameplay && block.GetFloat("_Probe") == .3f &&
                    block.GetVector("_TextureFlicker") == new Vector4(.5f, .65f, 0, 0),
                    "Flicker follows live gameplay values without accumulating or changing opacity");
                effect.Tick(now + 1.1);
                body.GetPropertyBlock(block, 0);
                Check(!effect.IsFlickering && block.isEmpty && body.sharedMaterial == shared,
                    "Default one-second event expires and restores the actual material");
                body.GetPropertyBlock(block);
                Check(block.GetColor("_Color") == gameplay && block.GetFloat("_Probe") == .3f,
                    "The latest gameplay tint and unrelated properties survive");
                body.SetPropertyBlock(null);
                CheckRenderedSprite(body, baseline);

                body.color = Color.white;
                effect.flicker.peakSaturation = effect.flicker.peakValue = 2;
                now = Time.unscaledTimeAsDouble;
                effect.FlickerFor(0);
                effect.Tick(now + .5);
                effect.FlickerFor(0);
                effect.Tick(now + .5);
                Check(body.sharedMaterial == replacement, "Retrigger uses the same sprite material");
                CheckRenderedSprite(body, GamePalette.AdjustColor(texel * authored, 0, 2, 2));
                foreach (var name in new[] { "StarColors", "YellowAttachment", "MimicAbility" })
                {
                    var custom = new Material(Resources.Load<Shader>(name));
                    try
                    {
                        if (custom.HasProperty("_HostColor")) custom.SetColor("_HostColor", Color.white);
                        if (custom.HasProperty("_YellowColor")) custom.SetColor("_YellowColor", Color.white);
                        body.sharedMaterial = custom;
                        effect.Tick(now + 2.5);
                        body.GetPropertyBlock(block, 0);
                        Check(body.sharedMaterial == custom && block.GetVector("_TextureFlicker") == new Vector4(2, 2, 0, 0),
                            name + " supports material swaps");
                        CheckRenderedSprite(body, GamePalette.AdjustColor(texel, 0, 2, 2));
                    }
                    finally { body.sharedMaterial = shared; Object.DestroyImmediate(custom); }
                }
                effect.EndFlicker();
                body.GetPropertyBlock(block, 0);
                Check(!effect.IsFlickering && block.isEmpty, "Explicit event end clears indefinite flicker");
                block.SetColor("_Color", Color.green);
                body.SetPropertyBlock(block, 0);
                now = Time.unscaledTimeAsDouble;
                effect.FlickerFor(.2f);
                effect.Tick(now + .1);
                effect.Tick(now + .3);
                body.GetPropertyBlock(block, 0);
                Check(!effect.IsFlickering && block.GetColor("_Color") == Color.green, "Duration override restores prior slot tint");
                effect.BeginFlicker();
                effect.Tick(now + .5);
                effect.enabled = false;
                effect.Tick(now + .6);
                effect.enabled = true;
                body.GetPropertyBlock(block, 0);
                Check(!effect.IsFlickering && block.GetColor("_Color") == Color.green && body.sharedMaterial == shared,
                    "Reused object stays idle with its prior tint and material");
                body.SetPropertyBlock(null, 0);
                CheckChannel(effect, body);
            }
            finally
            {
                Object.DestroyImmediate(actor);
                Object.DestroyImmediate(sprite);
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(shared);
            }
        }

        private static void CheckChannel(TextureFlicker first, SpriteRenderer body)
        {
            using var fixture = new PaletteCheckSettings();
            using var data = new SerializedObject(GamePalette.EditorSettings);
            var channel = data.FindProperty("channels").GetArrayElementAtIndex(0).FindPropertyRelative("flicker");
            channel.FindPropertyRelative("milliseconds").floatValue = 500;
            channel.FindPropertyRelative("peakSaturation").floatValue = .25f;
            channel.FindPropertyRelative("peakValue").floatValue = .75f;
            data.ApplyModifiedPropertiesWithoutUndo();

            var other = new GameObject("Second subscriber").AddComponent<SpriteRenderer>();
            other.transform.SetParent(first.transform);
            other.sharedMaterial = body.sharedMaterial;
            var second = other.gameObject.AddComponent<TextureFlicker>();
            first.flickerChannel = second.flickerChannel = 1;
            var block = new MaterialPropertyBlock();
            Vector4 Sample(SpriteRenderer renderer)
            {
                renderer.GetPropertyBlock(block, 0);
                return block.GetVector("_TextureFlicker");
            }

            // Simulate two events starting at different times within one editor frame.
            var start = typeof(TextureFlicker).GetField("started",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            first.FlickerFor(.3f);
            start.SetValue(first, .1);
            first.Tick(.15);
            Check(first.IsFlickering && !second.IsFlickering, "A channel never broadcasts the triggering event");
            second.BeginFlicker();
            start.SetValue(second, .2);
            first.Tick(.25);
            second.Tick(.25);
            Check(Sample(body) == new Vector4(.25f, .75f, 0, 0) && Sample(body) == Sample(other),
                "Late subscribers share the channel's absolute phase");
            channel.FindPropertyRelative("peakValue").floatValue = .4f;
            data.ApplyModifiedPropertiesWithoutUndo();
            first.Tick(.75);
            second.Tick(.75);
            Check(!first.IsFlickering && second.IsFlickering && Sample(other) == new Vector4(.25f, .4f, 0, 0),
                "Events expire independently and follow live channel edits");
            channel.FindPropertyRelative("enabled").boolValue = false;
            data.ApplyModifiedPropertiesWithoutUndo();
            second.Tick(.8);
            first.BeginFlicker();
            Check(!first.IsFlickering && !second.IsFlickering, "Disabled channel ends active events and blocks new ones");
            first.flickerChannel = GamePalette.EditorSettings.ChannelCount + 1;
            first.BeginFlicker();
            first.Tick(Time.unscaledTimeAsDouble + .5);
            Check(Sample(body) == new Vector4(2, 2, 0, 0), "Missing channel falls back to intact event settings");
            first.EndFlicker();
        }

        private static void CheckRenderedSprite(SpriteRenderer body, Color expected)
        {
            var camera = new GameObject("Flicker camera").AddComponent<Camera>();
            var previous = RenderTexture.active;
            var texture = RenderTexture.GetTemporary(16, 16, 16);
            var pixel = new Texture2D(1, 1);
            try
            {
                body.gameObject.layer = 31;
                camera.cullingMask = 1 << body.gameObject.layer;
                camera.transform.position = new Vector3(0, 0, -5);
                camera.orthographic = true;
                camera.orthographicSize = 1;
                camera.targetTexture = texture;
                camera.Render();
                RenderTexture.active = texture;
                pixel.ReadPixels(new Rect(8, 8, 1, 1), 0, 0);
                var actual = pixel.GetPixel(0, 0);
                Check(Vector4.Distance(actual, expected) < .025f,
                    $"{body.sharedMaterial.shader.name} expected {expected}, rendered {actual}");
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(camera.gameObject);
                RenderTexture.ReleaseTemporary(texture);
                Object.DestroyImmediate(pixel);
            }
        }

        private static void Check(bool condition, string message)
        {
            if (!condition) throw new System.Exception("Texture flicker check failed: " + message);
        }
    }
}
