using UnityEngine;

namespace CandyCruisers
{
    public sealed class PlayerCombat
    {
        private readonly PlayerMovement player;

        internal PlayerCombat(PlayerMovement player)
        {
            this.player = player;
            Colors = new PlayerColorSelection(player, this);
        }

        public PlayerColorSelection Colors { get; }

        private EnemyGrid Grid => player.Grid;
        private TongueShot Tongue => player.Tongue;
        private SpriteRenderer Body => player.Body;

        public int MagicCharges { get; private set; }
        public bool MagicPowerActive => MagicCharges > 0 && pendingMagicAbsorptions == 0 ||
            Tongue != null && Tongue.Active && Tongue.IsMagic;
        public int ActiveMagicBars => MagicPowerActive && player.Fleet != null ? player.Fleet.ClearedColorCount : 0;
        public Color? CelebrationColor { get; private set; }
        public Transform MagicAbsorptionTarget => Body != null ? Body.transform : player.transform;
        // Share the underlying color animation. Each renderer applies its own palette
        // once, even when the shot, frame, text and player all follow the same beat.
        private PaletteBlend? celebrationSource;
        private Color? displaySource;
        private Color presentedColor;
        public void SetCelebrationColor(Color? color)
        {
            celebrationSource = null;
            CelebrationColor = color;
            if (Tongue != null) Tongue.SetCelebrationColor(color);
            RefreshPresentation(Time.time);
        }
        internal void SetCelebrationSource(PaletteBlend? source)
        {
            if (!source.HasValue) { SetCelebrationColor(null); return; }
            celebrationSource = source;
            CelebrationColor = source.Value.For(PaletteCategory.Player);
            if (Tongue != null) Tongue.SetCelebrationColor(source.Value.For(PaletteCategory.PlayerShot));
            RefreshPresentation(Time.time);
        }
        internal void RefreshPalette()
        {
            if (celebrationSource.HasValue)
                CelebrationColor = celebrationSource.Value.For(PaletteCategory.Player);
            RefreshPresentation(Time.time);
            if (ShotActive) Tongue.RefreshPalette(celebrationSource?.For(PaletteCategory.PlayerShot));
        }
        private EnemyColor? returnColor;
        private bool returnColorPrepared;
        private Color returnAccentFrom;
        public bool ShotActive => Tongue != null && Tongue.Active;
        public bool HasFleet => Grid != null && Grid.Fleet.Count > 0;
        public void FinishWaveReturn() { if (Tongue != null && Tongue.Active) Tongue.Cancel(true); }
        // Keep color selection and HUD tints stable beneath the brief white arrival overlay.
        public Color DisplayColor => Body == null ? Color.gray :
            player.GetComponent<PlayerConsumeAnimation>()?.Flashing == true ? presentedColor : Body.color;
        public EnemyColor? ReturnColorPreview => returnColorPrepared || Tongue != null && Tongue.ReturnPreviewFading ?
            returnColor ?? Colors.ReadyColor ?? (Tongue != null && Tongue.Active ? Tongue.ShotColor : (EnemyColor?)null) : null;
        public Color AccentColor => AccentFor(PaletteCategory.Player);
        internal Color DisplayFor(PaletteCategory category) =>
            GamePalette.ApplyFlicker(StaticDisplayFor(category), category);
        private Color StaticDisplayFor(PaletteCategory category)
        {
            if (celebrationSource.HasValue) return celebrationSource.Value.StaticFor(category);
            // An explicit sprite override (e.g. a preview) takes precedence over the last shot.
            var source = displaySource.HasValue && (DisplayColor == presentedColor ||
                player.GetComponent<PlayerConsumeAnimation>()?.Flashing == true) ? displaySource.Value : DisplayColor;
            return GamePalette.StaticTint(source, category);
        }
        internal Color AccentFor(PaletteCategory category) =>
            GamePalette.ApplyFlicker(StaticAccentFor(category), category);
        internal Color StaticAccentFor(PaletteCategory category)
        {
            var target = ReturnColorPreview;
            if (CelebrationColor.HasValue || !target.HasValue) return StaticDisplayFor(category);
            return Color.Lerp(GamePalette.StaticTint(returnAccentFrom, category), GamePalette.StaticColor(target.Value, category),
                Tongue.ReturnPreviewProgress);
        }

