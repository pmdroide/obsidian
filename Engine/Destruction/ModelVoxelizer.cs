using System;
using System.Collections.Generic;
using Engine.Entities;
using Engine.Recources.Helper;
using Engine.Voxels;
using Microsoft.Xna.Framework;

namespace Engine.Destruction
{
    /// <summary>
    /// "From Model": fills a gameobject's own closed mesh with voxels of one material, so a crate, a hut or a wall
    /// can be made destructible without writing a structure file. A cell is inside when its centre has an odd
    /// number of mesh surfaces to one side of it along X. The mesh is scaled by the gameobject's scale; the grid
    /// starts at the mesh's lowest corner.
    /// </summary>
    public static class ModelVoxelizer
    {
        public static VoxelGrid Fill(BasicEntity entity, VoxelBlock material, float voxelSize, out string problem) =>
            Fill(entity, material, voxelSize, out problem, out _);

        public static VoxelGrid Fill(BasicEntity entity, VoxelBlock material, float voxelSize, out string problem, out Vector3 offset)
        {
            offset = Vector3.Zero;
            problem = null;
            if (entity.Model == null)
            {
                problem = "the gameobject has no model to fill";
                return null;
            }
            ModelDataExtractor.GetVerticesAndIndicesFromModel(entity.Model, out Vector3[] vertices, out int[] indices);
            return Fill(vertices, indices, entity.Scale, material, voxelSize, out problem, out offset);
        }

        public static VoxelGrid Fill(Vector3[] vertices, int[] indices, Vector3 scale, VoxelBlock material, float voxelSize,
            out string problem, out Vector3 offset)
        {
            offset = Vector3.Zero;
            problem = null;
            if (vertices.Length == 0 || indices.Length < 3)
            {
                problem = "the model has no triangles";
                return null;
            }
            if (material == VoxelBlock.Air || (byte)material >= VoxelBlocks.Count)
            {
                problem = "choose a solid material";
                return null;
            }
            float vs = Math.Clamp(voxelSize, VoxelGrid.MinVoxelSize, VoxelGrid.MaxVoxelSize);
            var scaled = new Vector3[vertices.Length];
            Vector3 min = new(float.MaxValue), max = new(float.MinValue);
            for (int i = 0; i < vertices.Length; i++)
            {
                scaled[i] = vertices[i] * scale;
                min = Vector3.Min(min, scaled[i]);
                max = Vector3.Max(max, scaled[i]);
            }
            Vector3 extent = max - min;
            int nx = Math.Max(1, (int)MathF.Ceiling(extent.X / vs - 1e-3f));
            int ny = Math.Max(1, (int)MathF.Ceiling(extent.Y / vs - 1e-3f));
            int nz = Math.Max(1, (int)MathF.Ceiling(extent.Z / vs - 1e-3f));
            if ((long)nx * ny * nz > VoxelGrid.MaxCells)
            {
                problem = $"the model would need {nx} x {ny} x {nz} voxels; raise the voxel size (at most {VoxelGrid.MaxCells} cells)";
                return null;
            }
            offset = min;

            // Crossings of the X ray through every (y, z) column with the mesh.
            var columns = new List<float>[ny * nz];
            for (int t = 0; t + 2 < indices.Length; t += 3)
            {
                Vector3 a = scaled[indices[t]] - min, b = scaled[indices[t + 1]] - min, c = scaled[indices[t + 2]] - min;
                float minY = MathF.Min(a.Y, MathF.Min(b.Y, c.Y)), maxY = MathF.Max(a.Y, MathF.Max(b.Y, c.Y));
                float minZ = MathF.Min(a.Z, MathF.Min(b.Z, c.Z)), maxZ = MathF.Max(a.Z, MathF.Max(b.Z, c.Z));
                int y0 = Math.Max(0, (int)MathF.Floor(minY / vs - 0.5f)), y1 = Math.Min(ny - 1, (int)MathF.Ceiling(maxY / vs - 0.5f));
                int z0 = Math.Max(0, (int)MathF.Floor(minZ / vs - 0.5f)), z1 = Math.Min(nz - 1, (int)MathF.Ceiling(maxZ / vs - 0.5f));
                // Triangle's projection onto the YZ plane.
                float d = (b.Y - a.Y) * (c.Z - a.Z) - (c.Y - a.Y) * (b.Z - a.Z);
                if (MathF.Abs(d) < 1e-9f) continue; // edge-on to the ray
                for (int z = z0; z <= z1; z++)
                for (int y = y0; y <= y1; y++)
                {
                    float py = (y + 0.5f) * vs, pz = (z + 0.5f) * vs;
                    float u = ((py - a.Y) * (c.Z - a.Z) - (c.Y - a.Y) * (pz - a.Z)) / d;
                    float v = ((b.Y - a.Y) * (pz - a.Z) - (py - a.Y) * (b.Z - a.Z)) / d;
                    // Half-open edges, so a ray through a shared edge counts once.
                    if (u < 0 || v < 0 || u + v >= 1) continue;
                    float x = a.X + u * (b.X - a.X) + v * (c.X - a.X);
                    (columns[y + ny * z] ??= new List<float>()).Add(x);
                }
            }

            var grid = new VoxelGrid(nx, ny, nz, vs);
            int filled = 0;
            for (int z = 0; z < nz; z++)
            for (int y = 0; y < ny; y++)
            {
                List<float> crossings = columns[y + ny * z];
                if (crossings == null || crossings.Count < 2) continue;
                crossings.Sort();
                for (int k = 0; k + 1 < crossings.Count; k += 2)
                {
                    int x0 = (int)MathF.Ceiling(crossings[k] / vs - 0.5f), x1 = (int)MathF.Floor(crossings[k + 1] / vs - 0.5f);
                    for (int x = Math.Max(x0, 0); x <= Math.Min(x1, nx - 1); x++)
                        if (grid.Set(x, y, z, material)) filled++;
                }
            }
            if (filled == 0)
            {
                problem = "no voxel fits inside the model (is it closed, and is the voxel size small enough?)";
                return null;
            }
            grid.TakeDirtyChunks(new List<int>());
            grid.MarkAllDirty();
            return grid;
        }
    }
}
