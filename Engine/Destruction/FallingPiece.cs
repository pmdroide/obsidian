using System;
using System.Collections.Generic;
using BepuPhysics;
using Engine.Physics;
using Engine.Voxels;
using Microsoft.Xna.Framework;

namespace Engine.Destruction
{
    /// <summary>
    /// Everything about a piece cut off a structure that can be computed away from the game thread: its own trimmed
    /// cells, mesh chunks, box collider and mass. <see cref="Prepare"/> reads a copy of the cells only.
    /// </summary>
    internal sealed class PieceData
    {
        public int MinX, MinY, MinZ;
        public int SizeX, SizeY, SizeZ;
        public float VoxelSize;
        public byte[] Cells;
        public int CellCount;
        public VoxelChunkMesh[] Meshes;
        public List<PhysicsSystem.ColliderBox> Boxes;
        public float Mass;
        /// <summary>Longest side in metres.</summary>
        public float Extent;

        public const int MaxBoxes = 256;

        /// <summary>Cuts the given cells (indices into the source cell array) out into their own trimmed grid.</summary>
        public static PieceData Prepare(byte[] source, int sx, int sy, int sz, float vs, int[] cells)
        {
            int layer = sx * sy;
            int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxY = -1, maxZ = -1;
            foreach (int index in cells)
            {
                int z = index / layer, rem = index - z * layer, y = rem / sx, x = rem - y * sx;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (z < minZ) minZ = z;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
                if (z > maxZ) maxZ = z;
            }
            var data = new PieceData
            {
                MinX = minX, MinY = minY, MinZ = minZ,
                SizeX = maxX - minX + 1, SizeY = maxY - minY + 1, SizeZ = maxZ - minZ + 1,
                VoxelSize = vs,
                CellCount = cells.Length,
            };
            data.Cells = new byte[data.SizeX * data.SizeY * data.SizeZ];
            foreach (int index in cells)
            {
                int z = index / layer, rem = index - z * layer, y = rem / sx, x = rem - y * sx;
                data.Cells[(x - minX) + data.SizeX * ((y - minY) + data.SizeY * (z - minZ))] = source[index];
            }
            data.Finish();
            return data;
        }

        /// <summary>Same, from a piece's own trimmed grid (a split or a repaired piece).</summary>
        public static PieceData FromBytes(byte[] cells, int sx, int sy, int sz, float vs)
        {
            var data = new PieceData { SizeX = sx, SizeY = sy, SizeZ = sz, VoxelSize = vs, Cells = cells };
            foreach (byte b in cells)
                if (b != 0) data.CellCount++;
            data.Finish();
            return data;
        }

        private void Finish()
        {
            var source = new VoxelGrid.BytesSource(Cells, SizeX, SizeY, SizeZ, VoxelSize);
            int chunksX = (SizeX + VoxelWorld.ChunkSize - 1) / VoxelWorld.ChunkSize;
            int chunksY = (SizeY + VoxelWorld.ChunkSize - 1) / VoxelWorld.ChunkSize;
            int chunksZ = (SizeZ + VoxelWorld.ChunkSize - 1) / VoxelWorld.ChunkSize;
            Meshes = new VoxelChunkMesh[chunksX * chunksY * chunksZ];
            for (int i = 0; i < Meshes.Length; i++) Meshes[i] = VoxelMesher.Build(source, i, GridVisual.Options);

            // Box collider: at full resolution if it needs at most MaxBoxes boxes, else at half and quarter resolution.
            List<CellBox> merged = null;
            for (int coarse = 1; coarse <= 4; coarse *= 2)
            {
                merged = BoxMerger.Merge(Cells, SizeX, SizeY, SizeZ, 0, 0, 0, SizeX - 1, SizeY - 1, SizeZ - 1, coarse);
                if (merged.Count <= MaxBoxes) break;
            }
            if (merged.Count > MaxBoxes) merged = new List<CellBox> { new(0, 0, 0, SizeX - 1, SizeY - 1, SizeZ - 1) };
            var voxelMass = new float[256];
            for (int b = 0; b < 256; b++) voxelMass[b] = StructureMaterials.Of((byte)b).VoxelMass(VoxelSize);
            Boxes = new List<PhysicsSystem.ColliderBox>(merged.Count);
            Mass = 0;
            foreach (CellBox box in merged)
            {
                float mass = 0;
                for (int z = box.MinZ; z <= box.MaxZ; z++)
                for (int y = box.MinY; y <= box.MaxY; y++)
                for (int x = box.MinX; x <= box.MaxX; x++)
                {
                    byte b = Cells[x + SizeX * (y + SizeY * z)];
                    if (b != 0) mass += voxelMass[b];
                }
                mass = Math.Max(mass, 1f);
                Mass += mass;
                Boxes.Add(DestructibleStructure.ColliderBoxOf(box, VoxelSize, mass));
            }
            Extent = Math.Max(SizeX, Math.Max(SizeY, SizeZ)) * VoxelSize;
        }
    }

