using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Animation;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Recources.ModelGeneration
{
    public sealed class ConvertOptions
    {
        /// <summary>The name of the document.</summary>
        public string Name = "model";
        /// <summary>Where the side files go; a ".paint" folder.</summary>
        public string Folder;
        /// <summary>Reads a texture back; game thread. Null leaves the pictures out.</summary>
        public Func<Texture2D, PaintImage> Picture;
        /// <summary>Pictures the file name convention found, preferred over what the material holds.</summary>
        public PaintImage Base, Roughness, Metallic;
        /// <summary>The model's .rig, to take its skeleton, weights and clips along.</summary>
        public string Rig;
    }

    public sealed record ConvertedModel(string Text, string Summary);

    /// <summary>
    /// An imported model as an ordinary .omodel: one "imported" part per mesh and material, its skeleton as a "rig"
    /// with the file's weights, and its clips as .oclip files. An .omodel bone has no rest rotation, so the clips are
    /// sampled from the file's skeleton and written as turns away from the rest pose.
    /// </summary>
    public static class ImportedModelConverter
    {
        private const float Rate = 30;

        private sealed class Piece
        {
            public string Mesh, Material;
            public readonly List<(ImportedPart part, GenMesh mesh)> Sources = new List<(ImportedPart, GenMesh)>();
        }

        private sealed class Skeleton
        {
            public string[] Names;
            public int[] Parents;
            public Vector3[] Heads, Tails;
            /// <summary>1 when a "root" bone was put above several roots, so file slot i is bone i + 1.</summary>
            public int Added;
        }

        public static ConvertedModel Convert(ImportedModel model, ConvertOptions options)
        {
            var notes = new List<string>();
            ModelBuildResult rigged = null;
            if (options.Rig != null)
            {
                rigged = RigFile.Build(options.Rig, model);
                if (!rigged.Ok) throw new InvalidOperationException("the .rig has errors: " + rigged.Errors[0]);
            }

            Skeleton skeleton = null;
            var bones = rigged != null ? rigged.Bones : model.Skeleton != null ? RigFile.Bones(model.Skeleton) : null;
            if (bones is { Count: > 0 })
            {
                skeleton = Bones(bones);
                if (skeleton.Names.Length > RigSpec.MaxBones)
                {
                    notes.Add("The skeleton has " + bones.Count + " bones, more than " + RigSpec.MaxBones +
                        ": loaded without it.");
                    skeleton = null;
                }
            }

            var root = new JsonObject
            {
                ["version"] = 1, ["name"] = options.Name, ["key"] = ModelSpecParser.Slug(options.Name), ["pivot"] = "origin",
            };
            var materials = new JsonObject();
            var materialNames = new Dictionary<(Color color, Texture2D texture), string>();
            var pictures = new Dictionary<Texture2D, string>();
            string Picture(PaintImage image) =>
                image == null ? null : PaintFiles.Save(options.Folder, image);
            string conventionBase = Picture(options.Base);
            string rough = Picture(options.Roughness), metal = Picture(options.Metallic);

            // One piece per mesh and material, in the order of the file.
            var pieces = new List<Piece>();
            var textureOf = new Dictionary<string, string>();
            for (int p = 0; p < model.Parts.Count; p++)
            {
                ImportedPart part = model.Parts[p];
                GenMesh mesh = rigged != null ? rigged.Meshes[p] : part.Mesh;
                var (color, texture) = Look(part.Effect);
                if (!materialNames.TryGetValue((color, texture), out string material))
                {
                    string stem = ModelSpecParser.Slug(string.IsNullOrEmpty(texture?.Name)
                        ? "material" : Path.GetFileNameWithoutExtension(texture.Name));
                    material = stem;
                    for (int n = 2; materials.ContainsKey(material); n++) material = stem + "_" + n;
                    materialNames[(color, texture)] = material;
                    materials[material] = new JsonObject
                    {
                        ["color"] = "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2"),
                        ["roughness"] = 0.6,
                    };

                    string file = null;
                    if (texture != null && options.Picture != null && !pictures.TryGetValue(texture, out file))
                        pictures[texture] = file = Picture(options.Picture(texture));
                    // A material that says nothing (no picture, a plain grey) takes the picture named by convention. A
                    // colour of its own stays: the folder may hold another model's pictures.
                    bool colourless = color.R == color.G && color.G == color.B;
                    if ((file ?? (colourless ? conventionBase : null)) is { } chosen) textureOf[material] = chosen;
                }
                Piece piece = pieces.Find(x => x.Mesh == mesh.Part && x.Material == material);
                if (piece == null) pieces.Add(piece = new Piece { Mesh = mesh.Part, Material = material });
                piece.Sources.Add((part, mesh));
            }
            if (pieces.Count > ModelSpecParser.MaxParts)
            {
                notes.Add(pieces.Count + " meshes are more than " + ModelSpecParser.MaxParts + " parts: merged by material.");
                var merged = new List<Piece>();
                foreach (Piece piece in pieces)
                {
                    Piece into = merged.Find(x => x.Material == piece.Material);
                    if (into == null) merged.Add(piece);
                    else into.Sources.AddRange(piece.Sources);
                }
                pieces = merged;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var parts = new JsonArray();
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            int triangles = 0;
            foreach (Piece piece in pieces)
            {
                MeshData data = Geometry(piece, skeleton);
                if (data.Triangles.Length == 0) continue;
                triangles += data.Triangles.Length / 3;
                foreach (Vector3 point in data.Points)
                {
                    min = Vector3.Min(min, point);
                    max = Vector3.Max(max, point);
                }
                var item = new JsonObject
                {
                    ["name"] = Unique(piece.Mesh, names), ["shape"] = "imported",
                    ["file"] = MeshFiles.Save(options.Folder, data), ["material"] = piece.Material,
                };
                if (data.Slots != null) item["skin"] = Strings(data.Bones);
                if (textureOf.TryGetValue(piece.Material, out string picture))
                {
                    var files = new JsonObject { ["base"] = picture };
                    if (rough != null) files["roughness"] = rough;
                    if (metal != null) files["metallic"] = metal;
                    item["paint"] = new JsonArray(new JsonObject { ["id"] = "original", ["kind"] = "image", ["files"] = files });
                }
                parts.Add(item);
            }
            if (parts.Count == 0) throw new InvalidOperationException("the file has no triangles");
            if (triangles > ModelBuilder.MaxTriangles)
                throw new InvalidOperationException(triangles + " triangles; a model takes at most " + ModelBuilder.MaxTriangles);
            root["materials"] = materials;

            int clips = 0;
            if (skeleton != null)
            {
                root["rig"] = Rig(skeleton);
                JsonArray list = Clips(model, rigged, skeleton, options, notes);
                if (list.Count > 0) root["clips"] = list;
                clips = list.Count;
            }
            root["parts"] = parts;

            string summary = Count(parts.Count, "part") + ", " + Count(skeleton?.Names.Length ?? 0, "bone") + ", " +
                             Count(clips, "clip") + ", " +
                             (max.Z - min.Z).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m";
            notes.Insert(0, "Normal maps are not kept.");
            return new ConvertedModel(SpecDocument.Write(root), summary + ". " + string.Join(" ", notes));
        }

        private static string Count(int n, string what) => n + " " + what + (n == 1 ? "" : "s");

        private static JsonArray Strings(IEnumerable<string> values) =>
            new JsonArray(values.Select(v => (JsonNode)v).ToArray());

        // Names in an .omodel have no spaces or dots.
        private static string Unique(string wanted, HashSet<string> taken)
        {
            var chars = (string.IsNullOrWhiteSpace(wanted) ? "part" : wanted).Select(c => char.IsWhiteSpace(c) || c == '.' ? '_' : c);
            string stem = new string(chars.Take(60).ToArray()), name = stem;
            for (int n = 2; !taken.Add(name); n++) name = stem + "_" + n;
            return name;
        }

        private static (Color, Texture2D) Look(Effect effect) => effect switch
        {
            BasicEffect basic => basic.TextureEnabled && basic.Texture != null
                ? (Color.White, basic.Texture) : (new Color(basic.DiffuseColor), (Texture2D)null),
            SkinnedEffect skinned => skinned.Texture != null && skinned.Texture.Width > 1
                ? (Color.White, skinned.Texture) : (new Color(skinned.DiffuseColor), (Texture2D)null),
            _ => (new Color(128, 128, 128), null),
        };

        private static Skeleton Bones(List<RigBone> bones)
        {
            int roots = bones.Count(b => b.Parent < 0), added = roots > 1 ? 1 : 0, count = bones.Count + added;
            var result = new Skeleton
            {
                Names = new string[count], Parents = new int[count], Heads = new Vector3[count], Tails = new Vector3[count],
                Added = added,
            };
            var taken = new HashSet<string>(StringComparer.Ordinal);
            if (added > 0)
            {
                result.Names[0] = Unique("root", taken);
                result.Parents[0] = -1;
                result.Tails[0] = new Vector3(0, 0, 0.1f);
            }
            for (int i = 0; i < bones.Count; i++)
            {
                result.Names[i + added] = Unique(bones[i].Name, taken);
                result.Parents[i + added] = bones[i].Parent >= 0 ? bones[i].Parent + added : added > 0 ? 0 : -1;
                result.Heads[i + added] = bones[i].Head;
                result.Tails[i + added] = bones[i].Tail;
            }
            return result;
        }

        private static JsonObject Rig(Skeleton skeleton)
        {
            static JsonArray Point(Vector3 v) => new JsonArray(
                Math.Round((double)v.X, 5), Math.Round((double)v.Y, 5), Math.Round((double)v.Z, 5));

            var list = new JsonArray();
            for (int i = 0; i < skeleton.Names.Length; i++)
            {
                var bone = new JsonObject { ["name"] = skeleton.Names[i] };
                if (skeleton.Parents[i] >= 0) bone["parent"] = skeleton.Names[skeleton.Parents[i]];
                bone["position"] = Point(skeleton.Heads[i]);
                bone["tail"] = Point(skeleton.Tails[i]);
                list.Add(bone);
            }
            return new JsonObject { ["bones"] = list };
        }

        // The triangles of a piece, with the points that are the same in every respect put together.
        private static MeshData Geometry(Piece piece, Skeleton skeleton)
        {
            var points = new List<Vector3>();
            var slots = new List<byte>();
            var weights = new List<Vector4>();
            var triangles = new List<int>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var welded = new Dictionary<(Vector3, int, Vector4), int>();
            bool weighted = skeleton != null && piece.Sources.All(s => s.mesh.BoneWeights != null && s.mesh.BoneIndices != null);

            foreach (var (part, mesh) in piece.Sources)
            {
                Matrix place = part.Place;
                Matrix turned = Matrix.Transpose(Matrix.Invert(place));
                bool mirrored = place.Determinant() < 0;
                var pointOf = new int[mesh.Positions.Length];
                for (int v = 0; v < mesh.Positions.Length; v++)
                {
                    Vector3 position = Vector3.Transform(mesh.Positions[v], place);
                    int packed = 0;
                    Vector4 w = Vector4.Zero;
                    if (weighted)
                    {
                        w = mesh.BoneWeights[v];
                        for (int k = 0; k < 4; k++)
                        {
                            int bone = mesh.BoneIndices[v * 4 + k] + skeleton.Added;
                            if (bone >= skeleton.Names.Length) bone = 0;
                            packed |= bone << (k * 8);
                        }
                    }
                    if (!welded.TryGetValue((position, packed, w), out int at))
                    {
                        welded[(position, packed, w)] = at = points.Count;
                        points.Add(position);
                        if (weighted)
                        {
                            for (int k = 0; k < 4; k++) slots.Add((byte)(packed >> (k * 8)));
                            weights.Add(w);
                        }
                    }
                    pointOf[v] = at;
                }

                for (int t = 0; t + 2 < mesh.Indices.Length; t += 3)
                {
                    int a = mesh.Indices[t], b = mesh.Indices[t + (mirrored ? 2 : 1)], c = mesh.Indices[t + (mirrored ? 1 : 2)];
                    if (pointOf[a] == pointOf[b] || pointOf[b] == pointOf[c] || pointOf[a] == pointOf[c]) continue;
                    foreach (int v in new[] { a, b, c })
                    {
                        triangles.Add(pointOf[v]);
                        Vector3 normal = Vector3.TransformNormal(mesh.Normals[v], turned);
                        normals.Add(normal.LengthSquared() > 1e-10f ? Vector3.Normalize(normal) : Vector3.UnitZ);
                        uvs.Add(mesh.Uvs[v]);
                    }
                }
            }

            return new MeshData
            {
                Points = points.ToArray(), Triangles = triangles.ToArray(), Normals = normals.ToArray(), Uvs = uvs.ToArray(),
                Bones = weighted ? skeleton.Names : Array.Empty<string>(),
                Slots = weighted ? slots.ToArray() : null,
                Weights = weighted ? weights.ToArray() : null,
            };
        }

        private static JsonArray Clips(ImportedModel model, ModelBuildResult rigged, Skeleton skeleton,
            ConvertOptions options, List<string> notes)
        {
            var result = new JsonArray();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var written = new Dictionary<string, JsonObject>(StringComparer.OrdinalIgnoreCase);
            if (options.Rig != null &&
                JsonNode.Parse(options.Rig, documentOptions: SpecReader.Options) is JsonObject rigRoot &&
                SpecDocument.Field(rigRoot, "clips") is JsonArray own)
                foreach (JsonObject clip in own.OfType<JsonObject>())
                    if (SpecDocument.Str(clip, "name") is { } name) written[name] = clip;

            // Clips keyed on a rig built here already mean the same in the .omodel.
            if (model.Skeleton == null)
            {
                foreach (JsonObject clip in written.Values) result.Add(clip.DeepClone());
                return result;
            }

            // The file's clips, and what the .rig keyed on the file's skeleton, which replaces one of the same name.
            var all = model.Skeleton.Clips.Where(c => !written.ContainsKey(c.Name)).ToList();
            if (rigged != null)
                all.AddRange(rigged.Spec.Clips.Select(c => ClipBaker.Bake(c, model.Skeleton)));

            foreach (AnimationClip clip in all)
            {
                if (result.Count == ClipSpec.MaxClips)
                {
                    notes.Add("Only the first " + ClipSpec.MaxClips + " clips were kept.");
                    break;
                }
                string stem = string.IsNullOrWhiteSpace(clip.Name) ? "clip" : clip.Name;
                if (stem.Length > 60) stem = stem.Substring(0, 60);
                string name = stem;
                for (int n = 2; !taken.Add(name); n++) name = stem + "_" + n;
                if (clip.Duration > ClipSpec.MaxDuration)
                    notes.Add("'" + name + "' is cut at " + ClipSpec.MaxDuration + " s.");

                ClipData data = Sample(model.Skeleton, clip, skeleton);
                double duration = Math.Round((double)data.Duration, 4);
                var item = new JsonObject
                {
                    ["name"] = name, ["duration"] = duration, ["file"] = MeshFiles.Save(options.Folder, data),
                };
                if (written.TryGetValue(clip.Name ?? "", out JsonObject keyed) && SpecDocument.Field(keyed, "loop") is { } loop)
                    item["loop"] = loop.DeepClone();
                result.Add(item);
            }
            return result;
        }

        private static ClipData Sample(SkinningData file, AnimationClip clip, Skeleton skeleton)
        {
            int count = file.BoneCount, added = skeleton.Added;
            float duration = Math.Clamp(clip.Duration, 0.01f, ClipSpec.MaxDuration);
            var times = new List<float>();
            for (int frame = 0; frame / Rate < duration - 0.001f; frame++) times.Add(frame / Rate);
            times.Add(duration);

            var tracks = new BoneTrack[count];
            foreach (BoneTrack track in clip.Tracks) tracks[track.BoneIndex] = track;

            var turns = new Quaternion[count][];
            for (int b = 0; b < count; b++) turns[b] = new Quaternion[times.Count];
            var moves = new Vector3[times.Count];
            var world = new Matrix[count];
            var delta = new Matrix[count];
            int first = Array.FindIndex(file.ParentIndices, p => p < 0);

            for (int i = 0; i < times.Count; i++)
            {
                for (int b = 0; b < count; b++)
                {
                    int parent = file.ParentIndices[b];
                    Matrix local = file.BindPose[b];
                    if (tracks[b] != null)
                    {
                        tracks[b].Sample(times[i], out Vector3 translation, out Quaternion rotation, out Vector3 scale);
                        local = Matrix.CreateScale(scale) * Matrix.CreateFromQuaternion(rotation) *
                                Matrix.CreateTranslation(translation);
                    }
                    // Parents come before their children.
                    world[b] = local * (parent < 0 ? file.RootTransform : world[parent]);

                    // How the bone has turned from its rest, in model space; then the part of that its parent did not do.
                    Matrix change = file.InverseBindPose[b] * world[b];
                    delta[b] = change.Decompose(out _, out Quaternion turned, out _)
                        ? Matrix.CreateFromQuaternion(turned) : Matrix.Identity;
                    Matrix own = parent < 0 ? delta[b] : delta[b] * Matrix.Transpose(delta[parent]);
                    Quaternion turn = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(own));
                    if (i > 0 && Quaternion.Dot(turns[b][i - 1], turn) < 0)
                        turn = new Quaternion(-turn.X, -turn.Y, -turn.Z, -turn.W);
                    turns[b][i] = turn;
                }
                // Only the root moves; other bones keep their length. With an added root it carries the first one's way.
                if (first >= 0)
                {
                    moves[i] = world[first].Translation - skeleton.Heads[first + added];
                    if (added > 0)
                        moves[i] = world[first].Translation - Vector3.Transform(skeleton.Heads[first + added], delta[first]);
                }
            }

            var moving = new List<int>();
            for (int b = 0; b < count; b++)
                if (turns[b].Any(q => MathF.Abs(q.W) < 0.9999999f)) moving.Add(b);

            var data = new ClipData
            {
                Duration = duration,
                Bones = moving.Select(b => skeleton.Names[b + added]).ToArray(),
                Tracks = moving.Select(b => new ClipDataTrack { Times = times.ToArray(), Rotations = turns[b] }).ToArray(),
            };
            if (moves.Any(m => m.LengthSquared() > 1e-8f))
            {
                data.RootTimes = times.ToArray();
                data.RootMoves = moves;
            }
            return data;
        }
    }
}
