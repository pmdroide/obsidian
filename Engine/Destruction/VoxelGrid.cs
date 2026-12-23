using System;
using System.Collections.Generic;
using Engine.Voxels;
using Microsoft.Xna.Framework;

namespace Engine.Destruction
{
    /// <summary>
    /// One block grid of a building or a falling piece: one byte per cell (a <see cref="VoxelBlock"/>), in its own
    /// local space with cell (0,0,0)'s lowest corner at the origin, split into 32³ chunks that carry dirty flags.
    /// Unlike <see cref="VoxelWorld"/> it can be any voxel size (0.1 to 0.5 m), it has no bottom-layer rule, and
    /// it moves and rotates with its owner. Game thread, except that <see cref="CopyCells"/> hands a copy to workers.
    /// </summary>
    public sealed class VoxelGrid
    {
        public const float MinVoxelSize = 0.1f, MaxVoxelSize = 0.5f;
        /// <summary>The most cells one grid may hold.</summary>
        public const int MaxCells = 2_000_000;

        private readonly byte[] _cells;
        private readonly bool[] _dirty;
        private readonly List<int> _dirtyList = new List<int>();

        public VoxelGrid(int sizeX, int sizeY, int sizeZ, float voxelSize)
        {
            if (sizeX < 1 || sizeY < 1 || sizeZ < 1) throw new ArgumentOutOfRangeException(nameof(sizeX), "A grid needs at least one cell on every axis.");
            if ((long)sizeX * sizeY * sizeZ > MaxCells)
                throw new ArgumentOutOfRangeException(nameof(sizeX), $"A grid holds at most {MaxCells} cells ({sizeX} x {sizeY} x {sizeZ} is too many).");
            SizeX = sizeX;
            SizeY = sizeY;
            SizeZ = sizeZ;
            VoxelSize = Math.Clamp(float.IsFinite(voxelSize) ? voxelSize : 0.2f, MinVoxelSize, MaxVoxelSize);
            ChunksX = (sizeX + VoxelWorld.ChunkSize - 1) / VoxelWorld.ChunkSize;
            ChunksY = (sizeY + VoxelWorld.ChunkSize - 1) / VoxelWorld.ChunkSize;
            ChunksZ = (sizeZ + VoxelWorld.ChunkSize - 1) / VoxelWorld.ChunkSize;
            _cells = new byte[sizeX * sizeY * sizeZ];
            _dirty = new bool[ChunkCount];
        }

        public int SizeX { get; }
        public int SizeY { get; }
        public int SizeZ { get; }
        public float VoxelSize { get; }
        public int ChunksX { get; }
        public int ChunksY { get; }
        public int ChunksZ { get; }
        public int ChunkCount => ChunksX * ChunksY * ChunksZ;
        public int CellCount => _cells.Length;
        /// <summary>Changes on every edit, so workers can tell their copy is out of date.</summary>
        public int Version { get; private set; }
        /// <summary>Local-space size in metres.</summary>
        public Vector3 Extent => new Vector3(SizeX, SizeY, SizeZ) * VoxelSize;
        public BoundingBox LocalBounds => new BoundingBox(Vector3.Zero, Extent);