    /// <summary>
    /// A chunk of a structure that fell off: its own voxel grid, mesh and one dynamic body whose collider is a compound of
    /// boxes. It reports to the scene as its structure's gameobject, with its real mass. When it is damaged it
    /// remeshes, rebuilds its body and splits if the cut parted it; when it lands hard it breaks.
    /// </summary>
    internal sealed class FallingPiece : IDisposable
    {
        private readonly DestructibleStructure _owner;
        private bool _disposed;
        private bool _hasBody;
        private float _stillTime;

        public VoxelGrid Grid { get; private set; }
        public GridVisual Visual { get; private set; }
        public BodyHandle Body { get; private set; }
        public Vector3 LocalCenter { get; private set; }
        public float Mass { get; private set; }
        public int BoxCount { get; private set; }
        public float Age { get; private set; }
        public int Splits;
        public bool IsAsleep { get; private set; }
        public float Extent => Math.Max(Grid.SizeX, Math.Max(Grid.SizeY, Grid.SizeZ)) * Grid.VoxelSize;
        public bool IsDisposed => _disposed;
        public Vector3 Position { get; private set; }

        private FallingPiece(DestructibleStructure owner) => _owner = owner;

        public Matrix World { get; private set; } = Matrix.Identity;

        public static FallingPiece Create(DestructibleStructure owner, PieceData data, Vector3 origin, Quaternion rotation, Vector3 velocity,
            Vector3 angular = default)
        {
            var piece = new FallingPiece(owner);
            try
            {
                piece.Grid = new VoxelGrid(data.SizeX, data.SizeY, data.SizeZ, data.VoxelSize);
                piece.Grid.SetCells(data.Cells);
                piece.Grid.TakeDirtyChunks(new List<int>());
                ScenePhysics physics = owner.System.Physics;
                piece.Body = physics.AddOwnedDynamicCompound(owner.Entity, data.Boxes, origin, rotation, out Vector3 center, out float mass);
                piece._hasBody = true;
                piece.LocalCenter = center;
                piece.Mass = mass;
                piece.BoxCount = data.Boxes.Count;
                physics.Physics.SetBodyVelocity(piece.Body, velocity, angular);
                owner.System.RegisterPiece(piece);
                piece.Visual = new GridVisual(owner.System.Graphics, owner.System.Library, owner.System.Materials, owner.Entity.Id);
                piece.Visual.Adopt(data.Meshes);
                piece.Position = origin;
                piece.Apply(origin, rotation);
                return piece;
            }
            catch (Exception ex)
            {
                Editor.EditorBridge.Log($"Destructible '{owner.Entity.Name}': couldn't create a falling piece: {ex.Message}");
                piece.Dispose();
                return null;
            }
        }

        private void Apply(Vector3 gridOrigin, Quaternion rotation)
        {
            World = Matrix.CreateFromQuaternion(rotation) * Matrix.CreateTranslation(gridOrigin);
            Position = gridOrigin + Vector3.Transform(LocalCenter, rotation);
            Visual.SetWorld(World);
        }

        /// <summary>Follows the body. False when the piece should go (its body was lost).</summary>
        public bool Step(float dt)
        {
            if (_disposed) return false;
            Age += dt;
            PhysicsSystem physics = _owner.System.Physics.Physics;
            physics.GetBodyState(Body, out Vector3 position, out Quaternion rotation, out Vector3 velocity, out _);
            if (!DebrisPieces.IsFinite(position) || !float.IsFinite(rotation.W) || !DebrisPieces.IsFinite(velocity) || position.Z < -500)
                return false;
            Apply(position - Vector3.Transform(LocalCenter, rotation), rotation);
            IsAsleep = !physics.IsAwake(Body);
            _stillTime = IsAsleep ? _stillTime + dt : 0;
            return true;
        }

        /// <summary>Time the body has been asleep, in seconds.</summary>
        public float StillTime => _stillTime;

        public void Damaged() { }

        /// <summary>The captured state (for rebuilding the body after the grid changed).</summary>
        public void Capture(out Vector3 origin, out Quaternion rotation, out Vector3 linear, out Vector3 angular)
        {
            _owner.System.Physics.Physics.GetBodyState(Body, out Vector3 position, out rotation, out linear, out angular);
            origin = position - Vector3.Transform(LocalCenter, rotation);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Visual?.Dispose();
            Visual = null;
            if (_hasBody)
            {
                _owner.System.UnregisterPiece(this);
                _owner.System.Physics.RemoveOwnedDynamic(Body);
                _hasBody = false;
            }
        }
    }
}
