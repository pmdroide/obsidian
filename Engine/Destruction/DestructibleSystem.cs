using System;
using System.Collections.Generic;
using System.Linq;
using BepuPhysics;
using Engine.Components;
using Engine.Editor;
using Engine.Entities;
using Engine.Logic;
using Engine.Particles;
using Engine.Physics;
using Engine.Recources;
using Engine.Renderer.Helper;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Destruction
{
    /// <summary>
    /// Keeps every <see cref="DestructibleComponent"/> of the active scene built, drawn and collidable (while editing
    /// too), and during Play owns what happens to them: damage, collapse, falling pieces and their impacts. Runs once
    /// per frame before the physics step, beside the voxel world (<see cref="MainSceneLogic.UpdatePhysics"/>).
    /// Stop makes every structure start over. Game thread only.
    /// </summary>
    public sealed class DestructibleSystem : IDisposable
    {
        /// <summary>Falling pieces and collider boxes the scene keeps before the smallest, oldest sleeping pieces fade.</summary>
        public const int MaxPieces = 64, MaxBoxes = 4000;
        private const float ImpactSpeed = 4f;
        private const float KeepNearPlayer = 3f;

        private readonly GraphicsDevice _graphics;
        private readonly MeshMaterialLibrary _library;
        private readonly ScenePhysics _physics;
        private readonly Func<BreakBursts> _bursts;
        private VoxelMaterialSet _materials;
        private readonly Dictionary<BasicEntity, DestructibleStructure> _structures = new();
        private readonly Dictionary<int, FallingPiece> _pieceByBody = new();
        private readonly List<Impact> _impacts = new();
        private readonly List<(DestructibleStructure Structure, FallingPiece Piece)> _repairs = new();
        private readonly Dictionary<(VoxelBlock, float), CubeGeometry> _cubes = new();
        private readonly Random _random = new(99);
        private Scene _scene;
        private bool _wasPlaying;
        private int _frame;

        private sealed class CubeGeometry
        {
            public VertexBuffer Vertices;
            public IndexBuffer Indices;
            public readonly List<(ModelMeshPart Part, VoxelSurface Surface)> Parts = new();
        }

        private struct Impact
        {
            public FallingPiece Piece;
            public Vector3 Point, Direction;
            public float Speed;
        }

        public DestructibleSystem(GraphicsDevice graphics, MeshMaterialLibrary library, ScenePhysics physics, Func<BreakBursts> bursts)
        {
            _graphics = graphics;
            _library = library;
            _physics = physics;
            _bursts = bursts;
            Effects = new DestructionEffects(this);
            if (_physics != null)
            {
                _physics.DestructionContact = OnContact;
                _physics.NavBlockers = CollectNavBlockers;
            }
        }

        /// <summary>Resting pieces at least 0.5 m tall: navigation treats their footprint as blocked.</summary>
        private void CollectNavBlockers(List<(Vector3 Min, Vector3 Max)> into)
        {
            foreach (FallingPiece piece in _pieceByBody.Values)
            {
                if (piece.IsDisposed || !piece.IsAsleep || piece.Extent < 0.5f) continue;
                Vector3 half = new Vector3(piece.Extent * 0.5f);
                into.Add((piece.Position - half, piece.Position + half));
            }
        }

        /// <summary>Shake, sounds and dust clouds of destruction (cosmetic only).</summary>
        public DestructionEffects Effects { get; }

        private float _lastRumble = -100f;

        internal GraphicsDevice Graphics => _graphics;
        internal MeshMaterialLibrary Library => _library;
        internal ScenePhysics Physics => _physics;
        internal VoxelMaterialSet Materials => _graphics == null ? null : _materials ??= new VoxelMaterialSet(_graphics);
        /// <summary>True during Play.</summary>
        public bool Playing { get; private set; }
        /// <summary>Raised when anything gives way: where (world) and the mass that falls, in kg (camera shake, sound).</summary>
        public event Action<Vector3, float> Collapsing;
        internal void RaiseCollapsing(DestructibleStructure structure, Vector3 point, float mass)
        {
            Collapsing?.Invoke(point, mass);
            float scale = structure.Component.ClampedEffectsScale;
            // A building sends many failures as it comes down: shake every time (the camera keeps the strongest),
            // rumble and the big cloud at most every 3 s.
            Effects.Shake(point, Math.Clamp(mass / 200000f, 0.2f, 1f), 2.5f, 40f, scale);
            Effects.Thump(point, Math.Clamp(mass / 400000f, 0.2f, 1f), scale);
            if (Effects.Now - _lastRumble < 3f) return;
            _lastRumble = Effects.Now;
            Effects.Sound(DestructionEffects.Rumble, point, 0.9f, scale, 80f);
            Vector3 baseCentre = new Vector3(point.X, point.Y, structure.Entity.Position.Z + 0.3f);
            Effects.Cloud(baseCentre, Math.Clamp(structure.Footprint * 0.25f, 0.8f, 3f), new Color(176, 170, 160), 2f, 9f, scale);
        }

        /// <summary>The built structure of a gameobject, or null.</summary>
        internal DestructibleStructure Find(BasicEntity entity) =>
            entity != null && _structures.TryGetValue(entity, out DestructibleStructure s) ? s : null;

        public IEnumerable<DestructibleComponent> Components => _structures.Values.Select(s => s.Component);
        /// <summary>Falling pieces alive in the scene.</summary>
        public int PieceCount => _pieceByBody.Count;
        /// <summary>Collider boxes of all falling pieces.</summary>
        public int PieceBoxCount => _pieceByBody.Values.Sum(p => p.BoxCount);
        /// <summary>Turns on the per-cell stress that the load view (F3) reads.</summary>
        public bool WantStress
        {
            get => _structures.Values.Any(s => s.WantStress);
            set { foreach (DestructibleStructure s in _structures.Values) s.WantStress = value; _wantStress = value; }
        }
        private bool _wantStress;

        ////////////////////////////////////////////////////////////////////////////////
        //  PER FRAME
        ////////////////////////////////////////////////////////////////////////////////

        public void Update(Scene scene, bool playing, float dt)
        {
            if (!ReferenceEquals(scene, _scene))
            {
                DisposeStructures();
                _scene = scene;
            }
            bool started = playing && !_wasPlaying;
            bool stopped = !playing && _wasPlaying;
            _wasPlaying = playing;
            Playing = playing;
            if (stopped)
            {
                _impacts.Clear();
                _repairs.Clear();
                foreach (DestructibleStructure s in _structures.Values) s.OnPlayStopped();
            }
            _frame++;
            Effects.Update(dt);
            if (scene != null)
                foreach (BasicEntity entity in scene.BasicEntities)
                {
                    if (entity.Components.Count == 0) continue;
                    var component = entity.GetComponent<DestructibleComponent>();
                    if (component == null || !component.Enabled || !entity.IsEnabled) continue;
                    if (!_structures.TryGetValue(entity, out DestructibleStructure structure))
                    {
                        structure = new DestructibleStructure(this, entity, component) { WantStress = _wantStress };
                        _structures[entity] = structure;
                    }
                    else if (!ReferenceEquals(structure.Component, component))
                    {
                        structure.Dispose();
                        structure = new DestructibleStructure(this, entity, component) { WantStress = _wantStress };
                        _structures[entity] = structure;
                    }
                    structure.Frame = _frame;
                }
            foreach (BasicEntity entity in _structures.Where(p => p.Value.Frame != _frame).Select(p => p.Key).ToList())
            {
                _structures[entity].Dispose();
                _structures.Remove(entity);
            }
            foreach (DestructibleStructure structure in _structures.Values) structure.Sync(playing, started, dt);
            if (playing)
            {
                ProcessRepairs();
                ProcessImpacts();
            }
        }

        public void Reset() => DisposeStructures();

        private void DisposeStructures()
        {
            foreach (DestructibleStructure s in _structures.Values) s.Dispose();
            _structures.Clear();
            _pieceByBody.Clear();
            _impacts.Clear();
            _repairs.Clear();
            Effects.Reset();
        }

        public void Dispose()
        {
            DisposeStructures();
            foreach (CubeGeometry cube in _cubes.Values)
            {
                cube.Vertices?.Dispose();
                cube.Indices?.Dispose();
            }
            _cubes.Clear();
            _materials?.Dispose();
            _materials = null;
            if (_physics != null && _physics.DestructionContact == (Action<PhysicsContact, BasicEntity, BasicEntity>)OnContact) _physics.DestructionContact = null;
            if (_physics != null) _physics.NavBlockers = null;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  DAMAGE FROM OUTSIDE
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Damages every structure (and fallen piece) within <paramref name="radius"/> of a point. Returns voxels removed.</summary>
        public int DamageAll(Vector3 point, float radius, float power, Vector3 direction)
        {
            int removed = 0;
            foreach (DestructibleStructure s in _structures.Values.ToList()) removed += s.Damage(point, radius, power, direction).Removed;
            return removed;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  PIECES
        ////////////////////////////////////////////////////////////////////////////////

        internal void RegisterPiece(FallingPiece piece) => _pieceByBody[piece.Body.Value] = piece;
        internal void UnregisterPiece(FallingPiece piece) => _pieceByBody.Remove(piece.Body.Value);
        internal void QueuePieceRepair(DestructibleStructure structure, FallingPiece piece)
        {
            foreach (var (s, p) in _repairs)
                if (p == piece) return;
            _repairs.Add((structure, piece));
        }

        private void OnContact(PhysicsContact contact, BasicEntity a, BasicEntity b)
        {
            if (!Playing || contact.IsTrigger || contact.ImpactSpeed < ImpactSpeed || _pieceByBody.Count == 0) return;
            FallingPiece piece = null;
            bool pieceIsA = false;
            if (contact.BodyA != null && _pieceByBody.TryGetValue(contact.BodyA.Value.Value, out piece)) pieceIsA = true;
            else if (contact.BodyB != null) _pieceByBody.TryGetValue(contact.BodyB.Value.Value, out piece);
            if (piece == null) return;
            // The contact normal points from B towards A: into the other thing, seen from the piece.
            Vector3 direction = pieceIsA ? -contact.Normal : contact.Normal;
            for (int i = 0; i < _impacts.Count; i++)
                if (_impacts[i].Piece == piece)
                {
                    if (_impacts[i].Speed < contact.ImpactSpeed)
                        _impacts[i] = new Impact { Piece = piece, Point = contact.Point, Direction = direction, Speed = contact.ImpactSpeed };
                    return;
                }
            _impacts.Add(new Impact { Piece = piece, Point = contact.Point, Direction = direction, Speed = contact.ImpactSpeed });
        }

        // Breaking on impact: both sides are damaged at the contact, with radius and power from the impact energy.
        private void ProcessImpacts()
        {
            if (_impacts.Count == 0) return;
            var impacts = _impacts.ToArray();
            _impacts.Clear();
            foreach (Impact impact in impacts.OrderByDescending(i => i.Speed).Take(6))
            {
                FallingPiece piece = impact.Piece;
                if (piece.IsDisposed) continue;
                float energy = 0.5f * piece.Mass * impact.Speed * impact.Speed;
                float radius = Math.Clamp(0.25f * MathF.Cbrt(energy / 1000f), 0.2f, 1.5f);
                float power = Math.Clamp(impact.Speed * 0.8f, 1f, 10f);
                DamageAll(impact.Point, radius, power, impact.Direction);
                LandingEffects(piece, impact, energy);
                if (!piece.IsDisposed && piece.Extent > 1.5f && piece.Splits < 2) Split(piece, impact.Point);
            }
        }

        // A big piece landing: a thump, a short shake, a cloud, and loose props nearby hop.
        private void LandingEffects(FallingPiece piece, Impact impact, float energy)
        {
            if (energy < 3000f || piece.IsDisposed) return;
            DestructibleStructure owner = _structures.Values.FirstOrDefault(s => s.Pieces.Contains(piece));
            float scale = owner?.Component.ClampedEffectsScale ?? 1f;
            if (scale <= 0f) return;
            float mass = piece.Mass;
            Effects.Shake(impact.Point, Math.Clamp(mass / 50000f, 0.1f, 0.6f), 0.4f, 15f, scale);
            Effects.Sound(DestructionEffects.Thud, impact.Point, Math.Clamp(mass / 3000f, 0.3f, 1f), scale, 60f,
                Math.Clamp(1.25f - mass / 20000f, 0.6f, 1.2f));
            Effects.Cloud(impact.Point, Math.Clamp(piece.Extent * 0.3f, 0.5f, 2f), new Color(170, 165, 156), 1f, 5f, scale);
            if (_scene == null || _physics == null) return;
            foreach (BasicEntity e in _scene.BasicEntities)
            {
                if (e.DynamicBody == null || !e.IsEnabled) continue;
                float d = Vector3.Distance(e.Position, impact.Point);
                if (d > 6f) continue;
                float hop = Math.Min(1.5f, 2.5f * (1f - d / 6f) * scale);
                if (hop > 0.05f) _physics.ApplyImpulse(e, Vector3.UnitZ * e.Mass * hop);
            }
        }

        private void ProcessRepairs()
        {
            if (_repairs.Count == 0) return;
            var repairs = _repairs.ToArray();
            _repairs.Clear();
            foreach (var (structure, piece) in repairs)
                if (!piece.IsDisposed) Repair(structure, piece);
        }

        // A piece lost voxels: remesh it, and cut it into the connected parts that are left (each its own piece).
        private void Repair(DestructibleStructure structure, FallingPiece piece)
        {
            piece.Capture(out Vector3 origin, out Quaternion rotation, out Vector3 linear, out Vector3 angular);
            VoxelGrid grid = piece.Grid;
            byte[] cells = grid.CopyCells();
            AnalysisResult parts = StructureAnalysis.Analyze(cells, grid.SizeX, grid.SizeY, grid.SizeZ, grid.VoxelSize, false, false, 1, false);
            int splits = piece.Splits;
            structure.RemovePiece(piece);
            foreach (int[] part in parts.Loose)
            {
                if (part.Length < 8)
                {
                    Vector3 where = origin + Vector3.Transform(CellCentre(part[part.Length / 2], grid), rotation);
                    foreach (int index in part.Take(2))
                    {
                        VoxelBlock block = (VoxelBlock)cells[index];
                        DebrisPieces.Piece debris = SpawnCube(origin + Vector3.Transform(CellCentre(index, grid), rotation), block, grid.VoxelSize,
                            linear + RandomUnit() * 2, structure.Entity.Id);
                        if (debris != null) structure.AddDebris(debris);
                    }
                    Dust(where, Vector3.Zero, 0.3f, VoxelBlocks.SwatchColor((VoxelBlock)cells[part[0]]), 0.5f);
                    continue;
                }
                PieceData data = PieceData.Prepare(cells, grid.SizeX, grid.SizeY, grid.SizeZ, grid.VoxelSize, part);
                Vector3 pieceOrigin = origin + Vector3.Transform(new Vector3(data.MinX, data.MinY, data.MinZ) * grid.VoxelSize, rotation);
                FallingPiece created = structure.CreatePiece(data, pieceOrigin, rotation, linear, angular);
                if (created != null) created.Splits = splits;
            }
        }

        // A large piece that lands hard breaks into 3-8 parts: every voxel goes to the nearest of a few random points.
        private void Split(FallingPiece piece, Vector3 impactPoint)
        {
            DestructibleStructure structure = _structures.Values.FirstOrDefault(s => s.Pieces.Contains(piece));
            if (structure == null) return;
            piece.Capture(out Vector3 origin, out Quaternion rotation, out Vector3 linear, out Vector3 angular);
            VoxelGrid grid = piece.Grid;
            byte[] cells = grid.CopyCells();
            int parts = _random.Next(3, 9);
            var seeds = new List<int>();
            var solid = new List<int>();
            for (int i = 0; i < cells.Length; i++)
                if (cells[i] != 0) solid.Add(i);
            if (solid.Count < parts * 8) return;
            for (int k = 0; k < parts; k++) seeds.Add(solid[_random.Next(solid.Count)]);
            var groups = new List<int>[parts];
            for (int k = 0; k < parts; k++) groups[k] = new List<int>();
            int sx = grid.SizeX, sy = grid.SizeY, layer = sx * sy;
            Vector3 SeedPos(int index) => new(index % sx, index / sx % sy, index / layer);
            var seedPos = seeds.Select(SeedPos).ToArray();
            foreach (int index in solid)
            {
                Vector3 p = SeedPos(index);
                int best = 0;
                float bestD = float.MaxValue;
                for (int k = 0; k < parts; k++)
                {
                    float d = Vector3.DistanceSquared(p, seedPos[k]);
                    if (d < bestD) { bestD = d; best = k; }
                }
                groups[best].Add(index);
            }
            int splits = piece.Splits + 1;
            structure.RemovePiece(piece);
            Vector3 centre = origin + Vector3.Transform(grid.Extent * 0.5f, rotation);
            foreach (List<int> group in groups)
            {
                if (group.Count < 8) continue;
                PieceData data = PieceData.Prepare(cells, sx, sy, grid.SizeZ, grid.VoxelSize, group.ToArray());
                Vector3 pieceOrigin = origin + Vector3.Transform(new Vector3(data.MinX, data.MinY, data.MinZ) * grid.VoxelSize, rotation);
                Vector3 outward = pieceOrigin + Vector3.Transform(new Vector3(data.SizeX, data.SizeY, data.SizeZ) * grid.VoxelSize * 0.5f, rotation) - centre;
                if (outward.LengthSquared() > 1e-6f) outward = Vector3.Normalize(outward);
                FallingPiece created = structure.CreatePiece(data, pieceOrigin, rotation, linear + outward * 1.5f, angular);
                if (created != null) created.Splits = splits;
            }
            Dust(impactPoint, Vector3.Zero, 0.8f, VoxelBlocks.SwatchColor((VoxelBlock)cells[solid[0]]), 1f);
        }

        private static Vector3 CellCentre(int index, VoxelGrid grid)
        {
            int sx = grid.SizeX, sy = grid.SizeY;
            return grid.CellCenter(index % sx, index / sx % sy, index / (sx * sy));
        }

        private Vector3 RandomUnit()
        {
            double z = _random.NextDouble() * 2 - 1, a = _random.NextDouble() * Math.PI * 2, r = Math.Sqrt(1 - z * z);
            return new Vector3((float)(r * Math.Cos(a)), (float)(r * Math.Sin(a)), (float)z);
        }

        /// <summary>Over the scene limits the smallest, oldest sleeping pieces fade away, never one near the player.</summary>
        internal void TrimPieces()
        {
            Vector3? player = _scene?.MainCamera?.Position;
            while (_pieceByBody.Count > MaxPieces || PieceBoxCount > MaxBoxes)
            {
                FallingPiece victim = _pieceByBody.Values
                    .Where(p => p.IsAsleep && p.StillTime > 1f && (player == null || Vector3.Distance(p.Position, player.Value) > KeepNearPlayer))
                    .OrderBy(p => p.Grid.SolidCount()).ThenByDescending(p => p.Age).FirstOrDefault();
                if (victim == null) return;
                DestructibleStructure owner = _structures.Values.FirstOrDefault(s => s.Pieces.Contains(victim));
                Dust(victim.Position, Vector3.Zero, 0.5f, new Color(170, 166, 158), 0.6f);
                if (owner != null) owner.RemovePiece(victim);
                else victim.Dispose();
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  DUST AND DEBRIS
        ////////////////////////////////////////////////////////////////////////////////

        internal void Dust(Vector3 point, Vector3 direction, float size, Color color, float amount)
        {
            if (!(amount > 0)) return;
            _bursts?.Invoke()?.Burst(BreakEffect.Dust, point, direction, size, color, amount, default, _physics);
        }

        // A small box of the block's material that flies out of a hole. The mesh is shared by every cube of one block.
        internal DebrisPieces.Piece SpawnCube(Vector3 position, VoxelBlock block, float voxelSize, Vector3 velocity, int ownerId)
        {
            float size = Math.Max(voxelSize * 0.9f, 0.08f);
            PhysicsSystem physics = _physics.Physics;
            BodyHandle body;
            try { body = physics.AddDynamicBox(position, size, size, size, Math.Max(StructureMaterials.Of(block).VoxelMass(voxelSize), 1f)); }
            catch (Exception ex)
            {
                EditorBridge.Log($"Destructible: couldn't create a debris cube: {ex.Message}");
                return null;
            }
            if (velocity.LengthSquared() > DebrisPieces.MaxPieceSpeed * DebrisPieces.MaxPieceSpeed)
                velocity = Vector3.Normalize(velocity) * DebrisPieces.MaxPieceSpeed;
            physics.SetBodyVelocity(body, velocity, RandomUnit() * 6f);
            var piece = new DebrisPieces.Piece { Physics = physics, Library = _library, Body = body, LocalCenter = Vector3.Zero, OwnsBuffers = false, Radius = size };
            if (_graphics != null && _library != null && Materials != null)
            {
                CubeGeometry cube = CubeOf(block, voxelSize);
                piece.Transform = new TransformMatrix(DebrisPieces.World(piece, 1), ownerId) { Scale = Vector3.One, HasChanged = true };
                piece.Transform.InverseWorld = Matrix.Invert(piece.Transform.World);
                foreach (var (part, surface) in cube.Parts)
                {
                    piece.Parts.Add((part, cube.Vertices, cube.Indices));
                    _library.Register(Materials.Materials[(int)surface], part, piece.Transform, new BoundingSphere(Vector3.Zero, size));
                }
            }
            return piece;
        }

        private CubeGeometry CubeOf(VoxelBlock block, float voxelSize)
        {
            float size = Math.Max(voxelSize * 0.9f, 0.08f);
            var key = (block, size);
            if (_cubes.TryGetValue(key, out CubeGeometry cube)) return cube;
            // One voxel of this block, sized and centred on its own origin.
            var source = new VoxelGrid.BytesSource(new[] { (byte)block }, 1, 1, 1, size);
            VoxelChunkMesh mesh = VoxelMesher.Build(source, 0, GridVisual.Options);
            for (int i = 0; i < mesh.Vertices.Length; i++) mesh.Vertices[i].Position -= new Vector3(size * 0.5f);
            cube = new CubeGeometry
            {
                Vertices = new VertexBuffer(_graphics, VoxelVertex.Declaration, mesh.Vertices.Length, BufferUsage.WriteOnly),
                Indices = new IndexBuffer(_graphics, IndexElementSize.ThirtyTwoBits, mesh.Indices.Length, BufferUsage.WriteOnly),
            };
            cube.Vertices.SetData(mesh.Vertices);
            cube.Indices.SetData(mesh.Indices);
            foreach (VoxelMeshPart part in mesh.Parts)
            {
#pragma warning disable CS0618
                var meshPart = new ModelMeshPart
#pragma warning restore CS0618
                {
                    VertexBuffer = cube.Vertices,
                    IndexBuffer = cube.Indices,
                    NumVertices = mesh.Vertices.Length,
                    StartIndex = part.StartIndex,
                    PrimitiveCount = part.PrimitiveCount,
                };
                cube.Parts.Add((meshPart, part.Surface));
            }
            _cubes[key] = cube;
            return cube;
        }
    }
}
