using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>A drawn part and where its first copy stands: local shape coordinates to the model's.</summary>
    public sealed record PartPlace(Matrix World, PartSpec Part);

    /// <summary>
    /// One list of editable points of a part, in the part's local space. A flat list (lathe profile, outline, hole,
    /// sweep cross section) lives in a plane: its numbers are along <see cref="U"/> and <see cref="V"/> from
    /// <see cref="Origin"/>. The others (sweep path, mesh vertices) are plain x, y, z.
    /// </summary>
    public sealed class PointList
    {
        /// <summary>"profile", "outline", "holes", "path" or "vertices".</summary>
        public string Field;
        public int Hole = -1;
        public bool Flat, Closed;
        public Vector3 Origin, U, V, Normal;
        public readonly List<Vector3> Points = new List<Vector3>();
        /// <summary>The lines between the points; a click on one adds a point there.</summary>
        public readonly List<(int A, int B)> Edges = new List<(int, int)>();

        public Vector3 Coordinates(Vector3 local) =>
            Flat ? new Vector3(Vector3.Dot(local - Origin, U), Vector3.Dot(local - Origin, V), 0) : local;

        public int Fewest => Field == "path" ? (Closed ? 3 : 2) : Field == "profile" && !Closed ? 2 : 3;
    }

    /// <summary>
    /// Editing the points of a part's JSON: each method returns the fields to "set". Entries that don't move keep
    /// their text, so formulas like "=height" survive.
    /// </summary>
    public static class PartPoints
    {
        public static List<PointList> Of(PartSpec part)
        {
            var lists = new List<PointList>();
            void Flat(string field, List<Vector2> points, Vector3 origin, Vector3 u, Vector3 v, Vector3 normal, bool closed, int hole = -1)
            {
                if (points == null) return;
                var list = new PointList
                {
                    Field = field, Hole = hole, Flat = true, Closed = closed, Origin = origin, U = u, V = v, Normal = normal,
                };
                list.Points.AddRange(points.Select(p => origin + u * p.X + v * p.Y));
                Chain(list);
                lists.Add(list);
            }

            switch (part.Shape)
            {
                case "lathe":
                    Flat("profile", part.Profile, Vector3.Zero, Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, false);
                    break;
                case "extrude":
                    var top = new Vector3(0, 0, part.Depth);
                    Flat("outline", part.Outline, top, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, true);
                    for (int h = 0; h < part.Holes.Count; h++)
                        Flat("holes", part.Holes[h], top, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, true, h);
                    break;
                case "sweep":
                    if (part.SweepPath == null || part.SweepPath.Count < 2) break;
                    var path = new PointList { Field = "path", Closed = part.ClosedPath };
                    path.Points.AddRange(part.SweepPath);
                    Chain(path);
                    lists.Add(path);
                    // The cross section, drawn where the sweep starts (as the builder places its first ring).
                    Vector3 forward = Vector3.Normalize(part.SweepPath[1] - part.SweepPath[0]);
                    Vector3 up = MathF.Abs(forward.Z) < 0.99f ? Vector3.UnitZ : Vector3.UnitY;
                    Vector3 side = Vector3.Normalize(Vector3.Cross(up, forward));
                    Vector3 across = Vector3.Cross(forward, side);
                    Flat("profile", part.Profile, part.SweepPath[0], side, across, forward, true);
                    break;
                case "mesh":
                    if (part.Vertices == null || part.Faces == null) break;
                    var mesh = new PointList { Field = "vertices" };
                    mesh.Points.AddRange(part.Vertices);
                    var seen = new HashSet<(int, int)>();
                    foreach (int[] face in part.Faces)
                        for (int i = 0; i < face.Length; i++)
                        {
                            int a = face[i], b = face[(i + 1) % face.Length];
                            if (seen.Add(a < b ? (a, b) : (b, a))) mesh.Edges.Add((a, b));
                        }
                    lists.Add(mesh);
                    break;
            }
            return lists;
        }

        /// <summary>
        /// The fields that turn a shape into a "mesh" with the same geometry, corners that touch joined into one.
        /// The shape's own fields, "loops" and "paint" (which belongs to the old faces) are removed. Null with a
        /// reason when it cannot be done.
        /// </summary>
        public static JsonObject ToMesh(PartSpec part, out string error)
        {
            if (!CanConvert(part.Shape))
            {
                error = "this shape has no geometry to convert";
                return null;
            }
            PolyMesh shape = Shapes.Build(part, out _, out error);
            if (shape == null) return null;

            var welded = new Dictionary<(long, long, long), int>();
            var vertices = new List<Vector3>();
            var map = new int[shape.Points.Count];
            for (int i = 0; i < map.Length; i++)
            {
                Vector3 p = shape.Points[i];
                var key = ((long)MathF.Round(p.X * 1e4f), (long)MathF.Round(p.Y * 1e4f), (long)MathF.Round(p.Z * 1e4f));
                if (!welded.TryGetValue(key, out map[i]))
                {
                    welded[key] = map[i] = vertices.Count;
                    vertices.Add(p);
                }
            }
            if (vertices.Count > ModelSpecParser.MaxMeshVertices)
            {
                error = $"{vertices.Count} corners is more than a mesh holds ({ModelSpecParser.MaxMeshVertices}); use fewer segments";
                return null;
            }

            var faces = new JsonArray();
            foreach (int[] face in shape.Faces)
            {
                var corners = face.Select(i => map[i]).ToList();
                for (int i = corners.Count - 1; i >= 0 && corners.Count > 1; i--)
                    if (corners[i] == corners[(i + 1) % corners.Count]) corners.RemoveAt(i);
                if (corners.Count >= 3) faces.Add(new JsonArray(corners.Select(i => (JsonNode)i).ToArray()));
            }

            var fields = new JsonObject
            {
                ["shape"] = "mesh",
                ["vertices"] = new JsonArray(vertices.Select(v => (JsonNode)Numbers(v.X, v.Y, v.Z)).ToArray()),
                ["faces"] = faces,
                ["loops"] = null,
                ["paint"] = null,
            };
            foreach (string name in ModelSpecParser.ShapeFields[part.Shape])
                if (!fields.ContainsKey(name)) fields[name] = null;
            return fields;
        }

        public static bool CanConvert(string shape) =>
            shape != null && shape != "mesh" && shape != "imported" && ModelSpecParser.ShapeFields.ContainsKey(shape);

        private static void Chain(PointList list)
        {
            int count = list.Points.Count;
            for (int i = 0; i < (list.Closed ? count : count - 1); i++) list.Edges.Add((i, (i + 1) % count));
        }

        /// <summary>
        /// Moves a point by the difference of two places in local space. <paramref name="snap"/> rounds the numbers
        /// that change to its steps (0 for none).
        /// </summary>
        public static JsonObject Move(JsonObject part, PointList list, int index, Vector3 from, Vector3 to, float snap)
        {
            JsonNode root = Root(part, list, out JsonArray points);
            if (points == null || index >= points.Count || points[index] is not JsonArray entry) return null;
            Vector3 old = list.Coordinates(list.Points[index]);
            Vector3 delta = list.Coordinates(to) - list.Coordinates(from);
            bool moved = false;
            for (int axis = 0; axis < (list.Flat ? 2 : 3) && axis < entry.Count; axis++)
            {
                float change = Get(delta, axis);
                if (MathF.Abs(change) < 1e-4f) continue;
                float value = Get(old, axis) + change;
                if (snap > 0) value = MathF.Round(value / snap) * snap;
                // A lathe radius cannot cross the axis.
                if (axis == 0 && part["shape"]?.ToString() == "lathe") value = Math.Max(0, value);
                if (MathF.Abs(value - Get(old, axis)) < 1e-5f) continue;
                entry[axis] = Math.Round((double)value, 4);
                moved = true;
            }
            return moved ? new JsonObject { [list.Field] = root.DeepClone() } : null;
        }

        /// <summary>A new point on an edge, <paramref name="t"/> of the way along it.</summary>
        public static JsonObject Insert(JsonObject part, PartSpec spec, PointList list, int edge, float t, out int index)
        {
            index = -1;
            JsonNode root = Root(part, list, out JsonArray points);
            if (points == null || edge < 0 || edge >= list.Edges.Count) return null;
            var (a, b) = list.Edges[edge];
            Vector3 at = list.Coordinates(Vector3.Lerp(list.Points[a], list.Points[b], t));
            var entry = list.Flat ? Numbers(at.X, at.Y) : Numbers(at.X, at.Y, at.Z);
            var fields = new JsonObject();

            if (list.Field == "vertices")
            {
                index = points.Count;
                points.Add(entry);
                if (SpecDocument.Field(part, "faces")?.DeepClone() is not JsonArray faces) return null;
                foreach (JsonArray face in faces.OfType<JsonArray>())
                {
                    var corners = face.Select(Number).ToList();
                    for (int i = 0; i < corners.Count; i++)
                    {
                        int here = corners[i], next = corners[(i + 1) % corners.Count];
                        if (!(here == a && next == b || here == b && next == a)) continue;
                        face.Insert(i + 1, index);
                        break;
                    }
                }
                fields["faces"] = faces;
                if (spec.Uvs != null && SpecDocument.Field(part, "uvs")?.DeepClone() is JsonArray uvs)
                {
                    Vector2 uv = Vector2.Lerp(spec.Uvs[a], spec.Uvs[b], t);
                    uvs.Add(Numbers(uv.X, uv.Y));
                    fields["uvs"] = uvs;
                }
            }
            else
            {
                index = a + 1;
                points.Insert(index, entry);
                HardPoints(part, list, fields, index, +1);
            }
            fields[list.Field] = root.DeepClone();
            return fields;
        }

        /// <summary>Takes a point out; null when the shape would have too few left.</summary>
        public static JsonObject Remove(JsonObject part, PartSpec spec, PointList list, int index)
        {
            JsonNode root = Root(part, list, out JsonArray points);
            if (points == null || index < 0 || index >= points.Count || points.Count <= list.Fewest) return null;
            var fields = new JsonObject();

            if (list.Field == "vertices")
            {
                if (spec.Faces == null) return null;
                var faces = new List<List<int>>();
                // The edges the removed corners leave behind, turned round: they outline the hole.
                var rim = new Dictionary<int, int>();
                foreach (int[] face in spec.Faces)
                {
                    var corners = face.ToList();
                    int at = corners.IndexOf(index);
                    if (at >= 0)
                    {
                        int before = corners[(at + corners.Count - 1) % corners.Count], after = corners[(at + 1) % corners.Count];
                        corners.RemoveAt(at);
                        if (corners.Count >= 3) rim[after] = before;
                    }
                    if (corners.Count >= 3) faces.Add(corners);
                }
                if (rim.Count >= 3)
                {
                    var fill = new List<int> { rim.Keys.First() };
                    while (fill.Count <= rim.Count && rim.TryGetValue(fill[^1], out int next) && next != fill[0]) fill.Add(next);
                    if (fill.Count == rim.Count) faces.Add(fill);
                }
                if (faces.Count == 0) return null;
                fields["faces"] = new JsonArray(faces.Select(f =>
                    (JsonNode)new JsonArray(f.Select(i => (JsonNode)(i > index ? i - 1 : i)).ToArray())).ToArray());
                if (SpecDocument.Field(part, "uvs")?.DeepClone() is JsonArray uvs && index < uvs.Count)
                {
                    uvs.RemoveAt(index);
                    fields["uvs"] = uvs;
                }
            }
            else HardPoints(part, list, fields, index, -1);
            points.RemoveAt(index);
            fields[list.Field] = root.DeepClone();
            return fields;
        }

        // A copy of the field, and the array inside it that holds this list's points.
        private static JsonNode Root(JsonObject part, PointList list, out JsonArray points)
        {
            JsonNode root = SpecDocument.Field(part, list.Field)?.DeepClone();
            points = list.Hole < 0 ? root as JsonArray
                : root is JsonArray holes && list.Hole < holes.Count ? holes[list.Hole] as JsonArray : null;
            return root;
        }

        // A lathe's creases are numbers of profile points, so they move with them.
        private static void HardPoints(JsonObject part, PointList list, JsonObject fields, int index, int change)
        {
            if (list.Field != "profile" || SpecDocument.Field(part, "hardPoints") is not JsonArray hard) return;
            var moved = hard.Select(Number).Where(i => change > 0 || i != index)
                .Select(i => i > index || change > 0 && i == index ? i + change : i);
            fields["hardPoints"] = new JsonArray(moved.Select(i => (JsonNode)i).ToArray());
        }

        private static int Number(JsonNode node) => (int)Math.Round(double.Parse(node.ToJsonString(),
            System.Globalization.CultureInfo.InvariantCulture));

        private static JsonArray Numbers(params float[] values) =>
            new JsonArray(values.Select(v => (JsonNode)Math.Round((double)v, 4)).ToArray());

        private static float Get(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
    }
}
