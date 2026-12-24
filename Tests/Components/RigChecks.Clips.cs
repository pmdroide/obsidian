using System.Text.Json.Nodes;
using Engine.Animation;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

// Phase 5.1: the "clips" block, its baking and the "clip" operation.
internal static partial class RigChecks
{
    private static string Rigged(string clips) =>
        "{\"version\":1,\"name\":\"post\",\"pivot\":\"origin\",\"rig\":{\"bones\":[" +
        Bone("base", null, "[0,0,0.1]") + "," + Bone("LeftArm", "base", "[0.2,0,0.5]") + "," + Bone("LeftHand", "LeftArm", "[0.6,0,0.5]") +
        "]},\"clips\":[" + clips + "],\"parts\":[" + Box + "]}";

    private static void SameTurn(Quaternion a, Quaternion b, string what)
    {
        // atan2 keeps its precision near zero, where acos of a float does not.
        Quaternion d = Quaternion.Concatenate(Quaternion.Conjugate(a), b);
        float angle = MathHelper.ToDegrees(2 * MathF.Atan2(new Vector3(d.X, d.Y, d.Z).Length(), MathF.Abs(d.W)));
        Check(angle < 0.01f, what + $": {angle} degrees apart");
    }

    private static Quaternion Sampled(AnimationClip clip, int bone, float time)
    {
        clip.Tracks.Single(t => t.BoneIndex == bone).Sample(time, out _, out Quaternion rotation, out _);
        return rotation;
    }

