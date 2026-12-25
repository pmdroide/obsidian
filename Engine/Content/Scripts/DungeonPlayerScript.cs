using Engine.Animation;
using Engine.Components;
using Engine.Destruction;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Engine.Scripting;

/// <summary>What the player wants to do this frame, from the keyboard, a gamepad or <see cref="DungeonBotScript"/>.</summary>
public struct DungeonIntent
{
    /// <summary>World directions: +Y is up the screen.</summary>
    public Vector2 Move;
    /// <summary>The point the player aims at, and the enemy under the cursor (or null).</summary>
    public Vector3 Aim;
    public BasicEntity Target;
    /// <summary>Held down.</summary>
    public bool Fire, Melee;
    /// <summary>Pressed this frame.</summary>
    public bool Dash, Use, Reload, Potion, Grenade, Throw, Slot1, Slot2, Swap;
}

/// <summary>
/// The player of the Bone City (PunchDungeon), on a hidden Dynamic capsule named "Player": WASD moves in world axes under
/// a fixed high camera, the mouse aims, Space dashes, Q drinks the potion, F picks up and throws props. The visible hero
/// (dg_hero) is spawned by the script and placed at the capsule's feet. Weapons are <see cref="DungeonWeaponScript"/>.
/// </summary>
public sealed class DungeonPlayerScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-player";

    private const float WalkSpeed = 5.2f, GroundAcceleration = 60f, AirAcceleration = 8f;
    private const float HalfHeight = 1f, FootProbe = 0.3f;
    private const float DashDistance = 4f, DashSeconds = 0.22f, DashCooldown = 1.2f;
    private const float PotionHeal = 60f, PotionCooldown = 20f;
    private const float FallDamage = 25f, FallDepth = -6f, LaunchHeight = 2.6f;
    private const float ChestHeight = 0.25f, AimPlane = 1.1f;
    private static readonly Vector3 CameraOffset = new(0f, -9.5f, 11.5f);
    private const string Hero = "GameObjects/Models/dg_hero/dg_hero";

    [Tooltip("Vertical field of view in degrees")]
    public float FieldOfView = 40f;
    [Tooltip("Ground shake from falling buildings (0 = none)")]
    public float QuakeScale = 1f;

    public float Health { get; private set; } = 100f;
    public bool IsDead { get; private set; }
    public float PotionLeft { get; private set; }
    public float DashLeft => _dashCooldown;
    /// <summary>Rises to 1 when hurt and fades; the HUD flashes the screen edges with it.</summary>
    public float HurtFlash { get; private set; }
    public DungeonIntent Intent { get; private set; }
    /// <summary>Set every frame by the bot; null = the keyboard, mouse and gamepad.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public DungeonIntent? Driven { get; set; }
    /// <summary>Walking speed, set by the weapon in hand (1 = full).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public float MoveFactor { get; set; } = 1f;
    /// <summary>How much further the camera looks towards the cursor (a scope), in metres.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public float CameraReach { get; set; }

    public Vector3 Feet => Position - new Vector3(0f, 0f, HalfHeight);
    /// <summary>Where shots start.</summary>
    public Vector3 Chest => Position + new Vector3(0f, 0f, ChestHeight);
    public BasicEntity HeroObject => _hero;
    /// <summary>The flat direction the hero faces.</summary>
    public Vector3 Facing => _facing;

    private BasicEntity _hero, _carried;
    private AnimatorComponent _animator;
    private Vector3 _facing = Vector3.UnitY, _safe, _olderSafe, _dashDirection, _camera, _cameraVelocity, _focus;
    private bool _grounded, _cameraReady;
    private float _safeTimer, _dashTimer, _dashCooldown, _deathTime, _buriedTime, _oneShot, _kick;
    private DestructionEffects _effects;
    private float _quakeStrength, _quakeTime, _quakeClock;

    public override void Start()
    {
        Health = 100f;
        IsDead = false;
        PotionLeft = _dashTimer = _dashCooldown = _deathTime = _oneShot = 0f;
        MoveFactor = 1f;
        _safe = _olderSafe = Position;
        _cameraReady = false;
        _facing = Vector3.UnitY;
        if (GameObject != null) GameObject.WorldTransform.Hidden = true;
        PunchState.Thrown.Clear();
        DungeonState.Reset();

        _hero = Spawn("dg_hero", Feet, "Hero");
        if (_hero != null)
        {
            _animator = new AnimatorComponent
            {
                ClipSource = "GameObjects/Player/Walking", InPlace = true,
                Actions = new()
                {
                    new() { Name = "Walk", ClipSource = "GameObjects/Player/Walking", Speed = 1.7f },
                    new() { Name = "Idle", ClipSource = Hero, ClipName = "Idle" },
                    new() { Name = "Dash", ClipSource = Hero, ClipName = "Dash", Loop = false },
                    new() { Name = "Swing", ClipSource = Hero, ClipName = "Swing", Loop = false },
                    new() { Name = "Smash", ClipSource = Hero, ClipName = "Smash", Loop = false },
                },
                StartAction = "Idle", FadeTime = 0.12f,
            };
            _hero.AddComponent(_animator);
        }

        Camera camera = MainCamera;
        if (camera != null)
        {
            camera.FieldOfView = MathHelper.ToRadians(Math.Clamp(FieldOfView, 20f, 90f));
            camera.NearPlane = 0.5f;
        }
        MouseCaptured = false;
        PunchEnemyScript.PlayerHurt = OnEnemyHit;
        _effects = GameFlow.SceneLogic?.Destructibles?.Effects;
        if (_effects != null) _effects.Shaken += OnShaken;
    }

    public override void Stop()
    {
        PunchEnemyScript.PlayerHurt = null;
        if (_effects != null) _effects.Shaken -= OnShaken;
        _effects = null;
        _carried = null;
    }

    private bool OnEnemyHit(BasicEntity target, float damage, Vector3 from)
    {
        if (target != GameObject) return false;
        Hurt(damage, from);
        return true;
    }

    public override void Update()
    {
        float dt = DeltaTime;
        if (GameFlow.Paused) return;
        if (!DungeonState.Won && !IsDead) DungeonState.Seconds += dt;
        if (DungeonState.MessageSeconds > 0f) DungeonState.MessageSeconds -= dt;
        PotionLeft = Math.Max(0f, PotionLeft - dt);
        _dashCooldown = Math.Max(0f, _dashCooldown - dt);
        _oneShot = Math.Max(0f, _oneShot - dt);
        HurtFlash = Math.Max(0f, HurtFlash - dt * 2.5f);
        _kick = Math.Max(0f, _kick - dt * 4f);

        DungeonIntent intent = IsDead || DungeonState.Won || DebugScreen.ConsoleOpen ? default : Driven ?? ReadInput();
        if (IsDead)
        {
            intent.Aim = Feet + _facing;
            _deathTime += dt;
            Velocity = new Vector3(0f, 0f, Velocity.Z);
            _carried = null;
        }
        Intent = intent;

        if (!IsDead)
        {
            Turn(intent);
            Move(intent, dt);
            Carry(intent);
            Use(intent);
            if (intent.Potion && PotionLeft <= 0f && Health < 100f)
            {
                Health = Math.Min(100f, Health + PotionHeal);
                PotionLeft = PotionCooldown;
                PlaySound("Audio/Dungeon/potion.wav", 0.8f);
            }
        }
        CheckLaunched();
        CheckFall();
        CheckBuried(dt);
        PlaceHero(intent, dt);
        UpdateCamera(intent, dt);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  INPUT AND AIM
    ////////////////////////////////////////////////////////////////////////////////

    private DungeonIntent ReadInput()
    {
        Vector2 move = GetVector("Move");
        var intent = new DungeonIntent
        {
            Move = move,
            Fire = IsActionDown("Attack"),
            Melee = Logic.Input.mouseState.RightButton == ButtonState.Pressed || GameInput.IsDown(Buttons.LeftTrigger),
            Dash = GameInput.WasPressed(Keys.Space) || GameInput.WasPressed(Buttons.A),
            Use = GameInput.WasPressed(Keys.E) || GameInput.WasPressed(Buttons.X),
            Reload = GameInput.WasPressed(Keys.R) || GameInput.WasPressed(Buttons.B),
            Potion = GameInput.WasPressed(Keys.Q) || GameInput.WasPressed(Buttons.LeftShoulder),
            Grenade = GameInput.WasPressed(Keys.G) || GameInput.WasPressed(Buttons.RightShoulder),
            Throw = GameInput.WasPressed(Keys.F) || GameInput.WasPressed(Buttons.Y),
            Slot1 = GameInput.WasPressed(Keys.D1),
            Slot2 = GameInput.WasPressed(Keys.D2),
            Swap = GameInput.MouseScroll != 0 || GameInput.WasPressed(Buttons.DPadRight),
        };
        Vector2 stick = GameInput.RightStick;
        if (GameInput.LastDevice == InputDevice.GamePad && stick.LengthSquared() > 0.09f)
        {
            intent.Aim = Feet + new Vector3(stick * 6f, AimPlane);
            return intent;
        }

        // An enemy under the cursor is aimed at where the cursor touches it; otherwise the aim is the cursor's point
        // on a flat plane at gun height.
        Ray ray = MouseRay;
        if (RaycastBodyParts(ray.Position, ray.Direction, 80f, out RaycastHit hit) && FindScript<PunchEnemyScript>(hit.GameObject) != null)
        {
            intent.Aim = hit.Point;
            intent.Target = hit.GameObject;
            return intent;
        }
        float height = Feet.Z + AimPlane;
        float t = Math.Abs(ray.Direction.Z) > 1e-4f ? (height - ray.Position.Z) / ray.Direction.Z : 0f;
        intent.Aim = t > 0f ? ray.Position + ray.Direction * t : Chest + _facing * 5f;
        return intent;
    }

    private void Turn(DungeonIntent intent)
    {
        Vector3 to = intent.Aim - Position;
        to.Z = 0f;
        if (to.LengthSquared() > 0.04f) _facing = Vector3.Normalize(to);
    }

    // The nearest chest or item by distance to the player (a ray from the camera 15 m away would not do).
    private void Use(DungeonIntent intent)
    {
        IDungeonUsable best = null;
        float nearest = float.MaxValue;
        foreach (IDungeonUsable usable in DungeonState.Usables)
        {
            Vector3 to = usable.Where - Position;
            float distance = new Vector2(to.X, to.Y).Length();
            if (distance > usable.Reach || Math.Abs(to.Z) > 2.5f || distance >= nearest) continue;
            best = usable;
            nearest = distance;
        }
        if (!ReferenceEquals(best, DungeonState.Focus)) DungeonState.Version++;
        DungeonState.Focus = best;
        if (intent.Use) best?.Use();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  MOVEMENT
    ////////////////////////////////////////////////////////////////////////////////

    private void Move(DungeonIntent intent, float dt)
    {
        UpdateGround();
        var wish = new Vector3(intent.Move, 0f);
        if (wish.LengthSquared() > 1f) wish.Normalize();

        if (intent.Dash && _dashCooldown <= 0f)
        {
            _dashDirection = wish.LengthSquared() > 0.01f ? Vector3.Normalize(wish) : _facing;
            _dashTimer = DashSeconds;
            _dashCooldown = DashCooldown;
            Play("Dash", DashSeconds);
            PlaySound("Audio/Punch/whoosh2.wav", 0.8f);
        }
        if (_dashTimer > 0f)
        {
            _dashTimer -= dt;
            float speed = DashDistance / DashSeconds;
            Velocity = _dashTimer > 0f
                ? new Vector3(_dashDirection.X * speed, _dashDirection.Y * speed, Math.Min(Velocity.Z, 0f))
                : new Vector3(_dashDirection.X * WalkSpeed, _dashDirection.Y * WalkSpeed, Velocity.Z);
            return;
        }

        Vector3 velocity = Velocity;
        if (_grounded || wish != Vector3.Zero)
        {
            Vector3 change = wish * (WalkSpeed * MoveFactor) - new Vector3(velocity.X, velocity.Y, 0f);
            float limit = (_grounded ? GroundAcceleration : AirAcceleration) * dt;
            if (change.LengthSquared() > limit * limit) change = Vector3.Normalize(change) * limit;
            velocity += change;
        }
        Velocity = velocity;
    }

    private void UpdateGround()
    {
        _grounded = false;
        Span<Vector2> offsets = stackalloc Vector2[] { Vector2.Zero, new(FootProbe, 0), new(-FootProbe, 0), new(0, FootProbe), new(0, -FootProbe) };
        int solid = 0;
        foreach (Vector2 offset in offsets)
            if (Raycast(Position + new Vector3(offset, 0f), -Vector3.UnitZ, HalfHeight + 0.15f, out _)) solid++;
        _grounded = solid > 0;
        // A safe spot has floor all around; the one before the last is used, which is further from any edge.
        _safeTimer -= DeltaTime;
        if (solid < offsets.Length || _safeTimer > 0f || Position.Z < 0f || Position.Z > 1.6f) return;
        _safeTimer = 0.5f;
        _olderSafe = _safe;
        _safe = Position;
    }

    // Nobody jumps in this game, so upward speed only comes from being squeezed between a body and a wall; and there
    // is nothing to stand on up high.
    private void CheckLaunched()
    {
        if (Velocity.Z > 1f) Velocity = new Vector3(Velocity.X, Velocity.Y, 1f);
        if (Position.Z <= LaunchHeight) return;
        Velocity = Vector3.Zero;
        Position = _olderSafe;
        _dashTimer = 0f;
    }

    private void CheckFall()
    {
        if (Position.Z > FallDepth) return;
        Log($"BOT fell at ({Position.X:0.0},{Position.Y:0.0}), back to ({_olderSafe.X:0.0},{_olderSafe.Y:0.0})");
        Velocity = Vector3.Zero;
        Position = _olderSafe;
        _dashTimer = 0f;
        Hurt(FallDamage, null, evenDashing: true);
        DungeonState.Show("YOU FELL");
    }

    // Stuck under rubble: something solid right above the head and no movement for 2 s.
    private void CheckBuried(float dt)
    {
        bool covered = !IsDead && Raycast(Position, Vector3.UnitZ, HalfHeight + 0.05f, out RaycastHit above) && above.GameObject != GameObject;
        _buriedTime = covered && Velocity.LengthSquared() < 0.25f ? _buriedTime + dt : 0f;
        if (_buriedTime < 2f) return;
        _buriedTime = 0f;
        Position = _olderSafe;
        Velocity = Vector3.Zero;
        DungeonState.Show("FREED", 1.2f);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  THE HERO
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>Plays one of the hero's one-shot clips over walking and aiming.</summary>
    public void Play(string action, float seconds)
    {
        _oneShot = seconds;
        _animator?.PlayOnce(action, "Idle", 0.04f);
    }

    private void PlaceHero(DungeonIntent intent, float dt)
    {
        if (_hero == null) return;
        _hero.Position = Feet;
        // The hero faces -Y as imported.
        Matrix rotation = Matrix.CreateRotationZ(MathF.Atan2(_facing.X, -_facing.Y));
        if (IsDead) rotation = Matrix.CreateRotationX(-MathF.Min(_deathTime * 3f, 1f) * 1.45f) * rotation;
        _hero.RotationMatrix = rotation;

        float speed = new Vector2(Velocity.X, Velocity.Y).Length();
        if (_oneShot <= 0f) _animator?.Play(speed > 0.6f && !IsDead ? "Walk" : "Idle");

        SkinningData skeleton = SkinningData.From(_hero.Model);
        if (skeleton == null) return;
        _hero.BonePose.Clear();
        if (_oneShot > 0f || IsDead) return;
        // Holding the gun: the right arm forward, the left too for a long one.
        Item gun = DungeonState.Gun;
        if (gun == null) return;
        bool twoHanded = gun.Gun.Class != "Sidearm";
        Pose(skeleton, "RightArm", new Vector3(0f, 0f, 75f));
        if (twoHanded)
        {
            Pose(skeleton, "LeftArm", new Vector3(0f, 0f, -65f));
            Pose(skeleton, "LeftForeArm", new Vector3(0f, 0f, -35f));
        }
    }

    private void Pose(SkinningData skeleton, string bone, Vector3 degrees)
    {
        int i = FindBone(skeleton, bone);
        if (i < 0) return;
        Vector3 turn = degrees * (MathHelper.Pi / 180f);
        _hero.BonePose.Set(skeleton, i, Quaternion.CreateFromYawPitchRoll(turn.Y, turn.X, turn.Z));
    }

    private static int FindBone(SkinningData skeleton, string bone)
    {
        for (int i = 0; i < skeleton.BoneCount; i++)
        {
            string name = skeleton.BoneNames[i];
            if (name.AsSpan(name.LastIndexOf(':') + 1).SequenceEqual(bone)) return i;
        }
        return -1;
    }

    /// <summary>Where the right hand is now, after the hero moved this frame.</summary>
    public Vector3 HandPosition
    {
        get
        {
            Vector3 fallback = Chest + _facing * 0.45f;
            if (_hero == null) return fallback;
            SkinningData skeleton = SkinningData.From(_hero.Model);
            Matrix[] bones = _hero.BonePose.ModelBones(_hero);
            int hand = skeleton == null ? -1 : FindBone(skeleton, "RightHand");
            if (bones == null || hand < 0 || hand >= bones.Length) return fallback;
            return (bones[hand] * Matrix.CreateScale(_hero.Scale) * _hero.RotationMatrix * Matrix.CreateTranslation(_hero.Position)).Translation;
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  CAMERA
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>A shot's kick moves the camera a little, never the aim.</summary>
    public void Kick(float strength) => _kick = Math.Min(0.35f, _kick + strength);

    private void OnShaken(Vector3 point, float strength, float seconds, float range)
    {
        float s = DestructionEffects.Falloff(strength, Vector3.Distance(Position, point), range) * QuakeScale;
        if (s < 0.02f) return;
        _quakeStrength = Math.Min(1f, s);
        _quakeTime = Math.Max(0.1f, seconds);
    }

    private void UpdateCamera(DungeonIntent intent, float dt)
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        Vector3 toward = IsDead ? Vector3.Zero : (intent.Aim - Position) * (0.15f + CameraReach * 0.02f);
        toward.Z = 0f;
        float most = 2f + CameraReach;
        if (toward.Length() > most) toward = Vector3.Normalize(toward) * most;
        Vector3 focus = Position + toward;
        // Falling into the pit: the camera stays up.
        focus.Z = Math.Max(focus.Z, 0f);

        Vector3 wanted = focus + CameraOffset;
        if (!_cameraReady || Vector3.DistanceSquared(wanted, _camera) > 400f)
        {
            _camera = wanted;
            _focus = focus;
            _cameraVelocity = Vector3.Zero;
            _cameraReady = true;
        }
        _camera = ScriptMath.SmoothDamp(_camera, wanted, ref _cameraVelocity, 0.12f, Math.Max(dt, 1e-4f));
        _focus = _camera - CameraOffset;

        _quakeTime = Math.Max(0f, _quakeTime - dt);
        _quakeClock += dt;
        float quake = _quakeTime > 0f ? _quakeStrength * Math.Min(1f, _quakeTime) : 0f;
        float shake = quake * 0.25f + _kick * 0.25f;
        Vector3 offset = new(MathF.Sin(_quakeClock * 47f), MathF.Sin(_quakeClock * 39f + 1f), MathF.Sin(_quakeClock * 53f + 2f));
        camera.Position = _camera + offset * shake;
        camera.Forward = Vector3.Normalize(_focus - _camera);
        camera.Up = Vector3.UnitZ;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PICKING UP AND THROWING
    ////////////////////////////////////////////////////////////////////////////////

    private const float CarryMaxMass = 40f, ThrowSpeed = 17f;

    public bool IsCarrying => _carried != null;

    private void Carry(DungeonIntent intent)
    {
        if (_carried == null)
        {
            if (!intent.Throw) return;
            float best = 2.2f;
            foreach (BasicEntity entity in GameFlow.SceneLogic?.BasicEntities ?? new())
            {
                if (entity == GameObject || entity.DynamicBody == null || entity.Mass > CarryMaxMass) continue;
                float distance = Vector3.Distance(entity.Position, Position);
                if (distance >= best || FindScript<PunchEnemyScript>(entity) != null) continue;
                best = distance;
                _carried = entity;
            }
            if (_carried != null) PunchState.Thrown.Remove(_carried);
            return;
        }
        if (_carried.DynamicBody == null) { _carried = null; return; }
        Vector3 hold = Position + _facing * 0.9f + new Vector3(0f, 0f, 0.9f);
        Vector3 offset = hold - _carried.Position;
        if (offset.Length() > 4f) { _carried = null; return; }
        if (intent.Throw || intent.Fire)
        {
            Vector3 direction = Vector3.Normalize(intent.Aim - _carried.Position + new Vector3(0f, 0f, 0.3f));
            SetVelocity(_carried, direction * ThrowSpeed);
            PunchState.Thrown[_carried] = Time + 3f;
            PlaySound("Audio/Punch/whoosh1.wav", 0.9f);
            _carried = null;
            return;
        }
        Vector3 velocity = offset * 12f;
        if (velocity.Length() > 14f) velocity = Vector3.Normalize(velocity) * 14f;
        SetVelocity(_carried, velocity);
        SetAngularVelocity(_carried, Vector3.Zero);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  HEALTH
    ////////////////////////////////////////////////////////////////////////////////

    public void Heal(float amount) => Health = Math.Min(100f, Health + amount);

    /// <summary>A hit or a fall. No damage during a dash.</summary>
    public void Hurt(float amount, Vector3? from, bool evenDashing = false)
    {
        if (IsDead || !(amount > 0f) || (_dashTimer > 0f && !evenDashing)) return;
        Health = Math.Max(0f, Health - amount);
        HurtFlash = 1f;
        _kick = Math.Max(_kick, 0.15f);
        PlaySound("Audio/Punch/thud1.wav", 0.7f);
        if (Health > 0f) return;
        IsDead = true;
        _deathTime = 0f;
        DungeonState.Show("YOU DIED  -  press Enter to try again", 3600f);
    }
}
