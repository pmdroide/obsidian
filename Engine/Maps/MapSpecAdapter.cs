using System.Text.Json.Nodes;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>How a <see cref="SpecDocument"/> reads an .omap.</summary>
    public sealed class MapSpecAdapter : SpecAdapter
    {
        private readonly MapSources _sources;

        public MapSpecAdapter(MapSources sources = null) => _sources = sources;

        public override string Kind => "map";
        public override string ListField => "nodes";
        public override string IdField => "id";
        public override string TypeField => "type";

        /// <summary>The result object is the <see cref="MapBuildResult"/>.</summary>
        public override SpecCheck Check(string json)
        {
            MapBuildResult result = MapCompiler.Compile(json, _sources);
            return new SpecCheck(result.Errors, result.Warnings.Select(w => w.ToString()).ToList(), result);
        }

        public override bool IsLocked(JsonObject item) =>
            SpecDocument.Field(item, "locked") is JsonValue v && v.TryGetValue(out bool locked) && locked;

        public override IEnumerable<string> References(JsonObject item)
        {
            foreach (string field in new[] { "in", "on", "use" })
                if (SpecDocument.Str(item, field) is { } one) yield return one;
            foreach (string field in new[] { "between", "avoid" })
                if (SpecDocument.Field(item, field) is JsonArray many)
                    foreach (JsonNode node in many)
                        if (node is JsonValue v && v.TryGetValue(out string id)) yield return id;
        }

        public override void RenameReference(JsonObject item, string from, string to)
        {
            foreach (string field in new[] { "in", "on", "use" })
                if (SpecDocument.Str(item, field) == from) item[SpecDocument.Key(item, field)] = to;
            foreach (string field in new[] { "between", "avoid" })
                if (SpecDocument.Field(item, field) is JsonArray many)
                    for (int i = 0; i < many.Count; i++)
                        if (many[i] is JsonValue v && v.TryGetValue(out string id) && id == from) many[i] = to;
        }

        public override double[] Position(JsonObject item)
        {
            var points = new List<(double x, double y)>();
            EachPoint(item, p => { points.Add((p.x, p.y)); return p; });
            var result = new double[3];
            if (points.Count == 0) return result;
            result[0] = (points.Min(p => p.x) + points.Max(p => p.x)) / 2;
            result[1] = (points.Min(p => p.y) + points.Max(p => p.y)) / 2;
            return result;
        }

        public override void Move(JsonObject item, double[] by, double rotateZ, double[] centre)
        {
            double radians = rotateZ * Math.PI / 180;
            double cos = Math.Cos(radians), sin = Math.Sin(radians);
            (double x, double y) Moved((double x, double y) p)
            {
                double x = p.x - centre[0], y = p.y - centre[1];
                return (Round(centre[0] + x * cos - y * sin + by[0]), Round(centre[1] + x * sin + y * cos + by[1]));
            }

            // A rectangle can only take quarter turns; other turns need an outline.
            bool quarter = Math.Abs(rotateZ / 90 - Math.Round(rotateZ / 90)) < 1e-6;
            if (!quarter && SpecDocument.Field(item, "rect") is JsonArray rect && rect.Count == 4 &&
                SpecDocument.Str(item, "type") is "room" or "floor" or "scatter")
            {
                double x0 = Value(rect[0]), y0 = Value(rect[1]), x1 = Value(rect[2]), y1 = Value(rect[3]);
                item.Remove(SpecDocument.Key(item, "rect"));
                item["outline"] = new JsonArray(new JsonArray(x0, y0), new JsonArray(x1, y0), new JsonArray(x1, y1), new JsonArray(x0, y1));
            }

            EachPoint(item, Moved);

            if (by[2] != 0)
            {
                foreach (string field in new[] { "at", "from", "to" })
                    if (SpecDocument.Field(item, field) is JsonArray three && three.Count == 3)
                        three[2] = Round(Value(three[2]) + by[2]);
            }
            string type = SpecDocument.Str(item, "type");
            if (rotateZ != 0 && type is "place" or "block" or "structure" or "group")
            {
                double old = SpecDocument.Field(item, "rotate") is JsonNode n ? Value(n) : 0;
                item[SpecDocument.Key(item, "rotate") ?? "rotate"] = Round((old + rotateZ) % 360);
            }
        }

        // Every ground position an item holds: rect, outline, points, at, from, to and terrain features.
        private static void EachPoint(JsonObject item, Func<(double x, double y), (double x, double y)> change)
        {
            void Pair(JsonArray array, int at = 0)
            {
                if (array.Count < at + 2 || array[at] is not JsonValue || array[at + 1] is not JsonValue) return;
                var p = change((Value(array[at]), Value(array[at + 1])));
                array[at] = p.x;
                array[at + 1] = p.y;
            }

            void Rect(JsonObject owner)
            {
                if (SpecDocument.Field(owner, "rect") is not JsonArray rect || rect.Count != 4) return;
                var a = change((Value(rect[0]), Value(rect[1])));
                var b = change((Value(rect[2]), Value(rect[3])));
                rect[0] = Math.Min(a.x, b.x);
                rect[1] = Math.Min(a.y, b.y);
                rect[2] = Math.Max(a.x, b.x);
                rect[3] = Math.Max(a.y, b.y);
            }

            void Points(JsonObject owner, string field)
            {
                if (SpecDocument.Field(owner, field) is not JsonArray list) return;
                foreach (JsonNode node in list)
                    if (node is JsonArray point) Pair(point);
            }

            Rect(item);
            Points(item, "outline");
            Points(item, "points");
            foreach (string field in new[] { "at", "from", "to" })
                if (SpecDocument.Field(item, field) is JsonArray point) Pair(point);
            if (SpecDocument.Field(item, "features") is JsonArray features)
                foreach (JsonObject feature in features.OfType<JsonObject>())
                {
                    Rect(feature);
                    Points(feature, "points");
                    if (SpecDocument.Field(feature, "at") is JsonArray centre) Pair(centre);
                }
        }

        private static double Value(JsonNode node) => node is JsonValue v && v.TryGetValue(out double d) ? d
            : node is JsonValue i && i.TryGetValue(out int n) ? n : 0;

        private static double Round(double v)
        {
            double r = Math.Round(v, 4);
            return r == 0 ? 0 : r;
        }

        // Children of a group are measured from its "at" and turned with it.
        public override void Reparent(JsonObject item, IReadOnlyList<JsonObject> oldParents,
            IReadOnlyList<JsonObject> newParents, object checkResult)
        {
            var none = new double[3];
            for (int i = oldParents.Count - 1; i >= 0; i--)
            {
                var (at, turn) = Frame(oldParents[i]);
                Move(item, none, turn, none);
                Move(item, at, 0, none);
            }
            foreach (JsonObject parent in newParents)
            {
                var (at, turn) = Frame(parent);
                Move(item, new[] { -at[0], -at[1], 0 }, 0, none);
                Move(item, none, -turn, none);
            }
        }

        private static (double[] at, double turn) Frame(JsonObject group)
        {
            var at = new double[3];
            if (SpecDocument.Field(group, "at") is JsonArray array && array.Count >= 2)
                (at[0], at[1]) = (Value(array[0]), Value(array[1]));
            return (at, SpecDocument.Field(group, "rotate") is JsonNode n ? Value(n) : 0);
        }
    }
}
