using Engine.Components;
using Engine.Entities;
using Engine.Physics;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// Plays the Bone City by itself, for checks; never in the shipped scene. It drives the player through
/// <see cref="DungeonPlayerScript.Driven"/>: walks the "Bot Way N" markers, fights what it sees and drinks potions, and
/// logs one line per event ("BOT ..."), ending with "BOT PASS" or "BOT FAIL reason". With <see cref="Trial"/> it instead
/// kills one skeleton with each listed weapon and logs shots and seconds; with <see cref="Show"/> it just holds that gun
/// with every slot filled.
/// </summary>
public sealed class DungeonBotScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-bot";

    public float Timeout = 300f;
    [Tooltip("Weapon keys with commas between them: each kills one skeleton in turn")]
    public string Trial = "";
    [Tooltip("A gun key: hold it with five attachments and do nothing")]
    public string Show = "";
    [Tooltip("A gun key to start with, instead of only the pistol")]
    public string Gun = "";
    [Tooltip("Start with good weapons and a part full bag, to show the inventory")]
    public bool Arsenal;
    [Tooltip("Close the game a moment after the run has passed or failed (not for recordings)")]
    public bool QuitWhenDone;

    [Tooltip("Points \"x,y,z;x,y,z\" to shoot (or, without a gun in Gun, punch) at in turn, to bring a structure down")]
    public string Demolish = "";
    [Tooltip("The structure gameobject whose state is logged while demolishing")]
    public string Structure = "";

    private DungeonPlayerScript _player;
    private readonly List<Vector3> _route = new(), _path = new();
    private int _way, _step;
    private float _repath, _done = -1f, _stuck, _meleeClock;
    private Vector3 _pathGoal, _lastPosition;
    private bool _finished, _started;
    private int _frame, _trial = -1, _shots, _lastRounds;
    private float _trialStart, _trialWait;
    private PunchEnemyScript _target;
    private BasicEntity _trialEnemy;

    public override void Start()
    {
        _route.Clear();
        _way = 0;
        _finished = _started = false;
        _trial = -1;
        _done = -1f;
        _frame = 0;
        _skipped.Clear();
        _taken.Clear();
        _statusAt = 0f;
        _demolishStart = -1f;
        _logAt = 0f;
    }

    public override void Update()
    {
        _player ??= FindScript<DungeonPlayerScript>(FindGameObject("Player"));
        if (_player == null || _finished) return;
        _frame++;
        if (!_started)
        {
            _started = true;
            for (int i = 1; FindGameObject($"Bot Way {i}") is { } way; i++) _route.Add(way.Position);
            Log($"BOT start seed={DungeonState.Seed} waypoints={_route.Count}");
            if (DungeonItems.Gun(Gun) != null)
            {
                DungeonState.Guns[0] = DungeonItems.NewGun(Gun, Rarity.Rare);
                DungeonState.AddAmmo(DungeonItems.Gun(Gun).Ammo, 999);
            }
        }
        if (Arsenal && _frame == 1) Stock();
        if (Show.Length > 0) { ShowGun(); return; }
        if (Trial.Length > 0) { RunTrial(); return; }
        if (Demolish.Length > 0) { RunDemolish(); return; }

        if (_player.IsDead) { Finish($"FAIL died room={DungeonState.RoomName}"); return; }
        if (Time > Timeout) { Finish($"FAIL timeout room={DungeonState.RoomName} way={_way + 1}"); return; }

        DungeonIntent intent = new() { Aim = _player.Chest + _player.Facing * 4f, Potion = _player.Health < 45f };
        PunchEnemyScript enemy = Nearest(out bool visible);
        if (enemy != null && (visible || Vector3.Distance(enemy.GameObject.Position, _player.Position) < 16f))
            Fight(enemy, visible, ref intent);
        else if (Loot(ref intent)) { }
        else if (FindScript<DungeonChestScript>(FindGameObject("Boss Chest")) is { Opened: true } && !DungeonState.Won && _way >= _route.Count)
            WalkTo(new Vector3(0f, 108f, 1f), 0.3f, ref intent);
        else if (_way < _route.Count)
        {
            if (WalkTo(_route[_way], 1.2f, ref intent)) { _way++; Log($"BOT reached way={_way} t={Time:0.0} hp={_player.Health:0} pops={DungeonState.Pops}"); }
        }
        else
        {
            if (_done < 0f) _done = Time;
            if (Time - _done > 3f) Finish($"PASS t={Time:0.0} hp={_player.Health:0} pops={DungeonState.Pops} kills={DungeonState.Kills}");
        }
        _player.Driven = intent;
        if (Time < _statusAt) return;
        _statusAt = Time + 15f;
        Log($"BOT status t={Time:0} at=({_player.Position.X:0.0},{_player.Position.Y:0.0}) way={_way + 1} " +
            (enemy == null ? "no enemy" : $"enemy=({enemy.GameObject.Position.X:0.0},{enemy.GameObject.Position.Y:0.0}) seen={visible}") +
            $" wants={_wanted?.GetType().Name} boss={DungeonState.BossHealth:0.00} rounds={DungeonState.Gun?.Rounds}+{DungeonState.Rounds(DungeonState.Gun?.Gun.Ammo ?? AmmoType.Light)}" +
            (enemy == null ? "" : $" torso={enemy.WoundOf(global::Engine.Components.BodyRegion.Torso):0} head={enemy.WoundOf(global::Engine.Components.BodyRegion.Head):0} armour={enemy.ArmorLeft:0}"));
    }

    private float _statusAt, _unseen, _side = 1f;
    private IDungeonUsable _wanted;
    private float _wantedSince;
    private readonly HashSet<IDungeonUsable> _skipped = new();

    // Walks to a chest or to an item worth having and uses it.
    private bool Loot(ref DungeonIntent intent)
    {
        IDungeonUsable best = null;
        float nearest = 14f;
        foreach (IDungeonUsable usable in DungeonState.Usables)
        {
            if (_skipped.Contains(usable)) continue;
            if (usable is DungeonChestScript { Opened: false, Locked: false } == false &&
                (usable is not DungeonPickupScript.Pickup pickup || !Better(pickup.Item))) continue;
            float distance = Vector3.Distance(usable.Where, _player.Position);
            if (distance >= nearest) continue;
            nearest = distance;
            best = usable;
        }
        if (best == null) return false;
        if (!ReferenceEquals(best, _wanted)) { _wanted = best; _wantedSince = Time; }
        // Something it cannot get to (behind a wall): leave it.
        if (Time - _wantedSince > 8f) { _skipped.Add(best); Log("BOT skipped an unreachable " + best.GetType().Name); return false; }
        if (ReferenceEquals(DungeonState.Focus, best))
        {
            intent.Use = true;
            if (best is DungeonPickupScript.Pickup taken)
            {
                _taken.Add(taken.Item);
                Log($"BOT take {taken.Item.Rarity} {taken.Item.Name}");
            }
        }
        else WalkTo(best.Where, 0.6f, ref intent);
        FitAttachments();
        return true;
    }

    private readonly HashSet<Item> _taken = new();

    private bool Better(Item item)
    {
        if (_taken.Contains(item)) return false;
        switch (item.Kind)
        {
            case ItemKind.Attachment: return DungeonState.Bag.Count < DungeonState.BagSize;
            case ItemKind.Melee: return DungeonItems.MeleeForce(item) > DungeonItems.MeleeForce(DungeonState.Melee) + 1f;
            default:
                Item other = DungeonState.Guns[1];
                if (other == null) return true;
                // Never trade away the last gun that cannot run dry.
                Item held = DungeonState.Gun, spare = DungeonState.Guns[1 - DungeonState.Active];
                if (held.Gun.Ammo == AmmoType.Endless && item.Gun.Ammo != AmmoType.Endless &&
                    spare?.Gun.Ammo != AmmoType.Endless) return false;
                return DungeonItems.Compute(item).Worth > DungeonItems.Compute(DungeonState.Gun).Worth * 1.1f;
        }
    }

    private void FitAttachments()
    {
        foreach (Item attachment in DungeonState.Bag.ToArray())
            if (DungeonState.Gun is { } gun && gun.FittedIn(attachment.Attachment.Slot) == null) DungeonState.Fit(gun, attachment);
    }

    private void Finish(string result)
    {
        _finished = true;
        _player.Driven = default(DungeonIntent);
        Log("BOT " + result);
        global::Engine.Logic.GameFlow.EndRun(result.StartsWith("PASS", System.StringComparison.Ordinal),
            result.Substring(Math.Min(result.Length, 5)));
        if (QuitWhenDone) After(1f, global::Engine.Logic.GameFlow.Quit);
    }

    // The nearest enemy that can be seen; else the nearest within 30 m.
    private PunchEnemyScript Nearest(out bool visible)
    {
        PunchEnemyScript best = null;
        float bestScore = float.MaxValue;
        visible = false;
        foreach (PunchEnemyScript enemy in DungeonState.Enemies())
        {
            float distance = Vector3.Distance(enemy.GameObject.Position, _player.Position);
            if (distance > 30f || enemy.GameObject.Position.Z < -3f) continue;
            bool seen = Sees(enemy);
            float score = distance + (seen ? 0f : 100f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = enemy;
            visible = seen;
        }
        return best;
    }

    private bool Sees(PunchEnemyScript enemy)
    {
        Vector3 to = DungeonCombat.Centre(enemy.GameObject) - _player.Chest;
        float distance = to.Length();
        if (distance < 0.5f) return true;
        return global::Engine.Physics.ScenePhysics.Current?.Raycast(_player.Chest, to / distance, distance, out RaycastHit hit, _player.GameObject) != true
               || hit.GameObject == enemy.GameObject || FindScript<PunchEnemyScript>(hit.GameObject) != null;
    }

    private void Fight(PunchEnemyScript enemy, bool visible, ref DungeonIntent intent)
    {
        Vector3 centre = DungeonCombat.Centre(enemy.GameObject);
        // Only the head finishes the boss once its armour is gone.
        if (enemy.ArmorLeft <= 0f && enemy.TorsoToughness > 1000f)
            centre = DungeonCombat.PartPoint(enemy, global::Engine.Components.BodyRegion.Head);
        Vector3 to = enemy.GameObject.Position - _player.Position;
        to.Z = 0f;
        float distance = to.Length();
        intent.Aim = centre;
        intent.Target = enemy.GameObject;
        // The stronger gun that has rounds.
        for (int i = 0; i < 2; i++)
        {
            Item other = DungeonState.Guns[i];
            if (i == DungeonState.Active || other == null || !Loaded(other)) continue;
            if (DungeonState.Gun is not { } held || !Loaded(held) ||
                DungeonItems.Compute(other).Worth > DungeonItems.Compute(held).Worth) intent.Swap = true;
        }
        FitAttachments();
        Item gun = DungeonState.Gun;
        float range = gun != null ? DungeonItems.Compute(gun).Range : 0f;
        MeleeDef melee = DungeonState.Melee.Melee;
        bool dry = gun == null || !Loaded(gun);

        if (!visible)
        {
            // Behind a building the straight way does not work: after a few seconds, go out into the middle first.
            _unseen += DeltaTime;
            Vector3 goal = enemy.GameObject.Position;
            if (_unseen % 10f > 5f) goal = new Vector3(0f, goal.Y, goal.Z);
            WalkTo(goal, 1f, ref intent);
            return;
        }
        _unseen = 0f;
        if (distance < melee.Reach - 0.2f)
        {
            // Press and release: a heavy attack on armour and big ones.
            float hold = enemy.ArmorLeft > 0f ? 0.45f : 0.1f;
            _meleeClock += DeltaTime;
            intent.Melee = _meleeClock % (hold + 0.25f) < hold;
        }
        else if (!dry && distance < range * 0.8f && (gun.Gun.Blast <= 0f || distance > gun.Gun.Blast + 0.5f))
        {
            intent.Fire = gun.Gun.Automatic || _frame % 10 < 5;
        }
        else if (dry || distance >= range * 0.8f) { WalkTo(enemy.GameObject.Position, 1f, ref intent); return; }

        // Keeps a little distance, and circles so bones miss.
        if (!dry)
        {
            Vector2 away = distance > 1e-3f ? -new Vector2(to.X, to.Y) / distance : Vector2.UnitY;
            var side = new Vector2(-away.Y, away.X) * ((int)(Time / 2.5f) % 2 == 0 ? 1f : -1f);
            intent.Move = distance < 3.5f ? away + side * 0.5f : side * 0.6f;
            // Never off an edge: try the other way round, else towards the enemy, else stand.
            if (!Floor(intent.Move)) intent.Move = distance < 3.5f ? away - side * 0.5f : -side * 0.6f;
            if (!Floor(intent.Move)) intent.Move = Floor(-away) ? -away * 0.4f : Vector2.Zero;
            if (distance < 1.6f) intent.Dash = _player.DashLeft <= 0f && _player.Health < 70f;
        }
    }

    private bool Floor(Vector2 move)
    {
        if (move.LengthSquared() < 1e-4f) return true;
        Vector3 ahead = _player.Position + new Vector3(Vector2.Normalize(move) * 1.4f, 0f);
        return Raycast(ahead, -Vector3.UnitZ, 2.5f, out _);
    }

    private static bool Loaded(Item gun) =>
        gun.Rounds != 0 || gun.Gun.Ammo == AmmoType.Endless || DungeonState.Rounds(gun.Gun.Ammo) > 0;

    private bool WalkTo(Vector3 goal, float near, ref DungeonIntent intent)
    {
        Vector3 flat = goal - _player.Position;
        flat.Z = 0f;
        if (flat.Length() < near) return true;
        _repath -= DeltaTime;
        if (_repath <= 0f || Vector3.DistanceSquared(goal, _pathGoal) > 4f)
        {
            _repath = 0.5f;
            _pathGoal = goal;
            _step = 0;
            if (!FindPath(_player.Feet, goal - new Vector3(0f, 0f, 1f), _path, 0.45f)) _path.Clear();
        }
        Vector3 next = goal;
        while (_step < _path.Count)
        {
            next = _path[_step];
            if (new Vector2(next.X - _player.Position.X, next.Y - _player.Position.Y).Length() > 0.6f) break;
            _step++;
            next = goal;
        }
        var direction = new Vector2(next.X - _player.Position.X, next.Y - _player.Position.Y);
        if (direction.LengthSquared() < 1e-4f) return false;
        direction.Normalize();
        // Stuck against something: step aside for a moment.
        _stuck = Vector3.DistanceSquared(_player.Position, _lastPosition) < 0.0004f ? _stuck + DeltaTime : Math.Max(0f, _stuck - DeltaTime * 2f);
        _lastPosition = _player.Position;
        // Back and to one side, the other side the next time.
        if (_stuck > 0.6f) direction = Vector2.Normalize(new Vector2(-direction.Y, direction.X) * _side - direction * 0.5f);
        if (_stuck > 1.4f) { _stuck = 0f; _side = -_side; }
        intent.Move = direction;
        intent.Aim = _player.Chest + new Vector3(direction * 4f, 0f);
        return false;
    }

    private static void Stock()
    {
        Item shotgun = DungeonItems.NewGun("autoshotgun", Rarity.Legendary);
        foreach (string key in new[] { "choke", "reddot", "drum" }) shotgun.Fitted.Add(DungeonItems.NewAttachment(key, Rarity.Epic));
        Item sniper = DungeonItems.NewGun("sniper", Rarity.Epic);
        sniper.Fitted.Add(DungeonItems.NewAttachment("scope", Rarity.Rare));
        DungeonState.Guns[0] = shotgun;
        DungeonState.Guns[1] = sniper;
        DungeonState.Melee = DungeonItems.NewMelee("scythe", Rarity.Rare);
        DungeonState.AddAmmo(AmmoType.Shells, 99);
        DungeonState.AddAmmo(AmmoType.Heavy, 99);
        string[] bag = { "longbarrel", "skullsight", "quickmag", "bayonet", "grenadetube", "heavystock", "springstock", "compensator", "lightstock" };
        for (int i = 0; i < bag.Length; i++) DungeonState.Bag.Add(DungeonItems.NewAttachment(bag[i], (Rarity)(i % 5)));
        DungeonState.Version++;
    }

    private void ShowGun()
    {
        if (_frame == 2 && DungeonItems.Gun(Show) is { } def)
        {
            Item gun = DungeonItems.NewGun(Show, Rarity.Legendary);
            foreach (string key in new[] { def.Shotgun ? "choke" : "compensator", "reddot", "extended", "foregrip", "heavystock" })
                gun.Fitted.Add(DungeonItems.NewAttachment(key));
            DungeonState.Guns[0] = gun;
        }
        _player.Driven = new DungeonIntent { Aim = _player.Chest + new Vector3(4f, -0.6f, 0f) };
    }

    private float _logAt, _demolishStart = -1f;

    private void RunDemolish()
    {
        if (_demolishStart < 0f) _demolishStart = Time;
        Vector3[] points = Demolish.Split(';').Select(p => p.Split(',').Select(v =>
            float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray()).Select(v => new Vector3(v[0], v[1], v[2])).ToArray();
        float elapsed = Time - _demolishStart;
        Vector3 aim = points[(int)(elapsed / 3f) % points.Length];
        DungeonIntent intent = new() { Aim = aim };
        if (Gun.Length == 0) intent.Melee = elapsed % 1.6f < 0.45f;
        else intent.Fire = DungeonState.Gun.Gun.Automatic || _frame % 10 < 5;
        // After a while: through the hole, if there is one.
        if (Gun.Length == 0 && elapsed > 12f)
            intent = new DungeonIntent { Aim = aim, Move = Vector2.UnitX, Dash = elapsed % 2f < 0.1f };
        _player.Driven = intent;
        var destructible = FindGameObject(Structure)?.GetComponent<DestructibleComponent>();
        if (destructible != null && elapsed >= _logAt)
        {
            _logAt += 2f;
            Log($"BOT demolish t={elapsed:0} integrity={destructible.Integrity:0.00} voxels={destructible.VoxelCount} player=({_player.Position.X:0.0},{_player.Position.Y:0.0})");
        }
        if (elapsed > 30f) Finish("PASS demolish");
    }

    private void RunTrial()
    {
        string[] keys = Trial.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        DungeonIntent intent = new() { Aim = _player.Chest + Vector3.UnitY * 4f };
        if (_trialEnemy == null || _trialWait > 0f)
        {
            _trialWait -= DeltaTime;
            if (_trialEnemy != null && _trialWait <= 0f) { Destroy(_trialEnemy); _trialEnemy = null; }
            else if (_trialEnemy == null && _frame > 20)
            {
                if (++_trial >= keys.Length) { Finish("PASS trial"); return; }
                Arm(keys[_trial]);
                bool melee = DungeonItems.Melee(keys[_trial]) != null;
                _trialEnemy = Instantiate("DungeonSkeleton", _player.Feet + new Vector3(0f, melee ? 1.4f : 6f, 0.05f));
                if (_trialEnemy?.GetComponent<NpcComponent>() is { } npc) npc.Enabled = false;
                _trialStart = Time + 0.5f;
                _shots = 0;
                _target = null;
                _trialWait = 0f;
            }
            _player.Driven = intent;
            return;
        }

        _target ??= FindScript<PunchEnemyScript>(_trialEnemy);
        if (_target == null || Time < _trialStart) { _player.Driven = intent; return; }
        Vector3 aim = DungeonCombat.Centre(_trialEnemy);
        intent.Aim = aim;
        intent.Target = _trialEnemy;
        bool isMelee = DungeonItems.Melee(keys[_trial]) != null;
        if (isMelee)
        {
            bool down = (Time - _trialStart) % 0.4f < 0.08f;
            intent.Melee = down;
        }
        else
        {
            Item gun = DungeonState.Gun;
            intent.Fire = gun.Gun.Automatic || _frame % 10 < 5;
            if (gun.Rounds >= 0 && gun.Rounds < _lastRounds) _shots += _lastRounds - gun.Rounds;
            _lastRounds = gun.Rounds < 0 ? DungeonItems.Compute(gun).Magazine : gun.Rounds;
        }
        float seconds = Time - _trialStart;
        if (_target.State == PunchEnemyScript.EnemyState.Defeated || seconds > 12f)
        {
            bool killed = _target.State == PunchEnemyScript.EnemyState.Defeated;
            Log($"BOT trial {keys[_trial]} {(killed ? "killed" : "NOT KILLED")} shots={_shots} seconds={seconds:0.00} reason={_target.DefeatReason}");
            _trialWait = 1f;
        }
        _player.Driven = intent;
    }

    private void Arm(string key)
    {
        if (DungeonItems.Melee(key) != null)
        {
            DungeonState.Melee = DungeonItems.NewMelee(key);
            DungeonState.Guns[0] = null;
            return;
        }
        DungeonState.Melee = DungeonItems.NewMelee("fists");
        DungeonState.Guns[0] = DungeonItems.NewGun(key);
        DungeonState.Active = 0;
        DungeonState.AddAmmo(DungeonItems.Gun(key).Ammo, 999);
        _lastRounds = DungeonItems.Gun(key).Magazine;
    }
}
