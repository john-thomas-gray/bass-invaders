using UnityEngine;

namespace CandyCruisers
{
    // Preview copies use the gameplay renderers and animation code without combat callbacks.
    public sealed class PaletteAnimationLoop
    {
        public enum Animation { NormalGameplay, TongueShooting, EnemyWarpIn, EnemyContact }
        private readonly PaletteTestScene scene;
        private GameObject preview;
        private TongueShot tongue;
        private SummonPortal portal;
        private SpriteRenderer enemy;
        private EnemyDeathBurst contact;
        private PresentationCue contactCue;
        private PlayerMovement previewPlayer;
        private CharacterVisuals playerArt;
        private PlayerShootingAnimation shooting;
        private PlayerConsumeAnimation consume;
        private EnemyColor nextColor;
        private bool fired;
        private EnemyColor color;
        private Vector3 enemyScale;
        private float elapsed, gap;
        private Renderer[] hiddenActors;
        private bool[] previousVisibility;
        private float speed = 1;
        private float movementSeconds, movementOffset;
        public bool MovePlayer { get; set; }
        public float Speed { get => speed; set => speed = Mathf.Clamp(value, .1f, 2); }
        public Animation Selected { get; private set; }
        public bool Active => Selected != Animation.NormalGameplay;
        public TongueShot Tongue => tongue;
        public SummonPortal Portal => portal;
        public EnemyDeathBurst Contact => contact;
        public PlayerMovement PreviewPlayer => previewPlayer;
        public SpriteRenderer Target => enemy;

        internal PaletteAnimationLoop(PaletteTestScene scene) => this.scene = scene;

        public void Replay() => Restart();

        public void Select(Animation animation)
        {
            if (Selected == animation) return;
            Clear();
            Selected = animation;
            if (Active)
            {
                scene.Session.Pause();
                Restart();
            }
            else if (!scene.Controls.Frozen) scene.Session.Resume();
        }

