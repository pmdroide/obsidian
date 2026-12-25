using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    public sealed record ModelBounds(float[] Min, float[] Max, float[] Size);

    public sealed record ModelPartReport(string Name, string Material, int Triangles, float[] Min, float[] Max);

    /// <summary>What a build says about a model, for the editor and MCP.</summary>
    public sealed record ModelBuildReport(bool Ok, string Key, int Triangles, int Vertices, ModelBounds Bounds,
        IReadOnlyList<ModelPartReport> Parts, IReadOnlyList<string> Materials, int OpenEdges,
        IReadOnlyList<SpecIssue> Errors, IReadOnlyList<string> Warnings)
    {
        /// <summary>Empty for a model without a rig.</summary>
        public IReadOnlyList<ModelBoneReport> Bones { get; init; } = System.Array.Empty<ModelBoneReport>();

        /// <summary>For editing points in the 3D view; not part of the report's text.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public IReadOnlyDictionary<string, PartPlace> Places { get; init; } = new Dictionary<string, PartPlace>();
    }

    /// <summary>A bone in built space, and how many vertices it moves more than any other bone does.</summary>
    public sealed record ModelBoneReport(string Name, string Parent, float[] Head, float[] Tail, int Vertices);

    public sealed class ModelBuildResult
    {
        public ModelSpec Spec;
        /// <summary>One mesh per part (copies included), in spec order.</summary>
        public readonly List<GenMesh> Meshes = new List<GenMesh>();
        public readonly List<SpecIssue> Errors = new List<SpecIssue>();
        public readonly List<string> Warnings = new List<string>();
        /// <summary>Where each spec part ended up relative to its parent, with "on" resolved.</summary>
        public readonly Dictionary<string, Vector3> ResolvedPositions = new Dictionary<string, Vector3>();
        /// <summary>Where the painted parts sit in the texture, or null when nothing is painted.</summary>
        public PaintLayout Paint;
        /// <summary>Each drawn part's first copy, before the pivot is applied.</summary>
        public readonly Dictionary<string, PartPlace> Places = new Dictionary<string, PartPlace>(StringComparer.Ordinal);
        /// <summary>The offset the pivot added to every part.</summary>
        public Vector3 PivotOffset;
        /// <summary>For a .rig: how the imported meshes were turned, so their tangents can follow.</summary>
        public Matrix Turn = Matrix.Identity;
        /// <summary>The rig in built space (parents first); empty without one.</summary>
        public readonly List<RigBone> Bones = new List<RigBone>();

        private PaintImages _textures;
        private string _texturesFrom;

        /// <summary>The baked textures, or null for an unpainted model. Brush files come from the folders.</summary>
        public PaintImages Textures(IReadOnlyList<string> folders = null)
        {
            if (Paint == null) return null;
            string from = folders == null ? "" : string.Join("|", folders);
            if (_textures != null && (folders == null || from == _texturesFrom)) return _textures;
            _texturesFrom = from;
            return _textures = ModelPainter.Bake(Spec, Paint, folders == null ? null : PaintFiles.Loader(folders));
        }

        public bool Ok => Errors.Count == 0;
        public int TriangleCount => Meshes.Sum(m => m.TriangleCount);
        public int VertexCount => Meshes.Sum(m => m.Positions.Length);
        public int OpenEdges => Meshes.Sum(m => m.OpenEdges());

        public BoundingBox Bounds()
        {
            if (Meshes.Count == 0) return new BoundingBox(Vector3.Zero, Vector3.Zero);
            BoundingBox box = Meshes[0].Bounds();
            for (int i = 1; i < Meshes.Count; i++) box = BoundingBox.CreateMerged(box, Meshes[i].Bounds());
            return box;
        }

        public ModelMaterialSpec Material(string name) =>
            Spec != null && Spec.Materials.TryGetValue(name, out var material) ? material : new ModelMaterialSpec();

        public ModelBuildReport Report()
        {
            BoundingBox box = Bounds();
            var parts = Meshes.Select(m =>
            {
                BoundingBox b = m.Bounds();
                return new ModelPartReport(m.Part, m.Material, m.TriangleCount, Array(b.Min), Array(b.Max));
            }).ToList();
            return new ModelBuildReport(Ok, Spec?.Key, TriangleCount, VertexCount,
                new ModelBounds(Array(box.Min), Array(box.Max), Array(box.Max - box.Min)), parts,
                Meshes.Select(m => m.Material).Distinct().ToList(), OpenEdges, Errors, Warnings)
            {
                Bones = BoneReports(),
                Places = Places.ToDictionary(p => p.Key,
                    p => p.Value with { World = p.Value.World * Matrix.CreateTranslation(PivotOffset) }),
            };
        }

        private List<ModelBoneReport> BoneReports()
        {
            int[] moved = VerticesPerBone();
            return Bones.Select((b, i) => new ModelBoneReport(b.Name, b.Parent < 0 ? null : Bones[b.Parent].Name,
                Array(b.Head), Array(b.Tail), moved[i])).ToList();
        }

        /// <summary>Per bone, the vertices it has the largest weight on.</summary>
        public int[] VerticesPerBone()
        {
            var moved = new int[Bones.Count];
            foreach (GenMesh mesh in Meshes)
                if (mesh.BoneIndices != null)
                    for (int v = 0; v < mesh.Positions.Length; v++) moved[RigWeights.Dominant(mesh, v)]++;
            return moved;
        }

        private static float[] Array(Vector3 v) =>
            new[] { MathF.Round(v.X, 4), MathF.Round(v.Y, 4), MathF.Round(v.Z, 4) };
    }

    /// <summary>Turns a spec into meshes. Pure CPU: safe on any thread.</summary>
    public static class ModelBuilder
    {
        public const int MaxTriangles = 200000;

        /// <param name="paintAll">Give unpainted parts a texture too, for painting in the editor.</param>
        public static ModelBuildResult Build(string json, bool paintAll = false)
        {
            ModelSpec spec = ModelSpecParser.Parse(json, out SpecReader reader);
            ModelBuildResult result;
            if (reader.Errors.Count > 0)
            {
                result = new ModelBuildResult { Spec = spec };
                result.Errors.AddRange(reader.Errors);
            }
            else result = Build(spec, paintAll);
            result.Warnings.InsertRange(0, reader.Warnings.Select(w => w.ToString()));
            return result;
        }

        public static ModelBuildResult Build(ModelSpec spec, bool paintAll = false)
        {
            var result = new ModelBuildResult { Spec = spec };
            var state = new State { Result = result };
            result.Paint = PaintLayout.Build(spec, result.Warnings, paintAll);
            state.Group(spec.Parts, Matrix.Identity, "", spec.SmoothAngle, null, false);

            var names = new HashSet<string>();
            foreach (GenMesh mesh in result.Meshes)
                if (!names.Add(mesh.Part))
                    result.Errors.Add(new SpecIssue("parts", "two parts end up named '" + mesh.Part +
                        "' (a part name collides with a generated copy)", mesh.Part));

            if (result.Meshes.Count == 0)
            {
                if (result.Errors.Count == 0) result.Warnings.Add("the model has no parts yet");
                Rig(result);
                return result;
            }

            BoundingBox box = result.Bounds();
            Vector3 centre = (box.Min + box.Max) * 0.5f;
            result.PivotOffset = spec.Pivot switch
            {
                ModelPivot.Base => new Vector3(-centre.X, -centre.Y, -box.Min.Z),
                ModelPivot.Center => -centre,
                _ => Vector3.Zero,
            };
            foreach (GenMesh mesh in result.Meshes) mesh.Translate(result.PivotOffset);
            Rig(result);

            Warn(result);
            return result;
        }

        // Bones move with the pivot, then weigh the vertices.
        private static void Rig(ModelBuildResult result)
        {
            RigSpec rig = result.Spec.Rig;
            if (rig == null) return;
            foreach (BoneSpec bone in rig.Bones)
                result.Bones.Add(new RigBone(bone.Name, bone.Parent, bone.Position + result.PivotOffset,
                    bone.Tail + result.PivotOffset));
            RigWeights.Bind(result.Meshes, result.Bones, rig.Falloff);
            RigWeights.FromFile(result.Meshes, result.Bones);
        }

        private sealed class State
        {
            public ModelBuildResult Result;
            private int _triangles;
            private int _parts;
            private bool _stopped;

            private void Error(PartSpec part, string field, string message) =>
                Result.Errors.Add(new SpecIssue(part.Path + "." + field, message, part.Name));

            // Siblings are built in "on" order: a part after the one it sits against.
            public void Group(List<PartSpec> parts, Matrix parent, string suffix, float smoothAngle,
                List<string> bones, bool otherSide)
            {
                var byName = new Dictionary<string, PartSpec>(StringComparer.Ordinal);
                foreach (PartSpec part in parts) byName.TryAdd(part.Name, part);
                var placed = new Dictionary<string, (Vector3 position, BoundingBox box)>(StringComparer.Ordinal);
                var visiting = new HashSet<string>();
                var positions = new Vector3[parts.Count];

                (Vector3 position, BoundingBox box)? Place(PartSpec part)
                {
                    if (placed.TryGetValue(part.Name, out var done)) return done;
                    if (!visiting.Add(part.Name))
                    {
                        Error(part, "on", "these parts are placed on each other in a circle");
                        return null;
                    }

                    BoundingBox own = LocalBounds(part);
                    Vector3 position = part.Position;
                    if (part.On != null)
                    {
                        if (!byName.TryGetValue(part.On, out PartSpec target) || target == part)
                            Error(part, "on", "no sibling part named '" + part.On + "'" +
                                SpecReader.DidYouMean(part.On, byName.Keys.Where(n => n != part.Name)));
                        else if (!IsSquare(target.Rotation))
                            Error(part, "on", "'" + target.Name + "' is rotated by something else than 90 degree steps");
                        else if (Place(target) is { } against)
                            position += Against(against.box, own, part.OnFace);
                    }

                    var box = new BoundingBox(own.Min + position, own.Max + position);
                    placed[part.Name] = (position, box);
                    return (position, box);
                }

                for (int i = 0; i < parts.Count; i++)
                {
                    visiting.Clear();
                    positions[i] = Place(parts[i])?.position ?? parts[i].Position;
                }
                for (int i = 0; i < parts.Count; i++)
                    Emit(parts[i], positions[i], parent, suffix, smoothAngle, bones, otherSide);
            }

            // A mirrored copy of "LeftArm" belongs to "RightArm", where there is one.
            private IReadOnlyList<string> Sided(List<string> bones, bool otherSide)
            {
                if (bones == null || !otherSide || Result.Spec.Rig == null) return bones;
                return bones.Select(b => RigNames.Swap(b) is { } other && Result.Spec.Rig.Bones.Any(x => x.Name == other)
                    ? other : b).ToList();
            }

            private void Emit(PartSpec part, Vector3 position, Matrix parent, string suffix, float smoothAngle,
                List<string> bones, bool otherSide)
            {
                bones = part.Bones ?? bones;
                Result.ResolvedPositions[part.Name] = position;
                int copy = 0;
                int mirrors = 1 << part.Mirror.Count;
                long total = (long)part.ArrayCount * part.RadialCount * mirrors;
                if (total > ModelSpecParser.MaxParts)
                {
                    Error(part, "array", total + " copies is more than " + ModelSpecParser.MaxParts);
                    return;
                }

                // A part with no shape is a group; its smoothing override reaches its children.
                float smooth = part.SmoothAngle ?? smoothAngle;
                PolyMesh shape = null;
                if (part.Shape != null)
                {
                    shape = Shapes.Build(part, out string field, out string error);
                    if (shape == null)
                    {
                        Error(part, field, error);
                        return;
                    }
                }

                // A painted part has texture UVs in place of the metre ones.
                float uvScale = part.UvScale;
                bool painted = false;
                if (shape != null && Result.Paint != null && Result.Paint.TryGet(part, out PartPaint paint))
                {
                    shape = paint.Mesh;
                    uvScale = 1;
                    painted = true;
                }

                for (int a = 0; a < part.ArrayCount; a++)
                for (int r = 0; r < part.RadialCount; r++)
                for (int m = 0; m < mirrors; m++)
                {
                    if (_stopped) return;
                    Matrix place = Rotation(part.Rotation + part.ArrayRotation * a) *
                                   Matrix.CreateTranslation(position + part.ArrayOffset * a);
                    if (r > 0)
                    {
                        float full = MathF.Abs(part.RadialAngle) >= 359.999f ? part.RadialCount : part.RadialCount - 1;
                        float angle = MathHelper.ToRadians(part.RadialAngle) * r / full;
                        place *= part.RadialAxis == 0 ? Matrix.CreateRotationX(angle)
                            : part.RadialAxis == 1 ? Matrix.CreateRotationY(angle) : Matrix.CreateRotationZ(angle);
                    }
                    var flip = Vector3.One;
                    for (int k = 0; k < part.Mirror.Count; k++)
                    {
                        if ((m & (1 << k)) == 0) continue;
                        if (part.Mirror[k] == 0) flip.X = -1;
                        else if (part.Mirror[k] == 1) flip.Y = -1;
                        else flip.Z = -1;
                    }
                    place = place * Matrix.CreateScale(flip) * parent;
                    // An odd number of X mirrors above a mesh puts it on the other side.
                    bool swapped = otherSide ^ (flip.X < 0);

                    string copySuffix = copy == 0 ? suffix : suffix + "_" + copy;
                    copy++;

                    if (++_parts > ModelSpecParser.MaxParts)
                    {
                        Stop(part, "more than " + ModelSpecParser.MaxParts + " parts after arrays and mirrors");
                        return;
                    }

                    if (shape != null)
                    {
                        // An imported shape keeps the file's normals unless the part asks for its own smoothing.
                        GenMesh mesh = shape.Finish(part.Scale, place, smooth, uvScale, part.SmoothAngle == null);
                        if (part.Skin != null && mesh.Imported?.Weights != null) mesh.Skin = Sided(part.Skin, swapped);
                        mesh.Painted = painted;
                        Result.Places.TryAdd(part.Name, new PartPlace(Matrix.CreateScale(part.Scale) * place, part));
                        mesh.Part = part.Name + copySuffix;
                        mesh.Material = part.Material;
                        mesh.Bones = Sided(bones, swapped);
                        _triangles += mesh.TriangleCount;
                        if (_triangles > MaxTriangles)
                        {
                            Stop(part, "more than " + MaxTriangles + " triangles; use fewer segments or copies");
                            return;
                        }
                        Result.Meshes.Add(mesh);
                    }

                    if (part.Children.Count > 0)
                        Group(part.Children, Matrix.CreateScale(part.Scale) * place, copySuffix, smooth, bones, swapped);
                }
            }

            private void Stop(PartSpec part, string message)
            {
                _stopped = true;
                Result.Errors.Add(new SpecIssue(part.Path, message, part.Name));
            }
        }

        public static Matrix Rotation(Vector3 degrees) =>
            Matrix.CreateRotationX(MathHelper.ToRadians(degrees.X)) *
            Matrix.CreateRotationY(MathHelper.ToRadians(degrees.Y)) *
            Matrix.CreateRotationZ(MathHelper.ToRadians(degrees.Z));

        private static bool IsSquare(Vector3 rotation) => IsSquare(rotation.X) && IsSquare(rotation.Y) && IsSquare(rotation.Z);

        private static bool IsSquare(float degrees) => MathF.Abs(degrees / 90 - MathF.Round(degrees / 90)) < 1e-4f;

        /// <summary>The bounds of a part with its own scale and rotation, at its own origin, before copies.</summary>
        public static BoundingBox LocalBounds(PartSpec part)
        {
            var points = new List<Vector3>();
            Matrix rotation = Rotation(part.Rotation);
            if (part.Shape != null && Shapes.Build(part, out _, out _) is { } shape)
                foreach (Vector3 p in shape.Points) points.Add(Vector3.Transform(p * part.Scale, rotation));

            foreach (PartSpec child in part.Children)
            {
                BoundingBox box = LocalBounds(child);
                foreach (Vector3 corner in box.GetCorners())
                    points.Add(Vector3.Transform((corner + child.Position) * part.Scale, rotation));
            }
            return points.Count == 0 ? new BoundingBox(Vector3.Zero, Vector3.Zero) : BoundingBox.CreateFromPoints(points);
        }

        // The position that puts "own" against a face of "target", centred and touching.
        private static Vector3 Against(BoundingBox target, BoundingBox own, string face)
        {
            Vector3 position = (target.Min + target.Max) * 0.5f - (own.Min + own.Max) * 0.5f;
            switch (face)
            {
                case "top": position.Z = target.Max.Z - own.Min.Z; break;
                case "bottom": position.Z = target.Min.Z - own.Max.Z; break;
                case "left": position.X = target.Min.X - own.Max.X; break;
                case "right": position.X = target.Max.X - own.Min.X; break;
                case "front": position.Y = target.Min.Y - own.Max.Y; break;
                case "back": position.Y = target.Max.Y - own.Min.Y; break;
            }
            return position;
        }

        private static void WarnRig(ModelBuildResult result)
        {
            if (result.Bones.Count == 0) return;
            BoundingBox box = result.Bounds();
            Vector3 size = box.Max - box.Min;
            float allowed = Math.Max(size.X, Math.Max(size.Y, size.Z)) * 0.1f;
            int[] moved = result.VerticesPerBone();
            for (int i = 0; i < result.Bones.Count; i++)
            {
                RigBone bone = result.Bones[i];
                if (moved[i] == 0 && !result.Bones.Any(b => b.Parent == i))
                    result.Warnings.Add("bone '" + bone.Name + "' moves no vertices");
                float outside = Vector3.Distance(bone.Head, Vector3.Clamp(bone.Head, box.Min, box.Max));
                if (outside > allowed)
                    result.Warnings.Add("bone '" + bone.Name + "' is " + (outside * 100).ToString("0.#") + " cm outside the model");
            }

            foreach (GenMesh mesh in result.Meshes)
            {
                var dominant = new int[result.Bones.Count];
                for (int v = 0; v < mesh.Positions.Length; v++) dominant[RigWeights.Dominant(mesh, v)]++;
                int enough = Math.Max(1, mesh.Positions.Length / 10);
                for (int child = 0; child < result.Bones.Count; child++)
                {
                    int parent = result.Bones[child].Parent;
                    if (parent < 0 || dominant[child] < enough || dominant[parent] < enough) continue;
                    // Bent at this joint: something has to sit where the two share.
                    bool shared = Enumerable.Range(0, mesh.Positions.Length).Any(v =>
                        RigWeights.WeightOf(mesh, v, child) >= 0.2f && RigWeights.WeightOf(mesh, v, parent) >= 0.2f);
                    if (shared) continue;
                    result.Warnings.Add("'" + mesh.Part + "' is bent at '" + result.Bones[child].Name +
                        "' but has no vertices near that joint: add loops");
                    break;
                }
            }

            foreach (string side in new[] { "Left", "Right" })
            {
                RigBone arm = result.Bones.FirstOrDefault(b => b.Name == "mixamorig:" + side + "Arm");
                RigBone lower = result.Bones.FirstOrDefault(b => b.Name == "mixamorig:" + side + "ForeArm");
                if (arm == null || lower == null) continue;
                Vector3 along = lower.Head - arm.Head;
                if (along.LengthSquared() > 1e-8f && MathF.Abs(along.Z) / along.Length() > MathF.Sin(MathHelper.ToRadians(20)))
                    result.Warnings.Add("'" + arm.Name + "' is not level: not a T-pose, shared Mixamo clips will bend the arms wrongly");
            }
        }

        private static void Warn(ModelBuildResult result)
        {
            WarnRig(result);
            if (result.Paint != null)
                foreach (string name in result.Paint.Parts.Where(p => !string.IsNullOrEmpty(p.Material.Mat))
                             .Select(p => p.Part.Material).Distinct())
                    result.Warnings.Add("material '" + name + "' is painted: the textures of its .mat are not used there");

            BoundingBox box = result.Bounds();
            Vector3 size = box.Max - box.Min;
            float largest = Math.Max(size.X, Math.Max(size.Y, size.Z));
            if (largest > 50) result.Warnings.Add("the model is " + largest.ToString("0.#") + " m large: did you mean centimetres?");
            else if (largest < 0.01f) result.Warnings.Add("the model is smaller than 1 cm: units are metres");

            var boxes = result.Meshes.Select(m => m.Bounds()).ToArray();
            int n = boxes.Length;

            if (result.Spec.Pivot == ModelPivot.Origin)
                for (int i = 0; i < n; i++)
                    if (boxes[i].Max.Z < -0.001f)
                        result.Warnings.Add("'" + result.Meshes[i].Part + "' is entirely below Z = 0");

            var duplicates = new Dictionary<string, string>();
            foreach (GenMesh mesh in result.Meshes)
            {
                string key = mesh.TriangleCount + ":" + string.Join(";", mesh.Positions
                    .Select(p => MathF.Round(p.X, 4) + "," + MathF.Round(p.Y, 4) + "," + MathF.Round(p.Z, 4))
                    .Distinct().OrderBy(s => s, StringComparer.Ordinal));
                if (duplicates.TryGetValue(key, out string first))
                    result.Warnings.Add("'" + mesh.Part + "' overlaps '" + first + "' exactly (duplicate mirror or copy?)");
                else duplicates[key] = mesh.Part;
            }

            // Floating parts: join everything within 2 mm, then report what is not joined to the biggest cluster.
            var cluster = Enumerable.Range(0, n).ToArray();
            int Find(int i)
            {
                while (cluster[i] != i) i = cluster[i] = cluster[cluster[i]];
                return i;
            }
            for (int i = 0; i < n; i++)
                for (int j = i + 1; j < n; j++)
                    if (Gap(boxes[i], boxes[j]) <= 0.002f) cluster[Find(i)] = Find(j);

            var volume = new Dictionary<int, float>();
            for (int i = 0; i < n; i++)
            {
                Vector3 s = boxes[i].Max - boxes[i].Min;
                int root = Find(i);
                volume.TryGetValue(root, out float sum);
                volume[root] = sum + Math.Max(s.X, 0.001f) * Math.Max(s.Y, 0.001f) * Math.Max(s.Z, 0.001f);
            }
            if (volume.Count < 2) return;
            int main = volume.OrderByDescending(p => p.Value).First().Key;

            foreach (var group in Enumerable.Range(0, n).Where(i => Find(i) != main).GroupBy(Find).Take(10))
            {
                int nearest = -1, from = -1;
                float gap = float.MaxValue;
                foreach (int i in group)
                    for (int j = 0; j < n; j++)
                    {
                        if (Find(j) == group.Key) continue;
                        float g = Gap(boxes[i], boxes[j]);
                        if (g < gap) (gap, nearest, from) = (g, j, i);
                    }
                result.Warnings.Add("'" + result.Meshes[from].Part + "' floats " + (gap * 100).ToString("0.#") +
                    " cm from '" + result.Meshes[nearest].Part + "' and touches nothing");
            }
        }

        private static float Gap(BoundingBox a, BoundingBox b)
        {
            Vector3 d = Vector3.Max(Vector3.Zero, Vector3.Max(a.Min - b.Max, b.Min - a.Max));
            return d.Length();
        }
    }
}
