using Engine.Animation;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>One mesh part of an imported model: its triangles as <see cref="GenMesh"/> has them, and what else to keep.</summary>
    public sealed class ImportedPart
    {
        public GenMesh Mesh;
        public Vector3[] Tangents, Binormals;
        /// <summary>Where the model's own bones put the mesh; identity for a file whose transforms were built in.</summary>
        public Matrix Place = Matrix.Identity;
        public Effect Effect;
    }

    /// <summary>
    /// What an imported model was before a .rig: read from its buffers once, on the game thread. Not changed after, so
    /// a document can check itself against it on any thread.
    /// </summary>
    public sealed class ImportedModel
    {
        public string Key;
        public readonly List<ImportedPart> Parts = new List<ImportedPart>();
        /// <summary>The skeleton the file brought, or null: then a .rig gives it one.</summary>
        public SkinningData Skeleton;

        /// <summary>The names a .rig calls the meshes by.</summary>
        public IReadOnlyList<string> Meshes => Parts.Select(p => p.Mesh.Part).Distinct().ToList();

        public BoundingBox Bounds(Matrix transform)
        {
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            foreach (ImportedPart part in Parts)
                foreach (Vector3 position in part.Mesh.Positions)
                {
                    Vector3 p = Vector3.Transform(position, transform);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            return Parts.Count == 0 ? new BoundingBox(Vector3.Zero, Vector3.Zero) : new BoundingBox(min, max);
        }

        /// <summary>Game thread only. Two meshes with one name become Name and Name#2.</summary>
        public static ImportedModel Read(string key, Model model)
        {
            var result = new ImportedModel { Key = key, Skeleton = model.Tag as SkinningData };
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var absolute = new Matrix[model.Bones.Count];
            model.CopyAbsoluteBoneTransformsTo(absolute);
            foreach (ModelMesh mesh in model.Meshes)
            {
                string stem = string.IsNullOrWhiteSpace(mesh.Name) ? "mesh" : mesh.Name, name = stem;
                for (int n = 2; !taken.Add(name); n++) name = stem + "#" + n;
                foreach (ModelMeshPart part in mesh.MeshParts)
                    if (Read(name, part) is { } read)
                    {
                        if (result.Skeleton == null && mesh.ParentBone != null) read.Place = absolute[mesh.ParentBone.Index];
                        result.Parts.Add(read);
                    }
            }
            return result;
        }

        private static ImportedPart Read(string name, ModelMeshPart part)
        {
            int count = part.NumVertices, stride = part.VertexBuffer.VertexDeclaration.VertexStride;
            if (count == 0 || part.PrimitiveCount == 0) return null;
            var bytes = new byte[count * stride];
            part.VertexBuffer.GetData(part.VertexOffset * stride, bytes, 0, bytes.Length);

            var mesh = new GenMesh
            {
                Part = name, Material = "", Positions = new Vector3[count], Normals = new Vector3[count], Uvs = new Vector2[count],
            };
            var result = new ImportedPart { Mesh = mesh, Tangents = new Vector3[count], Binormals = new Vector3[count], Effect = part.Effect };
            byte[] indices = null;
            Vector4[] weights = null;
            foreach (VertexElement element in part.VertexBuffer.VertexDeclaration.GetVertexElements())
            {
                if (element.UsageIndex != 0) continue;
                for (int i = 0; i < count; i++)
                {
                    int at = i * stride + element.Offset;
                    float F(int k) => BitConverter.ToSingle(bytes, at + k * 4);
                    bool vector3 = element.VertexElementFormat == VertexElementFormat.Vector3;
                    switch (element.VertexElementUsage)
                    {
                        case VertexElementUsage.Position when vector3: mesh.Positions[i] = new Vector3(F(0), F(1), F(2)); break;
                        case VertexElementUsage.Normal when vector3: mesh.Normals[i] = new Vector3(F(0), F(1), F(2)); break;
                        case VertexElementUsage.Tangent when vector3: result.Tangents[i] = new Vector3(F(0), F(1), F(2)); break;
                        case VertexElementUsage.Binormal when vector3: result.Binormals[i] = new Vector3(F(0), F(1), F(2)); break;
                        case VertexElementUsage.TextureCoordinate when element.VertexElementFormat == VertexElementFormat.Vector2:
                            mesh.Uvs[i] = new Vector2(F(0), F(1));
                            break;
                        case VertexElementUsage.BlendIndices when element.VertexElementFormat == VertexElementFormat.Byte4:
                            indices ??= new byte[count * 4];
                            Array.Copy(bytes, at, indices, i * 4, 4);
                            break;
                        case VertexElementUsage.BlendWeight when element.VertexElementFormat == VertexElementFormat.Vector4:
                            weights ??= new Vector4[count];
                            weights[i] = new Vector4(F(0), F(1), F(2), F(3));
                            break;
                    }
                }
            }
            mesh.BoneIndices = indices;
            mesh.BoneWeights = weights;

            mesh.Indices = new int[part.PrimitiveCount * 3];
            if (part.IndexBuffer.IndexElementSize == IndexElementSize.SixteenBits)
            {
                var narrow = new ushort[mesh.Indices.Length];
                part.IndexBuffer.GetData(part.StartIndex * 2, narrow, 0, narrow.Length);
                for (int i = 0; i < narrow.Length; i++) mesh.Indices[i] = narrow[i];
            }
            else part.IndexBuffer.GetData(part.StartIndex * 4, mesh.Indices, 0, mesh.Indices.Length);
            // Importer models are wound clockwise; a GenMesh is counter-clockwise.
            for (int i = 0; i + 2 < mesh.Indices.Length; i += 3) (mesh.Indices[i + 1], mesh.Indices[i + 2]) = (mesh.Indices[i + 2], mesh.Indices[i + 1]);
            return result;
        }
    }
}
