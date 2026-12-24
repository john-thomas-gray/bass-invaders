using System;
using UnityEngine;

namespace CandyCruisers
{
    // Executed in the Editor and in isolated desktop/phone players using the same public combat paths.
    public static class MimicMechanicContract
    {
        private sealed class Board : IDisposable
        {
            public readonly EnemyGrid Grid;
            private readonly GameObject[] prefabs;
            private GameSession session;
            public Board(GameObject[] prefabs, GameObject missile, Sprite shield)
            {
                this.prefabs = prefabs;
                Grid = new GameObject("Mimic contract", typeof(EnemyGrid), typeof(EnemyGridMovement), typeof(EnemyRowSpawner)).GetComponent<EnemyGrid>();
                Grid.enabled = false;
                Grid.GetComponent<EnemyGridMovement>().enabled = false;
                Grid.ConfigureAbilities(missile, shield);
                var spawner = Grid.GetComponent<EnemyRowSpawner>();
                spawner.Configure(prefabs[1], prefabs[0]);
                spawner.ConfigureNewTypes(prefabs[2], prefabs[3], prefabs[4], prefabs[5]);
                spawner.ConfigureSpecialSprite(prefabs[5].GetComponentInChildren<SpriteRenderer>().sprite);
            }
            public GridEnemy Add(EnemyColor color, int x, int y, bool special = false)
            {
                var instance = UnityEngine.Object.Instantiate(prefabs[(int)color]);
                var enemy = instance.GetComponent<GridEnemy>() ?? instance.AddComponent<GridEnemy>();
                enemy.Configure(color, x, y); instance.transform.SetParent(Grid.transform, false); Grid.Register(enemy);
                enemy.GetComponent<EnemyAbilities>().Suspended = true;
                if (special)
                {
                    enemy.Promote();
                    enemy.GetComponent<EnemyAbilities>().OnPromoted();
                    if (color == EnemyColor.Blue) TickAbility(enemy, EnemyAbilities.DefaultShieldTraceSeconds);
                }
                return enemy;
            }
            public void Copy(GridEnemy yellow, GridEnemy target, int rate, bool finishShields = true)
            {
                var ability = yellow.GetComponent<EnemyAbilities>();
                ability.Suspended = false;
                Require(ability.BeginImitation(target), "An eligible adjacent target starts copying");
                if (yellow.IsSpecial) Require(!ability.IsTransforming && Grid.Model.IsAttached(yellow.Id), "Special copying is immediate");
                else
                {
                    Require(ability.IsTransforming, "Regular copying retains the two-beat windup");
                    for (int i = 0; i < rate * 3 && ability.IsTransforming; i++) ability.Tick(1f / rate);
                    Require(!ability.IsTransforming, "Regular copying completes using frame updates");
                }
                ability.Suspended = true;
                if (finishShields) FinishSpecialShields(Grid);
            }
            public PlayerMovement Player(float x)
            {
                var root = new GameObject("Contract player", typeof(PlayerMovement), typeof(SpriteRenderer));
                root.transform.SetParent(Grid.transform, false); root.transform.position = new Vector3(x, -4.6f, 0);
                var body = root.GetComponent<SpriteRenderer>(); body.sprite = EnemyPlaceholderArt.Triangle;
                var mouth = new GameObject("Contract tongue", typeof(LineRenderer), typeof(TongueShot));
                mouth.transform.SetParent(root.transform, false);
                var player = root.GetComponent<PlayerMovement>();
                player.Configure(Grid, mouth.GetComponent<TongueShot>(), body);
                return player;
            }
            public GameSession Session(PlayerMovement player)
            {
                session = Grid.gameObject.AddComponent<GameSession>();
                session.LevelCatalog = null;
                session.Configure(player);
                if (!Application.isPlaying) SessionLifecycle("OnEnable");
                if (session.Warning.Active) session.MenuInput.HandleKey(KeyCode.Space);
                return session;
            }
            private void SessionLifecycle(string method) => typeof(GameSession).GetMethod(method,
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(session, null);
            public void Dispose()
            {
                if (session != null && !Application.isPlaying) SessionLifecycle("OnDisable");
                UnityEngine.Object.DestroyImmediate(Grid.gameObject);
            }
        }
        private static void FinishSpecialShields(EnemyGrid grid)
        {
            foreach (var enemy in grid.GetComponentsInChildren<GridEnemy>())
            {
                var ability = enemy.GetComponent<EnemyAbilities>();
                if (enemy.IsSpecial && ability.AbilityColor == EnemyColor.Blue && !ability.ShieldActive)
                    TickAbility(enemy, EnemyAbilities.DefaultShieldTraceSeconds);
            }
            grid.GroupShield.Refresh(grid);
        }

        private static void Require(bool value, string message)
        { if (!value) throw new Exception("Mimic contract: " + message); }

        private static void CopyForGallery(GridEnemy yellow, GridEnemy host, bool special = false)
        {
            var ability = yellow.GetComponent<EnemyAbilities>();
            if (special) { yellow.Promote(); ability.OnPromoted(); }
            ability.Suspended = false; ability.BeginImitation(host);
            if (!special) ability.Tick(EnemyAbilities.DefaultImitationSeconds);
            ability.Suspended = true;
        }

        public static void PopulateGallery(EnemyGrid grid, Func<EnemyColor, int, int, GridEnemy> add)
        {
            add(EnemyColor.Green, 0, 1);
            var threeQuarters = add(EnemyColor.Yellow, 1, 2);
            add(EnemyColor.Blue, 1, 1);
            CopyForGallery(threeQuarters, add(EnemyColor.Blue, 0, 2));
            add(EnemyColor.Green, 3, 1);
            add(EnemyColor.Red, 3, 2);
            add(EnemyColor.Green, 3, 3);
            var vertical = add(EnemyColor.Yellow, 4, 2);
            add(EnemyColor.Blue, 4, 3);
            CopyForGallery(vertical, add(EnemyColor.Blue, 4, 1));
            var permanent = add(EnemyColor.Yellow, 1, 6);
            add(EnemyColor.Green, 2, 6);
            CopyForGallery(permanent, add(EnemyColor.Green, 0, 6));
            CopyForGallery(add(EnemyColor.Yellow, 3, 6), add(EnemyColor.Purple, 4, 6), true);
            var shielded = add(EnemyColor.Yellow, 1, 9);
            add(EnemyColor.Blue, 3, 9);
            CopyForGallery(shielded, add(EnemyColor.Blue, 2, 9), true);
            CopyForGallery(add(EnemyColor.Yellow, 1, 8), shielded, true);
            grid.enabled = false;
            grid.GetComponent<EnemyGridMovement>().enabled = false;
        }

