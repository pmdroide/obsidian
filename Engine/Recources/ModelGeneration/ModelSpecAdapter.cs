using System.Globalization;
using System.Text.Json.Nodes;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>How a <see cref="SpecDocument"/> reads an .omodel.</summary>
    public sealed class ModelSpecAdapter : SpecAdapter
    {
        public static readonly ModelSpecAdapter Instance = new ModelSpecAdapter();

        public override string Kind => "model";
        public override string ListField => "parts";
        public override string IdField => "name";
        public override string TypeField => "shape";
        public override string LayerField => "paint";

        /// <summary>The result object is the <see cref="ModelBuildResult"/>.</summary>
        public override SpecCheck Check(string json)
        {
            ModelBuildResult result = ModelBuilder.Build(json);
            return new SpecCheck(result.Errors, result.Warnings, result);
        }

        public override IEnumerable<string> ExtraOps => RigOperations.Ops;

        public override bool TryRun(string op, JsonObject fields, JsonObject root, ISet<string> touched) =>
            RigOperations.TryRun(op, fields, root, touched, Measure);

        public override IEnumerable<(string id, JsonObject item)> ExtraItems(JsonObject root) => RigOperations.ExtraItems(root);

        private static (BoundingBox, Vector3) Measure(JsonObject root)
        {
            ModelBuildResult build = ModelBuilder.Build(SpecDocument.Write(root));
            if (!build.Ok) throw new ArgumentException("fix the model's errors first: " + build.Errors[0]);
            if (build.Meshes.Count == 0) throw new ArgumentException("add parts first: a preset is fitted to the model");
            BoundingBox box = build.Bounds();
            return (new BoundingBox(box.Min - build.PivotOffset, box.Max - build.PivotOffset), build.PivotOffset);
        }

        public override IEnumerable<string> References(JsonObject item)
        {
            string on = SpecDocument.Str(item, "on");
            int dot = on?.LastIndexOf('.') ?? -1;
            if (dot > 0) yield return on.Substring(0, dot);
        }

        public override void RenameReference(JsonObject item, string from, string to)
        {
            string on = SpecDocument.Str(item, "on");
            if (on == null || !on.StartsWith(from + ".", StringComparison.Ordinal)) return;
            item[SpecDocument.Key(item, "on")] = to + on.Substring(from.Length);
        }

        public override double[] Position(JsonObject item)
        {
            var result = new double[3];
            if (SpecDocument.Field(item, "position") is not JsonArray position) return result;
            for (int i = 0; i < 3 && i < position.Count; i++)
                if (position[i] is JsonValue v && v.TryGetValue(out double number)) result[i] = number;
            return result;
        }

        public override void Move(JsonObject item, double[] by, double rotateZ, double[] centre)
        {
            var add = (double[])by.Clone();
            if (rotateZ != 0)
            {
                double[] p = Position(item);
                double radians = rotateZ * Math.PI / 180;
                double x = p[0] - centre[0], y = p[1] - centre[1];
                add[0] += x * Math.Cos(radians) - y * Math.Sin(radians) - x;
                add[1] += x * Math.Sin(radians) + y * Math.Cos(radians) - y;
                AddTo(item, "rotation", new[] { 0, 0, rotateZ });
            }
            if (add[0] != 0 || add[1] != 0 || add[2] != 0) AddTo(item, "position", add);
        }

        // Adds to a vector field; a formula stays a formula with the offset appended.
        internal static void AddTo(JsonObject item, string field, double[] add)
        {
            string key = SpecDocument.Key(item, field);
            var old = key == null ? null : item[key] as JsonArray;
            var result = new JsonArray();
            for (int i = 0; i < 3; i++)
            {
                JsonNode node = old != null && i < old.Count ? old[i] : null;
                double delta = Round(add[i]);
                if (node is JsonValue v && v.TryGetValue(out string formula))
                {
                    result.Add(delta == 0 ? formula
                        : "=(" + formula.TrimStart('=') + ")" + (delta < 0 ? "-" : "+") +
                          Math.Abs(delta).ToString("0.#####", CultureInfo.InvariantCulture));
                }
                else
                {
                    double value = node is JsonValue n && n.TryGetValue(out double d) ? d : 0;
                    result.Add(Round(value + delta));
                }
            }
            item[key ?? field] = result;
        }

        private static double Round(double v)
        {
            double r = Math.Round(v, 5);
            return r == 0 ? 0 : r;
        }

        public override void Reparent(JsonObject item, IReadOnlyList<JsonObject> oldParents,
            IReadOnlyList<JsonObject> newParents, object checkResult)
        {
            var build = checkResult as ModelBuildResult;
            var local = Matrix.CreateTranslation(Resolved(item, build));
            local = ModelBuilder.Rotation(Vector(item, "rotation", Vector3.Zero)) * local;
            Matrix world = local * World(oldParents, build);
            Matrix placed = world * Matrix.Invert(World(newParents, build));
            if (!placed.Decompose(out _, out Quaternion rotation, out Vector3 translation)) return;

            // "on" targets a sibling, so it cannot survive the move.
            string on = SpecDocument.Key(item, "on");
            if (on != null) item.Remove(on);
            item[SpecDocument.Key(item, "position") ?? "position"] = Array(translation);
            Vector3 euler = Euler(Matrix.CreateFromQuaternion(rotation));
            string key = SpecDocument.Key(item, "rotation");
            if (key != null || euler.LengthSquared() > 1e-6f) item[key ?? "rotation"] = Array(euler);
        }

        private Matrix World(IReadOnlyList<JsonObject> parents, ModelBuildResult build)
        {
            Matrix world = Matrix.Identity;
            foreach (JsonObject parent in parents)
                world = Matrix.CreateScale(Vector(parent, "scale", Vector3.One)) *
                        ModelBuilder.Rotation(Vector(parent, "rotation", Vector3.Zero)) *
                        Matrix.CreateTranslation(Resolved(parent, build)) * world;
            return world;
        }

        private Vector3 Resolved(JsonObject item, ModelBuildResult build) =>
            build != null && build.ResolvedPositions.TryGetValue(SpecDocument.Str(item, "name") ?? "", out Vector3 p)
                ? p : Vector(item, "position", Vector3.Zero);

        private static Vector3 Vector(JsonObject item, string field, Vector3 fallback)
        {
            if (SpecDocument.Field(item, field) is not JsonArray array || array.Count != 3) return fallback;
            var v = new float[] { fallback.X, fallback.Y, fallback.Z };
            for (int i = 0; i < 3; i++)
                if (array[i] is JsonValue value && value.TryGetValue(out double d)) v[i] = (float)d;
            return new Vector3(v[0], v[1], v[2]);
        }

        private static JsonArray Array(Vector3 v) => new JsonArray(Round(v.X), Round(v.Y), Round(v.Z));

        // Degrees for rotations applied X, then Y, then Z (row vectors).
        private static Vector3 Euler(Matrix m)
        {
            float y = MathF.Asin(Math.Clamp(-m.M13, -1, 1));
            float x, z;
            if (MathF.Abs(m.M13) < 0.9999f)
            {
                x = MathF.Atan2(m.M23, m.M33);
                z = MathF.Atan2(m.M12, m.M11);
            }
            else
            {
                x = MathF.Atan2(-m.M32, m.M22);
                z = 0;
            }
            return new Vector3(MathHelper.ToDegrees(x), MathHelper.ToDegrees(y), MathHelper.ToDegrees(z));
        }
    }
}
