using Engine.Destruction;
using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Engine.Scripting;

/// <summary>
/// The rules of the PunchTest scene: three waves of 3, 5 and 7 enemies that chase the player; clearing them wins.
/// Put it on an empty "Game Manager" gameobject. Enemies come from the EnemyPrefab prefabs, in turn, at the "Enemy Spawn 1..4"
/// markers furthest from the player, 0.8 s apart, at most 7 alive. The next wave starts 3 s after the last enemy of
/// the wave is defeated. Score: limb 50, head 150, knockout 100, fall burst 300; every defeat within 4 s of the last
/// raises a multiplier (up to x4). Warm-up dummies score too but never count for a wave. R reloads the scene.
/// </summary>
public sealed class PunchGameScript : ScriptBehaviour
{
    public const string ScriptId = "punch-game";

    private const float SpawnGap = 0.8f, WaveDelay = 3f, ComboWindow = 4f;
    private static readonly int[] WaveSizes = { 3, 5, 7 };

    [Tooltip("Most enemies alive at once")]
    public int MaxAlive = 7;
    [Tooltip("Points for bringing a building down (a Destructible that collapses)")]
    public int CollapseScore = 500;
    [Tooltip("Seconds before wave 1 starts when the warm-up dummies are left alone")]
    public float WarmupSeconds = 12f;
    [Tooltip("Name of the prefab the enemies are made from; several names with commas between them take turns")]
    public string EnemyPrefab = "PunchEnemy";
    [Tooltip("Tint variation of each enemy (0 = none)")]
    public float TintVariation = 0.12f;

    private readonly List<BasicEntity> _spawns = new();
    private int _aliveCount;
    private int _wave;               // 0 = warm-up, 1..3
    private int _toSpawn;            // enemies of this wave still to come out
    private int _spawnCount;         // enemies that came out so far
    private float _spawnTimer, _waveTimer, _warmup, _hintDelay;
    private bool _waveWaiting, _won, _started;
    private float _lastScoreTime = -100f;
    private int _limbs, _falls;
    private BasicEntity _player;
    private DestructibleSystem _destructibles;
    private float _lastCollapse = -100f;
    private int _collapses;

    private static readonly string[] BigBurst = { "Audio/Punch/burst.wav" };
    private static readonly string[] Pops = { "Audio/Punch/pop1.wav", "Audio/Punch/pop2.wav", "Audio/Punch/pop3.wav" };

    public override void Start()
    {
        _spawns.Clear();
        _spawnCount = 0;
        for (int i = 1; i <= 4; i++)
        {
            BasicEntity spawn = FindGameObject($"Enemy Spawn {i}");
            if (spawn != null) _spawns.Add(spawn);
        }
        _aliveCount = 0;
        _wave = 0;
        _toSpawn = 0;
        _won = false;
        _started = false;
        _waveWaiting = false;
        _warmup = WarmupSeconds;
        _limbs = _falls = 0;
        _lastScoreTime = -100f;
        PunchState.Reset();
        PunchEnemyScript.AnyDefeated += OnDefeated;
        PunchEnemyScript.AnyPartPopped += OnPartPopped;
        PunchEnemyScript.AnyFallBurst += OnFallBurst;
        if (GameFlow.SceneLogic?.Destructibles is { } destructibles)
        {
            _destructibles = destructibles;
            destructibles.Collapsing += OnCollapsing;
        }
        _lastCollapse = -100f;
        _hintDelay = 0.5f;
    }

    public override void Stop()
    {
        PunchEnemyScript.AnyDefeated -= OnDefeated;
        PunchEnemyScript.AnyPartPopped -= OnPartPopped;
        PunchEnemyScript.AnyFallBurst -= OnFallBurst;
        if (_destructibles != null) _destructibles.Collapsing -= OnCollapsing;
        _destructibles = null;
        _aliveCount = 0;
    }

    public override void Update()
    {
        _player ??= FindGameObject("Player");
        // The game waits for the intro (or any other cutscene).
        if (_won || Cutscenes.IsPlaying) return;
        float dt = DeltaTime;
        if (_hintDelay > 0f && (_hintDelay -= dt) <= 0f) PunchState.Show("AIM FOR THE LIMBS", 4f);

        // The multiplier falls back when no defeat came for a while.
        if (PunchState.Multiplier > 1 && Time - _lastScoreTime > ComboWindow) { PunchState.Multiplier = 1; PunchState.Version++; }

        if (_wave == 0)
        {
            // Wave 1 starts when the player has had time to warm up, or hit all the dummies.
            _warmup -= dt;
            if (_warmup <= 0f) StartWave(1);
            return;
        }

        if (_toSpawn > 0)
        {
            _spawnTimer -= dt;
            if (_spawnTimer <= 0f && _aliveCount < MaxAlive)
            {
                _spawnTimer = SpawnGap;
                SpawnEnemy();
            }
            return;
        }
        if (_waveWaiting)
        {
            _waveTimer -= dt;
            if (_waveTimer <= 0f)
            {
                _waveWaiting = false;
                if (_wave >= WaveSizes.Length) Win();
                else StartWave(_wave + 1);
            }
        }
    }

