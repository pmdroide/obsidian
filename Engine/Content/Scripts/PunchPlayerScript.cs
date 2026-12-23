using Engine.Destruction;
using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Vista;

namespace Engine.Scripting;

/// <summary>What the HUD of the PunchTest scene shows; <see cref="PunchGameScript"/> fills it, the player draws it.</summary>
public static class PunchState
{
    public static int Wave, WaveCount = 3, EnemiesLeft, Score, Multiplier = 1;
    public static string Message = "";
    public static float MessageSeconds;
    public static int Version;
    /// <summary>The weapon line of the HUD (<see cref="PunchGunScript"/>); empty in scenes without guns.</summary>
    public static string Weapon = "";
    /// <summary>Set before a restart with R, so <see cref="PunchIntroScript"/> doesn't play the intro again.</summary>
    public static bool SkipIntro;
    /// <summary>Props the player threw, and the time until which they knock enemies down (<see cref="PunchEnemyScript"/> reads it).</summary>
    public static readonly Dictionary<BasicEntity, float> Thrown = new();

    public static void Reset()
    {
        Thrown.Clear();
        Wave = 0;
        EnemiesLeft = 0;
        Score = 0;
        Multiplier = 1;
        Message = "";
        MessageSeconds = 0;
        Weapon = "";
        Version++;
    }

    public static void Show(string message, float seconds = 2.2f)
    {
        Message = message ?? "";
        MessageSeconds = seconds;
        Version++;
    }
}

/// <summary>
/// First-person player of the PunchTest scene: the CollisionTest movement (Move, Sprint, Jump, Look; the mouse is
/// captured), two fists and the punches. Attack tap = light punch, alternating hands; hold for 0.35 s and release = heavy
/// punch. The punch tests the view once, when the fist is fully extended (a ray along the view plus four around it, reach
/// 2.2 m) and hands what it hit to <see cref="PunchEnemyScript.TakePunch"/>; a Dynamic prop gets an impulse. Health 100:
/// an enemy hit takes 12, it recovers after 4 s, falling off the roof costs 40 and puts you back at the last safe spot.
/// R restarts.
/// </summary>
public sealed class PunchPlayerScript : ScriptBehaviour
{
    public const string ScriptId = "punch-player";
    private const string DocumentPath = "UI/PunchGame";

    private const float WalkSpeed = 4.5f, RunSpeed = 7.5f, JumpSpeed = 5.5f;
    private const float GroundAcceleration = 40f, AirAcceleration = 8f;
    private const float HalfHeight = 1f, EyeHeight = 0.7f, FootProbe = 0.3f, JumpBuffer = 0.15f;
    private const float MouseSensitivity = 0.15f;
    private const float Reach = 2.2f, RayOffset = 0.12f;
    private const float HeavyHold = 0.35f;
    private const float LightOut = 0.09f, LightBack = 0.18f, HeavyOut = 0.12f, HeavyBack = 0.3f;
    private const float RegenDelay = 4f, RegenPerSecond = 8f;

    [Tooltip("Vertical field of view in degrees")]
    public float FieldOfView = 65f;
    [Tooltip("Near clip distance of the camera (m): fists and enemies in punching range need it small")]
    public float NearPlane = 0.1f;
    [Tooltip("Speed (m/s) a light punch gives a Dynamic prop")]
    public float LightPropSpeed = 4f;
    [Tooltip("Speed (m/s) a heavy punch gives a Dynamic prop")]
    public float HeavyPropSpeed = 8f;
    [Tooltip("Height of the roof (m); below it the player counts as fallen off. 0 turns the fall check off (ground-level scenes)")]
    public float RoofHeight = 12f;
    [Tooltip("Damage taken when falling off the roof (below Roof Height - 4)")]
    public float FallDamage = 40f;
    [Tooltip("Ground shake from collapsing and landing buildings (0 = none, 1 = normal)")]
    public float QuakeScale = 1f;
    [Tooltip("Bunny hop: hold Jump to keep hopping without friction, strafe in the air (move keys + turn the view) to gain speed")]
    public bool BunnyHop;
    [Tooltip("Third person camera behind the player. V toggles it while playing (if Allow View Toggle is on)")]
    public bool ThirdPerson;
    [Tooltip("Lets V switch between first and third person")]
    public bool AllowViewToggle = true;
    [Tooltip("Distance (m) of the third person camera behind the player")]
    public float ThirdPersonDistance = 3.2f;
    [Tooltip("Bunny hop: speed (m/s) along the wish direction that air strafing can build up to per frame")]
    public float AirStrafeCap = 0.8f;
    [Tooltip("Bunny hop: air strafe acceleration (m/s²)")]
    public float AirStrafeAcceleration = 60f;

