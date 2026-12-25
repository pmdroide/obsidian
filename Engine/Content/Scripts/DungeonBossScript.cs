using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Recources;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// The boss's own moves, next to its <see cref="PunchEnemyScript"/>. Its armour is its health bar. A slam warned by a
/// ring on the floor; below 65 % armour also a charge that stuns it against a wall (double force then); below 30 % also
/// two runners every 12 s. With the armour gone the ordinary limb rules apply.
/// </summary>
public sealed class DungeonBossScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-boss";

    private const float SlamWarning = 0.8f, SlamRadius = 3f, SlamDamage = 28f, ChargeSpeed = 10f, ChargeTime = 1.3f, StunTime = 2f;
    private const int RingPieces = 20;

    private enum Move { Walk, Slam, Ready, Charge, Stunned }

    private PunchEnemyScript _enemy;
    private NpcComponent _npc;
    private readonly BasicEntity[] _ring = new BasicEntity[RingPieces];
    private Move _move;
    private float _timer, _slamCooldown, _chargeCooldown, _summonCooldown;
    private Vector3 _direction;
    private bool _hitPlayer;
    private readonly List<BasicEntity> _summoned = new();

    public override void Start()
    {
        _enemy = FindScript<PunchEnemyScript>(GameObject);
        _npc = GetComponent<NpcComponent>();
        _move = Move.Walk;
        _slamCooldown = 3f;
        _chargeCooldown = 5f;
        _summonCooldown = 2f;
        _summoned.Clear();
        _pops = 0;
        _told = false;
        PunchEnemyScript.AnyPartPopped += OnPopped;
        for (int i = 0; i < RingPieces; i++)
        {
            _ring[i] = Spawn("Cube", Position, "Slam Ring");
            if (_ring[i] == null) continue;
            _ring[i].AddComponent(new MaterialComponent
            {
                MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = 1f, Green = 0.2f, Blue = 0.1f,
                EmissiveStrength = 2f, CastShadows = false,
            });
            _ring[i].WorldTransform.Hidden = true;
        }
    }

    private int _pops;
    private bool _told;

    private void OnPopped(PunchEnemyScript enemy, BodyRegion region)
    {
        if (enemy == _enemy) _pops++;
    }

    public override void Stop()
    {
        PunchEnemyScript.AnyPartPopped -= OnPopped;
        DungeonState.BossHealth = -1f;
    }

    public override void Update()
    {
        if (GameFlow.Paused) return;
        _enemy ??= FindScript<PunchEnemyScript>(GameObject);
        if (_enemy == null) return;
        if (_enemy.State == PunchEnemyScript.EnemyState.Defeated)
        {
            DungeonState.BossHealth = -1f;
            Ring(0f, false);
            return;
        }
        float dt = DeltaTime;
        float armour = _enemy.Armor > 0f ? _enemy.ArmorLeft / _enemy.Armor : 0f;
        // Armour is most of the bar; after it, each limb lost takes a piece until the boss is down.
        DungeonState.BossHealth = armour > 0f ? 0.35f + 0.65f * armour : 0.35f * Math.Max(0.05f, Math.Min(1f - _pops / 4f, 1f - _enemy.WoundOf(BodyRegion.Head) / _enemy.HeadToughness));
        if (armour <= 0f && !_told)
        {
            _told = true;
            DungeonState.Show("ARMOUR BROKEN  -  AIM FOR THE HEAD", 3.5f);
        }
        DungeonState.Version++;
        BasicEntity player = FindGameObject("Player");
        if (player == null) return;
        Vector3 to = player.Position - Position;
        to.Z = 0f;
        float distance = to.Length();
        _timer -= dt;
        _slamCooldown -= dt;
        _chargeCooldown -= dt;

        if (armour < 0.3f && armour > 0f && (_summonCooldown -= dt) <= 0f)
        {
            _summonCooldown = 12f;
            _summoned.RemoveAll(e => FindScript<PunchEnemyScript>(e)?.State == PunchEnemyScript.EnemyState.Defeated);
            for (int i = 0; i < 2 && _summoned.Count < 4; i++)
            {
                BasicEntity runner = Instantiate("DungeonRunner", Position + new Vector3(i == 0 ? -3f : 3f, 0f, 0.05f));
                if (runner != null) _summoned.Add(runner);
            }
        }

        switch (_move)
        {
            case Move.Walk:
                if (_slamCooldown <= 0f && distance < SlamRadius + 0.5f) Begin(Move.Slam, SlamWarning);
                else if (armour < 0.65f && _chargeCooldown <= 0f && distance is > 4f and < 14f)
                {
                    _direction = to / distance;
                    Begin(Move.Ready, 0.6f);
                }
                break;
            case Move.Slam:
                Hold();
                Ring(SlamRadius * (1f - 0.25f * Math.Max(0f, _timer) / SlamWarning), true);
                if (_timer > 0f) break;
                Ring(0f, false);
                DungeonEffectsScript.Current?.Dust(Position, 30);
                PlaySoundAt("Audio/Dungeon/explosion.wav", Position, 0.8f);
                if (distance <= SlamRadius) PunchEnemyScript.PlayerHurt?.Invoke(player, SlamDamage, Position);
                _slamCooldown = 5f;
                Resume();
                break;
            case Move.Ready:
                Hold();
                if (_timer > 0f) break;
                _hitPlayer = false;
                Begin(Move.Charge, ChargeTime);
                break;
            case Move.Charge:
                Velocity = new Vector3(_direction.X * ChargeSpeed, _direction.Y * ChargeSpeed, Velocity.Z);
                if (!_hitPlayer && distance < 1.8f)
                {
                    _hitPlayer = true;
                    PunchEnemyScript.PlayerHurt?.Invoke(player, SlamDamage, Position);
                    // The charge ends on contact: driving on would wedge the player into a wall and fling them off.
                    Velocity = Vector3.Zero;
                    _chargeCooldown = 7f;
                    Resume();
                    break;
                }
                if (Raycast(Position + new Vector3(0f, 0f, 1f), _direction, 1.4f, out var hit) && hit.GameObject != player &&
                    FindScript<PunchEnemyScript>(hit.GameObject) == null)
                {
                    _enemy.ShotScale = 2f;
                    Velocity = Vector3.Zero;
                    PlaySoundAt("Audio/Dungeon/clank.wav", Position, 1f);
                    DungeonState.Show("STUNNED", 1.5f);
                    Begin(Move.Stunned, StunTime);
                }
                else if (_timer <= 0f) { _chargeCooldown = 7f; Resume(); }
                break;
            case Move.Stunned:
                Hold();
                if (_timer > 0f) break;
                _enemy.ShotScale = 1f;
                _chargeCooldown = 7f;
                Resume();
                break;
        }
    }

    private void Begin(Move move, float seconds)
    {
        _move = move;
        _timer = seconds;
        if (_npc != null) _npc.Enabled = false;
    }

    private void Hold() => Velocity = new Vector3(0f, 0f, Velocity.Z);

    private void Resume()
    {
        _move = Move.Walk;
        if (_npc != null) _npc.Enabled = true;
    }

    private void Ring(float radius, bool shown)
    {
        for (int i = 0; i < RingPieces; i++)
        {
            if (_ring[i] == null) continue;
            _ring[i].WorldTransform.Hidden = !shown;
            if (!shown) continue;
            float angle = i * MathHelper.TwoPi / RingPieces;
            _ring[i].Position = new Vector3(Position.X + MathF.Cos(angle) * radius, Position.Y + MathF.Sin(angle) * radius, 0.05f);
            _ring[i].RotationMatrix = Matrix.CreateRotationZ(angle + MathHelper.PiOver2);
            _ring[i].Scale = new Vector3(radius * MathHelper.Pi / RingPieces * 0.8f, 0.08f, 0.02f);
        }
    }
}
