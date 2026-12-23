using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Networking;
using Engine.Steam;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Vista;

namespace Engine.Scripting;

/// <summary>
/// The MultiplayerTest sample scene: peer-to-peer play through Steam with animated characters as players (capsules
/// when the Y Bot model isn't there).
/// Runs on the Main Camera (Add Component > Script Behaviour > Multiplayer Test).
///
/// One player hosts a Steam lobby (H); the others find it (J) or accept a Steam invite (I).
/// Every player owns their character and sends its position and what it is doing to every other lobby member about
/// 20 times a second over SteamNetworkingMessages (see <see cref="MultiplayerActions"/>); each PC plays the animations.
///   W A S D / left stick   move (relative to the camera)    Space / A   jump
///   Shift run    S walk back    F (held) dance    Q dash    E push the player next to you (within 2 m)
///   Hold right mouse       orbit the camera
///   H host   J join   I invite friends   L leave   C connect Steam
/// Gamepad (Xbox, ROG Ally): left stick move (pulled back = walk back), right stick camera, A jump, X dash, B push,
/// Y (held) dance, RT (held) run; D-pad up host, down join, right invite, left leave; View connect Steam.
/// Without Steam the local capsule still moves, so the scene works offline.
/// Two players need two Steam accounts, normally on two PCs.
/// --net-test host|join runs the scripted two-player test instead (<see cref="NetworkTestOptions"/>).
/// </summary>
public sealed class MultiplayerTestScript : ScriptBehaviour
{
    public const string ScriptId = "multiplayer-test";

    // Lobbies are tagged with this; App 480 (Spacewar) is shared by every Steamworks developer.
    private const string GameKey = "obsidian-players-v3";
    private const int MaxPlayers = 4;
    private const string DocumentPath = "UI/MultiplayerTest";

    private const float WalkSpeed = 4.5f, RunSpeed = 7f, BackSpeed = 3f, TurnSmoothing = 14f, RemoteSmoothing = 15f;
    private const float JumpSpeed = 5.5f, Gravity = 16f;
    private const float ArenaHalfSize = 9.25f; // inner wall faces at 9.75, capsule radius 0.5
    // The capsule is 2 units tall and centred on its origin, so it stands at Z = 1.
    private const float StandHeight = 1f;
    private const float CameraDistance = 7.5f, LookDegreesPerPixel = 0.25f;
    private const float StickYawDegrees = 150f, StickPitchDegrees = 90f, StickBack = -0.7f;

    // Colours are picked from the Steam ID, so every peer shows a player in the same colour.
    private static readonly Color[] Palette =
    {
        new(232, 93, 63), new(64, 156, 255), new(98, 201, 104), new(246, 196, 64),
        new(178, 102, 255), new(48, 205, 196), new(255, 120, 190), new(235, 235, 235),
    };

    private sealed class Player
    {
        public ulong Id;
        public string Name;
        public Color Color;
        public BasicEntity Body, Visor;
        public AnimatorComponent Animator; // null for a capsule
        public PlayerState State;
        public float DashHold; // while above 0 the dash plays and the looping state waits
        public Vector3 Position, Target;
        public float Yaw, TargetYaw;
        public bool HasState;
    }

    private NetworkSession _session;
    private readonly Dictionary<ulong, Player> _remotes = new();
    private Player _local;
    private float _verticalSpeed, _dashLeft;
    private Vector3 _knock;
    private MultiplayerActions _actions;

    private float _cameraYaw, _cameraPitch = 22f;
    private UIManager _ui;
    private float _hudTimer;

    public override void Start()
    {
        Vector3 forward = Forward;
        _cameraYaw = MathHelper.ToDegrees(MathF.Atan2(forward.Y, forward.X));

        // Start facing away from the camera (yaw turns +Y, the capsule's forward, around Z).
        _local = new Player { Id = 0, Name = "You", Color = Palette[0], Position = new Vector3(0, 0, StandHeight),
                              Yaw = MathF.Atan2(-forward.X, forward.Y) };
        _local.Target = _local.Position;
        SpawnBody(_local);

        _ui = GameUI.Open(DocumentPath);
        UpdateCamera();
    }

