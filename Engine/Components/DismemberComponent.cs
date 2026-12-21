using System.Text.Json.Serialization;
using BepuPhysics;
using Engine.Animation;
using Engine.Editor;
using Engine.Entities;
using Engine.Logic;
using Engine.Particles;
using Engine.Physics;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Components;

/// <summary>The rough place of a ragdoll part on the body (<see cref="DismemberComponent.RegionOf"/>).</summary>
public enum BodyRegion { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg, Other }

/// <summary>
/// Lets the limbs of a skinned character (one with a Ragdoll component) burst into flying pieces during Play. The
/// character's own mesh is cut by ragdoll part (<see cref="BodyPartMesh"/>) and each part is fractured on a worker
/// thread, so a punch that lands on a forearm pops that forearm and its hand and nothing else.
/// <see cref="BurstPart(int, Vector3, Vector3, float)"/> pops a part and everything under it (its bones shrink away and
/// its bodies leave the ragdoll), <see cref="BurstAll"/> pops the whole body in a quick chain, and a limp body that
/// lands hard after a drop (<see cref="FallBurstSpeed"/>) bursts by itself. The component never decides defeat: it
/// only raises <see cref="PartBurst"/> and <see cref="FullyBurst"/>. Stop restores everything.
/// </summary>
public sealed class DismemberComponent : GameComponent
{
    public const string TypeId = "dismember";

    /// <summary>Pieces each ragdoll part breaks into (2..12).</summary>
    public int PiecesPerPart { get; set; } = 4;
    /// <summary>Speed (m/s) the pieces fly apart with.</summary>
    public float BreakForce { get; set; } = 4f;
    /// <summary>Seconds the pieces last before they shrink away. The scene keeps at most 200 pieces.</summary>
    public float DebrisLifetime { get; set; } = 8f;
    /// <summary>Landing speed (m/s) that bursts a limp body completely; 0 turns it off.</summary>
    public float FallBurstSpeed { get; set; } = 11f;
    /// <summary>Seconds a whole-body burst takes to spread over the parts.</summary>
    public float ChainTime { get; set; } = 0.25f;
    /// <summary>Colour of the cut faces.</summary>
    [JsonConverter(typeof(ParticleColorJsonConverter))]
    public Color InteriorColor { get; set; } = new Color(110, 10, 12);
    /// <summary>What it throws out besides the pieces.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public BreakEffect Effect { get; set; } = BreakEffect.Blood;
    /// <summary>Colour of the blood or dust.</summary>
    [JsonConverter(typeof(ParticleColorJsonConverter))]
    public Color EffectColor { get; set; } = BreakableComponent.BloodColor;
    /// <summary>Scales how many particles the effect throws (0..5).</summary>
    public float EffectAmount { get; set; } = 1f;

    public int ClampedPiecesPerPart => Math.Clamp(PiecesPerPart, 2, 12);
    public float ClampedBreakForce => float.IsFinite(BreakForce) ? Math.Clamp(BreakForce, 0, 40) : 4f;
    public float ClampedDebrisLifetime => float.IsFinite(DebrisLifetime) ? Math.Clamp(DebrisLifetime, 0.1f, 600f) : 8f;
    public float ClampedFallBurstSpeed => float.IsFinite(FallBurstSpeed) ? Math.Clamp(FallBurstSpeed, 0, 200) : 11f;
    public float ClampedChainTime => float.IsFinite(ChainTime) ? Math.Clamp(ChainTime, 0, 5) : 0.25f;
    public float ClampedEffectAmount => float.IsFinite(EffectAmount) ? Math.Clamp(EffectAmount, 0, 5) : 1f;

    /// <summary>A part (and what hangs from it) burst: where on the body, and the world point of the hit.</summary>
    public event Action<BodyRegion, Vector3> PartBurst;
    /// <summary>The last part has gone: the whole body burst.</summary>
    public event Action<Vector3> FullyBurst;

