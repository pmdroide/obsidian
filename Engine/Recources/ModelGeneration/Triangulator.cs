using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>Ear clipping for a simple polygon with holes. The result is counter-clockwise.</summary>
    public static class Triangulator
    {
        public static float SignedArea(IReadOnlyList<Vector2> polygon)
        {
            float area = 0;
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                area += a.X * b.Y - b.X * a.Y;
            }
            return area * 0.5f;
        }

        /// <summary>True when two edges of the polygon cross.</summary>
        public static bool SelfIntersects(IReadOnlyList<Vector2> polygon)
        {
            int n = polygon.Count;
            for (int i = 0; i < n; i++)
                for (int j = i + 2; j < n; j++)
                {
                    if (i == 0 && j == n - 1) continue;
                    if (Cross(polygon[i], polygon[(i + 1) % n], polygon[j], polygon[(j + 1) % n])) return true;
                }
            return false;
        }

        private static bool Cross(Vector2 a, Vector2 b, Vector2 c, Vector2 d) =>
            Turn(a, b, c) * Turn(a, b, d) < 0 && Turn(c, d, a) * Turn(c, d, b) < 0;

        private static float Turn(Vector2 a, Vector2 b, Vector2 c) =>
            (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);

        /// <summary>
        /// Triangles over <paramref name="points"/>: the outline first, then each hole, as index lists into them.
        /// The outline must run counter-clockwise and holes clockwise. Null when the polygon cannot be triangulated.
        /// </summary>
        public static List<int[]> Triangulate(IReadOnlyList<Vector2> points, IReadOnlyList<int> outline,
            IReadOnlyList<IReadOnlyList<int>> holes)
        {
            var loop = new List<int>(outline);
            if (holes != null)
            {
                // Rightmost holes first, so a later bridge cannot cross an unjoined hole.
                foreach (IReadOnlyList<int> hole in holes.OrderByDescending(h => h.Max(i => points[i].X)))
                    if (!Bridge(points, loop, hole)) return null;
            }

            var triangles = new List<int[]>();
            int guard = loop.Count * loop.Count + 10;
            int at = 0;
            while (loop.Count > 3 && guard-- > 0)
            {
                int n = loop.Count;
                int previous = loop[(at + n - 1) % n], current = loop[at % n], next = loop[(at + 1) % n];
                float turn = Turn(points[previous], points[current], points[next]);
                if (MathF.Abs(turn) <= 1e-12f)
                {
                    // A straight or zero-length corner holds no area, but the point must stay on the outline for
                    // the side walls to match. Try elsewhere first.
                    if (IsDegenerate(points, loop)) return null;
                }
                else if (turn > 0 && IsEar(points, loop, previous, current, next))
                {
                    triangles.Add(new[] { previous, current, next });
                    loop.RemoveAt(at % n);
                    at = Math.Max(0, at % n - 1);
                    continue;
                }
                at = (at + 1) % loop.Count;
            }

            if (loop.Count != 3) return null;
            if (Turn(points[loop[0]], points[loop[1]], points[loop[2]]) > 1e-12f)
                triangles.Add(new[] { loop[0], loop[1], loop[2] });
            return triangles;
        }

        private static bool IsDegenerate(IReadOnlyList<Vector2> points, List<int> loop) =>
            loop.All(i => MathF.Abs(Turn(points[loop[0]], points[loop[1]], points[i])) <= 1e-12f);

        private static bool IsEar(IReadOnlyList<Vector2> points, List<int> loop, int previous, int current, int next)
        {
            Vector2 a = points[previous], b = points[current], c = points[next];
            foreach (int i in loop)
            {
                Vector2 p = points[i];
                // Bridge points appear twice; a copy of a corner does not block the ear.
                if (p == a || p == b || p == c) continue;
                if (Turn(a, b, p) >= -1e-9f && Turn(b, c, p) >= -1e-9f && Turn(c, a, p) >= -1e-9f) return false;
            }
            return true;
        }

        // Joins a hole to the loop through a pair of mutually visible points.
        private static bool Bridge(IReadOnlyList<Vector2> points, List<int> loop, IReadOnlyList<int> hole)
        {
            int start = 0;
            for (int i = 1; i < hole.Count; i++)
                if (points[hole[i]].X > points[hole[start]].X) start = i;
            Vector2 from = points[hole[start]];

            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < loop.Count; i++)
            {
                Vector2 to = points[loop[i]];
                float distance = Vector2.DistanceSquared(from, to);
                if (distance >= bestDistance || !Visible(points, loop, hole, from, i)) continue;
                best = i;
                bestDistance = distance;
            }
            if (best < 0) return false;

            var inserted = new List<int>(hole.Count + 2);
            for (int i = 0; i <= hole.Count; i++) inserted.Add(hole[(start + i) % hole.Count]);
            inserted.Add(loop[best]);
            loop.InsertRange(best + 1, inserted);
            return true;
        }

        private static bool Visible(IReadOnlyList<Vector2> points, List<int> loop, IReadOnlyList<int> hole,
            Vector2 from, int at)
        {
            int n = loop.Count;
            Vector2 to = points[loop[at]];

            // The segment must leave the loop point into the inside of the polygon.
            Vector2 previous = points[loop[(at + n - 1) % n]], next = points[loop[(at + 1) % n]];
            bool convex = Turn(previous, to, next) >= 0;
            bool leftOfIncoming = Turn(previous, to, from) > 0, leftOfOutgoing = Turn(to, next, from) > 0;
            if (convex ? !(leftOfIncoming && leftOfOutgoing) : !(leftOfIncoming || leftOfOutgoing)) return false;

            for (int i = 0; i < n; i++)
                if (Cross(from, to, points[loop[i]], points[loop[(i + 1) % n]])) return false;
            for (int i = 0; i < hole.Count; i++)
                if (Cross(from, to, points[hole[i]], points[hole[(i + 1) % hole.Count]])) return false;
            return true;
        }
    }
}