        public void RefreshPresentation(float time)
        {
            if (Body == null) return;
            if (CelebrationColor.HasValue)
            {
                displaySource = null;
                PresentBody(CelebrationColor.Value);
                return;
            }
            var shock = player.GetComponent<PlayerShockVisual>();
            if (shock != null && shock.BodyTint.HasValue) displaySource = shock.BodyTint.Value;
            else if (player.Survival.Stunned)
            {
                if (Tongue != null && Tongue.ShockActive) return;
                displaySource = Color.gray;
            }
            else if (Tongue != null && Tongue.Active && Tongue.PullingEnemy)
                displaySource = GamePalette.GetBaseColor(Tongue.ShotColor);
            else if (Tongue != null && Tongue.Retracting && returnColorPrepared)
                displaySource = Tongue.PlayerReturnColor(GamePalette.MagicFlashColor(player.Music, time, PaletteCategory.Original));
            else if (MagicPowerActive)
                displaySource = GamePalette.MagicFlashColor(player.Music, time, PaletteCategory.Original);
            else
            {
                var key = Tongue != null && Tongue.Active ? Tongue.ShotColor : Colors.ReadyColor;
                displaySource = key.HasValue ? GamePalette.GetBaseColor(key.Value) : Color.gray;
            }
            PresentBody(GamePalette.Tint(displaySource.Value, PaletteCategory.Player));
        }

        private void PresentBody(Color tint)
        {
            presentedColor = tint;
            var consume = player.GetComponent<PlayerConsumeAnimation>();
            Body.color = consume != null ? consume.Tint(tint) : tint;
        }

        internal void PresentPreviewColor(EnemyColor color)
        {
            displaySource = GamePalette.GetBaseColor(color);
            PresentBody(GamePalette.Tint(displaySource.Value, PaletteCategory.Player));
        }
        private EnemyGrid subscribedGrid;
        private TongueShot subscribedTongue;
        private bool shotClearedColor;
        private bool shotHitEnemy;
        private int pendingMagicAbsorptions;
        public event System.Action ShotAccepted;
        public event System.Action<bool> ShotCompleted;
        public event System.Action<bool> ShotRetractionStarted;
        public event System.Action<bool> MagicChargeAwarded;
        internal void SubscribeToGrid()
        {
            if (Grid == subscribedGrid && Tongue == subscribedTongue) return;
            UnsubscribeFromGrid();
            subscribedTongue = Tongue;
            if (subscribedTongue != null) subscribedTongue.Finished += OnShotFinished;
            if (subscribedTongue != null) subscribedTongue.ExtensionStarted += OnExtensionStarted;
            if (subscribedTongue != null) subscribedTongue.RetractionStarted += OnRetractionStarted;
            if (subscribedTongue != null) subscribedTongue.Deflected += OnDeflected;
            if (subscribedTongue != null) subscribedTongue.ShieldShockArrived += OnShieldShockArrived;
            subscribedGrid = Grid;
            if (subscribedGrid == null) return;
            subscribedGrid.SubscribedPlayer = player;
            subscribedGrid.Combat.ColorCleared += AwardMagic;
            subscribedGrid.Combat.MatchCleared += OnMatchCleared;
            subscribedGrid.Combat.FleetCleared += ResetMagic;
        }
        internal void UnsubscribeFromGrid()
        {
            if (subscribedTongue != null) subscribedTongue.Finished -= OnShotFinished;
            if (subscribedTongue != null) subscribedTongue.ExtensionStarted -= OnExtensionStarted;
            if (subscribedTongue != null) subscribedTongue.RetractionStarted -= OnRetractionStarted;
            if (subscribedTongue != null) subscribedTongue.Deflected -= OnDeflected;
            if (subscribedTongue != null) subscribedTongue.ShieldShockArrived -= OnShieldShockArrived;
            subscribedTongue = null;
            if (subscribedGrid == null) return;
            if (subscribedGrid.SubscribedPlayer == player) subscribedGrid.SubscribedPlayer = null;
            subscribedGrid.Combat.ColorCleared -= AwardMagic;
            subscribedGrid.Combat.MatchCleared -= OnMatchCleared;
            subscribedGrid.Combat.FleetCleared -= ResetMagic;
            subscribedGrid = null;
        }
        private void AwardMagic(EnemyColor color)
        {
            int previous = MagicCharges;
            MagicCharges = Mathf.Min(2, MagicCharges + 1);
            MagicChargeAwarded?.Invoke(MagicCharges > previous);
            if (!ShotActive) return;
            shotClearedColor = true;
            if (Application.isPlaying && MagicCharges > previous) pendingMagicAbsorptions++;
        }
        public void CompleteMagicAbsorption()
        {
            if (pendingMagicAbsorptions > 0) pendingMagicAbsorptions--;
            RefreshPresentation(Time.time);
        }
        private void OnMatchCleared(int count, bool fleetCleared, int scoreWeight)
        {
            if (ShotActive) shotHitEnemy = true;
        }
        private void OnShotFinished()
        {
            player.GetComponent<PlayerShockVisual>()?.BeginRecovery();
            player.Survival.Stunned = false;
            pendingMagicAbsorptions = 0;
            Colors.CompleteShot(returnColor, returnColorPrepared, Tongue.ShotColor);
            returnColorPrepared = false;
            RefreshPresentation(Time.time);
            if (!shotClearedColor && Grid != null) Grid.ResetColorClearStreak();
            ShotCompleted?.Invoke(shotHitEnemy);
            shotClearedColor = false;
            shotHitEnemy = false;
        }
        private void OnExtensionStarted() => PrepareReturnColor(true);

