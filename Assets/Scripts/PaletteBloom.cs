using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CandyCruisers
{
    // Repaint only subscribed artwork, using its existing textures, geometry and material
    // properties. Blurring the whole screen would leak glow onto unrelated categories.
    internal sealed class PaletteBloom : System.IDisposable
    {
        private const CameraEvent Stage = CameraEvent.AfterForwardAlpha;
        private static readonly int Mask = Shader.PropertyToID("_PaletteBloomMask");
        private static readonly int Blur = Shader.PropertyToID("_PaletteBloomBlur");
        private static readonly int Strength = Shader.PropertyToID("_PaletteBloomStrength");
        private readonly Camera camera;
        private readonly CommandBuffer commands = new CommandBuffer { name = "Palette bloom" };
        private readonly Material filter;
        private readonly List<Renderer> children = new();
        private readonly List<(float strength, Renderer renderer)> sources = new();

        public PaletteBloom(Camera camera)
        {
            this.camera = camera;
            filter = new Material(Resources.Load<Shader>("PaletteBloom")) { hideFlags = HideFlags.HideAndDontSave };
            camera.AddCommandBuffer(Stage, commands);
        }

        public void Dispose()
        {
            if (camera != null) camera.RemoveCommandBuffer(Stage, commands);
            commands.Release();
            Object.Destroy(filter);
        }

        private void Include(Renderer renderer, float strength)
        {
            if (renderer == null || renderer is SpriteMask || !renderer.enabled || renderer.forceRenderingOff ||
                !renderer.gameObject.activeInHierarchy || (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0 ||
                renderer.sharedMaterial == null) return;
            sources.Add((strength, renderer));
        }

        internal void Prepare(GameplayBackground background)
        {
            commands.Clear();
            sources.Clear();
            float stars = GamePalette.Bloom(PaletteCategory.Background);
            if (stars > 0)
            {
                Include(background.StarBackground, stars);
                Include(background.CrossFadeBackground, stars);
            }
            foreach (var binding in ShakeBinding.Artwork)
            {
                float strength = GamePalette.Bloom(binding.Category);
                if (strength <= 0) continue;
                binding.GetComponentsInChildren(false, children);
                foreach (var renderer in children)
                    if (ShakeBinding.BelongsTo(renderer.transform, binding)) Include(renderer, strength);
            }
            if (sources.Count == 0) return;
            sources.Sort((a, b) => a.strength != b.strength ? a.strength.CompareTo(b.strength) :
                a.renderer.sortingOrder.CompareTo(b.renderer.sortingOrder));

            // Two small targets shared by all categories. Keep the halo proportional
            // to the playfield on different screens and bound the cost on phones.
            float scale = Mathf.Min(.5f, 240f / Mathf.Max(1, camera.pixelHeight));
            int width = Mathf.Max(1, Mathf.RoundToInt(camera.pixelWidth * scale));
            int height = Mathf.Max(1, Mathf.RoundToInt(camera.pixelHeight * scale));
            commands.GetTemporaryRT(Mask, width, height, 0, FilterMode.Bilinear);
            commands.GetTemporaryRT(Blur, width, height, 0, FilterMode.Bilinear);
            commands.SetRenderTarget(Blur);
            commands.ClearRenderTarget(false, true, Color.clear);
            int i = 0;
            while (i < sources.Count)
            {
                float strength = sources[i].strength;
                commands.SetRenderTarget(Mask);
                commands.ClearRenderTarget(false, true, Color.clear);
                do
                {
                    var renderer = sources[i++].renderer;
                    commands.DrawRenderer(renderer, renderer.sharedMaterial);
                } while (i < sources.Count && sources[i].strength == strength);
                commands.SetGlobalFloat(Strength, strength);
                commands.Blit(Mask, Blur, filter, 0);
            }
            commands.Blit(Blur, BuiltinRenderTextureType.CameraTarget, filter, 1);
            commands.ReleaseTemporaryRT(Blur);
            commands.ReleaseTemporaryRT(Mask);
        }
    }
}
