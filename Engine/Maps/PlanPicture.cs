using System.Globalization;
using System.IO.Compression;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>
    /// A labelled top view of one level as a PNG, drawn on the CPU from <see cref="MapPlan"/>: it needs no window or
    /// graphics device, so an assistant can ask for one without disturbing the viewport. North (+Y) is up.
    /// </summary>
    public sealed class PlanPicture
    {
        private static readonly Color Back = new(21, 23, 27), Grid = new(42, 47, 56), Axis = new(75, 86, 102),
            WallFill = new(201, 204, 212), BelowFill = new(58, 63, 73), FloorFill = new(42, 47, 56),
            WaterFill = new(40, 100, 140), PathFill = new(85, 80, 85), PropFill = new(90, 130, 75), Text = new(215, 220, 230),
            Dim = new(140, 150, 165), ZoneFill = new(45, 80, 95), LightFill = new(255, 226, 122), SpawnFill = new(224, 108, 90),
            Glass = new(111, 195, 232), DoorFill = new(217, 154, 85), StairLine = new(143, 178, 255), Contour = new(70, 100, 65);

        private readonly int _width, _height;
        private readonly Color[] _pixels;
        private float _scale;
        private Vector2 _min;

        private PlanPicture(int width, int height)
        {
            _width = width;
            _height = height;
            _pixels = new Color[width * height];
        }

        /// <summary>What was built, without the ground under it: the area a picture shows by default.</summary>
        public static Vector4 Extent(MapBuildResult map)
        {
            IEnumerable<Vector2> Corners(IEnumerable<MapObject> objects) => objects.SelectMany(o => new[]
            {
                new Vector2(o.Bounds.Min.X, o.Bounds.Min.Y), new Vector2(o.Bounds.Max.X, o.Bounds.Max.Y),
            });
            var points = map.Walls.SelectMany(w => w.Footprint).Concat(Corners(map.Objects.Where(o => !o.Level && !o.Water)))
                .Concat(map.Spawns.Select(s => new Vector2(s.Position.X, s.Position.Y))).ToList();
            if (points.Count < 2) points = Corners(map.Objects).ToList();
            if (points.Count == 0) return new Vector4(-10, -10, 10, 10);
            return new Vector4(points.Min(p => p.X) - 1, points.Min(p => p.Y) - 1,
                points.Max(p => p.X) + 1, points.Max(p => p.Y) + 1);
        }

        /// <summary>The PNG of one level. <paramref name="rect"/> is x0, y0, x1, y1 in metres; <paramref name="size"/> the long side in pixels.</summary>
        /// <param name="frame">An outline drawn over the plan, such as <see cref="CameraFrame.Corners"/>.</param>
        public static byte[] Draw(MapBuildResult map, float level, Vector4 rect, int size, Vector2[] frame = null)
        {
            float w = Math.Max(rect.Z - rect.X, 2), h = Math.Max(rect.W - rect.Y, 2);
            float scale = size / Math.Max(w, h);
            var picture = new PlanPicture(Math.Max((int)MathF.Round(w * scale), 256), Math.Max((int)MathF.Round(h * scale), 256))
            {
                _scale = scale,
            };
            // Keep the asked area in the middle when the picture is padded to its smallest side.
            picture._min = new Vector2((rect.X + rect.Z) / 2 - picture._width / scale / 2,
                (rect.Y + rect.W) / 2 - picture._height / scale / 2);
            picture.Fill(Back);
            picture.DrawGrid();
            var labels = new List<(Vector2 at, string text, Color color, int priority)>();
            foreach (PlanShape shape in MapPlan.Build(map, level)) picture.DrawShape(shape, labels);
            picture.DrawLabels(labels);
            if (frame != null)
            {
                var corners = new Vector2[frame.Length];
                for (int i = 0; i < frame.Length; i++) corners[i] = picture.Screen(frame[i]);
                picture.Outline(corners, 2, LightFill, true);
            }
            picture.DrawCoordinates(level);
            return picture.Png();
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  CONTENT
        ////////////////////////////////////////////////////////////////////////////////

        private Vector2 Screen(Vector2 p) => new((p.X - _min.X) * _scale, _height - (p.Y - _min.Y) * _scale);

        private int Step => _scale < 8 ? 10 : _scale < 22 ? 5 : 1;

        private void DrawGrid()
        {
            for (float x = MathF.Floor(_min.X / Step) * Step; x <= _min.X + _width / _scale; x += Step)
                Line(new Vector2(Screen(new Vector2(x, 0)).X, 0), new Vector2(Screen(new Vector2(x, 0)).X, _height), 1,
                    x == 0 ? Axis : Grid);
            for (float y = MathF.Floor(_min.Y / Step) * Step; y <= _min.Y + _height / _scale; y += Step)
                Line(new Vector2(0, Screen(new Vector2(0, y)).Y), new Vector2(_width, Screen(new Vector2(0, y)).Y), 1,
                    y == 0 ? Axis : Grid);
        }

        // Drawn last, so nothing covers the numbers or the north arrow.
        private void DrawCoordinates(float level)
        {
            int every = Step * (_scale * Step < 30 ? 2 : 1);
            for (float x = MathF.Ceiling(_min.X / every) * every; x <= _min.X + _width / _scale; x += every)
                Write(new Vector2(Screen(new Vector2(x, 0)).X + 2, _height - 18), x.ToString("0", CultureInfo.InvariantCulture), Dim);
            for (float y = MathF.Ceiling(_min.Y / every) * every; y <= _min.Y + _height / _scale; y += every)
                Write(new Vector2(2, Screen(new Vector2(0, y)).Y - 18), y.ToString("0", CultureInfo.InvariantCulture), Dim);
            var tip = new Vector2(_width - 16, 8);
            Line(tip, tip + new Vector2(0, 26), 2, Text);
            Line(tip, tip + new Vector2(-6, 9), 2, Text);
            Line(tip, tip + new Vector2(6, 9), 2, Text);
            Write(tip + new Vector2(-3, 30), "N", Text);
            Write(new Vector2(4, 4), "LEVEL " + level.ToString("0.##", CultureInfo.InvariantCulture) + " M", Text);
        }

        private void DrawShape(PlanShape shape, List<(Vector2, string, Color, int)> labels)
        {
            Vector2[] points = shape.Points.Select(Screen).ToArray();
            Vector2 centre = points.Aggregate(Vector2.Zero, (a, b) => a + b) / points.Length;
            switch (shape.Kind)
            {
                case PlanKind.Terrain:
                    Outline(points, 1, Contour, points.Length > 2);
                    break;
                case PlanKind.Water: Polygon(points, WaterFill); labels.Add((centre, shape.NodeId, Text, 3)); break;
                case PlanKind.Path:
                    for (int i = 1; i < points.Length; i++) Line(points[i - 1], points[i], shape.Radius * 2 * _scale, PathFill);
                    labels.Add((points[0], shape.NodeId, Dim, 4));
                    break;
                case PlanKind.Floor: Polygon(points, FloorFill); break;
                case PlanKind.Room: labels.Add((centre, shape.Text ?? shape.NodeId, Text, 0)); break;
                case PlanKind.Zone: Outline(points, 1, ZoneFill, true); labels.Add((points[3], shape.NodeId, Glass, 3)); break;
                case PlanKind.Wall:
                    Polygon(points, shape.Below ? BelowFill : WallFill);
                    break;
                case PlanKind.Door:
                case PlanKind.Window:
                case PlanKind.Opening:
                    Line(points[0], points[1], shape.Radius * 2 * _scale + 2, Back);
                    Line(points[0], points[1], Math.Max(shape.Radius * _scale, 2),
                        shape.Kind == PlanKind.Window ? Glass : shape.Kind == PlanKind.Door ? DoorFill : Back);
                    labels.Add((centre, shape.NodeId, shape.Kind == PlanKind.Window ? Glass : DoorFill, 1));
                    break;
                case PlanKind.Stairs:
                {
                    Vector2 a = shape.Points[0], b = shape.Points[1];
                    Vector2 along = Vector2.Normalize(b - a), side = new Vector2(-along.Y, along.X) * shape.Radius;
                    Outline(new[] { Screen(a - side), Screen(b - side), Screen(b + side), Screen(a + side) }, 1, StairLine, true);
                    int steps = int.TryParse(shape.Text, out int n) && n > 0 ? n : 10;
                    for (int i = 1; i < steps; i++)
                    {
                        Vector2 p = Vector2.Lerp(a, b, i / (float)steps);
                        Line(Screen(p - side), Screen(p + side), 1, StairLine);
                    }
                    Line(points[0], points[1], 2, StairLine);
                    Disc(points[1], 4, StairLine);
                    labels.Add((centre, shape.NodeId + " UP", StairLine, 1));
                    break;
                }
                case PlanKind.Prop: Polygon(points, PropFill); labels.Add((centre, shape.NodeId, Text, 2)); break;
                case PlanKind.Light: Disc(points[0], 4, LightFill); labels.Add((points[0] + new Vector2(0, 10), shape.NodeId, LightFill, 3)); break;
                case PlanKind.Spawn:
                    Disc(points[0], Math.Max(shape.Radius * _scale, 3), SpawnFill);
                    labels.Add((points[0] + new Vector2(0, 12), shape.Text ?? shape.NodeId, SpawnFill, 1));
                    break;
            }
        }

        // Rooms first, then the rest; a label that would cover another one is left out.
        private void DrawLabels(List<(Vector2 at, string text, Color color, int priority)> labels)
        {
            var taken = new List<Rectangle>();
            foreach (var (at, text, color, _) in labels.OrderBy(l => l.priority))
            {
                int wide = BitmapText.Width(text, TextScale) + 4, high = 7 * TextScale + 4;
                var box = new Rectangle((int)at.X - wide / 2, (int)at.Y - high / 2, wide, high);
                box.X = Math.Clamp(box.X, 0, Math.Max(_width - box.Width, 0));
                if (taken.Any(t => t.Intersects(box))) continue;
                taken.Add(box);
                Write(new Vector2(box.X + 2, box.Y + 2), text, color);
            }
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  PIXELS
        ////////////////////////////////////////////////////////////////////////////////

        private void Set(int x, int y, Color c)
        {
            if (x >= 0 && y >= 0 && x < _width && y < _height) _pixels[y * _width + x] = c;
        }

        private void Fill(Color c) => Array.Fill(_pixels, c);

        private void Polygon(Vector2[] points, Color color)
        {
            int top = Math.Max((int)points.Min(p => p.Y), 0), bottom = Math.Min((int)points.Max(p => p.Y) + 1, _height - 1);
            var cross = new List<float>();
            for (int y = top; y <= bottom; y++)
            {
                float line = y + 0.5f;
                cross.Clear();
                for (int i = 0; i < points.Length; i++)
                {
                    Vector2 a = points[i], b = points[(i + 1) % points.Length];
                    if (a.Y <= line != b.Y <= line) cross.Add(a.X + (b.X - a.X) * (line - a.Y) / (b.Y - a.Y));
                }
                cross.Sort();
                for (int i = 0; i + 1 < cross.Count; i += 2)
                    for (int x = Math.Max((int)MathF.Round(cross[i]), 0); x < Math.Min((int)MathF.Round(cross[i + 1]), _width); x++)
                        Set(x, y, color);
            }
        }

        private void Line(Vector2 a, Vector2 b, float width, Color color)
        {
            if (width <= 1.5f)
            {
                int steps = (int)Math.Max(Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
                for (int i = 0; i <= steps; i++)
                {
                    Vector2 p = Vector2.Lerp(a, b, steps == 0 ? 0 : i / (float)steps);
                    Set((int)p.X, (int)p.Y, color);
                }
                return;
            }
            Vector2 along = b - a;
            if (along.LengthSquared() < 0.0001f) return;
            along.Normalize();
            Vector2 side = new Vector2(-along.Y, along.X) * width / 2;
            Polygon(new[] { a - side, b - side, b + side, a + side }, color);
        }

        private void Outline(Vector2[] points, float width, Color color, bool closed)
        {
            for (int i = 1; i < points.Length; i++) Line(points[i - 1], points[i], width, color);
            if (closed) Line(points[^1], points[0], width, color);
        }

        private void Disc(Vector2 centre, float radius, Color color)
        {
            for (int y = (int)(centre.Y - radius); y <= centre.Y + radius; y++)
                for (int x = (int)(centre.X - radius); x <= centre.X + radius; x++)
                    if (Vector2.DistanceSquared(new Vector2(x, y), centre) <= radius * radius) Set(x, y, color);
        }

        private int TextScale => _scale < 20 ? 1 : 2;

        private void Write(Vector2 at, string text, Color color) =>
            BitmapText.Draw(_pixels, _width, _height, (int)at.X, (int)at.Y, text, color, TextScale);

        private byte[] Png()
        {
            using var file = new MemoryStream();
            file.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            var header = new byte[13];
            BigEndian(header, 0, _width);
            BigEndian(header, 4, _height);
            header[8] = 8; // bits
            header[9] = 2; // RGB
            Chunk(file, "IHDR", header);
            using var data = new MemoryStream();
            var row = new byte[_width * 3];
            using (var zlib = new ZLibStream(data, CompressionLevel.Fastest, true))
                for (int y = 0; y < _height; y++)
                {
                    zlib.WriteByte(0); // no filter
                    for (int x = 0; x < _width; x++)
                    {
                        Color c = _pixels[y * _width + x];
                        row[x * 3] = c.R;
                        row[x * 3 + 1] = c.G;
                        row[x * 3 + 2] = c.B;
                    }
                    zlib.Write(row);
                }
            Chunk(file, "IDAT", data.ToArray());
            Chunk(file, "IEND", Array.Empty<byte>());
            return file.ToArray();
        }

        private static void BigEndian(byte[] to, int at, int value)
        {
            for (int i = 0; i < 4; i++) to[at + i] = (byte)(value >> (24 - i * 8));
        }

        private static void Chunk(Stream file, string type, byte[] body)
        {
            var whole = new byte[body.Length + 4];
            for (int i = 0; i < 4; i++) whole[i] = (byte)type[i];
            body.CopyTo(whole, 4);
            var number = new byte[4];
            BigEndian(number, 0, body.Length);
            file.Write(number);
            file.Write(whole);
            uint crc = 0xFFFFFFFF;
            foreach (byte b in whole)
            {
                crc ^= b;
                for (int i = 0; i < 8; i++) crc = crc >> 1 ^ (0xEDB88320 & (uint)-(int)(crc & 1));
            }
            BigEndian(number, 0, (int)~crc);
            file.Write(number);
        }
    }
}
