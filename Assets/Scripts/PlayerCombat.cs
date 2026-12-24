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
        public void SetCelebrationColor(Color? color)
        {
            CelebrationColor = color;
            if (Tongue != null) Tongue.SetCelebrationColor(color);
            RefreshPresentation(Time.time);
        }
        private EnemyColor? returnColor;
        private bool returnColorPrepared;
        private Color returnAccentFrom;
        public bool ShotActive => Tongue != null && Tongue.Active;
        public bool HasFleet => Grid != null && Grid.Fleet.Count > 0;
        public void FinishWaveReturn() { if (Tongue != null && Tongue.Active) Tongue.Cancel(true); }
        public Color DisplayColor => Body != null ? Body.color : Color.gray;
        public EnemyColor? ReturnColorPreview => returnColorPrepared || Tongue != null && Tongue.ReturnPreviewFading ?
            returnColor ?? Colors.ReadyColor ?? (Tongue != null && Tongue.Active ? Tongue.ShotColor : (EnemyColor?)null) : null;
        public Color AccentColor => CelebrationColor ?? (
            ReturnColorPreview.HasValue ? Color.Lerp(returnAccentFrom, EnemyPalette.Get(ReturnColorPreview.Value),
                Tongue.ReturnPreviewProgress) : DisplayColor);
        public void RefreshPresentation(float time)
        {
            if (Body == null) return;
            if (CelebrationColor.HasValue) { Body.color = CelebrationColor.Value; return; }
            var shock = player.GetComponent<PlayerShockVisual>();
            if (shock != null && shock.BodyTint.HasValue) { Body.color = shock.BodyTint.Value; return; }
            if (player.Survival.Stunned) { if (Tongue == null || !Tongue.ShockActive) Body.color = Color.gray; return; }
            bool magic = MagicPowerActive;
            var magicColor = EnemyPalette.MagicFlashColor(player.Music, time);
            if (Tongue != null && Tongue.Retracting && returnColorPrepared)
            {
                Body.color = Tongue.PlayerReturnColor(magicColor);
                return;
            }
            Body.color = magic ? magicColor :
                Tongue != null && Tongue.Active ? EnemyPalette.Get(Tongue.ShotColor) :
                Colors.ReadyColor.HasValue ? EnemyPalette.Get(Colors.ReadyColor.Value) : Color.gray;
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
            var previousAccent = AccentColor;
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
            CelebrationColor = null;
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
            if (!Colors.ReadyColor.HasValue || !Tongue.TryFire(Colors.ReadyColor.Value,
                Mathf.Max(0.1f, 5.3f - Tongue.transform.position.y), magic)) return false;
            ShotAccepted?.Invoke();
            // Only a new color clear during this shot can renew magic.
            if (magic) ResetMagic();
            CharacterVisuals.Ensure(player.gameObject).Fire(Colors.ReadyColor.Value);
            return true;
        }

    }
}
