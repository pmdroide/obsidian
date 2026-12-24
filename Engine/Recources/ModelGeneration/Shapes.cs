using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>One builder per shape. Each makes the shape around its own origin, Z up, in metres.</summary>
    public static class Shapes
    {
        /// <summary>Null with a message when the parameters cannot make a mesh.</summary>
        public static PolyMesh Build(PartSpec part, out string field, out string error)
        {
            PolyMesh mesh = BuildShape(part, out field, out error);
            // Here so that painting cuts the same way.
            if (part.Loops > 0) mesh?.CutAlongZ(part.Loops);
            return mesh;
        }

        private static PolyMesh BuildShape(PartSpec part, out string field, out string error)
        {
            field = null;
            error = null;
            switch (part.Shape)
            {
                case "box": return Box(part.Size, part.Bevel);
                case "plane": return Plane(part.Size.X, part.Size.Y);
                case "cylinder":
                case "cone": return Cylinder(part.RadiusBottom, part.RadiusTop, part.Height, part.Segments, part.Caps);
                case "sphere": return Sphere(part.Radius, part.Segments, part.Rings);
                case "capsule": return Capsule(part.Radius, part.Height, part.Segments, part.Rings);
                case "torus": return Torus(part.Radius, part.Tube, part.Segments, part.Sides);
                case "lathe": return Lathe(part, out field, out error);
                case "extrude": return Extrude(part, out field, out error);
                case "sweep": return Sweep(part, out field, out error);
                case "mesh": return Mesh(part);
                case "imported": return Imported(part, out field, out error);
                default:
                    field = "shape";
                    error = "unknown shape";
                    return null;
            }
        }

        public static PolyMesh Box(Vector3 size, float bevel)
        {
            var mesh = new PolyMesh();
            Vector3 h = size * 0.5f;
            if (bevel <= 0)
            {
                for (int i = 0; i < 8; i++)
                    mesh.Add(new Vector3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z));
                mesh.OutwardFace(0, 1, 3, 2);
                mesh.OutwardFace(4, 5, 7, 6);
                mesh.OutwardFace(0, 1, 5, 4);
                mesh.OutwardFace(2, 3, 7, 6);
                mesh.OutwardFace(0, 2, 6, 4);
                mesh.OutwardFace(1, 3, 7, 5);
                return mesh;
            }

            // Every corner is cut into three points, one on each of its faces.
            var index = new int[8, 3];
            for (int corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1);
                Vector3 outer = sign * h, inner = sign * (h - new Vector3(bevel));
                index[corner, 0] = mesh.Add(new Vector3(outer.X, inner.Y, inner.Z));
                index[corner, 1] = mesh.Add(new Vector3(inner.X, outer.Y, inner.Z));
                index[corner, 2] = mesh.Add(new Vector3(inner.X, inner.Y, outer.Z));
            }

            for (int axis = 0; axis < 3; axis++)
            {
                int u = 1 << ((axis + 1) % 3), v = 1 << ((axis + 2) % 3);
                foreach (int side in new[] { 0, 1 << axis })
                    mesh.OutwardFace(index[side, axis], index[side | u, axis], index[side | u | v, axis], index[side | v, axis]);
            }

            // The 12 edges: two corners that differ in one bit, joining the two faces that edge separates.
            for (int axis = 0; axis < 3; axis++)
            {
                int a = (axis + 1) % 3, b = (axis + 2) % 3;
                for (int k = 0; k < 4; k++)
                {
                    int corner = ((k & 1) << a) | ((k >> 1) << b);
                    int other = corner | (1 << axis);
                    mesh.OutwardFace(index[corner, a], index[other, a], index[other, b], index[corner, b]);
                }
            }

            for (int corner = 0; corner < 8; corner++)
                mesh.OutwardFace(index[corner, 0], index[corner, 1], index[corner, 2]);
            return mesh;
        }

        public static PolyMesh Plane(float width, float depth)
        {
            var mesh = new PolyMesh();
            float x = width * 0.5f, y = depth * 0.5f;
            mesh.Face(mesh.Add(new Vector3(-x, -y, 0)), mesh.Add(new Vector3(x, -y, 0)),
                mesh.Add(new Vector3(x, y, 0)), mesh.Add(new Vector3(-x, y, 0)));
            return mesh;
        }

        private static Vector2 Circle(int i, int segments)
        {
            float angle = MathHelper.TwoPi * (i % segments) / segments;
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        // A horizontal ring of points; a single point when the radius is 0.
        private static int[] Ring(PolyMesh mesh, float radius, float z, int segments)
        {
            var ring = new int[segments];
            if (radius <= 1e-7f)
            {
                int point = mesh.Add(new Vector3(0, 0, z));
                Array.Fill(ring, point);
                return ring;
            }
            for (int i = 0; i < segments; i++)
            {
                Vector2 c = Circle(i, segments);
                ring[i] = mesh.Add(new Vector3(c.X * radius, c.Y * radius, z));
            }
            return ring;
        }

        // The band between two rings, outward when "upper" lies above "lower". u/v are in metres.
        private static void Band(PolyMesh mesh, int[] lower, int[] upper, float radius, float vLower, float vUpper)
        {
            int n = lower.Length;
            float step = MathHelper.TwoPi * radius / n;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float u0 = i * step, u1 = (i + 1) * step;
                var face = new List<int> { lower[i] };
                var uv = new List<Vector2> { new Vector2(u0, -vLower) };
                if (lower[j] != lower[i])
                {
                    face.Add(lower[j]);
                    uv.Add(new Vector2(u1, -vLower));
                }
                face.Add(upper[j]);
                uv.Add(new Vector2(u1, -vUpper));
                if (upper[i] != upper[j])
                {
                    face.Add(upper[i]);
                    uv.Add(new Vector2(u0, -vUpper));
                }
                if (face.Count >= 3) mesh.Face(face.ToArray(), uv.ToArray());
            }
        }

        public static PolyMesh Cylinder(float bottom, float top, float height, int segments, bool caps)
        {
            var mesh = new PolyMesh();
            int[] lower = Ring(mesh, bottom, -height * 0.5f, segments);
            int[] upper = Ring(mesh, top, height * 0.5f, segments);
            float slant = MathF.Sqrt(height * height + (top - bottom) * (top - bottom));
            Band(mesh, lower, upper, Math.Max(bottom, top), 0, slant);
            if (caps)
            {
                if (bottom > 1e-7f) mesh.Face(lower.Reverse().ToArray());
                if (top > 1e-7f) mesh.Face((int[])upper.Clone());
            }
            return mesh;
        }

        public static PolyMesh Sphere(float radius, int segments, int rings)
        {
            var mesh = new PolyMesh();
            var previous = Ring(mesh, 0, -radius, segments);
            for (int r = 1; r <= rings; r++)
            {
                float angle = -MathHelper.PiOver2 + MathHelper.Pi * r / rings;
                var next = Ring(mesh, r == rings ? 0 : radius * MathF.Cos(angle), r == rings ? radius : radius * MathF.Sin(angle), segments);
                float arc = radius * MathHelper.Pi / rings;
                Band(mesh, previous, next, radius, (r - 1) * arc, r * arc);
                previous = next;
            }
            return mesh;
        }

        public static PolyMesh Capsule(float radius, float height, int segments, int rings)
        {
            var mesh = new PolyMesh();
            int half = Math.Max(1, rings / 2);
            float straight = Math.Max(0, height - radius * 2);
            float arc = radius * MathHelper.PiOver2 / half;
            float v = 0;
            var previous = Ring(mesh, 0, -straight * 0.5f - radius, segments);
            for (int r = 1; r <= half * 2 + 1; r++)
            {
                // Rows 1..half climb the bottom cap, the rest the top cap; between them lies the straight part.
                bool top = r > half;
                int step = top ? r - 1 : r;
                if (top && r == half + 1 && straight <= 1e-6f) continue;
                float angle = -MathHelper.PiOver2 + MathHelper.PiOver2 * step / half;
                bool pole = r == half * 2 + 1;
                float z = radius * MathF.Sin(angle) + (top ? 0.5f : -0.5f) * straight;
                var next = Ring(mesh, pole ? 0 : radius * MathF.Cos(angle), pole ? straight * 0.5f + radius : z, segments);
                float length = r == half + 1 ? straight : arc;
                Band(mesh, previous, next, radius, v, v + length);
                v += length;
                previous = next;
            }
            return mesh;
        }

        public static PolyMesh Torus(float radius, float tube, int segments, int sides)
        {
            var mesh = new PolyMesh();
            for (int i = 0; i < segments; i++)
            {
                Vector2 around = Circle(i, segments);
                for (int j = 0; j < sides; j++)
                {
                    Vector2 c = Circle(j, sides);
                    float r = radius + tube * c.X;
                    mesh.Add(new Vector3(around.X * r, around.Y * r, tube * c.Y));
                }
            }
            float uStep = MathHelper.TwoPi * radius / segments, vStep = MathHelper.TwoPi * tube / sides;
            for (int i = 0; i < segments; i++)
                for (int j = 0; j < sides; j++)
                {
                    int i1 = (i + 1) % segments, j1 = (j + 1) % sides;
                    mesh.Face(new[] { i * sides + j, i1 * sides + j, i1 * sides + j1, i * sides + j1 },
                        new[]
                        {
                            new Vector2(i * uStep, -j * vStep), new Vector2((i + 1) * uStep, -j * vStep),
                            new Vector2((i + 1) * uStep, -(j + 1) * vStep), new Vector2(i * uStep, -(j + 1) * vStep),
                        });
                }
            return mesh;
        }

        private static PolyMesh Lathe(PartSpec part, out string field, out string error)
        {
            field = null;
            error = null;
            var profile = new List<Vector2>(part.Profile);
            var hard = new HashSet<int>(part.HardPoints);

            // Run the profile so that "outside" is away from the axis: counter-clockwise in (r, z) once closed
            // along the axis.
            var closedShape = new List<Vector2>(profile);
            closedShape.Add(new Vector2(0, profile[profile.Count - 1].Y));
            closedShape.Add(new Vector2(0, profile[0].Y));
            if (Triangulator.SignedArea(closedShape) < 0)
            {
                profile.Reverse();
                hard = hard.Select(i => profile.Count - 1 - i).ToHashSet();
            }

            bool loop = profile.Count > 2 && Vector2.DistanceSquared(profile[0], profile[profile.Count - 1]) < 1e-10f;
            bool full = part.Angle >= 359.999f;
            int steps = full ? part.Segments : Math.Max(1, (int)Math.Ceiling(part.Segments * part.Angle / 360f));
            int columns = full ? steps : steps + 1;

            var mesh = new PolyMesh();
            int[] Column(Vector2 point)
            {
                var ring = new int[columns];
                if (point.X <= 1e-7f)
                {
                    Array.Fill(ring, mesh.Add(new Vector3(0, 0, point.Y)));
                    return ring;
                }
                for (int i = 0; i < columns; i++)
                {
                    float angle = MathHelper.ToRadians(part.Angle) * i / steps;
                    ring[i] = mesh.Add(new Vector3(point.X * MathF.Cos(angle), point.X * MathF.Sin(angle), point.Y));
                }
                return ring;
            }

            float maxRadius = profile.Max(p => p.X);
            if (maxRadius <= 1e-7f)
            {
                field = "profile";
                error = "every point is on the axis, so there is nothing to turn";
                return null;
            }

            // A hard point gets its own ring for each side, so normals cannot blend across it.
            var starts = new int[profile.Count][];
            var ends = new int[profile.Count][];
            for (int i = 0; i < profile.Count; i++)
            {
                ends[i] = loop && i == profile.Count - 1 ? starts[0] : Column(profile[i]);
                starts[i] = hard.Contains(i) && i > 0 ? Column(profile[i]) : ends[i];
            }
            if (loop && hard.Contains(0)) starts[0] = Column(profile[0]);

            float v = 0;
            for (int p = 0; p + 1 < profile.Count; p++)
            {
                float length = Vector2.Distance(profile[p], profile[p + 1]);
                int[] lower = starts[p], upper = ends[p + 1];
                float step = MathHelper.ToRadians(part.Angle) * maxRadius / steps;
                for (int i = 0; i < steps; i++)
                {
                    int j = (i + 1) % columns;
                    var face = new List<int> { lower[i] };
                    var uv = new List<Vector2> { new Vector2(i * step, -v) };
                    if (lower[j] != lower[i]) { face.Add(lower[j]); uv.Add(new Vector2((i + 1) * step, -v)); }
                    face.Add(upper[j]);
                    uv.Add(new Vector2((i + 1) * step, -(v + length)));
                    if (upper[i] != upper[j]) { face.Add(upper[i]); uv.Add(new Vector2(i * step, -(v + length))); }
                    if (face.Count >= 3) mesh.Face(face.ToArray(), uv.ToArray());
                }
                v += length;
            }

            if (!full)
            {
                // Close the cut ends with the profile's own area (down to the axis when it is open).
                var section = new List<Vector2>(loop ? profile.Take(profile.Count - 1) : profile);
                if (!loop)
                {
                    if (section[section.Count - 1].X > 1e-7f) section.Add(new Vector2(0, section[section.Count - 1].Y));
                    if (section[0].X > 1e-7f) section.Insert(0, new Vector2(0, section[0].Y));
                }
                List<int[]> triangles = section.Count < 3 ? null
                    : Triangulator.Triangulate(section, Enumerable.Range(0, section.Count).ToArray(), null);
                if (triangles == null)
                {
                    field = "profile";
                    error = "the profile crosses itself, so the cut ends cannot be closed";
                    return null;
                }
                foreach (float angle in new[] { 0f, MathHelper.ToRadians(part.Angle) })
                {
                    var cap = section.Select(p => mesh.Add(new Vector3(p.X * MathF.Cos(angle), p.X * MathF.Sin(angle), p.Y))).ToArray();
                    foreach (int[] t in triangles)
                    {
                        // Counter-clockwise in (r, z) faces -theta: right for the start, turned for the end.
                        if (angle == 0) mesh.Face(cap[t[0]], cap[t[1]], cap[t[2]]);
                        else mesh.Face(cap[t[0]], cap[t[2]], cap[t[1]]);
                    }
                }
            }
            return mesh;
        }

        // Each point moved "distance" into the polygon (left of its counter-clockwise or clockwise-hole edges).
        private static List<Vector2> Inset(List<Vector2> loop, float distance)
        {
            int n = loop.Count;
            var result = new List<Vector2>(n);
            for (int i = 0; i < n; i++)
            {
                Vector2 previous = loop[(i + n - 1) % n], current = loop[i], next = loop[(i + 1) % n];
                Vector2 a = Left(current - previous), b = Left(next - current);
                Vector2 sum = a + b;
                float scale = 1 + Vector2.Dot(a, b);
                result.Add(scale < 0.05f ? current + a * distance : current + sum * (distance / scale));
            }
            return result;
        }

        private static Vector2 Left(Vector2 direction)
        {
            if (direction.LengthSquared() < 1e-12f) return Vector2.Zero;
            direction.Normalize();
            return new Vector2(-direction.Y, direction.X);
        }

        private static PolyMesh Extrude(PartSpec part, out string field, out string error)
        {
            field = null;
            error = null;

            var loops = new List<List<Vector2>> { new List<Vector2>(part.Outline) };
            loops.AddRange(part.Holes.Select(h => new List<Vector2>(h)));
            for (int i = 0; i < loops.Count; i++)
            {
                string where = i == 0 ? "outline" : "holes[" + (i - 1) + "]";
                float area = Triangulator.SignedArea(loops[i]);
                if (MathF.Abs(area) < 1e-8f || Triangulator.SelfIntersects(loops[i]))
                {
                    field = where;
                    error = "has no area or crosses itself";
                    return null;
                }
                // The outline runs counter-clockwise and holes clockwise.
                if ((area > 0) != (i == 0)) loops[i].Reverse();
            }

            float bevel = part.Bevel;
            var capLoops = loops;
            if (bevel > 0)
            {
                capLoops = loops.Select(loop => Inset(loop, bevel)).ToList();
                for (int i = 0; i < capLoops.Count; i++)
                    if (Triangulator.SelfIntersects(capLoops[i]) ||
                        Triangulator.SignedArea(capLoops[i]) * Triangulator.SignedArea(loops[i]) <= 0)
                    {
                        field = "bevel";
                        error = "is too large for this outline";
                        return null;
                    }
            }

            var flat = capLoops.SelectMany(l => l).ToList();
            var ranges = new List<int[]>();
            int at = 0;
            foreach (List<Vector2> loop in capLoops)
            {
                ranges.Add(Enumerable.Range(at, loop.Count).ToArray());
                at += loop.Count;
            }
            List<int[]> triangles = Triangulator.Triangulate(flat, ranges[0], ranges.Skip(1).ToArray());
            if (triangles == null)
            {
                field = part.Holes.Count > 0 ? "holes" : "outline";
                error = "cannot be triangulated (does a hole touch or leave the outline?)";
                return null;
            }

            var mesh = new PolyMesh();
            int[] Layer(List<Vector2> points, float z) => points.Select(p => mesh.Add(new Vector3(p.X, p.Y, z))).ToArray();

            var bottomCap = capLoops.SelectMany(l => Layer(l, 0)).ToArray();
            var topCap = capLoops.SelectMany(l => Layer(l, part.Depth)).ToArray();
            foreach (int[] t in triangles)
            {
                mesh.Face(topCap[t[0]], topCap[t[1]], topCap[t[2]]);
                mesh.Face(bottomCap[t[0]], bottomCap[t[2]], bottomCap[t[1]]);
            }

            int offset = 0;
            for (int l = 0; l < loops.Count; l++)
            {
                int n = loops[l].Count;
                var rows = new List<int[]>();
                rows.Add(bottomCap.Skip(offset).Take(n).ToArray());
                if (bevel > 0)
                {
                    rows.Add(Layer(loops[l], bevel));
                    rows.Add(Layer(loops[l], part.Depth - bevel));
                }
                rows.Add(topCap.Skip(offset).Take(n).ToArray());
                offset += n;

                for (int r = 0; r + 1 < rows.Count; r++)
                    for (int i = 0; i < n; i++)
                    {
                        int j = (i + 1) % n;
                        mesh.Face(rows[r][i], rows[r][j], rows[r + 1][j], rows[r + 1][i]);
                    }
            }
            return mesh;
        }

        private static PolyMesh Sweep(PartSpec part, out string field, out string error)
        {
            field = null;
            error = null;
            var profile = new List<Vector2>(part.Profile);
            float area = Triangulator.SignedArea(profile);
            if (MathF.Abs(area) < 1e-10f || Triangulator.SelfIntersects(profile))
            {
                field = "profile";
                error = "has no area or crosses itself";
                return null;
            }
            if (area < 0) profile.Reverse();

            List<Vector3> path = part.SweepPath;
            int points = path.Count;
            bool closed = part.ClosedPath;
            int segments = closed ? points : points - 1;
            var directions = new Vector3[segments];
            for (int i = 0; i < segments; i++)
                directions[i] = Vector3.Normalize(path[(i + 1) % points] - path[i]);

            // A frame per segment, turned as little as possible from one to the next.
            var sides = new Vector3[segments];
            Vector3 up = MathF.Abs(directions[0].Z) < 0.99f ? Vector3.UnitZ : Vector3.UnitY;
            sides[0] = Vector3.Normalize(Vector3.Cross(up, directions[0]));
            for (int i = 1; i < segments; i++)
                sides[i] = Turn(sides[i - 1], directions[i - 1], directions[i]);

            float closing = 0;
            if (closed)
            {
                // Coming back round, spread the leftover roll along the path so the ends meet.
                Vector3 back = Turn(sides[segments - 1], directions[segments - 1], directions[0]);
                Vector3 across = Vector3.Cross(directions[0], sides[0]);
                closing = -MathF.Atan2(Vector3.Dot(back, across), Vector3.Dot(back, sides[0]));
            }

            float total = 0;
            var lengths = new float[points + 1];
            for (int i = 0; i < segments; i++)
            {
                total += Vector3.Distance(path[i], path[(i + 1) % points]);
                lengths[i + 1] = total;
            }

            var mesh = new PolyMesh();
            var rings = new int[points][];
            for (int k = 0; k < points; k++)
            {
                int incoming = closed ? (k + segments - 1) % segments : Math.Max(0, k - 1);
                int outgoing = closed ? k % segments : Math.Min(segments - 1, k);
                Vector3 forward = directions[incoming];
                Vector3 plane = directions[incoming] + directions[outgoing];
                if (plane.LengthSquared() < 1e-6f)
                {
                    field = "path[" + k + "]";
                    error = "the path turns straight back on itself here";
                    return null;
                }
                plane.Normalize();

                float along = total > 0 ? lengths[k] / total : 0;
                float roll = MathHelper.ToRadians(part.Twist) * along + (closed ? closing * along : 0);
                Vector3 x = sides[incoming];
                Vector3 y = Vector3.Cross(forward, x);
                float cos = MathF.Cos(roll), sin = MathF.Sin(roll);

                rings[k] = new int[profile.Count];
                for (int i = 0; i < profile.Count; i++)
                {
                    Vector2 p = profile[i];
                    Vector3 offset = x * (p.X * cos - p.Y * sin) + y * (p.X * sin + p.Y * cos);
                    // Slide along the segment onto the mitre plane, so a corner keeps the tube's thickness.
                    float slide = -Vector3.Dot(offset, plane) / Math.Max(0.25f, Vector3.Dot(forward, plane));
                    rings[k][i] = mesh.Add(path[k] + offset + forward * slide);
                }
            }

            float around = 0;
            for (int i = 0; i < profile.Count; i++)
            {
                int j = (i + 1) % profile.Count;
                float width = Vector2.Distance(profile[i], profile[j]);
                for (int k = 0; k < segments; k++)
                {
                    int k1 = (k + 1) % points;
                    mesh.Face(new[] { rings[k][i], rings[k][j], rings[k1][j], rings[k1][i] },
                        new[]
                        {
                            new Vector2(around, -lengths[k]), new Vector2(around + width, -lengths[k]),
                            new Vector2(around + width, -lengths[k + 1]), new Vector2(around, -lengths[k + 1]),
                        });
                }
                around += width;
            }

            if (!closed)
            {
                List<int[]> triangles = Triangulator.Triangulate(profile, Enumerable.Range(0, profile.Count).ToArray(), null);
                if (triangles == null)
                {
                    field = "profile";
                    error = "cannot be triangulated";
                    return null;
                }
                int[] first = rings[0].Select(i => mesh.Add(mesh.Points[i])).ToArray();
                int[] last = rings[points - 1].Select(i => mesh.Add(mesh.Points[i])).ToArray();
                foreach (int[] t in triangles)
                {
                    mesh.Face(first[t[0]], first[t[2]], first[t[1]]);
                    mesh.Face(last[t[0]], last[t[1]], last[t[2]]);
                }
            }
            return mesh;
        }

        // The smallest rotation taking "from" to "to", applied to "vector".
        private static Vector3 Turn(Vector3 vector, Vector3 from, Vector3 to)
        {
            Vector3 axis = Vector3.Cross(from, to);
            if (axis.LengthSquared() < 1e-12f) return vector;
            float angle = MathF.Acos(Math.Clamp(Vector3.Dot(from, to), -1, 1));
            return Vector3.Transform(vector, Matrix.CreateFromAxisAngle(Vector3.Normalize(axis), angle));
        }

        // Geometry from a side file, with its own UVs and corner normals.
        private static PolyMesh Imported(PartSpec part, out string field, out string error)
        {
            field = "file";
            MeshData data = MeshFiles.LoadMesh(part.File, out error);
            if (data == null) return null;
            var mesh = new PolyMesh { Imported = data };
            mesh.Points.AddRange(data.Points);
            for (int t = 0; t < data.Triangles.Length; t += 3)
            {
                mesh.Face(new[] { data.Triangles[t], data.Triangles[t + 1], data.Triangles[t + 2] },
                    new[] { data.Uvs[t], data.Uvs[t + 1], data.Uvs[t + 2] });
                mesh.Normals.Add(new[] { data.Normals[t], data.Normals[t + 1], data.Normals[t + 2] });
            }
            return mesh;
        }

        private static PolyMesh Mesh(PartSpec part)
        {
            var mesh = new PolyMesh();
            foreach (Vector3 v in part.Vertices) mesh.Add(v);
            foreach (int[] face in part.Faces)
            {
                Vector2[] uv = part.Uvs == null ? null : face.Select(i => part.Uvs[i]).ToArray();
                mesh.Face((int[])face.Clone(), uv);
            }
            return mesh;
        }
    }
}