    public float Health { get; private set; } = 100f;
    public bool IsDead => _dead;
    public int LimbsPopped { get; private set; }
    /// <summary>A gun is out (<see cref="PunchGunScript"/>): the fists are put away and Attack fires instead of punching.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool GunEquipped { get; set; }
    /// <summary>Where the player looks from (also in third person).</summary>
    public Vector3 Eye => _eye;
    /// <summary>A kick of the view, e.g. a gun's recoil (degrees).</summary>
    public void Kick(float pitch) => _kickPitch += pitch;

    private sealed class Fist
    {
        public BasicEntity Hand, Arm;
        public float Side;                // +1 right, -1 left
        public float Timer = -1f;         // < 0 idle
        public bool Heavy, Hit;
        public float HoldTimer;
    }

    private readonly Fist[] _fists = { new() { Side = 1 }, new() { Side = -1 } };
    private int _nextHand;
    private Vector3 _spawn, _lastSafe;
    private float _yaw, _pitch;
    private bool _grounded;
    private BasicEntity _ground;
    private float _attackHeld;
    private bool _charging;
    private float _regenTimer, _deathTime;
    private bool _dead, _poppedThisPunch;
    private Vector3 _eye;
    // Power needs to beat the block's toughness at the edge of the punch, not just in its middle (concrete 4, brick 3, wood 2):
    // heavy 6 digs concrete about 0.3 m wide per punch, light 3 chips plaster, wood and tiles and scratches brick.
    private const float StructureLightPower = 3f, StructureHeavyPower = 6f;
    private float _kickPitch, _shake, _bob, _pulse;

    private UIManager _ui;
    private int _stateVersion = -1;

    private static readonly string[] Whoosh = { "Audio/Punch/whoosh1.wav", "Audio/Punch/whoosh2.wav" };
    private static readonly string[] Thud = { "Audio/Punch/thud1.wav", "Audio/Punch/thud2.wav" };

    public override void Start()
    {
        _spawn = _lastSafe = Position;
        Health = 100f;
        _dead = false;
        LimbsPopped = 0;
        Vector3 forward = MainCamera?.Forward ?? Forward;
        _yaw = MathHelper.ToDegrees(MathF.Atan2(forward.Y, forward.X));
        _pitch = Math.Clamp(MathHelper.ToDegrees(MathF.Asin(Math.Clamp(forward.Z, -1f, 1f))), -85f, 85f);

        Camera camera = MainCamera;
        if (camera != null)
        {
            camera.FieldOfView = MathHelper.ToRadians(Math.Clamp(FieldOfView, 30f, 120f));
            camera.NearPlane = NearPlane;
        }
        MouseCaptured = true;

        foreach (Fist fist in _fists)
        {
            fist.Hand = SpawnPart("IsoSphere", new Vector3(0.075f, 0.11f, 0.07f), new Vector3(0.93f, 0.74f, 0.62f), "Fist");
            fist.Arm = SpawnPart("Cube", new Vector3(0.04f, 0.17f, 0.04f), new Vector3(0.18f, 0.2f, 0.26f), "Forearm");
        }

        PunchEnemyScript.AnyPartPopped += OnPartPopped;
        _quakeStrength = _quakeTime = _fovKick = 0f;
        _baseFov = camera?.FieldOfView ?? MathHelper.ToRadians(FieldOfView);
        _effects = GameFlow.SceneLogic?.Destructibles?.Effects;
        if (_effects != null)
        {
            _effects.Shaken += OnShaken;
            _effects.Thumped += OnThumped;
        }
        PunchState.Reset();
        _inCutscene = false;
        OpenHud();
        UpdateCamera();
        PlaceFists();
    }