        internal void Restart()
        {
            Clear();
            if (!Active) return;
            preview = new GameObject("Palette animation preview");
            preview.transform.SetParent(scene.transform, false);
            var session = scene.Session;
            color = session.Player.Combat.Colors.ReadyColor ?? EnemyColor.Blue;
            if (Selected == Animation.TongueShooting)
            {
                tongue = Object.Instantiate(session.Player.Tongue, preview.transform);
                tongue.transform.SetPositionAndRotation(session.Player.Tongue.transform.position,
                    session.Player.Tongue.transform.rotation);
                tongue.Cancel();
                foreach (var renderer in tongue.GetComponentsInChildren<Renderer>(true)) renderer.forceRenderingOff = false;
                tongue.TryFire(color);
            }
            else if (Selected == Animation.EnemyContact)
            {
                CreatePlayerCopy();
                var source = session.Spawner.Prefab(color).GetComponent<CharacterVisuals>().Body;
                enemy = new GameObject("Preview target", typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                enemy.transform.SetParent(preview.transform, false);
                enemy.sprite = source.sprite;
                enemy.sharedMaterial = EnemyPresentation.StableEffectMaterial(source);
                enemy.sortingLayerID = source.sortingLayerID;
                enemy.sortingOrder = source.sortingOrder;
                enemyScale = source.transform.lossyScale;
                enemy.transform.localScale = enemyScale;
                Shake.Bind(enemy.transform, PaletteCategory.Enemy);
                PositionContact();
            }
            else
            {
                var source = session.Grid.GetComponentInChildren<GridEnemy>();
                color = source != null ? source.Color : color;
                var body = session.Spawner.Prefab(color).GetComponentInChildren<SpriteRenderer>();
                var artwork = new GameObject("Warp arrival artwork", typeof(SpriteRenderer));
                artwork.transform.SetParent(preview.transform, false);
                artwork.transform.position = new Vector3(0, .5f, body.transform.position.z);
                artwork.transform.localScale = body.transform.lossyScale;
                enemyScale = artwork.transform.localScale;
                enemy = artwork.GetComponent<SpriteRenderer>();
                enemy.sprite = body.sprite;
                enemy.sharedMaterial = body.sharedMaterial;
                enemy.sortingLayerID = body.sortingLayerID;
                enemy.sortingOrder = body.sortingOrder;
                enemy.enabled = false;
                Shake.Bind(artwork.transform, PaletteCategory.Enemy);
                portal = SummonPortal.CreatePreview(session.Grid, color, body);
                portal.transform.SetParent(preview.transform, true);
                portal.transform.position = artwork.transform.position;
            }
            var hidden = new System.Collections.Generic.List<Renderer>(session.Grid.GetComponentsInChildren<Renderer>(true));
            hidden.AddRange(session.Player.Tongue.GetComponentsInChildren<Renderer>(true));
            if (Selected == Animation.EnemyContact)
                hidden.AddRange(CharacterVisuals.Ensure(session.Player.gameObject).Root.GetComponentsInChildren<Renderer>(true));
            foreach (var missile in Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
                if (missile.gameObject.scene == session.gameObject.scene)
                    hidden.AddRange(missile.GetComponentsInChildren<Renderer>(true));
            hiddenActors = hidden.ToArray();
            previousVisibility = new bool[hiddenActors.Length];
            for (int i = 0; i < hiddenActors.Length; i++)
            {
                previousVisibility[i] = hiddenActors[i].forceRenderingOff;
                hiddenActors[i].forceRenderingOff = true;
            }
        }

        internal void Tick(float seconds)
        {
            if (!Active) return;
            float step = scene.Controls.Frozen || scene.Session.Warning.Active ? 0 : Mathf.Max(0, seconds) * Speed;
            if (tongue != null) tongue.CopyReturnSettingsFrom(scene.Session.Player.Tongue);
            if (tongue != null) tongue.RefreshPalette();
            if (portal != null) portal.RefreshPalette();
            if (Selected == Animation.EnemyContact)
            {
                if (MovePlayer && tongue.Retracting)
                {
                    movementSeconds += step;
                    movementOffset = .75f * Mathf.Sin(movementSeconds * 5);
                }
                else if (!fired || !MovePlayer) movementSeconds = movementOffset = 0;
                PositionContact();
                RefreshPlayer();
                if (contact != null) contact.Tick(0); // Inspector edits also redraw a frozen preview.
            }
            if (enemy != null)
            {
                enemy.color = GamePalette.Get(color, PaletteCategory.Enemy);
                enemy.transform.localScale = Vector3.Scale(enemyScale, GamePalette.SquashScale3(PaletteCategory.Enemy));
            }
            if (scene.Controls.Frozen || scene.Session.Warning.Active) return;
            seconds = step;
            if (Selected == Animation.EnemyContact)
            {
                TickContact(seconds);
                RefreshPlayer();
            }
            else if (tongue != null)
            {
                if (tongue.Active) tongue.Tick(seconds); // No grid: no collisions, score or color cycling.
                else
                {
                    gap += seconds;
                    if (gap >= .4f) { gap = 0; tongue.TryFire(color); }
                }
            }
            else if (enemy != null)
            {
                elapsed += seconds;
                float duration = SummonPortal.WarpBeats * scene.Session.CurrentBeatDuration;
                if (elapsed >= duration + .65f) { Restart(); return; }
                if (portal != null && elapsed < duration) portal.SetProgress(elapsed / duration);
                else if (portal != null)
                {
                    if (!portal.Dispersing) { portal.SetProgress(1); portal.Disperse(); enemy.enabled = true; }
                    portal.Tick(seconds);
                }
            }
        }

        private void CreatePlayerCopy()
        {
            // Keep the copy inactive until its gameplay behaviours and audio are disconnected.
            preview.SetActive(false);
            previewPlayer = Object.Instantiate(scene.Session.Player, preview.transform);
            previewPlayer.name = "Preview player";
            foreach (var behaviour in previewPlayer.GetComponentsInChildren<Behaviour>(true)) behaviour.enabled = false;
            playerArt = CharacterVisuals.Ensure(previewPlayer.gameObject);
            foreach (var child in previewPlayer.GetComponentsInChildren<Transform>(true))
            {
                if (child.name != "Shooting poses" && child.name != "Soot layer" &&
                    child.name != "Shield shock aftermath" && child.name != "Player playfield clip") continue;
                child.SetParent(preview.transform, false);
                child.gameObject.SetActive(false);
                Object.Destroy(child.gameObject);
            }
            playerArt.Root.SetParent(previewPlayer.transform, false);
            playerArt.Root.localPosition = Vector3.zero;
            playerArt.Root.localRotation = Quaternion.identity;
            playerArt.Root.localScale = Vector3.one;
            tongue = previewPlayer.Tongue;
            previewPlayer.Configure(null, tongue, playerArt.Body);
            previewPlayer.Combat.UnsubscribeFromGrid();
            preview.SetActive(true);
            tongue.enabled = true;
            var artwork = previewPlayer.GetComponent<PlayerArtwork>();
            if (artwork != null)
                artwork.Apply((PlayerArtwork.Style)Mathf.Clamp(PlayerPrefs.GetInt(PlayerArtwork.PreferenceKey, 0), 0, 2));
            shooting = previewPlayer.GetComponent<PlayerShootingAnimation>();
            consume = previewPlayer.GetComponent<PlayerConsumeAnimation>();
            consume.Configure(previewPlayer, tongue, false);
            tongue.EnemyDelivered += OnPreviewDelivered;
            foreach (var renderer in previewPlayer.GetComponentsInChildren<Renderer>(true))
            {
                renderer.forceRenderingOff = false;
                if (renderer is SpriteMask mask) mask.enabled = false;
                if (renderer is SpriteRenderer sprite)
                {
                    sprite.maskInteraction = SpriteMaskInteraction.None;
                    sprite.enabled = sprite.transform.IsChildOf(playerArt.Root);
                }
            }
            tongue.Cancel();
        }

        private void RefreshPlayer()
        {
            if (playerArt == null) return;
            consume.CopySettingsFrom(scene.Session.Player.GetComponent<PlayerConsumeAnimation>());
            previewPlayer.Combat.PresentPreviewColor(color);
            foreach (var part in playerArt.Root.GetComponentsInChildren<SpriteRenderer>(true))
                if (part.name == "Eye" || part.name == "Pupil")
                    part.color = GamePalette.StaticTint(part.name == "Eye" ? Color.white : Color.black, PaletteCategory.Player);
            shooting?.Tick(0);
        }

        private void TickContact(float seconds)
        {
            var settings = scene.Session.Grid.ContactFeedback;
            consume.Tick(seconds);
            if (contact != null) contact.Tick(seconds);
            if (contactCue != null) contactCue.Tick(seconds);
            if (!fired)
            {
                float waiting = Mathf.Min(seconds, Mathf.Max(0, settings.PreviewHoldSeconds - elapsed));
                elapsed += waiting;
                seconds -= waiting;
                if (elapsed < settings.PreviewHoldSeconds) return;
                fired = true;
                nextColor = GamePalette.CycleColor((int)color + 1);
                tongue.TryFire(color, Mathf.Max(.5f, enemy.bounds.max.y - tongue.transform.position.y + 1));
                tongue.SetReturnColor(nextColor, false);
            }
            if (tongue.Active)
            {
                var caught = tongue.TickPreview(seconds, enemy, settings);
                if (caught != null)
                {
                    contactCue = caught;
                    contact = caught.GetComponentInChildren<EnemyDeathBurst>();
                }
                shooting?.Tick(seconds);
                return;
            }
            if (contactCue != null && !contactCue.Finished) return;
            if (consume.Active) return;
            gap += seconds;
            if (gap < settings.PreviewGapSeconds) return;
            contact = null;
            contactCue = null;
            elapsed = gap = 0;
            fired = false;
            var source = scene.Session.Spawner.Prefab(color).GetComponent<CharacterVisuals>().Body;
            enemy.sprite = source.sprite;
            enemy.sharedMaterial = EnemyPresentation.StableEffectMaterial(source);
            enemyScale = source.transform.lossyScale;
            enemy.enabled = true;
        }

        private void OnPreviewDelivered()
        {
            color = nextColor;
            consume.Begin();
        }

        private void PositionContact()
        {
            var view = Camera.main;
            if (view == null) return;
            var layout = scene.Controls.Current;
            var available = layout.Gameplay;
            available.yMin = layout.ContactPanel.yMax + 8;
            available.yMax -= Mathf.Min(100 * GameSession.GuiScaleFor(GameSession.MobileMenuActive, Screen.width, Screen.height),
                available.height * .25f);
            float depth = view.WorldToScreenPoint(Vector3.zero).z;
            var bottom = view.ScreenToWorldPoint(new Vector3(available.center.x, available.yMin, depth));
            var top = view.ScreenToWorldPoint(new Vector3(available.center.x, available.yMax, depth));
            float center = (bottom.y + top.y) * .5f;
            float separation = Mathf.Clamp(top.y - bottom.y - 1, .65f, 3);
            previewPlayer.transform.SetPositionAndRotation(new Vector3(bottom.x + movementOffset, center - separation * .5f, 0), Quaternion.identity);
            enemy.transform.position = new Vector3(bottom.x, center + separation * .5f, 0);
            tongue.Draw();
        }

        internal void Clear()
        {
            if (previewPlayer != null) previewPlayer.Tongue.Cancel();
            if (contactCue != null)
            {
                contactCue.Finish();
                Object.Destroy(contactCue.gameObject);
            }
            if (hiddenActors != null)
                for (int i = 0; i < hiddenActors.Length; i++)
                    if (hiddenActors[i] != null) hiddenActors[i].forceRenderingOff = previousVisibility[i];
            hiddenActors = null;
            previousVisibility = null;
            if (preview != null) { preview.SetActive(false); Object.Destroy(preview); }
            preview = null;
            tongue = null;
            portal = null;
            enemy = null;
            contact = null;
            contactCue = null;
            previewPlayer = null;
            playerArt = null;
            shooting = null;
            consume = null;
            fired = false;
            movementSeconds = movementOffset = 0;
            elapsed = gap = 0;
        }
    }
}
