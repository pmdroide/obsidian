using System.Text.Json.Nodes;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Makes a whole loaded model bigger or turns it: parts, joints and what the clips move. Only for a model made of
    /// plain "imported" parts, which is what loading a file gives.
    /// </summary>
    public static class ModelTransform
    {
        public static bool Applies(JsonObject root) =>
            SpecDocument.Field(root, "parts") is JsonArray { Count: > 0 } parts && parts.OfType<JsonObject>().All(p =>
                SpecDocument.Str(p, "shape") == "imported" &&
                new[] { "children", "mirror", "array", "radialArray", "on" }.All(f => SpecDocument.Field(p, f) == null));

        /// <summary>
        /// The changed "parts", "rig" and "clips" for one "document" operation, so it is one step to undo. Turned clip
        /// files are written anew into <paramref name="folder"/>.
        /// </summary>
        public static JsonObject Apply(JsonObject root, float scale, Vector3 degrees, string folder)
        {
            Matrix turn = ModelBuilder.Rotation(degrees);
            Matrix back = Matrix.Transpose(turn);
            Matrix whole = Matrix.CreateScale(scale) * turn;
            bool turned = degrees != Vector3.Zero;
            var fields = new JsonObject();

            static Vector3 Read(JsonObject item, string name, Vector3 fallback) =>
                SpecDocument.Field(item, name) is JsonArray { Count: 3 } a
                    ? new Vector3(Number(a[0]), Number(a[1]), Number(a[2])) : fallback;
            static void Write(JsonObject item, string name, Vector3 value) =>
                item[SpecDocument.Key(item, name) ?? name] = new JsonArray(
                    Math.Round((double)value.X, 5), Math.Round((double)value.Y, 5), Math.Round((double)value.Z, 5));

            var parts = (JsonArray)SpecDocument.Field(root, "parts").DeepClone();
            foreach (JsonObject part in parts.OfType<JsonObject>())
            {
                Vector3 position = Read(part, "position", Vector3.Zero);
                if (position != Vector3.Zero) Write(part, "position", Vector3.Transform(position, whole));
                Vector3 size = Read(part, "scale", Vector3.One) * scale;
                if (size != Vector3.One) Write(part, "scale", size);
                if (!turned) continue;
                Matrix own = ModelBuilder.Rotation(Read(part, "rotation", Vector3.Zero)) * turn;
                Write(part, "rotation", ClipBaker.Degrees(Quaternion.CreateFromRotationMatrix(own)));
            }
            fields["parts"] = parts;

            if (SpecDocument.Field(root, "rig")?.DeepClone() is JsonObject rig &&
                SpecDocument.Field(rig, "bones") is JsonArray bones)
            {
                foreach (JsonObject bone in bones.OfType<JsonObject>())
                    foreach (string name in new[] { "position", "tail" })
                        if (SpecDocument.Field(bone, name) != null)
                            Write(bone, name, Vector3.Transform(Read(bone, name, Vector3.Zero), whole));
                fields["rig"] = rig;
            }

            // An .omodel bone rests unrotated, so a turn of the model turns the axes of every pose with it.
            Quaternion Turned(Quaternion q) => Quaternion.Normalize(
                Quaternion.CreateFromRotationMatrix(back * Matrix.CreateFromQuaternion(q) * turn));

            if (SpecDocument.Field(root, "clips")?.DeepClone() is JsonArray clips)
            {
                foreach (JsonObject clip in clips.OfType<JsonObject>())
                {
                    if (SpecDocument.Str(clip, "file") is { } file && MeshFiles.LoadClip(file, out _) is { } data)
                    {
                        var changed = new ClipData
                        {
                            Duration = data.Duration, Bones = data.Bones, RootTimes = data.RootTimes,
                            RootMoves = data.RootMoves.Select(m => Vector3.Transform(m, whole)).ToArray(),
                            Tracks = data.Tracks.Select(t => new ClipDataTrack
                            {
                                Times = t.Times,
                                Rotations = turned ? t.Rotations.Select(Turned).ToArray() : t.Rotations,
                            }).ToArray(),
                        };
                        clip[SpecDocument.Key(clip, "file")] = MeshFiles.Save(folder, changed);
                    }
                    if (SpecDocument.Field(clip, "keys") is not JsonArray keys) continue;
                    foreach (JsonObject key in keys.OfType<JsonObject>())
                    {
                        if (SpecDocument.Field(key, "root") != null)
                            Write(key, "root", Vector3.Transform(Read(key, "root", Vector3.Zero), whole));
                        if (!turned || SpecDocument.Field(key, "pose") is not JsonObject pose) continue;
                        foreach (string bone in pose.Select(p => p.Key).ToList())
                            Write(pose, bone, ClipBaker.Degrees(Turned(ClipBaker.Turn(Read(pose, bone, Vector3.Zero)))));
                    }
                }
                fields["clips"] = clips;
            }
            return fields;
        }

        private static float Number(JsonNode node) =>
            node is JsonValue v && float.TryParse(v.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture,
                out float number) ? number : 0;
    }
}
