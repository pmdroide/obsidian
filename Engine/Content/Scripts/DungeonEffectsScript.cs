using Engine.Components;
using Engine.Entities;
using Engine.Particles;
using Engine.Recources;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// The Bone City's effects, on the game manager: a pool of tracers, two particle systems that are moved around with
/// EmitAt (sparks and dust), blast flashes and swing trails.
/// </summary>
public sealed class DungeonEffectsScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-effects";

    private const int Tracers = 24, Quads = 9;
    private const float TracerSeconds = 0.05f, TrailSeconds = 0.14f;

    public static DungeonEffectsScript Current { get; private set; }

    private readonly BasicEntity[] _tracers = new BasicEntity[Tracers], _trails = new BasicEntity[Quads];
    private readonly float[] _tracerLeft = new float[Tracers], _trailLeft = new float[Quads];
    private readonly List<(BasicEntity Ball, float Age, float Radius)> _blasts = new();
    private ParticleSystemComponent _sparks, _dust;
    private int _nextTracer, _nextTrail;

    public override void Start()
    {
        Current = this;
        for (int i = 0; i < Tracers; i++) _tracers[i] = Glow("Cube", new Vector3(1f, 0.85f, 0.5f), 2.5f, "Tracer");
        for (int i = 0; i < Quads; i++) _trails[i] = Glow("Cube", new Vector3(0.95f, 0.93f, 0.85f), 1.2f, "Swing Trail");
        Array.Clear(_tracerLeft);
        Array.Clear(_trailLeft);
        _blasts.Clear();
        _sparks = System("Sparks", new Color(255, 205, 120), 0.09f, 0.3f, 5f, 0.8f, ParticleBlendMode.Additive);
        _dust = System("Dust", new Color(150, 140, 170, 160), 0.35f, 0.7f, 1.8f, 0.1f, ParticleBlendMode.Alpha);
    }

    // A glowing piece each kind wears, so they read from above: colour, half size and height above the feet.
    private static readonly Dictionary<string, (Vector3 Colour, Vector3 Size, float Height)> Marks = new()
    {
        ["DungeonRunner"] = (new(0.2f, 1f, 0.45f), new(0.17f, 0.16f, 0.035f), 1.62f),
        ["DungeonArcher"] = (new(1f, 0.85f, 0.2f), new(0.13f, 0.13f, 0.06f), 1.84f),
        ["DungeonBrute"] = (new(1f, 0.25f, 0.15f), new(0.3f, 0.14f, 0.05f), 1.55f),
    };
    private readonly List<(BasicEntity Enemy, BasicEntity Piece, float Height)> _marks = new();

    /// <summary>Gives an enemy of this kind (its prefab's name) its glowing piece, if the kind has one.</summary>
    public void Mark(BasicEntity enemy, string kind)
    {
        if (!Marks.TryGetValue(kind, out var mark)) return;
        BasicEntity piece = Glow("Cube", mark.Colour, 1.6f, "Enemy Mark");
        if (piece == null) return;
        piece.Scale = mark.Size;
        piece.WorldTransform.Hidden = false;
        _marks.Add((enemy, piece, mark.Height * enemy.Scale.Z));
    }

    private void FollowMarks()
    {
        for (int i = _marks.Count - 1; i >= 0; i--)
        {
            var (enemy, piece, height) = _marks[i];
            var script = FindScript<PunchEnemyScript>(enemy);
            // A new enemy's script has not started yet on the first frame: only a defeat or a removal ends the mark.
            if (script?.State == PunchEnemyScript.EnemyState.Defeated || !global::Engine.Logic.GameFlow.SceneLogic.BasicEntities.Contains(enemy))
            {
                Destroy(piece);
                _marks.RemoveAt(i);
                continue;
            }
            piece.Position = enemy.Position + new Vector3(0f, 0f, height);
            piece.RotationMatrix = enemy.RotationMatrix;
        }
    }

    public override void Stop()
    {
        _marks.Clear();
        if (Current == this) Current = null;
    }

    private BasicEntity Glow(string model, Vector3 colour, float strength, string name)
    {
        BasicEntity entity = Spawn(model, new Vector3(0, 0, -100f), name);
        if (entity == null) return null;
        entity.AddComponent(new MaterialComponent
        {
            MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = colour.X, Green = colour.Y, Blue = colour.Z,
            EmissiveStrength = strength, CastShadows = false,
        });
        entity.WorldTransform.Hidden = true;
        return entity;
    }

    private ParticleSystemComponent System(string name, Color colour, float size, float life, float speed, float gravity,
        ParticleBlendMode blend)
    {
        BasicEntity entity = Spawn("Cube", new Vector3(0, 0, -100f), name);
        if (entity == null) return null;
        entity.Scale = new Vector3(0.01f);
        var particles = new ParticleSystemComponent();
        particles.Main.SimulationSpace = ParticleSimulationSpace.World;
        particles.Main.StartLifetime = life;
        particles.Main.StartSpeed = speed;
        particles.Main.StartSize = size;
        particles.Main.StartColor = colour;
        particles.Main.StartColor2 = colour;
        particles.Main.GravityModifier = gravity;
        particles.Main.MaxParticles = 600;
        particles.Emission.RateOverTime = 0f;
        particles.Shape.Shape = ParticleShapeType.Sphere;
        particles.Shape.Radius = 0.08f;
        particles.ColorOverLifetime.Enabled = true;
        particles.Renderer.Blend = blend;
        entity.AddComponent(particles);
        return particles;
    }

    public void Sparks(Vector3 point, int count = 8) => _sparks?.EmitAt(point, count);
    public void Dust(Vector3 point, int count = 6) => _dust?.EmitAt(point, count);

    public void Tracer(Vector3 from, Vector3 to)
    {
        int i = _nextTracer++ % Tracers;
        Vector3 along = to - from;
        float length = along.Length();
        if (_tracers[i] == null || length < 0.3f) return;
        // Only the far part of the line: it reads as a streak leaving the muzzle.
        Stretch(_tracers[i], from + along * 0.3f, to, 0.018f);
        _tracerLeft[i] = TracerSeconds;
    }

    private static void Stretch(BasicEntity entity, Vector3 from, Vector3 to, float thickness)
    {
        Vector3 along = to - from;
        float length = along.Length();
        if (length < 1e-3f) return;
        along /= length;
        Vector3 right = Vector3.Cross(along, Math.Abs(along.Z) > 0.99f ? Vector3.UnitX : Vector3.UnitZ);
        right.Normalize();
        Matrix rotation = Matrix.Identity;
        rotation.Right = right;
        rotation.Up = along;
        rotation.Backward = Vector3.Cross(right, along);
        entity.Position = (from + to) * 0.5f;
        entity.RotationMatrix = rotation;
        entity.Scale = new Vector3(thickness, length * 0.5f, thickness);
        entity.WorldTransform.Hidden = false;
    }

    /// <summary>Three short bright strips along the end of a swing's arc.</summary>
    public void Swing(Vector3 centre, Vector3 facing, float reach, float arcDegrees)
    {
        float yaw = MathF.Atan2(facing.Y, facing.X), half = MathHelper.ToRadians(arcDegrees) * 0.5f;
        for (int i = 0; i < 3; i++)
        {
            int slot = _nextTrail++ % Quads;
            if (_trails[slot] == null) continue;
            float a = yaw - half + i * half * 2f / 3f, b = a + half * 2f / 3f;
            float r = reach * (0.82f + i * 0.04f);
            Stretch(_trails[slot], centre + new Vector3(MathF.Cos(a), MathF.Sin(a), 0f) * r,
                centre + new Vector3(MathF.Cos(b), MathF.Sin(b), 0f) * r, 0.03f + i * 0.015f);
            _trailLeft[slot] = TrailSeconds * (0.6f + i * 0.2f);
        }
    }

    public void Explosion(Vector3 point, float radius)
    {
        Sparks(point, 60);
        Dust(point, 25);
        PlaySoundAt("Audio/Dungeon/explosion.wav", point, 1f);
        BasicEntity ball = Glow("IsoSphere", new Vector3(1f, 0.55f, 0.15f), 4f, "Blast");
        if (ball == null) return;
        ball.WorldTransform.Hidden = false;
        ball.Position = point;
        ball.Scale = new Vector3(0.2f);
        _blasts.Add((ball, 0f, radius));
    }

    public override void Update()
    {
        float dt = DeltaTime;
        FollowMarks();
        for (int i = 0; i < Tracers; i++)
            if (_tracerLeft[i] > 0f && (_tracerLeft[i] -= dt) <= 0f && _tracers[i] != null) _tracers[i].WorldTransform.Hidden = true;
        for (int i = 0; i < Quads; i++)
            if (_trailLeft[i] > 0f && (_trailLeft[i] -= dt) <= 0f && _trails[i] != null) _trails[i].WorldTransform.Hidden = true;
        for (int i = _blasts.Count - 1; i >= 0; i--)
        {
            var (ball, age, radius) = _blasts[i];
            age += dt;
            if (age >= 0.16f) { Destroy(ball); _blasts.RemoveAt(i); continue; }
            ball.Scale = new Vector3(MathHelper.Lerp(0.2f, radius * 0.45f, age / 0.16f));
            _blasts[i] = (ball, age, radius);
        }
    }
}