    /// <summary>The ragdoll has no part left (a whole-body burst happened).</summary>
    [JsonIgnore] public bool IsFullyBurst { get; private set; }
    /// <summary>Pieces of this gameobject still in the scene.</summary>
    [JsonIgnore] public int PieceCount => _pieces.Count;
    /// <summary>The pieces are computed and a burst needs no waiting.</summary>
    [JsonIgnore] public bool IsReady => _entry is { Ready: true };

    private BasicEntity _owner;
    private DismemberCache.Entry _entry;
    private Ragdoll _hooked;
    private bool _warned;
    private bool _fallQueued;
    private readonly List<DebrisPieces.Piece> _pieces = new();
    private readonly List<MaterialEffect> _partMaterials = new();
    private MaterialEffect _interior;
    private GraphicsDevice _device;
    private readonly HashSet<string> _collapsed = new();
    private bool _hidOwner;
    private readonly Random _random = new();

    // A whole-body burst in progress: parts due at their time (seconds since it started).
    private readonly List<(float Time, int Part, bool Blood)> _chain = new();
    private float _chainClock;
    private Vector3 _chainPoint;

    public override void OnStart(BasicEntity owner)
    {
        OnStop();
        if (owner == null) return;
        _owner = owner;
    }

    public override void OnStop()
    {
        DebrisPieces.RemoveAll(_pieces);
        _chain.Clear();
        _fallQueued = false;
        if (_hooked != null) { _hooked.Contact = null; _hooked.Pending = null; }
        _hooked = null;
        if (_owner != null)
        {
            bool changed = false;
            foreach (string bone in _collapsed) changed |= _owner.CollapsedBones.Remove(bone);
            if (changed) _owner.CollapsedBonesVersion++;
            if (_hidOwner)
            {
                _owner.WorldTransform.Hidden = false;
                _owner.WorldTransform.HasChanged = true;
            }
        }
        _collapsed.Clear();
        _hidOwner = false;
        IsFullyBurst = false;
        _interior?.Dispose();
        _interior = null;
        _partMaterials.Clear();
        _entry?.Release();
        _entry = null;
        _warned = false;
    }

