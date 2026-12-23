using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>Pick takes a colour and paints nothing.</summary>
    public enum PaintTool { Brush, Eraser, Fill, Line, Pick }

    public sealed record PaintStrokeSettings
    {
        public PaintTool Tool { get; init; }
        public Color Color { get; init; } = Color.Black;
        public float Opacity { get; init; } = 1;
        /// <summary>Metres across; in the pixel style, whole pixels across.</summary>
        public float Size { get; init; } = 0.05f;
        public float Hardness { get; init; } = 0.8f;
        /// <summary>Also paint the left/right mirror image.</summary>
        public bool Mirror { get; init; }
        /// <summary>Into the material's layers, so every part that uses it gets the stroke.</summary>
        public bool WholeMaterial { get; init; }
        /// <summary>The brush layer to paint into; else the topmost one of the target, else a new one.</summary>
        public string LayerId { get; init; }
        /// <summary>Where the files of brush layers may be, and where new ones are written.</summary>
        public IReadOnlyList<string> Folders { get; init; } = Array.Empty<string>();
        public string SaveFolder { get; init; }
    }

    /// <param name="Target">A part name, or material:&lt;name&gt;.</param>
    /// <param name="LayerId">The layer painted into, or null when a new one is needed.</param>
    /// <param name="Files">Every face file the layer has after the stroke.</param>
    public sealed record PaintStrokeResult(string Target, string LayerId, IReadOnlyDictionary<string, string> Files);

    /// <summary>
    /// One stroke of the brush, from press to release: it paints a picture per face and reports which texture pixels
    /// changed so the preview can follow the mouse without baking. Pure CPU.
    /// </summary>
    public sealed class PaintStroke
    {
        private sealed class Face
        {
            public int Width, Height;
            public Color[] Original, Pixels;
            public float[] Mask;
            // Where the stroke and its mirror image last were.
            public readonly Vector2?[] Last = new Vector2?[2];
        }

        private readonly PaintStrokeSettings _settings;
        private readonly ModelBuildResult _build;
        private readonly PaintImages _images;
        private readonly Color[] _underlay;
        private readonly float[] _mask;
        private readonly Dictionary<string, Face> _faces = new Dictionary<string, Face>();
        private PartPaint _part;
        private PaintLayer _layer;

        /// <summary>Texture pixels changed since the last call of <see cref="TakeChanges"/>.</summary>
        private readonly Dictionary<int, Color> _changes = new Dictionary<int, Color>();

        public PaintStroke(ModelBuildResult build, PaintStrokeSettings settings)
        {
            _build = build;
            _settings = settings;
            _images = build.Textures(settings.Folders);
            _mask = new float[_images.Width * _images.Height];
            // What shows where the eraser takes the brush layer away.
            if (settings.Tool == PaintTool.Eraser)
            {
                var hidden = build.Paint.Parts.SelectMany(p => p.Layers).Where(l => l.Kind == PaintKind.Brush && !l.Hidden).ToList();
                hidden.ForEach(l => l.Hidden = true);
                _underlay = ModelPainter.Bake(build.Spec, build.Paint).Base;
                hidden.ForEach(l => l.Hidden = false);
            }
        }

        private bool Pixel => _build.Paint.Texture.Pixel;
        private int Density => _build.Paint.Density;

        public Dictionary<int, Color> TakeChanges()
        {
            var changes = new Dictionary<int, Color>(_changes);
            _changes.Clear();
            return changes;
        }

        /// <summary>The next hit of the stroke: a painted part, its face and the position on it (0..1, from lower left).</summary>
        public void Hit(PartPaint part, string face, Vector2 at, int side = 0)
        {
            if (part == null) return;
            if (_part == null)
            {
                _part = part;
                List<PaintLayer> own = Shared(part) ? part.Material.Paint : part.Part.Paint;
                _layer = own.LastOrDefault(l => l.Kind == PaintKind.Brush && l.Id == _settings.LayerId)
                         ?? own.LastOrDefault(l => l.Kind == PaintKind.Brush);
            }
            // A stroke stays on the part it started on (or on its material).
            else if (part != _part && !(Shared(_part) && part.Part.Material == _part.Part.Material)) return;

            PaintChart chart = part.Charts.FirstOrDefault(c => c.Face == face);
            if (chart == null) return;
            Vector2 metres = at * chart.FaceSize;
            Face picture = Picture(chart);
            Vector2 from = picture.Last[side] ?? metres;
            // A jump over the face (round a corner and back) is not a line.
            if (Vector2.Distance(from, metres) > Math.Max(Radius * 6, 0.15f) && _settings.Tool != PaintTool.Line) from = metres;
            picture.Last[side] = metres;
            Dab(part, chart, picture, from, metres);
        }

        private bool Shared(PartPaint part) =>
            _settings.WholeMaterial && _build.Spec.Materials.ContainsKey(part.Part.Material);

        private float Radius => Pixel ? Math.Max(1, MathF.Round(_settings.Size)) * 0.5f / Density : _settings.Size * 0.5f;

        private float Alpha(Vector2 p, Vector2 a, Vector2 b)
        {
            if (_settings.Tool == PaintTool.Fill) return 1;
            Vector2 along = b - a;
            float t = Math.Clamp(Vector2.Dot(p - a, along) / Math.Max(along.LengthSquared(), 1e-9f), 0, 1);
            float distance = Vector2.Distance(p, a + along * t), radius = Radius;
            if (Pixel)
            {
                // Square, so a 1 pixel brush is exactly one pixel.
                Vector2 offset = p - (a + along * t);
                return Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) < radius ? 1 : 0;
            }
            return Math.Clamp((radius - distance) / Math.Max(radius * (1 - _settings.Hardness), 1f / Density) + 0.5f, 0, 1);
        }

        private Face Picture(PaintChart chart)
        {
            if (_faces.TryGetValue(chart.Face, out Face face)) return face;
            int width = Math.Clamp((int)Math.Round(chart.FaceSize.X * Density), 1, 2048);
            int height = Math.Clamp((int)Math.Round(chart.FaceSize.Y * Density), 1, 2048);
            face = new Face { Width = width, Height = height, Original = new Color[width * height], Mask = new float[width * height] };
            if (_layer != null && _layer.Files.TryGetValue(chart.Face, out string file) &&
                PaintFiles.Loader(_settings.Folders)(file) is { } old)
            {
                // Pixels keep their place from the lower left; smooth pictures stretch with the face.
                for (int y = 0; y < height; y++)
                    for (int x = 0; x < width; x++)
                    {
                        int sx = Pixel ? x : x * old.Width / width;
                        int sy = Pixel ? old.Height - height + y : y * old.Height / height;
                        if (sx >= 0 && sy >= 0 && sx < old.Width && sy < old.Height)
                            face.Original[y * width + x] = old.Pixels[sy * old.Width + sx];
                    }
            }
            face.Pixels = (Color[])face.Original.Clone();
            _faces[chart.Face] = face;
            return face;
        }

        // Paints the segment into the face picture and into the preview's texture pixels.
        private void Dab(PartPaint part, PaintChart first, Face picture, Vector2 a, Vector2 b)
        {
            bool erase = _settings.Tool == PaintTool.Eraser;
            float opacity = Math.Clamp(_settings.Opacity, 0, 1);
            float reach = _settings.Tool == PaintTool.Fill ? 1e6f : Radius + 2f / Density;
            Vector2 min = Vector2.Min(a, b) - new Vector2(reach), max = Vector2.Max(a, b) + new Vector2(reach);
            Vector2 size = first.FaceSize;

            // Face pictures have their first row at the top.
            int x0 = Math.Max(0, (int)Math.Floor(min.X / size.X * picture.Width));
            int x1 = (int)Math.Min(picture.Width - 1, Math.Ceiling(max.X / size.X * picture.Width));
            int y0 = Math.Max(0, (int)Math.Floor((1 - max.Y / size.Y) * picture.Height));
            int y1 = (int)Math.Min(picture.Height - 1, Math.Ceiling((1 - min.Y / size.Y) * picture.Height));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new Vector2((x + 0.5f) / picture.Width * size.X, (1 - (y + 0.5f) / picture.Height) * size.Y);
                    int i = y * picture.Width + x;
                    float alpha = Alpha(p, a, b) * opacity;
                    if (alpha <= picture.Mask[i]) continue;
                    picture.Mask[i] = alpha;
                    picture.Pixels[i] = erase ? Erase(picture.Original[i], alpha) : Over(picture.Original[i], _settings.Color, alpha);
                }

            foreach (PaintChart chart in part.Charts.Where(c => c.Face == first.Face))
            {
                int left = Math.Max(0, (int)Math.Floor((min.X - chart.Offset.X) / chart.Size.X * chart.Width));
                int right = (int)Math.Min(chart.Width - 1, Math.Ceiling((max.X - chart.Offset.X) / chart.Size.X * chart.Width));
                int top = Math.Max(0, (int)Math.Floor((1 - (max.Y - chart.Offset.Y) / chart.Size.Y) * chart.Height));
                int bottom = (int)Math.Min(chart.Height - 1, Math.Ceiling((1 - (min.Y - chart.Offset.Y) / chart.Size.Y) * chart.Height));
                for (int y = top; y <= bottom; y++)
                    for (int x = left; x <= right; x++)
                    {
                        var p = new Vector2(chart.Offset.X + (x + 0.5f) / chart.Width * chart.Size.X,
                            chart.Offset.Y + (chart.Height - y - 0.5f) / chart.Height * chart.Size.Y);
                        int at = (chart.Y + y) * _images.Width + chart.X + x;
                        float alpha = Alpha(p, a, b) * opacity;
                        if (alpha <= _mask[at]) continue;
                        _mask[at] = alpha;
                        _changes[at] = Color.Lerp(_images.Base[at], erase ? _underlay[at] : _settings.Color, alpha);
                    }
            }
        }

        private static Color Over(Color under, Color color, float alpha)
        {
            float below = under.A / 255f * (1 - alpha), total = alpha + below;
            if (total <= 0) return default;
            byte Mix(byte top, byte bottom) => (byte)((top * alpha + bottom * below) / total + 0.5f);
            return new Color(Mix(color.R, under.R), Mix(color.G, under.G), Mix(color.B, under.B), (byte)(total * 255 + 0.5f));
        }

        private static Color Erase(Color under, float alpha) =>
            new Color(under.R, under.G, under.B, (byte)(under.A * (1 - alpha) + 0.5f));

        /// <summary>Writes the painted faces and says what the spec has to point at, or null when nothing changed.</summary>
        public PaintStrokeResult Finish()
        {
            if (_part == null || _settings.SaveFolder == null) return null;
            var files = new Dictionary<string, string>(_layer?.Files ?? new Dictionary<string, string>());
            bool changed = false;
            foreach (var (name, face) in _faces)
            {
                if (face.Pixels.AsSpan().SequenceEqual(face.Original)) continue;
                files[name] = PaintFiles.Save(_settings.SaveFolder, new PaintImage(face.Width, face.Height, face.Pixels));
                changed = true;
            }
            if (!changed) return null;
            string target = Shared(_part) ? "material:" + _part.Part.Material : _part.Part.Name;
            return new PaintStrokeResult(target, _layer?.Id, files);
        }
    }
}
