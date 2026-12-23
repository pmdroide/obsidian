using System.Diagnostics;
using System.Text.Json;
using Engine.Networking;

namespace Engine.Scripting;

/// <summary>
/// The measurements of the MultiplayerTest scene's two-player test (--net-test): numbered reliable and unreliable
/// messages, an echo for the round trip, a server RPC answered with a client RPC, and a host variable. The script adds
/// what the players did. Not a registered script; it works over any <see cref="NetworkSession"/>.
/// </summary>
public sealed class MultiplayerTestProbe
{
    private const string Reliable = "test/reliable", Stream = "test/stream", Echo = "test/echo";
    private const string Request = "test/request", Ack = "test/ack", Counter = "test/counter";

    private sealed class Peer
    {
        public bool Started, StreamStarted;
        public uint Next, StreamFirst, StreamLast;
        public readonly HashSet<uint> Seen = new();
        public int Received, Gaps, Duplicates, Reorders, StreamReceived, Echoes, Dashes;
        public double StreamAt, LongestSilence, RoundTripSum, RoundTripMax;
        public readonly SortedSet<PlayerState> States = new();
    }

    private readonly NetworkSession _session;
    private readonly NetworkVariable<int> _counter;
    private readonly NetworkWriter _writer = new();
    private readonly Dictionary<ulong, Peer> _peers = new();
    private readonly Stopwatch _watch = Stopwatch.StartNew();
    private readonly HashSet<uint> _pushIds = new();
    private float _reliableTimer, _streamTimer, _echoTimer, _requestTimer;
    private uint _reliableSequence, _streamSequence;
    private int _requests, _acks, _lastAcked;

    /// <summary>Seconds since an arbitrary start; checks replace it with simulated time.</summary>
    public Func<double> Clock;
    /// <summary>No new requests (near the end, so what is in flight arrives).</summary>
    public bool StopRequests;

    // What the players did, filled by the script.
    public int DashesSent, PushesRequested, PushesAccepted, PushesApplied, PushesAppliedTwice;
    public int PingMs = -1;

    public MultiplayerTestProbe(NetworkSession session)
    {
        _session = session;
        Clock = () => _watch.Elapsed.TotalSeconds;
        _counter = session.CreateVariable(Counter, 0);
        session.RegisterMessage(Reliable, OnReliable);
        session.RegisterMessage(Stream, OnStream);
        session.RegisterMessage(Echo, OnEcho);
        session.RegisterServerRpc(Request, OnRequest);
        session.RegisterClientRpc(Ack, OnAck);
    }

    private Peer Of(ulong id)
    {
        if (!_peers.TryGetValue(id, out Peer peer)) _peers[id] = peer = new Peer();
        return peer;
    }

    public void SawState(ulong id, PlayerState state) => Of(id).States.Add(state);
    public void SawDash(ulong id) => Of(id).Dashes++;

    public void Applied(uint pushId)
    {
        if (_pushIds.Add(pushId)) PushesApplied++;
        else PushesAppliedTwice++;
    }

    public void Update(float deltaTime)
    {
        if (_session.Peers.Count == 0) return;
        int ping = _session.PingMs(_session.Peers[0]);
        if (ping >= 0) PingMs = ping;
        if (Due(ref _reliableTimer, 0.2f, deltaTime)) SendNumber(Reliable, ++_reliableSequence, NetworkDelivery.Reliable);
        if (Due(ref _streamTimer, 0.05f, deltaTime)) SendNumber(Stream, ++_streamSequence, NetworkDelivery.UnreliableSequenced);
        if (Due(ref _echoTimer, 1f, deltaTime))
        {
            _writer.Clear();
            _writer.WriteBool(false);
            _writer.WriteDouble(Clock());
            _session.Broadcast(Echo, _writer);
        }
        if (_session.IsClient && !StopRequests && Due(ref _requestTimer, 1f, deltaTime))
        {
            _requests++;
            _session.CallServerRpc(Request);
        }
    }

    private static bool Due(ref float timer, float interval, float deltaTime)
    {
        timer += deltaTime;
        if (timer < interval - 1e-4f) return false;
        timer = Math.Min(timer - interval, interval);
        return true;
    }

    private void SendNumber(string name, uint number, NetworkDelivery delivery)
    {
        _writer.Clear();
        _writer.WriteUInt(number);
        _session.Broadcast(name, _writer, delivery);
    }

    private void OnReliable(ulong sender, NetworkReader data)
    {
        uint number = data.ReadUInt();
        data.RequireEnd();
        Peer peer = Of(sender);
        if (!peer.Started)
        {
            peer.Started = true;
            peer.Next = number;
        }
        peer.Received++;
        if (!peer.Seen.Add(number)) peer.Duplicates++;
        else if (number >= peer.Next)
        {
            peer.Gaps += (int)(number - peer.Next);
            peer.Next = number + 1;
        }
        else
        {
            peer.Reorders++;
            peer.Gaps = Math.Max(0, peer.Gaps - 1);
        }
    }

    private void OnStream(ulong sender, NetworkReader data)
    {
        uint number = data.ReadUInt();
        data.RequireEnd();
        Peer peer = Of(sender);
        double now = Clock();
        if (!peer.StreamStarted)
        {
            peer.StreamStarted = true;
            peer.StreamFirst = number;
        }
        else peer.LongestSilence = Math.Max(peer.LongestSilence, now - peer.StreamAt);
        peer.StreamAt = now;
        peer.StreamLast = number;
        peer.StreamReceived++;
    }

