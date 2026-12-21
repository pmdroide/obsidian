using System.Collections.Concurrent;
using System.Text;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>Straight (not premultiplied) pixels, the first row at the top.</summary>
    public sealed record PaintImage(int Width, int Height, Color[] Pixels);

    /// <summary>A baked texture set: base colour, and roughness and metallic as grey.</summary>
    public sealed record PaintImages(int Width, int Height, Color[] Base, Color[] Roughness, Color[] Metallic);

    /// <summary>
    /// Turns paint layers into pixels. Pure CPU, rows in parallel, so it may run on any thread. The layer kinds and
    /// their numbers follow Docs/Research/ModelGen/examples/paint_prototype.py.
    /// </summary>
    public static class ModelPainter
    {
        private sealed record Baked(Color[] Base, Color[] Roughness, Color[] Metallic);

        // Charts already painted, so an edit repaints only what it touched.
        private static readonly ConcurrentDictionary<string, Baked> Cache = new ConcurrentDictionary<string, Baked>();
        private const long CacheLimit = 12_000_000;
        private static long _cached;

        private static readonly float[] Bayer = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        /// <param name="brush">Loads a brush layer's image by file name, or null when it is missing.</param>
        public static PaintImages Bake(ModelSpec spec, PaintLayout layout, Func<string, PaintImage> brush = null)
        {
            int count = layout.Width * layout.Height, pad = layout.Padding;
            var images = new PaintImages(layout.Width, layout.Height, new Color[count], new Color[count], new Color[count]);
            Array.Fill(images.Base, new Color(128, 128, 128));
            Array.Fill(images.Roughness, new Color(153, 153, 153));
            Array.Fill(images.Metallic, Color.Black);

            foreach (PartPaint part in layout.Parts)
                foreach (PaintChart chart in part.Charts)
                {
                    Baked baked = Chart(layout, part, chart, brush);
                    // The padding repeats the border, so smaller mip levels do not pick up a neighbour.
                    for (int y = -pad; y < chart.Height + pad; y++)
                    {
                        int row = chart.Y + y;
                        if (row < 0 || row >= layout.Height) continue;
                        int from = Math.Clamp(y, 0, chart.Height - 1) * chart.Width;
                        for (int x = -pad; x < chart.Width + pad; x++)
                        {
                            int column = chart.X + x;
                            if (column < 0 || column >= layout.Width) continue;
                            int source = from + Math.Clamp(x, 0, chart.Width - 1);
                            int target = row * layout.Width + column;
                            images.Base[target] = baked.Base[source];
                            images.Roughness[target] = baked.Roughness[source];
                            images.Metallic[target] = baked.Metallic[source];
                        }
                    }
                }
            return images;
        }

        private static Baked Chart(PaintLayout layout, PartPaint part, PaintChart chart, Func<string, PaintImage> brush)
        {
            TextureSpec texture = layout.Texture;
            var key = new StringBuilder();
            key.Append(texture.Pixel).Append(layout.Density).Append('/').Append(texture.Seed).Append('/').Append(texture.Dither);
            foreach (Color c in texture.Palette) key.Append(c.PackedValue).Append(',');
            key.Append(part.Material.Color.PackedValue).Append(',').Append(part.Material.Roughness).Append(',')
                .Append(part.Material.Metallic).Append(chart.Face).Append(chart.Offset).Append(chart.Size)
                .Append(chart.FaceSize).Append(chart.Width).Append('x').Append(chart.Height)
                .Append(chart.WrapU).Append(chart.WrapV);
            foreach (PaintLayer layer in part.Layers) layer.Sign(key);
            string signature = key.ToString();
            if (Cache.TryGetValue(signature, out Baked done)) return done;

            Baked baked = Paint(layout, part, chart, brush);
            if (Interlocked.Add(ref _cached, chart.Width * chart.Height) > CacheLimit)
            {
                Cache.Clear();
                Interlocked.Exchange(ref _cached, chart.Width * chart.Height);
            }
            Cache[signature] = baked;
            return baked;
        }

        private static Baked Paint(PaintLayout layout, PartPaint part, PaintChart chart, Func<string, PaintImage> brush)
        {
            TextureSpec texture = layout.Texture;
            bool pixel = texture.Pixel;
            int density = layout.Density, w = chart.Width, h = chart.Height;
            float width = chart.FaceSize.X, height = chart.FaceSize.Y;
            // The face's own pixel grid, for pixel art and dither.
            int columns = (int)Math.Max(1, Math.Round(width * density)), rows = (int)Math.Max(1, Math.Round(height * density));

            var layers = part.Layers.Where(l => !l.Hidden && (l.Face == "all" || l.Face == chart.Face)).ToList();
            var seeds = layers.Select(l => PaintFiles.Crc(Encoding.UTF8.GetBytes(texture.Seed + "/" + l.Id + "/" + chart.Face))).ToArray();
            var pictures = layers.Select(l => l.Kind == PaintKind.Brush && brush != null &&
                l.Files.TryGetValue(chart.Face, out string file) ? brush(file) : null).ToArray();
            Vector3[] palette = pixel ? texture.Palette.Select(c => c.ToVector3()).ToArray() : Array.Empty<Vector3>();

            var baked = new Baked(new Color[w * h], new Color[w * h], new Color[w * h]);
            Parallel.For(0, h, j =>
            {
                float y = chart.Offset.Y + (h - j - 0.5f) / h * chart.Size.Y;
                for (int i = 0; i < w; i++)
                {
                    float x = chart.Offset.X + (i + 0.5f) / w * chart.Size.X;
                    int column = Math.Clamp((int)(x / width * columns), 0, columns - 1);
                    int row = Math.Clamp((int)((1 - y / height) * rows), 0, rows - 1);

                    Vector3 color = part.Material.Color.ToVector3();
                    float roughness = part.Material.Roughness, metallic = part.Material.Metallic;

                    for (int n = 0; n < layers.Count; n++)
                    {
                        PaintLayer layer = layers[n];
                        if (layer.HasRect && (x < layer.Rect.X * width || x > layer.Rect.Z * width ||
                                              y < layer.Rect.Y * height || y > layer.Rect.W * height)) continue;
                        float alpha = 1;
                        Vector3 paint = default;
                        bool own = false;
                        switch (layer.Kind)
                        {
                            case PaintKind.Gradient:
                            {
                                float t = layer.Right
                                    ? (x / width - layer.Rect.X) / (layer.Rect.Z - layer.Rect.X)
                                    : (y / height - layer.Rect.Y) / (layer.Rect.W - layer.Rect.Y);
                                t = Math.Clamp(t, 0, 1);
                                paint = Vector3.Lerp(layer.From.ToVector3(), layer.To.ToVector3(), t);
                                alpha = MathHelper.Lerp(layer.From.A / 255f, layer.To.A / 255f, t);
                                own = true;
                                break;
                            }
                            case PaintKind.Stripes:
                            {
                                float across = layer.AlongY ? x : y;
                                int index = (int)MathF.Floor(across / layer.Width);
                                int count = layer.Colors.Count;
                                paint = across - index * layer.Width < layer.Gap
                                    ? layer.GapColor.ToVector3() : layer.Colors[(index % count + count) % count].ToVector3();
                                own = true;
                                break;
                            }
                            case PaintKind.Noise:
                            {
                                float noise = Fractal(x / (layer.Scale * layer.Stretch.X), y / (layer.Scale * layer.Stretch.Y),
                                    seeds[n], pixel ? 1 : 4);
                                float threshold = layer.Threshold ?? 0.5f;
                                alpha = pixel ? (noise > threshold ? 1 : 0)
                                    : Math.Clamp((noise - threshold) / 0.12f + (layer.Threshold == null ? 0.5f : 0), 0, 1);
                                break;
                            }
                            case PaintKind.Edges:
                            {
                                float distance = float.MaxValue;
                                if (!chart.WrapU) distance = Math.Min(x, width - x);
                                if (!chart.WrapV) distance = Math.Min(distance, Math.Min(y, height - y));
                                if (pixel) alpha = distance < layer.Width ? 1 : 0;
                                else if (distance > layer.Width * 1.3f) alpha = 0;
                                else
                                {
                                    float noise = Fractal(x / 0.03f, y / 0.03f, seeds[n], 4);
                                    alpha = Math.Clamp(1.3f - distance / layer.Width - layer.Breakup * noise * 1.6f, 0, 1);
                                }
                                break;
                            }
                            case PaintKind.Stroke:
                            {
                                float distance = Distance(layer.Points, new Vector2(x, y), chart.FaceSize);
                                float radius = layer.Size * 0.5f;
                                alpha = pixel ? (distance < radius ? 1 : 0)
                                    : Math.Clamp((radius - distance) /
                                        Math.Max(radius * (1 - layer.Hardness), 1f / density) + 0.5f, 0, 1);
                                break;
                            }
                            case PaintKind.Pixels:
                            {
                                alpha = 0;
                                int left = (int)Math.Round(layer.At.X * columns - layer.Rows[0].Length / 2.0);
                                int top = (int)Math.Round((1 - layer.At.Y) * rows - layer.Rows.Count / 2.0);
                                int u = column - left, v = row - top;
                                if (v >= 0 && v < layer.Rows.Count && u >= 0 && u < layer.Rows[v].Length &&
                                    layer.Ink.TryGetValue(layer.Rows[v][u], out Color ink))
                                {
                                    alpha = 1;
                                    paint = ink.ToVector3();
                                }
                                own = true;
                                break;
                            }
                            case PaintKind.Brush:
                            {
                                alpha = 0;
                                PaintImage picture = pictures[n];
                                if (picture != null && pixel)
                                {
                                    // Pixel art keeps its pixels from the lower left when the face changes size.
                                    int v = picture.Height - rows + row;
                                    if (column < picture.Width && v >= 0 && v < picture.Height)
                                    {
                                        Color texel = picture.Pixels[v * picture.Width + column];
                                        if (texel.A >= 128) (paint, alpha) = (texel.ToVector3(), 1);
                                    }
                                }
                                else if (picture != null) (paint, alpha) = Sample(picture, x / width, 1 - y / height);
                                own = true;
                                break;
                            }
                        }
                        alpha *= layer.Opacity;
                        if (alpha <= 0) continue;
                        if (!own) paint = layer.Color.ToVector3();
                        color = Vector3.Lerp(color, paint, alpha);
                        if (layer.Roughness is float r) roughness = MathHelper.Lerp(roughness, r, alpha);
                        if (layer.Metallic is float m) metallic = MathHelper.Lerp(metallic, m, alpha);
                    }

                    if (palette.Length > 0)
                    {
                        float shift = (Bayer[(row & 3) * 4 + (column & 3)] / 16 - 0.47f) * texture.Dither * 0.2f;
                        Vector3 wanted = color + new Vector3(shift);
                        int nearest = 0;
                        float best = float.MaxValue;
                        for (int p = 0; p < palette.Length; p++)
                        {
                            float distance = Vector3.DistanceSquared(wanted, palette[p]);
                            if (distance < best) (best, nearest) = (distance, p);
                        }
                        color = palette[nearest];
                    }

                    int at = j * w + i;
                    byte red = Byte(color.X), green = Byte(color.Y), blue = Byte(color.Z);
                    // The content build keys this exact magenta out.
                    if (red == 255 && green == 0 && blue == 255) green = 1;
                    baked.Base[at] = new Color(red, green, blue, (byte)255);
                    byte rough = Byte(roughness), metal = Byte(metallic);
                    baked.Roughness[at] = new Color(rough, rough, rough, (byte)255);
                    baked.Metallic[at] = new Color(metal, metal, metal, (byte)255);
                }
            });
            return baked;
        }

        private static byte Byte(float value) => (byte)(Math.Clamp(value, 0, 1) * 255 + 0.5f);

        private static float Distance(List<Vector2> points, Vector2 p, Vector2 size)
        {
            float best = Vector2.Distance(p, points[0] * size);
            for (int i = 0; i + 1 < points.Count; i++)
            {
                Vector2 a = points[i] * size, along = points[i + 1] * size - a;
                float t = Math.Clamp(Vector2.Dot(p - a, along) / Math.Max(along.LengthSquared(), 1e-9f), 0, 1);
                best = Math.Min(best, Vector2.Distance(p, a + along * t));
            }
            return best;
        }

        // u and v run 0..1 over the face, v downwards. Colours are weighted by alpha so clear pixels do not tint.
        private static (Vector3 color, float alpha) Sample(PaintImage image, float u, float v)
        {
            Color At(int x, int y) =>
                image.Pixels[Math.Clamp(y, 0, image.Height - 1) * image.Width + Math.Clamp(x, 0, image.Width - 1)];
            float fx = u * image.Width - 0.5f, fy = v * image.Height - 0.5f;
            int left = (int)MathF.Floor(fx), top = (int)MathF.Floor(fy);
            float a = fx - left, b = fy - top;
            Vector3 color = Vector3.Zero;
            float alpha = 0;
            void Add(int x, int y, float weight)
            {
                Color c = At(x, y);
                float part = weight * c.A / 255f;
                color += c.ToVector3() * part;
                alpha += part;
            }
            Add(left, top, (1 - a) * (1 - b));
            Add(left + 1, top, a * (1 - b));
            Add(left, top + 1, (1 - a) * b);
            Add(left + 1, top + 1, a * b);
            return (alpha > 0 ? color / alpha : color, alpha);
        }

        private static float Lattice(int i, int j, uint seed)
        {
            unchecked
            {
                uint h = (uint)i * 374761393u + (uint)j * 668265263u + seed * 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
            }
        }

        private static float Noise(float x, float y, uint seed)
        {
            float fi = MathF.Floor(x), fj = MathF.Floor(y);
            int i = (int)fi, j = (int)fj;
            float a = x - fi, b = y - fj;
            a = a * a * (3 - 2 * a);
            b = b * b * (3 - 2 * b);
            float low = MathHelper.Lerp(Lattice(i, j, seed), Lattice(i + 1, j, seed), a);
            float high = MathHelper.Lerp(Lattice(i, j + 1, seed), Lattice(i + 1, j + 1, seed), a);
            return MathHelper.Lerp(low, high, b);
        }

        private static float Fractal(float x, float y, uint seed, int octaves)
        {
            float total = 0, weight = 0, amount = 1;
            for (int o = 0; o < octaves; o++)
            {
                total += Noise(x * (1 << o), y * (1 << o), unchecked(seed + (uint)o)) * amount;
                weight += amount;
                amount *= 0.5f;
            }
            return total / weight;
        }

        /// <summary>
        /// Pixel textures are saved larger, each pixel a block, because every sampler in the engine filters: at least
        /// 1024 on the long side. Other textures are returned as they are.
        /// </summary>
        public static PaintImage Enlarge(int width, int height, Color[] pixels, bool pixel)
        {
            int longest = Math.Max(width, height);
            int factor = pixel ? Math.Max(1, Math.Min((1024 + longest - 1) / longest, TextureSpec.MaxSize / longest)) : 1;
            if (factor == 1) return new PaintImage(width, height, pixels);
            int w = width * factor, h = height * factor;
            var result = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    result[y * w + x] = pixels[y / factor * width + x / factor];
            return new PaintImage(w, h, result);
        }
    }
}