        public bool InBounds(int x, int y, int z) => (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ;

        public int Index(int x, int y, int z) => x + SizeX * (y + SizeY * z);

        public VoxelBlock Get(int x, int y, int z) => InBounds(x, y, z) ? (VoxelBlock)_cells[Index(x, y, z)] : VoxelBlock.Air;

        public bool IsSolid(int x, int y, int z) => InBounds(x, y, z) && _cells[Index(x, y, z)] != 0;

        /// <summary>Sets one cell and marks its chunk (and a neighbour whose border face changes) dirty. False if unchanged.</summary>
        public bool Set(int x, int y, int z, VoxelBlock block)
        {
            if (!InBounds(x, y, z) || (byte)block >= VoxelBlocks.Count) return false;
            int i = Index(x, y, z);
            if (_cells[i] == (byte)block) return false;
            _cells[i] = (byte)block;
            Version++;
            MarkDirty(x, y, z);
            return true;
        }

        /// <summary>Fills a cell range (inclusive, clamped to the grid); returns how many cells changed.</summary>
        public int Fill(int x0, int y0, int z0, int x1, int y1, int z1, VoxelBlock block)
        {
            int changed = 0;
            for (int z = Math.Max(z0, 0); z <= Math.Min(z1, SizeZ - 1); z++)
            for (int y = Math.Max(y0, 0); y <= Math.Min(y1, SizeY - 1); y++)
            for (int x = Math.Max(x0, 0); x <= Math.Min(x1, SizeX - 1); x++)
                if (Set(x, y, z, block)) changed++;
            return changed;
        }

        /// <summary>Replaces every cell with a copy of <paramref name="cells"/> (same length) and marks all chunks dirty.</summary>
        public void SetCells(byte[] cells)
        {
            if (cells == null || cells.Length != _cells.Length) throw new ArgumentException("The cell array must match the grid's size.", nameof(cells));
            Array.Copy(cells, _cells, cells.Length);
            Version++;
            MarkAllDirty();
        }

        /// <summary>How many cells are not air.</summary>
        public int SolidCount()
        {
            int count = 0;
            foreach (byte b in _cells)
                if (b != 0) count++;
            return count;
        }

        /// <summary>The cell containing a local-space point (may be outside the grid).</summary>
        public (int X, int Y, int Z) LocalToCell(Vector3 local)
        {
            Vector3 p = local / VoxelSize;
            return ((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y), (int)MathF.Floor(p.Z));
        }

        public Vector3 CellCenter(int x, int y, int z) => new Vector3(x + 0.5f, y + 0.5f, z + 0.5f) * VoxelSize;

        /// <summary>A copy of the cell bytes, for a worker thread to analyse while the game goes on.</summary>
        public byte[] CopyCells() => (byte[])_cells.Clone();

        /// <summary>Read-only view of the cell bytes (x fastest, then y, then z). Don't write to it.</summary>
        public ReadOnlySpan<byte> Cells => _cells;

        /// <summary>Smallest cell box holding every solid cell, or false for an empty grid.</summary>
        public bool TryGetSolidBounds(out (int X, int Y, int Z) min, out (int X, int Y, int Z) max) =>
            VoxelGridMath.SolidBounds(_cells, SizeX, SizeY, SizeZ, out min, out max);

        ////////////////////////////////////////////////////////////////////////////////
        //  CHUNKS
        ////////////////////////////////////////////////////////////////////////////////

        public int ChunkIndex(int cx, int cy, int cz) => cx + ChunksX * (cy + ChunksY * cz);

        public void ChunkCoord(int index, out int cx, out int cy, out int cz)
        {
            cx = index % ChunksX;
            cy = index / ChunksX % ChunksY;
            cz = index / (ChunksX * ChunksY);
        }

        public int DirtyChunkCount => _dirtyList.Count;

        private void MarkDirty(int x, int y, int z)
        {
            const int S = VoxelWorld.ChunkSize;
            int cx = x / S, cy = y / S, cz = z / S;
            int lx = x % S, ly = y % S, lz = z % S;
            Mark(cx, cy, cz);
            if (lx == 0) Mark(cx - 1, cy, cz);
            if (lx == S - 1) Mark(cx + 1, cy, cz);
            if (ly == 0) Mark(cx, cy - 1, cz);
            if (ly == S - 1) Mark(cx, cy + 1, cz);
            if (lz == 0) Mark(cx, cy, cz - 1);
            if (lz == S - 1) Mark(cx, cy, cz + 1);
        }

        private void Mark(int cx, int cy, int cz)
        {
            if ((uint)cx >= (uint)ChunksX || (uint)cy >= (uint)ChunksY || (uint)cz >= (uint)ChunksZ) return;
            int index = ChunkIndex(cx, cy, cz);
            if (_dirty[index]) return;
            _dirty[index] = true;
            _dirtyList.Add(index);
        }

        /// <summary>Hands out the edited chunks' indices and clears the flags.</summary>
        public void TakeDirtyChunks(List<int> into)
        {
            into.Clear();
            into.AddRange(_dirtyList);
            foreach (int index in _dirtyList) _dirty[index] = false;
            _dirtyList.Clear();
        }

        /// <summary>Marks every chunk dirty (after a load or a swap).</summary>
        public void MarkAllDirty()
        {
            for (int i = 0; i < ChunkCount; i++)
                if (!_dirty[i])
                {
                    _dirty[i] = true;
                    _dirtyList.Add(i);
                }
        }

        /// <summary>The mesher's view of this grid.</summary>
        public Source AsSource() => new Source(this);

        /// <summary>A struct view for <see cref="VoxelMesher"/>: local space, origin at zero.</summary>
        public readonly struct Source : IVoxelSource
        {
            private readonly VoxelGrid _grid;
            public Source(VoxelGrid grid) => _grid = grid;
            public int SizeX => _grid.SizeX;
            public int SizeY => _grid.SizeY;
            public int SizeZ => _grid.SizeZ;
            public float BlockSize => _grid.VoxelSize;
            public Vector3 Origin => Vector3.Zero;
            public VoxelBlock GetBlock(int x, int y, int z) => _grid.Get(x, y, z);
        }

        /// <summary>The mesher's view of a copied byte array (what a worker thread reads).</summary>
        public readonly struct BytesSource : IVoxelSource
        {
            private readonly byte[] _cells;
            public BytesSource(byte[] cells, int sizeX, int sizeY, int sizeZ, float voxelSize)
            {
                _cells = cells;
                SizeX = sizeX;
                SizeY = sizeY;
                SizeZ = sizeZ;
                BlockSize = voxelSize;
            }
            public int SizeX { get; }
            public int SizeY { get; }
            public int SizeZ { get; }
            public float BlockSize { get; }
            public Vector3 Origin => Vector3.Zero;
            public VoxelBlock GetBlock(int x, int y, int z) =>
                (uint)x < (uint)SizeX && (uint)y < (uint)SizeY && (uint)z < (uint)SizeZ
                    ? (VoxelBlock)_cells[x + SizeX * (y + SizeY * z)] : VoxelBlock.Air;
        }
    }

    /// <summary>Plain array helpers shared by the grid and the worker-thread analysis.</summary>
    internal static class VoxelGridMath
    {
        public static bool SolidBounds(byte[] cells, int sx, int sy, int sz,
            out (int X, int Y, int Z) min, out (int X, int Y, int Z) max)
        {
            int minX = int.MaxValue, minY = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxY = -1, maxZ = -1;
            for (int z = 0, i = 0; z < sz; z++)
            for (int y = 0; y < sy; y++)
            for (int x = 0; x < sx; x++, i++)
            {
                if (cells[i] == 0) continue;
                if (x < minX) minX = x;
                if (y < minY) minY = y;
                if (z < minZ) minZ = z;
                if (x > maxX) maxX = x;
                if (y > maxY) maxY = y;
                if (z > maxZ) maxZ = z;
            }
            min = (minX, minY, minZ);
            max = (maxX, maxY, maxZ);
            return maxX >= 0;
        }
    }
}
