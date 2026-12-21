using Engine.Voxels;

namespace Engine.Destruction
{
    /// <summary>
    /// What a block is made of, for destruction: how hard it is to break, how heavy it is and how much load it
    /// takes. These are game values, far weaker than the real materials, so buildings stand close to their limit.
    /// Keep every number here: tuning happens in this one table (and per structure through StrengthScale).
    /// </summary>
    public readonly record struct StructureMaterial(
        float Toughness, float Density, float CrushStrength, float HangStrength, float MaxSpan)
    {
        /// <summary>Weight of one voxel of this material, in kg.</summary>
        public float VoxelMass(float voxelSize) => Density * voxelSize * voxelSize * voxelSize;
    }

    /// <summary>The material table, keyed by <see cref="VoxelBlock"/>. Strengths are in pascals, spans in metres.</summary>
    public static class StructureMaterials
    {
        private const float MPa = 1_000_000f;

        private static readonly StructureMaterial[] Table = Build();

        private static StructureMaterial[] Build()
        {
            var table = new StructureMaterial[VoxelBlocks.Count];
            // A block with no entry behaves like dirt: weak, light and quickly broken.
            for (int i = 0; i < table.Length; i++) table[i] = new StructureMaterial(1, 1500, 0.2f * MPa, 0.05f * MPa, 1);

            void Set(VoxelBlock block, float toughness, float density, float crush, float hang, float span) =>
                table[(int)block] = new StructureMaterial(toughness, density, crush * MPa, hang * MPa, span);

            Set(VoxelBlock.Plaster, 1, 900, 0.3f, 0.1f, 1.0f);
            Set(VoxelBlock.Wood, 2, 600, 1.0f, 0.6f, 3.0f);
            Set(VoxelBlock.Planks, 2, 600, 1.0f, 0.6f, 3.0f);
            Set(VoxelBlock.RoofTile, 1.5f, 1400, 0.4f, 0.1f, 1.5f);
            Set(VoxelBlock.Brick, 3, 1800, 0.9f, 0.15f, 1.5f);
            Set(VoxelBlock.Concrete, 4, 2400, 1.6f, 0.5f, 3.5f);
            Set(VoxelBlock.Metal, 8, 7800, 12f, 8f, 8f);
            Set(VoxelBlock.Stone, 4, 2400, 1.6f, 0.5f, 3.5f);
            Set(VoxelBlock.Lamp, 1, 900, 0.3f, 0.3f, 1.0f);
            Set(VoxelBlock.Leaves, 0.5f, 200, 0.05f, 0.05f, 0.5f);
            return table;
        }

        /// <summary>Properties of a block; Air gets the weakest entry (nobody asks for it).</summary>
        public static StructureMaterial Of(VoxelBlock block) => Table[(int)block < Table.Length ? (int)block : 0];

        public static StructureMaterial Of(byte block) => Table[block < Table.Length ? block : 0];

        /// <summary>The power a punch or blast needs to break a block (scaled by the structure's ToughnessScale).</summary>
        public static float Toughness(VoxelBlock block) => Of(block).Toughness;
    }
}
