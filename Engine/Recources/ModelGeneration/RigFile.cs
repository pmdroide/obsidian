using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Animation;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// The .rig file beside an imported model: a skeleton (when the file brings none), per-mesh bone lists and clips.
    /// The model file itself is never changed.
    /// </summary>
    public static class RigFile
    {
        public const string Extension = ".rig";
        public const string Kind = "rig";
        private static readonly string[] RootFields = { "version", "model", "scale", "rotation", "rig", "parts", "clips" };
        private static readonly string[] PartFields = { "name", "bones" };

        public static string Template(string key) =>
            "{\n  \"version\": 1,\n  \"model\": " + JsonSerializer.Serialize(key) + ",\n  \"parts\": []\n}\n";

        /// <summary>True for the text of a .rig, false for an .omodel: only a .rig names a "model".</summary>
        public static bool IsRigFile(string json)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(json ?? "", SpecReader.Options);
                return document.RootElement.ValueKind == JsonValueKind.Object && SpecReader.TryGet(document.RootElement, "model", out _);
            }
            catch (JsonException) { return false; }
        }

        /// <summary>
        /// The same kind of result a generated model builds to. Its meshes are the imported ones, scaled and turned;
        /// with <paramref name="bind"/> a rig's weights are computed. Pure: any thread.
        /// </summary>
        public static ModelBuildResult Build(string json, ImportedModel model, bool bind = true)
        {
            var result = new ModelBuildResult { Spec = new ModelSpec { Key = model.Key, Name = model.Key, Pivot = ModelPivot.Origin } };
            var reader = new SpecReader();
            JsonDocument document;
            try { document = JsonDocument.Parse(json, SpecReader.Options); }
            catch (JsonException ex)
            {
                result.Errors.Add(new SpecIssue("", "not valid JSON: " + ex.Message));
                return result;
            }
            using (document)
            {
                JsonElement root = document.RootElement;
                if (!reader.Object(root, "")) return Finish(result, reader);
                reader.CheckFields(root, "", RootFields);
                if (reader.Number(root, "version", "", 0, 0, 1000) != 1) reader.Error("version", "this file is version 1");
                string key = reader.Text(root, "model", "", null);
                if (key != model.Key) reader.Error("model", "this rig belongs to the model '" + model.Key + "'");

                float scale = reader.Number(root, "scale", "", 1, 0.0001f, 10000);
                Vector3 rotation = reader.Vector(root, "rotation", "", Vector3.Zero);
                Matrix turn = ModelBuilder.Rotation(rotation);
                Matrix transform = Matrix.CreateScale(scale) * turn;
                result.Turn = turn;

                SkinningData own = model.Skeleton;
                if (own != null && (SpecReader.TryGet(root, "rig", out _) || scale != 1 || rotation != Vector3.Zero))
                    reader.Error(SpecReader.TryGet(root, "rig", out _) ? "rig" : "scale",
                        "the file brings its own skeleton: only \"clips\" can be added to it");

                var boneNames = new HashSet<string>(StringComparer.Ordinal);
                if (own != null) boneNames.UnionWith(own.BoneNames);
                else result.Spec.Rig = RigSpecParser.Read(reader, root, boneNames);
                result.Spec.Clips = RigSpecParser.ReadClips(reader, root, boneNames, own != null);
                var lists = ReadParts(reader, root, model, result.Spec.Rig != null, boneNames);

                foreach (ImportedPart part in model.Parts)
                {
                    GenMesh source = part.Mesh;
                    var mesh = new GenMesh
                    {
                        Part = source.Part, Material = source.Material, Uvs = source.Uvs, Indices = source.Indices,
                        Positions = source.Positions.Select(p => Vector3.Transform(p, transform)).ToArray(),
                        Normals = source.Normals.Select(n => Vector3.TransformNormal(n, turn)).ToArray(),
                        BoneIndices = source.BoneIndices, BoneWeights = source.BoneWeights,
                        Bones = lists.GetValueOrDefault(source.Part),
                    };
                    result.Meshes.Add(mesh);
                }

                if (own != null) result.Bones.AddRange(Bones(own));
                else if (result.Spec.Rig is { } rig && reader.Errors.Count == 0)
                {
                    foreach (BoneSpec bone in rig.Bones) result.Bones.Add(new RigBone(bone.Name, bone.Parent, bone.Position, bone.Tail));
                    if (bind) RigWeights.Bind(result.Meshes, result.Bones, rig.Falloff);
                }
            }
            return Finish(result, reader);
        }

        private static ModelBuildResult Finish(ModelBuildResult result, SpecReader reader)
        {
            result.Errors.AddRange(reader.Errors);
            result.Warnings.AddRange(reader.Warnings.Select(w => w.Path + ": " + w.Message));
            return result;
        }

        private static Dictionary<string, IReadOnlyList<string>> ReadParts(SpecReader reader, JsonElement root,
            ImportedModel model, bool rigged, HashSet<string> bones)
        {
            var lists = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (!SpecReader.TryGet(root, "parts", out JsonElement parts)) return lists;
            if (parts.ValueKind != JsonValueKind.Array)
            {
                reader.Error("parts", "a list of { \"name\", \"bones\" }");
                return lists;
            }
            var meshes = model.Meshes;
            int i = 0;
            foreach (JsonElement item in parts.EnumerateArray())
            {
                string path = "parts[" + i++ + "]";
                reader.Id = null;
                if (!reader.Object(item, path)) continue;
                reader.CheckFields(item, path, PartFields);
                string name = reader.Text(item, "name", path, null);
                reader.Id = name;
                if (name == null || !meshes.Contains(name))
                {
                    reader.Error(path + ".name", "the model has no mesh '" + name + "'" + SpecReader.DidYouMean(name, meshes));
                    continue;
                }
                if (!SpecReader.TryGet(item, "bones", out JsonElement list)) continue;
                if (!rigged || list.ValueKind != JsonValueKind.Array)
                {
                    reader.Error(path + ".bones", rigged ? "a list of bone names" : "a bone list needs a \"rig\"");
                    continue;
                }
                var names = new List<string>();
                foreach (JsonElement bone in list.EnumerateArray())
                    if (bone.ValueKind == JsonValueKind.String && bones.Contains(bone.GetString())) names.Add(bone.GetString());
                    else reader.Error(path + ".bones", "no bone " + bone.GetRawText() + " in the rig");
                lists[name] = names;
            }
            reader.Id = null;
            return lists;
        }

        /// <summary>The bones of a skeleton a file brought, where its rest pose has them.</summary>
        public static List<RigBone> Bones(SkinningData skeleton)
        {
            var absolute = new Matrix[skeleton.BoneCount];
            for (int i = 0; i < absolute.Length; i++)
            {
                int parent = skeleton.ParentIndices[i];
                absolute[i] = skeleton.BindPose[i] * (parent < 0 ? skeleton.RootTransform : absolute[parent]);
            }
            var bones = new List<RigBone>();
            for (int i = 0; i < absolute.Length; i++)
            {
                Vector3 head = absolute[i].Translation;
                int child = Array.IndexOf(skeleton.ParentIndices, i);
                Vector3 tail = child >= 0 ? absolute[child].Translation
                    : skeleton.ParentIndices[i] >= 0 ? head + (head - absolute[skeleton.ParentIndices[i]].Translation) * 0.5f : head;
                bones.Add(new RigBone(skeleton.BoneNames[i], skeleton.ParentIndices[i], head, tail));
            }
            return bones;
        }
    }

    /// <summary>How a <see cref="SpecDocument"/> reads a .rig: its items are the meshes that have a bone list.</summary>
    public sealed class RigFileAdapter : SpecAdapter
    {
        public RigFileAdapter(ImportedModel model) => Model = model;

        public ImportedModel Model { get; }

        public override string Kind => RigFile.Kind;
        public override string ListField => "parts";
        public override string IdField => "name";
        public override string TypeField => "name";

        public override SpecCheck Check(string json)
        {
            ModelBuildResult result = RigFile.Build(json, Model, bind: false);
            return new SpecCheck(result.Errors, result.Warnings, result);
        }

        public override IEnumerable<string> ExtraOps => RigOperations.Ops;

        public override bool TryRun(string op, JsonObject fields, JsonObject root, ISet<string> touched) =>
            RigOperations.TryRun(op, fields, root, touched, Measure);

        public override IEnumerable<(string id, JsonObject item)> ExtraItems(JsonObject root) => RigOperations.ExtraItems(root);

        private (BoundingBox, Vector3) Measure(JsonObject root)
        {
            ModelBuildResult build = RigFile.Build(SpecDocument.Write(root), Model, bind: false);
            if (!build.Ok) throw new ArgumentException("fix the file's errors first: " + build.Errors[0]);
            return (build.Bounds(), Vector3.Zero);
        }

        public override IEnumerable<string> References(JsonObject item) => Array.Empty<string>();
        public override void RenameReference(JsonObject item, string from, string to) { }
        public override double[] Position(JsonObject item) => new double[3];

        public override void Move(JsonObject item, double[] by, double rotateZ, double[] centre) =>
            throw new ArgumentException("an imported model's meshes cannot be moved");

        public override void Reparent(JsonObject item, IReadOnlyList<JsonObject> oldParents,
            IReadOnlyList<JsonObject> newParents, object checkResult) =>
            throw new ArgumentException("an imported model's meshes have no parents here");
    }
}
