using UnityEngine;

namespace CandyCruisers
{
    // Detached so clearing a group cannot remove its tempo-down feedback.
    public sealed class GreenTempoFall : MonoBehaviour
    {
        private Vector3 origin, restingScale;
        private float duration, elapsed;
        private MeshRenderer[] layers;
        private MaterialPropertyBlock tint;
        public static GreenTempoFall Create(GameObject arrow, float seconds)
        {
            var fall = arrow.AddComponent<GreenTempoFall>();
            Shake.Bind(arrow.transform, PaletteCategory.Abilities);
            fall.tint = new MaterialPropertyBlock();
            fall.origin = arrow.transform.position;
            fall.restingScale = arrow.transform.localScale;
            fall.duration = Mathf.Max(.001f, seconds);
            fall.layers = arrow.GetComponentsInChildren<MeshRenderer>();
            fall.Tick(0);
            return fall;
        }
        private void Update() => Tick(Time.deltaTime);
        public void Tick(float seconds)
        {
            elapsed += Mathf.Max(0, seconds);
            float progress = Mathf.Clamp01(elapsed / duration);
            transform.position = origin + Vector3.down * (.65f * Mathf.SmoothStep(0, 1, progress));
            transform.localScale = Vector3.Scale(restingScale, GamePalette.SquashScale3(PaletteCategory.Abilities));
            EnemyPresentation.AnimateArrowPalette();
            for (int i = 0; i < layers.Length; i++)
            {
                layers[i].GetPropertyBlock(tint);
                tint.SetColor("_Color", EnemyPresentation.ArrowLayerTint(i, 1 - progress));
                if ((i == 1 || i == 3) && tint.GetFloat("_Gradient") > 0)
                    MimicAbilityVisuals.SetColors(tint, tint.GetFloat("_Split") > 0 ? EnemyColor.Green : EnemyColor.Yellow,
                        PaletteCategory.Abilities);
                layers[i].SetPropertyBlock(tint);
                layers[i].enabled = progress < 1;
            }
            if (progress >= 1)
            {
                gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(gameObject);
            }
        }
    }
}
