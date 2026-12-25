using UnityEngine;

namespace CandyCruisers
{
    public sealed class GridEnemy : MonoBehaviour
    {
        [SerializeField] private EnemyColor color;
        [SerializeField] private int column;
        [SerializeField] private int row;
        private EnemyGrid owner;
        private GridModel.Occupant occupant;
        private CharacterVisuals visuals;
        public CharacterVisuals Visuals => visuals != null ? visuals : visuals = CharacterVisuals.Ensure(gameObject);
        public Bounds HitBounds => Visuals.HitBounds;
        public int Id => GetInstanceID();
        public EnemyColor Color => occupant != null ? occupant.Color : color;
        public int Column => occupant != null ? occupant.Column : column;
        public int Row => occupant != null ? occupant.Row : row;
        public bool IsSpecial { get; private set; }
        public int Tier => IsSpecial ? 2 : 1;
        internal void Promote() { if (Color != EnemyColor.Orange) IsSpecial = true; }

        internal void Demote() => IsSpecial = false;

        public void Configure(EnemyColor newColor, int newColumn, int newRow)
        {
            if (owner != null) throw new System.InvalidOperationException("Use EnemyGrid to modify registered enemies.");
            color = newColor; column = newColumn; row = newRow;
            IsSpecial = false;
        }

        internal void Bind(EnemyGrid grid)
        {
            if (occupant != null) { color = occupant.Color; column = occupant.Column; row = occupant.Row; }
            if (grid == null && owner != null && owner.Fleet.IsTutorial)
                GetComponent<EnemyAbilities>()?.CancelTutorialTimer();
            owner = grid;
            occupant = grid != null ? grid.Model.Find(Id) : null;
        }
        internal void SetCell(int newColumn, int newRow) { column = newColumn; row = newRow; }
        internal void SetImitationColor(EnemyColor newColor)
        {
            bool special = IsSpecial;
            SetColor(newColor);
            IsSpecial = special;
        }
        internal void SetColor(EnemyColor newColor)
        {
            if (color != newColor) IsSpecial = false;
            color = newColor;
            Visuals.Body.color = GamePalette.Get(color);
        }
        private void OnEnable()
        {
            var grid = GetComponentInParent<EnemyGrid>();
            if (grid != null) grid.Register(this);
        }
        private void OnDisable()
        {
            if (owner != null) owner.Unregister(this);
        }
    }
}