    private void StartWave(int wave)
    {
        _wave = wave;
        _toSpawn = WaveSizes[wave - 1];
        _spawnTimer = 0.3f;
        _waveWaiting = false;
        PunchState.Wave = wave;
        PunchState.EnemiesLeft = _toSpawn;
        if (wave == 1)
        {
            // Enemies placed by hand ("Roof Enemy 1..8", e.g. on a building) belong to wave 1.
            for (int i = 1; i <= 8; i++)
                if (FindGameObject($"Roof Enemy {i}") != null) { _aliveCount++; PunchState.EnemiesLeft++; }
        }
        PunchState.Version++;
        PunchState.Show($"WAVE {wave}", 2.5f);
        _started = true;
    }

    private void SpawnEnemy()
    {
        if (_spawns.Count == 0) { _toSpawn = 0; return; }
        // The marker furthest from the player (each marker is used in turn when several are as far).
        Vector3 from = _player?.Position ?? Position;
        BasicEntity marker = _spawns.OrderByDescending(s => Vector3.DistanceSquared(s.Position, from) + Random.Shared.NextSingle() * 4f).First();
        string[] prefabs = (EnemyPrefab ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string prefab = prefabs.Length == 0 ? "PunchEnemy" : prefabs[_spawnCount++ % prefabs.Length];
        BasicEntity enemy = Instantiate(prefab, marker.Position + new Vector3(0f, 0f, 0.05f));
        _toSpawn--;
        if (enemy == null) { PunchState.Show($"{prefab} prefab missing", 4f); return; }
        Vary(enemy);
        // The script starts next frame; its events are static, so the game only needs the count.
        _spawnedEntities.Add(enemy);
        _aliveCount++;
    }

    private readonly List<BasicEntity> _spawnedEntities = new();

    private void Vary(BasicEntity enemy)
    {
        MaterialComponent material = enemy.GetComponent<MaterialComponent>();
        float t = TintVariation;
        if (material != null && t > 0f)
        {
            float k = 1f + (Random.Shared.NextSingle() * 2f - 1f) * t;
            material.Red = Math.Clamp(material.Red * k * (0.9f + Random.Shared.NextSingle() * 0.2f), 0f, 1f);
            material.Green = Math.Clamp(material.Green * k, 0f, 1f);
            material.Blue = Math.Clamp(material.Blue * k * (0.9f + Random.Shared.NextSingle() * 0.2f), 0f, 1f);
        }
        NpcComponent npc = enemy.GetComponent<NpcComponent>();
        if (npc != null)
        {
            float k = 0.9f + Random.Shared.NextSingle() * 0.25f;
            npc.WalkSpeed *= k;
            npc.RunSpeed *= k;
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  EVENTS
    ////////////////////////////////////////////////////////////////////////////////

    private void OnPartPopped(PunchEnemyScript enemy, BodyRegion region)
    {
        _limbs++;
        PlayRandomSoundAt(Pops, enemy.Position + Vector3.UnitZ, 0.9f);
        if (region == BodyRegion.Head) { Award(150); PunchState.Show("HEAD POPPED", 1.6f); }
        else Award(50);
    }

    private void OnCollapsing(Vector3 point, float mass)
    {
        // One building sends several events as it comes down: score it once.
        if (Time - _lastCollapse < 8f) return;
        _lastCollapse = Time;
        _collapses++;
        Award(CollapseScore);
        PunchState.Show("BUILDING DOWN", 2.5f);
    }

    private void OnFallBurst(PunchEnemyScript enemy)
    {
        _falls++;
        Award(300);
        PunchState.Show("LONG WAY DOWN", 2.2f);
        PlayRandomSoundAt(BigBurst, enemy.Position, 1f);
    }

    private void OnDefeated(PunchEnemyScript enemy, string reason)
    {
        if (reason == "knockout") Award(100);
        else if (reason == "thrown") { Award(150); PunchState.Show("DIRECT HIT", 1.5f); }
        if (!enemy.Dummy)
        {
            _aliveCount = Math.Max(0, _aliveCount - 1);
            PunchState.EnemiesLeft = Math.Max(0, PunchState.EnemiesLeft - 1);
            PunchState.Version++;
            if (_toSpawn <= 0 && PunchState.EnemiesLeft == 0 && !_waveWaiting && _wave > 0)
            {
                _waveWaiting = true;
                _waveTimer = WaveDelay;
                if (_wave < WaveSizes.Length) PunchState.Show("WAVE CLEARED", 2.5f);
            }
        }
        else if (!_started) _warmup = Math.Min(_warmup, 6f);

        BasicEntity entity = enemy.GameObject;
        float delay = enemy.CleanupDelay;
        After(delay, () => { Destroy(entity); _spawnedEntities.Remove(entity); });
    }

    private void Award(int points)
    {
        float now = Time;
        if (now - _lastScoreTime <= ComboWindow) PunchState.Multiplier = Math.Min(4, PunchState.Multiplier + 1);
        else PunchState.Multiplier = 1;
        _lastScoreTime = now;
        PunchState.Score += points * PunchState.Multiplier;
        PunchState.Version++;
    }

    private void Win()
    {
        _won = true;
        PunchState.Show($"YOU WIN   Score {PunchState.Score:N0}   Limbs {_limbs}   Falls {_falls}   -   R to play again", 3600f);
    }
}