    private static void Clips()
    {
        const string wave = "{\"name\":\"Wave\",\"duration\":2,\"loop\":true,\"keys\":[" +
            "{\"time\":0,\"pose\":{\"LeftArm\":[0,-60,0]},\"ease\":\"smooth\"}," +
            "{\"time\":0.813,\"pose\":{\"LeftArm\":[10,-20,30]},\"ease\":\"linear\"}," +
            "{\"time\":1.2,\"pose\":{\"LeftArm\":[0,0,0],\"LeftHand\":[0,0,45]},\"root\":[0,0,-0.1],\"ease\":\"hold\"}," +
            "{\"time\":1.6,\"pose\":{\"LeftHand\":[0,0,-45]}}]}";
        ModelBuildResult build = ModelBuilder.Build(Rigged(wave));
        Check(build.Ok, "a clip reads: " + string.Join("; ", build.Errors));
        SkinningData skeleton = GeneratedModelFactory.Skeleton(build.Bones, build.Spec.Clips);
        AnimationClip clip = skeleton.FindClip("wave");
        Check(clip is { Duration: 2 } && clip.Tracks.Length == 3, "it is baked: the root and the two posed bones");

        int arm = skeleton.FindBone("LeftArm"), hand = skeleton.FindBone("LeftHand");
        foreach (ClipKey key in build.Spec.Clips[0].Keys)
            foreach (var (name, degrees) in key.Pose)
                SameTurn(Sampled(clip, skeleton.FindBone(name), key.Time), ClipBaker.Turn(degrees), $"{name} at its key {key.Time}");

        Quaternion first = ClipBaker.Turn(new Vector3(0, -60, 0)), second = ClipBaker.Turn(new Vector3(10, -20, 30));
        SameTurn(Sampled(clip, arm, 0.4065f), Quaternion.Slerp(first, second, 0.5f), "smooth is half way at half time");
        SameTurn(Sampled(clip, arm, 0.2f), Quaternion.Slerp(first, second, Smooth(0.2f / 0.813f)), "and slower at the ends");
        SameTurn(Sampled(clip, arm, 1.0065f), Quaternion.Slerp(second, Quaternion.Identity, 0.5f), "linear");
        Quaternion up = ClipBaker.Turn(new Vector3(0, 0, 45));
        SameTurn(Sampled(clip, hand, 1.598f), up, "hold stays");
        SameTurn(Sampled(clip, hand, 1.6f), ClipBaker.Turn(new Vector3(0, 0, -45)), "then jumps");
        SameTurn(Sampled(clip, arm, 2), Sampled(clip, arm, 0), "a loop ends where it starts");
        SameTurn(Sampled(clip, hand, 2), Sampled(clip, hand, 0), "for every bone");
        clip.Tracks.Single(t => t.BoneIndex == 0).Sample(1.2f, out Vector3 moved, out _, out _);
        Check(Vector3.Distance(moved, skeleton.BindPose[0].Translation + new Vector3(0, 0, -0.1f)) < 1e-4f, "root moves the root bone");

        // A skeleton from a file: the rest pose is turned. The clip gives the same pose as BonePose.
        skeleton.BindPose[arm] = Matrix.CreateRotationZ(0.7f) * Matrix.CreateRotationX(-0.4f) * skeleton.BindPose[arm];
        AnimationClip turned = ClipBaker.Bake(build.Spec.Clips[0], skeleton);
        var player = new AnimationPlayer(skeleton);
        player.SetClip(turned, skeleton);
        player.Evaluate(0.813f);
        Matrix byClip = player.BoneTransforms[hand];
        var posed = new AnimationPlayer(skeleton) { Overrides = new BonePose() };
        posed.Overrides.Load(new Dictionary<string, Quaternion> { ["LeftArm"] = second });
        posed.Evaluate(0);
        // The clip also moves the root (its only root key holds over the whole clip).
        Matrix byPose = posed.BoneTransforms[hand];
        Check(Vector3.Distance(byClip.Translation, byPose.Translation + new Vector3(0, 0, -0.1f)) < 1e-3f, "a turned rest pose poses like BonePose");

        // By name onto another skeleton.
        var other = GeneratedModelFactory.Skeleton(ModelBuilder.Build(Rigged("").Replace("[0.6,0,0.5]", "[0.9,0,0.5]")).Bones);
        var retarget = new AnimationPlayer(other);
        retarget.SetClip(clip, GeneratedModelFactory.Skeleton(build.Bones, build.Spec.Clips));
        retarget.Evaluate(0.813f);
        Check(retarget.IsRetargeted && Vector3.Distance(retarget.BoneTransforms[hand].Translation,
                  other.RootTransform.Translation + new Vector3(0.6f, 0, 0.5f)) > 0.05f, "a clip retargets by name");

        OneError(ModelBuilder.Build(Rigged(wave).Replace("\"time\":1.6", "\"time\":2.5")), "clips[0].keys[3].time", "a key after the end");
        OneError(ModelBuilder.Build(Rigged(wave).Replace("\"LeftHand\":[0,0,-45]", "\"LeftHnd\":[0,0,-45]")), "clips[0].keys[3].pose",
            "an unknown bone in a pose");
        OneError(ModelBuilder.Build(Rigged(wave + "," + wave.Replace("Wave", "WAVE"))), "clips[1].name", "a duplicate clip name");
        OneError(ModelBuilder.Build(Rigged(wave.Replace("\"ease\":\"hold\"", "\"ease\":\"bounce\""))), "clips[0].keys[2].ease", "an unknown ease");
        ClipOperations();
    }

    private static float Smooth(float t) => t * t * (3 - 2 * t);

