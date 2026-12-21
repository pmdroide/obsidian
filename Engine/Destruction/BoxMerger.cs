using System;
using System.Collections.Generic;

namespace Engine.Destruction
{
    /// <summary>A box of cells, inclusive on both ends.</summary>
    public readonly record struct CellBox(int MinX, int MinY, int MinZ, int MaxX, int MaxY, int MaxZ)
    {
        public int Volume => (MaxX - MinX + 1) * (MaxY - MinY + 1) * (MaxZ - MinZ + 1);
    }

    /// <summary>
    /// Greedily merges solid cells into as few boxes as it can: a run along X, widened along Y while whole rows
    /// match, then thickened along Z while whole layers match. Used to give structures and falling pieces
    /// box colliders (solid, so nothing falls through, and a hollow room stays hollow).
    /// </summary>
    public static class BoxMerger
    {
        /// <summary>
        /// Boxes covering the solid cells of <paramref name="cells"/> (x fastest) inside the cell range
        /// [min, max] (inclusive). <paramref name="coarse"/> 2 merges at half resolution: a 2x2x2 group counts as
        /// solid when at least half of it is, and boxes come out in whole groups.
        /// </summary>
        public static List<CellBox> Merge(ReadOnlySpan<byte> cells, int sizeX, int sizeY, int sizeZ,
            int minX, int minY, int minZ, int maxX, int maxY, int maxZ, int coarse = 1)
        {
            var boxes = new List<CellBox>();
            minX = Math.Max(minX, 0); minY = Math.Max(minY, 0); minZ = Math.Max(minZ, 0);
            maxX = Math.Min(maxX, sizeX - 1); maxY = Math.Min(maxY, sizeY - 1); maxZ = Math.Min(maxZ, sizeZ - 1);
            if (maxX < minX || maxY < minY || maxZ < minZ) return boxes;
            coarse = Math.Max(coarse, 1);

            int w = (maxX - minX) / coarse + 1, h = (maxY - minY) / coarse + 1, d = (maxZ - minZ) / coarse + 1;
            var solid = new bool[w * h * d];
            for (int cz = 0; cz < d; cz++)
            for (int cy = 0; cy < h; cy++)
            for (int cx = 0; cx < w; cx++)
            {
                int count = 0, total = 0;
                for (int dz = 0; dz < coarse; dz++)
                for (int dy = 0; dy < coarse; dy++)
                for (int dx = 0; dx < coarse; dx++)
                {
                    int x = minX + cx * coarse + dx, y = minY + cy * coarse + dy, z = minZ + cz * coarse + dz;
                    if (x > maxX || y > maxY || z > maxZ) continue;
                    total++;
                    if (cells[x + sizeX * (y + sizeY * z)] != 0) count++;
                }
                solid[cx + w * (cy + h * cz)] = coarse == 1 ? count > 0 : count * 2 >= total && count > 0;
            }

            for (int z = 0; z < d; z++)
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!solid[x + w * (y + h * z)]) continue;
                int x1 = x;
                while (x1 + 1 < w && solid[x1 + 1 + w * (y + h * z)]) x1++;
                int y1 = y;
                while (y1 + 1 < h && RowSolid(solid, w, h, x, x1, y1 + 1, z)) y1++;
                int z1 = z;
                while (z1 + 1 < d && LayerSolid(solid, w, h, x, x1, y, y1, z1 + 1)) z1++;
                for (int zz = z; zz <= z1; zz++)
                for (int yy = y; yy <= y1; yy++)
                for (int xx = x; xx <= x1; xx++)
                    solid[xx + w * (yy + h * zz)] = false;
                boxes.Add(new CellBox(minX + x * coarse, minY + y * coarse, minZ + z * coarse,
                    Math.Min(minX + (x1 + 1) * coarse - 1, maxX), Math.Min(minY + (y1 + 1) * coarse - 1, maxY),
                    Math.Min(minZ + (z1 + 1) * coarse - 1, maxZ)));
            }
            return boxes;
        }

        private static bool RowSolid(bool[] solid, int w, int h, int x0, int x1, int y, int z)
        {
            for (int x = x0; x <= x1; x++)
                if (!solid[x + w * (y + h * z)]) return false;
            return true;
        }

        private static bool LayerSolid(bool[] solid, int w, int h, int x0, int x1, int y0, int y1, int z)
        {
            for (int y = y0; y <= y1; y++)
                if (!RowSolid(solid, w, h, x0, x1, y, z)) return false;
            return true;
        }
    }
}