        public static void PopulateAbilityGallery(EnemyGrid grid, Func<EnemyColor, int, int, GridEnemy> add)
        {
            var square = add(EnemyColor.Yellow, 1, 1);
            add(EnemyColor.Blue, 3, 1);
            CopyForGallery(square, add(EnemyColor.Blue, 2, 1), true);
            CopyForGallery(add(EnemyColor.Yellow, 1, 2), square, true);
            var half = add(EnemyColor.Yellow, 1, 4);
            CopyForGallery(half, add(EnemyColor.Blue, 0, 4));
            TickAbility(half, half.GetComponent<EnemyAbilities>().CooldownRemaining + EnemyAbilities.DefaultShieldTraceSeconds);
            var quarters = add(EnemyColor.Yellow, 4, 4);
            add(EnemyColor.Blue, 4, 3);
            CopyForGallery(quarters, add(EnemyColor.Blue, 5, 4));
            TickAbility(quarters, quarters.GetComponent<EnemyAbilities>().CooldownRemaining + EnemyAbilities.DefaultShieldTraceSeconds);
            var red = add(EnemyColor.Yellow, 1, 7);
            CopyForGallery(red, add(EnemyColor.Red, 0, 7), true);
            var before = new System.Collections.Generic.HashSet<int>();
            foreach (var old in UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None)) before.Add(old.GetInstanceID());
            TickAbility(red, red.GetComponent<EnemyAbilities>().CooldownRemaining + .001f);
            foreach (var shot in UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
                if (!before.Contains(shot.GetInstanceID()))
                { shot.Suspended = true; shot.transform.position = red.transform.position + Vector3.down * .7f; }
            var purple = add(EnemyColor.Yellow, 4, 7);
            CopyForGallery(purple, add(EnemyColor.Purple, 5, 7), true);
            purple.GetComponent<EnemyPresentation>().SummonFlash();
            add(EnemyColor.Red, 4, 9).GetComponent<EnemyAbilities>().BeginSpawnEffect(EnemyColor.Yellow, true);
            var green = add(EnemyColor.Yellow, 1, 10);
            add(EnemyColor.Green, 1, 9);
            CopyForGallery(green, add(EnemyColor.Green, 0, 10));
            green.GetComponent<EnemyPresentation>().MovementPulse(1, .5f);
            green.GetComponent<EnemyPresentation>().Tick(.25f, EnemyColor.Green, 0);
            var tempo = add(EnemyColor.Yellow, 4, 10);
            CopyForGallery(tempo, add(EnemyColor.Green, 5, 10), true);
            TickAbility(tempo, tempo.GetComponent<EnemyAbilities>().CooldownRemaining + .001f);
            TickAbility(tempo, AbilityBeatClock.DefaultBeatSeconds + .001f);
            tempo.GetComponent<EnemyPresentation>().TempoDown();
            foreach (var fall in UnityEngine.Object.FindObjectsByType<GreenTempoFall>(FindObjectsSortMode.None))
            { fall.transform.position += Vector3.left * .75f; fall.enabled = false; }
            grid.RefreshSpecials(); FinishSpecialShields(grid); grid.enabled = false; grid.GetComponent<EnemyGridMovement>().enabled = false;
        }

        private static int RunHostDestruction(GameObject[] prefabs, GameObject missile, Sprite shield)
        {
            int cases = 0;
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (EnemyColor color in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple, EnemyColor.Orange })
            foreach (bool completed in new[] { false, true })
            foreach (bool magic in new[] { false, true })
            foreach (bool yellowHit in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var grid = board.Grid;
                var host = board.Add(color, 3, 3);
                var regular = board.Add(EnemyColor.Yellow, 2, 3);
                var sibling = board.Add(EnemyColor.Yellow, 1, 3);
                var special = board.Add(EnemyColor.Yellow, 4, 3, true);
                int hostId = host.Id, regularId = regular.Id, siblingId = sibling.Id, specialId = special.Id;
                board.Copy(special, host, rate);
                Vector3 earlierTendrilPoint = Vector3.zero;
                if (completed) board.Copy(regular, host, rate);
                else
                {
                    var ability = regular.GetComponent<EnemyAbilities>();
                    ability.Suspended = false;
                    Require(ability.BeginImitation(host), "Regular Yellow acquires a host before its windup completes");
                    for (int i = 0; i < rate / 6; i++) ability.Tick(1f / rate);
                    var line = Array.Find(regular.GetComponentsInChildren<LineRenderer>(),
                        item => item.name == "Assimilation tendril");
                    earlierTendrilPoint = line.GetPosition(line.positionCount / 2);
                    for (int i = 0; i < rate / 6; i++) ability.Tick(1f / rate);
                    ability.Suspended = true;
                }
                Color beforeHit = regular.Visuals.Body.color;
                int destroyed = 0, matched = 0;
                grid.Combat.EnemyDestroyed += _ => destroyed++;
                grid.Combat.MatchCleared += (count, _, _) => matched += count;
                int hitId = yellowHit ? regularId : hostId;
                if (magic) grid.Combat.ClearMagicChain(hitId, 0);
                else grid.Combat.ResolveTongueHit(hitId, yellowHit ? EnemyColor.Yellow : color);
                bool survives = !completed && !yellowHit;
                Require(grid.View(hostId) == null && (grid.View(regularId) != null) == survives &&
                    (grid.Model.Find(regularId) != null) == survives,
                    $"Only unfinished copies survive host hits (color={color}, completed={completed}, magic={magic}, yellowHit={yellowHit})");
                if (survives)
                {
                    var ability = regular.GetComponent<EnemyAbilities>();
                    var tendril = regular.GetComponentsInChildren<LineRenderer>();
                    var line = Array.Find(tendril, item => item.name == "Assimilation tendril");
                    Require(ability.IsTransforming && !grid.Model.IsAttached(regularId) &&
                        !grid.Model.TryGetImitationTarget(regularId, out _) && regular.Visuals.Body.color == beforeHit,
                        "Host destruction preserves the precise windup appearance and removes its link");
                    ability.Suspended = false;
                    for (int i = 0; i < rate / 6; i++) ability.Tick(1f / rate);
                    Color halfwayBack = Color.Lerp(EnemyPalette.Get(EnemyColor.Yellow), beforeHit, .5f);
                    Require(ability.IsTransforming && line.enabled &&
                        Vector4.Distance(regular.Visuals.Body.color, halfwayBack) < .001f &&
                        Vector3.Distance(line.GetPosition(line.positionCount / 2), earlierTendrilPoint) < .001f,
                        "Copying tint and tendril retrace the forward animation at the same rate");
                    for (int i = 0; i < rate / 6 + 1; i++) ability.Tick(1f / rate);
                    Require(!ability.IsTransforming && !line.enabled && regular.Color == EnemyColor.Yellow &&
                        regular.Visuals.Body.color == EnemyPalette.Get(EnemyColor.Yellow),
                        "Reversal finishes as a plain Yellow without a tendril");
                }
                Require((grid.View(siblingId) == null) == yellowHit,
                    "Only a direct Yellow-group hit spreads into neighboring Yellows");
                Require(grid.View(specialId) == special && special.Color == EnemyColor.Yellow && !grid.Model.IsAttached(specialId),
                    "Special Yellow survives host destruction and reverts to unattached Yellow");
                int expected = yellowHit ? 3 : survives ? 1 : 2;
                Require(destroyed == expected && matched == expected, "Each destroyed host and Yellow emits destruction and match credit once");
                cases++;
            }
            return cases;
        }

