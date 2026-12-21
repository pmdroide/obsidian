using Engine.Editor;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Makes drawable models from a build without the content pipeline: one mesh per part, in the G-buffer's vertex
    /// layout, wound clockwise like the importer's models. Also gives generated models their spec materials.
    /// </summary>
    public static class GeneratedModelFactory
    {
        private sealed class Buffers
        {
            public readonly List<IDisposable> Owned = new List<IDisposable>();
            public Texture2D PaintColor;
        }

        /// <summary>The base colour texture of a painted model built in memory, or null.</summary>
        public static Texture2D PaintTexture(ModelDefinition definition) => (definition?.Model?.Tag as Buffers)?.PaintColor;

        /// <summary>Game thread. Free it with <see cref="Dispose"/> once nothing draws it any more.</summary>
        /// <param name="paintFolders">Where the files of brush layers may be.</param>
        public static ModelDefinition CreateModel(GraphicsDevice graphics, Assets assets, ModelBuildResult build,
            IReadOnlyList<string> paintFolders = null, bool preview = false)
        {
            var textures = new List<Texture2D>();
            if (build.Textures(paintFolders) is { } images)
            {
                bool pixel = build.Paint.Texture.Pixel;
                foreach (Color[] map in new[] { images.Base, images.Roughness, images.Metallic })
                    // The preview samples pixel art sharp and writes strokes straight into the texture: one level, true size.
                    textures.Add(Upload(graphics, ModelPainter.Enlarge(images.Width, images.Height, map, pixel && !preview), !preview));
            }
            ModelDefinition definition = CreateModel(graphics, assets, build.Meshes, build.Material, build.Bounds(), textures);
            ((Buffers)definition.Model.Tag).Owned.AddRange(textures);
            ((Buffers)definition.Model.Tag).PaintColor = textures.FirstOrDefault();
            return definition;
        }

        // With all its mip levels, each the average of the one above.
        private static Texture2D Upload(GraphicsDevice graphics, PaintImage image, bool mipmaps)
        {
            var texture = new Texture2D(graphics, image.Width, image.Height, mipmaps, SurfaceFormat.Color);
            Color[] pixels = image.Pixels;
            int width = image.Width, height = image.Height;
            for (int level = 0; level < texture.LevelCount; level++)
            {
                texture.SetData(level, null, pixels, 0, width * height);
                int w = Math.Max(1, width / 2), h = Math.Max(1, height / 2);
                var half = new Color[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int x0 = Math.Min(x * 2, width - 1), x1 = Math.Min(x * 2 + 1, width - 1);
                        int y0 = Math.Min(y * 2, height - 1) * width, y1 = Math.Min(y * 2 + 1, height - 1) * width;
                        Color a = pixels[y0 + x0], b = pixels[y0 + x1], c = pixels[y1 + x0], d = pixels[y1 + x1];
                        half[y * w + x] = new Color((a.R + b.R + c.R + d.R + 2) / 4, (a.G + b.G + c.G + d.G + 2) / 4,
                            (a.B + b.B + c.B + d.B + 2) / 4, 255);
                    }
                (pixels, width, height) = (half, w, h);
            }
            return texture;
        }

        public static ModelDefinition CreateModel(GraphicsDevice graphics, Assets assets, IReadOnlyList<GenMesh> sources,
            Func<string, ModelMaterialSpec> materialOf, BoundingBox bounds, IReadOnlyList<Texture2D> painted = null)
        {
            var owned = new Buffers();
            var materials = new Dictionary<(string, bool), MaterialEffect>();
            var root = new ModelBone { Name = "root", Transform = Matrix.Identity, ModelTransform = Matrix.Identity, Index = 0 };
            var meshes = new List<ModelMesh>();
            var parts = new List<(ModelMeshPart part, MaterialEffect material)>();

            foreach (GenMesh source in sources)
            {
                if (source.Indices.Length == 0) continue;
                bool textured = source.Painted && painted is { Count: 3 };
                if (!materials.TryGetValue((source.Material, textured), out MaterialEffect material))
                {
                    materials[(source.Material, textured)] = material = CreateMaterial(assets, materialOf(source.Material));
                    if (textured) Paint(material, painted[0], painted[1], painted[2]);
                    owned.Owned.Add(material);
                }

                VoxelVertex[] vertices = Vertices(source);
                // Not WriteOnly: physics, picking and the light baker read the buffers back.
                var vertexBuffer = new VertexBuffer(graphics, VoxelVertex.Declaration, vertices.Length, BufferUsage.None);
                vertexBuffer.SetData(vertices);

                var indices = new int[source.Indices.Length];
                for (int i = 0; i < indices.Length; i += 3)
                {
                    indices[i] = source.Indices[i];
                    indices[i + 1] = source.Indices[i + 2];
                    indices[i + 2] = source.Indices[i + 1];
                }
                IndexBuffer indexBuffer;
                if (vertices.Length <= ushort.MaxValue)
                {
                    indexBuffer = new IndexBuffer(graphics, IndexElementSize.SixteenBits, indices.Length, BufferUsage.None);
                    indexBuffer.SetData(Array.ConvertAll(indices, i => (ushort)i));
                }
                else
                {
                    indexBuffer = new IndexBuffer(graphics, IndexElementSize.ThirtyTwoBits, indices.Length, BufferUsage.None);
                    indexBuffer.SetData(indices);
                }
                owned.Owned.Add(vertexBuffer);
                owned.Owned.Add(indexBuffer);

                // MonoGame marks this constructor obsolete, but it is the only way outside the content pipeline.
#pragma warning disable CS0618
                var part = new ModelMeshPart
#pragma warning restore CS0618
                {
                    VertexBuffer = vertexBuffer,
                    IndexBuffer = indexBuffer,
                    NumVertices = vertices.Length,
                    PrimitiveCount = indices.Length / 3,
                };
                var mesh = new ModelMesh(graphics, new List<ModelMeshPart> { part })
                {
                    Name = source.Part,
                    ParentBone = root,
                    BoundingSphere = BoundingSphere.CreateFromPoints(source.Positions),
                };
                meshes.Add(mesh);
                parts.Add((part, material));
            }

            // Effects can only be set once a part belongs to its mesh.
            foreach (var (part, material) in parts) part.Effect = material;

            var model = new Model(graphics, new List<ModelBone> { root }, meshes) { Tag = owned };
            return new ModelDefinition(model, bounds);
        }

        public static void Dispose(ModelDefinition definition)
        {
            if (definition?.Model?.Tag is not Buffers buffers) return;
            foreach (IDisposable item in buffers.Owned) item.Dispose();
            buffers.Owned.Clear();
        }

        private static VoxelVertex[] Vertices(GenMesh mesh)
        {
            int count = mesh.Positions.Length;
            var tangents = new Vector3[count];
            var binormals = new Vector3[count];
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                int a = mesh.Indices[t], b = mesh.Indices[t + 1], c = mesh.Indices[t + 2];
                Vector3 e1 = mesh.Positions[b] - mesh.Positions[a], e2 = mesh.Positions[c] - mesh.Positions[a];
                Vector2 d1 = mesh.Uvs[b] - mesh.Uvs[a], d2 = mesh.Uvs[c] - mesh.Uvs[a];
                float determinant = d1.X * d2.Y - d2.X * d1.Y;
                if (MathF.Abs(determinant) < 1e-12f) continue;
                Vector3 tangent = (e1 * d2.Y - e2 * d1.Y) / determinant;
                Vector3 binormal = (e2 * d1.X - e1 * d2.X) / determinant;
                foreach (int i in new[] { a, b, c })
                {
                    tangents[i] += tangent;
                    binormals[i] += binormal;
                }
            }

            var vertices = new VoxelVertex[count];
            for (int i = 0; i < count; i++)
            {
                Vector3 normal = mesh.Normals[i];
                // At right angles to the normal; any perpendicular where the UVs give none.
                Vector3 tangent = tangents[i] - normal * Vector3.Dot(normal, tangents[i]);
                if (tangent.LengthSquared() < 1e-10f)
                    tangent = Vector3.Cross(MathF.Abs(normal.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY, normal);
                tangent.Normalize();
                Vector3 binormal = Vector3.Cross(normal, tangent);
                if (Vector3.Dot(binormal, binormals[i]) < 0) binormal = -binormal;
                vertices[i] = new VoxelVertex
                {
                    Position = mesh.Positions[i],
                    Normal = normal,
                    TextureCoordinate = mesh.Uvs[i],
                    Tangent = tangent,
                    Binormal = binormal,
                };
            }
            return vertices;
        }

        /// <summary>The engine material for a spec material; a linked .mat wins over the plain values.</summary>
        public static MaterialEffect CreateMaterial(Assets assets, ModelMaterialSpec spec)
        {
            MaterialEffect material = assets.MakeMaterial(spec.Color, spec.Roughness, spec.Metallic);
            if (string.IsNullOrEmpty(spec.Mat)) return material;

            MaterialAsset asset = MaterialAsset.Load(spec.Mat);
            if (asset == null)
            {
                EditorBridge.Log($"ModelGen: material asset '{spec.Mat}' not found; using the spec's colour");
                return material;
            }
            asset.CreateSettings().ApplyTo(material, assets.Content);
            // Shared by every copy of the model, so it may batch with equal materials.
            material.IsInstanceMaterial = false;
            return material;
        }

        /// <summary>
        /// Gives a generated model's mesh parts their spec materials, matching mesh names to part names (MTL cannot
        /// carry roughness or metallic).
        /// </summary>
        /// <param name="key">The imported model's key, to find the textures built beside it.</param>
        public static void ApplyMaterials(Assets assets, ModelDefinition definition, ModelBuildResult build, string key = null)
        {
            if (definition?.Model == null) return;
            var byPart = build.Meshes.ToDictionary(m => m.Part, StringComparer.Ordinal);
            var materials = new Dictionary<(string, bool), MaterialEffect>();
            Texture2D[] maps = null;
            if (build.Paint != null && key != null)
            {
                try { maps = TextureNames(key).Select(n => assets.Content.Load<Texture2D>(n)).ToArray(); }
                catch (Exception ex) { EditorBridge.Log($"ModelGen: '{key}' has no built paint textures: {ex.Message}"); }
            }

            int index = 0;
            foreach (ModelMesh mesh in definition.Model.Meshes)
            {
                if (mesh.Name == null || !byPart.TryGetValue(mesh.Name, out GenMesh source))
                    source = index < build.Meshes.Count ? build.Meshes[index] : null;
                index++;
                string name = source?.Material ?? ModelSpec.DefaultMaterial;
                bool textured = maps != null && source is { Painted: true };
                if (!materials.TryGetValue((name, textured), out MaterialEffect material))
                {
                    materials[(name, textured)] = material = CreateMaterial(assets, build.Material(name));
                    if (textured) Paint(material, maps[0], maps[1], maps[2]);
                }
                foreach (ModelMeshPart part in mesh.MeshParts) part.Effect = material;
            }
        }

        public static readonly string[] TextureSuffixes = { "_BaseColor", "_Roughness", "_Metallic" };

        /// <summary>Content names of an imported model's paint textures.</summary>
        public static IEnumerable<string> TextureNames(string key) =>
            TextureSuffixes.Select(s => $"GameObjects/Models/{key}/{key}{s}");

        private static void Paint(MaterialEffect material, Texture2D color, Texture2D roughness, Texture2D metallic)
        {
            material.DiffuseColor = Vector3.One;
            material.AlbedoMap = color;
            material.RoughnessMap = roughness;
            material.MetallicMap = metallic;
        }
    }
}