    public override void Stop()
    {
        // Leaving raises PeerLeft for every peer; the spawned capsules are removed after Stop anyway.
        _session?.Dispose();
        _session = null;
        _actions = null;
        _probe = null;
        _remotes.Clear();
        GameUI.Close(_ui);
        _ui = null;
    }

    public override void Update()
    {
        UpdateSteam();
        _actions?.Update(DeltaTime);
        if (NetworkTestOptions.Active) RunTest();
        else if (!DebugScreen.ConsoleOpen)
        {
            HandleLobbyKeys();
            MoveLocal();
        }
        foreach (Player remote in _remotes.Values) SmoothRemote(remote);
        Animate(_local);
        foreach (Player remote in _remotes.Values) Animate(remote);
        UpdateCamera();

        _hudTimer -= DeltaTime;
        if (_hudTimer <= 0f)
        {
            _hudTimer = 0.2f;
            UpdateHud();
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  STEAM SESSION
    ////////////////////////////////////////////////////////////////////////////////

    private static bool SteamReady => SteamService.Current?.Status is { IsConnected: true, IsLoggedOn: true };

    /// <summary>Creates the lobby session when Steam comes online and drops it when Steam goes away.</summary>
    private void UpdateSteam()
    {
        if (SteamReady && _session == null)
        {
            _session = CreateNetwork(GameKey, tickRate: 20);
            _session.PeerJoined += OnPeerJoined;
            _session.PeerLeft += OnPeerLeft;
            _actions = new MultiplayerActions(_session) { PositionOf = KnownPosition };
            _actions.StateReceived += OnState;
            _actions.Dashed += OnDashed;
            _actions.Pushed += OnPushed;
            if (NetworkTestOptions.Active) _probe = new MultiplayerTestProbe(_session);
            _session.NetworkTick += _ => { if (_session.Peers.Count > 0) SendState(); };
            _session.Connected += () =>
            {
                _local.Id = _session.LocalId;
                _local.Name = _session.NameOf(_local.Id);
                if (_local.Body != null) _local.Body.Name = $"Player {_local.Name}";
                SetColor(_local, ColorFor(_local.Id));
            };
        }
        else if (!SteamReady && _session != null)
        {
            _session.Dispose();
            _session = null;
            _actions = null;
            _probe = null;
            foreach (ulong id in _remotes.Keys.ToArray()) OnPeerLeft(id);
        }
    }

    private void HandleLobbyKeys()
    {
        if (Pressed(Keys.C, Buttons.Back) && !SteamReady && SteamService.Current is { } steam)
        {
            // Same as Connect in Anvil > Window > Steam: turns Steam on in the saved settings.
            steam.Configure(true, steam.ConfiguredAppId);
            Log("Steam: " + steam.Status.Message);
        }
        if (_session == null) return;
        if (Pressed(Keys.H, Buttons.DPadUp)) _session.Host(MaxPlayers);
        if (Pressed(Keys.J, Buttons.DPadDown)) _session.FindAndJoin();
        if (Pressed(Keys.L, Buttons.DPadLeft)) _session.Leave();
        if (Pressed(Keys.I, Buttons.DPadRight) && !_session.InviteFriends()) Log("Host or join a lobby before inviting friends.");
    }

    private static bool Pressed(Keys key, Buttons button) => GameInput.WasPressed(key) || GameInput.WasPressed(button);

    private void OnPeerJoined(ulong id)
    {
        if (_remotes.ContainsKey(id)) return;
        // The capsule appears with the peer's first state, so it doesn't pop in at the origin.
        _remotes[id] = new Player { Id = id, Name = _session.NameOf(id), Color = ColorFor(id) };
        Log($"{_remotes[id].Name} joined");
        SendState(); // send our state right away
        if (NetworkTestOptions.Active) OnTestPeer(id);
    }

    private void OnPeerLeft(ulong id)
    {
        if (!_remotes.Remove(id, out Player player)) return;
        Destroy(player.Body);
        Destroy(player.Visor);
        Log($"{player.Name} left");
        if (NetworkTestOptions.Active) _peerLeft = true;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  NETWORK STATE AND ACTIONS  (the protocol is MultiplayerActions)
    ////////////////////////////////////////////////////////////////////////////////

    private void SendState() => _actions?.SendState(_local.Position, _local.Yaw, _local.State);

    private void OnState(ulong sender, Vector3 position, float yaw, PlayerState state)
    {
        if (!_remotes.TryGetValue(sender, out Player player)) return;
        player.Target = position;
        player.TargetYaw = yaw;
        player.State = state;
        _probe?.SawState(sender, state);
        if (!player.HasState)
        {
            player.HasState = true;
            player.Position = position;
            player.Yaw = yaw;
            SpawnBody(player);
        }
    }

    // A dash can arrive before the peer's first state: there is no body to play it on yet.
    private void OnDashed(ulong sender)
    {
        _probe?.SawDash(sender);
        if (_remotes.TryGetValue(sender, out Player player) && player.Body != null) PlayDash(player);
    }

    private void OnPushed(ulong pusher, ulong target, Vector3 direction, uint id)
    {
        Player by = pusher == _session.LocalId ? _local : _remotes.GetValueOrDefault(pusher);
        if (by?.Body != null) PlayDash(by);
        // Only the pushed player's own PC moves it; the others see it through the position updates.
        if (target != _session.LocalId) return;
        _knock = direction * 7f;
        _probe?.Applied(id);
    }

    private Vector3? KnownPosition(ulong id)
    {
        if (_session != null && id == _session.LocalId) return _local.Position;
        return _remotes.TryGetValue(id, out Player player) && player.HasState ? player.Target : null;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  ANIMATION
    ////////////////////////////////////////////////////////////////////////////////

    private static string ActionName(PlayerState state) => state switch
    {
        PlayerState.Walk => "Walk",
        PlayerState.Run => "Run",
        PlayerState.WalkBack => "Walk Back",
        PlayerState.Dance => "Dance",
        _ => "Idle",
    };

    private void Animate(Player player)
    {
        if (player.DashHold > 0f) player.DashHold -= DeltaTime;
        // Play would cut the one-shot off.
        if (player.DashHold <= 0f) player.Animator?.Play(ActionName(player.State));
    }

    private static void PlayDash(Player player)
    {
        if (player.Animator?.PlayOnce("Dash") == true) player.DashHold = 1f;
    }

    // Walk's speed matches the movement, to limit foot sliding. There is no idle clip: the walk's first frame.
    private static AnimatorComponent NewAnimator()
    {
        var animator = new AnimatorComponent
        {
            ClipSource = "GameObjects/Player/Walking", InPlace = true, FadeTime = 0.25f, StartAction = "Idle",
            Actions = new List<AnimationAction>
            {
                new() { Name = "Idle", Speed = 0f },
                new() { Name = "Walk", Speed = 2.2f },
                new() { Name = "Run", Speed = 3.2f },
                new() { Name = "Walk Back", Speed = -1.8f },
                new() { Name = "Dash", Speed = 2.5f, Loop = false },
                new() { Name = "Dance", ClipSource = "GameObjects/Player/Silly Dancing" },
            },
        };
        return animator;
    }

    private void SmoothRemote(Player player)
    {
        if (player.Body == null) return;
        float t = 1f - MathF.Exp(-RemoteSmoothing * DeltaTime);
        // Ease towards the newest state; snap after a teleport or a long gap.
        player.Position = Vector3.Distance(player.Position, player.Target) > 4f
            ? player.Target
            : Vector3.Lerp(player.Position, player.Target, t);
        player.Yaw += MathHelper.WrapAngle(player.TargetYaw - player.Yaw) * t;
        PlaceBody(player);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  LOCAL PLAYER
    ////////////////////////////////////////////////////////////////////////////////

    private void MoveLocal()
    {
        float yaw = MathHelper.ToRadians(_cameraYaw);
        var forward = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0f);
        var right = new Vector3(MathF.Sin(yaw), -MathF.Cos(yaw), 0f);

        Vector2 stick = GameInput.LeftStick;
        Vector3 move = forward * stick.Y + right * stick.X;
        if (GameInput.IsDown(Keys.W)) move += forward;
        if (GameInput.IsDown(Keys.S)) move -= forward;
        if (GameInput.IsDown(Keys.D)) move += right;
        if (GameInput.IsDown(Keys.A)) move -= right;
        if (move.LengthSquared() > 1f) move.Normalize();

        bool moving = move.LengthSquared() > 0.01f;
        bool back = (GameInput.IsDown(Keys.S) && !GameInput.IsDown(Keys.W)) || stick.Y < StickBack;
        bool run = !back && (GameInput.IsDown(Keys.LeftShift) || GameInput.IsDown(Buttons.RightTrigger));
        bool dance = GameInput.IsDown(Keys.F) || GameInput.IsDown(Buttons.Y);
        _local.State = !moving ? dance ? PlayerState.Dance : PlayerState.Idle
            : back ? PlayerState.WalkBack : run ? PlayerState.Run : PlayerState.Walk;

        if (Pressed(Keys.Q, Buttons.X) && _dashLeft <= 0f) Dash();
        if (Pressed(Keys.E, Buttons.B)) RequestPush();
        _dashLeft = Math.Max(0f, _dashLeft - DeltaTime);

        Vector3 position = _local.Position + move * (back ? BackSpeed : run ? RunSpeed : WalkSpeed) * DeltaTime;
        // Yaw turns +Y (the character's forward) around Z.
        if (_dashLeft > 0f) position += new Vector3(-MathF.Sin(_local.Yaw), MathF.Cos(_local.Yaw), 0f) * 9f * DeltaTime;
        position += Knockback();

        bool grounded = position.Z <= StandHeight + 1e-3f;
        if (grounded && Pressed(Keys.Space, Buttons.A)) _verticalSpeed = JumpSpeed;
        _verticalSpeed -= Gravity * DeltaTime;
        position.Z += _verticalSpeed * DeltaTime;
        if (position.Z <= StandHeight)
        {
            position.Z = StandHeight;
            _verticalSpeed = 0f;
        }
        position.X = Math.Clamp(position.X, -ArenaHalfSize, ArenaHalfSize);
        position.Y = Math.Clamp(position.Y, -ArenaHalfSize, ArenaHalfSize);
        _local.Position = position;

        // Face the way we move, except while walking backwards.
        if (moving && !back)
        {
            float target = MathF.Atan2(-move.X, move.Y);
            _local.Yaw += MathHelper.WrapAngle(target - _local.Yaw) * (1f - MathF.Exp(-TurnSmoothing * DeltaTime));
            _local.Yaw = MathHelper.WrapAngle(_local.Yaw);
        }
        PlaceBody(_local);
    }

    // This frame's share of a push, which fades out quickly.
    private Vector3 Knockback()
    {
        Vector3 step = _knock * DeltaTime;
        _knock *= MathF.Exp(-8f * DeltaTime);
        return step;
    }

    private void Dash()
    {
        _dashLeft = 0.3f;
        PlayDash(_local);
        if (_session is not { IsConnected: true } || _session.Peers.Count == 0) return;
        _actions.SendDash();
        if (_probe != null) _probe.DashesSent++;
    }

    // Asks for the nearest player; the host decides whether it is near enough.
    private void RequestPush()
    {
        Player nearest = null;
        foreach (Player remote in _remotes.Values)
            if (remote.HasState && (nearest == null ||
                Vector3.DistanceSquared(remote.Position, _local.Position) < Vector3.DistanceSquared(nearest.Position, _local.Position)))
                nearest = remote;
        if (nearest == null || _actions == null) return;
        _actions.RequestPush(nearest.Id);
        if (_probe != null) _probe.PushesRequested++;
    }

    private void UpdateCamera()
    {
        MouseState mouse = Input.mouseState, last = Input.mouseLastState;
        if (!DebugScreen.ConsoleOpen && mouse.RightButton == ButtonState.Pressed && last.RightButton == ButtonState.Pressed)
        {
            _cameraYaw -= (mouse.X - last.X) * LookDegreesPerPixel;
            _cameraPitch = Math.Clamp(_cameraPitch + (mouse.Y - last.Y) * LookDegreesPerPixel, 5f, 70f);
        }
        if (!DebugScreen.ConsoleOpen)
        {
            Vector2 look = GameInput.RightStick;
            _cameraYaw -= look.X * StickYawDegrees * DeltaTime;
            _cameraPitch = Math.Clamp(_cameraPitch - look.Y * StickPitchDegrees * DeltaTime, 5f, 70f);
        }
        float yaw = MathHelper.ToRadians(_cameraYaw), pitch = MathHelper.ToRadians(_cameraPitch);
        var view = new Vector3(MathF.Cos(pitch) * MathF.Cos(yaw), MathF.Cos(pitch) * MathF.Sin(yaw), -MathF.Sin(pitch));
        Vector3 focus = _local.Position + new Vector3(0, 0, 0.6f);
        Position = focus - view * CameraDistance;
        LookAt(focus);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  BODIES
    ////////////////////////////////////////////////////////////////////////////////

    private void SpawnBody(Player player)
    {
        player.Body = Spawn("PlayerYBot", player.Position, $"Player {player.Name}");
        if (player.Body != null)
        {
            player.Body.AddComponent(new MaterialComponent { Roughness = 0.6f });
            player.Animator = NewAnimator();
            player.Body.AddComponent(player.Animator);
            player.Animator.ActionFinished += (_, action) => { if (action == "Dash") player.DashHold = 0f; };
            SetColor(player, player.Color);
            PlaceBody(player);
            return;
        }
        player.Body = Spawn("Capsule", player.Position, $"Player {player.Name}");
        // A dark visor shows which way the capsule faces.
        player.Visor = Spawn("Cube", player.Position, $"Player {player.Name} Visor");
        if (player.Body == null || player.Visor == null) return;
        player.Body.AddComponent(new MaterialComponent { Roughness = 0.45f });
        player.Visor.AddComponent(new MaterialComponent { Red = 0.04f, Green = 0.05f, Blue = 0.07f, Roughness = 0.1f, Metallic = 0.6f });
        player.Visor.Scale = new Vector3(0.3f, 0.12f, 0.11f); // the cube is 2 units across
        SetColor(player, player.Color);
        PlaceBody(player);
    }

    private static void PlaceBody(Player player)
    {
        if (player.Body == null) return;
        Matrix rotation = Matrix.CreateRotationZ(player.Yaw);
        // The Y Bot's origin is at its feet and it faces -Y; the networked position is the capsule's centre, facing +Y.
        bool bot = player.Animator != null;
        player.Body.Position = bot ? player.Position - new Vector3(0f, 0f, StandHeight) : player.Position;
        player.Body.RotationMatrix = bot ? Matrix.CreateRotationZ(player.Yaw + MathHelper.Pi) : rotation;
        if (player.Visor == null) return;
        player.Visor.Position = player.Position + Vector3.TransformNormal(new Vector3(0f, 0.42f, 0.45f), rotation);
        player.Visor.RotationMatrix = rotation;
    }

    private static void SetColor(Player player, Color color)
    {
        player.Color = color;
        if (player.Body?.GetComponent<MaterialComponent>() is not { } material) return;
        material.Red = color.R / 255f;
        material.Green = color.G / 255f;
        material.Blue = color.B / 255f;
        material.OnChanged(player.Body);
    }

    private static Color ColorFor(ulong steamId) => Palette[(int)(steamId % (ulong)Palette.Length)];

    ////////////////////////////////////////////////////////////////////////////////
    //  THE SCRIPTED TEST (--net-test host|join, see NetworkTestOptions and MultiplayerTestProbe)
    //  Cycle of 10 s: idle, walk, run, walk back, dance, then a dash. The client walks around the host and asks for
    //  a push every 5 s. The clock starts when the first peer joins.
    ////////////////////////////////////////////////////////////////////////////////

    private MultiplayerTestProbe _probe;
    private readonly Stopwatch _sinceStart = new(), _sincePeer = new();
    private double _retryAt, _connectSeconds;
    private float _walkAngle;
    private int _dashCycle = -1, _pushSlot = -1;
    private bool _testDone, _peerLeft, _wasClient;
    private ulong _lobbyId, _localId;
    private Vector3 _pushOffset, _testPosition;

    private void OnTestPeer(ulong id)
    {
        if (_sincePeer.IsRunning) return;
        _sincePeer.Start();
        _connectSeconds = _sinceStart.Elapsed.TotalSeconds;
        _wasClient = _session.IsClient;
        _lobbyId = _session.SessionId;
        _localId = _session.LocalId;
    }

    private void RunTest()
    {
        if (_testDone) return;
        if (!_sinceStart.IsRunning) _sinceStart.Start();
        bool host = NetworkTestOptions.Hosting;
        float limit = NetworkTestOptions.Seconds;

        if (!_sincePeer.IsRunning)
        {
            if (_sinceStart.Elapsed.TotalSeconds > 180)
            {
                Finish($"no peer after 180 s ({_session?.Status ?? SteamService.Current?.Status?.Message})");
                return;
            }
            // A search finds only lobbies already listed, so the client keeps looking.
            if (_session is { IsConnected: false } && _sinceStart.Elapsed.TotalSeconds >= _retryAt)
            {
                _retryAt = _sinceStart.Elapsed.TotalSeconds + 5;
                if (host) _session.Host(MaxPlayers);
                else _session.FindAndJoin();
            }
            return;
        }

        float time = (float)_sincePeer.Elapsed.TotalSeconds;
        if (_peerLeft)
        {
            // The client leaves first; the host waits for that.
            Finish(!host ? "the host left before the end" : time < limit - 3f ? $"the client left after {time:0} s" : null);
            return;
        }
        if (host ? time >= limit + 20f : time >= limit)
        {
            Finish(host ? "the client never left" : null);
            return;
        }

        bool acting = time < limit - 2f;
        if (_probe != null)
        {
            _probe.StopRequests = time >= limit - 1.5f;
            _probe.Update(DeltaTime);
        }
        DriveTest(time, acting, host);
    }

    private void DriveTest(float time, bool acting, bool host)
    {
        float t = time % 10f;
        _local.State = !acting ? PlayerState.Idle : t < 2f ? PlayerState.Idle : t < 4f ? PlayerState.Walk
            : t < 6f ? PlayerState.Run : t < 7f ? PlayerState.WalkBack : t < 9f ? PlayerState.Dance : PlayerState.Idle;
        float speed = _local.State switch { PlayerState.Walk => 1.5f, PlayerState.Run => 3f, PlayerState.WalkBack => -1f, _ => 0f };

        Vector3 centre = Vector3.Zero;
        float radius = 2f;
        if (!host)
        {
            Player other = _remotes.Values.FirstOrDefault(r => r.HasState);
            centre = other?.Target ?? new Vector3(2f, 0f, 0f);
            radius = 1.2f;
        }
        _walkAngle += speed / radius * DeltaTime;
        _pushOffset = _pushOffset * MathF.Exp(-DeltaTime) + Knockback();
        _testPosition = centre + new Vector3(MathF.Cos(_walkAngle), MathF.Sin(_walkAngle), 0f) * radius + _pushOffset;
        _testPosition.Z = StandHeight;
        _local.Position = _testPosition;
        _local.Yaw = MathHelper.WrapAngle(_walkAngle); // along the circle
        _dashLeft = 0f;

        int cycle = (int)(time / 10f);
        if (acting && t >= 9f && cycle != _dashCycle)
        {
            _dashCycle = cycle;
            Dash();
            _dashLeft = 0f;
        }
        int slot = (int)((time - 1.5f) / 5f);
        if (!host && acting && time > 1.5f && slot != _pushSlot)
        {
            _pushSlot = slot;
            RequestPush();
        }
        PlaceBody(_local);
    }

    private void Finish(string problem)
    {
        _testDone = true;
        var failures = new List<string>();
        if (problem != null) failures.Add(problem);
        var report = new Dictionary<string, object>
        {
            ["role"] = NetworkTestOptions.Role,
            ["localId"] = MultiplayerTestProbe.Mask(_localId),
            ["lobby"] = _lobbyId == 0 ? null : Convert.ToHexString(SHA256.HashData(BitConverter.GetBytes(_lobbyId)))[..8],
            ["secondsToConnect"] = Math.Round(_connectSeconds, 1),
            ["peerLeftSeen"] = _peerLeft,
        };
        if (_probe != null)
        {
            _probe.PushesAccepted = _actions?.PushesAccepted ?? 0;
            if (_sincePeer.IsRunning) failures.AddRange(_probe.Evaluate(_wasClient, players: true));
            // Only the host can see the other side leave at the end.
            if (NetworkTestOptions.Hosting && !_peerLeft) failures.Add("PeerLeft was not seen");
            if (_probe.PingMs < 0) failures.Add("no ping was measured");
            foreach (var (key, value) in _probe.Numbers()) report[key] = value;
        }
        report["passed"] = failures.Count == 0;
        report["failures"] = failures;
        try { File.WriteAllText(NetworkTestOptions.ReportPath, MultiplayerTestProbe.Json(report)); }
        catch (Exception ex) { Log("Network test: the report could not be written: " + ex.Message); failures.Add(ex.Message); }
        Log($"Network test {(failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", failures))}");
        Environment.ExitCode = failures.Count == 0 ? 0 : 1;
        _session?.Leave();
        GameFlow.Quit();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  HUD (Content/UI/MultiplayerTest.xml + .css)
    ////////////////////////////////////////////////////////////////////////////////

    private void UpdateHud()
    {
        if (_ui == null) return;
        SteamConnectionStatus steam = SteamService.Current?.Status;
        bool pad = GameInput.LastDevice == InputDevice.GamePad;
        string steamLine, status;
        if (steam == null) (steamLine, status) = ("Steam unavailable", "The Steam service did not start.");
        else if (!steam.IsEnabled) (steamLine, status) = ("Steam off", $"Press {(pad ? "View" : "C")} to connect to Steam (turns it on in the saved settings).");
        else if (!steam.IsConnected) (steamLine, status) = ("Steam disconnected", steam.Message + $" Press {(pad ? "View" : "C")} to retry.");
        else if (!steam.IsLoggedOn) (steamLine, status) = ($"{steam.PersonaName} · offline", "Steam is offline. Lobbies need an online Steam session.");
        else
        {
            steamLine = $"{steam.PersonaName} · App {steam.AppId}";
            status = _session?.Status ?? "Connecting...";
        }
        _ui.SetText("#steam", steamLine);
        _ui.SetText("#status", status);
        _ui.SetClass("#steam-dot", "online", SteamReady);

        string lobby = _session?.IsConnected == true
            ? (_session.IsServer ? "Hosting" : "In lobby") + $" · {_session.Peers.Count + 1}/{MaxPlayers}"
            : "No lobby";
        _ui.SetText("#lobby", lobby);

        var rows = new List<(Player Player, string Detail)> { (_local, _session?.IsServer == true ? "you · host" : "you") };
        foreach (Player remote in _remotes.Values)
        {
            int ping = _session?.PingMs(remote.Id) ?? -1;
            string detail = ping >= 0 ? ping.ToString(CultureInfo.InvariantCulture) + " ms" : "Connecting";
            if (remote.Id == _session?.ServerId) detail += " · host";
            if (!remote.HasState) detail += " · no data yet";
            rows.Add((remote, detail));
        }
        for (int i = 0; i < MaxPlayers; i++)
        {
            string row = $"#player-{i}";
            bool used = i < rows.Count;
            _ui.SetClass(row, "used", used);
            if (!used) continue;
            Color c = rows[i].Player.Color;
            _ui.SetVariable($"{row} .swatch", "style", $"background-color: rgb({c.R}, {c.G}, {c.B})");
            _ui.SetText($"{row} .name", rows[i].Player.Name);
            _ui.SetText($"{row} .detail", rows[i].Detail);
        }

        _ui.SetText("#keys-steam", pad ? "View  connect to Steam" : "C connect to Steam");
        _ui.SetText("#keys-lobby", pad ? "D-pad up host a lobby  ·  D-pad down join a lobby" : "H host a lobby  ·  J join a lobby");
        _ui.SetText("#keys-in-lobby", pad ? "D-pad right invite friends  ·  D-pad left leave the lobby" : "I invite friends  ·  L leave the lobby");
        _ui.SetText("#keys-move", pad
            ? "Left stick move  ·  RT run  ·  A jump  ·  Y dance  ·  X dash  ·  B push  ·  Right stick camera"
            : "WASD move  ·  Shift run  ·  Space jump  ·  F dance  ·  Q dash  ·  E push  ·  Hold right mouse orbit");

        bool inLobby = _session?.IsConnected == true;
        _ui.SetClass("#keys-lobby", "visible", _session != null && !inLobby);
        _ui.SetClass("#keys-in-lobby", "visible", inLobby);
        _ui.SetClass("#keys-steam", "visible", _session == null);
    }
}
