using System;
using UnityEngine;

namespace CandyCruisers
{
    // The neutral renderers continue to supply hitboxes, gaze and spare-life artwork.
    // These authored poses share their visual root so beat, jump and palette effects still apply.
    [DefaultExecutionOrder(150)]
    public sealed class PlayerShootingAnimation : MonoBehaviour
    {
        [SerializeField, Min(.01f), Tooltip("Tongue extension in world units at which the mouth reaches the final two poses.")]
        private float fullOpenDistance = 2f;
        [Serializable] private sealed class Piece { public string name; public Vector2 position; }
        [Serializable] private sealed class Frame { public float duration; public Piece[] pieces; }
        [Serializable] private sealed class Clip { public Frame[] frames; }
        private static Clip clip;
        private static Sprite[][] sprites;
        private CharacterVisuals art;
        private TongueShot tongue;
        private Transform poseRoot;
        private SpriteRenderer[] neutral, pose;
        private bool[] hidden;
        private bool available, subscribed;
        private double flutterElapsed;
        private int frame = -1;
        public bool Active { get; private set; }
        public int FrameIndex => Active ? frame + 1 : 0;
        public bool Closing => Active && tongue.Retracting && tongue.Length < FullOpenDistance;
        public float FullOpenDistance => Mathf.Max(.01f, fullOpenDistance);

        public bool OwnsSprite(SpriteRenderer part) => poseRoot != null && part.transform.IsChildOf(poseRoot);

        public void Configure(CharacterVisuals visuals, TongueShot shot, bool enabledForArtwork)
        {
            Stop();
            Unsubscribe();
            art = visuals;
            tongue = shot;
            available = enabledForArtwork;
            if (available && poseRoot == null)
            {
                Load();
                neutral = art.Root.GetComponentsInChildren<SpriteRenderer>(true);
                hidden = new bool[neutral.Length];
                poseRoot = new GameObject("Shooting poses").transform;
                poseRoot.SetParent(art.Root, false);
                pose = new SpriteRenderer[5];
                for (int i = 0; i < pose.Length; i++)
                {
                    var part = new GameObject(i == 0 ? "Shooting body" : i < 3 ? "Eye" : "Pupil", typeof(SpriteRenderer));
                    part.transform.SetParent(poseRoot, false);
                    pose[i] = part.GetComponent<SpriteRenderer>();
                }
                poseRoot.gameObject.SetActive(false);
            }
            Subscribe();
            if (tongue != null && tongue.Active) Begin();
        }

        private static void Load()
        {
            if (clip != null) return;
            clip = JsonUtility.FromJson<Clip>(Resources.Load<TextAsset>("BumbusShooting/Frames").text);
            sprites = new Sprite[clip.frames.Length][];
            for (int f = 0; f < sprites.Length; f++)
            {
                sprites[f] = new Sprite[5];
                for (int p = 0; p < 5; p++)
                    sprites[f][p] = Resources.Load<Sprite>("BumbusShooting/" + clip.frames[f].pieces[p].name);
            }
        }

#if UNITY_EDITOR
        public static void ReloadArtwork()
        {
            clip = null;
            sprites = null;
            Load();
            foreach (var animation in FindObjectsByType<PlayerShootingAnimation>(FindObjectsSortMode.None))
                if (animation.Active) animation.Tick(0);
        }
#endif

        private void OnEnable() => Subscribe();
        private void Subscribe()
        {
            if (subscribed || tongue == null) return;
            tongue.ExtensionStarted += Begin;
            tongue.Finished += Stop;
            subscribed = true;
        }
        private void Unsubscribe()
        {
            if (!subscribed || tongue == null) return;
            tongue.ExtensionStarted -= Begin;
            tongue.Finished -= Stop;
            subscribed = false;
        }

        private void Begin()
        {
            if (!available || poseRoot == null) return;
            Stop();
            for (int i = 0; i < neutral.Length; i++)
            {
                hidden[i] = neutral[i].forceRenderingOff;
                neutral[i].forceRenderingOff = true;
            }
            flutterElapsed = 0;
            frame = -1;
            Active = true;
            poseRoot.gameObject.SetActive(true);
            Present();
        }

        private void LateUpdate() => Tick(Time.deltaTime);
        public void Tick(float seconds)
        {
            if (!Active) return;
            if (tongue == null || !tongue.Active) { Stop(); return; }
            var session = GetComponent<PlayerMovement>()?.Grid?.GetComponent<GameSession>();
            if (session != null && session.IsPaused) return;
            if (seconds < 0) return;
            int loop = clip.frames.Length - 2;
            if (tongue.Length <= .00001f)
            {
                frame = -1;
                flutterElapsed = 0;
            }
            else if (tongue.Length < FullOpenDistance)
            {
                // Both directions use the same length thresholds, including early hits and magic shots.
                frame = Mathf.Min(loop - 1, Mathf.FloorToInt(tongue.Length / FullOpenDistance * loop));
                flutterElapsed = 0;
            }
            else
            {
                if (frame < loop) flutterElapsed = 0;
                else flutterElapsed += seconds;
                double time = flutterElapsed % (clip.frames[loop].duration + clip.frames[loop + 1].duration);
                frame = time + .0000001 >= clip.frames[loop].duration ? loop + 1 : loop;
            }
            Present();
        }

        private void Present()
        {
            bool visible = frame >= 0;
            for (int i = 0; i < neutral.Length; i++)
                neutral[i].forceRenderingOff = visible || hidden[i];
            poseRoot.gameObject.SetActive(visible);
            if (!visible) return;
            for (int i = 0; i < pose.Length; i++)
            {
                // Respawn flashing can disable these renderers before the pose becomes inactive.
                // Always inherit current visibility rather than reusing that previous shot's state.
                pose[i].enabled = art.Body.enabled;
                pose[i].sprite = sprites[frame][i];
                pose[i].transform.localPosition = clip.frames[frame].pieces[i].position;
                pose[i].sharedMaterial = art.Body.sharedMaterial;
                pose[i].sortingLayerID = art.Body.sortingLayerID;
                pose[i].sortingOrder = art.Body.sortingOrder + (i == 0 ? 0 : i < 3 ? 1 : 2);
                pose[i].maskInteraction = art.Body.maskInteraction;
                pose[i].color = i == 0 ? art.Body.color : GamePalette.StaticTint(i < 3 ? Color.white : Color.black, PaletteCategory.Player);
            }
        }

        private void Stop()
        {
            if (Active && neutral != null)
                for (int i = 0; i < neutral.Length; i++)
                    if (neutral[i] != null) neutral[i].forceRenderingOff = hidden[i];
            Active = false;
            if (poseRoot != null) poseRoot.gameObject.SetActive(false);
        }
        private void OnDisable() { Stop(); Unsubscribe(); }
    }
}
