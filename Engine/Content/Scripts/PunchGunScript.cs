using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Engine.Scripting;

/// <summary>
/// The pistol and shotgun of the PunchDemolition scene, on the player next to <see cref="PunchPlayerScript"/>.
/// 1 = fists, 2 = pistol, 3 = shotgun; Attack fires. A shot carries a force: enemies lose a limb once it has taken
/// enough (<see cref="PunchEnemyScript.TakeShot"/>), walls break and loose props are thrown. The pellets of one
/// blast that hit the same body region add up, so the shotgun takes limbs off up close and only wounds far away.
/// The models are Content/GameObjects/Models/pistol and shotgun (.omodel, rebuild with Engine.exe --model ... --import).
/// </summary>
public sealed class PunchGunScript : ScriptBehaviour
{
    public const string ScriptId = "punch-gun";

    public enum Weapon { Fists, Pistol, Shotgun }

    [Tooltip("The weapon in hand when Play starts")]
    public Weapon StartWeapon = Weapon.Pistol;
    [Tooltip("Force of a pistol bullet")]
    public float PistolForce = 5f;
    [Tooltip("Force of one shotgun pellet")]
    public float PelletForce = 2f;
    [Range(1, 20)]
    public int Pellets = 9;
    [Tooltip("Half angle (degrees) of the shotgun's cone")]
    public float Spread = 4f;
    [Tooltip("Distance (m) up to which a shot keeps its full force; it fades to a quarter at Range")]
    public float FullForceRange = 6f;
    public float Range = 40f;

    private const float FlashTime = 0.05f, PistolDelay = 0.25f, ShotgunDelay = 0.9f;

    private PunchPlayerScript _player;
    private BasicEntity _pistol, _shotgun, _flash;
    private Weapon _weapon;
    private float _cooldown, _flashTimer, _recoil;

    public override void Start()
    {
        _player = FindScript<PunchPlayerScript>(GameObject);
        _pistol = Spawn("pistol", Position, "Pistol");
        _shotgun = Spawn("shotgun", Position, "Shotgun");
        _flash = Spawn("IsoSphere", Position, "Muzzle Flash");
        if (_flash != null)
        {
            _flash.Scale = new Vector3(0.05f, 0.09f, 0.05f);
            _flash.AddComponent(new MaterialComponent
            {
                MaterialType = MaterialEffect.MaterialTypes.Emissive,
                Red = 1f, Green = 0.75f, Blue = 0.3f, EmissiveStrength = 3f, CastShadows = false,
            });
        }
        _cooldown = _flashTimer = _recoil = 0f;
        Equip(StartWeapon);
    }

    public override void Stop()
    {
        if (_player != null) _player.GunEquipped = false;
    }

    public override void Update()
    {
        float dt = DeltaTime;
        _cooldown -= dt;
        _flashTimer -= dt;
        _recoil = Math.Max(0f, _recoil - dt * 6f);
        bool playing = _player != null && !_player.IsDead && !Cutscenes.IsPlaying;
        if (playing && !DebugScreen.ConsoleOpen)
        {
            if (GameInput.WasPressed(Keys.D1)) Equip(Weapon.Fists);
            if (GameInput.WasPressed(Keys.D2)) Equip(Weapon.Pistol);
            if (GameInput.WasPressed(Keys.D3)) Equip(Weapon.Shotgun);
            if (_weapon != Weapon.Fists && _cooldown <= 0f && WasActionPressed("Attack")) Fire();
        }
        // The player script clears the HUD state when it starts, which is after this one on a reload.
        if (PunchState.Weapon.Length == 0) ShowWeapon();
        Place(playing);
    }

    private void Equip(Weapon weapon)
    {
        _weapon = weapon;
        if (_player != null) _player.GunEquipped = weapon != Weapon.Fists;
        ShowWeapon();
    }

    private void ShowWeapon()
    {
        PunchState.Weapon = $"{_weapon.ToString().ToUpperInvariant()}    1 fists  ·  2 pistol  ·  3 shotgun";
        PunchState.Version++;
    }