        public static int Run(GameObject[] prefabs, GameObject missile, Sprite shield)
        {
            int cases = RunHostDestruction(prefabs, missile, shield) +
                RunHostJunctions(prefabs, missile, shield) + RunAbilityVisuals(prefabs, missile, shield);
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (EnemyColor color in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple, EnemyColor.Orange })
            foreach (bool special in new[] { false, true })
            foreach (bool yellowHit in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var grid = board.Grid;
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, special);
                var sibling = board.Add(EnemyColor.Yellow, 1, 3);
                var host = board.Add(color, 3, 3);
                var second = color == EnemyColor.Orange ? null : board.Add(color, 4, 3);
                board.Copy(mimic, host, rate);
                var ability = mimic.GetComponent<EnemyAbilities>();
                Require(mimic.Color == EnemyColor.Yellow && ability.AbilityColor == color && mimic.IsSpecial == special,
                    "Yellow identity and ability tier are independent of displayed color and host tier");
                if (second != null) Require(host.IsSpecial && second.IsSpecial, "Mimics promote two real hosts");
                int mimicId = mimic.Id, siblingId = sibling.Id, hostId = host.Id;
                var shot = yellowHit ? EnemyColor.Yellow : color;
                Require(grid.Combat.FindMatchingHit(new Vector3(mimic.transform.position.x, -4.6f, 0), 0, 10, shot,
                    TongueShot.NormalHitRadius, out int hit, out _) && hit == mimic.Id, "Shot sweep targets the correct mimic");
                var result = grid.Combat.ResolveTongueHit(hit, shot);
                if (yellowHit)
                {
                    Require(grid.View(mimicId) == null && grid.View(siblingId) == null &&
                        (grid.View(hostId) != null) == special && (second == null || (grid.View(second.Id) != null) == special),
                        "Yellow destroys regular mimics and their hosts while special mimics preserve hosts");
                    if (special) Require(!host.IsSpecial && (second == null || !second.IsSpecial), "Hosts below three demote on special mimic loss");
                }
                else if (!special)
                {
                    Require(grid.View(mimicId) == null && grid.View(hostId) == null && (second == null || grid.View(second.Id) == null) &&
                        grid.View(siblingId) == sibling, "Host color kills regular mimic and hosts, never neighboring yellows");
                }
                else if (color == EnemyColor.Blue)
                {
                    Require(result == EnemyGridCombat.TongueHitResult.Deflected && grid.Model.IsAttached(mimicId) && ability.ShieldActive &&
                        ability.ShieldTint == EnemyPalette.Get(EnemyColor.Yellow), "Blue hits a special mimic's yellow shield with the usual penalty");
                    grid.Combat.ResolveTongueHit(mimicId, EnemyColor.Yellow);
                    Require(grid.View(mimicId) == null && grid.View(siblingId) == null && grid.View(hostId) == host,
                        "Yellow bypasses the special Blue mimic's shield");
                }
                else
                {
                    Require(result == EnemyGridCombat.TongueHitResult.Revealed && grid.View(mimicId) == mimic && !grid.Model.IsAttached(mimicId) &&
                        mimic.Color == EnemyColor.Yellow && mimic.IsSpecial && mimic.Visuals.Body.color == Color.white,
                        "A special reveals, flashes and detaches on a host-color hit");
                    Require(grid.View(siblingId) == sibling && grid.View(hostId) == host && !host.IsSpecial && (second == null || !second.IsSpecial),
                        "Special reveal preserves both groups and demotes unsupported hosts");
                }
                cases++;
            }
            foreach (int mask in new[] { 1, 2, 4, 8, 5, 6, 9, 10, 3, 12, 7, 15 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 4);
                GridEnemy target = null;
                foreach (var entry in new[] { (1,-1,0), (2,1,0), (4,0,-1), (8,0,1) })
                    if ((mask & entry.Item1) != 0) target = board.Add(EnemyColor.Red, 2 + entry.Item2, 4 + entry.Item3);
                board.Copy(yellow, target, 60);
                bool full = (mask & 3) == 3 || (mask & 12) == 12;
                Require((yellow.Color == EnemyColor.Red) == full && board.Grid.Model.IsAttached(yellow.Id) != full,
                    "Only opposite halves permanently convert a regular mimic");
                if (!full) Require(yellow.GetComponent<EnemyPresentation>().HostMask == mask, "Renderer preserves every half in half/three-quarter coverage");
                cases++;
            }
            foreach (bool specialTarget in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var host = board.Add(EnemyColor.Red, 3, 3);
                var first = board.Add(EnemyColor.Yellow, 2, 3, specialTarget);
                board.Copy(first, host, 60);
                var next = board.Add(EnemyColor.Yellow, 1, 3);
                var plain = board.Add(EnemyColor.Yellow, 1, 4);
                plain.Promote();
                var pool = board.Grid.Model.ImitationTargets(next.Id);
                Require(pool.Exists(item => item.Id == first.Id) && !pool.Exists(item => item.Id == plain.Id),
                    "Target pool includes copying yellows and excludes plain yellows");
                board.Copy(next, first, 60);
                Require(next.GetComponent<EnemyAbilities>().AbilityColor == EnemyColor.Red, "Copying another mimic copies its color, not yellow");
                board.Grid.RefreshSpecials();
                Require(next.IsSpecial && first.IsSpecial && next.GetComponent<EnemyAbilities>().IsDisguised,
                    "Three connected true yellows promote even when their appearances differ");
                cases++;
            }
            foreach (int hostCount in new[] { 2, 3 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 3);
                var hosts = new GridEnemy[hostCount];
                for (int i = 0; i < hostCount; i++) hosts[i] = board.Add(EnemyColor.Blue, 3 + i, 3);
                board.Copy(yellow, hosts[0], 60);
                board.Grid.Combat.ResolveTongueHit(yellow.Id, EnemyColor.Yellow);
                foreach (var host in hosts)
                    Require(board.Grid.View(host.Id) == null, "Yellow destroys every member of its regular mimic host group");
                cases++;
            }
            foreach (bool hostSpecial in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 3);
                var host = board.Add(EnemyColor.Blue, 3, 3, hostSpecial);
                board.Copy(yellow, host, 60);
                Require(!yellow.IsSpecial && !yellow.GetComponent<EnemyAbilities>().ShieldActive, "Regular mimic always starts with the regular Blue ability");
                cases++;
            }
            foreach (bool special in new[] { false, true })
            foreach (EnemyColor color in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple, EnemyColor.Orange })
            foreach (EnemyColor selected in EnemyPalette.Colors)
            using (var board = new Board(prefabs, missile, shield))
            {
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, special);
                var sibling = board.Add(EnemyColor.Yellow, 1, 3);
                var host = board.Add(color, 3, 3);
                board.Copy(mimic, host, 60);
                int mimicId = mimic.Id, siblingId = sibling.Id, hostId = host.Id;
                var tongue = new GameObject("Magic contract tongue", typeof(LineRenderer), typeof(TongueShot)).GetComponent<TongueShot>();
                tongue.transform.SetParent(board.Grid.transform, false);
                tongue.transform.position = new Vector3(mimic.transform.position.x, -4.6f, 0);
                Require(tongue.TryFire(selected, 10, true), "Rainbow shot fires");
                tongue.Tick(2, board.Grid);
                Require(board.Grid.View(mimicId) == null && board.Grid.View(siblingId) == null,
                    "Every rainbow shot destroys the complete yellow group, including special Blue mimics");
                Require((board.Grid.View(hostId) != null) == special,
                    "Rainbow destroys a regular mimic's hosts but preserves a special mimic's hosts");
                cases++;
            }
            foreach (bool yellowShot in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var redHost = board.Add(EnemyColor.Red, 3, 3);
                var blueHost = board.Add(EnemyColor.Blue, 1, 2);
                var redMimic = board.Add(EnemyColor.Yellow, 2, 3);
                var blueMimic = board.Add(EnemyColor.Yellow, 1, 3);
                board.Copy(redMimic, redHost, 60); board.Copy(blueMimic, blueHost, 60);
                int redId = redMimic.Id, blueId = blueMimic.Id, hostId = redHost.Id;
                board.Grid.Combat.ResolveTongueHit(redId, yellowShot ? EnemyColor.Yellow : EnemyColor.Red);
                Require(board.Grid.View(redId) == null && (board.Grid.View(blueId) == null) == yellowShot,
                    "Yellow grouping follows original identity even when adjacent mimics copy different colors");
                Require(board.Grid.View(hostId) == null && (board.Grid.View(blueHost.Id) == null) == yellowShot,
                    "Yellow hits destroy each regular mimic host group; host hits do not spread to neighboring Yellows");
                cases++;
            }
            using (var board = new Board(prefabs, missile, shield))
            {
                var host = board.Add(EnemyColor.Blue, 3, 3);
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, true);
                board.Copy(mimic, host, 60);
                var player = board.Player(mimic.transform.position.x);
                var tongue = player.GetComponentInChildren<TongueShot>();
                Require(tongue.TryFire(EnemyColor.Blue, 10), "Blue penalty fixture fires");
                for (int i = 0; i < 100 && !tongue.Retracting; i++) tongue.Tick(.01f, board.Grid);
                Require(player.Survival.Stunned && tongue.ShockActive && board.Grid.Model.IsAttached(mimic.Id),
                    "Blue shield collision actually shocks/stuns the player, not just returning an enum");
                tongue.Tick(4, board.Grid);
                Require(!player.Survival.Stunned, "Shield penalty ends with the returning tongue");
                cases++;
            }
            using (var board = new Board(prefabs, missile, shield))
            {
                var mimic = board.Add(EnemyColor.Yellow, 2, 4);
                var host = board.Add(EnemyColor.Red, 3, 4);
                board.Copy(mimic, host, 60);
                board.Add(EnemyColor.Red, 2, 3);
                var ability = mimic.GetComponent<EnemyAbilities>();
                ability.Suspended = false; ability.Tick(0); ability.Suspended = true;
                Require(mimic.GetComponent<EnemyPresentation>().HostMask == 6 && mimic.Color == EnemyColor.Yellow,
                    "Adding a perpendicular host changes a live mimic to three-quarter coverage");
                int yellowClears = 0;
                board.Grid.Combat.ColorCleared += color => { if (color == EnemyColor.Yellow) yellowClears++; };
                board.Add(EnemyColor.Red, 1, 4); board.Grid.RefreshMimicCoverage();
                board.Grid.RefreshMimicCoverage();
                Require(yellowClears == 1 && board.Grid.HasColorClearBar(EnemyColor.Yellow),
                    "Converting the final Yellow awards its clear bar once");
                Require(mimic.Color == EnemyColor.Red && !board.Grid.Model.IsAttached(mimic.Id), "Live opposite-side coverage permanently converts");
                Require(!board.Grid.Model.MatchesShot(mimic.Id, EnemyColor.Yellow), "Permanent conversion removes Yellow vulnerability");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var group = board.Add(EnemyColor.Red, 1, 3);
                board.Add(EnemyColor.Red, 1, 4);
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, true);
                var host = board.Add(EnemyColor.Red, 3, 3);
                var diagonalMimic = board.Add(EnemyColor.Yellow, 2, 5, true);
                var diagonalHost = board.Add(EnemyColor.Red, 3, 5);
                board.Copy(mimic, host, rate);
                board.Copy(diagonalMimic, diagonalHost, rate);
                Require(board.Grid.Combat.ClearMatchingChain(group.Id, EnemyColor.Red) == 2,
                    "Only the two connected Red enemies are destroyed");
                Require(!board.Grid.Model.IsAttached(mimic.Id) && board.Grid.View(host.Id) == host &&
                    mimic.Color == EnemyColor.Yellow && !board.Grid.HasColorClearBar(EnemyColor.Yellow),
                    "Adjacent special fully reveals while its host survives");
                Require(mimic.Visuals.Body.color == Color.white, "Adjacent special starts the host-loss reveal flash");
                for (int i = 0; i < rate; i++)
                {
                    mimic.GetComponent<EnemyPresentation>().Tick(1f / rate, EnemyColor.Yellow, 0);
                    diagonalMimic.GetComponent<EnemyPresentation>().Tick(1f / rate, EnemyColor.Red, 0);
                    Require(diagonalMimic.Visuals.Body.color == EnemyPalette.Get(EnemyColor.Red),
                        $"Diagonally adjacent special never flashes (rate={rate}, frame={i})");
                }
                Require(mimic.Visuals.Body.color == EnemyPalette.Get(EnemyColor.Yellow) &&
                    !board.Grid.Model.IsAttached(mimic.Id), "Adjacent special remains revealed after the host-loss flash");
                Require(board.Grid.Model.IsAttached(diagonalMimic.Id) && board.Grid.View(diagonalHost.Id) == diagonalHost,
                    "Diagonally adjacent special retains its disguise and surviving host");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (bool interrupted in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var firstRed = board.Add(EnemyColor.Red, 0, 3);
                board.Add(EnemyColor.Red, 1, 3);
                var first = board.Add(EnemyColor.Yellow, 2, 3, true);
                var middle = board.Add(EnemyColor.Yellow, 3, 3, true);
                var last = board.Add(EnemyColor.Yellow, 4, 3, true);
                var lastHost = board.Add(EnemyColor.Red, 4, 4);
                board.Copy(last, lastHost, rate);
                if (interrupted)
                {
                    board.Copy(middle, board.Add(EnemyColor.Blue, 3, 2), rate);
                    board.Copy(first, board.Add(EnemyColor.Red, 2, 4), rate);
                }
                else
                {
                    board.Copy(middle, last, rate);
                    board.Copy(first, middle, rate);
                }
                Require(board.Grid.Combat.ClearMatchingChain(firstRed.Id, EnemyColor.Red) == 2,
                    "Only the original Red chain is destroyed");
                var mimics = new[] { first, middle, last };
                var copiedColors = new[] { EnemyColor.Red, interrupted ? EnemyColor.Blue : EnemyColor.Red, EnemyColor.Red };
                for (int index = 0; index < mimics.Length; index++)
                {
                    var mimic = mimics[index];
                    var copiedColor = copiedColors[index];
                    bool shouldReveal = index == 0 || !interrupted;
                    var finalColor = shouldReveal ? EnemyColor.Yellow : copiedColor;
                    if (shouldReveal)
                        Require(mimic.Visuals.Body.color == Color.white, "Connected special starts the host-loss reveal flash");
                    for (int frame = 0; frame < rate; frame++)
                    {
                        mimic.GetComponent<EnemyPresentation>().Tick(1f / rate, finalColor, 0);
                        if (!shouldReveal)
                            Require(mimic.Visuals.Body.color == EnemyPalette.Get(copiedColor),
                                "Different-color mimic interrupts the reveal chain");
                    }
                    Require(mimic.Visuals.Body.color == EnemyPalette.Get(finalColor) &&
                        board.Grid.Model.IsAttached(mimic.Id) != shouldReveal,
                        $"Reveal follows connected same-color special mimics only (interrupted={interrupted}, index={index}, rate={rate})");
                }
                cases++;
            }
            foreach (int hostCount in new[] { 1, 2, 3 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, true);
                var hosts = new GridEnemy[hostCount];
                for (int i = 0; i < hostCount; i++) hosts[i] = board.Add(EnemyColor.Blue, 3 + i, 3);
                board.Copy(mimic, hosts[0], 60);
                var perimeter = board.Grid.GroupShield;
                int expectedEdges = hostCount == 1 ? 4 : 2 * (hostCount + 1) + 2;
                Require(perimeter.Protects(mimic.Id) && perimeter.EdgeCount == expectedEdges && perimeter.ContourCount == 1,
                    "Yellow special shield is square and merges with adjacent Blue perimeter cells");
                Require(!mimic.Visuals.Root.Find("Shield").GetComponent<SpriteRenderer>().enabled,
                    "Square perimeter replaces the mimic's circular shield renderer");
                var mesh = perimeter.GetComponentInChildren<MeshFilter>().sharedMesh;
                Require(mesh.vertexCount == expectedEdges * 9, "Mixed-color boundaries share the same corner vertices without seams");
                bool yellow = false, blue = false;
                foreach (var tint in mesh.colors)
                {
                    yellow |= tint.a > .9f && tint.b < .5f;
                    blue |= tint.a > .9f && tint.b > .9f;
                }
                Require(yellow && (hostCount == 1 || blue), "Perimeter retains yellow and blue segments in a connected contour");
                var origin = mimic.transform.position + Vector3.down * 2;
                Require(perimeter.FindHit(origin, 0, 4, .03f, out int yellowOwner, out _, EnemyColor.Blue) && yellowOwner == mimic.Id,
                    "Blue collides with the Yellow portion of the shared shield");
                Require(!perimeter.FindHit(origin, 0, 4, .03f, out _, out _, EnemyColor.Yellow),
                    "Yellow passes the Yellow portion without hitting removed internal seams");
                if (hostCount > 1)
                {
                    var hostOrigin = hosts[0].transform.position + Vector3.down * 2;
                    Require(!perimeter.FindHit(hostOrigin, 0, 4, .03f, out _, out _, EnemyColor.Blue) &&
                        perimeter.FindHit(hostOrigin, 0, 4, .03f, out _, out _, EnemyColor.Yellow),
                        "The connected Blue portion retains Blue immunity and Yellow deflection");
                }
                board.Grid.Combat.ResolveTongueHit(mimic.Id, EnemyColor.Yellow);
                Require(perimeter.EdgeCount == (hostCount == 3 ? 8 : 0), "Removal closes the remaining shield or removes unsupported shielding");
                cases++;
            }
            using (var board = new Board(prefabs, missile, shield))
            {
                var host = board.Add(EnemyColor.Blue, 3, 3);
                var right = board.Add(EnemyColor.Yellow, 2, 3, true);
                var left = board.Add(EnemyColor.Yellow, 1, 3, true);
                board.Copy(right, host, 60); board.Copy(left, right, 60);
                Require(board.Grid.GroupShield.ContourCount == 1 && board.Grid.GroupShield.EdgeCount == 6 &&
                    board.Grid.GroupShield.Protects(left.Id) && board.Grid.GroupShield.Protects(right.Id),
                    "Adjacent Yellow special shields form one rectangle with no shared dividing edge");
                cases++;
            }
            using (var board = new Board(prefabs, missile, shield))
            {
                var host = board.Add(EnemyColor.Blue, 2, 2);
                board.Add(EnemyColor.Blue, 3, 2);
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, true);
                board.Copy(mimic, host, 60);
                var perimeter = board.Grid.GroupShield;
                Require(perimeter.EdgeCount == 8 && perimeter.ContourCount == 1, "Mixed L-shaped shields share a concave contour");
                var origin = board.Grid.transform.TransformPoint(board.Grid.CellPosition(2, 4));
                Require(perimeter.FindHit(origin, 0, 4, .03f, out _, out float distance, EnemyColor.Yellow) && distance > 1.8f,
                    "No internal horizontal seam catches a Yellow shot after its friendly Yellow boundary");
                foreach (var vertex in perimeter.GetComponentInChildren<MeshFilter>().sharedMesh.vertices)
                    Require(!float.IsNaN(vertex.x) && !float.IsNaN(vertex.y), "Concave mixed corners remain finite");
                cases++;
            }
            foreach (EnemyColor color in new[] { EnemyColor.Red, EnemyColor.Blue, EnemyColor.Green, EnemyColor.Purple, EnemyColor.Orange })
            foreach (bool special in new[] { false, true })
            foreach (bool extraYellow in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, special);
                if (extraYellow) board.Add(EnemyColor.Yellow, 0, 0);
                var player = board.Player(mimic.transform.position.x);
                player.Combat.RefreshColor();
                Require(player.Combat.Colors.ReadyColor == EnemyColor.Yellow, "Player begins Yellow before hosts arrive");
                var host = board.Add(color, 3, 3);
                if (color != EnemyColor.Orange) board.Add(color, 4, 3);
                var ability = mimic.GetComponent<EnemyAbilities>();
                ability.Suspended = false; Require(ability.BeginImitation(host), "Color-hold fixture starts copying");
                player.Combat.RefreshColor();
                Require(player.Combat.Colors.ReadyColor == EnemyColor.Yellow && player.Combat.DisplayColor == EnemyPalette.Get(EnemyColor.Yellow),
                    "Beginning a copy never replaces a held Yellow, including the last Yellow");
                if (!special)
                {
                    ability.Tick(EnemyAbilities.DefaultImitationSeconds * .5f);
                    player.Combat.RefreshColor();
                    Require(player.Combat.Colors.ReadyColor == EnemyColor.Yellow && board.Grid.Model.SelectablePlayerColors().Contains(EnemyColor.Yellow) &&
                        board.Grid.PlayerColorWeights().ContainsKey(EnemyColor.Yellow), "Yellow remains selected and selectable during windup");
                    ability.Tick(EnemyAbilities.DefaultImitationSeconds * .5f + .001f);
                }
                ability.Suspended = true; player.Combat.RefreshColor();
                Require(player.Combat.Colors.ReadyColor == EnemyColor.Yellow && player.Combat.DisplayColor == EnemyPalette.Get(EnemyColor.Yellow),
                    "Completed copying and new host shields preserve the held Yellow");
                board.Add(EnemyColor.Green, 0, 6);
                board.Grid.Combat.ResolveTongueHit(mimic.Id, EnemyColor.Yellow);
                player.Combat.RefreshColor();
                Require(player.Combat.Colors.ReadyColor == EnemyColor.Yellow,
                    "The player holds Yellow even when the last actual Yellow is gone");
                cases++;
            }
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 3);
                var player = board.Player(yellow.transform.position.x); player.Combat.RefreshColor();
                Require(player.Combat.Colors.ReadyColor == EnemyColor.Yellow, "Conversion control begins Yellow");
                var host = board.Add(EnemyColor.Red, 1, 3); board.Add(EnemyColor.Red, 3, 3);
                board.Copy(yellow, host, 60); player.Combat.RefreshColor();
                Require(board.Grid.Model.ColorCount(EnemyColor.Yellow) == 0 && player.Combat.Colors.ReadyColor == EnemyColor.Yellow &&
                    player.Combat.Fire() && player.Combat.ReturnColorPreview == EnemyColor.Red,
                    "Permanent conversion affects the next choice while the player still fires Yellow");
                cases++;
            }
            foreach (bool chained in new[] { false, true })
            foreach (int hostCount in new[] { 2, 3 })
            foreach (int rate in new[] { 30, 60, 120 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var first = board.Add(EnemyColor.Yellow, 0, 3);
                var second = board.Add(EnemyColor.Yellow, 1, 3);
                var third = board.Add(EnemyColor.Yellow, 2, 3);
                var reds = new GridEnemy[hostCount];
                for (int i = 0; i < hostCount; i++) reds[i] = board.Add(EnemyColor.Red, 3 + i, 3);
                board.Grid.RefreshSpecials();
                board.Copy(third, reds[0], rate);
                if (chained) { board.Copy(second, third, rate); board.Copy(first, second, rate); }
                foreach (var red in reds) Require(red.IsSpecial, "yyyrr promotes its two reds while the third Yellow copies Red");
                var redShot = new GameObject("yyyrr red shot", typeof(LineRenderer), typeof(TongueShot)).GetComponent<TongueShot>();
                redShot.transform.SetParent(board.Grid.transform, false);
                redShot.transform.position = new Vector3(third.transform.position.x, -4.6f, 0);
                Require(redShot.TryFire(EnemyColor.Red, 10), "yyyrr fires an actual Red tongue");
                for (int frame = 0; frame < rate && board.Grid.Model.IsAttached(third.Id); frame++) redShot.Tick(1f / rate, board.Grid);
                Require(!board.Grid.Model.IsAttached(third.Id) && redShot.Active && !redShot.Retracting,
                    "An actual Red tongue reveals the third Yellow and keeps extending");
                foreach (var red in reds)
                {
                    Require(red.IsSpecial == (hostCount >= 3), "Revealing yyyrr immediately demotes the real red pair, including chained copies");
                    Require(red.Visuals.Body.sprite == board.Grid.GetComponent<EnemyRowSpawner>().AppearanceSprite(EnemyColor.Red, hostCount >= 3),
                        "The red pair visibly returns to regular ship artwork on the reveal frame");
                }
                foreach (var yellow in new[] { first, second, third })
                    Require(board.Grid.View(yellow.Id) == yellow && yellow.Color == EnemyColor.Yellow && !board.Grid.Model.IsAttached(yellow.Id),
                        "Revealing the bridge Yellow preserves all Yellows and detaches copies with no path to a real host");
                for (int frame = 0; frame < rate / 6; frame++)
                {
                    board.Grid.RefreshSpecials(); board.Grid.RefreshMimicCoverage();
                    foreach (var red in reds) Require(red.IsSpecial == (hostCount >= 3),
                        "yyyrr reveals back to two regular reds; yyyrrr keeps three special reds without phantom support");
                }
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (bool shieldActive in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var lower = board.Add(EnemyColor.Yellow, 2, 3, true);
                var upper = board.Add(EnemyColor.Yellow, 2, 2, true);
                var lowerHost = board.Add(EnemyColor.Blue, 3, 3);
                var upperHost = board.Add(EnemyColor.Blue, 3, 2);
                board.Copy(lower, lowerHost, rate, finishShields: false);
                board.Copy(upper, upperHost, rate, finishShields: false);
                foreach (var mimic in new[] { lower, upper })
                {
                    TickAbility(mimic, EnemyAbilities.DefaultShieldTraceSeconds * (shieldActive ? 1 : .5f));
                    var ability = mimic.GetComponent<EnemyAbilities>();
                    Require(ability.IsDisguised && ability.ShieldActive == shieldActive &&
                        ability.IsTracingShield != shieldActive, "Blue mimics have the intended shield state before firing");
                }
                board.Grid.GroupShield.Refresh(board.Grid);
                var player = board.Player(lower.transform.position.x);
                var tongue = player.Tongue;
                Require(tongue.TryFire(EnemyColor.Blue, 10), "Fire a Blue shot at two special Blue mimics");
                for (int frame = 0; tongue.Active && !tongue.Retracting && frame < rate * 2; frame++)
                    tongue.Tick(1f / rate, board.Grid);
                Require(tongue.Active && tongue.Retracting && tongue.IsDeflected == shieldActive && player.Survival.Stunned == shieldActive,
                    "Only fully active shields cause a deflected, stunned return");
                Require(tongue.RevealedYellow != shieldActive &&
                    board.Grid.Model.IsAttached(lower.Id) == shieldActive && board.Grid.Model.IsAttached(upper.Id) == shieldActive,
                    "Charging mimics reveal on contact; protected mimics retain their disguises");
                if (!shieldActive)
                    Require(tongue.Length > upper.HitBounds.max.y - tongue.transform.position.y,
                        "The Blue tongue passes beyond both charging mimics");
                Require(board.Grid.View(lower.Id) == lower && board.Grid.View(upper.Id) == upper &&
                    board.Grid.View(lowerHost.Id) == lowerHost && board.Grid.View(upperHost.Id) == upperHost,
                    "Both shield states preserve the mimics and their hosts");
                tongue.Tick(100, board.Grid);
                Require(!tongue.Active && !player.Survival.Stunned, "The return completes and releases any stun");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (int finish in new[] { 0, 1, 2 })
            foreach (bool multiple in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var host = board.Add(EnemyColor.Red, 3, 3);
                var player = board.Player(board.Grid.CellPosition(2, 3).x); player.Combat.RefreshColor();
                var mimic = board.Add(EnemyColor.Yellow, 2, 3, true); board.Copy(mimic, host, rate);
                GridEnemy upper = null;
                if (multiple)
                {
                    upper = board.Add(EnemyColor.Yellow, 2, 2, true);
                    board.Copy(upper, board.Add(EnemyColor.Red, 3, 2), rate);
                }
                var session = board.Session(player);
                // This synchronous fixture advances abilities with elapsed seconds, independently of live music.
                var music = board.Grid.GetComponent<GameplayMusicPlayer>();
                music.Source.Stop(); music.Source.clip = null;
                bool hitBehind = finish == 1;
                var behind = finish == 0 ? null : board.Add(hitBehind ? EnemyColor.Red : EnemyColor.Blue, 2, 0);
                if (finish == 2)
                {
                    var blue = behind.GetComponent<EnemyAbilities>();
                    blue.Suspended = false; blue.Tick(blue.CooldownRemaining + EnemyAbilities.DefaultShieldTraceSeconds); blue.Suspended = true;
                    Require(blue.ShieldActive, "A regular Blue shield is active beyond the reveal");
                }
                for (int i = 0; i < 4; i++)
                { session.Progress.BeginShot(); session.Progress.RegisterShotColor(EnemyColor.Green); session.Progress.FinishShot(true); }
                session.Tick(0);
                var tongue = player.Tongue;
                int retractions = 0;
                Action<bool> retracting = hit =>
                {
                    retractions++;
                    Require(tongue.Length > mimic.HitBounds.max.y - tongue.transform.position.y && hit == hitBehind,
                        "The tongue passes entirely beyond the revealed Yellow before its one return");
                };
                player.Combat.ShotRetractionStarted += retracting;
                var observation = new PlaytestObservation(board.Grid, player);
                Require(observation.At(player.transform.position.x) == (hitBehind ? 1 : 0) && board.Grid.Model.IsAttached(mimic.Id),
                    "Shot estimates pass through disguised Yellows without revealing them");
                Require(player.Combat.Fire(), "Combo fixture fires a Red reveal shot");
                for (int frame = 0; tongue.Active && frame < rate * 2; frame++) tongue.Tick(1f / rate, board.Grid);
                player.Combat.ShotRetractionStarted -= retracting;
                Require(!tongue.Active && retractions == 1 && tongue.RevealedYellow && tongue.HitRegularShield == (finish == 2) &&
                    !board.Grid.Model.IsAttached(mimic.Id) && (upper == null || !board.Grid.Model.IsAttached(upper.Id)) &&
                    session.Progress.ComboStreak == (hitBehind ? 5 : 0) && session.Progress.Score == (hitBehind ? 50 : 0) &&
                    session.Progress.EnemiesCleared == (hitBehind ? 1 : 0) && session.Hud.ComboBreak.Active != hitBehind,
                    "One or more reveals pass through; only an actual matching hit preserves the combo" +
                    $" (rate={rate}, finish={finish}, multiple={multiple}, combo={session.Progress.ComboStreak}, score={session.Progress.Score}," +
                    $" kills={session.Progress.EnemiesCleared}, break={session.Hud.ComboBreak.Active}, revealed={tongue.RevealedYellow}, shield={tongue.HitRegularShield}, returns={retractions})");
                Require(board.Grid.View(mimic.Id) == mimic && board.Grid.View(host.Id) == host &&
                    (behind == null || (board.Grid.View(behind.Id) == null) == hitBehind), "Reveals preserve enemies; only the later matching target dies");
                player.transform.position = new Vector3(10, -4.6f, 0);
                Require(player.Combat.Fire() && !tongue.RevealedYellow && !tongue.HitRegularShield, "New shot resets reveal and shield flags");
                tongue.Tick(2, board.Grid);
                Require(session.Progress.ComboStreak == 0 && session.Hud.ComboBreak.Active, "The next genuine miss still breaks the combo");
                cases++;
            }
            Debug.Log("Mimic contract passed: " + cases + " cases for grouping, shots, tiers, target pool, coverage and permanent conversion.");
            return cases;
        }

        private static void TickAbility(GridEnemy enemy, float seconds)
        {
            var ability = enemy.GetComponent<EnemyAbilities>();
            ability.Suspended = false; ability.Tick(seconds); ability.Suspended = true;
        }

        private static bool Hue(Color color, EnemyColor expected)
        {
            if (expected == EnemyColor.Blue) return color.b > color.r + .18f;
            if (expected == EnemyColor.Green) return color.g > color.r + .12f && color.g > color.b + .12f;
            return color.r > color.b + .18f && color.g > color.b + .18f;
        }

        private static void CheckEffectPixels(Renderer source, int mask, EnemyColor host)
        {
            var root = new GameObject("Copied effect render check");
            var mesh = new Mesh();
            var texture = new RenderTexture(32, 32, 16);
            var pixels = new Texture2D(32, 32, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                var quad = new GameObject("Effect sample", typeof(MeshFilter), typeof(MeshRenderer));
                quad.transform.SetParent(root.transform); quad.layer = 31;
                quad.transform.position = new Vector3(1000, 1000, 0);
                mesh.vertices = new[] { new Vector3(-.8f, -.8f), new Vector3(.8f, -.8f), new Vector3(-.8f, .8f), new Vector3(.8f, .8f) };
                mesh.uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one };
                mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
                mesh.triangles = new[] { 0, 1, 2, 2, 1, 3 };
                quad.GetComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = quad.GetComponent<MeshRenderer>(); renderer.sharedMaterial = source.sharedMaterial;
                var block = new MaterialPropertyBlock(); source.GetPropertyBlock(block);
                block.SetVector("_EffectCenter", quad.transform.position);
                block.SetTexture("_MainTex", Texture2D.whiteTexture); block.SetColor("_Color", Color.white);
                renderer.SetPropertyBlock(block);
                var camera = new GameObject("Effect sample camera", typeof(Camera)).GetComponent<Camera>();
                camera.transform.SetParent(root.transform); camera.transform.position = new Vector3(1000, 1000, -10);
                camera.orthographic = true; camera.orthographicSize = 1; camera.aspect = 1;
                camera.cullingMask = 1 << 31; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = Color.black;
                camera.targetTexture = texture;
                foreach (int rotation in new[] { 0, 90, 180 })
                {
                    quad.transform.rotation = Quaternion.Euler(0, 0, rotation);
                    camera.Render(); RenderTexture.active = texture;
                    pixels.ReadPixels(new Rect(0, 0, 32, 32), 0, 0); pixels.Apply();
                    foreach (int x in new[] { 8, 24 })
                    foreach (int y in new[] { 8, 24 })
                    {
                        bool covered = (mask & (x < 16 ? 1 : 2)) != 0 || (mask & (y > 16 ? 4 : 8)) != 0;
                        Require(Hue(pixels.GetPixel(x, y), covered ? host : EnemyColor.Yellow),
                            $"Rendered ability quadrant matches the body in world space (mask={mask}, rotation={rotation}, x={x}, y={y})");
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(mesh);
                UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(pixels);
            }
        }

        private static int RunAbilityVisuals(GameObject[] prefabs, GameObject missile, Sprite shield)
        {
            int cases = 0;
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (EnemyColor color in new[] { EnemyColor.Blue, EnemyColor.Green })
            foreach (int mask in new[] { 1, 2, 4, 8, 5, 6, 9, 10 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 4);
                GridEnemy target = null;
                foreach (var side in new[] { (1,-1,0), (2,1,0), (4,0,-1), (8,0,1) })
                    if ((mask & side.Item1) != 0) target = board.Add(color, 2 + side.Item2, 4 + side.Item3);
                board.Copy(yellow, target, rate);
                Renderer effect;
                if (color == EnemyColor.Blue)
                {
                    TickAbility(yellow, yellow.GetComponent<EnemyAbilities>().CooldownRemaining + EnemyAbilities.DefaultShieldTraceSeconds);
                    effect = yellow.Visuals.Root.Find("Shield").GetComponent<SpriteRenderer>();
                    Require(yellow.GetComponent<EnemyAbilities>().ShieldActive && effect.enabled,
                        "Split-color regular Blue shield still activates normally");
                }
                else
                {
                    var presentation = yellow.GetComponent<EnemyPresentation>();
                    presentation.MovementPulse(-1, .5f); presentation.Tick(.2f, color, 0);
                    presentation.SendMessage("LateUpdate");
                    effect = yellow.Visuals.Root.Find("Green movement arrow/Green arrow green rim").GetComponent<MeshRenderer>();
                    Require(effect.enabled && !yellow.IsSpecial && !yellow.GetComponent<EnemyAbilities>().GreenTempoActive,
                        "A regular Green mimic keeps its directional arrow and regular ability tier");
                }
                Require(effect.sharedMaterial.shader.name == "CandyCruisers/MimicAbility", "Copied effects use the shared quadrant shader");
                if (rate == 60) CheckEffectPixels(effect, mask, color);
                if (color == EnemyColor.Blue)
                    Require(board.Grid.Combat.ResolveTongueHit(yellow.Id, EnemyColor.Red) == EnemyGridCombat.TongueHitResult.ShieldAbsorbed &&
                        board.Grid.View(yellow.Id) == yellow, "Changing shield colors preserves ordinary shield absorption");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (EnemyColor color in new[] { EnemyColor.Red, EnemyColor.Green, EnemyColor.Blue })
            using (var board = new Board(prefabs, missile, shield))
            {
                var mimic = board.Add(EnemyColor.Yellow, 2, 4, true);
                var host = board.Add(color, 3, 4); board.Copy(mimic, host, rate);
                var ability = mimic.GetComponent<EnemyAbilities>();
                if (color == EnemyColor.Red)
                {
                    var before = new System.Collections.Generic.HashSet<int>();
                    foreach (var old in UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None)) before.Add(old.GetInstanceID());
                    TickAbility(mimic, ability.CooldownRemaining + .001f);
                    EnemyMissile fired = null;
                    foreach (var candidate in UnityEngine.Object.FindObjectsByType<EnemyMissile>(FindObjectsSortMode.None))
                        if (!before.Contains(candidate.GetInstanceID())) fired = candidate;
                    Require(fired != null && fired.Aimed, "Special Red mimic retains its aimed missile behavior");
                    fired.SetTarget(null);
                    Require(Hue(fired.GetComponent<SpriteRenderer>().color, EnemyColor.Yellow), "Yellow missile tint survives a visual refresh");
                    UnityEngine.Object.DestroyImmediate(fired.gameObject);
                }
                else if (color == EnemyColor.Green)
                {
                    TickAbility(mimic, ability.CooldownRemaining + .001f);
                    TickAbility(mimic, AbilityBeatClock.DefaultBeatSeconds + .001f);
                    var arrow = mimic.Visuals.Root.Find("Green movement arrow/Green arrow green rim").GetComponent<MeshRenderer>();
                    Require(ability.GreenTempoActive && arrow.enabled, "Yellow tempo arrow still activates the special Green ability");
                    CheckEffectPixels(arrow, 0, EnemyColor.Yellow);
                    mimic.GetComponent<EnemyPresentation>().TempoDown();
                    var fall = UnityEngine.Object.FindFirstObjectByType<GreenTempoFall>();
                    Require(fall != null, "Special Green mimic supplies a falling tempo arrow");
                    fall.Tick(.1f);
                    CheckEffectPixels(fall.transform.Find("Green arrow green rim").GetComponent<MeshRenderer>(), 0, EnemyColor.Yellow);
                    UnityEngine.Object.DestroyImmediate(fall.gameObject);
                }
                else
                {
                    board.Add(EnemyColor.Blue, 4, 4); board.Grid.RefreshSpecials();
                    FinishSpecialShields(board.Grid);
                    var band = board.Grid.GroupShield.GetComponentInChildren<MeshFilter>().sharedMesh;
                    bool saturatedBlue = false, saturatedYellow = false, darkEdge = false, brightEdge = false;
                    foreach (var tint in band.colors)
                    {
                        saturatedBlue |= tint.a > .9f && tint.b > tint.r + .5f;
                        saturatedYellow |= tint.a > .9f && tint.r > tint.b + .5f;
                        darkEdge |= tint.a > .9f && tint.maxColorComponent < .3f;
                        brightEdge |= tint.a > .9f && Mathf.Min(tint.r, Mathf.Min(tint.g, tint.b)) > .7f;
                    }
                    Require(saturatedBlue && saturatedYellow && darkEdge && brightEdge && board.Grid.GroupShield.ContourCount == 1,
                        $"Joined shields retain saturated colors and keylines (blue={saturatedBlue}, yellow={saturatedYellow}, dark={darkEdge}, bright={brightEdge}, contours={board.Grid.GroupShield.ContourCount})");
                }
                cases++;
            }
            foreach (bool special in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
#if UNITY_EDITOR
                bool previous = SpawnOverride.Enabled; int types = SpawnOverride.Types;
#endif
                try
                {
#if UNITY_EDITOR
                    SpawnOverride.Enabled = true; SpawnOverride.Types = 1 << (int)EnemyColor.Red;
#endif
                    var mimic = board.Add(EnemyColor.Yellow, 2, 4, special);
                    board.Copy(mimic, board.Add(EnemyColor.Purple, 3, 4), 60);
                    var summoner = mimic.GetComponent<EnemyAbilities>();
                    summoner.Suspended = false;
                    var spawner = board.Grid.GetComponent<EnemyRowSpawner>();
                    Require(summoner.BeginSummoning(), "Copied Purple begins the actual summoning ability");
                    var portal = board.Grid.GetComponentInChildren<SummonPortal>();
                    var glow = mimic.Visuals.Root.Find("Purple summon flash glow").GetComponent<LineRenderer>();
                    var rift = portal.GetComponent<LineRenderer>();
                    Require(glow.enabled && rift.enabled, "Both copied Purple summon effects are visible");
                    if (special) Require(Hue(glow.startColor, EnemyColor.Yellow) && Hue(rift.startColor, EnemyColor.Yellow),
                        "Special Purple mimic gives both its flash and the incoming portal Yellow accents");
                    else Require(glow.startColor.b > .9f && rift.startColor.b > rift.startColor.g &&
                        glow.sharedMaterial.shader.name != "CandyCruisers/YellowAttachment",
                        "Regular Purple mimic retains the ordinary Purple flash");
                    var summoned = spawner.CompleteSummon(portal);
                    Require(summoned != null && board.Grid.Model.Find(summoned.Id).Color == summoned.Color,
                        "Copied Purple keeps the spawned enemy's true color");
                    var body = summoned.Visuals.Body.color; var expected = EnemyPalette.Get(summoned.Color);
                    Require(Vector3.Distance(new Vector3(body.r, body.g, body.b), new Vector3(expected.r, expected.g, expected.b)) < .001f,
                        "Portal tint preserves the incoming enemy's own body color");
                }
                finally
                {
#if UNITY_EDITOR
                    SpawnOverride.Enabled = previous; SpawnOverride.Types = types;
#endif
                }
                cases++;
            }
            return cases;
        }

        private static int RunHostJunctions(GameObject[] prefabs, GameObject missile, Sprite shield)
        {
            int cases = 0;
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (bool mirrored in new[] { false, true })
            foreach (bool chooseBelow in new[] { false, true })
            foreach (int hitIndex in new[] { 0, 1, 2, 3 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var cells = new GridEnemy[2, 6];
                string[] rows = { "rygggg", "grrggg" };
                for (int row = 0; row < 2; row++)
                for (int column = 0; column < 6; column++)
                {
                    char cell = rows[row][column];
                    cells[row, column] = board.Add(cell == 'r' ? EnemyColor.Red : cell == 'y' ? EnemyColor.Yellow : EnemyColor.Green,
                        mirrored ? 5 - column : column, row);
                }
                var yellow = cells[0, 1];
                board.Copy(yellow, chooseBelow ? cells[1, 1] : cells[0, 0], rate);
                int expectedMask = (mirrored ? 2 : 1) | 8;
                Require(board.Grid.Model.HostCoverage(yellow.Id) == expectedMask &&
                    yellow.GetComponent<EnemyPresentation>().HostMask == expectedMask,
                    "rygggg/grrggg automatically connects Yellow to both neighboring Reds, whichever host it selects");
                var sides = yellow.Visuals.Body.sharedMaterial.GetVector("_HostSides");
                Require(sides == new Vector4(mirrored ? 0 : 1, mirrored ? 1 : 0, 0, 1),
                    "The body shader colors the host-facing half and lower half Red, leaving one Yellow quarter");
                Require(board.Grid.Model.HostGroup(yellow.Id).Count == 3 && yellow.Color == EnemyColor.Yellow && !yellow.IsSpecial,
                    "Yellow joins all three real Reds without joining adjacent Greens or changing its own tier");
                var hits = new[] { cells[0, 0], cells[1, 1], cells[1, 2], yellow };
                board.Grid.Combat.ResolveTongueHit(hits[hitIndex].Id, EnemyColor.Red);
                foreach (var member in hits)
                    Require(board.Grid.View(member.Id) == null,
                        "A Red hit anywhere in the junction clears Yellow and every connected Red branch");
                Require(board.Grid.Model.Count == 8,
                    "Clearing the Red junction preserves all eight neighboring Greens");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (bool opposite in new[] { true, false })
            foreach (int rotation in new[] { 0, 1, 2, 3 })
            foreach (int targetIndex in new[] { 0, 1 })
            for (int shot = 0; shot < (opposite ? 1 : 2); shot++)
            using (var board = new Board(prefabs, missile, shield))
            {
                Vector2Int Rotate(int x, int y)
                {
                    var point = new Vector2Int(x, y);
                    for (int turn = 0; turn < rotation; turn++) point = new Vector2Int(-point.y, point.x);
                    return point;
                }
                GridEnemy Add(EnemyColor color, int x, int y)
                {
                    var point = Rotate(x, y);
                    return board.Add(color, 2 + point.x, 4 + point.y);
                }
                var yellow = Add(EnemyColor.Yellow, 0, 0);
                var hosts = new[] { Add(EnemyColor.Blue, 0, -1), Add(EnemyColor.Blue, opposite ? 0 : -1, opposite ? 1 : 0) };
                var green = Add(EnemyColor.Green, -1, -1);
                GridEnemy red = null, otherGreen = null;
                if (opposite)
                {
                    red = Add(EnemyColor.Red, -1, 0);
                    otherGreen = Add(EnemyColor.Green, -1, 1);
                }
                board.Copy(yellow, hosts[targetIndex], rate);
                if (opposite)
                {
                    Require(yellow.Color == EnemyColor.Blue && !board.Grid.Model.IsAttached(yellow.Id) &&
                        !board.Grid.Model.MatchesShot(yellow.Id, EnemyColor.Yellow),
                        "gb/ry/gb permanently converts to Blue from either vertical host, in every orientation");
                    Require(yellow.IsSpecial && yellow.GetComponent<EnemyAbilities>().AbilityColor == EnemyColor.Blue,
                        "The fully converted Blue joins and promotes the true three-Blue group");
                }
                else
                {
                    int expectedMask = 0;
                    foreach (var host in hosts)
                        expectedMask |= host.Column < yellow.Column ? 1 : host.Column > yellow.Column ? 2 : host.Row < yellow.Row ? 4 : 8;
                    Require(yellow.Color == EnemyColor.Yellow && !yellow.IsSpecial &&
                        yellow.GetComponent<EnemyPresentation>().HostMask == expectedMask &&
                        yellow.GetComponent<EnemyAbilities>().AbilityColor == EnemyColor.Blue,
                        "gb/by gives the regular Yellow three-quarter Blue coverage from either host");
                }
                foreach (var host in hosts)
                    Require(host.IsSpecial && host.Visuals.Body.sprite == board.Grid.GetComponent<EnemyRowSpawner>().AppearanceSprite(EnemyColor.Blue, true),
                        "The Yellow bridges two otherwise separate Blues and promotes both, with special artwork");
                int yellowId = yellow.Id;
                board.Grid.Combat.ResolveTongueHit(yellowId, shot == 1 ? EnemyColor.Yellow : EnemyColor.Blue);
                Require(board.Grid.View(yellowId) == null, "A matching shot destroys the junction enemy");
                foreach (var host in hosts)
                {
                    Require(board.Grid.View(host.Id) == null, "Host-color and Yellow hits destroy both host branches through the regular mimic");
                }
                Require(board.Grid.View(green.Id) == green && !green.IsSpecial &&
                    (red == null || board.Grid.View(red.Id) == red) && (otherGreen == null || board.Grid.View(otherGreen.Id) == otherGreen),
                    "Unrelated neighboring colors never join the copied host group");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (int targetIndex in new[] { 0, 1 })
            foreach (bool reveal in new[] { false, true })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 4, true);
                var hosts = new[] { board.Add(EnemyColor.Red, 2, 3), board.Add(EnemyColor.Red, 1, 4) };
                board.Copy(yellow, hosts[targetIndex], rate);
                Require(hosts[0].IsSpecial && hosts[1].IsSpecial, "A special mimic also promotes both host branches");
                board.Grid.Combat.ResolveTongueHit(yellow.Id, reveal ? EnemyColor.Red : EnemyColor.Yellow);
                foreach (var host in hosts)
                    Require(board.Grid.View(host.Id) == host && !host.IsSpecial,
                        "Revealing or destroying a special junction demotes both disconnected host branches");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (int targetIndex in new[] { 0, 1 })
            foreach (int hitIndex in new[] { 0, 1 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 4);
                var hosts = new[] { board.Add(EnemyColor.Blue, 2, 3), board.Add(EnemyColor.Blue, 1, 4) };
                board.Copy(yellow, hosts[targetIndex], rate);
                int yellowId = yellow.Id;
                board.Grid.Combat.ResolveTongueHit(hosts[hitIndex].Id, EnemyColor.Blue);
                board.Grid.RefreshSpecials();
                Require(board.Grid.View(hosts[0].Id) == null && board.Grid.View(hosts[1].Id) == null &&
                    board.Grid.View(yellowId) == null,
                    "Hitting either host branch destroys the connected regular Yellow and both host branches");
                cases++;
            }
            foreach (int rate in new[] { 30, 60, 120 })
            foreach (int targetIndex in new[] { 0, 1 })
            using (var board = new Board(prefabs, missile, shield))
            {
                var yellow = board.Add(EnemyColor.Yellow, 2, 4);
                board.Add(EnemyColor.Yellow, 3, 4);
                var hosts = new[] { board.Add(EnemyColor.Blue, 2, 3), board.Add(EnemyColor.Blue, 1, 4) };
                board.Copy(yellow, hosts[targetIndex], rate);
                board.Grid.Combat.ResolveTongueHit(yellow.Id, EnemyColor.Green, true);
                Require(board.Grid.Model.Count == 0,
                    "A rainbow hit on the regular junction destroys both host branches and its Yellow group");
                cases++;
            }
            return cases;
        }
    }
}
