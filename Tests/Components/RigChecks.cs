using System.Diagnostics;
using System.Text.Json.Nodes;
using Engine.Animation;
using Engine.Physics;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

/// <summary>CPU checks for rigging in the Model Editor (Docs/Research/RigEditor/PLAN.md, phase 1).</summary>
internal static partial class RigChecks
{
    public static void Run()
    {
        Parser();
        Loops();
        Weights();
        Presets();
        Operations();
        Report();
        Clips();
        Console.WriteLine("Rig checks passed");
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Rig check failed: " + what);
    }

    private static string Bone(string name, string parent, string position, string extra = "") =>
        "{\"name\":\"" + name + "\"" + (parent == null ? "" : ",\"parent\":\"" + parent + "\"") +
        ",\"position\":" + position + extra + "}";

    private static ModelBuildResult Build(string parts, string bones, string extra = "") =>
        ModelBuilder.Build("{\"pivot\":\"origin\"" + extra + (bones == null ? "" : ",\"rig\":{\"bones\":[" + bones + "]}") +
                           ",\"parts\":[" + parts + "]}");

    private const string Box = "{\"name\":\"a\",\"shape\":\"box\",\"size\":[1,1,1]}";

    private static void OneError(ModelBuildResult result, string path, string what) =>
        Check(result.Errors.Count == 1 && result.Errors[0].Path == path,
            what + ": expected one error at " + path + ", got " + string.Join("; ", result.Errors));

    private static void Parser()
    {
        ModelBuildResult result = ModelBuilder.Build(
            "{\"pivot\":\"origin\",\"params\":{\"h\":2},\"rig\":{\"bones\":[" + Bone("b", "a", "[0,0,\"=h*0.75\"]") + "," +
            Bone("a", null, "[0,0,\"=h/4\"]") + "]},\"parts\":[" + Box + "]}");
        Check(result.Ok && result.Spec.Rig.Bones.Select(b => b.Name).SequenceEqual(new[] { "a", "b" }) &&
              result.Spec.Rig.Bones[1].Parent == 0 && result.Spec.Rig.Bones[1].Position.Z == 1.5f,
            "formulas work and bones come out parents first");
        Check(Vector3.Distance(result.Spec.Rig.Bones[0].Tail, new Vector3(0, 0, 1.5f)) < 1e-5f &&
              Vector3.Distance(result.Spec.Rig.Bones[1].Tail, new Vector3(0, 0, 2)) < 1e-5f,
            "tails default to the children, or half the parent's length on");

        string root = Bone("a", null, "[0,0,0.1]");
        OneError(Build(Box, root + "," + Bone("b", null, "[0,0,1]")), "rig.bones[1].parent", "two roots");
        OneError(Build(Box, root + "," + Bone("b", "c", "[0,0,1]") + "," + Bone("c", "b", "[0,0,1]")),
            "rig.bones[1].parent", "a cycle");
        OneError(Build(Box, root + "," + Bone("b", "aa", "[0,0,1]")), "rig.bones[1].parent", "an unknown parent");
        OneError(Build(Box, root + "," + Bone("a", "a", "[0,0,1]")), "rig.bones[1].name", "a duplicate name");
        OneError(Build(Box, string.Join(",", Enumerable.Range(0, 129).Select(i => Bone("b" + i, i == 0 ? null : "b0", "[0,0,1]")))),
            "rig.bones", "129 bones");
        const string named = "{\"name\":\"a\",\"shape\":\"box\",\"bones\":[\"zz\"]}";
        OneError(Build(named, root), "parts[0].bones[0]", "a part naming a missing bone");
        ModelBuildResult unrigged = Build(named.Replace("\"box\"", "\"box\",\"size\":[1,1,1]"), null);
        Check(unrigged.Ok && unrigged.Warnings.Any(w => w.Contains("parts[0].bones")), "bones without a rig are ignored with a warning");

        Check(RigNames.Swap("mixamorig:LeftUpLeg") == "mixamorig:RightUpLeg" && RigNames.Swap("arm_r") == "arm_l" &&
              RigNames.Swap("hand_L") == "hand_R" && RigNames.Swap("Spine") == null, "side names swap");
    }