    private static void ClipOperations()
    {
        string start = SpecDocument.Write(JsonNode.Parse(Rigged(""))!.AsObject());
        using var document = new SpecDocument(ModelSpecAdapter.Instance, start);
        SpecApplyResult Apply(string op) => document.Apply(document.Revision, (JsonArray)JsonNode.Parse("[" + op + "]")!, "check", "check");
        SpecApplyResult Ok(string op)
        {
            string before = document.Text;
            SpecApplyResult result = Apply(op);
            Check(result.Ok, op + ": " + string.Join("; ", result.Errors));
            string after = document.Text;
            if (before == after) return result;
            Check(document.Undo("check").Ok && document.Text == before, "undo of " + op);
            Check(document.Redo("check").Ok && document.Text == after, "redo of " + op);
            return result;
        }
        JsonObject Clip(string name) => (JsonObject)JsonNode.Parse(document.Text)!["clips"]!.AsArray()
            .First(c => (string)c!["name"]! == name)!;
        List<double> Times(string name) => Clip(name)["keys"]!.AsArray().Select(k => (double)k!["time"]!).ToList();

        Ok("{\"op\":\"clip\",\"action\":\"add\",\"id\":\"Wave\",\"fields\":{\"duration\":1,\"loop\":true}}");
        Ok("{\"op\":\"clip\",\"action\":\"key\",\"id\":\"Wave\",\"time\":0.5,\"pose\":{\"LeftArm\":[0,-30,0]}}");
        Ok("{\"op\":\"clip\",\"action\":\"key\",\"id\":\"Wave\",\"time\":0,\"pose\":{\"LeftArm\":[0,0,0]},\"ease\":\"linear\"}");
        Ok("{\"op\":\"clip\",\"action\":\"key\",\"id\":\"Wave\",\"time\":0.5,\"pose\":{\"LeftHand\":[0,0,20]},\"root\":[0,0,0.1]}");
        Check(Times("Wave").SequenceEqual(new[] { 0.0, 0.5 }) && Clip("Wave")["keys"]![1]!["pose"]!.AsObject().Count == 2,
            "keys stay in time order and a second edit merges into the key");
        Ok("{\"op\":\"clip\",\"action\":\"key\",\"id\":\"Wave\",\"time\":0.5,\"pose\":{\"LeftHand\":null}}");
        Check(Clip("Wave")["keys"]![1]!["pose"]!.AsObject().Count == 1, "null takes a bone out of a key");
        Ok("{\"op\":\"clip\",\"action\":\"moveKey\",\"id\":\"Wave\",\"time\":0.5,\"to\":0.8}");
        Check(Times("Wave").SequenceEqual(new[] { 0.0, 0.8 }), "a key moves in time");
        Check(!Apply("{\"op\":\"clip\",\"action\":\"moveKey\",\"id\":\"Wave\",\"time\":0.8,\"to\":0}").Ok, "not onto another key");
        Check(!Apply("{\"op\":\"clip\",\"action\":\"set\",\"id\":\"Wave\",\"fields\":{\"duration\":0.5}}").Ok, "a key may not fall off the end");
        Ok("{\"op\":\"clip\",\"action\":\"set\",\"id\":\"Wave\",\"fields\":{\"duration\":2}}");
        Ok("{\"op\":\"clip\",\"action\":\"duplicate\",\"id\":\"Wave\"}");
        Ok("{\"op\":\"clip\",\"action\":\"rename\",\"id\":\"Wave_2\",\"to\":\"Nod\"}");
        Ok("{\"op\":\"clip\",\"action\":\"removeKey\",\"id\":\"Nod\",\"time\":0}");
        Check(Times("Nod").Count == 1 && Times("Wave").Count == 2, "the copy is its own");

        Ok("{\"op\":\"bone\",\"action\":\"rename\",\"id\":\"LeftArm\",\"to\":\"Arm\"}");
        Check(Clip("Wave")["keys"]![0]!["pose"]!["Arm"] != null && Clip("Nod")["keys"]![0]!["pose"]!["Arm"] != null, "poses follow a rename");
        Ok("{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"LeftHand\"}");
        Ok("{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"Arm\"}");
        Check(Clip("Wave")["keys"]!.AsArray().All(k => k!["pose"]?["Arm"] == null) && ModelBuilder.Build(document.Text).Ok,
            "and a removed bone leaves them");
        Ok("{\"op\":\"clip\",\"action\":\"remove\",\"id\":\"Nod\"}");
        Ok("{\"op\":\"rig\",\"action\":\"clear\"}");
        Check(JsonNode.Parse(document.Text)!["clips"] == null, "removing the rig removes the clips");
    }
}
