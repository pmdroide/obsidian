using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Vector3 = Microsoft.Xna.Framework.Vector3;

namespace Engine.Renderer.Helper
{
    // Painting on the preview: where the mouse is on a part's face, and strokes that show while they are drawn.
    public sealed partial class ModelPreviewRenderer
    {
        private PaintStroke _stroke;
        private Color[] _painted;
        private Vector2? _lastStroke;
        private bool _mirror;

        private void ResetPaint()
        {
            _stroke = null;
            _painted = null;
        }

        // The flat texture's place in the live frame.
        private (float scale, Vector2 origin) Flat(int width, int height)
        {
            PaintLayout layout = _build.Paint;
            float scale = Math.Min((width - 16f) / layout.Width, (height - 16f) / layout.Height);
            var origin = new Vector2((width - layout.Width * scale) / 2, (height - layout.Height * scale) / 2);
            return (scale, origin);
        }

        // The mesh's edges in texture pixels. A cut is an edge only one face of its part has: there the paint stops
        // and goes on somewhere else in the picture.
        private (ModelBuildResult build, List<(Vector2 from, Vector2 to, bool cut)> edges) _flatEdges;

        private List<(Vector2 from, Vector2 to, bool cut)> FlatEdges()
        {
            if (_flatEdges.build == _build) return _flatEdges.edges;
            var all = new List<(Vector2, Vector2, bool)>();
            var size = new Vector2(_build.Paint.Width, _build.Paint.Height);
            foreach (PartPaint part in _build.Paint.Parts)
            {
                var seen = new Dictionary<(int, int, int, int), (Vector2 from, Vector2 to, int faces)>();
                foreach (Vector2[] face in part.Mesh.Uvs)
                {
                    if (face == null) continue;
                    for (int i = 0; i < face.Length; i++)
                    {
                        Vector2 a = face[i] * size, b = face[(i + 1) % face.Length] * size;
                        if (Vector2.DistanceSquared(a, b) < 1e-4f) continue;
                        // The same edge whichever way round a face has it.
                        var p = ((int)MathF.Round(a.X * 8), (int)MathF.Round(a.Y * 8));
                        var q = ((int)MathF.Round(b.X * 8), (int)MathF.Round(b.Y * 8));
                        var key = p.CompareTo(q) <= 0 ? (p.Item1, p.Item2, q.Item1, q.Item2) : (q.Item1, q.Item2, p.Item1, p.Item2);
                        seen[key] = seen.TryGetValue(key, out var found) ? (found.from, found.to, found.faces + 1) : (a, b, 1);
                    }
                }
                all.AddRange(seen.Values.Select(e => (e.from, e.to, e.faces == 1)));
            }
            // Cuts last, so they are drawn over the grid.
            _flatEdges = (_build, all.OrderBy(e => e.Item3).ToList());
            return _flatEdges.edges;
        }

        private static void Line(Color[] pixels, int width, int height, Vector2 from, Vector2 to, Color color, float alpha)
        {
            int steps = Math.Max(1, (int)MathF.Ceiling(MathF.Max(MathF.Abs(to.X - from.X), MathF.Abs(to.Y - from.Y))));
            for (int i = 0; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
                // A cut on the picture's far edge would land one past it.
                int x = Math.Min((int)p.X, width - 1), y = Math.Min((int)p.Y, height - 1);
                if (x >= 0 && y >= 0) pixels[y * width + x] = Color.Lerp(pixels[y * width + x], color, alpha);
            }
        }

        private Color[] FlatFrame(int width, int height)
        {
            var (scale, origin) = Flat(width, height);
            PaintLayout layout = _build.Paint;
            Color[] source = _painted ?? _build.Textures().Base;
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int u = (int)MathF.Floor((x - origin.X) / scale), v = (int)MathF.Floor((y - origin.Y) / scale);
                    bool inside = u >= 0 && v >= 0 && u < layout.Width && v < layout.Height;
                    pixels[y * width + x] = inside ? source[v * layout.Width + u] : new Color(24, 26, 32);
                }
            // Grid: where the faces are and where the model is cut open. Behind the names.
            if (_options.Grid)
                foreach (var (from, to, cut) in FlatEdges())
                    Line(pixels, width, height, origin + from * scale, origin + to * scale,
                        cut ? new Color(255, 190, 60) : Color.White, cut ? 0.9f : 0.3f);
            foreach (PartPaint part in layout.Parts)
                foreach (PaintChart chart in part.Charts)
                {
                    string name = part.Part.Name + " " + chart.Face;
                    int left = (int)(origin.X + chart.X * scale) + 2, top = (int)(origin.Y + chart.Y * scale) + 2;
                    if (BitmapText.Width(name, 1) < chart.Width * scale && chart.Height * scale > 12)
                        BitmapText.Draw(pixels, width, height, left, top, name, Color.White, 1);
                }
            return pixels;
        }

