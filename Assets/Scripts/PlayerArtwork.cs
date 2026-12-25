using UnityEngine;

namespace CandyCruisers
{
    // Keep the same renderers so movement, palette effects and the life counter share the selection.
    public sealed class PlayerArtwork : MonoBehaviour
    {
        public const string PreferenceKey = "CandyCruisers.Player.Artwork";
        public enum Style { Bumbus16, Bumbus32, Original }

        [System.Serializable]
        public struct Parts
        {
            public Sprite Body, Eye, Pupil;
        }

        public Parts Bumbus16, Bumbus32;
        public Sprite Original;
        private static Style Selected => (Style)Mathf.Clamp(PlayerPrefs.GetInt(PreferenceKey, 0), 0, (int)Style.Original);
        public static string Label => Selected switch
        {
            Style.Bumbus16 => "Bumbus 16",
            Style.Bumbus32 => "Bumbus 32",
            _ => "Original"
        };

        private void Start() => Apply(Selected);

        public void Cycle()
        {
            var next = Selected == Style.Original ? Style.Bumbus16 : Selected + 1;
            PlayerPrefs.SetInt(PreferenceKey, (int)next);
            PlayerPrefs.Save();
            // Shock recovery temporarily owns the feature scales and restores them when it ends.
            var shock = GetComponent<PlayerShockVisual>();
            if (shock != null && shock.Active)
            {
                StopAllCoroutines();
                StartCoroutine(ApplyAfterShock(shock));
            }
            else Apply(next);
        }

        private System.Collections.IEnumerator ApplyAfterShock(PlayerShockVisual shock)
        {
            while (shock != null && shock.Active) yield return null;
            Apply(Selected);
        }

        public void Apply(Style style)
        {
            var art = CharacterVisuals.Ensure(gameObject);
            SetParts(art.Body, style);
            var slime = GetComponent<PlayerSlimeVisual>();
            if (slime == null) slime = gameObject.AddComponent<PlayerSlimeVisual>();
            slime.Configure(art, style == Style.Original);
            var shooting = GetComponent<PlayerShootingAnimation>();
            if (shooting == null) shooting = gameObject.AddComponent<PlayerShootingAnimation>();
            shooting.Configure(art, GetComponent<PlayerMovement>().Tongue, style == Style.Bumbus32);
        }

        public void SetParts(SpriteRenderer body, Style style)
        {
            bool smooth = style == Style.Original;
            var parts = style == Style.Bumbus16 ? Bumbus16 : Bumbus32;
            body.sprite = smooth ? Original : parts.Body;
            // Anchor the trimmed sprites to the same floor as the original player.
            body.transform.localPosition = smooth ? Vector3.zero : Vector3.up * (-.23f - parts.Body.bounds.min.y);
            body.transform.localScale = smooth ? new Vector3(.64f, .46f, 1) : Vector3.one;

            // Right-side centers in local units.
            var (eyeCenter, pupilCenter) = style switch
            {
                Style.Bumbus16 => (new Vector2(.16f, .17f), new Vector2(.16f, .21f)),
                Style.Bumbus32 => (new Vector2(.18f, .17f), new Vector2(.18f, .21f)),
                _ => (new Vector2(.17f, .16f), new Vector2(.17f, .20f))
            };
            foreach (var part in body.transform.parent.GetComponentsInChildren<SpriteRenderer>(true))
            {
                bool pupil = part.name == "Pupil";
                if (!pupil && part.name != "Eye") continue;
                part.sprite = smooth ? Original : pupil ? parts.Pupil : parts.Eye;
                var center = pupil ? pupilCenter : eyeCenter;
                part.transform.localPosition = new Vector3(Mathf.Sign(part.transform.localPosition.x) * center.x, center.y, 0);
                part.transform.localScale = smooth ? Vector3.one * (pupil ? .085f : .21f) : Vector3.one;
                part.color = !pupil ? Color.white : smooth ? new Color(.06f, .08f, .1f) : Color.black;
            }
        }
    }
}
