using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>Small 2D helpers and the solids the compiler builds. UVs are world metres.</summary>
    public static class MapGeometry
    {
        public static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;
        public static Vector2 Left(Vector2 direction) => new Vector2(-direction.Y, direction.X);

        public static Vector2 Turn(Vector2 p, float degrees)
        {
            if (degrees == 0) return p;
            float r = MathHelper.ToRadians(degrees);
            float c = MathF.Cos(r), s = MathF.Sin(r);
            return new Vector2(Snap(p.X * c - p.Y * s), Snap(p.X * s + p.Y * c));
        }

        private static float Snap(float v) => MathF.Abs(v - MathF.Round(v * 1000) / 1000) < 1e-4f ? MathF.Round(v * 1000) / 1000 : v;

        public static bool Inside(IReadOnlyList<Vector2> polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                Vector2 a = polygon[i], b = polygon[j];
                if (a.Y > p.Y != b.Y > p.Y && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        public static float Distance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = ab.LengthSquared() < 1e-8f ? 0 : Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0, 1);
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Distance from a point to a polygon; 0 inside it.</summary>
        public static float Distance(IReadOnlyList<Vector2> polygon, Vector2 p)
        {
            if (Inside(polygon, p)) return 0;
            float best = float.MaxValue;
            for (int i = 0; i < polygon.Count; i++)
                best = Math.Min(best, Distance(p, polygon[i], polygon[(i + 1) % polygon.Count]));
            return best;
        }

        public static Vector2[] Corners(Vector4 rect) => new[]
        {
            new Vector2(rect.X, rect.Y), new Vector2(rect.Z, rect.Y), new Vector2(rect.Z, rect.W), new Vector2(rect.X, rect.W),
        };

        public static Vector4 BoundsOf(IReadOnlyList<Vector2> points) => new Vector4(
            points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));

        /// <summary>What is left of <paramref name="rect"/> without the holes, as few rectangles.</summary>
        public static List<Vector4> Subtract(Vector4 rect, IReadOnlyList<Vector4> holes)
        {
            var xs = new SortedSet<float> { rect.X, rect.Z };
            var ys = new SortedSet<float> { rect.Y, rect.W };
            foreach (Vector4 hole in holes)
            {
                if (hole.X > rect.X && hole.X < rect.Z) xs.Add(hole.X);
                if (hole.Z > rect.X && hole.Z < rect.Z) xs.Add(hole.Z);
                if (hole.Y > rect.Y && hole.Y < rect.W) ys.Add(hole.Y);
                if (hole.W > rect.Y && hole.W < rect.W) ys.Add(hole.W);
            }
            float[] x = xs.ToArray(), y = ys.ToArray();
            var result = new List<Vector4>();
            for (int j = 0; j + 1 < y.Length; j++)
            {
                int start = -1;
                for (int i = 0; i < x.Length; i++)
                {
                    bool solid = i + 1 < x.Length && !holes.Any(h =>
                        (x[i] + x[i + 1]) / 2 > h.X && (x[i] + x[i + 1]) / 2 < h.Z &&
                        (y[j] + y[j + 1]) / 2 > h.Y && (y[j] + y[j + 1]) / 2 < h.W);
                    if (solid && start < 0) start = i;
                    if (solid || start < 0) continue;
                    var piece = new Vector4(x[start], y[j], x[i], y[j + 1]);
                    start = -1;
                    // Joins the row below when the columns match.
                    int below = result.FindIndex(r => r.X == piece.X && r.Z == piece.Z && r.W == piece.Y);
                    if (below >= 0) result[below] = new Vector4(piece.X, result[below].Y, piece.Z, piece.W);
                    else result.Add(piece);
                }
            }
            return result;
        }

        /// <summary>A closed solid over a counter-clockwise outline, optionally with clockwise holes.</summary>
        public static GenMesh Prism(IReadOnlyList<Vector2> outline, float bottom, float top,
            IReadOnlyList<Vector2[]> holes = null)
        {
            var poly = new PolyMesh();
            var flat = new List<Vector2>(outline);
            var loops = new List<List<int>> { Enumerable.Range(0, outline.Count).ToList() };
            foreach (Vector2[] hole in holes ?? Array.Empty<Vector2[]>())
            {
                loops.Add(Enumerable.Range(flat.Count, hole.Length).ToList());
                flat.AddRange(hole);
            }
            List<int[]> triangles = Triangulator.Triangulate(flat, loops[0], loops.Skip(1).ToList());
            if (triangles == null) return new GenMesh();

            int count = flat.Count;
            foreach (Vector2 p in flat) poly.Add(new Vector3(p, bottom));
            foreach (Vector2 p in flat) poly.Add(new Vector3(p, top));
            foreach (int[] t in triangles)
            {
                poly.Face(t[0] + count, t[1] + count, t[2] + count);
                poly.Face(t[2], t[1], t[0]);
            }
            foreach (List<int> loop in loops)
                for (int i = 0; i < loop.Count; i++)
                {
                    int a = loop[i], b = loop[(i + 1) % loop.Count];
                    poly.Face(a, b, b + count, a + count);
                }
            return poly.Finish(Vector3.One, Matrix.Identity, 0, 1);
        }

        /// <summary>A closed gable roof over a rectangle: two slopes along its longer side, two end triangles and a
        /// flat underside, reaching <paramref name="overhang"/> beyond the rectangle.</summary>
        public static GenMesh Gable(Vector4 rect, float bottom, float rise, float overhang)
        {
            bool alongX = rect.Z - rect.X >= rect.W - rect.Y;
            float length = (alongX ? rect.Z - rect.X : rect.W - rect.Y) / 2 + overhang;
            float width = (alongX ? rect.W - rect.Y : rect.Z - rect.X) / 2 + overhang;
            var centre = new Vector2(rect.X + rect.Z, rect.Y + rect.W) / 2;
            // Built along +X, turned a quarter for the other direction (a turn keeps the faces outward).
            Vector3 At(float u, float v, float z) => new(centre + (alongX ? new Vector2(u, v) : new Vector2(-v, u)), z);
            var poly = new PolyMesh();
            int a = poly.Add(At(-length, -width, bottom)), b = poly.Add(At(length, -width, bottom));
            int c = poly.Add(At(length, width, bottom)), d = poly.Add(At(-length, width, bottom));
            int e = poly.Add(At(-length, 0, bottom + rise)), f = poly.Add(At(length, 0, bottom + rise));
            poly.Face(d, c, b, a);
            poly.Face(a, b, f, e);
            poly.Face(c, d, e, f);
            poly.Face(d, a, e);
            poly.Face(b, c, f);
            return poly.Finish(Vector3.One, Matrix.Identity, 0, 1);
        }

        /// <summary>A ramp over a rectangle: <paramref name="from"/> is the low end.</summary>
        public static GenMesh Wedge(Vector2 from, Vector2 to, float width, float low, float high)
        {
            Vector2 side = Left(Vector2.Normalize(to - from)) * (width / 2);
            var poly = new PolyMesh();
            int a = poly.Add(new Vector3(from - side, low)), b = poly.Add(new Vector3(to - side, low));
            int c = poly.Add(new Vector3(to + side, low)), d = poly.Add(new Vector3(from + side, low));
            int e = poly.Add(new Vector3(to - side, high)), f = poly.Add(new Vector3(to + side, high));
            poly.Face(d, c, b, a);
            poly.Face(a, b, e);
            poly.Face(c, d, f);
            poly.Face(b, c, f, e);
            poly.Face(a, e, f, d);
            return poly.Finish(Vector3.One, Matrix.Identity, 0, 1);
        }

        public static GenMesh Join(IReadOnlyList<GenMesh> meshes)
        {
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            foreach (GenMesh mesh in meshes)
            {
                int at = positions.Count;
                positions.AddRange(mesh.Positions);
                normals.AddRange(mesh.Normals);
                uvs.AddRange(mesh.Uvs);
                indices.AddRange(mesh.Indices.Select(i => i + at));
            }
            return new GenMesh
            {
                Positions = positions.ToArray(), Normals = normals.ToArray(), Uvs = uvs.ToArray(), Indices = indices.ToArray(),
            };
        }
    }
}