    private void OnEcho(ulong sender, NetworkReader data)
    {
        bool reply = data.ReadBool();
        double sent = data.ReadDouble();
        data.RequireEnd();
        if (!reply)
        {
            _writer.Clear();
            _writer.WriteBool(true);
            _writer.WriteDouble(sent);
            _session.Send(sender, Echo, _writer);
            return;
        }
        Peer peer = Of(sender);
        double trip = (Clock() - sent) * 1000.0;
        peer.Echoes++;
        peer.RoundTripSum += trip;
        peer.RoundTripMax = Math.Max(peer.RoundTripMax, trip);
    }

    private void OnRequest(ulong sender, NetworkReader data)
    {
        data.RequireEnd();
        _counter.Value++;
        _writer.Clear();
        _writer.WriteInt(_counter.Value);
        _session.CallClientRpc(Ack, _writer, sender);
    }

    private void OnAck(ulong host, NetworkReader data)
    {
        _lastAcked = data.ReadInt();
        data.RequireEnd();
        _acks++;
    }

    /// <summary>
    /// The failures of the run (empty = passed). <paramref name="client"/> was the role while connected;
    /// <paramref name="players"/> also judges what the players did.
    /// </summary>
    public List<string> Evaluate(bool client, bool players)
    {
        var failures = new List<string>();
        void Require(bool ok, string what) { if (!ok) failures.Add(what); }
        Require(_peers.Count > 0, "nothing was received from a peer");
        foreach (Peer peer in _peers.Values)
        {
            Require(peer.Received > 0, "no reliable message arrived");
            Require(peer.Gaps == 0, $"{peer.Gaps} reliable messages missing");
            Require(peer.Duplicates == 0, $"{peer.Duplicates} reliable duplicates");
            Require(peer.Reorders == 0, $"{peer.Reorders} reliable reorders");
            Require(StreamShare(peer) >= 0.95, $"only {StreamShare(peer):P0} of the stream arrived");
            Require(peer.LongestSilence <= 1.0, $"the stream was silent for {peer.LongestSilence * 1000:0} ms");
            Require(peer.Echoes > 0, "no echo came back");
            if (players) Require(peer.States.Count == 5, "states seen: " + string.Join(", ", peer.States));
            if (players) Require(peer.Dashes > 0, "no dash was received");
        }
        if (client)
        {
            Require(_requests > 0 && _requests - _acks <= 2, $"{_acks} acks for {_requests} requests");
            Require(_counter.IsSynchronized, "the host variable never synchronised");
            Require(_counter.Value == _lastAcked, $"the variable is {_counter.Value}, the last ack said {_lastAcked}");
        }
        if (players)
        {
            Require(client ? PushesRequested > 0 : PushesAccepted > 0, "no push happened");
            // The client pushes the host.
            if (!client) Require(PushesApplied == PushesAccepted, $"{PushesAccepted} pushes accepted, {PushesApplied} applied");
            Require(PushesAppliedTwice == 0, $"{PushesAppliedTwice} pushes applied twice");
        }
        return failures;
    }

    private static double StreamShare(Peer peer) =>
        peer.StreamStarted ? peer.StreamReceived / (double)(peer.StreamLast - peer.StreamFirst + 1) : 0;

    /// <summary>Steam IDs are cut to their last four digits.</summary>
    public static string Mask(ulong id) => "..." + (id % 10000).ToString("0000");

    /// <summary>The numbers of the run, for the report.</summary>
    public Dictionary<string, object> Numbers() => new()
    {
        ["pingMs"] = PingMs,
        ["peers"] = _peers.Select(p => new
        {
            id = Mask(p.Key),
            reliableReceived = p.Value.Received, p.Value.Gaps, p.Value.Duplicates, p.Value.Reorders,
            streamReceived = p.Value.StreamReceived, streamShare = Math.Round(StreamShare(p.Value), 3),
            longestSilenceMs = Math.Round(p.Value.LongestSilence * 1000),
            echoes = p.Value.Echoes,
            roundTripAverageMs = p.Value.Echoes > 0 ? Math.Round(p.Value.RoundTripSum / p.Value.Echoes, 1) : -1,
            roundTripMaxMs = Math.Round(p.Value.RoundTripMax, 1),
            dashesReceived = p.Value.Dashes,
            statesSeen = p.Value.States.Select(s => s.ToString()).ToArray(),
        }).ToArray(),
        ["reliableSent"] = _reliableSequence,
        ["streamSent"] = _streamSequence,
        ["requests"] = _requests,
        ["acks"] = _acks,
        ["lastAcked"] = _lastAcked,
        ["counter"] = _counter.Value,
        ["counterSynchronized"] = _counter.IsSynchronized,
        ["dashesSent"] = DashesSent,
        ["pushesRequested"] = PushesRequested,
        ["pushesAccepted"] = PushesAccepted,
        ["pushesApplied"] = PushesApplied,
        ["pushesAppliedTwice"] = PushesAppliedTwice,
    };

    public static string Json(Dictionary<string, object> report) =>
        JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
}