    private static float Volume(GenMesh mesh)
    {
        float volume = 0;
        for (int t = 0; t < mesh.Indices.Length; t += 3)
            volume += Vector3.Dot(mesh.Positions[mesh.Indices[t]],
                Vector3.Cross(mesh.Positions[mesh.Indices[t + 1]], mesh.Positions[mesh.Indices[t + 2]]));
        return volume / 6;
    }

    private static void Loops()
    {
        string[] shapes =
        {
            "\"shape\":\"cylinder\",\"radius\":0.2,\"height\":1",
            "\"shape\":\"capsule\",\"radius\":0.2,\"height\":1",
            "\"shape\":\"box\",\"size\":[0.4,0.4,1]",
            "\"shape\":\"box\",\"size\":[0.4,0.4,1],\"bevel\":0.05",
            "\"shape\":\"sweep\",\"profile\":[[-0.1,-0.1],[0.1,-0.1],[0.1,0.1],[-0.1,0.1]],\"path\":[[0,0,0],[0,0,1],[1,0,1]]",
        };
        foreach (string shape in shapes)
        {
            GenMesh plain = Build("{\"name\":\"a\"," + shape + "}", null).Meshes[0];
            GenMesh zero = Build("{\"name\":\"a\",\"loops\":0," + shape + "}", null).Meshes[0];
            GenMesh cut = Build("{\"name\":\"a\",\"loops\":5," + shape + "}", null).Meshes[0];
            BoundingBox a = plain.Bounds(), b = cut.Bounds();
            Check(plain.Positions.SequenceEqual(zero.Positions) && plain.Indices.SequenceEqual(zero.Indices),
                "loops 0 changes nothing: " + shape);
            Check(cut.TriangleCount > plain.TriangleCount && cut.OpenEdges() == 0 &&
                  Vector3.Distance(a.Min, b.Min) < 1e-5f && Vector3.Distance(a.Max, b.Max) < 1e-5f &&
                  Math.Abs(Volume(plain) - Volume(cut)) < 1e-4f,
                "loops keep the shape watertight and the same: " + shape + " (" + cut.OpenEdges() + " open, volume " +
                Volume(plain) + " / " + Volume(cut) + ")");
        }

        ModelBuildResult painted = ModelBuilder.Build(
            "{\"parts\":[{\"name\":\"a\",\"shape\":\"cylinder\",\"radius\":0.2,\"height\":1,\"loops\":5," +
            "\"paint\":[{\"id\":\"f\",\"kind\":\"fill\",\"color\":\"#FF0000\"}]}]}");
        Check(painted.Ok, "a painted looped cylinder builds: " + string.Join("; ", painted.Errors));
        var charts = painted.Paint.Parts[0].Charts;
        for (int i = 0; i < charts.Count; i++)
            for (int j = i + 1; j < charts.Count; j++)
                Check(!new Rectangle(charts[i].X, charts[i].Y, charts[i].Width, charts[i].Height)
                    .Intersects(new Rectangle(charts[j].X, charts[j].Y, charts[j].Width, charts[j].Height)),
                    "its charts do not overlap");
    }

    private static float Weight(ModelBuildResult result, int mesh, int vertex, string bone) =>
        RigWeights.WeightOf(result.Meshes[mesh], vertex, result.Bones.FindIndex(b => b.Name == bone));

