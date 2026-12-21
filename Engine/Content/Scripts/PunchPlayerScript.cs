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
    private const float FallDamage = 40f;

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

    public float Health { get; private set; } = 100f;
    public bool IsDead => _dead;
    public int LimbsPopped { get; private set; }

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
        PunchState.Reset();
        _ui = GameUI.Open(DocumentPath);
        UpdateCamera();
        PlaceFists();
    }

    public override void Stop()
    {
        PunchEnemyScript.AnyPartPopped -= OnPartPopped;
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
        if (!DebugScreen.ConsoleOpen)
        {
            if (!_dead)
            {
                Look();
                Move();
                Punching(dt);
                Carrying();
            }
            else { _carried = null; Velocity = new Vector3(0f, 0f, Velocity.Z); }
            if (GameInput.WasPressed(Keys.R)) GameFlow.ReloadScene();
        }
        CheckFall();
        Recover(dt);
        UpdateCamera();
        PlaceFists();
        UpdateHud(dt);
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
        if (_grounded || wish != Vector3.Zero)
        {
            Vector3 change = wish * (run ? RunSpeed : WalkSpeed) - new Vector3(velocity.X, velocity.Y, 0f);
            float limit = (_grounded ? GroundAcceleration : AirAcceleration) * DeltaTime;
            if (change.LengthSquared() > limit * limit) change = Vector3.Normalize(change) * limit;
            velocity += change;
        }
        InputAction jump = GetAction("Jump");
        if (_grounded && jump.WasPressedWithin(JumpBuffer))
        {
            velocity.Z = JumpSpeed;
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

    private void UpdateCamera()
    {
        Camera camera = MainCamera;
        if (camera == null) return;
        float lower = _dead ? Math.Min(_deathTime * 0.8f, 1.2f) : 0f;
        Vector3 eye = Position + new Vector3(0f, 0f, EyeHeight - lower);
        if (_shake > 0f)
        {
            float s = _shake * 0.05f;
            eye += new Vector3(Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() - 0.5f, Random.Shared.NextSingle() - 0.5f) * s;
        }
        camera.Position = eye;
        float pitch = MathHelper.ToRadians(Math.Clamp(_pitch + _kickPitch, -89f, 89f));
        float yaw = MathHelper.ToRadians(_yaw);
        camera.Forward = new Vector3(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Cos(pitch) * MathF.Sin(yaw), MathF.Sin(pitch));
        camera.Up = Vector3.UnitZ;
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
            if (!Raycast(camera.Position, camera.Forward, CarryReach, out RaycastHit hit)) return;
            BasicEntity target = hit.GameObject;
            if (target?.DynamicBody == null || target.Mass > CarryMaxMass || target == GameObject) return;
            if (FindScript<PunchEnemyScript>(target) != null || target.Name == "Fist" || target.Name == "Forearm") return;
            _carried = target;
            PunchState.Thrown.Remove(target);
            return;
        }
        if (_carried.DynamicBody == null) { _carried = null; return; }
        Vector3 hold = camera.Position + camera.Forward * CarryDistance + new Vector3(0f, 0f, -0.2f);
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
        if (WasActionPressed("Attack")) { _charging = true; _attackHeld = 0f; }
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
        Vector3 origin = camera.Position, forward = camera.Forward;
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
            structure.Damage(best, heavy ? 0.5f : 0.3f, heavy ? 4f : 2f, forward);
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
            Vector3 world = camera.Position + right * offset.X + forward * offset.Y + up * offset.Z;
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
}