        /// <summary>The painted part, face and position (0..1 from the lower left) under a pixel of the live view.</summary>
        private bool TryHit(float x, float y, bool mirrored, out PartPaint part, out string face, out Vector2 at, out int texel)
        {
            part = null;
            face = null;
            at = default;
            texel = -1;
            PaintLayout layout = _build?.Paint;
            if (layout == null) return false;

            Vector2 pixel;
            if (_options.FlatTexture)
            {
                var (scale, origin) = Flat(Width(_options), Height(_options));
                pixel = (new Vector2(x, y) - origin) / scale;
            }
            else
            {
                Matrix inverse = Matrix.Invert(GetViewProjection());
                Vector3 Unproject(float z)
                {
                    var v = Vector4.Transform(new Vector4(x / Width(_options) * 2 - 1, 1 - y / Height(_options) * 2, z, 1), inverse);
                    return new Vector3(v.X, v.Y, v.Z) / v.W;
                }
                Vector3 origin = Unproject(0), direction = Vector3.Normalize(Unproject(1) - origin);
                if (mirrored)
                {
                    origin.X = -origin.X;
                    direction.X = -direction.X;
                }
                var ray = new Ray(origin, direction);

                GenMesh hit = null;
                int triangle = 0;
                float nearest = float.MaxValue;
                foreach (GenMesh mesh in _build.Meshes)
                    for (int t = 0; t < mesh.Indices.Length; t += 3)
                        if (Intersect(ray, mesh.Positions[mesh.Indices[t]], mesh.Positions[mesh.Indices[t + 1]],
                                mesh.Positions[mesh.Indices[t + 2]], out float distance) && distance < nearest)
                            (nearest, hit, triangle) = (distance, mesh, t);
                if (hit is not { Painted: true }) return false;

                Vector3 point = ray.Position + ray.Direction * nearest;
                Vector3 a = hit.Positions[hit.Indices[triangle]], b = hit.Positions[hit.Indices[triangle + 1]],
                    c = hit.Positions[hit.Indices[triangle + 2]];
                Vector3 normal = Vector3.Cross(b - a, c - a);
                float area = normal.LengthSquared();
                float u1 = Vector3.Dot(Vector3.Cross(point - a, c - a), normal) / area;
                float u2 = Vector3.Dot(Vector3.Cross(b - a, point - a), normal) / area;
                Vector2 uv0 = hit.Uvs[hit.Indices[triangle]];
                Vector2 uv = uv0 + (hit.Uvs[hit.Indices[triangle + 1]] - uv0) * u1 + (hit.Uvs[hit.Indices[triangle + 2]] - uv0) * u2;
                pixel = uv * new Vector2(layout.Width, layout.Height);
            }

            foreach (PartPaint candidate in layout.Parts)
                foreach (PaintChart chart in candidate.Charts)
                {
                    if (pixel.X < chart.X - 0.01f || pixel.Y < chart.Y - 0.01f ||
                        pixel.X > chart.X + chart.Width + 0.01f || pixel.Y > chart.Y + chart.Height + 0.01f) continue;
                    part = candidate;
                    face = chart.Face;
                    var local = new Vector2((pixel.X - chart.X) / chart.Width, 1 - (pixel.Y - chart.Y) / chart.Height);
                    at = Vector2.Clamp((chart.Offset + local * chart.Size) / chart.FaceSize, Vector2.Zero, Vector2.One);
                    texel = Math.Clamp((int)pixel.Y, 0, layout.Height - 1) * layout.Width +
                            Math.Clamp((int)pixel.X, 0, layout.Width - 1);
                    return true;
                }
            return false;
        }

        /// <summary>The colour of the texture under a pixel of the live view, or null.</summary>
        public Color? PickColor(float x, float y)
        {
            lock (_sync)
                return TryHit(x, y, false, out _, out _, out _, out int texel) ? _build.Textures().Base[texel] : null;
        }

        public void BeginStroke(PaintStrokeSettings settings)
        {
            lock (_sync)
            {
                if (_build?.Paint == null) return;
                _stroke = new PaintStroke(_build, settings);
                _painted = (Color[])_build.Textures(settings.Folders).Base.Clone();
                _lastStroke = null;
                _mirror = settings.Mirror && !_options.FlatTexture;
            }
        }

        /// <summary>The mouse moved to a pixel of the live view; the gap since the last one is filled.</summary>
        public void StrokeTo(float x, float y)
        {
            lock (_sync)
            {
                if (_stroke == null) return;
                var to = new Vector2(x, y);
                Vector2 from = _lastStroke ?? to;
                _lastStroke = to;
                int steps = Math.Min(64, (int)(Vector2.Distance(from, to) / 3) + 1);
                for (int i = 1; i <= steps; i++)
                {
                    Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
                    if (TryHit(p.X, p.Y, false, out PartPaint part, out string face, out Vector2 at, out _))
                        _stroke.Hit(part, face, at);
                    // The mirror image is its own line, so it does not zigzag between the two sides.
                    if (_mirror && TryHit(p.X, p.Y, true, out PartPaint other, out string side, out Vector2 where, out _))
                        _stroke.Hit(other, side, where, 1);
                }

                var changes = _stroke.TakeChanges();
                if (changes.Count == 0) return;
                foreach (var (index, color) in changes) _painted[index] = color;
                Upload(changes.Keys);
                _dirty = true;
            }
        }

        public PaintStrokeResult EndStroke()
        {
            lock (_sync)
            {
                PaintStrokeResult result = _stroke?.Finish();
                _stroke = null;
                // Nothing to keep: put the texture back as it was.
                if (result == null && _painted != null)
                {
                    _painted = null;
                    GeneratedModelFactory.PaintTexture(_model)?.SetData(_build.Textures().Base);
                    _dirty = true;
                }
                return result;
            }
        }

        // Only the rows that changed.
        private void Upload(IEnumerable<int> changed)
        {
            Texture2D texture = GeneratedModelFactory.PaintTexture(_model);
            if (texture == null || texture.Width != _build.Paint.Width) return;
            int width = texture.Width, first = changed.Min() / width, last = changed.Max() / width;
            texture.SetData(0, new Rectangle(0, first, width, last - first + 1), _painted, first * width, (last - first + 1) * width);
        }
    }
}
