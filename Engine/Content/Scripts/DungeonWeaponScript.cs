using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Engine.Recources;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// The weapons of the Bone City, on the player next to <see cref="DungeonPlayerScript"/>: the two guns (fire, burst,
/// spin-up, magazines, reload, ammo, spread, piercing, projectiles, attachments at their sockets), the melee weapon
/// (right mouse; hold 0.35 s for a heavy attack), the legendary perks and the ammo that kills drop. The numbers are in
/// <see cref="DungeonItems"/>.
/// </summary>
public sealed class DungeonWeaponScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-weapon";

    private const float HeavyHold = 0.35f, HeavyForce = 2.2f, BloomPerShot = 0.35f, MaxBloom = 3f, BloomDecay = 12f;
    private const float Gravity = 9.81f;

    private sealed class Shot
    {
        public BasicEntity Body;
        public Vector3 Velocity;
        public float Force, Blast, Life;
        public bool Arcs, Bounced;
    }

    private sealed class Drop
    {
        public BasicEntity Body;
        public AmmoType Ammo;
        public int Count;
        public float Age;
    }

    private DungeonPlayerScript _player;
    private readonly Dictionary<string, BasicEntity> _models = new();
    private readonly List<Shot> _shots = new();
    private readonly List<Drop> _drops = new();
    private readonly HashSet<string> _shown = new();
    private float _cooldown, _reload, _reloadTotal, _spin, _bloom, _burstTimer, _grenadeCooldown;
    private int _burstLeft;
    private bool _fireDown, _meleeDown;
    private float _meleeHeld, _swingTime, _swingLength;
    private bool _swingHeavy, _swingHit;
    private Item _inHand, _firing;
    private bool _splintering;

    public float ReloadFraction => _reload > 0f && _reloadTotal > 0f ? 1f - _reload / _reloadTotal : 0f;
    public bool Reloading => _reload > 0f;
    public bool Swinging => _swingTime >= 0f;
    public float GrenadeLeft => _grenadeCooldown;

    public override void Start()
    {
        _player = FindScript<DungeonPlayerScript>(GameObject);
        _models.Clear();
        _shots.Clear();
        _drops.Clear();
        _cooldown = _reload = _spin = _bloom = _grenadeCooldown = 0f;
        _burstLeft = 0;
        _swingTime = -1f;
        _fireDown = _meleeDown = false;
        _inHand = null;
        PunchEnemyScript.AnyPartPopped += OnPartPopped;
        PunchEnemyScript.AnyDefeated += OnDefeated;
        PunchEnemyScript.AnyArmorHit += OnArmorHit;
    }

    public override void Stop()
    {
        PunchEnemyScript.AnyPartPopped -= OnPartPopped;
        PunchEnemyScript.AnyDefeated -= OnDefeated;
        PunchEnemyScript.AnyArmorHit -= OnArmorHit;
    }

    public override void Update()
    {
        if (GameFlow.Paused) return;
        _player ??= FindScript<DungeonPlayerScript>(GameObject);
        if (_player == null) return;
        float dt = DeltaTime;
        DungeonIntent intent = _player.Intent;
        _cooldown -= dt;
        _grenadeCooldown = Math.Max(0f, _grenadeCooldown - dt);
        _bloom = Math.Max(0f, _bloom - BloomDecay * dt);

        if (intent.Slot1) Switch(0);
        if (intent.Slot2) Switch(1);
        if (intent.Swap) Switch(1 - DungeonState.Active);

        Item gun = DungeonState.Gun;
        if (!ReferenceEquals(gun, _inHand))
        {
            _inHand = gun;
            _reload = _spin = _bloom = 0f;
            _burstLeft = 0;
            _cooldown = Math.Max(_cooldown, 0.15f);
        }
        GunStats stats = gun != null ? DungeonItems.Compute(gun) : null;
        if (gun is { Rounds: < 0 }) gun.Rounds = stats.Magazine;
        _player.CameraReach = stats?.CameraReach ?? 0f;

        bool melee = Melee(intent, dt);
        if (gun != null && !melee && !_player.IsCarrying) Trigger(gun, stats, intent, dt);
        else { _spin = Math.Max(0f, _spin - dt); _burstLeft = 0; }
        Reload(gun, stats, intent, dt);
        if (intent.Grenade && stats is { GrenadeCooldown: > 0f } && _grenadeCooldown <= 0f)
        {
            _grenadeCooldown = stats.GrenadeCooldown;
            Launch(DungeonItems.Gun("grenadelauncher"), _player.Chest, Aim(intent), 18f * stats.Force / gun.Gun.Force, 2.5f);
        }
        _fireDown = intent.Fire;

        bool heavyGunSlows = gun != null && (intent.Fire || _spin > 0f);
        _player.MoveFactor = (heavyGunSlows ? gun.Gun.MoveFactor : 1f) * (1f + (stats?.MoveBonus ?? 0f));

        UpdateShots(dt);
        UpdateDrops(dt);
        Place(gun, stats);
    }

    private void Switch(int slot)
    {
        if (slot == DungeonState.Active || DungeonState.Guns[slot] == null) return;
        DungeonState.Active = slot;
        DungeonState.Version++;
        PlaySound("Audio/Dungeon/pickup.wav", 0.5f);
    }

    private Vector3 Aim(DungeonIntent intent)
    {
        Vector3 to = intent.Aim - _player.Chest;
        // An aim point right at the player's feet would fire into the ground.
        Vector3 flat = new(to.X, to.Y, 0f);
        if (flat.Length() < 1.2f) return _player.Facing;
        return Vector3.Normalize(to);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  GUNS
    ////////////////////////////////////////////////////////////////////////////////

    private void Trigger(Item gun, GunStats stats, DungeonIntent intent, float dt)
    {
        GunDef def = gun.Gun;
        bool pressed = intent.Fire && !_fireDown;
        if (def.SpinUp > 0f) _spin = intent.Fire ? Math.Min(def.SpinUp, _spin + dt) : Math.Max(0f, _spin - dt * 2f);

        if (_burstLeft > 0)
        {
            _burstTimer -= dt;
            if (_burstTimer <= 0f)
            {
                _burstLeft--;
                _burstTimer = 0.07f;
                FireOnce(gun, stats, intent);
            }
            return;
        }
        if (!(def.Automatic ? intent.Fire : pressed) || _cooldown > 0f || _reload > 0f) return;
        if (def.SpinUp > 0f && _spin < def.SpinUp) return;
        if (gun.Rounds <= 0)
        {
            StartReload(gun, stats);
            if (_reload <= 0f && pressed) { PlaySound("Audio/Dungeon/empty.wav", 0.7f); DungeonState.Show("OUT OF AMMO", 1f); }
            return;
        }
        // A burst's rate counts its bullets: three at 7.5 a second is 2.5 bursts.
        _cooldown = def.Burst / stats.Rate;
        _burstLeft = def.Burst - 1;
        _burstTimer = 0.07f;
        FireOnce(gun, stats, intent);
    }

    private void FireOnce(Item gun, GunStats stats, DungeonIntent intent)
    {
        if (gun.Rounds <= 0) { _burstLeft = 0; return; }
        GunDef def = gun.Gun;
        gun.Rounds--;
        DungeonState.Version++;
        float force = stats.Force;
        if (gun.Perk == Perk.LastWord && gun.Rounds == 0) force *= 3f;

        Vector3 aim = Aim(intent);
        Vector3 origin = _player.Chest;
        Vector3 muzzle = Muzzle(gun);
        PlaySound(def.Sound, 0.6f, pitch: (Random.Shared.NextSingle() - 0.5f) * 0.12f);
        DungeonEffectsScript.Current?.Sparks(muzzle, def.Shotgun ? 10 : 3);
        _player.Kick(stats.Kick);

        if (def.Blast > 0f)
        {
            Launch(def, origin, aim, force, def.Blast, intent.Aim);
            return;
        }

        aim = Cone(aim, stats.Spread * (def.Shotgun ? 0f : 1f) + _bloom);
        _bloom = Math.Min(MaxBloom, _bloom + BloomPerShot * stats.SpreadGrowth);

        // One entry per enemy and body region, so the pellets of a blast add up.
        var wounds = new Dictionary<(PunchEnemyScript, BodyRegion), (RaycastHit Hit, Vector3 Direction, float Force)>();
        for (int i = 0; i < stats.Pellets; i++)
        {
            Vector3 direction = i == 0 ? aim : Cone(aim, stats.PelletCone);
            Trace(origin, direction, force, stats, def.Pierce, wounds, muzzle);
        }
        _firing = gun;
        DungeonState.MeleeHit = false;
        foreach (var ((enemy, region), wound) in wounds)
            enemy.TakeShot(wound.Hit, wound.Direction, wound.Force * (region == BodyRegion.Head ? 1f + stats.HeadBonus : 1f));
        _firing = null;
    }

    private static Vector3 Cone(Vector3 direction, float degrees)
    {
        if (degrees <= 0f) return direction;
        Vector3 right = Vector3.Normalize(Vector3.Cross(direction, Vector3.UnitZ));
        Vector3 up = Vector3.Cross(right, direction);
        float angle = Random.Shared.NextSingle() * MathHelper.TwoPi;
        float radius = MathF.Sqrt(Random.Shared.NextSingle()) * MathF.Tan(MathHelper.ToRadians(degrees));
        return Vector3.Normalize(direction + (right * MathF.Cos(angle) + up * MathF.Sin(angle)) * radius);
    }

    private void Trace(Vector3 origin, Vector3 direction, float force, GunStats stats, int pierce,
        Dictionary<(PunchEnemyScript, BodyRegion), (RaycastHit Hit, Vector3 Direction, float Force)> wounds, Vector3 muzzle)
    {
        float travelled = 0f, reach = stats.Range * 1.25f;
        var through = new HashSet<BasicEntity>();
        Vector3 end = origin + direction * reach;
        for (int step = 0; step < 24 && travelled < reach; step++)
        {
            if (!RaycastBodyParts(origin + direction * travelled, direction, reach - travelled, out RaycastHit hit)) break;
            travelled += hit.Distance + 0.15f;
            BasicEntity target = hit.GameObject;
            if (through.Contains(target)) continue;
            float distance = travelled;
            float fade = MathHelper.Clamp((distance - stats.Range * 0.6f) / (stats.Range * 0.65f), 0f, 1f);
            float dealt = force * (1f - 0.75f * fade);
            var enemy = FindScript<PunchEnemyScript>(target);
            if (enemy != null)
            {
                var dismember = target.GetComponent<DismemberComponent>();
                BodyRegion region = hit.RagdollPart is { } part && dismember != null ? dismember.RegionOf(part) : BodyRegion.Other;
                wounds[(enemy, region)] = wounds.TryGetValue((enemy, region), out var sum)
                    ? (sum.Hit, sum.Direction, sum.Force + dealt)
                    : (hit, direction, dealt);
                through.Add(target);
                if (through.Count < pierce) continue;
            }
            else
            {
                HitThing(hit, direction, dealt, Math.Clamp(6f + dealt * 0.25f, 6.5f, 10f));
                DungeonEffectsScript.Current?.Sparks(hit.Point, 3);
            }
            end = hit.Point;
            break;
        }
        DungeonEffectsScript.Current?.Tracer(muzzle, end);
    }

    // Anything that is not an enemy: barrels, walls, loose props.
    private void HitThing(RaycastHit hit, Vector3 direction, float force, float structurePower)
    {
        BasicEntity target = hit.GameObject;
        if (target == null) return;
        if (FindScript<DungeonBarrelScript>(target) is { } barrel) barrel.TakeForce(force);
        else if (target.GetComponent<DestructibleComponent>() is { } structure)
            structure.Damage(hit, 0.24f, structurePower, direction);
        else if (target.DynamicBody != null)
            AddImpulseAtPosition(target, direction * Math.Min(target.Mass * force * 0.6f, 250f), hit.Point);
    }

    private void StartReload(Item gun, GunStats stats)
    {
        if (_reload > 0f || gun.Rounds >= stats.Magazine) return;
        if (gun.Gun.Ammo != AmmoType.Endless && DungeonState.Rounds(gun.Gun.Ammo) <= 0) return;
        _reload = _reloadTotal = stats.Reload;
        _burstLeft = 0;
        PlaySound("Audio/Dungeon/reload.wav", 0.6f);
    }

    private void Reload(Item gun, GunStats stats, DungeonIntent intent, float dt)
    {
        if (gun == null) return;
        if (intent.Reload) StartReload(gun, stats);
        if (_reload <= 0f)
        {
            // An empty gun reloads on its own once the last shot is out.
            if (gun.Rounds == 0 && _cooldown <= 0f) StartReload(gun, stats);
            return;
        }
        _reload -= dt;
        DungeonState.Version++;
        if (_reload > 0f) return;
        AmmoType ammo = gun.Gun.Ammo;
        int need = stats.Magazine - gun.Rounds;
        if (ammo != AmmoType.Endless)
        {
            need = Math.Min(need, DungeonState.Rounds(ammo));
            DungeonState.AddAmmo(ammo, -need);
        }
        gun.Rounds += need;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PROJECTILES
    ////////////////////////////////////////////////////////////////////////////////

    private void Launch(GunDef def, Vector3 origin, Vector3 aim, float force, float blast, Vector3? target = null)
    {
        BasicEntity body = Spawn("IsoSphere", origin + aim * 0.6f, "Grenade");
        if (body == null) return;
        body.Scale = def.Arcs ? new Vector3(0.13f) : new Vector3(0.1f, 0.3f, 0.1f);
        body.AddComponent(new MaterialComponent
        {
            MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = 1f, Green = 0.55f, Blue = 0.15f,
            EmissiveStrength = 2f, CastShadows = false,
        });
        Vector3 velocity = aim * def.ProjectileSpeed;
        if (def.Arcs)
        {
            // Lobbed so it comes down where the cursor is.
            Vector3 to = (target ?? origin + aim * 8f) - origin;
            float flat = Math.Clamp(new Vector2(to.X, to.Y).Length(), 2f, def.Range);
            float time = flat / (def.ProjectileSpeed * 0.75f);
            Vector3 dir = Vector3.Normalize(new Vector3(aim.X, aim.Y, 0f));
            velocity = dir * (flat / time) + Vector3.UnitZ * ((to.Z + 0.5f * Gravity * time * time) / time);
        }
        Matrix rotation = Matrix.CreateRotationZ(MathF.Atan2(aim.Y, aim.X) - MathHelper.PiOver2);
        body.RotationMatrix = rotation;
        _shots.Add(new Shot { Body = body, Velocity = velocity, Force = force, Blast = blast, Life = 2.5f, Arcs = def.Arcs });
    }

    private void UpdateShots(float dt)
    {
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            Shot shot = _shots[i];
            shot.Life -= dt;
            if (shot.Arcs) shot.Velocity.Z -= Gravity * dt;
            Vector3 step = shot.Velocity * dt;
            float length = step.Length();
            bool burst = shot.Life <= 0f;
            if (!burst && length > 1e-5f && Raycast(shot.Body.Position, step / length, length + 0.1f, out RaycastHit hit))
            {
                if (shot.Arcs && !shot.Bounced && FindScript<PunchEnemyScript>(hit.GameObject) == null)
                {
                    shot.Bounced = true;
                    shot.Velocity = Vector3.Reflect(shot.Velocity, hit.Normal) * 0.4f;
                    shot.Life = Math.Min(shot.Life, 0.7f);
                    continue;
                }
                burst = true;
                shot.Body.Position = hit.Point - step / length * 0.15f;
            }
            if (burst || shot.Body.Position.Z < -20f)
            {
                Vector3 at = shot.Body.Position;
                Destroy(shot.Body);
                _shots.RemoveAt(i);
                DungeonState.MeleeHit = false;
                DungeonCombat.Blast(this, at, shot.Blast, shot.Force, _player);
                continue;
            }
            shot.Body.Position += step;
            DungeonEffectsScript.Current?.Sparks(shot.Body.Position, 1);
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  MELEE
    ////////////////////////////////////////////////////////////////////////////////

    // True while a melee attack is charging or swinging (the gun is put away).
    private bool Melee(DungeonIntent intent, float dt)
    {
        Item weapon = DungeonState.Melee;
        MeleeDef def = weapon.Melee;
        bool pressed = intent.Melee && !_meleeDown, released = !intent.Melee && _meleeDown;
        _meleeDown = intent.Melee;
        if (pressed) _meleeHeld = 0f;
        if (intent.Melee) _meleeHeld += dt;

        if (_swingTime >= 0f)
        {
            _swingTime += dt;
            if (!_swingHit && _swingTime >= _swingLength * 0.4f)
            {
                _swingHit = true;
                Strike(weapon, _swingHeavy, intent);
            }
            if (_swingTime >= _swingLength) _swingTime = -1f;
        }
        else if (released && !_player.IsDead)
        {
            _swingHeavy = _meleeHeld >= HeavyHold;
            _swingLength = (_swingHeavy ? 2f : 1f) / def.Rate;
            _swingTime = 0f;
            _swingHit = false;
            _player.Play(_swingHeavy ? "Smash" : "Swing", _swingLength);
            PlaySound(_swingHeavy ? "Audio/Punch/whoosh2.wav" : "Audio/Punch/whoosh1.wav", 0.8f);
        }
        return _swingTime >= 0f || (intent.Melee && _meleeHeld > 0.15f);
    }

    private void Strike(Item weapon, bool heavy, DungeonIntent intent)
    {
        MeleeDef def = weapon.Melee;
        GunStats gunStats = DungeonState.Gun is { } gun ? DungeonItems.Compute(gun) : null;
        float force = DungeonItems.MeleeForce(weapon) + (gunStats?.MeleeBonus ?? 0f);
        Vector3 facing = _player.Facing, chest = _player.Chest;
        DungeonEffectsScript.Current?.Swing(chest, facing, def.Reach, def.Arc);

        // What the cursor is on decides the limb of that one enemy.
        BodyRegion? pointed = null;
        if (intent.Target != null && RaycastBodyParts(chest, Vector3.Normalize(intent.Aim - chest), def.Reach + 1f, out RaycastHit aimed)
            && aimed.GameObject == intent.Target && aimed.RagdollPart is { } part &&
            intent.Target.GetComponent<DismemberComponent>() is { } dismember)
            pointed = dismember.RegionOf(part);

        bool any = false;
        float cos = MathF.Cos(MathHelper.ToRadians(def.Arc * 0.5f));
        foreach (PunchEnemyScript enemy in DungeonState.Enemies())
        {
            BasicEntity target = enemy.GameObject;
            Vector3 to = DungeonCombat.Centre(target) - _player.Position;
            var flat = new Vector3(to.X, to.Y, 0f);
            float distance = flat.Length();
            float radius = 0.3f * target.Scale.X;
            if (distance > def.Reach + radius || Math.Abs(to.Z) > 2f) continue;
            // Close by, a body is wide compared to the arc.
            if (distance > 0.3f && Vector3.Dot(flat / distance, facing) < cos - radius / distance * 0.7f) continue;

            BodyRegion region = target == intent.Target && pointed is { } chosen ? chosen : RandomRegion(def);
            Vector3 point = DungeonCombat.PartPoint(enemy, region);
            Vector3 direction = Vector3.Normalize(point - chest);
            float length = Vector3.Distance(point, chest);
            bool direct = RaycastBodyParts(chest, direction, length + 0.3f, out RaycastHit hit) && hit.GameObject == target;
            // A wall in the way protects; another enemy does not.
            if (!direct && hit.GameObject != null && hit.Distance < length - 0.3f && FindScript<PunchEnemyScript>(hit.GameObject) == null)
                continue;
            if (!direct) hit = new RaycastHit { GameObject = target, Point = point, Normal = -direction };

            float dealt = force * (heavy ? HeavyForce : 1f);
            if (region is BodyRegion.LeftArm or BodyRegion.RightArm or BodyRegion.LeftLeg or BodyRegion.RightLeg) dealt *= 1f + def.LimbBonus;
            DungeonState.MeleeHit = true;
            if (def.Key == "fists" && heavy) enemy.TakePunch(hit, facing, true);
            else enemy.TakeShot(hit, facing, dealt);
            if (heavy && enemy.State == PunchEnemyScript.EnemyState.Defeated &&
                target.GetComponent<RagdollComponent>() is { IsActive: true, Ragdoll: { } body } ragdoll)
                ragdoll.AddImpulse((facing + Vector3.UnitZ * 0.35f) * body.Mass * 5f, body.PartPosition(0));
            PlaySoundAt(Random.Shared.Next(2) == 0 ? "Audio/Punch/thud1.wav" : "Audio/Punch/thud2.wav", point, heavy ? 1f : 0.7f);
            DungeonEffectsScript.Current?.Sparks(point, heavy ? 8 : 3);
            any = true;
        }
        if (any) _player.Kick(heavy ? 0.25f : 0.08f);

        // Structures break in a volume in front (rays would pass through the first hole and leave it that size).
        if (def.StructurePower > 0f && GameFlow.SceneLogic?.Destructibles is { } destructibles)
        {
            float power = heavy ? Math.Max(7f, def.StructurePower + 1f) : def.StructurePower + 1f;
            foreach (float height in stackalloc float[] { -0.75f, 0.1f, 0.75f })
                destructibles.DamageAll(chest + facing * 0.75f + new Vector3(0, 0, height),
                    heavy ? 1f : 0.6f, power, facing);
        }
        // Props and barrels in front.
        if (RaycastBodyParts(chest - new Vector3(0, 0, 0.25f), facing, def.Reach, out RaycastHit wall) &&
            FindScript<PunchEnemyScript>(wall.GameObject) == null && wall.GameObject?.GetComponent<DestructibleComponent>() == null)
            HitThing(wall, facing, force * (heavy ? HeavyForce : 1f), 0f);
    }

    private static BodyRegion RandomRegion(MeleeDef def)
    {
        int roll = Random.Shared.Next(100);
        if (roll < 20) return BodyRegion.LeftArm;
        if (roll < 40) return BodyRegion.RightArm;
        if (roll < 75) return BodyRegion.Torso;
        if (roll < 90) return BodyRegion.Head;
        return roll < 95 ? BodyRegion.LeftLeg : BodyRegion.RightLeg;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PERKS, DROPS
    ////////////////////////////////////////////////////////////////////////////////

    private void OnPartPopped(PunchEnemyScript enemy, BodyRegion region)
    {
        DungeonState.Pops++;
        DungeonState.Score += 10 * DungeonState.Multiplier;
        if (_firing == null || _splintering) return;
        if (_firing.Perk == Perk.Marrow) _player?.Heal(3f);
        if (_firing.Perk != Perk.Splinter) return;
        Vector3 from = DungeonCombat.Centre(enemy.GameObject);
        PunchEnemyScript nearest = DungeonState.Enemies().Where(e => e != enemy)
            .OrderBy(e => Vector3.DistanceSquared(e.GameObject.Position, enemy.GameObject.Position)).FirstOrDefault();
        if (nearest == null) return;
        Vector3 at = DungeonCombat.Centre(nearest.GameObject);
        if (Vector3.Distance(at, from) > 6f) return;
        _splintering = true;
        DungeonEffectsScript.Current?.Tracer(from, at);
        DungeonCombat.Hit(nearest, at, Vector3.Normalize(at - from), 6f);
        _splintering = false;
    }

    private void OnDefeated(PunchEnemyScript enemy, string reason)
    {
        DungeonState.Kills++;
        DungeonState.Award(enemy.Armor > 0f ? 500 : 100, DungeonState.Seconds);
        if (_firing is { Perk: Perk.Rattle } gun)
            gun.Rounds = Math.Min(DungeonItems.Compute(gun).Magazine, gun.Rounds + (int)Math.Ceiling(DungeonItems.Compute(gun).Magazine * 0.25f));

        if (enemy.GameObject.Position.Z < -3f) return;
        bool melee = DungeonState.MeleeHit && reason != "fall";
        if (!melee && Random.Shared.Next(100) >= 35) return;
        var types = DungeonState.Guns.Where(g => g != null && g.Gun.Ammo != AmmoType.Endless).Select(g => g.Gun.Ammo).Distinct().ToArray();
        if (types.Length == 0) return;
        AmmoType ammo = types[Random.Shared.Next(types.Length)];
        int count = ammo switch { AmmoType.Light => 40, AmmoType.Shells => 6, AmmoType.Heavy => 30, _ => 2 };
        BasicEntity body = Spawn("Cube", DungeonCombat.Centre(enemy.GameObject), "Ammo");
        if (body == null) return;
        body.Scale = new Vector3(0.11f, 0.11f, 0.08f);
        body.AddComponent(new MaterialComponent
        {
            MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = 1f, Green = 0.82f, Blue = 0.25f,
            EmissiveStrength = 1.4f, CastShadows = false,
        });
        _drops.Add(new Drop { Body = body, Ammo = ammo, Count = count });
    }

    private void OnArmorHit(PunchEnemyScript enemy, Vector3 point)
    {
        DungeonEffectsScript.Current?.Sparks(point, 6);
        PlaySoundAt("Audio/Dungeon/clank.wav", point, 0.7f);
    }

    private void UpdateDrops(float dt)
    {
        for (int i = _drops.Count - 1; i >= 0; i--)
        {
            Drop drop = _drops[i];
            drop.Age += dt;
            Vector3 position = drop.Body.Position;
            Vector3 to = _player.Position - position;
            float distance = to.Length();
            bool full = DungeonState.Rounds(drop.Ammo) >= DungeonItems.MaxAmmo(drop.Ammo);
            if (!full && drop.Age > 0.4f && distance < 3f) position += to / Math.Max(distance, 1e-3f) * Math.Min(distance, 9f * dt);
            else
            {
                float floor = _player.Feet.Z + 0.25f;
                position.Z = Math.Max(floor + MathF.Sin(drop.Age * 4f) * 0.05f, position.Z - 4f * dt);
            }
            drop.Body.Position = position;
            drop.Body.RotationMatrix = Matrix.CreateRotationZ(drop.Age * 3f);
            if (full || distance > 0.7f) continue;
            DungeonState.AddAmmo(drop.Ammo, drop.Count);
            PlaySound("Audio/Dungeon/pickup.wav", 0.6f);
            Destroy(drop.Body);
            _drops.RemoveAt(i);
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  WHAT THE HERO HOLDS
    ////////////////////////////////////////////////////////////////////////////////

    private static Matrix Along(Vector3 forward)
    {
        Vector3 right = Vector3.Cross(forward, Vector3.UnitZ);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : Vector3.UnitX;
        Matrix rotation = Matrix.Identity;
        rotation.Right = right;
        rotation.Up = forward;
        rotation.Backward = Vector3.Cross(right, forward);
        return rotation;
    }

    private Vector3 Muzzle(Item gun)
    {
        Matrix rotation = Along(_player.Facing);
        Vector3 socket = DungeonSockets.All[gun.Key].Muzzle;
        return _player.HandPosition + rotation.Right * socket.X + rotation.Up * socket.Y + rotation.Backward * socket.Z;
    }

    private BasicEntity Model(string key, string slot)
    {
        // One gameobject per place something can sit, so two of the same model can be shown.
        string id = slot + "/" + key;
        if (!_models.TryGetValue(id, out BasicEntity entity)) _models[id] = entity = Spawn(key, _player.Position, key);
        if (entity != null) _shown.Add(id);
        return entity;
    }

    private void Put(BasicEntity entity, Vector3 position, Matrix rotation)
    {
        if (entity == null) return;
        entity.Position = position;
        entity.RotationMatrix = rotation;
        entity.WorldTransform.Hidden = false;
    }

    // Places the gun (with its attachments) or the swinging weapon in the right hand.
    private void Place(Item gun, GunStats stats)
    {
        _shown.Clear();
        if (!_player.IsDead)
        {
            Vector3 hand = _player.HandPosition;
            bool melee = _swingTime >= 0f || (_meleeDown && _meleeHeld > 0.15f);
            if (melee)
            {
                if (DungeonState.Melee.Model is { } key)
                {
                    MeleeDef def = DungeonState.Melee.Melee;
                    float half = MathHelper.ToRadians(Math.Max(def.Arc, 70f)) * 0.5f;
                    float t = _swingTime < 0f ? 0f : Math.Clamp(_swingTime / (_swingLength * 0.6f), 0f, 1f);
                    float yaw = _swingTime < 0f ? -half : MathHelper.Lerp(-half, half, t);
                    Vector3 direction = Vector3.TransformNormal(_player.Facing, Matrix.CreateRotationZ(yaw));
                    // A heavy attack and a waiting one are held high.
                    direction.Z += _swingTime < 0f ? 0.9f : _swingHeavy ? 1.2f * (1f - t) - 0.3f * t : 0f;
                    Put(Model(key, "melee"), hand, Along(Vector3.Normalize(direction)));
                }
            }
            else if (gun != null && !_player.IsCarrying)
            {
                Matrix rotation = Along(_player.Facing);
                float reload = ReloadFraction;
                if (Reloading) rotation = Matrix.CreateRotationX(-MathF.Sin(reload * MathF.PI) * 0.9f) * rotation;
                Put(Model(gun.Model, "gun"), hand, rotation);
                DungeonSockets.Gun sockets = DungeonSockets.All[gun.Key];
                foreach (Item attachment in gun.Fitted)
                {
                    Vector3 socket = attachment.Attachment.Slot switch
                    {
                        AttachmentSlot.Muzzle => sockets.Muzzle, AttachmentSlot.Optic => sockets.Optic,
                        AttachmentSlot.Magazine => sockets.Magazine, AttachmentSlot.Under => sockets.Under, _ => sockets.Stock,
                    };
                    Put(Model(attachment.Model, attachment.Attachment.Slot.ToString()),
                        hand + rotation.Right * socket.X + rotation.Up * socket.Y + rotation.Backward * socket.Z, rotation);
                }
            }
        }
        foreach (var (id, entity) in _models)
            if (entity != null && !_shown.Contains(id)) entity.WorldTransform.Hidden = true;
    }
}
