using Engine.Components;
using Engine.Entities;
using Engine.Physics;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// One enemy of the PunchTest scene ("Loose Limbs"): a Y Bot with Physics, Animator, Ragdoll, NPC and Dismemberment
/// components. The gameplay rules live here, not in the engine:
///   head                      pops; the enemy goes limp and is defeated
///   arm (upper arm to hand)   that part and everything under it pops; it keeps fighting (one arm hits half as hard,
///                             no arms and it flees)
///   leg (thigh to foot)       that part and everything under it pops; limp and defeated
///   torso, light punch        staggers back about 2.5 m/s; the third hit within 4 s makes it limp
///   torso, heavy punch        limp at once, launched at about 9 m/s along the punch and 2.5 m/s up
///   already limp              the same part rules, so bodies on the floor can still be popped (the torso gets an impulse)
///   shot (PunchGunScript)     every shot has a force; it adds up per head, arm, leg and torso until that one gives way
///   limp and lands hard       Dismemberment bursts every part (fall burst)
///   no ground for 0.35 s      goes limp (walking or being shoved off an edge counts as a fall)
/// A limp enemy never gets back up. <see cref="PunchGameScript"/> listens to the static events.
/// </summary>
public sealed class PunchEnemyScript : ScriptBehaviour
{
    public const string ScriptId = "punch-enemy";

    /// <summary>A warm-up dummy: never chases, doesn't count for a wave.</summary>
    [Tooltip("A warm-up dummy: it stands still and doesn't count for a wave")]
    public bool Dummy;
    [Tooltip("Speed (m/s) a light torso punch pushes it back")]
    public float StaggerSpeed = 2.5f;
    [Tooltip("Speed (m/s) a heavy torso punch launches it, along the punch")]
    public float LaunchSpeed = 9f;
    [Tooltip("Upward speed (m/s) added to a heavy launch")]
    public float LaunchLift = 2.5f;
    [Tooltip("Seconds of wind-up before a lunge")]
    public float WindUp = 0.35f;
    [Tooltip("Damage of one hit with both arms")]
    public float Damage = 12f;
    [Tooltip("Shot force that takes the head off (the pistol has 5, a shotgun pellet 2)")]
    public float HeadToughness = 4f;
    [Tooltip("Shot force that takes an arm off")]
    public float ArmToughness = 8f;
    [Tooltip("Shot force that takes a leg off")]
    public float LegToughness = 10f;
    [Tooltip("Shot force to the torso that knocks it out")]
    public float TorsoToughness = 14f;
    [Tooltip("Force it takes before any limb rule applies; while it lasts nothing pops and it doesn't stagger")]
    public float Armor = 0f;
    [Tooltip("Above 0 it throws a bone at this speed (m/s) instead of lunging")]
    public float ProjectileSpeed = 0f;
    [Tooltip("Multiplies the force of shots and punches it takes")]
    public float ShotScale = 1f;
    [Tooltip("Hits never make it stagger (a boss)")]
    public bool Unstaggerable = false;

    /// <summary>Takes a hit on the player for a player script other than <see cref="PunchPlayerScript"/>; true = handled.</summary>
    public static Func<BasicEntity, float, Vector3, bool> PlayerHurt;
    /// <summary>Armour stopped a hit (the script and where).</summary>
    public static event Action<PunchEnemyScript, Vector3> AnyArmorHit;
    /// <summary>Armour still to get through.</summary>
    public float ArmorLeft { get; private set; }

    public enum EnemyState { Fighting, Staggered, Defeated }

    /// <summary>An enemy was defeated: the script and why ("head", "leg", "knockout", "fall"). Raised once per enemy.</summary>
    public static event Action<PunchEnemyScript, string> AnyDefeated;
    /// <summary>A limb popped (arm, leg or head): the script and the region.</summary>
    public static event Action<PunchEnemyScript, BodyRegion> AnyPartPopped;
    /// <summary>The whole body burst after a fall.</summary>
    public static event Action<PunchEnemyScript> AnyFallBurst;

    public EnemyState State { get; private set; } = EnemyState.Fighting;
    public string DefeatReason { get; private set; }
    public int ArmsLeft { get; private set; } = 2;
    /// <summary>Seconds before the game removes the gameobject.</summary>
    public float CleanupDelay => State == EnemyState.Defeated && _dismember is { IsFullyBurst: true } ? _dismember.ClampedDebrisLifetime + 1f : 10f;

