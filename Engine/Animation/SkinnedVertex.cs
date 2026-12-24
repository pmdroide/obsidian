using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;

namespace Engine.Animation
{
    /// <summary>
    /// A rigged generated model's vertex: the G-buffer's layout (<see cref="Voxels.VoxelVertex"/>) followed by the
    /// blend channels <see cref="SkinnedMeshInstance"/> reads.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct SkinnedVertex : IVertexType
    {
        public Vector3 Position;
        public Vector3 Normal;
        public Vector2 TextureCoordinate;
        public Vector3 Tangent;
        public Vector3 Binormal;
        public Byte4 BlendIndices;
        public Vector4 BlendWeight;

        public static readonly VertexDeclaration Declaration = new VertexDeclaration(
            new VertexElement(0, VertexElementFormat.Vector3, VertexElementUsage.Position, 0),
            new VertexElement(12, VertexElementFormat.Vector3, VertexElementUsage.Normal, 0),
            new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
            new VertexElement(32, VertexElementFormat.Vector3, VertexElementUsage.Tangent, 0),
            new VertexElement(44, VertexElementFormat.Vector3, VertexElementUsage.Binormal, 0),
            new VertexElement(56, VertexElementFormat.Byte4, VertexElementUsage.BlendIndices, 0),
            new VertexElement(60, VertexElementFormat.Vector4, VertexElementUsage.BlendWeight, 0));

        VertexDeclaration IVertexType.VertexDeclaration => Declaration;
    }
}
