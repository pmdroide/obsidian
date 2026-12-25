using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    public static partial class MapCompiler
    {
        private sealed partial class Builder
        {
            // A side of a room or a segment of a wall node, on an infinite line with a canonical direction.
            private sealed class Segment
            {
                public MapNode Node;
                public string Side;
                public int Index;
                public Vector2 Direction;
                public float Offset, From, To, Level, Height, Thickness;
                /// <summary>True when the room is on the left of <see cref="Direction"/>; null for a free wall.</summary>
                public bool? RoomLeft;
                public string Material;

                public Vector2 Point(float s) => Direction * s + MapGeometry.Left(Direction) * Offset;
            }

            private sealed class Line
            {
                public Vector2 Direction;
                public float Offset, Level;
                public readonly List<Segment> Segments = new List<Segment>();
                public readonly List<float> Splits = new List<float>();
                public readonly List<Cut> Cuts = new List<Cut>();

                public Vector2 Point(float s) => Direction * s + MapGeometry.Left(Direction) * Offset;
            }

            private sealed record Cut(MapNode Node, float From, float To, float Bottom, float Top);

            private sealed class Piece
            {
                public Line Line;
                public float From, To;
                public Segment Owner, LeftSide, RightSide;
                public float Height, Thickness;
                // Trim along the piece at each end, for the left and right faces.
                public float StartLeft, StartRight, EndLeft, EndRight;
                public float Length => To - From;
            }

            private readonly List<Line> _lines = new List<Line>();
            private readonly List<Segment> _segments = new List<Segment>();

            private void Walls()
            {
                foreach (MapNode node in _nodes)
                {
                    if (node.Type == "room")
                    {
                        Vector2[] outline = node.Outline?.ToArray() ?? MapGeometry.Corners(node.Rect.Value);
                        // Corners() runs counter-clockwise from the south-west, so the sides are in this order.
                        string[] names = node.Outline == null ? new[] { "south", "east", "north", "west" } : null;
                        for (int i = 0; i < outline.Length; i++)
                        {
                            if (node.Walls != null && !node.Walls.Contains(names?[i] ?? i.ToString()) && !node.Walls.Contains(i.ToString())) continue;
                            AddSegment(node, names?[i], i, outline[i], outline[(i + 1) % outline.Length], true,
                                node.Height ?? _spec.WallHeight, node.Thickness ?? _spec.WallThickness, node.Wall ?? _spec.WallMaterial);
                        }
                    }
                    else if (node.Type == "wall")
                    {
                        int count = node.Closed ? node.Points.Count : node.Points.Count - 1;
                        for (int i = 0; i < count; i++)
                            AddSegment(node, null, i, node.Points[i], node.Points[(i + 1) % node.Points.Count], false,
                                node.Height ?? _spec.WallHeight, node.Thickness ?? _spec.WallThickness, node.Material ?? _spec.WallMaterial);
                    }
                }

                Openings();
                List<Piece> pieces = Pieces();
                Junctions(pieces);
                foreach (Piece piece in pieces) BuildPiece(piece);
            }

            private void AddSegment(MapNode node, string side, int index, Vector2 a, Vector2 b, bool room, float height,
                float thickness, string material)
            {
                Vector2 delta = b - a;
                if (delta.Length() < 0.05f) return;
                Vector2 direction = Vector2.Normalize(delta);
                // One direction per line: angle in [0, 180).
                bool flip = direction.Y < -1e-4f || (MathF.Abs(direction.Y) <= 1e-4f && direction.X < 0);
                if (flip)
                {
                    direction = -direction;
                    (a, b) = (b, a);
                }
                float offset = Vector2.Dot(a, MapGeometry.Left(direction));
                Line line = _lines.FirstOrDefault(l => Vector2.DistanceSquared(l.Direction, direction) < 1e-6f &&
                                                       MathF.Abs(l.Offset - offset) < 0.02f && MathF.Abs(l.Level - node.Level) < 0.02f);
                if (line == null) _lines.Add(line = new Line { Direction = direction, Offset = offset, Level = node.Level });
                var segment = new Segment
                {
                    Node = node, Side = side, Index = index, Direction = line.Direction, Offset = line.Offset,
                    From = Vector2.Dot(a, line.Direction), To = Vector2.Dot(b, line.Direction), Level = node.Level,
                    Height = height, Thickness = thickness, Material = material,
                    // A counter-clockwise outline has the room on its left.
                    RoomLeft = room ? !flip : null,
                };
                line.Segments.Add(segment);
                _segments.Add(segment);
            }

            private Line LineOf(Segment segment) => _lines.First(l => l.Segments.Contains(segment));

            // Why there is no wall to cut between two rooms: a side left out, too short an edge, or a gap.
            private string NoSharedWall(string first, string second)
            {
                string pair = "'" + first + "' and '" + second + "'";
                MapNode a = _nodes.FirstOrDefault(n => n.Id == first && n.Type == "room");
                MapNode b = _nodes.FirstOrDefault(n => n.Id == second && n.Type == "room");
                if (a == null || b == null) return pair + " do not share a wall; \"between\" names two rooms";
                Vector4 one = a.Outline == null ? a.Rect ?? default : MapGeometry.BoundsOf(a.Outline.ToArray());
                Vector4 two = b.Outline == null ? b.Rect ?? default : MapGeometry.BoundsOf(b.Outline.ToArray());
                // Negative: the length they have in common along that axis.
                float x = Math.Max(two.X - one.Z, one.X - two.Z), y = Math.Max(two.Y - one.W, one.Y - two.W);
                if (x > 0.001f || y > 0.001f)
                    return pair + " do not share a wall: there is a gap of " +
                           new Vector2(Math.Max(x, 0), Math.Max(y, 0)).Length().ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " m between them; make their rects meet along an edge";
                bool sideways = x >= -0.001f;
                float common = -(sideways ? y : x);
                if (common <= 0.3f)
                    return pair + " touch along only " + Math.Max(common, 0).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + " m; an opening needs more than 0.3 m";
                if (MathF.Abs(a.Level - b.Level) > 0.01f) return pair + " do not share a wall: they are on different levels";
                string sideA = sideways ? (one.X < two.X ? "east" : "west") : (one.Y < two.Y ? "north" : "south");
                string sideB = sideA switch { "east" => "west", "west" => "east", "north" => "south", _ => "north" };
                foreach (var (room, side) in new[] { (a, sideA), (b, sideB) })
                    if (room.Walls != null && !room.Walls.Contains(side))
                        return "'" + room.Id + "' has no " + side + " wall there: its \"walls\" list leaves it out. Add \"" + side +
                               "\", or drop the opening: there is nothing to cut";
                return pair + " do not share a wall; make their rects meet along an edge";
            }

            private void Openings()
            {
                foreach (MapNode node in _nodes.Where(n => n.Type is "door" or "window" or "opening"))
                {
                    Line line;
                    float from, to, thickness;
                    float height;
                    var rooms = new List<string>();
                    if (node.Between != null)
                    {
                        var shared = (from a in _segments.Where(s => s.Node.Id == node.Between[0])
                                      from b in _segments.Where(s => s.Node.Id == node.Between[1])
                                      where LineOf(a) == LineOf(b) && Math.Min(a.To, b.To) - Math.Max(a.From, b.From) > 0.3f
                                      select (a, low: Math.Max(a.From, b.From), high: Math.Min(a.To, b.To), height: Math.Min(a.Height, b.Height)))
                            .OrderByDescending(x => x.high - x.low).FirstOrDefault();
                        if (shared.a == null)
                        {
                            Error(node, "between", NoSharedWall(node.Between[0], node.Between[1]));
                            continue;
                        }
                        (line, from, to, thickness, height) = (LineOf(shared.a), shared.low, shared.high, shared.a.Thickness, shared.height);
                        rooms.AddRange(node.Between);
                    }
                    else
                    {
                        string host = node.In ?? node.On;
                        Segment segment = _segments.FirstOrDefault(s => s.Node.Id == host && (node.On != null ? s.Index == node.Segment
                            : node.Side != null ? s.Side == node.Side : s.Index == node.SideIndex));
                        if (segment == null)
                        {
                            Error(node, node.On != null ? "segment" : "wall", "'" + host + "' has no such wall");
                            continue;
                        }
                        (line, from, to, thickness, height) = (LineOf(segment), segment.From, segment.To, segment.Thickness, segment.Height);
                    }

                    float width = node.Width.Value;
                    float low = from + thickness / 2 + width / 2, high = to - thickness / 2 - width / 2;
                    if (high < low - 0.001f)
                    {
                        Error(node, "width", "the opening is wider than its wall (" + (to - from - thickness).ToString("0.##") + " m is free)");
                        continue;
                    }
                    float centre = node.Offset is { } offset ? from + offset : low + (high - low) * node.At;
                    if (centre < low - 0.001f || centre > high + 0.001f)
                    {
                        Error(node, "offset", "the opening runs past the end of its wall; offset must be " +
                            (low - from).ToString("0.##") + " to " + (high - from).ToString("0.##"));
                        continue;
                    }

                    float bottom = line.Level + node.Sill, top = bottom + node.Height.Value;
                    if (top > line.Level + height + 0.001f)
                    {
                        Error(node, "height", "sill + height is above the wall, which is " + height.ToString("0.##") + " m high");
                        continue;
                    }
                    var cut = new Cut(node, centre - width / 2, centre + width / 2, bottom, top);
                    Cut clash = line.Cuts.FirstOrDefault(c => c.From < cut.To - 0.001f && c.To > cut.From + 0.001f &&
                                                              c.Bottom < cut.Top - 0.001f && c.Top > cut.Bottom + 0.001f);
                    if (clash != null)
                    {
                        Error(node, "at", "overlaps the opening '" + clash.Node.Id + "'");
                        continue;
                    }
                    line.Cuts.Add(cut);

                    // Rooms on either side of the hole.
                    if (rooms.Count == 0)
                        rooms.AddRange(line.Segments.Where(s => s.RoomLeft != null && s.From <= centre && s.To >= centre).Select(s => s.Node.Id));
                    _result.Openings.Add(new MapOpening(node.Id, node.Type, line.Point(cut.From), line.Point(cut.To), bottom, top,
                        thickness, line.Level, rooms.Distinct().ToList()));
                    foreach (MapRoom room in _result.Rooms.Where(r => rooms.Contains(r.Id)))
                        (node.Type == "window" ? room.Windows : room.Doors).Add(node.Id);

                    if (node.Asset == null) continue;
                    Vector2 middle = line.Point(centre);
                    Asset(node, node.Asset, "", new Vector3(middle, bottom),
                        MathHelper.ToDegrees(MathF.Atan2(line.Direction.Y, line.Direction.X)), Vector3.One, false);
                }
            }

            // Lines are split where their owners change and where another wall ends on them.
            private List<Piece> Pieces()
            {
                var ends = _segments.SelectMany(s => new[] { (point: s.Point(s.From), s.Level), (point: s.Point(s.To), s.Level) }).ToList();
                foreach (Line line in _lines)
                {
                    Vector2 normal = MapGeometry.Left(line.Direction);
                    foreach (Segment s in line.Segments) { line.Splits.Add(s.From); line.Splits.Add(s.To); }
                    foreach (var end in ends)
                        if (MathF.Abs(end.Level - line.Level) < 0.02f && MathF.Abs(Vector2.Dot(end.point, normal) - line.Offset) < 0.02f)
                            line.Splits.Add(Vector2.Dot(end.point, line.Direction));
                }

                var pieces = new List<Piece>();
                foreach (Line line in _lines)
                {
                    float previous = float.NaN;
                    foreach (float split in line.Splits.OrderBy(v => v))
                    {
                        if (float.IsNaN(previous)) { previous = split; continue; }
                        if (split - previous < 0.02f) continue;
                        float middle = (previous + split) / 2;
                        var covering = line.Segments.Where(s => s.From <= middle && s.To >= middle).OrderBy(s => s.Node.Order).ToList();
                        if (covering.Count > 0)
                            pieces.Add(new Piece
                            {
                                Line = line, From = previous, To = split, Owner = covering[0],
                                Height = covering.Max(s => s.Height), Thickness = covering[0].Thickness,
                                LeftSide = covering.FirstOrDefault(s => s.RoomLeft == true),
                                RightSide = covering.FirstOrDefault(s => s.RoomLeft == false),
                            });
                        previous = split;
                    }
                }
                return pieces;
            }

            private void Junctions(List<Piece> pieces)
            {
                var ends = new List<(Piece piece, bool start, Vector2 point, Vector2 direction)>();
                foreach (Piece p in pieces)
                {
                    ends.Add((p, true, p.Line.Point(p.From), p.Line.Direction));
                    ends.Add((p, false, p.Line.Point(p.To), -p.Line.Direction));
                }

                foreach (var node in ends.GroupBy(e => ((int)MathF.Round(e.point.X * 50), (int)MathF.Round(e.point.Y * 50),
                             (int)MathF.Round(e.piece.Line.Level * 50))))
                {
                    var here = node.ToList();
                    var trims = here.Select(_ => (left: 0f, right: 0f)).ToArray();

                    // The longest straight pair runs through; the others stop at its face.
                    var through = (from i in Enumerable.Range(0, here.Count)
                                   from j in Enumerable.Range(i + 1, here.Count - i - 1)
                                   where Vector2.Dot(here[i].direction, here[j].direction) < -0.999f
                                   orderby here[i].piece.Length + here[j].piece.Length descending
                                   select (i, j, found: true)).FirstOrDefault();
                    if (through.found)
                    {
                        for (int k = 0; k < here.Count; k++)
                        {
                            if (k == through.i || k == through.j) continue;
                            float sine = MathF.Abs(MapGeometry.Cross(here[k].direction, here[through.i].direction));
                            float back = here[through.i].piece.Thickness / 2 / Math.Max(sine, 0.3f);
                            trims[k] = (back, back);
                        }
                    }
                    else if (here.Count == 2)
                    {
                        for (int i = 0; i < 2; i++)
                        {
                            var a = here[i];
                            var b = here[1 - i];
                            float sine = MapGeometry.Cross(a.direction, b.direction);
                            if (MathF.Abs(sine) < 0.25f) continue;
                            Vector2 na = MapGeometry.Left(a.direction) * (a.piece.Thickness / 2);
                            Vector2 nb = MapGeometry.Left(b.direction) * (b.piece.Thickness / 2);
                            // Mitre: each face meets the other wall's opposite face.
                            trims[i] = (MapGeometry.Cross(-nb - na, b.direction) / sine, MapGeometry.Cross(nb + na, b.direction) / sine);
                        }
                    }
                    else if (here.Count > 2)
                        Warn(here[0].piece.Owner.Node, "", "three or more walls meet at an odd angle at (" +
                            here[0].point.X.ToString("0.##") + ", " + here[0].point.Y.ToString("0.##") + "); they may overlap");

                    for (int k = 0; k < here.Count; k++)
                    {
                        Piece piece = here[k].piece;
                        if (here[k].start) (piece.StartLeft, piece.StartRight) = trims[k];
                        // Seen from the far end, left and right swap.
                        else (piece.EndRight, piece.EndLeft) = trims[k];
                    }
                }
            }

            private void BuildPiece(Piece piece)
            {
                Line line = piece.Line;
                float half = piece.Thickness / 2;
                float level = line.Level, top = level + piece.Height;
                Vector2 normal = MapGeometry.Left(line.Direction) * half;
                Vector2 start = line.Point(piece.From);

                // u is measured from the start of the piece; null keeps the mitred end.
                Vector2[] Footprint(float? from, float? to)
                {
                    Vector2 At(float u, Vector2 side) => start + line.Direction * u + side;
                    return new[]
                    {
                        At(from ?? piece.StartRight, -normal), At(to ?? piece.Length - piece.EndRight, -normal),
                        At(to ?? piece.Length - piece.EndLeft, normal), At(from ?? piece.StartLeft, normal),
                    };
                }

                Segment leftSide = piece.LeftSide, rightSide = piece.RightSide;
                bool halves = leftSide != null && rightSide != null && leftSide.Material != rightSide.Material;
                void Solid(Vector2[] f, float bottom, float ceiling)
                {
                    if (ceiling - bottom < 0.005f) return;
                    if (!halves)
                    {
                        Segment side = leftSide ?? rightSide;
                        Add(piece.Owner.Node, piece.Owner.RoomLeft == null ? "" : "walls",
                            side?.Material ?? piece.Owner.Material, MapGeometry.Prism(f, bottom, ceiling));
                        return;
                    }
                    Vector2 a = (f[0] + f[3]) / 2, b = (f[1] + f[2]) / 2;
                    Add(rightSide.Node, "walls", rightSide.Material, MapGeometry.Prism(new[] { f[0], f[1], b, a }, bottom, ceiling));
                    Add(leftSide.Node, "walls", leftSide.Material, MapGeometry.Prism(new[] { a, b, f[2], f[3] }, bottom, ceiling));
                }

                float first = Math.Max(piece.StartLeft, piece.StartRight);
                float last = piece.Length - Math.Max(piece.EndLeft, piece.EndRight);
                var holes = line.Cuts.Select(c => (from: c.From - piece.From, to: c.To - piece.From, cut: c))
                    .Where(c => c.to > first + 0.005f && c.from < last - 0.005f).OrderBy(c => c.from).ToList();

                float? cursor = null;
                foreach (var group in holes)
                {
                    float from = Math.Max(group.from, first), to = Math.Min(group.to, last);
                    if (from > (cursor ?? first) + 0.005f) Solid(Footprint(cursor, from), level, top);
                    Vector2[] within = Footprint(from, to);
                    Solid(within, level, Math.Min(group.cut.Bottom, top));
                    Solid(within, Math.Min(group.cut.Top, top), top);
                    cursor = to;
                }
                if (cursor == null || last > cursor + 0.005f) Solid(Footprint(cursor, null), level, top);
                _result.Walls.Add(new MapWall(piece.Owner.Node.Id, Footprint(null, null), level, top, level));
            }
        }
    }
}