    // Holds the gun low on the right of the view; the muzzle flash sits at its end.
    private void Place(bool playing)
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        Vector3 forward = camera.Forward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitZ));
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));
        Matrix rotation = Matrix.Identity;
        rotation.Right = right;
        rotation.Up = forward;
        rotation.Backward = up;
        rotation = rotation * Matrix.CreateFromAxisAngle(right, _recoil * 0.25f);

        bool shotgun = _weapon == Weapon.Shotgun;
        Vector3 hold = camera.Position + right * 0.17f + forward * (0.45f - _recoil * 0.08f) - up * 0.16f;
        foreach (BasicEntity gun in new[] { _pistol, _shotgun })
        {
            if (gun == null) continue;
            gun.WorldTransform.Hidden = !playing || _weapon == Weapon.Fists || (gun == _shotgun) != shotgun;
            gun.Position = hold;
            gun.RotationMatrix = rotation;
        }
        if (_flash == null) return;
        _flash.WorldTransform.Hidden = !playing || _flashTimer <= 0f;
        _flash.Position = hold + rotation.Up * (shotgun ? 0.62f : 0.2f) + rotation.Backward * 0.04f;
        _flash.RotationMatrix = rotation;
    }

    private void Fire()
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        bool shotgun = _weapon == Weapon.Shotgun;
        _cooldown = shotgun ? ShotgunDelay : PistolDelay;
        _flashTimer = FlashTime;
        _recoil = 1f;
        _player.Kick(shotgun ? 4f : 1.5f);
        PlaySound(shotgun ? "Audio/Punch/shotgun.wav" : "Audio/Punch/pistol.wav", 0.8f, pitch: (Random.Shared.NextSingle() - 0.5f) * 0.1f);

        Vector3 origin = _player.Eye, forward = camera.Forward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitZ));
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));
        float cone = MathF.Tan(MathHelper.ToRadians(Spread));

        // One entry per enemy and body region, so the pellets of a blast add up.
        var wounds = new Dictionary<(PunchEnemyScript, BodyRegion), (RaycastHit Hit, Vector3 Direction, float Force)>();
        int count = shotgun ? Pellets : 1;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = forward;
            if (shotgun && i > 0)
            {
                float angle = Random.Shared.NextSingle() * MathHelper.TwoPi, radius = MathF.Sqrt(Random.Shared.NextSingle()) * cone;
                direction = Vector3.Normalize(forward + (right * MathF.Cos(angle) + up * MathF.Sin(angle)) * radius);
            }
            if (!RaycastBodyParts(origin, direction, Range, out RaycastHit hit)) continue;
            float fade = MathHelper.Clamp((hit.Distance - FullForceRange) / Math.Max(1f, Range - FullForceRange), 0f, 1f);
            float force = (shotgun ? PelletForce : PistolForce) * (1f - 0.75f * fade);

            var enemy = FindScript<PunchEnemyScript>(hit.GameObject);
            if (enemy != null)
            {
                var dismember = hit.GameObject.GetComponent<DismemberComponent>();
                BodyRegion region = hit.RagdollPart is { } part && dismember != null ? dismember.RegionOf(part) : BodyRegion.Other;
                wounds[(enemy, region)] = wounds.TryGetValue((enemy, region), out var sum)
                    ? (sum.Hit, sum.Direction, sum.Force + force)
                    : (hit, direction, force);
            }
            else if (hit.GameObject?.GetComponent<DestructibleComponent>() is { } structure)
                structure.Damage(hit, 0.15f, shotgun ? 4f : 5f, direction);
            else if (hit.GameObject?.DynamicBody != null)
                AddImpulseAtPosition(hit.GameObject, direction * Math.Min(hit.GameObject.Mass * force, 250f), hit.Point);
        }
        foreach (var ((enemy, _), wound) in wounds) enemy.TakeShot(wound.Hit, wound.Direction, wound.Force);
    }
}
