using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>A finished triangle mesh. Triangles are counter-clockwise seen from outside.</summary>
    public sealed class GenMesh
    {
        public string Part;
        public string Material;
        /// <summary>The UVs point into the model's painted texture.</summary>
        public bool Painted;
        public Vector3[] Positions = Array.Empty<Vector3>();
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Vector2[] Uvs = Array.Empty<Vector2>();
        public int[] Indices = Array.Empty<int>();

        /// <summary>The bones allowed to move this mesh (sides already swapped for a mirrored copy); null = automatic.</summary>
        public IReadOnlyList<string> Bones;
        /// <summary>Four per vertex, set by <see cref="RigWeights.Bind"/> for a rigged model.</summary>
        public byte[] BoneIndices;
        public Vector4[] BoneWeights;

        /// <summary>The point of the shape each vertex came from.</summary>
        public int[] PointOf;
        /// <summary>The geometry file of an imported part, for its weights; else null.</summary>
        public MeshData Imported;
        /// <summary>The bones the file's weights refer to, by slot (sides already swapped); null = automatic weights.</summary>
        public IReadOnlyList<string> Skin;

        public int TriangleCount => Indices.Length / 3;

        public BoundingBox Bounds()
        {
            if (Positions.Length == 0) return new BoundingBox(Vector3.Zero, Vector3.Zero);
            return BoundingBox.CreateFromPoints(Positions);
        }

        public void Translate(Vector3 by)
        {
            for (int i = 0; i < Positions.Length; i++) Positions[i] += by;
        }

        /// <summary>
        /// Edges that only one triangle uses (or two that face opposite ways), after joining vertices at the same
        /// position. 0 means watertight.
        /// </summary>
        public int OpenEdges()
        {
            var ids = new Dictionary<(long, long, long), int>();
            var welded = new int[Positions.Length];
            for (int i = 0; i < Positions.Length; i++)
            {
                Vector3 p = Positions[i];
                var key = ((long)MathF.Round(p.X * 20000), (long)MathF.Round(p.Y * 20000), (long)MathF.Round(p.Z * 20000));
                if (!ids.TryGetValue(key, out int id)) ids[key] = id = ids.Count;
                welded[i] = id;
            }

            var edges = new Dictionary<(int, int), int>();
            for (int t = 0; t < Indices.Length; t += 3)
            {
                for (int e = 0; e < 3; e++)
                {
                    int a = welded[Indices[t + e]], b = welded[Indices[t + (e + 1) % 3]];
                    if (a == b) continue;
                    var key = a < b ? (a, b) : (b, a);
                    edges.TryGetValue(key, out int balance);
                    edges[key] = balance + (a < b ? 1 : -1);
                }
            }
            return edges.Values.Sum(Math.Abs);
        }
    }

    /// <summary>
    /// What a shape builder produces: shared corner points and flat, convex faces (counter-clockwise from outside).
    /// Faces that share a point index may be smoothed into each other; a shape duplicates a point to force a hard edge.
    /// </summary>
    public sealed class PolyMesh
    {
        public readonly List<Vector3> Points = new List<Vector3>();
        public readonly List<int[]> Faces = new List<int[]>();
        /// <summary>Per face corner UVs in metres, or null for a box projection.</summary>
        public readonly List<Vector2[]> Uvs = new List<Vector2[]>();
        /// <summary>Per face corner normals in the shape's own space, for a shape that brings them; else empty.</summary>
        public readonly List<Vector3[]> Normals = new List<Vector3[]>();
        /// <summary>Set for an imported shape.</summary>
        public MeshData Imported;

        public int Add(Vector3 point)
        {
            Points.Add(point);
            return Points.Count - 1;
        }

        public void Face(params int[] indices)
        {
            Faces.Add(indices);
            Uvs.Add(null);
        }

        public void Face(int[] indices, Vector2[] uvs)
        {
            Faces.Add(indices);
            Uvs.Add(uvs);
        }

        /// <summary>Adds a face of a convex shape around the origin, turned to face outwards.</summary>
        public void OutwardFace(params int[] indices)
        {
            Vector3 centre = Vector3.Zero;
            foreach (int i in indices) centre += Points[i];
            centre /= indices.Length;
            if (Vector3.Dot(Newell(Points, indices), centre) < 0) Array.Reverse(indices);
            Face(indices);
        }

        /// <summary>
        /// Cuts every face at <paramref name="loops"/> evenly spaced planes between the lowest and highest Z. Faces are
        /// convex, so a plane gives two convex pieces. The new point of an edge is shared by its two faces.
        /// </summary>
        public void CutAlongZ(int loops)
        {
            if (loops <= 0 || Points.Count == 0) return;
            float low = float.MaxValue, high = float.MinValue;
            foreach (Vector3 p in Points)
            {
                low = Math.Min(low, p.Z);
                high = Math.Max(high, p.Z);
            }
            if (high - low < 1e-5f) return;
            // A cut face has no corner normals of its own any more; they are computed.
            Normals.Clear();
            for (int k = 1; k <= loops; k++) Cut(low + (high - low) * k / (loops + 1));
        }

        private void Cut(float z)
        {
            const float on = 1e-6f;
            var made = new Dictionary<(int, int), int>();
            int faces = Faces.Count;
            for (int f = 0; f < faces; f++)
            {
                int[] face = Faces[f];
                bool below = false, above = false;
                foreach (int i in face)
                {
                    below |= Points[i].Z < z - on;
                    above |= Points[i].Z > z + on;
                }
                if (!below || !above) continue;

                Vector2[] uv = Uvs[f];
                var lower = new List<(int point, Vector2 uv)>();
                var upper = new List<(int point, Vector2 uv)>();
                for (int c = 0; c < face.Length; c++)
                {
                    int a = face[c], b = face[(c + 1) % face.Length];
                    Vector2 uvA = uv == null ? default : uv[c], uvB = uv == null ? default : uv[(c + 1) % face.Length];
                    float da = Points[a].Z - z, db = Points[b].Z - z;
                    if (da <= on) lower.Add((a, uvA));
                    if (da >= -on) upper.Add((a, uvA));
                    if (!(da < -on && db > on) && !(da > on && db < -on)) continue;

                    // The same point for both faces of the edge, computed from the same end.
                    var key = a < b ? (a, b) : (b, a);
                    float t = (z - Points[key.Item1].Z) / (Points[key.Item2].Z - Points[key.Item1].Z);
                    if (!made.TryGetValue(key, out int cut))
                    {
                        Vector3 point = Vector3.Lerp(Points[key.Item1], Points[key.Item2], t);
                        point.Z = z;
                        made[key] = cut = Add(point);
                    }
                    Vector2 between = Vector2.Lerp(uvA, uvB, (z - Points[a].Z) / (Points[b].Z - Points[a].Z));
                    lower.Add((cut, between));
                    upper.Add((cut, between));
                }

                Faces[f] = lower.Select(v => v.point).ToArray();
                Uvs[f] = uv == null ? null : lower.Select(v => v.uv).ToArray();
                Faces.Add(upper.Select(v => v.point).ToArray());
                Uvs.Add(uv == null ? null : upper.Select(v => v.uv).ToArray());
            }
        }

        public static Vector3 Newell(IReadOnlyList<Vector3> points, int[] face)
        {
            Vector3 normal = Vector3.Zero;
            Vector3 origin = points[face[0]];
            for (int i = 1; i + 1 < face.Length; i++)
                normal += Vector3.Cross(points[face[i]] - origin, points[face[i + 1]] - origin);
            return normal;
        }

        /// <summary>
        /// Places the shape and computes normals (hard edges split the vertices) and UVs.
        /// <paramref name="scale"/> applies first, so UVs stay in metres.
        /// </summary>
        public GenMesh Finish(Vector3 scale, Matrix place, float smoothAngle, float uvScale, bool givenNormals = true)
        {
            int count = Points.Count;
            var local = new Vector3[count];
            var world = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                local[i] = Points[i] * scale;
                world[i] = Vector3.Transform(local[i], place);
            }
            bool flip = scale.X * scale.Y * scale.Z * place.Determinant() < 0;

            var faceNormals = new Vector3[Faces.Count];
            var localNormals = new Vector3[Faces.Count];
            var corners = new int[Faces.Count][];
            var faceUvs = new Vector2[Faces.Count][];
            Vector3[][] given = givenNormals && Normals.Count == Faces.Count && Faces.Count > 0
                ? new Vector3[Faces.Count][] : null;
            Matrix turned = given == null ? Matrix.Identity
                : Matrix.Transpose(Matrix.Invert(Matrix.CreateScale(scale) * place));
            var pointOf = new List<int>();
            var around = new List<(int face, float weight)>[count];
            for (int f = 0; f < Faces.Count; f++)
            {
                int[] face = Faces[f];
                Vector2[] uv = Uvs[f];
                if (flip)
                {
                    face = face.Reverse().ToArray();
                    uv = uv?.Reverse().ToArray();
                }
                if (given != null)
                {
                    Vector3[] own = Normals[f].Select(n => Vector3.Normalize(Vector3.TransformNormal(n, turned))).ToArray();
                    given[f] = flip ? own.Reverse().ToArray() : own;
                }
                corners[f] = face;
                faceUvs[f] = uv;

                Vector3 normal = Newell(world, face);
                if (normal.LengthSquared() < 1e-14f) continue;
                faceNormals[f] = Vector3.Normalize(normal);
                localNormals[f] = Newell(local, face);

                for (int c = 0; c < face.Length; c++)
                {
                    // Weighting by the corner angle keeps poles and fans evenly shaded.
                    Vector3 here = world[face[c]];
                    Vector3 a = world[face[(c + 1) % face.Length]] - here;
                    Vector3 b = world[face[(c + face.Length - 1) % face.Length]] - here;
                    float weight = 0.001f;
                    if (a.LengthSquared() > 1e-12f && b.LengthSquared() > 1e-12f)
                        weight = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1, 1));
                    (around[face[c]] ??= new List<(int, float)>()).Add((f, weight));
                }
            }

            float limit = MathF.Cos(MathHelper.ToRadians(smoothAngle)) - 1e-4f;
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            var vertices = new Dictionary<(int, Vector3, Vector2), int>();
            var triangle = new int[64];

            for (int f = 0; f < corners.Length; f++)
            {
                if (faceNormals[f] == Vector3.Zero) continue;
                int[] face = corners[f];
                if (triangle.Length < face.Length) triangle = new int[face.Length];

                for (int c = 0; c < face.Length; c++)
                {
                    int point = face[c];
                    Vector3 normal = faceNormals[f];
                    if (given != null) normal = given[f][c];
                    else if (smoothAngle > 0)
                    {
                        Vector3 sum = Vector3.Zero;
                        foreach ((int other, float weight) in around[point])
                            if (Vector3.Dot(faceNormals[other], faceNormals[f]) >= limit)
                                sum += faceNormals[other] * weight;
                        if (sum.LengthSquared() > 1e-10f) normal = Vector3.Normalize(sum);
                    }

                    Vector2 uv = faceUvs[f] != null ? faceUvs[f][c] : BoxUv(local[point], localNormals[f]);
                    uv /= uvScale;

                    var key = (point, Round(normal), uv);
                    if (!vertices.TryGetValue(key, out int index))
                    {
                        vertices[key] = index = positions.Count;
                        positions.Add(world[point]);
                        normals.Add(normal);
                        uvs.Add(uv);
                        pointOf.Add(point);
                    }
                    triangle[c] = index;
                }

                for (int c = 1; c + 1 < face.Length; c++)
                {
                    Vector3 p0 = world[face[0]];
                    if (Vector3.Cross(world[face[c]] - p0, world[face[c + 1]] - p0).LengthSquared() < 1e-14f) continue;
                    indices.Add(triangle[0]);
                    indices.Add(triangle[c]);
                    indices.Add(triangle[c + 1]);
                }
            }

            return new GenMesh
            {
                Positions = positions.ToArray(),
                Normals = normals.ToArray(),
                Uvs = uvs.ToArray(),
                Indices = indices.ToArray(),
                PointOf = pointOf.ToArray(),
                Imported = Imported,
            };
        }

        private static Vector3 Round(Vector3 v) =>
            new Vector3(MathF.Round(v.X, 4), MathF.Round(v.Y, 4), MathF.Round(v.Z, 4));

        // V runs downwards in a texture, so it is the negated up axis.
        private static Vector2 BoxUv(Vector3 position, Vector3 normal)
        {
            float x = MathF.Abs(normal.X), y = MathF.Abs(normal.Y), z = MathF.Abs(normal.Z);
            if (z >= x && z >= y) return new Vector2(position.X, normal.Z >= 0 ? -position.Y : position.Y);
            if (x >= y) return new Vector2(normal.X >= 0 ? position.Y : -position.Y, -position.Z);
            return new Vector2(normal.Y >= 0 ? -position.X : position.X, -position.Z);
        }
    }
}