    public override void OnUpdate(BasicEntity owner, GameTime time)
    {
        if (owner == null) return;
        if (owner != _owner)
        {
            OnStop();
            _owner = owner;
        }
        float dt = (float)time.ElapsedGameTime.TotalSeconds;
        if (_pieces.Count > 0)
        {
            DebrisPieces.BeginFrame(_pieces);
            DebrisPieces.Step(_pieces, dt, ClampedDebrisLifetime);
        }

        RagdollComponent component = owner.GetComponent<RagdollComponent>();
        Ragdoll ragdoll = component?.Ragdoll;
        if (component == null)
        {
            if (!_warned) EditorBridge.Log($"Dismemberment: '{owner.Name}' needs a Ragdoll component.");
            _warned = true;
            return;
        }
        if (ragdoll == null) return;
        if (!ReferenceEquals(ragdoll, _hooked))
        {
            if (_hooked != null) { _hooked.Contact = null; _hooked.Pending = null; }
            _hooked = ragdoll;
            ragdoll.Contact = OnContact;
        }
        if (_entry == null) Prepare(ragdoll);
        else _entry.UploadSome(_device, 6);

        if (_chain.Count > 0) RunChain(dt, ragdoll);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  API
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>The ragdoll part still exists (it was not burst).</summary>
    public bool HasPart(int part) => _owner?.GetComponent<RagdollComponent>()?.Ragdoll is { } ragdoll && ragdoll.IsPartAlive(part);

    /// <summary>Which end of the body a part belongs to, from its joint kind and where it sits (left or right of the body).</summary>
    public BodyRegion RegionOf(int part)
    {
        Ragdoll ragdoll = _owner?.GetComponent<RagdollComponent>()?.Ragdoll;
        return ragdoll == null ? BodyRegion.Other : RegionOf(ragdoll.Rig, part);
    }

    /// <summary>The region of a part of <paramref name="rig"/>.</summary>
    public static BodyRegion RegionOf(RagdollRig rig, int part)
    {
        if (rig == null || part < 0 || part >= rig.Parts.Length) return BodyRegion.Other;
        RagdollRig.Part p = rig.Parts[part];
        string bone = rig.Skeleton.BoneNames[p.Bone] ?? "";
        if (part == 0) return BodyRegion.Torso;
        switch (p.Joint)
        {
            case RagdollJointKind.Neck:
                return bone.Contains("neck", StringComparison.OrdinalIgnoreCase) ? BodyRegion.Torso : BodyRegion.Head;
            case RagdollJointKind.Spine:
            case RagdollJointKind.Clavicle:
                return BodyRegion.Torso;
            case RagdollJointKind.UpperArm:
            case RagdollJointKind.Elbow:
            case RagdollJointKind.Hand:
                return Left(rig, part) ? BodyRegion.LeftArm : BodyRegion.RightArm;
            case RagdollJointKind.Thigh:
            case RagdollJointKind.Knee:
            case RagdollJointKind.Foot:
                return Left(rig, part) ? BodyRegion.LeftLeg : BodyRegion.RightLeg;
            default:
                return BodyRegion.Other;
        }
    }

    private static bool Left(RagdollRig rig, int part)
    {
        Vector3 here = rig.BindModel[rig.Parts[part].Bone].Translation;
        Vector3 root = rig.BindModel[rig.Parts[0].Bone].Translation;
        return Vector3.Dot(here - root, rig.Left) > 0;
    }

    /// <summary>
    /// Bursts a part and every part under it: the bones shrink away, the bodies leave the ragdoll and the pieces fly out
    /// from <paramref name="point"/>, leaning along <paramref name="direction"/>. <paramref name="force"/> is the
    /// speed in m/s (negative = <see cref="BreakForce"/>). False when the part is gone or the ragdoll isn't built yet.
    /// </summary>
    public bool BurstPart(int part, Vector3 point, Vector3 direction, float force = -1) =>
        BurstNow(part, point, direction, force, withDescendants: true, blood: 1f);

    /// <summary>Bursts the part a <see cref="RaycastHit"/> from <c>RaycastBodyParts</c> landed on.</summary>
    public bool BurstPart(RaycastHit hit, Vector3 direction, float force = -1) =>
        hit.RagdollPart.HasValue && BurstPart(hit.RagdollPart.Value, hit.Point, direction, force);

    /// <summary>Bursts every part, nearest to <paramref name="point"/> first, over <see cref="ChainTime"/>.</summary>
    public void BurstAll(Vector3 point, float force = -1)
    {
        Ragdoll ragdoll = _owner?.GetComponent<RagdollComponent>()?.Ragdoll;
        if (ragdoll == null || IsFullyBurst || _chain.Count > 0) return;
        _chainForce = force;
        _chainPoint = point;
        _chainClock = 0;
        var alive = new List<(float Distance, int Part)>();
        for (int p = 0; p < ragdoll.PartCount; p++)
            if (ragdoll.IsPartAlive(p)) alive.Add((Vector3.Distance(ragdoll.PartPosition(p), point), p));
        if (alive.Count == 0) return;
        alive.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        // The root part holds the pose of the rest, so it goes last.
        int rootAt = alive.FindIndex(a => a.Part == 0);
        if (rootAt >= 0 && rootAt != alive.Count - 1)
        {
            var root = alive[rootAt];
            alive.RemoveAt(rootAt);
            alive.Add(root);
        }

        // Blood: five bursts at most (head, torso, arms, legs, the impact), each at half the amount.
        var bloodParts = new HashSet<int>();
        var seen = new HashSet<BodyRegion>();
        foreach ((float _, int part) in alive)
        {
            BodyRegion region = RegionOf(ragdoll.Rig, part);
            BodyRegion key = region switch { BodyRegion.LeftArm or BodyRegion.RightArm => BodyRegion.LeftArm,
                BodyRegion.LeftLeg or BodyRegion.RightLeg => BodyRegion.LeftLeg, _ => region };
            if (region != BodyRegion.Other && seen.Add(key)) bloodParts.Add(part);
        }
        float chain = ClampedChainTime;
        for (int i = 0; i < alive.Count; i++)
        {
            float t = alive.Count > 1 ? chain * i / (alive.Count - 1) : 0;
            _chain.Add((t, alive[i].Part, bloodParts.Contains(alive[i].Part)));
        }
        RunChain(0, ragdoll);
    }

    private float _chainForce = -1;

    private void RunChain(float dt, Ragdoll ragdoll)
    {
        _chainClock += dt;
        for (int i = 0; i < _chain.Count;)
        {
            var (time, part, blood) = _chain[i];
            if (time > _chainClock) { i++; continue; }
            _chain.RemoveAt(i);
            if (ragdoll.IsPartAlive(part))
                BurstNow(part, _chainPoint, Vector3.Zero, _chainForce, withDescendants: false, blood: blood ? 0.5f : 0f);
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  FALLS
    ////////////////////////////////////////////////////////////////////////////////

    // A limp body hitting something immovable, facing up, fast enough, after really falling: bursts completely.
    // The burst waits until the step's contacts have been read (Ragdoll.Pending).
    private void OnContact(int part, PhysicsContact contact, BasicEntity other, float otherMass)
    {
        float limit = ClampedFallBurstSpeed;
        Ragdoll ragdoll = _hooked;
        if (!(limit > 0) || IsFullyBurst || _fallQueued || ragdoll == null || !ragdoll.IsActive) return;
        if (otherMass > 0 || contact.IsTrigger || contact.Normal.Z < 0.5f || contact.ImpactSpeed < limit) return;
        // The root must have been falling too: a whipping hand or a body punched into a wall doesn't count.
        if (ragdoll.RootFallSpeed < 0.7f * limit) return;
        _fallQueued = true;
        Vector3 point = contact.Point;
        ragdoll.Pending = () =>
        {
            _fallQueued = false;
            BurstAll(point);
        };
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  BURSTING
    ////////////////////////////////////////////////////////////////////////////////

    private void Prepare(Ragdoll ragdoll)
    {
        if (_owner.Model == null) return;
        _device = FindDevice(_owner.Model);
        _entry = DismemberCache.Acquire(_owner.Model, ragdoll.Rig, _owner.Scale, ClampedPiecesPerPart);
        _partMaterials.Clear();
        int index = 0;
        foreach (ModelMesh mesh in _owner.Model.Meshes)
            foreach (ModelMeshPart part in mesh.MeshParts)
                _partMaterials.Add(_owner.PartMaterial(part, index++));
    }

    private bool BurstNow(int part, Vector3 point, Vector3 direction, float force, bool withDescendants, float blood)
    {
        if (_owner == null) return false;
        RagdollComponent component = _owner.GetComponent<RagdollComponent>();
        Ragdoll ragdoll = component?.Ragdoll;
        if (ragdoll == null || !ragdoll.IsPartAlive(part)) return false;
        if (_entry == null) Prepare(ragdoll);
        if (force < 0 || !float.IsFinite(force)) force = ClampedBreakForce;

        // Where each part is, before its body goes.
        List<int> set = new();
        if (withDescendants)
        {
            for (int p = 0; p < ragdoll.PartCount; p++)
            {
                int walk = p;
                while (walk >= 0 && walk != part) walk = ragdoll.Rig.Parts[walk].Parent;
                if (walk == part && ragdoll.IsPartAlive(p)) set.Add(p);
            }
        }
        else set.Add(part);

        Matrix[] model = ragdoll.IsActive ? ragdoll.BoneModel : ragdoll.DrivePose;
        Matrix world = Matrix.CreateScale(_owner.Scale) * _owner.RotationMatrix * Matrix.CreateTranslation(_owner.Position);
        var captured = new List<(int Part, Matrix Transform, Vector3 Linear, Vector3 Angular, Vector3 Centre, float Mass)>();
        foreach (int p in set)
        {
            int bone = ragdoll.Rig.Parts[p].Bone;
            Matrix transform = ragdoll.Rig.Skeleton.InverseBindPose[bone] * model[bone] * world;
            captured.Add((p, transform, ragdoll.PartVelocity(p), ragdoll.PartAngularVelocity(p), ragdoll.PartPosition(p), ragdoll.PartMass(p)));
        }
        Vector3 hitPoint = float.IsFinite(point.X + point.Y + point.Z) ? point : captured[0].Centre;
        Vector3 along = direction.LengthSquared() > 1e-8f ? Vector3.Normalize(direction) : Vector3.Zero;
        BodyRegion region = RegionOf(ragdoll.Rig, part);
        string boneName = ragdoll.Rig.Skeleton.BoneNames[ragdoll.Rig.Parts[part].Bone];

        // The skin: the bone and everything under it shrinks to its joint.
        if (_owner.CollapsedBones.Add(boneName))
        {
            _collapsed.Add(boneName);
            _owner.CollapsedBonesVersion++;
        }
        IReadOnlyList<int> removed = component.RemovePart(part, withDescendants, allowRoot: !withDescendants || part == 0);
        if (removed.Count == 0) return false;

        if (_entry != null) _entry.WaitReady();
        foreach (var c in captured)
            SpawnPieces(c.Part, c.Transform, c.Linear, c.Angular, c.Centre, c.Mass, hitPoint, along, force, ragdoll);

        if (blood > 0 && Effect != BreakEffect.None)
        {
            Vector3 centre = Vector3.Zero;
            foreach (var c in captured) centre += c.Centre;
            centre /= captured.Count;
            float size = captured.Count > 1 ? 0.5f : 0.3f;
            GameFlow.SceneLogic?.BreakBursts.Burst(Effect, centre, along, size, EffectColor, ClampedEffectAmount * blood,
                captured[0].Linear, _owner.PhysicsScene ?? ScenePhysics.Current);
        }

        try { PartBurst?.Invoke(region, hitPoint); }
        catch (Exception ex) { EditorBridge.Log($"Dismemberment '{_owner.Name}': a PartBurst handler threw: {ex.Message}"); }

        if (ragdoll.IsEmpty && !IsFullyBurst)
        {
            IsFullyBurst = true;
            if (!_owner.WorldTransform.Hidden)
            {
                _owner.WorldTransform.Hidden = true;
                _owner.WorldTransform.HasChanged = true;
                _hidOwner = true;
            }
            try { FullyBurst?.Invoke(hitPoint); }
            catch (Exception ex) { EditorBridge.Log($"Dismemberment '{_owner.Name}': a FullyBurst handler threw: {ex.Message}"); }
        }
        return true;
    }

    private void SpawnPieces(int part, Matrix transform, Vector3 linear, Vector3 angular, Vector3 partCentre, float partMass,
        Vector3 hitPoint, Vector3 along, float force, Ragdoll ragdoll)
    {
        List<FracturePiece> pieces = _entry?.PiecesOf(part);
        if (pieces == null || pieces.Count == 0) return;
        ScenePhysics scene = _owner.PhysicsScene ?? ScenePhysics.Current;
        if (scene == null) return;
        PhysicsSystem physics = scene.System;
        var library = GameFlow.SceneLogic?.MeshMaterialLibrary;

        transform.Decompose(out _, out Quaternion rotation, out Vector3 translation);
        rotation.Normalize();
        float totalVolume = 0;
        foreach (FracturePiece p in pieces) totalVolume += p.Volume;
        totalVolume = Math.Max(totalVolume, 1e-9f);
        float size = MathF.Cbrt(totalVolume);

        for (int i = 0; i < pieces.Count; i++)
        {
            FracturePiece source = pieces[i];
            Vector3 position = Vector3.Transform(source.Center, rotation) + translation;
            Vector3 away = position - hitPoint;
            float distance = away.Length();
            away = distance > 1e-4f ? away / distance : RandomUnit();
            float near = 1f / (1f + distance / Math.Max(size, 0.02f));
            Vector3 v = linear + Vector3.Cross(angular, position - partCentre)
                + away * force * (0.5f + near) * GlassFracture.Range(_random, 0.6f, 1.15f)
                + along * force * 0.4f * GlassFracture.Range(_random, 0.3f, 1f);
            Vector3 w = angular + RandomUnit() * force * GlassFracture.Range(_random, 1.5f, 4f);
            float mass = Math.Max(partMass * source.Volume / totalVolume, 0.02f);

            BodyHandle body;
            Vector3 localCenter;
            try { body = physics.AddDynamicConvex(FractureShatter.ColliderPoints(source.Mesh, source.Center), position, rotation, mass, out localCenter); }
            catch (Exception ex)
            {
                EditorBridge.Log($"Dismemberment '{_owner.Name}': couldn't create a piece body: {ex.Message}");
                continue;
            }
            physics.SetCollisionGroup(body, _owner.CollisionGroup);
            if (v.LengthSquared() > DebrisPieces.MaxPieceSpeed * DebrisPieces.MaxPieceSpeed)
                v = Vector3.Normalize(v) * DebrisPieces.MaxPieceSpeed;
            physics.SetBodyVelocity(body, v, w);

            var piece = new DebrisPieces.Piece { Physics = physics, Library = library, Body = body, LocalCenter = localCenter, OwnsBuffers = false };
            foreach (FractureVertex vertex in source.Mesh.Vertices)
                piece.Radius = Math.Max(piece.Radius, (vertex.Position - source.Center).Length());
            if (_device != null && library != null && _entry != null)
            {
                piece.Transform = new TransformMatrix(DebrisPieces.World(piece, 1), _owner.Id) { Scale = Vector3.One, HasChanged = true };
                piece.Transform.InverseWorld = Matrix.Invert(piece.Transform.World);
                foreach (var g in _entry.GeometryOf(_device, part, i, source))
                {
                    MaterialEffect material = g.Group == MeshFracture.InteriorGroup ? InteriorMaterial() : MaterialOf(g.Group);
                    if (material == null) continue;
                    piece.Parts.Add((g.Part, g.Vertices, g.Indices));
                    library.Register(material, g.Part, piece.Transform, new BoundingSphere(Vector3.Zero, piece.Radius));
                }
            }
            DebrisPieces.Add(piece, _pieces);
        }
    }

    private MaterialEffect MaterialOf(int group)
    {
        if (group >= 0 && group < _partMaterials.Count && _partMaterials[group] != null) return _partMaterials[group];
        return _owner.DrawMaterial;
    }

    private MaterialEffect InteriorMaterial()
    {
        if (_interior != null) return _interior;
        _interior = new MaterialEffect(Shaders.DeferredClear);
        _interior.Initialize(InteriorColor, 0.55f, 0);
        return _interior;
    }

    private Vector3 RandomUnit()
    {
        float z = GlassFracture.Range(_random, -1, 1), a = GlassFracture.Range(_random, 0, MathHelper.TwoPi), r = MathF.Sqrt(1 - z * z);
        return new Vector3(r * MathF.Cos(a), r * MathF.Sin(a), z);
    }

    private static GraphicsDevice FindDevice(Model model)
    {
        foreach (ModelMesh mesh in model.Meshes)
            foreach (ModelMeshPart part in mesh.MeshParts)
                if (part.VertexBuffer != null) return part.VertexBuffer.GraphicsDevice;
        return null;
    }
}

/// <summary>
/// The pieces of every body part of a model, computed once per model, skeleton type, scale and piece count and shared
/// by all characters that use it (seven identical enemies fracture once). It also keeps their GPU buffers, so a burst
/// uploads nothing new; the buffers are freed when the last user stops.
/// </summary>
internal static class DismemberCache
{
    internal sealed class Entry
    {
        private readonly (Model, RagdollSkeletonType, Vector3, int) _key;
        private int _users;
        private Task<List<FracturePiece>[]> _task;
        private readonly Dictionary<(int, int), List<(int Group, ModelMeshPart Part, VertexBuffer Vertices, IndexBuffer Indices)>> _geometry = new();
        private int _uploadPart, _uploadPiece;

        public Entry((Model, RagdollSkeletonType, Vector3, int) key) => _key = key;

        public bool Ready => _task is { IsCompleted: true };

        public void Start(RagdollRig rig, Vector3 scale, int count, Model model)
        {
            BodyPartSource source = BodyPartMesh.Read(model, scale);
            if (source == null)
            {
                _task = Task.FromResult(new List<FracturePiece>[rig.Parts.Length]);
                return;
            }
            int seed = 12345;
            _task = Task.Run(() =>
            {
                try
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    FractureMesh[] parts = BodyPartMesh.Split(source, rig, out int capped);
                    List<FracturePiece>[] pieces = BodyPartMesh.Fracture(parts, count, seed);
                    int total = 0;
                    foreach (List<FracturePiece> list in pieces) total += list?.Count ?? 0;
                    EditorBridge.Log($"Dismemberment: {rig.Parts.Length} parts, {capped} cuts closed, {total} pieces in {watch.ElapsedMilliseconds} ms");
                    return pieces;
                }
                catch (Exception ex)
                {
                    EditorBridge.Log($"Dismemberment: cutting the model failed: {ex.Message}");
                    return new List<FracturePiece>[rig.Parts.Length];
                }
            });
        }

        public void WaitReady()
        {
            try { _task?.Wait(); }
            catch (Exception) { /* logged by the task */ }
        }

        public List<FracturePiece> PiecesOf(int part)
        {
            if (_task == null || !_task.IsCompleted) WaitReady();
            List<FracturePiece>[] all = _task is { IsCompletedSuccessfully: true } ? _task.Result : null;
            return all != null && part >= 0 && part < all.Length ? all[part] : null;
        }

        public IEnumerable<(int Group, ModelMeshPart Part, VertexBuffer Vertices, IndexBuffer Indices)> GeometryOf(
            GraphicsDevice device, int part, int index, FracturePiece source)
        {
            lock (_geometry)
            {
                if (_geometry.TryGetValue((part, index), out var cached)) return cached;
                var list = new List<(int, ModelMeshPart, VertexBuffer, IndexBuffer)>();
                foreach (int group in new SortedSet<int>(source.Mesh.Groups))
                {
                    ModelMeshPart modelPart = FractureShatter.Upload(device, source.Mesh, group, source.Center, out VertexBuffer v, out IndexBuffer i);
                    if (modelPart != null) list.Add((group, modelPart, v, i));
                }
                _geometry[(part, index)] = list;
                return list;
            }
        }

        /// <summary>Uploads the geometry of a few more pieces (a few per frame, so the first burst finds it ready).</summary>
        public void UploadSome(GraphicsDevice device, int budget)
        {
            if (device == null || !Ready || !_task.IsCompletedSuccessfully) return;
            List<FracturePiece>[] all = _task.Result;
            while (budget > 0 && _uploadPart < all.Length)
            {
                List<FracturePiece> pieces = all[_uploadPart];
                if (pieces == null || _uploadPiece >= pieces.Count) { _uploadPart++; _uploadPiece = 0; continue; }
                GeometryOf(device, _uploadPart, _uploadPiece, pieces[_uploadPiece]);
                _uploadPiece++;
                budget--;
            }
        }

        public void Release()
        {
            lock (Entries)
            {
                if (--_users > 0) return;
                Entries.Remove(_key);
            }
            lock (_geometry)
            {
                foreach (var list in _geometry.Values)
                    foreach (var (_, _, vertices, indices) in list)
                    {
                        vertices.Dispose();
                        indices.Dispose();
                    }
                _geometry.Clear();
            }
        }

        internal void AddUser() => _users++;
    }

    private static readonly Dictionary<(Model, RagdollSkeletonType, Vector3, int), Entry> Entries = new();

    public static Entry Acquire(Model model, RagdollRig rig, Vector3 scale, int count)
    {
        var key = (model, rig.Type, scale, count);
        lock (Entries)
        {
            if (!Entries.TryGetValue(key, out Entry entry))
            {
                entry = new Entry(key);
                entry.Start(rig, scale, count, model);
                Entries[key] = entry;
            }
            entry.AddUser();
            return entry;
        }
    }
}
