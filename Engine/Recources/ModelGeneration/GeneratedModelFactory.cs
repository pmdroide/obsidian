using Engine.Animation;
using Engine.Editor;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;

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

        // Beside the model, not in Model.Tag: that belongs to the skeleton (SkinningData.From).
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Model, Buffers> Built = new();

        private static Buffers Of(ModelDefinition definition) =>
            definition?.Model != null && Built.TryGetValue(definition.Model, out Buffers buffers) ? buffers : null;

        /// <summary>The base colour texture of a painted model built in memory, or null.</summary>
        public static Texture2D PaintTexture(ModelDefinition definition) => Of(definition)?.PaintColor;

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
            // The preview keeps one mesh per part: highlighting and painting go by name.
            ModelDefinition definition = build.Bones.Count == 0
                ? CreateModel(graphics, assets, build.Meshes, build.Material, build.Bounds(), textures)
                : Create(graphics, assets, preview ? build.Meshes : Merge(build.Meshes), build.Material, build.Bounds(),
                    textures, Skeleton(build.Bones, build.Spec.Clips));
            Of(definition).Owned.AddRange(textures);
            Of(definition).PaintColor = textures.FirstOrDefault();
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
            Func<string, ModelMaterialSpec> materialOf, BoundingBox bounds, IReadOnlyList<Texture2D> painted = null) =>
            Create(graphics, assets, sources, materialOf, bounds, painted, null);

        // With a skeleton the meshes get blend channels and the model carries the SkinningData in its Tag.
        private static ModelDefinition Create(GraphicsDevice graphics, Assets assets, IReadOnlyList<GenMesh> sources,
            Func<string, ModelMaterialSpec> materialOf, BoundingBox bounds, IReadOnlyList<Texture2D> painted, SkinningData skeleton)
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
                VertexBuffer vertexBuffer;
                if (skeleton == null)
                {
                    vertexBuffer = new VertexBuffer(graphics, VoxelVertex.Declaration, vertices.Length, BufferUsage.None);
                    vertexBuffer.SetData(vertices);
                }
                else
                {
                    vertexBuffer = new VertexBuffer(graphics, SkinnedVertex.Declaration, vertices.Length, BufferUsage.None);
                    vertexBuffer.SetData(Skinned(vertices, source));
                }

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
                BoundingSphere sphere = BoundingSphere.CreateFromPoints(source.Positions);
                // Posing moves a skinned mesh past its rest bounds; do not cull it early.
                if (skeleton != null) sphere.Radius *= 1.5f;
                var mesh = new ModelMesh(graphics, new List<ModelMeshPart> { part })
                {
                    Name = source.Part,
                    ParentBone = root,
                    BoundingSphere = sphere,
                };
                meshes.Add(mesh);
                parts.Add((part, material));
            }

            // Effects can only be set once a part belongs to its mesh.
            foreach (var (part, material) in parts) part.Effect = material;

            var model = new Model(graphics, new List<ModelBone> { root }, meshes) { Tag = skeleton };
            Built.Add(model, owned);
            return new ModelDefinition(model, bounds);
        }

        /// <summary>The model a .rig is for, with the rig's weights in it. The import itself is not touched.</summary>
        public static SkinningData ImportedSkeleton(ImportedModel source, ModelBuildResult build)
        {
            if (source.Skeleton is not { } own) return build.Bones.Count > 0 ? Skeleton(build.Bones, build.Spec.Clips) : null;
            // Its own bones and clips, and the ones made here.
            var skeleton = new SkinningData
            {
                BoneNames = own.BoneNames, ParentIndices = own.ParentIndices, BindPose = own.BindPose,
                InverseBindPose = own.InverseBindPose, RootTransform = own.RootTransform,
            };
            skeleton.Clips = own.Clips.Concat(build.Spec.Clips.Select(c => ClipBaker.Bake(c, skeleton))).ToArray();
            return skeleton;
        }

        /// <summary>A copy of an imported model's meshes as a .rig builds them; each keeps its own material.</summary>
        public static ModelDefinition CreateImported(GraphicsDevice graphics, ImportedModel source, ModelBuildResult build)
        {
            SkinningData skeleton = ImportedSkeleton(source, build);
            var owned = new Buffers();
            var root = new ModelBone { Name = "root", Transform = Matrix.Identity, ModelTransform = Matrix.Identity, Index = 0 };
            var meshes = new List<ModelMesh>();
            var parts = new List<(ModelMeshPart part, Effect effect)>();
            for (int m = 0; m < source.Parts.Count && m < build.Meshes.Count; m++)
            {
                ImportedPart original = source.Parts[m];
                GenMesh mesh = build.Meshes[m];
                var vertices = new VoxelVertex[mesh.Positions.Length];
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = new VoxelVertex
                    {
                        Position = mesh.Positions[i],
                        Normal = mesh.Normals[i],
                        TextureCoordinate = mesh.Uvs[i],
                        Tangent = Vector3.TransformNormal(original.Tangents[i], build.Turn),
                        Binormal = Vector3.TransformNormal(original.Binormals[i], build.Turn),
                    };
                bool skinned = skeleton != null && mesh.BoneIndices != null;
                var vertexBuffer = new VertexBuffer(graphics, skinned ? SkinnedVertex.Declaration : VoxelVertex.Declaration,
                    vertices.Length, BufferUsage.None);
                if (skinned) vertexBuffer.SetData(Skinned(vertices, mesh));
                else vertexBuffer.SetData(vertices);

                var indices = new int[mesh.Indices.Length];
                for (int i = 0; i < indices.Length; i += 3)
                    (indices[i], indices[i + 1], indices[i + 2]) = (mesh.Indices[i], mesh.Indices[i + 2], mesh.Indices[i + 1]);
                bool narrow = vertices.Length <= ushort.MaxValue;
                var indexBuffer = new IndexBuffer(graphics, narrow ? IndexElementSize.SixteenBits : IndexElementSize.ThirtyTwoBits,
                    indices.Length, BufferUsage.None);
                if (narrow) indexBuffer.SetData(Array.ConvertAll(indices, i => (ushort)i));
                else indexBuffer.SetData(indices);
                owned.Owned.Add(vertexBuffer);
                owned.Owned.Add(indexBuffer);

#pragma warning disable CS0618
                var part = new ModelMeshPart
#pragma warning restore CS0618
                {
                    VertexBuffer = vertexBuffer, IndexBuffer = indexBuffer,
                    NumVertices = vertices.Length, PrimitiveCount = indices.Length / 3,
                };
                BoundingSphere sphere = BoundingSphere.CreateFromPoints(mesh.Positions);
                if (skinned) sphere.Radius *= 1.5f;
                meshes.Add(new ModelMesh(graphics, new List<ModelMeshPart> { part })
                    { Name = mesh.Part, ParentBone = root, BoundingSphere = sphere });

                Effect effect = original.Effect;
                if (effect is BasicEffect basic)
                {
                    var material = new MaterialEffect(basic) { DiffuseColor = basic.DiffuseColor };
                    if (basic.TextureEnabled && basic.Texture != null) material.AlbedoMap = basic.Texture;
                    owned.Owned.Add(material);
                    effect = material;
                }
                parts.Add((part, effect));
            }
            foreach (var (part, effect) in parts) part.Effect = effect;

            var model = new Model(graphics, new List<ModelBone> { root }, meshes) { Tag = skeleton };
            Built.Add(model, owned);
            return new ModelDefinition(model, build.Bounds());
        }

        /// <summary>Lets an Animator take clips from a rigged model by its content path.</summary>
        public static void Remember(string assetPath, Model model)
        {
            if (assetPath == null) return;
            lock (Skinnable)
                if (model?.Tag is SkinningData) Skinnable[assetPath] = new WeakReference<Model>(model);
                else Skinnable.Remove(assetPath);
        }

        /// <summary>A skeleton with translation-only binds, so clips retarget without bone roll.</summary>
        public static SkinningData Skeleton(IReadOnlyList<RigBone> bones, IReadOnlyList<ClipSpec> clips = null)
        {
            var skeleton = new SkinningData
            {
                BoneNames = bones.Select(b => b.Name).ToArray(),
                ParentIndices = bones.Select(b => b.Parent).ToArray(),
                BindPose = new Matrix[bones.Count],
                InverseBindPose = new Matrix[bones.Count],
            };
            for (int i = 0; i < bones.Count; i++)
            {
                RigBone bone = bones[i];
                skeleton.BindPose[i] = Matrix.CreateTranslation(bone.Parent < 0 ? bone.Head : bone.Head - bones[bone.Parent].Head);
                skeleton.InverseBindPose[i] = Matrix.CreateTranslation(-bone.Head);
            }
            if (clips != null) skeleton.Clips = clips.Select(c => ClipBaker.Bake(c, skeleton)).ToArray();
            return skeleton;
        }

        private static SkinnedVertex[] Skinned(VoxelVertex[] vertices, GenMesh mesh)
        {
            var result = new SkinnedVertex[vertices.Length];
            for (int i = 0; i < result.Length; i++)
                result[i] = new SkinnedVertex
                {
                    Position = vertices[i].Position,
                    Normal = vertices[i].Normal,
                    TextureCoordinate = vertices[i].TextureCoordinate,
                    Tangent = vertices[i].Tangent,
                    Binormal = vertices[i].Binormal,
                    BlendIndices = new Byte4(mesh.BoneIndices[i * 4], mesh.BoneIndices[i * 4 + 1],
                        mesh.BoneIndices[i * 4 + 2], mesh.BoneIndices[i * 4 + 3]),
                    BlendWeight = mesh.BoneWeights[i],
                };
            return result;
        }

        // One mesh per material (and painted or not), so a character is not drawn as 40 meshes.
        private static List<GenMesh> Merge(IReadOnlyList<GenMesh> meshes) =>
            meshes.Where(m => m.Indices.Length > 0).GroupBy(m => (m.Material, m.Painted)).Select(group =>
            {
                var indices = new List<int>();
                int offset = 0;
                foreach (GenMesh mesh in group)
                {
                    foreach (int i in mesh.Indices) indices.Add(i + offset);
                    offset += mesh.Positions.Length;
                }
                return new GenMesh
                {
                    Part = group.Key.Painted ? group.Key.Material + "_painted" : group.Key.Material,
                    Material = group.Key.Material,
                    Painted = group.Key.Painted,
                    Positions = group.SelectMany(m => m.Positions).ToArray(),
                    Normals = group.SelectMany(m => m.Normals).ToArray(),
                    Uvs = group.SelectMany(m => m.Uvs).ToArray(),
                    Indices = indices.ToArray(),
                    BoneIndices = group.SelectMany(m => m.BoneIndices).ToArray(),
                    BoneWeights = group.SelectMany(m => m.BoneWeights).ToArray(),
                };
            }).ToList();

        // Rigged models by content path, so an Animator can take another one's clips. Weak: replaced ones can go.
        private static readonly Dictionary<string, WeakReference<Model>> Skinnable =
            new Dictionary<string, WeakReference<Model>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The rigged generated model built for a content path, or null.</summary>
        public static Model FindSkeleton(string assetPath)
        {
            lock (Skinnable)
                return assetPath != null && Skinnable.TryGetValue(assetPath, out var reference) &&
                       reference.TryGetTarget(out Model model) ? model : null;
        }

        /// <summary>
        /// Finishes an imported (or re-registered) generated model: spec materials for a static one, and for a rigged
        /// one a skinned model built from the spec in place of the OBJ's, under the same definition.
        /// </summary>
        public static void Complete(Assets assets, ModelDefinition definition, ModelBuildResult build, string key)
        {
            if (definition == null) return;
            bool rigged = build.Bones.Count > 0 && build.Meshes.Count > 0;
            if (definition.AssetPath != null)
                lock (Skinnable) Skinnable.Remove(definition.AssetPath);
            if (!rigged)
            {
                ApplyMaterials(assets, definition, build, key);
                return;
            }

            definition.Model = Create(assets.GraphicsDevice, assets, Merge(build.Meshes), build.Material, build.Bounds(),
                BuiltTextures(assets, build, key), Skeleton(build.Bones, build.Spec.Clips)).Model;
            if (definition.AssetPath != null)
                lock (Skinnable) Skinnable[definition.AssetPath] = new WeakReference<Model>(definition.Model);
        }

        private static Texture2D[] BuiltTextures(Assets assets, ModelBuildResult build, string key)
        {
            if (build.Paint == null || key == null) return null;
            try { return TextureNames(key).Select(n => assets.Content.Load<Texture2D>(n)).ToArray(); }
            catch (Exception ex) { EditorBridge.Log($"ModelGen: '{key}' has no built paint textures: {ex.Message}"); }
            return null;
        }

        public static void Dispose(ModelDefinition definition)
        {
            if (Of(definition) is not { } buffers) return;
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
            MaterialEffect material = assets.MakeMaterial(spec.Color, spec.Roughness, spec.Metallic, emissiveStrength: spec.Emissive);
            // The strength alone draws nothing: the renderer picks glowing surfaces by their type.
            if (spec.Emissive > 0) material.Type = MaterialEffect.MaterialTypes.Emissive;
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
            Texture2D[] maps = BuiltTextures(assets, build, key);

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