    public override void Stop()
    {
        PunchEnemyScript.AnyPartPopped -= OnPartPopped;
        if (_effects != null)
        {
            _effects.Shaken -= OnShaken;
            _effects.Thumped -= OnThumped;
            _effects = null;
        }
        MouseCaptured = false;
        GameUI.Close(_ui);
        _ui = null;
    }

    private BasicEntity SpawnPart(string model, Vector3 scale, Vector3 color, string name)
    {
        BasicEntity part = Spawn(model, Position, name);
        if (part == null) return null;
        part.Scale = scale;
        part.AddComponent(new MaterialComponent { Red = color.X, Green = color.Y, Blue = color.Z, Roughness = 0.6f, CastShadows = false });
        return part;
    }

    public override void Update()
    {
        float dt = DeltaTime;
        if (Cutscenes.IsPlaying)
        {
            EnterCutscene();
            return;
        }
        if (_inCutscene) LeaveCutscene();
        if (!DebugScreen.ConsoleOpen)
        {
            if (!_dead)
            {
                Look();
                Move();
                if (AllowViewToggle && GameInput.WasPressed(Keys.V)) ThirdPerson = !ThirdPerson;
                Punching(dt);
                if (GunEquipped) _charging = false;
                Carrying();
            }
            else { _carried = null; Velocity = new Vector3(0f, 0f, Velocity.Z); }
            if (GameInput.WasPressed(Keys.R))
            {
                PunchState.SkipIntro = true;
                GameFlow.ReloadScene();
            }
        }
        CheckFall();
        CheckBuried(dt);
        Recover(dt);
        UpdateCamera();
        PlaceFists();
        UpdateHud(dt);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  CUTSCENES (the intro, see PunchIntroScript): no input, no HUD, no fists or capsule; the cutscene has the camera
    ////////////////////////////////////////////////////////////////////////////////

    private bool _inCutscene;

    private void EnterCutscene()
    {
        Velocity = new Vector3(0f, 0f, Velocity.Z);
        if (_inCutscene) return;
        _inCutscene = true;
        _charging = false;
        GameUI.Close(_ui);
        _ui = null;
        SetHidden(true);
    }

    private void LeaveCutscene()
    {
        _inCutscene = false;
        // Space skips the cutscene; it must not also make the player jump.
        GetAction("Jump")?.ConsumePress();
        SetHidden(false);
        OpenHud();
    }

    private void SetHidden(bool hidden)
    {
        if (GameObject != null) GameObject.WorldTransform.Hidden = hidden;
        foreach (Fist fist in _fists)
        {
            if (fist.Hand != null) fist.Hand.WorldTransform.Hidden = hidden;
            if (fist.Arm != null) fist.Arm.WorldTransform.Hidden = hidden;
        }
    }

    private void OpenHud()
    {
        _ui = GameUI.Open(DocumentPath);
        // A fresh document: write every value again.
        _shownHealth = _shownSpeed = _stateVersion = -1;
        _shownPulse = null;
        _shownFade = -1;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  MOVEMENT (like CollisionTestPlayerScript, without carrying and shoving)
    ////////////////////////////////////////////////////////////////////////////////

    private void Look()
    {
        Vector2 look = GetVector("Look");
        Vector2 mouse = MouseLookDelta * MouseSensitivity;
        _yaw -= look.X + mouse.X;
        _pitch = Math.Clamp(_pitch + look.Y + mouse.Y, -85f, 85f);
    }

    private void Move()
    {
        float yaw = MathHelper.ToRadians(_yaw);
        var forward = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
        var right = new Vector3(MathF.Sin(yaw), -MathF.Cos(yaw), 0f);
        Vector2 move = GetVector("Move");
        Vector3 wish = forward * move.Y + right * move.X;
        bool run = IsActionDown("Sprint");

        UpdateGround();
        Vector3 velocity = Velocity;
        InputAction jump = GetAction("Jump");
        bool hop = BunnyHop && _grounded && IsActionDown("Jump");
        if (BunnyHop && !_grounded && wish != Vector3.Zero)
        {
            // Source-style air strafe: only the part of the wish speed along the wish direction is capped, so turning
            // the view while strafing keeps adding speed.
            Vector3 dir = Vector3.Normalize(wish);
            float add = AirStrafeCap - Vector3.Dot(new Vector3(velocity.X, velocity.Y, 0f), dir);
            if (add > 0f) velocity += dir * Math.Min(add, AirStrafeAcceleration * DeltaTime);
        }
        else if (!hop && (_grounded || wish != Vector3.Zero))
        {
            Vector3 change = wish * (run ? RunSpeed : WalkSpeed) - new Vector3(velocity.X, velocity.Y, 0f);
            float limit = (_grounded ? GroundAcceleration : AirAcceleration) * DeltaTime;
            if (change.LengthSquared() > limit * limit) change = Vector3.Normalize(change) * limit;
            velocity += change;
        }
        if (hop || (_grounded && jump.WasPressedWithin(JumpBuffer)))
        {
            velocity.Z = JumpSpeed; // holding jump hops on the landing frame, so no ground friction slows you down
            jump.ConsumePress();
        }
        Velocity = velocity;
        if (_grounded && wish != Vector3.Zero) _bob += DeltaTime * (run ? 11f : 8f);
        if (_grounded && Position.Z > RoofHeight && Math.Abs(Position.X) < 11.5f && Math.Abs(Position.Y) < 11.5f) _lastSafe = Position;
    }

    private void UpdateGround()
    {
        _grounded = false;
        _ground = null;
        Span<Vector2> offsets = stackalloc Vector2[] { Vector2.Zero, new(FootProbe, 0), new(-FootProbe, 0), new(0, FootProbe), new(0, -FootProbe) };
        foreach (Vector2 offset in offsets)
        {
            if (!Raycast(Position + new Vector3(offset, 0f), -Vector3.UnitZ, HalfHeight + 0.12f, out RaycastHit hit)) continue;
            _grounded = true;
            _ground = hit.GameObject;
            return;
        }
    }

    private float _buriedTime;

    /// <summary>
    /// Stuck inside rubble: something solid sits right at head height and the player is not moving for 2 s.
    /// Moves the player to the top of whatever is above, or back to the last safe spot.
    /// </summary>
    private void CheckBuried(float dt)
    {
        bool covered = !_dead && Raycast(Position, Vector3.UnitZ, HalfHeight + 0.05f, out RaycastHit above) && above.GameObject != GameObject;
        _buriedTime = covered && Velocity.LengthSquared() < 0.25f ? _buriedTime + dt : 0f;
        if (_buriedTime < 2f) return;
        _buriedTime = 0f;
        Vector3 from = Position + new Vector3(0f, 0f, 40f);
        Position = Raycast(from, -Vector3.UnitZ, 80f, out RaycastHit top) && top.GameObject != GameObject
            ? top.Point + new Vector3(0f, 0f, HalfHeight + 0.1f)
            : _lastSafe;
        Velocity = Vector3.Zero;
        PunchState.Show("FREED", 1.2f);
    }

    private void CheckFall()
    {
        if (RoofHeight <= 0f || Position.Z > RoofHeight - 4f) return;
        Velocity = Vector3.Zero;
        Position = _lastSafe;
        Hurt(FallDamage, null);
        PunchState.Show("YOU FELL");
    }

    private Vector3 LookDirection()
    {
        float yaw = MathHelper.ToRadians(_yaw), pitch = MathHelper.ToRadians(_pitch);
        return new Vector3(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch));
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  GROUND SHAKE (collapsing and landing buildings, see DestructionEffects)
    ////////////////////////////////////////////////////////////////////////////////

    private DestructionEffects _effects;
    private float _quakeStrength, _quakeTime, _quakeTotal, _quakeClock, _fovKick, _baseFov;

    private float CurrentQuake => _quakeTotal > 0f && _quakeTime > 0f ? _quakeStrength * Math.Min(1f, _quakeTime / _quakeTotal * 2f) : 0f;

    private void OnShaken(Vector3 point, float strength, float seconds, float range)
    {
        float s = DestructionEffects.Falloff(strength, Vector3.Distance(Position, point), range) * QuakeScale;
        if (s < 0.02f || s < CurrentQuake) return;
        _quakeStrength = Math.Min(1f, s);
        _quakeTime = _quakeTotal = Math.Max(0.1f, seconds);
    }

    private void OnThumped(Vector3 point, float strength)
    {
        if (QuakeScale <= 0f || Vector3.Distance(Position, point) > 35f) return;
        _fovKick = Math.Max(_fovKick, 4f * strength);
    }

    private void UpdateCamera()
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        float qdt = DeltaTime;
        _quakeTime = Math.Max(0f, _quakeTime - qdt);
        _quakeClock += qdt;
        _fovKick = Math.Max(0f, _fovKick - qdt * 20f);
        camera.FieldOfView = _baseFov + MathHelper.ToRadians(_fovKick);
        float quake = CurrentQuake;
        float lower = _dead ? Math.Min(_deathTime * 0.8f, 1.2f) : 0f;
        Vector3 eye = Position + new Vector3(0f, 0f, EyeHeight - lower);
        if (_shake > 0f)
        {
            float s = _shake * 0.05f;
            eye += new Vector3(Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() - 0.5f) * s;
        }
        if (quake > 0f)
        {
            // A low rumble: slow sway plus a quick tremble, stronger the closer and heavier it is.
            float q = quake * 0.12f;
            eye += new Vector3(MathF.Sin(_quakeClock * 17f), MathF.Sin(_quakeClock * 23f + 1f), MathF.Sin(_quakeClock * 31f + 2f)) * q;
        }
        _eye = eye;
        float pitch = MathHelper.ToRadians(Math.Clamp(_pitch + _kickPitch, -89f, 89f));
        float yaw = MathHelper.ToRadians(_yaw);
        camera.Forward = new Vector3(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch));
        camera.Up = Vector3.UnitZ;
        if (quake > 0f)
        {
            // Roll the view a little around its forward axis.
            float roll = MathF.Sin(_quakeClock * 6f) * quake * MathHelper.ToRadians(2.5f);
            camera.Up = Vector3.Transform(Vector3.UnitZ, Matrix.CreateFromAxisAngle(camera.Forward, roll));
        }
        camera.Position = eye;
        if (ThirdPerson)
        {
            // Pull back behind the head, a little to the right; stop short of walls.
            Vector3 right = new Vector3(MathF.Sin(yaw), -MathF.Cos(yaw), 0f);
            Vector3 dir = -camera.Forward * ThirdPersonDistance + right * 0.5f;
            float length = dir.Length();
            dir /= length;
            if (Raycast(eye, dir, length + 0.25f, out RaycastHit wall) && wall.GameObject != GameObject) length = Math.Max(0.4f, wall.Distance - 0.25f);
            camera.Position = eye + dir * length;
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PICKING UP AND THROWING PROPS (F picks up a loose prop or throws the one you hold, Q drops it)
    ////////////////////////////////////////////////////////////////////////////////

    private const float CarryReach = 3.5f, CarryDistance = 2.0f, CarryMaxMass = 40f, CarryGain = 12f, CarryMaxSpeed = 14f, CarryBreakDistance = 4f;
    private const float ThrowSpeed = 17f, ThrownSeconds = 3f;
    private BasicEntity _carried;

    public string CarriedName => _carried?.Name;

    private void Carrying()
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        if (_carried == null)
        {
            if (!GameInput.WasPressed(Keys.F)) return;
            if (!Raycast(_eye, camera.Forward, CarryReach, out RaycastHit hit)) return;
            BasicEntity target = hit.GameObject;
            if (target?.DynamicBody == null || target.Mass > CarryMaxMass || target == GameObject) return;
            if (FindScript<PunchEnemyScript>(target) != null || target.Name == "Fist" || target.Name == "Forearm") return;
            _carried = target;
            PunchState.Thrown.Remove(target);
            return;
        }
        if (_carried.DynamicBody == null) { _carried = null; return; }
        Vector3 hold = _eye + camera.Forward * CarryDistance + new Vector3(0f, 0f, -0.2f);
        Vector3 offset = hold - _carried.Position;
        if (offset.Length() > CarryBreakDistance) { _carried = null; return; }
        if (GameInput.WasPressed(Keys.Q)) { _carried = null; return; }
        if (GameInput.WasPressed(Keys.F))
        {
            SetVelocity(_carried, camera.Forward * ThrowSpeed + Velocity);
            PunchState.Thrown[_carried] = Time + ThrownSeconds;
            PlayRandomSoundAt(Whoosh, Position + Vector3.UnitZ * 0.5f, 0.9f);
            _kickPitch += 1f;
            _carried = null;
            return;
        }
        Vector3 velocity = offset * CarryGain;
        if (velocity.Length() > CarryMaxSpeed) velocity = Vector3.Normalize(velocity) * CarryMaxSpeed;
        SetVelocity(_carried, velocity);
        SetAngularVelocity(_carried, Vector3.Zero);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PUNCHING
    ////////////////////////////////////////////////////////////////////////////////

    private void Punching(float dt)
    {
        if (!GunEquipped && WasActionPressed("Attack")) { _charging = true; _attackHeld = 0f; }
        if (_charging && IsActionDown("Attack")) _attackHeld += dt;
        if (_charging && WasActionReleased("Attack"))
        {
            _charging = false;
            StartPunch(_attackHeld >= HeavyHold);
        }
        if (!IsActionDown("Attack") && _charging) _charging = false;

        foreach (Fist fist in _fists)
        {
            if (fist.Timer < 0f) continue;
            float outTime = fist.Heavy ? HeavyOut : LightOut;
            if (fist.HoldTimer > 0f) { fist.HoldTimer -= dt; continue; }
            float before = fist.Timer;
            fist.Timer += dt;
            // The test happens once, the moment the fist is fully out.
            if (!fist.Hit && before < outTime && fist.Timer >= outTime)
            {
                fist.Hit = true;
                HitTest(fist.Heavy);
                if (_poppedThisPunch) fist.HoldTimer = 0.05f;
            }
            if (fist.Timer >= outTime + (fist.Heavy ? HeavyBack : LightBack)) fist.Timer = -1f;
        }
        _kickPitch = MathHelper.Lerp(_kickPitch, 0f, Math.Min(1f, dt * 12f));
        _shake = Math.Max(0f, _shake - dt * 4f);
        _pulse = Math.Max(0f, _pulse - dt);
    }

    private void StartPunch(bool heavy)
    {
        Fist fist = _fists[_nextHand];
        if (fist.Timer >= 0f)
        {
            // The other hand is already out: use it instead.
            fist = _fists[1 - _nextHand];
            if (fist.Timer >= 0f) return;
            _nextHand = 1 - _nextHand;
        }
        _nextHand = 1 - _nextHand;
        fist.Timer = 0f;
        fist.Heavy = heavy;
        fist.Hit = false;
        fist.HoldTimer = 0f;
        _poppedThisPunch = false;
        PlayRandomSoundAt(Whoosh, Position + Vector3.UnitZ * 0.5f, heavy ? 0.9f : 0.6f);
        if (heavy) _kickPitch -= 2f;
    }

    private void HitTest(bool heavy)
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        Vector3 origin = _eye, forward = camera.Forward;
        Vector3 right = Vector3.Normalize(Vector3.Cross(forward, Vector3.UnitZ));
        Vector3 up = Vector3.Normalize(Vector3.Cross(right, forward));
        Span<Vector3> offsets = stackalloc Vector3[] { Vector3.Zero, right * RayOffset, -right * RayOffset, up * RayOffset, -up * RayOffset };

        RaycastHit best = default;
        bool any = false;
        for (int i = 0; i < offsets.Length; i++)
        {
            if (!RaycastBodyParts(origin + offsets[i], forward, Reach, out RaycastHit hit)) continue;
            bool enemy = FindScript<PunchEnemyScript>(hit.GameObject) != null;
            // The centre ray wins when it hits an enemy; otherwise the nearest hit does.
            if (i == 0 && enemy) { best = hit; any = true; break; }
            if (!any || hit.Distance < best.Distance) { best = hit; any = true; }
        }
        if (!any) return;

        _pulse = 0.12f;
        PlayRandomSoundAt(Thud, best.Point, heavy ? 1f : 0.7f);
        var script = FindScript<PunchEnemyScript>(best.GameObject);
        if (script != null)
        {
            script.TakePunch(best, forward, heavy);
            _kickPitch += heavy ? 3f : 1.2f;
        }
        else if (best.GameObject?.GetComponent<DestructibleComponent>() is { } structure)
        {
            // Walls give: a light punch chips plaster, a heavy one makes a hole in a brick wall (metal does not give).
            structure.Damage(best, heavy ? 0.5f : 0.3f, heavy ? StructureHeavyPower : StructureLightPower, forward);
            _kickPitch += heavy ? 1.5f : 0.6f;
        }
        else if (best.GameObject?.DynamicBody != null)
        {
            float speed = heavy ? HeavyPropSpeed : LightPropSpeed;
            AddImpulseAtPosition(best.GameObject, forward * Math.Min(best.GameObject.Mass * speed, 800f), best.Point);
        }
    }

    private void OnPartPopped(PunchEnemyScript enemy, BodyRegion region)
    {
        _poppedThisPunch = true;
        LimbsPopped++;
        _kickPitch += 1.5f;
        _pulse = 0.2f;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  FISTS
    ////////////////////////////////////////////////////////////////////////////////

    private void PlaceFists()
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

        foreach (Fist fist in _fists)
        {
            if (fist.Hand == null) continue;
            fist.Hand.WorldTransform.Hidden = GunEquipped;
            if (fist.Arm != null) fist.Arm.WorldTransform.Hidden = GunEquipped;
            Vector3 rest = new Vector3(0.22f * fist.Side, 0.45f, -0.22f);
            rest.X += MathF.Sin(_bob) * 0.012f * fist.Side;
            rest.Z += MathF.Abs(MathF.Cos(_bob)) * 0.01f;
            Vector3 extended = new Vector3(0.08f * fist.Side, 1.05f, -0.06f);
            Vector3 offset = rest;
            if (fist.Timer >= 0f)
            {
                float outTime = fist.Heavy ? HeavyOut : LightOut;
                float backTime = fist.Heavy ? HeavyBack : LightBack;
                Vector3 windUp = fist.Heavy ? rest + new Vector3(0.05f * fist.Side, -0.18f, 0.04f) : rest;
                if (fist.Timer < outTime) offset = Vector3.Lerp(windUp, extended, Ease01(fist.Timer / outTime));
                else offset = Vector3.Lerp(extended, rest, Ease01((fist.Timer - outTime) / backTime));
            }
            else if (_charging && _attackHeld > 0.1f && fist == _fists[_nextHand])
            {
                float pull = Math.Min(1f, _attackHeld / 0.6f);
                offset = rest + new Vector3(0.05f * fist.Side, -0.18f * pull, 0.04f * pull);
            }
            Vector3 world = _eye + right * offset.X + forward * offset.Y + up * offset.Z;
            fist.Hand.Position = world;
            fist.Hand.RotationMatrix = rotation;
            if (fist.Arm != null)
            {
                fist.Arm.Position = world - forward * 0.27f - up * 0.02f;
                fist.Arm.RotationMatrix = rotation;
            }
        }
    }

    private static float Ease01(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return 1f - (1f - t) * (1f - t);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  HEALTH
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>An enemy hit (or a fall). <paramref name="from"/> is where it came from, or null.</summary>
    public void Hurt(float amount, Vector3? from)
    {
        if (_dead || !(amount > 0f)) return;
        Health = Math.Max(0f, Health - amount);
        _regenTimer = RegenDelay;
        _shake = 1f;
        if (Health <= 0f)
        {
            _dead = true;
            _deathTime = 0f;
            PunchState.Show("YOU DIED  -  R to try again", 3600f);
        }
    }

    private void Recover(float dt)
    {
        if (_dead) { _deathTime += dt; return; }
        if (_regenTimer > 0f) { _regenTimer -= dt; return; }
        if (Health < 100f) Health = Math.Min(100f, Health + RegenPerSecond * dt);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  HUD (Content/UI/PunchGame.xml + .css)
    ////////////////////////////////////////////////////////////////////////////////

    private int _shownHealth = -1;
    private bool? _shownPulse;
    private float _shownFade = -1;

    private void UpdateHud(float dt)
    {
        if (_ui == null) return;
        if (PunchState.MessageSeconds > 0f) PunchState.MessageSeconds -= dt;
        int health = (int)MathF.Ceiling(Health);
        if (health != _shownHealth)
        {
            _shownHealth = health;
            _ui.SetVariable("#health-fill", "style", $"width: {Math.Clamp(health, 0, 100) * 3}px");
            _ui.SetText("#health-text", health.ToString());
            _ui.SetClass("#health", "low", health < 35);
        }
        int speed = (int)MathF.Round(new Vector2(Velocity.X, Velocity.Y).Length() * 10f);
        if (speed != _shownSpeed)
        {
            _shownSpeed = speed;
            _ui.SetText("#speed", $"SPEED {speed / 10f:0.0} m/s");
        }
        bool pulse = _pulse > 0f;
        if (pulse != _shownPulse)
        {
            _shownPulse = pulse;
            _ui.SetClass("#crosshair", "pulse", pulse);
        }
        bool messageHidden = PunchState.MessageSeconds <= 0f;
        if (PunchState.Version != _stateVersion || messageHidden != _shownMessageHidden)
        {
            _stateVersion = PunchState.Version;
            _ui.SetText("#wave", PunchState.Wave > 0 ? $"WAVE {PunchState.Wave} / {PunchState.WaveCount}" : "WARM-UP");
            _ui.SetText("#enemies", PunchState.Wave > 0 ? $"{PunchState.EnemiesLeft} left" : "");
            _ui.SetText("#score", PunchState.Score.ToString("N0"));
            _ui.SetText("#weapon", PunchState.Weapon);
            _ui.SetText("#multiplier", PunchState.Multiplier > 1 ? $"x{PunchState.Multiplier}" : "");
            _shownMessageHidden = messageHidden;
            _ui.SetText("#message", messageHidden ? "" : PunchState.Message);
            _ui.SetClass("#message", "visible", !messageHidden);
        }
        float fade = _dead ? Math.Min(_deathTime / 2f, 0.85f) : 0f;
        if (Math.Abs(fade - _shownFade) > 0.02f)
        {
            _shownFade = fade;
            _ui.SetVariable("#fade", "style", $"opacity: {fade.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)}");
        }
    }

    private bool _shownMessageHidden;
    private int _shownSpeed = -1;
}
