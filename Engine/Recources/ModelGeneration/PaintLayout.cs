using System.Runtime.CompilerServices;
using Engine.Renderer.Lighting;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>One flat or unrolled piece of a part's surface and where it sits in the texture.</summary>
    public sealed class PaintChart
    {
        public string Face;
        /// <summary>Metres: the chart's lower left inside its face, its own size and the size of the whole face.</summary>
        public Vector2 Offset, Size, FaceSize;
        /// <summary>Texture pixels, without the padding. The first row is the top of the face.</summary>
        public int X, Y, Width, Height;
        /// <summary>The chart closes on itself, so it has no left/right (top/bottom) edge.</summary>
        public bool WrapU, WrapV;
        internal Vector2 Min;
        internal List<int> Faces = new List<int>();
    }

    public sealed class PartPaint
    {
        public PartSpec Part;
        public ModelMaterialSpec Material;
        /// <summary>The material's layers, then the part's own.</summary>
        public readonly List<PaintLayer> Layers = new List<PaintLayer>();
        /// <summary>The part's shape with texture UVs (0..1) in place of the metre ones.</summary>
        public PolyMesh Mesh;
        /// <summary>The shape's own UVs per face, for picture layers.</summary>
        public Vector2[][] SourceUvs;
        public readonly List<PaintChart> Charts = new List<PaintChart>();
    }

    /// <summary>
    /// Where every painted part sits in the model's one texture. Copies of a part (array, mirror) share its place,
    /// because the UVs are on the shape before it is copied. Pure CPU and deterministic.
    /// </summary>
    public sealed class PaintLayout
    {
        public TextureSpec Texture;
        public int Width, Height, Density;
        public readonly List<PartPaint> Parts = new List<PartPaint>();
        private readonly Dictionary<PartSpec, PartPaint> _byPart = new Dictionary<PartSpec, PartPaint>();

        public bool TryGet(PartSpec part, out PartPaint paint) => _byPart.TryGetValue(part, out paint);

        public int Padding => Texture.Pixel ? 1 : 4;

        // The face's right and up, as seen from outside.
        public static (Vector3 right, Vector3 up) Basis(string face) => face switch
        {
            "front" => (Vector3.UnitX, Vector3.UnitZ),
            "back" => (-Vector3.UnitX, Vector3.UnitZ),
            "left" => (-Vector3.UnitY, Vector3.UnitZ),
            "right" => (Vector3.UnitY, Vector3.UnitZ),
            "bottom" => (-Vector3.UnitX, Vector3.UnitY),
            _ => (Vector3.UnitX, Vector3.UnitY),
        };

        public static string FaceOf(Vector3 normal)
        {
            float x = MathF.Abs(normal.X), y = MathF.Abs(normal.Y), z = MathF.Abs(normal.Z);
            if (x >= y && x >= z) return normal.X >= 0 ? "right" : "left";
            if (y >= z) return normal.Y >= 0 ? "back" : "front";
            return normal.Z >= 0 ? "top" : "bottom";
        }

        /// <summary>Null when nothing in the model is painted.</summary>
        public static PaintLayout Build(ModelSpec spec, List<string> warnings = null, bool all = false)
        {
            var layout = new PaintLayout { Texture = spec.Texture ?? new TextureSpec() };
            layout.Gather(spec, spec.Parts, all);
            if (layout.Parts.Count == 0) return null;

            var corners = new List<(PartPaint part, int face, PaintChart chart, Vector2[] coords)>();
            // Unwrapping an imported part is the slow step, so parts are cut side by side and joined in order.
            var cut = new List<(PartPaint, int, PaintChart, Vector2[])>[layout.Parts.Count];
            Parallel.For(0, cut.Length, i => Cut(layout.Parts[i], cut[i] = new List<(PartPaint, int, PaintChart, Vector2[])>()));
            foreach (var list in cut) corners.AddRange(list);

            int density = layout.Texture.Density;
            while (!layout.Pack(density) && density > 1)
                density = Math.Max(1, density * 85 / 100);
            layout.Density = density;
            if (density < layout.Texture.Density)
                warnings?.Add("the paint does not fit a " + TextureSpec.MaxSize + " x " + TextureSpec.MaxSize +
                    " texture at " + layout.Texture.Density + " pixels per metre, using " + density);

            foreach (var (part, face, chart, coords) in corners)
            {
                var uvs = new Vector2[coords.Length];
                for (int i = 0; i < coords.Length; i++)
                {
                    Vector2 at = (coords[i] - chart.Min) / chart.Size;
                    uvs[i] = new Vector2((chart.X + at.X * chart.Width) / layout.Width,
                        (chart.Y + (1 - at.Y) * chart.Height) / layout.Height);
                }
                part.Mesh.Uvs[face] = uvs;
            }
            return layout;
        }

        private void Gather(ModelSpec spec, List<PartSpec> parts, bool all)
        {
            foreach (PartSpec part in parts)
            {
                if (part.Shape != null)
                {
                    ModelMaterialSpec material = spec.Materials.TryGetValue(part.Material, out var found)
                        ? found : new ModelMaterialSpec();
                    if ((all || material.Paint.Count > 0 || part.Paint.Count > 0) && Shapes.Build(part, out _, out _) is { } shape)
                    {
                        var paint = new PartPaint { Part = part, Material = material, Mesh = new PolyMesh() };
                        paint.Layers.AddRange(material.Paint);
                        paint.Layers.AddRange(part.Paint);
                        paint.Mesh.Points.AddRange(shape.Points);
                        paint.Mesh.Faces.AddRange(shape.Faces);
                        paint.Mesh.Uvs.AddRange(shape.Uvs);
                        paint.Mesh.Normals.AddRange(shape.Normals);
                        paint.Mesh.Imported = shape.Imported;
                        paint.SourceUvs = shape.Uvs.ToArray();
                        Parts.Add(paint);
                        _byPart[part] = paint;
                    }
                }
                Gather(spec, part.Children, all);
            }
        }

        // Curved sides keep their unrolled layout; flat faces are charted by the direction they face.
        private static void Cut(PartPaint part, List<(PartPaint, int, PaintChart, Vector2[])> corners)
        {
            PolyMesh mesh = part.Mesh;
            Vector3 scale = part.Part.Scale;
            var points = mesh.Points.Select(p => p * scale).ToArray();
            float winding = scale.X * scale.Y * scale.Z < 0 ? -1 : 1;
            bool unrolls = part.Part.Shape is not ("mesh" or "imported");

            var side = new List<(int face, Vector2[] coords)>();
            var positions = new List<Vector3>();
            var normals = new List<Vector3>();
            var indices = new List<int>();
            var flat = new List<(int face, int first, string label)>();

            for (int f = 0; f < mesh.Faces.Count; f++)
            {
                int[] face = mesh.Faces[f];
                if (unrolls && mesh.Uvs[f] != null)
                {
                    // Shape UVs run down in V and are in metres before the scale.
                    side.Add((f, mesh.Uvs[f].Select(uv => new Vector2(uv.X * MathF.Abs(scale.X), -uv.Y * MathF.Abs(scale.Z))).ToArray()));
                    continue;
                }
                mesh.Uvs[f] = face.Select(_ => Vector2.Zero).ToArray();
                Vector3 normal = PolyMesh.Newell(points, face) * winding;
                if (normal.LengthSquared() < 1e-14f) continue;
                normal.Normalize();
                flat.Add((f, positions.Count, PaintLayout.FaceOf(normal)));
                int first = positions.Count;
                foreach (int i in face)
                {
                    positions.Add(points[i]);
                    normals.Add(normal);
                }
                for (int c = 1; c + 1 < face.Length; c++)
                {
                    indices.Add(first);
                    indices.Add(first + c);
                    indices.Add(first + c + 1);
                }
            }

            if (flat.Count > 0)
            {
                int[] chartOf;
                if (mesh.Imported == null) chartOf = Unwrapped(positions, normals, indices);
                else
                {
                    // Cached by the geometry, not by the part's scale: the same faces keep belonging together.
                    Dictionary<int, int[]> cuts = Unwraps.GetValue(mesh.Imported, _ => new Dictionary<int, int[]>());
                    lock (cuts)
                        if (!cuts.TryGetValue(part.Part.Loops, out chartOf) || chartOf.Length != positions.Count)
                            cuts[part.Part.Loops] = chartOf = Unwrapped(positions, normals, indices);
                }

                var charts = new Dictionary<(int, string), (PaintChart chart, List<(int, Vector2[])> faces)>();
                foreach (var (f, first, label) in flat)
                {
                    int key = -1;
                    for (int c = 0; c < mesh.Faces[f].Length && key < 0; c++) key = chartOf[first + c];
                    if (key < 0) continue;
                    var (right, up) = Basis(label);
                    Vector2[] coords = mesh.Faces[f]
                        .Select(i => new Vector2(Vector3.Dot(points[i], right), Vector3.Dot(points[i], up))).ToArray();
                    if (!charts.TryGetValue((key, label), out var entry))
                        charts[(key, label)] = entry = (new PaintChart { Face = label }, new List<(int, Vector2[])>());
                    entry.faces.Add((f, coords));
                }
                foreach (var (chart, faces) in charts.Values) Add(part, chart, faces, corners);
            }

            if (side.Count > 0)
            {
                string shape = part.Part.Shape;
                var chart = new PaintChart
                {
                    Face = "side",
                    WrapU = shape != "lathe" || part.Part.Angle >= 359.9f,
                    WrapV = shape == "torus" || (shape == "sweep" && part.Part.ClosedPath),
                };
                Add(part, chart, side, corners);
            }

            // A face is all its charts together: positions on it run 0..1 over that.
            foreach (var group in part.Charts.GroupBy(c => c.Face))
            {
                Vector2 min = group.Select(c => c.Min).Aggregate(Vector2.Min);
                Vector2 max = group.Select(c => c.Min + c.Size).Aggregate(Vector2.Max);
                foreach (PaintChart chart in group)
                {
                    chart.Offset = chart.Min - min;
                    chart.FaceSize = max - min;
                }
            }
        }

        private static readonly ConditionalWeakTable<MeshData, Dictionary<int, int[]>> Unwraps = new();

        // The chart of every corner, or -1.
        private static int[] Unwrapped(List<Vector3> positions, List<Vector3> normals, List<int> indices)
        {
            var source = new LightmapUnwrap.SourcePart
            {
                Positions = positions.ToArray(), Normals = normals.ToArray(), Indices = indices.ToArray(),
            };
            LightmapUnwrap.Part result = LightmapUnwrap.Build(new[] { source }).Parts[0];
            var chartOf = new int[positions.Count];
            Array.Fill(chartOf, -1);
            for (int i = 0; i < result.SourceVertex.Length; i++) chartOf[result.SourceVertex[i]] = result.Chart[i];
            return chartOf;
        }

        private static void Add(PartPaint part, PaintChart chart, List<(int face, Vector2[] coords)> faces,
            List<(PartPaint, int, PaintChart, Vector2[])> corners)
        {
            var min = new Vector2(float.MaxValue);
            var max = new Vector2(float.MinValue);
            foreach (var (_, coords) in faces)
                foreach (Vector2 p in coords)
                {
                    min = Vector2.Min(min, p);
                    max = Vector2.Max(max, p);
                }
            chart.Min = min;
            chart.Size = Vector2.Max(max - min, new Vector2(1e-4f));
            part.Charts.Add(chart);
            foreach (var (face, coords) in faces)
            {
                chart.Faces.Add(face);
                corners.Add((part, face, chart, coords));
            }
        }

        // Rows of charts, tallest first. False when they do not fit the largest texture.
        private bool Pack(int density)
        {
            int pad = Padding;
            var charts = Parts.SelectMany(p => p.Charts).ToList();
            long area = 0;
            int widest = 0;
            foreach (PaintChart chart in charts)
            {
                chart.Width = (int)Math.Clamp(Math.Round(chart.Size.X * density), 1, 100000);
                chart.Height = (int)Math.Clamp(Math.Round(chart.Size.Y * density), 1, 100000);
                area += (long)(chart.Width + 2 * pad) * (chart.Height + 2 * pad);
                widest = Math.Max(widest, chart.Width + 2 * pad);
            }
            if (widest > TextureSpec.MaxSize || area > (long)TextureSpec.MaxSize * TextureSpec.MaxSize) return false;

            var order = charts.Select((chart, index) => (chart, index))
                .OrderByDescending(c => c.chart.Height).ThenByDescending(c => c.chart.Width).ThenBy(c => c.index)
                .Select(c => c.chart).ToList();

            foreach (float grow in new[] { 1.1f, 1.4f, 2f, 100f })
            {
                int limit = (int)Math.Clamp(Math.Sqrt(area) * grow, widest, TextureSpec.MaxSize);
                int x = 0, y = 0, row = 0, used = 0;
                foreach (PaintChart chart in order)
                {
                    int w = chart.Width + 2 * pad, h = chart.Height + 2 * pad;
                    if (x + w > limit)
                    {
                        x = 0;
                        y += row;
                        row = 0;
                    }
                    chart.X = x + pad;
                    chart.Y = y + pad;
                    x += w;
                    row = Math.Max(row, h);
                    used = Math.Max(used, x);
                }
                if (y + row > TextureSpec.MaxSize) continue;
                Width = Math.Min(TextureSpec.MaxSize, (used + 3) / 4 * 4);
                Height = Math.Min(TextureSpec.MaxSize, (y + row + 3) / 4 * 4);
                return true;
            }
            return false;
        }
    }
}