        private void OnRetractionStarted()
        {
            PrepareReturnColor(false);
            ShotRetractionStarted?.Invoke(shotHitEnemy);
        }

        private void PrepareReturnColor(bool reroll)
        {
            var previousAccent = AccentFor(PaletteCategory.Original);
            var selected = Colors.SelectColor(returnColorPrepared ? returnColor : Colors.ReadyColor, reroll, Tongue.ShotColor);
            returnColor = selected;
            returnColorPrepared = true;
            // A magic shot spends the held charges when fired; only a new clear renews them.
            bool nextMagic = MagicCharges > 0 && (!Tongue.IsMagic || shotClearedColor);
            if (Tongue.SetReturnColor(returnColor ?? Colors.ReadyColor ?? Tongue.ShotColor, nextMagic))
                returnAccentFrom = previousAccent;
        }
        private void OnDeflected()
        {
            player.Survival.Stunned = true;
            player.Input.CancelPointer();
            RefreshPresentation(Time.time);
        }
        private void OnShieldShockArrived()
        {
            var shock = player.GetComponent<PlayerShockVisual>();
            if (shock == null) shock = player.gameObject.AddComponent<PlayerShockVisual>();
            shock.Begin();
            RefreshPresentation(Time.time);
        }
        internal void ResetMagic() { MagicCharges = 0; pendingMagicAbsorptions = 0; }
        public void CancelShot() => Tongue.Cancel();
        internal void ResetForRun()
        {
            celebrationSource = null;
            displaySource = CelebrationColor = null;
            Colors.ResetForRun();
            ResetMagic();
            if (Tongue != null) Tongue.Cancel();
            returnColorPrepared = false;
            returnColor = null;
        }

        internal void Tick(float seconds)
        {
            Tongue.Tick(seconds, Grid);
            RefreshColor();
            RefreshPresentation(Time.time);
        }

        public void RefreshColor(bool reroll = false)
        {
            if (Tongue != null && Tongue.Active)
            {
                PrepareReturnColor(false);
                return;
            }
            Colors.RefreshLoadedColor(reroll);
            RefreshPresentation(Time.time);
        }

        public bool Fire()
        {
            if (player.Survival.ControlsLocked || player.Survival.Stunned || !player.Survival.Alive || Grid.Formation.SpecialFleetEntering || Grid.Fleet.Count == 0 || Tongue.Active) return false;
            if (!Colors.ReadyColor.HasValue) RefreshColor();
            shotClearedColor = false;
            shotHitEnemy = false;
            bool magic = MagicCharges > 0;
            if (!Colors.ReadyColor.HasValue || !Tongue.TryFire(Colors.ReadyColor.Value, magic)) return false;
            ShotAccepted?.Invoke();
            // Only a new color clear during this shot can renew magic.
            if (magic) ResetMagic();
            CharacterVisuals.Ensure(player.gameObject).Fire(Colors.ReadyColor.Value);
            return true;
        }

    }
}
