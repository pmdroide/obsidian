using System.Text.Json.Nodes;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Ready-made starts for the humanoid rig (mixamorig: names, facing the front view, arms out). They are ordinary
    /// clips: once added they are edited like any other. Arms: +Y lowers the left one and raises the right one.
    /// Legs: -X swings a thigh forward, +X bends a knee.
    /// </summary>
    public static class ClipPresets
    {
        public static readonly string[] Names = { "Idle", "Wave", "Jump" };

        private const string Idle = """
            {"duration":3,"loop":true,"keys":[
              {"time":0,"pose":{"LeftArm":[0,72,0],"RightArm":[0,-72,0],"LeftForeArm":[0,6,0],"RightForeArm":[0,-6,0],"Spine1":[0,0,0],"Head":[0,0,0]},"root":[0,0,0]},
              {"time":1.5,"pose":{"LeftArm":[0,69,0],"RightArm":[0,-69,0],"Spine1":[-2.5,0,0],"Head":[2,0,0]},"root":[0,0,-0.008]}]}
            """;

        private const string Wave = """
            {"duration":2,"loop":true,"keys":[
              {"time":0,"pose":{"LeftArm":[0,72,0],"RightArm":[0,40,0],"RightForeArm":[0,30,0],"Head":[0,0,0]}},
              {"time":0.5,"pose":{"RightForeArm":[0,75,0],"Head":[0,-6,0]}},
              {"time":1,"pose":{"RightForeArm":[0,30,0]}},
              {"time":1.5,"pose":{"RightForeArm":[0,75,0],"Head":[0,-6,0]}}]}
            """;

        private const string Jump = """
            {"duration":1.5,"loop":false,"keys":[
              {"time":0,"pose":{"LeftArm":[0,72,0],"RightArm":[0,-72,0],"Spine":[0,0,0],"LeftUpLeg":[0,0,0],"LeftLeg":[0,0,0],"LeftFoot":[0,0,0],"RightUpLeg":[0,0,0],"RightLeg":[0,0,0],"RightFoot":[0,0,0]},"root":[0,0,0]},
              {"time":0.35,"pose":{"LeftArm":[0,60,0],"RightArm":[0,-60,0],"Spine":[22,0,0],"LeftUpLeg":[-50,0,0],"LeftLeg":[90,0,0],"LeftFoot":[-40,0,0],"RightUpLeg":[-50,0,0],"RightLeg":[90,0,0],"RightFoot":[-40,0,0]},"root":[0,0,-0.24],"ease":"linear"},
              {"time":0.55,"pose":{"LeftArm":[0,-55,0],"RightArm":[0,55,0],"Spine":[0,0,0],"LeftUpLeg":[0,0,0],"LeftLeg":[0,0,0],"LeftFoot":[25,0,0],"RightUpLeg":[0,0,0],"RightLeg":[0,0,0],"RightFoot":[25,0,0]},"root":[0,0,0.05],"ease":"linear"},
              {"time":0.8,"pose":{"LeftArm":[0,-40,0],"RightArm":[0,40,0],"LeftUpLeg":[-30,0,0],"LeftLeg":[55,0,0],"RightUpLeg":[-30,0,0],"RightLeg":[55,0,0]},"root":[0,0,0.35]},
              {"time":1.05,"pose":{"LeftArm":[0,20,0],"RightArm":[0,-20,0],"LeftUpLeg":[-8,0,0],"LeftLeg":[12,0,0],"LeftFoot":[0,0,0],"RightUpLeg":[-8,0,0],"RightLeg":[12,0,0],"RightFoot":[0,0,0]},"root":[0,0,0],"ease":"linear"},
              {"time":1.2,"pose":{"LeftArm":[0,60,0],"RightArm":[0,-60,0],"Spine":[18,0,0],"LeftUpLeg":[-40,0,0],"LeftLeg":[72,0,0],"LeftFoot":[-32,0,0],"RightUpLeg":[-40,0,0],"RightLeg":[72,0,0],"RightFoot":[-32,0,0]},"root":[0,0,-0.17]},
              {"time":1.5,"pose":{"LeftArm":[0,72,0],"RightArm":[0,-72,0],"Spine":[0,0,0],"LeftUpLeg":[0,0,0],"LeftLeg":[0,0,0],"LeftFoot":[0,0,0],"RightUpLeg":[0,0,0],"RightLeg":[0,0,0],"RightFoot":[0,0,0]},"root":[0,0,0]}]}
            """;

        /// <summary>The "fields" of a clip add operation; bones the rig lacks are left out of the keys.</summary>
        public static JsonObject Fields(string name, IReadOnlySet<string> bones)
        {
            var clip = (JsonObject)JsonNode.Parse(name switch { "Idle" => Idle, "Wave" => Wave, "Jump" => Jump,
                _ => throw new ArgumentException("no ready-made clip '" + name + "'") });
            foreach (JsonObject key in ((JsonArray)clip["keys"]).OfType<JsonObject>())
            {
                if (key["pose"] is not JsonObject pose) continue;
                var named = new JsonObject();
                foreach (var (bone, value) in pose)
                    if (bones.Contains("mixamorig:" + bone)) named["mixamorig:" + bone] = value.DeepClone();
                key["pose"] = named;
            }
            return clip;
        }
    }
}
