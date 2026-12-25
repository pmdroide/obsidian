using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// One fight of the Bone City. The gameobject's Position and Scale are the area (centre and half size). Entering it
/// closes the gates and brings the waves: "DungeonSkeleton*4; DungeonRunner*3, DungeonSkeleton*2" (";" between waves).
/// Wave n comes out at the markers "&lt;name&gt; Spawn n.1", "n.2"...; the next one when at most one enemy is left.
/// Archers on roofs stand at "&lt;name&gt; Perch 1".. from the start and don't walk. Cleared: the gates open and the reward
/// chest unlocks.
/// </summary>
public sealed class DungeonRoomScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-room";
    private const float GateDrop = 3.4f, GateSeconds = 0.5f, SpawnGap = 0.35f, Stalled = 60f;

    public string Title = "Room";
    public string Waves = "";
    [Tooltip("Gate gameobjects, commas between them")]
    public string Gates = "";
    public string Chest = "";

    public bool Started { get; private set; }
    public bool Cleared { get; private set; }

    private readonly List<BasicEntity> _alive = new();
    private readonly Queue<(string Prefab, Vector3 At)> _queue = new();
    private string[] _waves;
    private int _wave;
    private float _spawnTimer, _waveTime, _age;
    private BasicEntity _player;
    private bool _warned;

    public override void Start()
    {
        Started = Cleared = false;
        _alive.Clear();
        _queue.Clear();
        _waves = (Waves ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        _wave = 0;
        foreach (string name in GateNames())
            if (FindGameObject(name + " Block") is { } block) block.WorldTransform.Hidden = true;
    }

    private string[] GateNames() =>
        (Gates ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public override void Update()
    {
        if (GameFlow.Paused || Cleared) return;
        _player ??= FindGameObject("Player");
        if (_player == null) return;
        float dt = DeltaTime;
        if (!Started)
        {
            Vector3 offset = _player.Position - Position;
            if (Math.Abs(offset.X) > GameObject.Scale.X || Math.Abs(offset.Y) > GameObject.Scale.Y) return;
            Begin();
            return;
        }

        _age += dt;
        _waveTime += dt;
        KeepInside(_player);
        foreach (BasicEntity enemy in _alive) KeepInside(enemy);
        if (_queue.Count > 0 && (_spawnTimer -= dt) <= 0f)
        {
            _spawnTimer = SpawnGap;
            var (prefab, at) = _queue.Dequeue();
            Bring(prefab, at);
        }

        for (int i = _alive.Count - 1; i >= 0; i--)
        {
            BasicEntity enemy = _alive[i];
            var script = FindScript<PunchEnemyScript>(enemy);
            // Out of the world: whatever happened to it, it counts.
            bool lost = enemy.Position.Z < -16f;
            if (!lost && (script == null || script.State != PunchEnemyScript.EnemyState.Defeated)) continue;
            _alive.RemoveAt(i);
            float delay = lost || script == null ? 0f : script.CleanupDelay;
            After(delay, () => Destroy(enemy));
        }

        if (_queue.Count > 0) return;
        if (_wave < _waves.Length && _alive.Count <= 1) NextWave();
        else if (_wave >= _waves.Length && _alive.Count == 0 && _age > 1f) Clear();
        if (_waveTime > Stalled && !_warned)
        {
            _warned = true;
            Log($"BOT warning room={Title} wave {_wave} has lasted {Stalled:0} s with {_alive.Count} left at " +
                string.Join(" ", _alive.Select(e => $"({e.Position.X:0},{e.Position.Y:0},{e.Position.Z:0})")));
        }
    }

    // A gate that closed stays between, however hard someone is pushed or dashes: physics alone let a charge squeeze
    // the player through, where the boss could still reach them and they could not shoot back.
    private void KeepInside(BasicEntity body)
    {
        if (body == null || body.Position.Z < -3f) return;
        foreach (string name in GateNames())
        {
            if (FindGameObject(name) is not { } gate) continue;
            bool south = gate.Position.Y < Position.Y;
            float limit = gate.Position.Y + (south ? 0.7f : -0.7f);
            if (south ? body.Position.Y >= limit : body.Position.Y <= limit) continue;
            body.Position = new Vector3(body.Position.X, limit, body.Position.Z);
        }
    }

    private void Begin()
    {
        Started = true;
        _age = 0f;
        DungeonState.RoomName = Title;
        DungeonState.Show(Title.ToUpperInvariant(), 2f);
        MoveGates(closed: true);
        for (int i = 1; FindGameObject($"{Title} Perch {i}") is { } perch; i++)
        {
            BasicEntity archer = Bring("DungeonArcher", perch.Position);
            if (archer?.GetComponent<NpcComponent>() is not { } npc) continue;
            npc.WalkSpeed = npc.RunSpeed = 0f;
            npc.AttackRange = 18f;
            npc.AttackCooldown = 3f;
        }
        NextWave();
        Log($"BOT room={Title} entered t={Time:0.0}");
    }

    private void NextWave()
    {
        if (_wave >= _waves.Length) return;
        _wave++;
        _waveTime = 0f;
        _warned = false;
        int spawn = 1;
        foreach (string group in _waves[_wave - 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = group.Split('*', StringSplitOptions.TrimEntries);
            int count = parts.Length > 1 && int.TryParse(parts[1], out int n) ? n : 1;
            for (int i = 0; i < count; i++)
            {
                BasicEntity marker = FindGameObject($"{Title} Spawn {_wave}.{spawn}") ?? FindGameObject($"{Title} Spawn {_wave}.1");
                spawn++;
                _queue.Enqueue((parts[0], marker?.Position ?? Position));
            }
        }
        _spawnTimer = 0.2f;
    }

    private BasicEntity Bring(string prefab, Vector3 at)
    {
        BasicEntity enemy = Instantiate(prefab, at + new Vector3(0f, 0f, 0.05f));
        if (enemy == null) return null;
        _alive.Add(enemy);
        DungeonEffectsScript.Current?.Mark(enemy, prefab);
        DungeonEffectsScript.Current?.Dust(at + new Vector3(0f, 0f, 0.5f), 10);
        After(0.2f, () => enemy.GetComponent<NpcComponent>()?.Alert(_player));
        return enemy;
    }

    private void Clear()
    {
        Cleared = true;
        DungeonState.Rooms++;
        DungeonState.Show($"{Title.ToUpperInvariant()} CLEARED", 2.5f);
        MoveGates(closed: false);
        FindScript<DungeonChestScript>(FindGameObject(Chest))?.Unlock();
        Log($"BOT room={Title} cleared t={Time:0.0} pops={DungeonState.Pops} kills={DungeonState.Kills}");
    }

    private void MoveGates(bool closed)
    {
        foreach (string name in GateNames())
        {
            if (FindGameObject(name + " Block") is { } block)
                block.Position = new Vector3(block.Position.X, block.Position.Y, (closed ? 0f : -GateDrop) + 1.6f);
            if (FindGameObject(name) is not { } gate) continue;
            var to = new Vector3(gate.Position.X, gate.Position.Y, closed ? 0f : -GateDrop);
            Tween(gate.Position, to, GateSeconds, v => gate.Position = v);
            PlaySoundAt("Audio/Dungeon/clank.wav", new Vector3(gate.Position.X, gate.Position.Y, 1f), 1f);
        }
    }
}
