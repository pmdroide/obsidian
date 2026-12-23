using Engine.Networking;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>What a player of the MultiplayerTest scene is doing, as sent with its position.</summary>
public enum PlayerState : byte { Idle, Walk, Run, WalkBack, Dance }

/// <summary>
/// The player protocol of the MultiplayerTest scene, over a <see cref="NetworkSession"/>:
/// position, facing and looping state (unreliable, every tick), the dash (reliable, played once) and the push, which
/// the host checks (range and cooldown) before telling everyone. Animations are played on each PC from this; bones and
/// clip times are never sent. A plain class so it runs over the in-memory transport too.
/// </summary>
public sealed class MultiplayerActions
{
    public const string StateMessage = "player/transform", ActionMessage = "player/action";
    public const string PushRpc = "player/push", PushedRpc = "player/pushed";
    public const float PushRange = 2f, PushCooldown = 1f;
    private const byte DashAction = 0;

    private readonly NetworkSession _session;
    private readonly NetworkWriter _writer = new();
    private readonly Dictionary<ulong, uint> _dashes = new();
    private readonly Dictionary<ulong, float> _pushedAt = new();
    private uint _dashCounter, _pushCounter;
    private float _time;

    /// <summary>Sender, position, yaw and state.</summary>
    public event Action<ulong, Vector3, float, PlayerState> StateReceived;
    /// <summary>A remote player dashed.</summary>
    public event Action<ulong> Dashed;
    /// <summary>An accepted push: who pushed, who was pushed, the direction and the host's number for it.</summary>
    public event Action<ulong, ulong, Vector3, uint> Pushed;
    /// <summary>Where the host knows a player to be, or null. Set by the owner.</summary>
    public Func<ulong, Vector3?> PositionOf;
    /// <summary>Pushes this host has accepted.</summary>
    public int PushesAccepted { get; private set; }

    public MultiplayerActions(NetworkSession session)
    {
        _session = session;
        session.RegisterMessage(StateMessage, OnState);
        session.RegisterMessage(ActionMessage, OnAction);
        session.RegisterServerRpc(PushRpc, OnPushRequest);
        session.RegisterClientRpc(PushedRpc, OnPushed);
        session.PeerLeft += id =>
        {
            _dashes.Remove(id);
            _pushedAt.Remove(id);
        };
    }

    public void Update(float deltaTime) => _time += deltaTime;

    public void SendState(Vector3 position, float yaw, PlayerState state)
    {
        _writer.Clear();
        _writer.WriteVector3(position);
        _writer.WriteFloat(yaw);
        _writer.WriteByte((byte)state);
        _session.Broadcast(StateMessage, _writer, NetworkDelivery.UnreliableSequenced);
    }

    public void SendDash()
    {
        _writer.Clear();
        _writer.WriteByte(DashAction);
        _writer.WriteUInt(++_dashCounter);
        _session.Broadcast(ActionMessage, _writer);
    }

    public void RequestPush(ulong target)
    {
        _writer.Clear();
        _writer.WriteULong(target);
        _session.CallServerRpc(PushRpc, _writer);
    }

    private void OnState(ulong sender, NetworkReader data)
    {
        Vector3 position = data.ReadVector3();
        float yaw = data.ReadFloat();
        byte state = data.ReadByte();
        data.RequireEnd();
        if (state > (byte)PlayerState.Dance || !float.IsFinite(position.X + position.Y + position.Z + yaw)) return;
        StateReceived?.Invoke(sender, position, yaw, (PlayerState)state);
    }

    private void OnAction(ulong sender, NetworkReader data)
    {
        byte action = data.ReadByte();
        uint counter = data.ReadUInt();
        data.RequireEnd();
        if (action != DashAction || (_dashes.TryGetValue(sender, out uint last) && counter <= last)) return;
        _dashes[sender] = counter;
        Dashed?.Invoke(sender);
    }

    // Host only: the sender's ID comes from the transport, and the positions are the ones the host knows.
    private void OnPushRequest(ulong sender, NetworkReader data)
    {
        ulong target = data.ReadULong();
        data.RequireEnd();
        if (target == sender || PositionOf?.Invoke(sender) is not { } from || PositionOf(target) is not { } to) return;
        if (Vector3.Distance(from, to) > PushRange) return;
        if (_pushedAt.TryGetValue(sender, out float at) && _time - at < PushCooldown) return;
        _pushedAt[sender] = _time;
        var direction = new Vector3(to.X - from.X, to.Y - from.Y, 0f);
        direction = direction.LengthSquared() > 1e-4f ? Vector3.Normalize(direction) : Vector3.UnitX;
        uint id = ++_pushCounter;
        PushesAccepted++;
        _writer.Clear();
        _writer.WriteULong(sender);
        _writer.WriteULong(target);
        _writer.WriteVector3(direction);
        _writer.WriteUInt(id);
        _session.CallClientRpc(PushedRpc, _writer);
        Pushed?.Invoke(sender, target, direction, id); // client RPCs don't run on the host
    }

    private void OnPushed(ulong host, NetworkReader data)
    {
        ulong pusher = data.ReadULong(), target = data.ReadULong();
        Vector3 direction = data.ReadVector3();
        uint id = data.ReadUInt();
        data.RequireEnd();
        Pushed?.Invoke(pusher, target, direction, id);
    }
}