    private static void Weights()
    {
        // A vertical capsule with two bones of 0.6 m, radius 0.1.
        string two = Bone("low", null, "[0,0,0]") + "," + Bone("high", "low", "[0,0,0.6]", ",\"tail\":[0,0,1.2]");
        ModelBuildResult result = Build("{\"name\":\"a\",\"shape\":\"cylinder\",\"radius\":0.1,\"height\":1.2,\"loops\":11," +
                                        "\"position\":[0,0,0.6]}", two);
        Check(result.Ok, "the two-bone capsule builds: " + string.Join("; ", result.Errors));
        GenMesh mesh = result.Meshes[0];
        int middle = 0, joint = 0;
        for (int v = 0; v < mesh.Positions.Length; v++)
        {
            Vector4 w = mesh.BoneWeights[v];
            Check(w.X is >= 0 and <= 1 && w.Y >= 0 && w.Z >= 0 && w.W >= 0 && Math.Abs(w.X + w.Y + w.Z + w.W - 1) < 1e-4f,
                "weights are in 0..1 and sum to 1");
            Vector3 p = mesh.Positions[v];
            if (new Vector2(p.X, p.Y).Length() < 0.09f) continue;
            if (Math.Abs(p.Z - 0.3f) < 0.01f) { middle++; Check(Weight(result, 0, v, "low") >= 0.95f, "halfway along a slender bone"); }
            if (Math.Abs(p.Z - 0.6f) < 0.01f) { joint++; Check(Weight(result, 0, v, "low") is > 0.45f and < 0.55f, "the joint ring is shared"); }
        }
        Check(middle > 0 && joint > 0, "there are vertices at the middle and the joint");

        result = Build("{\"name\":\"a\",\"shape\":\"box\",\"bones\":[\"high\"]}", two);
        Check(Enumerable.Range(0, result.Meshes[0].Positions.Length).All(v => Weight(result, 0, v, "high") == 1),
            "a one-bone part is rigid");

        string legs = Bone("hips", null, "[0,0,1]", ",\"tail\":[0,0,1.1]") + "," +
                      Bone("LeftUpLeg", "hips", "[0.11,0,0.9]", ",\"tail\":[0.11,0,0.5]") + "," +
                      Bone("RightUpLeg", "hips", "[-0.11,0,0.9]", ",\"tail\":[-0.11,0,0.5]");
        result = Build("{\"name\":\"a\",\"shape\":\"cylinder\",\"radius\":0.1,\"height\":0.4,\"position\":[0.11,0,0.7],\"mirror\":[\"x\"]}", legs);
        for (int m = 0; m < 2; m++)
            for (int v = 0; v < result.Meshes[m].Positions.Length; v++)
            {
                bool left = result.Meshes[m].Positions[v].X > 0;
                Check(Weight(result, m, v, left ? "RightUpLeg" : "LeftUpLeg") == 0, "thighs 2 cm apart share no weight");
            }

        string arms = Bone("Spine", null, "[0,0,1]") + "," + Bone("LeftArm", "Spine", "[0.2,0,1]", ",\"tail\":[0.5,0,1]") +
                      "," + Bone("RightArm", "Spine", "[-0.2,0,1]", ",\"tail\":[-0.5,0,1]");
        result = Build("{\"name\":\"arm\",\"shape\":\"box\",\"size\":[0.3,0.1,0.1],\"position\":[0.35,0,1],\"bones\":[\"LeftArm\"],\"mirror\":[\"x\"]}", arms);
        Check(Weight(result, 0, 0, "LeftArm") == 1 && Weight(result, 1, 0, "RightArm") == 1,
            "a list on a mirrored copy goes to the other side");
        result = Build("{\"name\":\"g\",\"mirror\":[\"x\"],\"bones\":[\"LeftArm\"],\"children\":[" +
                       "{\"name\":\"arm\",\"shape\":\"box\",\"size\":[0.3,0.1,0.1],\"position\":[0.35,0,1]}]}", arms);
        Check(result.Ok && Weight(result, 0, 0, "LeftArm") == 1 && Weight(result, 1, 0, "RightArm") == 1,
            "a group's list counts for its children and mirrors with the group");

        string limb = "{\"name\":\"a\",\"shape\":\"capsule\",\"radius\":0.2,\"height\":1.4,\"loops\":20,\"position\":[0,0,0.6]}";
        GenMesh once = Build(limb, two).Meshes[0], again = Build(limb, two).Meshes[0];
        Check(once.BoneIndices.SequenceEqual(again.BoneIndices) && once.BoneWeights.SequenceEqual(again.BoneWeights),
            "the same spec gives the same weights");

        // Goal: 20 000 vertices and 22 bones in under 15 ms in Release.
        var random = new Random(1);
        var bones = Enumerable.Range(0, 22).Select(i => new RigBone("b" + i, i - 1,
            new Vector3(0, 0, i * 0.08f), new Vector3(0, 0, i * 0.08f + 0.08f))).ToList();
        var big = new GenMesh
        {
            Positions = Enumerable.Range(0, 20000)
                .Select(_ => new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() * 1.8f)).ToArray(),
        };
        RigWeights.Bind(new[] { big }, bones, 4);
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) RigWeights.Bind(new[] { big }, bones, 4);
        Console.WriteLine($"rig weights: 20000 vertices, 22 bones in {timer.Elapsed.TotalMilliseconds / 20:0.##} ms");
    }

    private static void Presets()
    {
        foreach (string preset in RigPresets.Names)
        {
            var size = preset == "quadruped" ? new Vector3(0.4f, 1.2f, 0.8f) : new Vector3(1.6f, 0.3f, 1.75f);
            var bounds = new BoundingBox(new Vector3(-size.X / 2, -size.Y / 2, 0), new Vector3(size.X / 2, size.Y / 2, size.Z));
            JsonArray list = RigPresets.Make(preset, bounds, Vector3.Zero);
            var json = new JsonObject
            {
                ["pivot"] = "origin",
                ["rig"] = new JsonObject { ["bones"] = list },
                ["parts"] = new JsonArray(new JsonObject
                {
                    ["name"] = "a", ["shape"] = "box", ["size"] = new JsonArray(size.X, size.Y, size.Z),
                    ["position"] = new JsonArray(0, 0, size.Z / 2),
                }),
            };
            ModelBuildResult result = ModelBuilder.Build(json.ToJsonString());
            Check(result.Ok, preset + " parses: " + string.Join("; ", result.Errors));
            Check(result.Bones[0].Head.Length() > 0.005f, preset + ": the root is not on the origin");

            foreach (RigBone bone in result.Bones)
                if (RigNames.Swap(bone.Name) is { } other)
                {
                    RigBone mirrored = result.Bones.Single(b => b.Name == other);
                    Check(mirrored.Head == new Vector3(-bone.Head.X, bone.Head.Y, bone.Head.Z) &&
                          mirrored.Tail == new Vector3(-bone.Tail.X, bone.Tail.Y, bone.Tail.Z), preset + ": " + bone.Name + " is mirrored exactly");
                }

            if (preset is "humanoid" or "quadruped")
            {
                RagdollRig rig = Ragdoll(result.Bones);
                var expected = preset == "humanoid" ? RagdollSkeletonType.Humanoid : RagdollSkeletonType.Quadruped;
                Check(rig != null && rig.Type == expected, preset + " makes a " + expected + " ragdoll, not " + rig?.Type);
                if (preset == "humanoid")
                    Check(result.Bones.Count == 22 &&
                          Math.Abs(result.Bones.Single(b => b.Name == "mixamorig:LeftHand").Tail.X - size.X / 2) < 1e-3f,
                        "22 bones, and the hand reaches the side of the model");
            }
        }
    }

    // A ragdoll over points scattered along every bone, as a skin would be.
    private static RagdollRig Ragdoll(IReadOnlyList<RigBone> bones)
    {
        var skeleton = new SkinningData
        {
            BoneNames = bones.Select(b => b.Name).ToArray(),
            ParentIndices = bones.Select(b => b.Parent).ToArray(),
            BindPose = new Matrix[bones.Count],
            InverseBindPose = new Matrix[bones.Count],
        };
        var positions = new List<Vector3>();
        var owners = new List<int>();
        var random = new Random(1);
        for (int i = 0; i < bones.Count; i++)
        {
            skeleton.BindPose[i] = Matrix.CreateTranslation(bones[i].Parent < 0
                ? bones[i].Head : bones[i].Head - bones[bones[i].Parent].Head);
            skeleton.InverseBindPose[i] = Matrix.CreateTranslation(-bones[i].Head);
            for (int v = 0; v < 64; v++)
            {
                var jitter = new Vector3(random.NextSingle() - 0.5f, random.NextSingle() - 0.5f, random.NextSingle() - 0.5f) * 0.05f;
                positions.Add(Vector3.Lerp(bones[i].Head, bones[i].Tail, v / 63f) + jitter);
                owners.Add(i);
            }
        }
        return RagdollRig.Build(skeleton, positions, owners);
    }

    private static void Operations()
    {
        const string start =
            "{\n  // kept by undo\n  \"pivot\": \"origin\",\n  \"parts\": [ { \"name\": \"body\", \"shape\": \"box\", \"size\": [1, 0.3, 1.8], \"position\": [0, 0, 0.9] } ]\n}";
        using var document = new SpecDocument(ModelSpecAdapter.Instance, start);
        SpecApplyResult Apply(string op, int? revision = null) =>
            document.Apply(revision ?? document.Revision, (JsonArray)JsonNode.Parse("[" + op + "]")!, "check", "check");
        void Ok(string op)
        {
            SpecApplyResult result = Apply(op);
            Check(result.Ok, op + ": " + string.Join("; ", result.Errors));
        }
        ModelSpec Spec() => ModelSpecParser.Parse(document.Text, out _);
        BoneSpec Named(string name) => Spec().Rig.Bones.Single(b => b.Name == name);
        string Parent(string name) => Named(name).Parent < 0 ? null : Spec().Rig.Bones[Named(name).Parent].Name;

        Ok("{\"op\":\"rig\",\"action\":\"preset\",\"preset\":\"humanoid\"}");
        Check(Spec().Rig.Bones.Count == 22, "preset makes 22 bones");
        Check(document.Undo("check").Ok && document.Text == start, "undo gives back the exact text");
        Check(document.Redo("check").Ok, "redo");

        Ok("{\"op\":\"bone\",\"action\":\"add\",\"fields\":{\"parent\":\"mixamorig:LeftHand\",\"position\":[0.6,0,\"=1.4\"]}}");
        Check(Spec().Rig.Bones.Count == 23 && Parent("bone") == "mixamorig:LeftHand", "add names the bone");
        Ok("{\"op\":\"bone\",\"action\":\"rename\",\"id\":\"bone\",\"to\":\"Left_tool\"}");
        Ok("{\"op\":\"set\",\"id\":\"body\",\"fields\":{\"bones\":[\"Left_tool\",\"mixamorig:Spine\"]}}");
        Ok("{\"op\":\"bone\",\"action\":\"rename\",\"id\":\"mixamorig:Spine\",\"to\":\"Back\"}");
        Check(Parent("mixamorig:Spine1") == "Back" && Spec().Parts[0].Bones.SequenceEqual(new[] { "Left_tool", "Back" }),
            "rename updates parents and parts");
        Ok("{\"op\":\"bone\",\"action\":\"set\",\"id\":\"Back\",\"fields\":{\"tail\":[0,0,1.2]}}");
        Ok("{\"op\":\"bone\",\"action\":\"set\",\"id\":\"Back\",\"fields\":{\"tail\":null}}");

        Vector3 hand = Named("mixamorig:LeftHand").Position;
        Ok("{\"op\":\"bone\",\"action\":\"move\",\"id\":\"mixamorig:LeftForeArm\",\"by\":[0,0,0.1]}");
        Check(Math.Abs(Named("mixamorig:LeftHand").Position.Z - hand.Z - 0.1f) < 1e-4f && document.Text.Contains("\"=(1.4)+0.1\""),
            "move takes the descendants and keeps formulas");
        Ok("{\"op\":\"bone\",\"action\":\"move\",\"id\":\"mixamorig:LeftForeArm\",\"by\":[0,0,-0.1],\"only\":true}");
        Check(Math.Abs(Named("mixamorig:LeftHand").Position.Z - hand.Z - 0.1f) < 1e-4f, "only moves that joint");

        Ok("{\"op\":\"bone\",\"action\":\"add\",\"id\":\"LeftExtra\",\"fields\":{\"parent\":\"mixamorig:LeftHand\",\"position\":[\"=0.7\",0,1.5]}}");
        Ok("{\"op\":\"bone\",\"action\":\"add\",\"id\":\"Left_end\",\"fields\":{\"parent\":\"LeftExtra\",\"position\":[0.8,0,1.5]}}");
        Ok("{\"op\":\"bone\",\"action\":\"mirror\",\"id\":\"LeftExtra\"}");
        Check(Parent("RightExtra") == "mixamorig:RightHand" && Named("RightExtra").Position.X == -0.7f &&
              Parent("Right_end") == null == false, "mirror builds the other side");
        string mirrored = document.Text;
        SpecApplyResult same = Apply("{\"op\":\"bone\",\"action\":\"mirror\",\"id\":\"LeftExtra\"}");
        Check(same.Ok && document.Text == mirrored && same.ChangedIds.Count == 0, "mirroring twice changes nothing");

        Ok("{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"Left_tool\"}");
        Check(Spec().Parts[0].Bones.SequenceEqual(new[] { "Back" }), "remove takes the name out of part lists");
        Ok("{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"Back\"}");
        Check(Parent("mixamorig:Spine1") == "mixamorig:Hips" && Spec().Parts[0].Bones == null, "children move up, empty lists go");
        SpecApplyResult refused = Apply("{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"mixamorig:Hips\"}");
        Check(!refused.Ok && refused.Errors.Any(e => e.Message.Contains("one root")), "removing a root with two children is refused");
        SpecApplyResult unknown = Apply("{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"mixamorig:Hip\"}");
        Check(!unknown.Ok && unknown.Errors[0].Message.Contains("mixamorig:Hips"), "an unknown bone suggests one");

        // Two edits from the same revision: different bones merge, the same bone conflicts.
        int seen = document.Revision;
        Check(Apply("{\"op\":\"bone\",\"action\":\"move\",\"id\":\"mixamorig:Head\",\"by\":[0,0,0.01]}", seen).Ok, "first edit");
        Check(Apply("{\"op\":\"bone\",\"action\":\"move\",\"id\":\"mixamorig:LeftFoot\",\"by\":[0,0.01,0]}", seen).Ok,
            "another bone merges");
        SpecApplyResult conflict = Apply("{\"op\":\"bone\",\"action\":\"move\",\"id\":\"mixamorig:Head\",\"by\":[0,0,0.01]}", seen);
        Check(!conflict.Ok && conflict.Code == SpecDocument.RevisionConflict, "the same bone conflicts");

        Ok("{\"op\":\"rig\",\"action\":\"clear\"}");
        Check(Spec().Rig == null && Spec().Parts[0].Bones == null, "clear removes the rig");
        foreach (string preset in RigPresets.Names) Ok("{\"op\":\"rig\",\"action\":\"preset\",\"preset\":\"" + preset + "\"}");
    }

    private static void Report()
    {
        string bones = Bone("mixamorig:Hips", null, "[0,0,0.5]") + "," +
                       Bone("mixamorig:LeftArm", "mixamorig:Hips", "[0.1,0,1]", ",\"tail\":[0.2,0,0.7]") + "," +
                       Bone("mixamorig:LeftForeArm", "mixamorig:LeftArm", "[0.2,0,0.7]") + "," +
                       Bone("far", "mixamorig:Hips", "[9,0,0]");
        ModelBuildResult result = Build("{\"name\":\"a\",\"shape\":\"cylinder\",\"radius\":0.1,\"height\":1,\"position\":[0.1,0,0.5]}", bones);
        ModelBuildReport report = result.Report();
        Check(report.Bones.Count == 4 && report.Bones[1].Parent == "mixamorig:Hips" &&
              report.Bones.Sum(b => b.Vertices) == report.Vertices, "the report lists the bones");
        string warnings = string.Join(" | ", report.Warnings);
        Check(warnings.Contains("'far' moves no vertices") && warnings.Contains("'far' is") && warnings.Contains("not a T-pose"),
            "warnings: " + warnings);

        string two = Bone("low", null, "[0,0,0.01]") + "," + Bone("high", "low", "[0,0,0.6]", ",\"tail\":[0,0,1.2]");
        const string arm = "{\"name\":\"a\",\"shape\":\"cylinder\",\"radius\":0.1,\"height\":1.2,\"position\":[0,0,0.6]";
        Check(Build(arm + "}", two).Warnings.Any(w => w.Contains("add loops")), "a tube without loops is warned about");
        Check(!Build(arm + ",\"loops\":5}", two).Warnings.Any(w => w.Contains("add loops")), "and not with them");
    }
}
