using Engine.Animation;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>Writes a build as a binary FBX: Z up, metres. Pure CPU: any thread.</summary>
    public static class FbxWriter
    {
        /// <summary>FBX key times per second.</summary>
        public const long TicksPerSecond = 46186158000;

        /// <returns>The files written: the FBX and the textures beside it.</returns>
        public static IReadOnlyList<string> Write(ModelBuildResult build, SkinningData skeleton, string path,
            IReadOnlyList<string> paintFolders = null)
        {
            var file = new FbxFile(build, skeleton, path);
            file.AddTextures(paintFolders);
            file.AddMaterials();
            file.AddBones();
            file.AddMeshes();
            file.AddBindPose();
            file.AddClips();

            // Everything is written aside first: a failed export leaves the old files as they were.
            var pending = file.Pictures.ToList();
            pending.Add((path, FbxBinary.Encode(file.Document())));
            try
            {
                foreach (var (target, bytes) in pending) File.WriteAllBytes(target + ".tmp", bytes);
                // The FBX first: it is the one most likely to be locked by another program.
                for (int i = pending.Count - 1; i >= 0; i--)
                    File.Move(pending[i].path + ".tmp", pending[i].path, overwrite: true);
            }
            finally
            {
                foreach (var (target, _) in pending)
                    if (File.Exists(target + ".tmp")) File.Delete(target + ".tmp");
            }
            return pending.Select(p => p.path).Reverse().ToList();
        }

        private sealed class FbxFile
        {
            private readonly ModelBuildResult _build;
            private readonly SkinningData _skeleton;
            private readonly string _path;

            private readonly FbxNode _objects = new FbxNode("Objects");
            private readonly FbxNode _connections = new FbxNode("Connections");
            private readonly Dictionary<(string, bool), long> _materials = new Dictionary<(string, bool), long>();
            /// <summary>Material property to texture id.</summary>
            private readonly List<(string property, long id)> _textures = new List<(string, long)>();
            private readonly List<(long id, Matrix matrix)> _pose = new List<(long, Matrix)>();
            private long[] _bones = Array.Empty<long>();
            private Matrix[] _world = Array.Empty<Matrix>();
            private long _nextId = 1000000;

            public readonly List<(string path, byte[] bytes)> Pictures = new List<(string, byte[])>();

            public FbxFile(ModelBuildResult build, SkinningData skeleton, string path)
            {
                _build = build;
                _skeleton = skeleton;
                _path = path;
            }

            private long Id() => _nextId++;
            private static string Name(string name, string type) => name + "\0\u0001" + type;
            private void Connect(long child, long parent) => _connections.Add("C", "OO", child, parent);
            private void Connect(long child, long parent, string property) =>
                _connections.Add("C", "OP", child, parent, property);

            private IEnumerable<GenMesh> Meshes => _build.Meshes.Where(m => m.Indices.Length > 0);

            public void AddTextures(IReadOnlyList<string> paintFolders)
            {
                if (_build.Textures(paintFolders) is not { } images) return;
                bool pixel = _build.Paint.Texture.Pixel;
                string stem = Path.GetFileNameWithoutExtension(_path);
                string folder = Path.GetDirectoryName(Path.GetFullPath(_path));
                var maps = new[]
                {
                    (GeneratedModelFactory.TextureSuffixes[0], images.Base, "DiffuseColor"),
                    (GeneratedModelFactory.TextureSuffixes[1], images.Roughness, "ShininessExponent"),
                    (GeneratedModelFactory.TextureSuffixes[2], images.Metallic, "ReflectionFactor"),
                };
                foreach (var (suffix, map, property) in maps)
                {
                    string file = stem + suffix + ".png";
                    PaintImage image = ModelPainter.Enlarge(images.Width, images.Height, map, pixel);
                    Pictures.Add((Path.Combine(folder, file), PaintFiles.Encode(image.Width, image.Height, image.Pixels)));

                    long texture = Id(), video = Id();
                    FbxNode t = _objects.Add("Texture", texture, Name(stem + suffix, "Texture"), "");
                    t.Add("Type", "TextureVideoClip");
                    t.Add("Version", 202);
                    t.Add("TextureName", Name(stem + suffix, "Texture"));
                    t.Add("Media", Name(stem + suffix, "Video"));
                    t.Add("FileName", file);
                    t.Add("RelativeFilename", file);
                    FbxNode v = _objects.Add("Video", video, Name(stem + suffix, "Video"), "Clip");
                    v.Add("Type", "Clip");
                    v.Add("UseMipMap", 0);
                    v.Add("Filename", file);
                    v.Add("RelativeFilename", file);
                    Connect(video, texture);
                    _textures.Add((property, texture));
                }
            }

            public void AddMaterials()
            {
                var keys = Meshes.Select(m => (m.Material, m.Painted)).Distinct().ToList();
                foreach (var (material, painted) in keys)
                {
                    string name = string.IsNullOrEmpty(material) ? "material" : material;
                    if (painted && keys.Contains((material, false))) name += "_painted";
                    ModelMaterialSpec spec = _build.Material(material ?? "");
                    // A painted material's colour is all in its texture.
                    Vector3 colour = painted ? Vector3.One : spec.Color.ToVector3();
                    double shine = Math.Pow(1 - spec.Roughness, 2) * 100;

                    long id = _materials[(material, painted)] = Id();
                    FbxNode node = _objects.Add("Material", id, Name(name, "Material"), "");
                    node.Add("Version", 102);
                    node.Add("ShadingModel", "phong");
                    node.Add("MultiLayer", 0);
                    node.Add("Properties70")
                        .Property("DiffuseColor", "Color", "", "A", (double)colour.X, (double)colour.Y, (double)colour.Z)
                        .Property("Shininess", "Number", "", "A", shine)
                        .Property("ShininessExponent", "Number", "", "A", shine)
                        .Property("ReflectionFactor", "Number", "", "A", (double)spec.Metallic);
                    if (painted)
                        foreach (var (property, texture) in _textures) Connect(texture, id, property);
                }
            }

            private void AddModel(long id, string name, string type, Matrix local)
            {
                local.Decompose(out Vector3 scale, out Quaternion rotation, out Vector3 translation);
                Vector3 degrees = ClipBaker.Degrees(rotation);
                FbxNode node = _objects.Add("Model", id, Name(name, "Model"), type);
                node.Add("Version", 232);
                node.Add("Properties70")
                    .Property("Lcl Translation", "Lcl Translation", "", "A",
                        (double)translation.X, (double)translation.Y, (double)translation.Z)
                    .Property("Lcl Rotation", "Lcl Rotation", "", "A",
                        (double)degrees.X, (double)degrees.Y, (double)degrees.Z)
                    .Property("Lcl Scaling", "Lcl Scaling", "", "A", (double)scale.X, (double)scale.Y, (double)scale.Z);
                node.Add("Shading", true);
                node.Add("Culling", "CullingOff");
            }

            public void AddBones()
            {
                int count = _skeleton?.BoneCount ?? 0;
                _bones = new long[count];
                _world = new Matrix[count];
                for (int i = 0; i < count; i++)
                {
                    int parent = _skeleton.ParentIndices[i];
                    // What stands above the skeleton goes into the bones that have no parent.
                    Matrix local = parent < 0 ? _skeleton.BindPose[i] * _skeleton.RootTransform : _skeleton.BindPose[i];
                    _world[i] = parent < 0 ? local : local * _world[parent];
                    _bones[i] = Id();
                    AddModel(_bones[i], _skeleton.BoneNames[i], "LimbNode", local);
                    Connect(_bones[i], parent < 0 ? 0L : _bones[parent]);

                    long attribute = Id();
                    _objects.Add("NodeAttribute", attribute, Name(_skeleton.BoneNames[i], "NodeAttribute"), "LimbNode")
                        .Add("TypeFlags", "Skeleton");
                    Connect(attribute, _bones[i]);
                }
            }

            public void AddMeshes()
            {
                foreach (GenMesh mesh in Meshes)
                {
                    bool skinned = _bones.Length > 0 && mesh.BoneIndices != null;
                    int[] pointOf = Weld(mesh, skinned, out List<int> points);
                    long geometry = Id(), model = Id();
                    AddGeometry(geometry, mesh, pointOf, points);
                    AddModel(model, mesh.Part, "Mesh", Matrix.Identity);
                    Connect(model, 0L);
                    Connect(geometry, model);
                    Connect(_materials[(mesh.Material, mesh.Painted)], model);
                    if (!skinned) continue;
                    _pose.Add((model, Matrix.Identity));
                    AddSkin(geometry, mesh, points);
                }
            }

            // Corners that differ only by normal or UV become one point, or every hard edge is a crack in Blender.
            private static int[] Weld(GenMesh mesh, bool skinned, out List<int> points)
            {
                var ids = new Dictionary<(Vector3, int, Vector4), int>();
                var pointOf = new int[mesh.Positions.Length];
                points = new List<int>();
                for (int v = 0; v < pointOf.Length; v++)
                {
                    var key = (mesh.Positions[v],
                        skinned ? BitConverter.ToInt32(mesh.BoneIndices, v * 4) : 0,
                        skinned ? mesh.BoneWeights[v] : Vector4.Zero);
                    if (!ids.TryGetValue(key, out int point))
                    {
                        ids[key] = point = points.Count;
                        points.Add(v);
                    }
                    pointOf[v] = point;
                }
                return pointOf;
            }

            private void AddGeometry(long id, GenMesh mesh, int[] pointOf, List<int> points)
            {
                FbxNode geometry = _objects.Add("Geometry", id, Name(mesh.Part, "Geometry"), "Mesh");
                geometry.Add("GeometryVersion", 124);
                geometry.Add("Vertices", points.SelectMany(v => Doubles(mesh.Positions[v])).ToArray());
                // The last corner of a polygon is stored complemented.
                geometry.Add("PolygonVertexIndex",
                    mesh.Indices.Select((v, i) => i % 3 == 2 ? ~pointOf[v] : pointOf[v]).ToArray());

                FbxNode normals = Layer(geometry, "LayerElementNormal", "", "ByPolygonVertex", "Direct");
                normals.Add("Normals", mesh.Indices.SelectMany(v => Doubles(mesh.Normals[v])).ToArray());

                FbxNode uvs = Layer(geometry, "LayerElementUV", "UVMap", "ByPolygonVertex", "IndexToDirect");
                // FBX counts V from the bottom of a texture.
                uvs.Add("UV", mesh.Uvs.SelectMany(u => new double[] { u.X, 1 - u.Y }).ToArray());
                uvs.Add("UVIndex", mesh.Indices.ToArray());

                FbxNode material = Layer(geometry, "LayerElementMaterial", "", "AllSame", "IndexToDirect");
                material.Add("Materials", new[] { 0 });

                FbxNode layer = geometry.Add("Layer", 0);
                layer.Add("Version", 100);
                foreach (string type in new[] { "LayerElementNormal", "LayerElementUV", "LayerElementMaterial" })
                {
                    FbxNode element = layer.Add("LayerElement");
                    element.Add("Type", type);
                    element.Add("TypedIndex", 0);
                }
            }

            private static FbxNode Layer(FbxNode geometry, string type, string name, string mapping, string reference)
            {
                FbxNode layer = geometry.Add(type, 0);
                layer.Add("Version", 101);
                layer.Add("Name", name);
                layer.Add("MappingInformationType", mapping);
                layer.Add("ReferenceInformationType", reference);
                return layer;
            }

            private static double[] Doubles(Vector3 v) => new double[] { v.X, v.Y, v.Z };

            private static double[] Doubles(Matrix m) => new double[]
            {
                m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24,
                m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44,
            };

            private void AddSkin(long geometry, GenMesh mesh, List<int> points)
            {
                long skin = Id();
                FbxNode deformer = _objects.Add("Deformer", skin, Name(mesh.Part, "Deformer"), "Skin");
                deformer.Add("Version", 101);
                deformer.Add("Link_DeformAcuracy", 50.0);
                Connect(skin, geometry);

                var moved = new List<(int point, double weight)>[_bones.Length];
                for (int k = 0; k < points.Count; k++)
                {
                    int v = points[k];
                    for (int slot = 0; slot < 4; slot++)
                    {
                        int bone = mesh.BoneIndices[v * 4 + slot];
                        // A bone may sit in two slots; its whole weight is taken at the first of them.
                        if (moved[bone] is { Count: > 0 } list && list[^1].point == k) continue;
                        float weight = RigWeights.WeightOf(mesh, v, bone);
                        if (weight > 0) (moved[bone] ??= new List<(int, double)>()).Add((k, weight));
                    }
                }

                for (int i = 0; i < _bones.Length; i++)
                {
                    if (moved[i] == null) continue;
                    long id = Id();
                    FbxNode cluster = _objects.Add("Deformer", id, Name(_skeleton.BoneNames[i], "SubDeformer"), "Cluster");
                    cluster.Add("Version", 100);
                    cluster.Add("UserData", "", "");
                    cluster.Add("Indexes", moved[i].Select(h => h.point).ToArray());
                    cluster.Add("Weights", moved[i].Select(h => h.weight).ToArray());
                    cluster.Add("Transform", Doubles(Matrix.Invert(_world[i])));
                    cluster.Add("TransformLink", Doubles(_world[i]));
                    Connect(id, skin);
                    Connect(_bones[i], id);
                }
            }

            public void AddBindPose()
            {
                if (_bones.Length == 0) return;
                for (int i = 0; i < _bones.Length; i++) _pose.Add((_bones[i], _world[i]));
                FbxNode pose = _objects.Add("Pose", Id(), Name("BindPose", "Pose"), "BindPose");
                pose.Add("Type", "BindPose");
                pose.Add("Version", 100);
                pose.Add("NbPoseNodes", _pose.Count);
                foreach (var (id, matrix) in _pose)
                {
                    FbxNode node = pose.Add("PoseNode");
                    node.Add("Node", id);
                    node.Add("Matrix", Doubles(matrix));
                }
            }

            private static long Ticks(float seconds) => (long)Math.Round(seconds * (double)TicksPerSecond);

            public void AddClips()
            {
                if (_bones.Length == 0) return;
                foreach (AnimationClip clip in _skeleton.Clips)
                {
                    long stack = Id(), layer = Id(), end = Ticks(clip.Duration);
                    _objects.Add("AnimationStack", stack, Name(clip.Name, "AnimStack"), "").Add("Properties70")
                        .Property("LocalStop", "KTime", "Time", "", end)
                        .Property("ReferenceStop", "KTime", "Time", "", end);
                    _objects.Add("AnimationLayer", layer, Name(clip.Name, "AnimLayer"), "");
                    Connect(layer, stack);

                    // Every bone gets a track, or one the clip leaves alone keeps the last clip's pose in Blender.
                    for (int bone = 0; bone < _bones.Length; bone++)
                    {
                        BoneTrack track = clip.Tracks.FirstOrDefault(t => t.BoneIndex == bone && t.Times.Length > 0)
                                          ?? Rest(bone, clip.Duration);
                        AddTrack(layer, UnderRoot(track));
                    }
                }
            }

            private BoneTrack Rest(int bone, float end)
            {
                _skeleton.BindPose[bone].Decompose(out Vector3 scale, out Quaternion rotation, out Vector3 translation);
                float[] times = end > 0 ? new[] { 0, end } : new[] { 0f };
                return new BoneTrack
                {
                    BoneIndex = bone,
                    Times = times,
                    Translations = times.Select(_ => translation).ToArray(),
                    Rotations = times.Select(_ => rotation).ToArray(),
                    Scales = times.Select(_ => scale).ToArray(),
                };
            }

            // The root transform also goes into the keys of a bone without a parent.
            private BoneTrack UnderRoot(BoneTrack track)
            {
                if (_skeleton.ParentIndices[track.BoneIndex] >= 0 || _skeleton.RootTransform == Matrix.Identity) return track;
                int count = track.Times.Length;
                var moved = new BoneTrack
                {
                    BoneIndex = track.BoneIndex,
                    Times = track.Times,
                    Translations = new Vector3[count],
                    Rotations = new Quaternion[count],
                    Scales = new Vector3[count],
                };
                for (int k = 0; k < count; k++)
                {
                    Matrix key = Matrix.CreateScale(track.Scales[k]) * Matrix.CreateFromQuaternion(track.Rotations[k]) *
                                 Matrix.CreateTranslation(track.Translations[k]) * _skeleton.RootTransform;
                    key.Decompose(out moved.Scales[k], out moved.Rotations[k], out moved.Translations[k]);
                }
                return moved;
            }

            private void AddTrack(long layer, BoneTrack track)
            {
                var degrees = new Vector3[track.Times.Length];
                for (int k = 0; k < degrees.Length; k++)
                {
                    Vector3 here = ClipBaker.Degrees(track.Rotations[k]);
                    degrees[k] = k == 0 ? here : Nearest(here, degrees[k - 1]);
                }
                long[] times = track.Times.Select(Ticks).ToArray();
                var curves = new[]
                {
                    ("T", "Lcl Translation", track.Translations),
                    ("R", "Lcl Rotation", degrees),
                    ("S", "Lcl Scaling", track.Scales),
                };
                foreach (var (tag, property, values) in curves)
                {
                    long node = Id();
                    _objects.Add("AnimationCurveNode", node, Name(tag, "AnimCurveNode"), "").Add("Properties70")
                        .Property("d|X", "Number", "", "A", (double)values[0].X)
                        .Property("d|Y", "Number", "", "A", (double)values[0].Y)
                        .Property("d|Z", "Number", "", "A", (double)values[0].Z);
                    Connect(node, layer);
                    Connect(node, _bones[track.BoneIndex], property);

                    for (int axis = 0; axis < 3; axis++)
                    {
                        long id = Id();
                        FbxNode curve = _objects.Add("AnimationCurve", id, Name("", "AnimCurve"), "");
                        curve.Add("Default", 0.0);
                        curve.Add("KeyVer", 4008);
                        curve.Add("KeyTime", times);
                        curve.Add("KeyValueFloat",
                            values.Select(v => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z).ToArray());
                        // Linear, the same flags for every key.
                        curve.Add("KeyAttrFlags", new[] { 4 });
                        curve.Add("KeyAttrDataFloat", new float[4]);
                        curve.Add("KeyAttrRefCount", new[] { times.Length });
                        Connect(id, node, "d|" + "XYZ"[axis]);
                    }
                }
            }

            // Of the two sets of angles for one rotation, and their full turns, the one nearest the previous key.
            private static Vector3 Nearest(Vector3 angles, Vector3 previous)
            {
                static float Wrap(float value, float near) => value + 360 * MathF.Round((near - value) / 360);
                Vector3 Close(Vector3 a) =>
                    new Vector3(Wrap(a.X, previous.X), Wrap(a.Y, previous.Y), Wrap(a.Z, previous.Z));

                Vector3 same = Close(angles);
                Vector3 other = Close(new Vector3(angles.X + 180, 180 - angles.Y, angles.Z + 180));
                return (same - previous).LengthSquared() <= (other - previous).LengthSquared() ? same : other;
            }

            public List<FbxNode> Document()
            {
                var header = new FbxNode("FBXHeaderExtension");
                header.Add("FBXHeaderVersion", 1003);
                header.Add("FBXVersion", 7400);
                header.Add("EncryptionType", 0);
                header.Add("Creator", "Obsidian");

                // Z up, -Y front, metres: the engine's own space, so nothing is converted.
                var settings = new FbxNode("GlobalSettings");
                settings.Add("Version", 1000);
                FbxNode properties = settings.Add("Properties70");
                foreach (var (name, value) in new[]
                         {
                             ("UpAxis", 2), ("UpAxisSign", 1), ("FrontAxis", 1), ("FrontAxisSign", -1),
                             ("CoordAxis", 0), ("CoordAxisSign", 1),
                         })
                    properties.Property(name, "int", "Integer", "", value);
                properties.Property("UnitScaleFactor", "double", "Number", "", 100.0)
                    .Property("OriginalUnitScaleFactor", "double", "Number", "", 100.0)
                    .Property("TimeMode", "enum", "", "", 6);

                var documents = new FbxNode("Documents");
                documents.Add("Count", 1);
                documents.Add("Document", Id(), "", "Scene").Add("RootNode", 0L);

                var definitions = new FbxNode("Definitions");
                definitions.Add("Version", 100);
                definitions.Add("Count", _objects.Children.Count + 1);
                definitions.Add("ObjectType", "GlobalSettings").Add("Count", 1);
                foreach (var group in _objects.Children.GroupBy(o => o.Name))
                    definitions.Add("ObjectType", group.Key).Add("Count", group.Count());

                var takes = new FbxNode("Takes");
                takes.Add("Current", "");

                return new List<FbxNode>
                {
                    header,
                    new FbxNode("FileId", Convert.FromHexString("28B32AEBB624CCC2BFC8B02AA92BFCF1")),
                    new FbxNode("CreationTime", "1970-01-01 10:00:00:000"),
                    new FbxNode("Creator", "Obsidian"),
                    settings, documents, new FbxNode("References"), definitions, _objects, _connections, takes,
                };
            }
        }
    }
}