    private NpcComponent _npc;
    private RagdollComponent _ragdoll;
    private DismemberComponent _dismember;
    private AnimatorComponent _animator;
    private float _staggerTimer, _noGroundTimer, _windUpTimer, _lungeTimer;
    private readonly float[] _torsoHits = new float[3];
    private int _torsoHitCount;
    private bool _attacking;
    private Vector3 _lungeDirection;
    private bool _leftArmGone, _rightArmGone;
    // Shot force taken so far, by BodyRegion.
    private readonly float[] _wounds = new float[Enum.GetValues<BodyRegion>().Length];
    private Vector3 _lastPosition;
    private float _movedSpeed;

    private static readonly string[] Grunt = { "Audio/Punch/grunt.wav" };

    public override void Start()
    {
        State = EnemyState.Fighting;
        DefeatReason = null;
        ArmsLeft = 2;
        _leftArmGone = _rightArmGone = false;
        Array.Clear(_wounds);
        ArmorLeft = Armor;
        _bones.Clear();
        _npc = GetComponent<NpcComponent>();
        _ragdoll = GetComponent<RagdollComponent>();
        _dismember = GetComponent<DismemberComponent>();
        _animator = Animator;
        _lastPosition = Position;
        if (_dismember != null) _dismember.FullyBurst += OnFullyBurst;
        if (Dummy && _npc != null) _npc.Enabled = false;
    }

    public override void Stop()
    {
        if (_dismember != null) _dismember.FullyBurst -= OnFullyBurst;
        _attacking = false;
    }

