using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using BepuPhysics;
using Engine.Components;
using Engine.Editor;
using Engine.Entities;
using Engine.Particles;
using Engine.Physics;
using Engine.Recources;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Destruction
{
    /// <summary>
    /// The built state of one <see cref="DestructibleComponent"/>: the standing grid with its mesh and chunk colliders,
    /// the falling pieces cut off from it, the loose debris, and the worker-thread analysis that decides what falls.
    /// Owned and driven by <see cref="DestructibleSystem"/>. Game thread only.
    /// </summary>
    internal sealed class DestructibleStructure : IDisposable
    {
        private const float AnalysisInterval = 0.1f;
        private const int MinPieceVoxels = 8;
        private const float DebrisLifetime = 6f;

        private sealed class PendingFailure
        {
            public LoadFailure Failure;
            public float Age, Delay, NextCreak;
        }

        private readonly DestructibleSystem _system;
        private readonly Random _random = new Random(1234);

        private string _buildKey;
        private byte[] _pristine;
        private int _sx, _sy, _sz;
        private float _vs;
        private VoxelGrid _grid;
        private GridVisual _visual;
        private StaticHandle?[] _colliders = Array.Empty<StaticHandle?>();
        private Vector3[] _centers = Array.Empty<Vector3>();
        private Vector3 _position;
        private Quaternion _rotation = Quaternion.Identity;
        private bool _hidModel;
        private bool _resetRequested;

        private readonly List<FallingPiece> _pieces = new();
        private readonly List<DebrisPieces.Piece> _debris = new();
        private Task<Prepared> _task;
        private bool _analysisDirty;
        private float _sinceAnalysis;
        private readonly Dictionary<(FailureKind, int), PendingFailure> _pending = new();
        private int _voxelCount;
        private int _countVersion = -1;

        public DestructibleStructure(DestructibleSystem system, BasicEntity entity, DestructibleComponent component)
        {
            _system = system;
            Entity = entity;
            Component = component;
        }

        public BasicEntity Entity { get; }
        public DestructibleComponent Component { get; }
        /// <summary>Frame stamp: structures not touched by the latest sync are disposed.</summary>
        public int Frame;
        public string Error { get; private set; }
        public float Integrity { get; private set; }
        public float Health => _initialVoxels > 0 ? Math.Min((float)VoxelCount / _initialVoxels, 1) : 0;
        private int _initialVoxels;
        private bool _toldTooWeak;
        public int PieceCount => _pieces.Count;
        public VoxelGrid Grid => _grid;
        public IReadOnlyList<FallingPiece> Pieces => _pieces;
        /// <summary>Last load check (kept for the F3 view); null until one ran with stress asked for.</summary>
        public AnalysisResult LastAnalysis { get; private set; }
        public bool WantStress { get; set; }
        public Matrix World => Matrix.CreateFromQuaternion(_rotation) * Matrix.CreateTranslation(_position);
        public float VoxelSize => _vs;
        /// <summary>Longest side of the standing grid in metres.</summary>
        public float Footprint => Math.Max(_sx, _sy) * _vs;

        public int VoxelCount
        {
            get
            {
                if (_grid == null) return 0;
                if (_countVersion != _grid.Version)
                {
                    _voxelCount = _grid.SolidCount();
                    _countVersion = _grid.Version;
                }
                return _voxelCount;
            }
        }

        private string SettingsKey()
        {
            DestructibleComponent c = Component;
            string scale = c.Source == DestructibleSource.FromModel ? Entity.Scale.ToString() : "";
            return $"{c.Source}|{c.Structure}|{c.Material}|{c.ClampedVoxelSize}|{c.Anchor}|{scale}|{Entity.ModelDefinition}";
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  PER FRAME
        ////////////////////////////////////////////////////////////////////////////////

        public void Sync(bool playing, bool playStarted, float dt)
        {
            string key = SettingsKey();
            if (_grid == null && Error == null || key != _buildKey || (_resetRequested && !playing))
            {
                Build(key);
                _resetRequested = false;
            }
            if (_grid == null) return;
            UpdatePose();
            if (!playing) return;
            if (playStarted) _analysisDirty = true;
            Step(dt);
        }

        public void OnPlayStopped() => _resetRequested = true;

        private void UpdatePose()
        {
            Vector3 position = Entity.Position;
            Quaternion rotation = Quaternion.CreateFromRotationMatrix(Entity.RotationMatrix);
            if (position == _position && rotation == _rotation && _visual.Transform.World != Matrix.Identity) return;
            _position = position;
            _rotation = rotation;
            _visual.SetWorld(World);
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null)
                    _system.Physics.MoveOwnedStatic(_colliders[i].Value, _position + Vector3.Transform(_centers[i], _rotation), _rotation);
        }

        private void Step(float dt)
        {
            // Edits (damage, a piece cut off) become meshes and colliders before the physics step.
            if (_grid.DirtyChunkCount > 0) RemeshAndRebuildColliders();

            _sinceAnalysis += dt;
            if (_task != null && _task.IsCompleted) ApplyAnalysis();
            if (_task == null && _analysisDirty && _sinceAnalysis >= AnalysisInterval) StartAnalysis();
            StepPending(dt);

            for (int i = _pieces.Count - 1; i >= 0; i--)
                if (!_pieces[i].Step(dt)) RemovePiece(_pieces[i]);
            if (_debris.Count > 0)
            {
                DebrisPieces.BeginFrame(_debris);
                DebrisPieces.Step(_debris, dt, DebrisLifetime);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  BUILD / TEAR DOWN
        ////////////////////////////////////////////////////////////////////////////////

        private void Build(string key)
        {
            TearDown();
            _buildKey = key;
            Error = null;
            Component.Runtime = this;
            Component.Owner = Entity;
            try
            {
                VoxelGrid grid = LoadGrid();
                if (grid == null) return;
                _grid = grid;
                _sx = grid.SizeX;
                _sy = grid.SizeY;
                _sz = grid.SizeZ;
                _vs = grid.VoxelSize;
                _pristine = grid.CopyCells();
                _position = Entity.Position;
                _rotation = Quaternion.CreateFromRotationMatrix(Entity.RotationMatrix);
                _visual = new GridVisual(_system.Graphics, _system.Library, _system.Materials, Entity.Id);
                _visual.Rebuild(grid);
                _visual.SetWorld(World);
                AddAllColliders();
                if (!Entity.WorldTransform.Hidden)
                {
                    Entity.WorldTransform.Hidden = true;
                    Entity.WorldTransform.HasChanged = true;
                    _hidModel = true;
                }
                Entity.DestructibleActive = true;
                Component.Runtime = this;
                Component.Owner = Entity;
                _analysisDirty = false;
                _sinceAnalysis = 0;
                Integrity = 0;
                _initialVoxels = VoxelCount;
                _toldTooWeak = false;
            }
            catch (Exception ex)
            {
                Error = ex.Message;
                global::Engine.Logic.CommandLine.Error($"structure '{Entity.Name}': {ex.Message}");
                EditorBridge.Log($"Destructible '{Entity.Name}': {ex.Message}");
                TearDown();
                Error = ex.Message;
                Component.Runtime = this;
            }
        }

        private VoxelGrid LoadGrid()
        {
            DestructibleComponent c = Component;
            if (c.Source == DestructibleSource.FromModel)
            {
                VoxelGrid grid = ModelVoxelizer.Fill(Entity, c.Material, c.ClampedVoxelSize, out string problem);
                if (grid == null) Error = problem;
                if (grid == null) EditorBridge.Log($"Destructible '{Entity.Name}': {problem}");
                if (grid == null) global::Engine.Logic.CommandLine.Error($"structure '{Entity.Name}': {problem}");
                return grid;
            }
            if (string.IsNullOrWhiteSpace(c.Structure))
            {
                Error = "no structure file chosen";
                global::Engine.Logic.CommandLine.Error($"structure '{Entity.Name}': {Error}");
                return null;
            }
            string path = StructureFile.FindInContent(c.Structure);
            if (path == null)
            {
                Error = $"structure file '{c.Structure}' not found in Content/Structures";
                global::Engine.Logic.CommandLine.Error($"structure '{Entity.Name}': {Error}");
                EditorBridge.Log($"Destructible '{Entity.Name}': {Error}");
                return null;
            }
            if (!StructureFile.TryLoad(path, out StructureDefinition definition, out List<string> errors))
            {
                Error = errors[0];
                global::Engine.Logic.CommandLine.Error($"structure '{Entity.Name}': {Error}");
                foreach (string error in errors) EditorBridge.Log($"Destructible '{Entity.Name}': {error}");
                return null;
            }
            return StructureFile.Build(definition);
        }

        /// <summary>Frees the structure's visuals, colliders, pieces and debris; the settings stay.</summary>
        private void TearDown()
        {
            _task = null;
            _pending.Clear();
            for (int i = _pieces.Count - 1; i >= 0; i--) RemovePiece(_pieces[i]);
            DebrisPieces.RemoveAll(_debris);
            RemoveAllColliders();
            _visual?.Dispose();
            _visual = null;
            _grid = null;
            _countVersion = -1;
            Entity.DestructibleActive = false;
            if (_hidModel)
            {
                Entity.WorldTransform.Hidden = false;
                Entity.WorldTransform.HasChanged = true;
                _hidModel = false;
            }
            if (Component.Runtime == this) Component.Runtime = null;
        }

        public void Dispose() => TearDown();

        ////////////////////////////////////////////////////////////////////////////////
        //  COLLIDERS (one static box compound per chunk)
        ////////////////////////////////////////////////////////////////////////////////

        private void AddAllColliders()
        {
            _colliders = new StaticHandle?[_grid.ChunkCount];
            _centers = new Vector3[_grid.ChunkCount];
            for (int i = 0; i < _colliders.Length; i++) AddChunkCollider(i);
        }

        private void RemoveAllColliders()
        {
            for (int i = 0; i < _colliders.Length; i++) RemoveChunkCollider(i);
            _colliders = Array.Empty<StaticHandle?>();
        }

        private void AddChunkCollider(int chunk)
        {
            _grid.ChunkCoord(chunk, out int cx, out int cy, out int cz);
            const int S = VoxelWorld.ChunkSize;
            List<CellBox> merged = BoxMerger.Merge(_grid.Cells, _sx, _sy, _sz, cx * S, cy * S, cz * S, cx * S + S - 1, cy * S + S - 1, cz * S + S - 1);
            if (merged.Count == 0) return;
            var boxes = new List<PhysicsSystem.ColliderBox>(merged.Count);
            foreach (CellBox b in merged) boxes.Add(ColliderBoxOf(b, _vs, 1));
            _colliders[chunk] = _system.Physics.AddOwnedStaticCompound(Entity, boxes, _position, _rotation, out _centers[chunk]);
        }

        private void RemoveChunkCollider(int chunk)
        {
            if (chunk >= _colliders.Length || _colliders[chunk] == null) return;
            _system.Physics.RemoveOwnedStatic(_colliders[chunk].Value);
            _colliders[chunk] = null;
        }

        internal static PhysicsSystem.ColliderBox ColliderBoxOf(CellBox b, float vs, float mass) =>
            new(new Vector3(b.MinX + b.MaxX + 1, b.MinY + b.MaxY + 1, b.MinZ + b.MaxZ + 1) * (vs * 0.5f),
                new Vector3(b.MaxX - b.MinX + 1, b.MaxY - b.MinY + 1, b.MaxZ - b.MinZ + 1) * vs, mass);

        private void RemeshAndRebuildColliders()
        {
            IReadOnlyList<int> dirty = _visual.Remesh(_grid);
            foreach (int chunk in dirty)
            {
                RemoveChunkCollider(chunk);
                AddChunkCollider(chunk);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  DAMAGE
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Voxels removed (standing structure and pieces together).</summary>
        public DamageResult Damage(Vector3 point, float radius, float power, Vector3 direction)
        {
            if (!_system.Playing || _grid == null) return new DamageResult(0, DamageOutcome.NotReady);
            if (!(radius > 0) || !(power > 0)) return new DamageResult(0, DamageOutcome.Missed);
            float toughness = Component.ClampedToughnessScale;
            if (toughness <= 0) return new DamageResult(0, DamageOutcome.Unbreakable);
            var removed = new List<(Vector3 World, VoxelBlock Block)>();
            var weakest = (needed: float.PositiveInfinity, block: VoxelBlock.Air);
            int count = DamageGrid(_grid, World, point, radius, power, toughness, removed, ref weakest);
            if (count > 0)
            {
                _analysisDirty = true;
                _pending.Clear();
            }
            for (int i = _pieces.Count - 1; i >= 0; i--)
            {
                FallingPiece piece = _pieces[i];
                var pieceRemoved = new List<(Vector3, VoxelBlock)>();
                int n = DamageGrid(piece.Grid, piece.World, point, radius, power, toughness, pieceRemoved, ref weakest);
                if (n == 0) continue;
                count += n;
                removed.AddRange(pieceRemoved);
                piece.Damaged();
                _system.QueuePieceRepair(this, piece);
            }
            if (count > 0)
            {
                SpawnDebris(removed, point, direction);
                Component.RaiseDamaged(point, count * _vs * _vs * _vs);
                return new DamageResult(count, DamageOutcome.Broke);
            }
            if (weakest.block == VoxelBlock.Air) return new DamageResult(0, DamageOutcome.Missed);
            if (!_toldTooWeak && Logic.CommandLine.Reporting)
            {
                _toldTooWeak = true;
                EditorBridge.Log(FormattableString.Invariant(
                    $"{Entity.Name}: power {power:0.##}, radius {radius:0.##} is too weak for {weakest.block} here; it needs {weakest.needed:0.#}"));
            }
            return new DamageResult(0, DamageOutcome.TooWeak, weakest.block, weakest.needed);
        }

        // Removes the voxels around a world point that `power` (falling off with distance) can break.
        // `weakest` collects the least power that would have broken one of the voxels in reach.
        internal static int DamageGrid(VoxelGrid grid, Matrix world, Vector3 point, float radius, float power, float toughnessScale,
            List<(Vector3 World, VoxelBlock Block)> removed, ref (float needed, VoxelBlock block) weakest)
        {
            Vector3 local = Vector3.Transform(point, Matrix.Invert(world));
            float vs = grid.VoxelSize;
            int x0 = (int)MathF.Floor((local.X - radius) / vs), x1 = (int)MathF.Floor((local.X + radius) / vs);
            int y0 = (int)MathF.Floor((local.Y - radius) / vs), y1 = (int)MathF.Floor((local.Y + radius) / vs);
            int z0 = (int)MathF.Floor((local.Z - radius) / vs), z1 = (int)MathF.Floor((local.Z + radius) / vs);
            x0 = Math.Max(x0, 0); y0 = Math.Max(y0, 0); z0 = Math.Max(z0, 0);
            x1 = Math.Min(x1, grid.SizeX - 1); y1 = Math.Min(y1, grid.SizeY - 1); z1 = Math.Min(z1, grid.SizeZ - 1);
            int count = 0;
            float r2 = radius * radius;
            for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                VoxelBlock block = grid.Get(x, y, z);
                if (block == VoxelBlock.Air) continue;
                Vector3 center = grid.CellCenter(x, y, z);
                float d2 = Vector3.DistanceSquared(center, local);
                if (d2 > r2) continue;
                // Power falls off towards the edge; a little noise per voxel keeps holes from being perfect spheres.
                float noise = 0.85f + 0.3f * Hash(x, y, z);
                float share = (1 - d2 / r2) * noise;
                float required = StructureMaterials.Toughness(block) * toughnessScale;
                // Rounded up, so that a hit with the reported power does break it.
                if (share > 0 && required / share * 1.0001f < weakest.needed) weakest = (required / share * 1.0001f, block);
                if (power * share < required) continue;
                if (grid.Set(x, y, z, VoxelBlock.Air))
                {
                    count++;
                    if (removed != null) removed.Add((Vector3.Transform(center, world), block));
                }
            }
            return count;
        }

        private static float Hash(int x, int y, int z)
        {
            uint h = (uint)(x * 73856093 ^ y * 19349663 ^ z * 83492791);
            h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
            return (h & 0xFFFF) / 65535f;
        }

        private void SpawnDebris(List<(Vector3 World, VoxelBlock Block)> removed, Vector3 point, Vector3 direction)
        {
            if (removed.Count == 0) return;
            DebrisSound(removed, point);
            Vector3 along = direction.LengthSquared() > 1e-8f ? Vector3.Normalize(direction) : Vector3.Zero;
            // Dust in the colour of what broke.
            VoxelBlock dominant = removed[removed.Count / 2].Block;
            float amount = Component.ClampedDustAmount * Math.Clamp(removed.Count / 30f, 0.25f, 2.5f);
            _system.Dust(point, along, MathF.Min(0.4f + removed.Count * 0.01f, 2f), VoxelBlocks.SwatchColor(dominant), amount);

            int pieces = Math.Min(10, removed.Count);
            for (int i = 0; i < pieces; i++)
            {
                var (position, block) = removed[_random.Next(removed.Count)];
                Vector3 velocity = along * (2 + (float)_random.NextDouble() * 3) + RandomUnit() * 2f + Vector3.UnitZ * 1.5f;
                DebrisPieces.Piece piece = _system.SpawnCube(position, block, _vs, velocity, Entity.Id);
                if (piece != null) DebrisPieces.Add(piece, _debris);
            }
        }

        private float _nextDebrisSound;

        // Crumble for stone, brick and plaster, a crack for wood; at most ten per second per structure.
        private void DebrisSound(List<(Vector3 World, VoxelBlock Block)> removed, Vector3 point)
        {
            DestructionEffects fx = _system.Effects;
            if (fx.Now < _nextDebrisSound) return;
            _nextDebrisSound = fx.Now + 0.1f;
            VoxelBlock dominant = removed[removed.Count / 2].Block;
            string[] clips = dominant is VoxelBlock.Wood or VoxelBlock.Planks ? DestructionEffects.WoodCrack : DestructionEffects.Crumble;
            fx.Sound(clips, point, Math.Clamp(removed.Count / 40f, 0.3f, 1f), Component.ClampedEffectsScale, 50f);
        }

        private float _nextCreakSound;

        // The warning: a creak, a light shake, a few chunks falling from the overloaded place.
        private void Warn(PendingFailure pending)
        {
            DestructionEffects fx = _system.Effects;
            float scale = Component.ClampedEffectsScale;
            Vector3 where = Vector3.Transform(pending.Failure.Point, World);
            fx.Shake(where, 0.1f, 0.5f, 25f, scale);
            if (fx.Now >= _nextCreakSound)
            {
                _nextCreakSound = fx.Now + 1.2f;
                fx.Sound(DestructionEffects.Creak, where, 0.8f, scale, 50f);
            }
            int[] cells = pending.Failure.Cells;
            if (cells == null || cells.Length == 0 || _random.NextDouble() > 0.6) return;
            int count = 1 + _random.Next(2);
            for (int i = 0; i < count; i++)
            {
                int index = cells[_random.Next(cells.Length)];
                if (!CellSolid(index)) continue;
                int layer = _sx * _sy;
                int z = index / layer, rem = index - z * layer, y = rem / _sx, x = rem - y * _sx;
                DebrisPieces.Piece chip = _system.SpawnCube(Vector3.Transform(_grid.CellCenter(x, y, z), World), (VoxelBlock)_grid.Cells[index], _vs,
                    RandomUnit() * 0.6f, Entity.Id);
                if (chip != null) AddDebris(chip);
            }
        }

        private Vector3 RandomUnit()
        {
            double z = _random.NextDouble() * 2 - 1, a = _random.NextDouble() * Math.PI * 2, r = Math.Sqrt(1 - z * z);
            return new Vector3((float)(r * Math.Cos(a)), (float)(r * Math.Sin(a)), (float)z);
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  ANALYSIS (worker thread) AND ITS RESULT
        ////////////////////////////////////////////////////////////////////////////////

        private sealed class Prepared
        {
            public AnalysisResult Analysis;
            public PieceData[] Loose;
        }

        private void StartAnalysis()
        {
            _analysisDirty = false;
            _sinceAnalysis = 0;
            byte[] cells = _grid.CopyCells();
            int version = _grid.Version, sx = _sx, sy = _sy, sz = _sz;
            float vs = _vs, strength = Component.ClampedStrengthScale;
            bool anchored = Component.Anchor == DestructibleAnchor.Bottom, collapse = Component.Collapse, stress = WantStress;
            _task = Task.Run(() =>
            {
                AnalysisResult result = StructureAnalysis.Analyze(cells, sx, sy, sz, vs, anchored, collapse, strength, stress, version);
                var loose = new PieceData[result.Loose.Count];
                for (int i = 0; i < loose.Length; i++)
                    if (result.Loose[i].Length >= MinPieceVoxels) loose[i] = PieceData.Prepare(cells, sx, sy, sz, vs, result.Loose[i]);
                return new Prepared { Analysis = result, Loose = loose };
            });
        }

        private void ApplyAnalysis()
        {
            Task<Prepared> task = _task;
            _task = null;
            if (task.IsFaulted)
            {
                EditorBridge.Log($"Destructible '{Entity.Name}': analysis failed: {task.Exception?.GetBaseException().Message}");
                return;
            }
            Prepared prepared = task.Result;
            AnalysisResult result = prepared.Analysis;
            // The grid changed while the worker looked at its copy: that answer is out of date.
            if (_grid == null || result.Version != _grid.Version)
            {
                _analysisDirty = true;
                return;
            }
            Integrity = result.Integrity;
            LastAnalysis = result;

            if (result.Loose.Count > 0)
            {
                // What came loose goes first, at once; the load check re-runs on what is left.
                for (int i = 0; i < result.Loose.Count; i++)
                {
                    int[] cells = result.Loose[i];
                    PieceData data = prepared.Loose[i];
                    if (data == null) RemoveCellsToDebris(cells);
                    else SpawnPiece(data, cells, Vector3.Zero);
                }
                _pending.Clear();
                _analysisDirty = true;
                return;
            }

            // Overloaded places creak for a moment, then give way (the collapse travels through the building).
            var seen = new HashSet<(FailureKind, int)>();
            foreach (LoadFailure failure in result.Failures)
            {
                var key = (failure.Kind, failure.Key);
                seen.Add(key);
                if (_pending.TryGetValue(key, out PendingFailure existing))
                {
                    existing.Failure = failure;
                    continue;
                }
                float overload = Math.Clamp((failure.Ratio - 1f) * 2f, 0f, 1f);
                float delay = MathHelper.Lerp(1.6f, 0.8f, overload) * (0.8f + 0.4f * (float)_random.NextDouble());
                _pending[key] = new PendingFailure { Failure = failure, Delay = delay, NextCreak = 0 };
            }
            foreach (var key in _pending.Keys.Where(k => !seen.Contains(k)).ToList()) _pending.Remove(key);
        }

        private void StepPending(float dt)
        {
            if (_pending.Count == 0) return;
            List<(FailureKind, int)> due = null;
            foreach (var (key, pending) in _pending)
            {
                pending.Age += dt;
                if (pending.Age >= pending.NextCreak)
                {
                    pending.NextCreak = pending.Age + 0.25f;
                    _system.Dust(Vector3.Transform(pending.Failure.Point, World), Vector3.Zero, 0.25f, new Color(180, 176, 168),
                        0.3f * Component.ClampedDustAmount);
                    Warn(pending);
                }
                if (pending.Age >= pending.Delay) (due ??= new()).Add(key);
            }
            if (due == null) return;
            foreach (var key in due)
            {
                if (!_pending.Remove(key, out PendingFailure pending)) continue;
                GiveWay(pending.Failure);
            }
            _analysisDirty = true;
        }

        private void GiveWay(LoadFailure failure)
        {
            Vector3 world = Vector3.Transform(failure.Point, World);
            Component.RaiseCollapsing(world, failure.Mass);
            _system.RaiseCollapsing(this, world, failure.Mass);
            if (failure.ToPiece)
            {
                int[] cells = failure.Cells.Where(c => CellSolid(c)).ToArray();
                if (cells.Length >= MinPieceVoxels) SpawnPiece(PieceData.Prepare(_grid.CopyCells(), _sx, _sy, _sz, _vs, cells), cells, Vector3.Zero);
                else RemoveCellsToDebris(cells);
            }
            else RemoveCellsToDebris(failure.Cells);
        }

        private bool CellSolid(int index) => _grid.Cells[index] != 0;

        // Turns cells of the standing grid into a few debris cubes and dust.
        private void RemoveCellsToDebris(int[] cells)
        {
            var removed = new List<(Vector3, VoxelBlock)>();
            int layer = _sx * _sy;
            foreach (int index in cells)
            {
                int z = index / layer, rem = index - z * layer, y = rem / _sx, x = rem - y * _sx;
                VoxelBlock block = _grid.Get(x, y, z);
                if (block == VoxelBlock.Air) continue;
                if (_grid.Set(x, y, z, VoxelBlock.Air)) removed.Add((Vector3.Transform(_grid.CellCenter(x, y, z), World), block));
            }
            if (removed.Count == 0) return;
            _analysisDirty = true;
            Vector3 center = Vector3.Zero;
            foreach (var r in removed) center += r.Item1;
            SpawnDebris(removed, center / removed.Count, Vector3.Zero);
            Component.RaiseDamaged(center / removed.Count, removed.Count * _vs * _vs * _vs);
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  FALLING PIECES
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Moves <paramref name="cells"/> (indices of the standing grid) into a new falling piece in one go: the
        /// voxels leave the building and the piece appears in the same place in the same frame.
        /// </summary>
        private void SpawnPiece(PieceData data, int[] cells, Vector3 velocity)
        {
            int layer = _sx * _sy;
            foreach (int index in cells)
            {
                int z = index / layer, rem = index - z * layer, y = rem / _sx, x = rem - y * _sx;
                _grid.Set(x, y, z, VoxelBlock.Air);
            }
            Vector3 originLocal = new Vector3(data.MinX, data.MinY, data.MinZ) * _vs;
            Vector3 origin = _position + Vector3.Transform(originLocal, _rotation);
            var piece = FallingPiece.Create(this, data, origin, _rotation, velocity);
            if (piece != null) _pieces.Add(piece);
            _system.TrimPieces();
        }

        internal FallingPiece CreatePiece(PieceData data, Vector3 origin, Quaternion rotation, Vector3 velocity, Vector3 angular = default)
        {
            var piece = FallingPiece.Create(this, data, origin, rotation, velocity, angular);
            if (piece != null) _pieces.Add(piece);
            return piece;
        }

        internal void RemovePiece(FallingPiece piece)
        {
            if (!_pieces.Remove(piece)) return;
            piece.Dispose();
        }

        internal DestructibleSystem System => _system;
        internal Random Random => _random;
        internal void MarkAnalysisDirty() { _analysisDirty = true; }
        internal void AddDebris(DebrisPieces.Piece piece) => DebrisPieces.Add(piece, _debris);
    }
}