    public override void Update()
    {
        float dt = DeltaTime;
        UpdateBones(dt);
        if (State == EnemyState.Defeated) return;

        // Walking speed drives the Walking clip; it never stands in a T-pose.
        Vector3 delta = Position - _lastPosition;
        _lastPosition = Position;
        float speed = dt > 0 ? new Vector2(delta.X, delta.Y).Length() / dt : 0f;
        _movedSpeed = MathHelper.Lerp(_movedSpeed, speed, Math.Min(1f, dt * 8f));
        if (_animator != null) _animator.Speed = _attacking ? 0.25f : Math.Max(0.25f, _movedSpeed / 1.6f);

        if (!Dummy) CheckFooting(dt);
        if (State == EnemyState.Defeated) return;

        if (State == EnemyState.Staggered)
        {
            _staggerTimer -= dt;
            if (_staggerTimer <= 0f)
            {
                State = EnemyState.Fighting;
                if (_npc != null && !Dummy) _npc.Enabled = true;
            }
            return;
        }
        if (_attacking) UpdateAttack(dt);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  BEING HIT BY A THROWN PROP
    ////////////////////////////////////////////////////////////////////////////////

    public override void OnCollisionEnter(Collision collision)
    {
        BasicEntity prop = collision.GameObject;
        if (prop == null || State == EnemyState.Defeated || _ragdoll == null) return;
        if (!PunchState.Thrown.TryGetValue(prop, out float until) || Time > until || collision.ImpactSpeed < 3f) return;
        PunchState.Thrown.Remove(prop);
        Vector3 along = GetVelocity(prop);
        Vector3 flat = new Vector3(along.X, along.Y, 0f);
        if (flat.LengthSquared() < 1e-4f) flat = -collision.Normal;
        flat.Normalize();
        GoLimp();
        Ragdoll body = _ragdoll.Ragdoll;
        if (body != null) Launch(body, flat * 0.7f);
        Defeat("thrown");
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  BEING PUNCHED
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>The player's fist landed on this enemy. <paramref name="hit"/> comes from RaycastBodyParts.</summary>
    public bool TakePunch(RaycastHit hit, Vector3 direction, bool heavy)
    {
        if (_dismember == null || _ragdoll == null) return false;
        Ragdoll body = _ragdoll.Ragdoll;
        if (body == null) return false;
        if (direction.LengthSquared() < 1e-6f) direction = Forward;
        direction.Normalize();
        float punch = (heavy ? 8f : 4f) * ShotScale;
        if (AbsorbedByArmor(ref punch, hit.Point)) return true;
        int part = hit.RagdollPart ?? body.NearestPart(hit.Point);
        if (!body.IsPartAlive(part)) return false;
        BodyRegion region = _dismember.RegionOf(part);
        bool limp = body.IsActive;
        if (!limp && !Dummy) AlertPlayer();

        switch (region)
        {
            case BodyRegion.Head:
                Pop(part, hit.Point, direction, region);
                Defeat("head");
                return true;
            case BodyRegion.LeftArm:
            case BodyRegion.RightArm:
                Pop(part, hit.Point, direction, region);
                LoseArm(region);
                return true;
            case BodyRegion.LeftLeg:
            case BodyRegion.RightLeg:
                Pop(part, hit.Point, direction, region);
                GoLimp();
                Defeat("leg");
                return true;
            default:
                TorsoPunch(body, part, hit.Point, direction, heavy, limp);
                return true;
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  BEING SHOT
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>
    /// A shot (or all pellets of one blast that met the same region) with <paramref name="force"/>. A limb comes off
    /// once the force it has taken reaches its toughness; twice the toughness in one go takes the whole limb, from
    /// the shoulder or hip.
    /// </summary>
    public bool TakeShot(RaycastHit hit, Vector3 direction, float force)
    {
        force *= ShotScale;
        if (_dismember == null || _ragdoll?.Ragdoll is not { } body || force <= 0f) return false;
        if (direction.LengthSquared() < 1e-6f) direction = Forward;
        direction.Normalize();
        int part = hit.RagdollPart ?? body.NearestPart(hit.Point);
        if (!body.IsPartAlive(part)) return false;
        BodyRegion region = _dismember.RegionOf(part);
        bool limp = body.IsActive;
        if (!limp && !Dummy) AlertPlayer();
        if (AbsorbedByArmor(ref force, hit.Point)) return true;
        float wound = _wounds[(int)region] += force;
        Vector3 flat = new Vector3(direction.X, direction.Y, 0f);
        if (flat.LengthSquared() > 1e-6f) flat.Normalize();

        float toughness = region switch
        {
            BodyRegion.Head => HeadToughness,
            BodyRegion.LeftArm or BodyRegion.RightArm => ArmToughness,
            BodyRegion.LeftLeg or BodyRegion.RightLeg => LegToughness,
            _ => TorsoToughness,
        };
        if (region is BodyRegion.Torso or BodyRegion.Other)
        {
            if (limp) _ragdoll.AddImpulse(flat * body.Mass * Math.Min(force * 0.25f, LaunchSpeed), hit.Point);
            else if (wound >= toughness)
            {
                GoLimp();
                // A blast that does it all at once throws the body; several small hits just drop it.
                if (force >= toughness) Launch(body, flat);
                else _ragdoll.AddImpulse(flat * body.Mass * StaggerSpeed, hit.Point);
                Defeat("knockout");
            }
            else Stagger(flat);
            return true;
        }
        if (wound < toughness)
        {
            if (!limp) Stagger(flat);
            return true;
        }

        if (force >= toughness * 2f && region != BodyRegion.Head)
        {
            // Up to the top of the limb.
            for (int up = body.Rig.Parts[part].Parent; up >= 0 && body.IsPartAlive(up) && _dismember.RegionOf(up) == region;
                 up = body.Rig.Parts[up].Parent)
                part = up;
        }
        _wounds[(int)region] = 0f;
        Pop(part, hit.Point, direction, region);
        switch (region)
        {
            case BodyRegion.Head:
                Defeat("head");
                break;
            case BodyRegion.LeftLeg:
            case BodyRegion.RightLeg:
                GoLimp();
                Defeat("leg");
                break;
            default:
                LoseArm(region);
                break;
        }
        return true;
    }

    /// <summary>Force a region has taken towards coming off (or, for the torso, towards going down).</summary>
    public float WoundOf(BodyRegion region) => _wounds[(int)region];

    // True when nothing is left of the hit; what gets through after the armour breaks counts.
    private bool AbsorbedByArmor(ref float force, Vector3 point)
    {
        if (ArmorLeft <= 0f) return false;
        float taken = Math.Min(ArmorLeft, force);
        ArmorLeft -= taken;
        force -= taken;
        AnyArmorHit?.Invoke(this, point);
        return force <= 1e-3f;
    }

    private void Stagger(Vector3 flat)
    {
        if (State == EnemyState.Defeated || Unstaggerable) return;
        State = EnemyState.Staggered;
        _staggerTimer = 0.35f;
        _attacking = false;
        if (_npc != null && !Dummy) _npc.Enabled = false;
        Velocity = new Vector3(flat.X * StaggerSpeed, flat.Y * StaggerSpeed, Velocity.Z);
    }

    private void LoseArm(BodyRegion region)
    {
        if (region == BodyRegion.LeftArm) _leftArmGone = true; else _rightArmGone = true;
        ArmsLeft = (_leftArmGone ? 0 : 1) + (_rightArmGone ? 0 : 1);
        if (ArmsLeft != 0 || State == EnemyState.Defeated || _npc == null || Dummy) return;
        _npc.Reaction = NpcReaction.Flee;
        AlertPlayer();
    }

    private void TorsoPunch(Ragdoll body, int part, Vector3 point, Vector3 direction, bool heavy, bool limp)
    {
        Vector3 flat = new Vector3(direction.X, direction.Y, 0f);
        if (flat.LengthSquared() > 1e-6f) flat.Normalize();
        if (limp)
        {
            // Bodies on the floor still get shoved.
            float speed = heavy ? LaunchSpeed * 0.6f : StaggerSpeed;
            _ragdoll.AddImpulse(flat * body.Mass * speed + Vector3.UnitZ * body.Mass * (heavy ? LaunchLift * 0.5f : 0.3f), point);
            return;
        }
        if (heavy)
        {
            GoLimp();
            Launch(body, flat);
            Defeat("knockout");
            return;
        }

        // Light punch: staggered back; the third hit within 4 s makes it limp.
        float now = Time;
        _torsoHits[_torsoHitCount++ % _torsoHits.Length] = now;
        int recent = 0;
        foreach (float t in _torsoHits)
            if (now - t <= 4f && t > 0f) recent++;
        if (recent >= 3)
        {
            GoLimp();
            _ragdoll.AddImpulse(flat * body.Mass * StaggerSpeed * 1.5f, point);
            Defeat("knockout");
            return;
        }
        Stagger(flat);
    }

    private void Launch(Ragdoll body, Vector3 flat)
    {
        Vector3 velocity = flat * LaunchSpeed + Vector3.UnitZ * LaunchLift;
        Vector3 impulse = velocity * body.Mass;
        // Spread over the hips and the chest, so the body flies instead of folding around one part.
        Vector3 hips = body.PartPosition(0);
        _ragdoll.AddImpulse(impulse * 0.5f, hips);
        _ragdoll.AddImpulse(impulse * 0.5f, hips + Vector3.UnitZ * 0.45f);
    }

    private void Pop(int part, Vector3 point, Vector3 direction, BodyRegion region)
    {
        if (_dismember.BurstPart(part, point, direction))
            AnyPartPopped?.Invoke(this, region);
    }

    private void AlertPlayer()
    {
        BasicEntity player = FindGameObject("Player");
        if (player != null && _npc != null && _npc.Enabled) _npc.Alert(player);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  LIMP, FALLING, DEFEAT
    ////////////////////////////////////////////////////////////////////////////////

    private void GoLimp()
    {
        _attacking = false;
        if (_npc != null) _npc.Enabled = false;
        _ragdoll?.Activate();
    }

    private void Defeat(string reason)
    {
        if (State == EnemyState.Defeated) return;
        State = EnemyState.Defeated;
        DefeatReason = reason;
        _attacking = false;
        if (_npc != null) _npc.Enabled = false;
        // A body that lost its head or legs while standing still goes limp too.
        if (_ragdoll != null && !_ragdoll.IsActive) _ragdoll.Activate();
        AnyDefeated?.Invoke(this, reason);
    }

    private void OnFullyBurst(Vector3 point)
    {
        AnyFallBurst?.Invoke(this);
        if (State != EnemyState.Defeated) Defeat("fall");
    }

    // Loses the ground under it for 0.35 s: goes limp, so being shoved off an edge counts as a fall.
    private void CheckFooting(float dt)
    {
        if (_ragdoll == null || _ragdoll.IsActive) return;
        bool ground = Raycast(Position + new Vector3(0f, 0f, 0.3f), -Vector3.UnitZ, 0.9f, out _);
        _noGroundTimer = ground ? 0f : _noGroundTimer + dt;
        if (_noGroundTimer < 0.35f) return;
        GoLimp();
        Defeat("fall");
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  ATTACK: wind-up, then a lunge that only hurts when the player is still in front
    ////////////////////////////////////////////////////////////////////////////////

    private void HitPlayer(BasicEntity player)
    {
        float damage = ArmsLeft >= 2 ? Damage : Damage * 0.5f;
        if (PlayerHurt?.Invoke(player, damage, Position) != true) FindScript<PunchPlayerScript>(player)?.Hurt(damage, Position);
    }

    // Thrown bones keep flying after their thrower is down.
    private readonly List<(BasicEntity Bone, Vector3 Velocity, float Life)> _bones = new();

    private void ThrowBone(BasicEntity player)
    {
        Vector3 from = Position + new Vector3(0f, 0f, 1.45f * GameObject.Scale.Z);
        Vector3 to = player.Position - from;
        if (to.LengthSquared() < 1e-4f) return;
        to.Normalize();
        BasicEntity bone = Spawn("Cube", from + to * 0.5f, "Thrown Bone");
        if (bone == null) return;
        bone.Scale = new Vector3(0.22f, 0.07f, 0.07f);
        bone.AddComponent(new MaterialComponent
        {
            MaterialType = Recources.MaterialEffect.MaterialTypes.Emissive, Red = 0.95f, Green = 0.9f, Blue = 0.75f,
            EmissiveStrength = 1.5f, CastShadows = false,
        });
        _bones.Add((bone, to * ProjectileSpeed, 2.5f));
    }

    private void UpdateBones(float dt)
    {
        if (_bones.Count == 0 || dt <= 0f) return;
        BasicEntity player = FindGameObject("Player");
        for (int i = _bones.Count - 1; i >= 0; i--)
        {
            var (bone, velocity, life) = _bones[i];
            Vector3 step = velocity * dt;
            float length = step.Length();
            bool gone = life <= dt || length < 1e-5f;
            // The thrower's own capsule is left out of the ray; everything else stops the bone.
            if (!gone && Raycast(bone.Position, step / length, length + 0.1f, out RaycastHit hit))
            {
                if (player != null && hit.GameObject == player) HitPlayer(player);
                gone = true;
            }
            if (gone)
            {
                Destroy(bone);
                _bones.RemoveAt(i);
                continue;
            }
            bone.Position += step;
            bone.RotationMatrix = Matrix.CreateRotationZ((Time + i) * 14f);
            _bones[i] = (bone, velocity, life - dt);
        }
    }

    public override void OnNpcAttack(BasicEntity target)
    {
        if (State != EnemyState.Fighting || _attacking || ArmsLeft == 0 || target == null) return;
        _attacking = true;
        _windUpTimer = WindUp;
        _lungeTimer = 0f;
        _lungeDirection = _npc != null ? _npc.Facing : Forward;
        if (_npc != null) _npc.Enabled = false;
        Velocity = new Vector3(0f, 0f, Velocity.Z);
        PlayRandomSoundAt(Grunt, Position + Vector3.UnitZ, 0.8f);
    }

    private void UpdateAttack(float dt)
    {
        BasicEntity player = FindGameObject("Player");
        if (_windUpTimer > 0f)
        {
            _windUpTimer -= dt;
            Velocity = new Vector3(0f, 0f, Velocity.Z);
            if (player != null)
            {
                Vector3 toPlayer = player.Position - Position;
                toPlayer.Z = 0f;
                if (toPlayer.LengthSquared() > 1e-4f) _lungeDirection = Vector3.Normalize(toPlayer);
            }
            if (_windUpTimer > 0f) return;
            // Lunge 0.6 m: 0.15 s at 4 m/s. It hurts now if the player is still close and in front.
            _lungeTimer = 0.15f;
            if (player != null)
            {
                Vector3 toPlayer = player.Position - Position;
                toPlayer.Z = 0f;
                float distance = toPlayer.Length();
                bool inFront = distance < 1e-3f || Vector3.Dot(Vector3.Normalize(toPlayer), _lungeDirection) > 0.3f;
                if (ProjectileSpeed > 0f) ThrowBone(player);
                else if (distance <= 1.9f && inFront) HitPlayer(player);
            }
            return;
        }
        if (_lungeTimer > 0f)
        {
            _lungeTimer -= dt;
            Velocity = new Vector3(_lungeDirection.X * 4f, _lungeDirection.Y * 4f, Velocity.Z);
            if (_lungeTimer > 0f) return;
        }
        _attacking = false;
        if (_npc != null && State == EnemyState.Fighting) _npc.Enabled = true;
    }
}
