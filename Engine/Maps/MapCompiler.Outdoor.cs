using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    public static partial class MapCompiler
    {
        private sealed partial class Builder
        {
            private const int ChunkCells = 64;
            private const int MaxTerrainCells = 512;

            ////////////////////////////////////////////////////////////////////////////////
            //  TERRAIN
            ////////////////////////////////////////////////////////////////////////////////

            private void Terrain()
            {
                foreach (MapNode node in _nodes.Where(n => n.Type == "terrain"))
                {
                    Vector4 rect = node.Rect.Value;
                    int width = Math.Max(1, (int)MathF.Ceiling((rect.Z - rect.X) / node.Cell));
                    int depth = Math.Max(1, (int)MathF.Ceiling((rect.W - rect.Y) / node.Cell));
                    if (width > MaxTerrainCells || depth > MaxTerrainCells)
                    {
                        Error(node, "cell", "at most " + MaxTerrainCells + " cells across; use a larger cell");
                        continue;
                    }
                    var terrain = new MapTerrain
                    {
                        NodeId = node.Id, Origin = new Vector2(rect.X, rect.Y), Cell = node.Cell, Width = width, Depth = depth,
                        Heights = new float[(width + 1) * (depth + 1)],
                    };
                    int seed = Seed(node.Id);
                    for (int y = 0; y <= depth; y++)
                        for (int x = 0; x <= width; x++)
                        {
                            var p = terrain.Origin + new Vector2(x, y) * node.Cell;
                            float h = node.Level;
                            foreach (TerrainFeature feature in node.Features) h = Feature(feature, p, h, node.Level, seed);
                            terrain.Heights[y * (width + 1) + x] = h;
                        }

                    foreach (MapNode path in _nodes.Where(n => n.Type == "path" && n.FlattenTerrain)) Flatten(terrain, path);
                    Sculpt(node, terrain);
                    _result.Terrains.Add(terrain);
                    TerrainMeshes(node, terrain);
                }
            }

            private static float Smooth(float t) => t * t * (3 - 2 * t);

            private static float Feature(TerrainFeature f, Vector2 p, float height, float level, int seed)
            {
                switch (f.Kind)
                {
                    case "hill":
                    case "valley":
                    {
                        float d = Vector2.Distance(p, f.At) / f.Radius;
                        if (d >= 1) return height;
                        float amount = Smooth(1 - d) * (f.Kind == "hill" ? f.Height : -MathF.Abs(f.Height));
                        return height + amount;
                    }
                    case "ridge":
                    {
                        float best = float.MaxValue;
                        for (int i = 0; i + 1 < f.Points.Count; i++)
                            best = Math.Min(best, MapGeometry.Distance(p, f.Points[i], f.Points[i + 1]));
                        float d = best / f.Radius;
                        return d >= 1 ? height : height + Smooth(1 - d) * f.Height;
                    }
                    case "flatten":
                    {
                        float dx = Math.Max(Math.Max(f.Rect.X - p.X, p.X - f.Rect.Z), 0);
                        float dy = Math.Max(Math.Max(f.Rect.Y - p.Y, p.Y - f.Rect.W), 0);
                        float d = MathF.Sqrt(dx * dx + dy * dy);
                        float weight = d <= 0 ? 1 : d >= f.Falloff ? 0 : Smooth(1 - d / f.Falloff);
                        return MathHelper.Lerp(height, level + f.Height, weight);
                    }
                    case "noise":
                        return height + (Noise(p / f.Scale, seed) - 0.5f) * 2 * f.Height;
                    default:
                        return height;
                }
            }

            private static float Noise(Vector2 p, int seed)
            {
                int x = (int)MathF.Floor(p.X), y = (int)MathF.Floor(p.Y);
                float fx = Smooth(p.X - x), fy = Smooth(p.Y - y);
                float At(int i, int j)
                {
                    uint h = unchecked((uint)(i * 374761393 + j * 668265263 + seed * 1442695041));
                    h = unchecked((h ^ (h >> 13)) * 1274126177u);
                    return ((h ^ (h >> 16)) & 0xFFFF) / 65535f;
                }
                return MathHelper.Lerp(MathHelper.Lerp(At(x, y), At(x + 1, y), fx),
                    MathHelper.Lerp(At(x, y + 1), At(x + 1, y + 1), fx), fy);
            }

            // The ground under a flattening path is levelled across its width, following it along.
            private static void Flatten(MapTerrain terrain, MapNode path)
            {
                var line = PathLine(path);
                float reach = path.Width.Value / 2 + terrain.Cell;
                var heights = line.Select(p => terrain.HeightAt(p.X, p.Y)).ToArray();
                var result = (float[])terrain.Heights.Clone();
                for (int y = 0; y <= terrain.Depth; y++)
                    for (int x = 0; x <= terrain.Width; x++)
                    {
                        var p = terrain.Origin + new Vector2(x, y) * terrain.Cell;
                        float best = float.MaxValue, height = 0;
                        for (int i = 0; i + 1 < line.Count; i++)
                        {
                            if (heights[i] is not { } a || heights[i + 1] is not { } b) continue;
                            Vector2 ab = line[i + 1] - line[i];
                            float t = ab.LengthSquared() < 1e-8f ? 0 : Math.Clamp(Vector2.Dot(p - line[i], ab) / ab.LengthSquared(), 0, 1);
                            float d = Vector2.Distance(p, line[i] + ab * t);
                            if (d >= best) continue;
                            best = d;
                            height = MathHelper.Lerp(a, b, t);
                        }
                        if (best >= reach + 2) continue;
                        float weight = best <= reach ? 1 : Smooth(1 - (best - reach) / 2);
                        int at = y * (terrain.Width + 1) + x;
                        result[at] = MathHelper.Lerp(result[at], height, weight);
                    }
                terrain.Heights = result;
            }

            // Brush strokes are stored as offsets and applied last, so edits to features keep them.
            private void Sculpt(MapNode node, MapTerrain terrain)
            {
                if (node.Sculpt == null) return;
                byte[] bytes = _sources.ReadFile(node.Sculpt);
                if (bytes == null) { Warn(node, "sculpt", "'" + node.Sculpt + "' was not found; the ground is not sculpted"); return; }
                if (!SculptData.TryRead(bytes, out SculptData data) || data.Width != terrain.Width || data.Depth != terrain.Depth)
                {
                    Warn(node, "sculpt", "'" + node.Sculpt + "' does not match this terrain's size; it is ignored");
                    return;
                }
                for (int i = 0; i < terrain.Heights.Length; i++) terrain.Heights[i] += data.Offset(i);
            }

            private void TerrainMeshes(MapNode node, MapTerrain terrain)
            {
                int columns = terrain.Width + 1;
                var normals = new Vector3[terrain.Heights.Length];
                for (int y = 0; y <= terrain.Depth; y++)
                    for (int x = 0; x <= terrain.Width; x++)
                    {
                        float dx = terrain.Height(Math.Min(x + 1, terrain.Width), y) - terrain.Height(Math.Max(x - 1, 0), y);
                        float dy = terrain.Height(x, Math.Min(y + 1, terrain.Depth)) - terrain.Height(x, Math.Max(y - 1, 0));
                        float spanX = (Math.Min(x + 1, terrain.Width) - Math.Max(x - 1, 0)) * terrain.Cell;
                        float spanY = (Math.Min(y + 1, terrain.Depth) - Math.Max(y - 1, 0)) * terrain.Cell;
                        normals[y * columns + x] = Vector3.Normalize(new Vector3(-dx / spanX, -dy / spanY, 1));
                    }

                float steep = MathF.Cos(MathHelper.ToRadians(node.SlopeAngle));
                string ground = node.Material;
                for (int cy = 0; cy < terrain.Depth; cy += ChunkCells)
                    for (int cx = 0; cx < terrain.Width; cx += ChunkCells)
                    {
                        var flat = new List<int>();
                        var slope = new List<int>();
                        for (int y = cy; y < Math.Min(cy + ChunkCells, terrain.Depth); y++)
                            for (int x = cx; x < Math.Min(cx + ChunkCells, terrain.Width); x++)
                            {
                                int a = y * columns + x, b = a + 1, c = a + columns + 1, d = a + columns;
                                foreach (int[] t in new[] { new[] { a, b, c }, new[] { a, c, d } })
                                {
                                    Vector3 p = Corner(terrain, t[0]);
                                    Vector3 face = Vector3.Normalize(Vector3.Cross(Corner(terrain, t[1]) - p, Corner(terrain, t[2]) - p));
                                    (node.SlopeMaterial != null && face.Z < steep ? slope : flat).AddRange(t);
                                }
                            }
                        string part = cx / ChunkCells + "_" + cy / ChunkCells;
                        Add(node, "ground_" + part, ground, Chunk(terrain, normals, flat));
                        Add(node, "slope_" + part, node.SlopeMaterial, Chunk(terrain, normals, slope));
                    }
            }

            private static Vector3 Corner(MapTerrain terrain, int index)
            {
                int columns = terrain.Width + 1;
                return new Vector3(terrain.Origin + new Vector2(index % columns, index / columns) * terrain.Cell, terrain.Heights[index]);
            }

            // Chunks share their border points and normals, so no seam shows.
            private static GenMesh Chunk(MapTerrain terrain, Vector3[] normals, List<int> corners)
            {
                var map = new Dictionary<int, int>();
                var positions = new List<Vector3>();
                var meshNormals = new List<Vector3>();
                var uvs = new List<Vector2>();
                var indices = new List<int>(corners.Count);
                foreach (int corner in corners)
                {
                    if (!map.TryGetValue(corner, out int index))
                    {
                        map[corner] = index = positions.Count;
                        Vector3 p = Corner(terrain, corner);
                        positions.Add(p);
                        meshNormals.Add(normals[corner]);
                        uvs.Add(new Vector2(p.X, -p.Y));
                    }
                    indices.Add(index);
                }
                return new GenMesh
                {
                    Positions = positions.ToArray(), Normals = meshNormals.ToArray(), Uvs = uvs.ToArray(), Indices = indices.ToArray(),
                };
            }

            ////////////////////////////////////////////////////////////////////////////////
            //  PATHS, WATER, PROPS, LIGHTS
            ////////////////////////////////////////////////////////////////////////////////

            private static List<Vector2> PathLine(MapNode path)
            {
                var points = path.Points;
                var line = new List<Vector2>();
                for (int i = 0; i + 1 < points.Count; i++)
                {
                    int steps = Math.Max(1, (int)MathF.Ceiling(Vector2.Distance(points[i], points[i + 1])));
                    for (int s = 0; s < steps; s++)
                    {
                        float t = s / (float)steps;
                        line.Add(path.Smooth
                            ? Vector2.CatmullRom(points[Math.Max(i - 1, 0)], points[i], points[i + 1], points[Math.Min(i + 2, points.Count - 1)], t)
                            : Vector2.Lerp(points[i], points[i + 1], t));
                    }
                }
                line.Add(points[^1]);
                return line;
            }

            private void Outdoor()
            {
                foreach (MapNode node in _nodes)
                {
                    switch (node.Type)
                    {
                        case "path": Path(node); break;
                        case "water": Water(node); break;
                        case "light": Light(node); break;
                        case "zone":
                        {
                            Vector4 r = node.Rect.Value;
                            _result.Zones.Add(new MapZone(node.Id, new Vector3(r.X, r.Y, node.Level),
                                new Vector3(r.Z, r.W, node.Level + (node.Height ?? 2.5f)), node.Script, node.Components));
                            break;
                        }
                        case "spawn":
                        {
                            Vector2 at = node.Position.Value;
                            float z = node.Z ?? Support(at, node.Level) ?? node.Level;
                            _result.Spawns.Add(new MapSpawn(node.Id, node.Kind, new Vector3(at, z), node.Facing, node.Camera));
                            break;
                        }
                        case "structure":
                        {
                            Vector2 at = node.Position.Value;
                            float z = node.Z ?? Support(at, node.Level) ?? node.Level;
                            // A structure's own origin is its least corner; with "centre", "at" is its middle and it turns around it.
                            if (node.Anchor == "centre" && _sources.Bounds("structure:" + node.Structure) is { } size)
                            {
                                var middle = new Vector2(size.Min.X + size.Max.X, size.Min.Y + size.Max.Y) / 2;
                                at -= Vector2.Transform(middle, Matrix.CreateRotationZ(MathHelper.ToRadians(node.Rotate)));
                            }
                            Asset(node, "structure:" + node.Structure, "", new Vector3(at, z),
                                node.Rotate, Vector3.One, false);
                            break;
                        }
                    }
                }
                // Props before scatter, so scattered items can keep clear of them.
                foreach (MapNode node in _nodes.Where(n => n.Type == "place")) Place(node);
                foreach (MapNode node in _nodes.Where(n => n.Type == "scatter")) Scatter(node);
            }

            private void Path(MapNode node)
            {
                List<Vector2> line = PathLine(node);
                float half = node.Width.Value / 2;
                var positions = new List<Vector3>();
                var uvs = new List<Vector2>();
                var indices = new List<int>();
                for (int i = 0; i < line.Count; i++)
                {
                    Vector2 direction = line[Math.Min(i + 1, line.Count - 1)] - line[Math.Max(i - 1, 0)];
                    if (direction.LengthSquared() < 1e-8f) direction = Vector2.UnitX;
                    Vector2 side = MapGeometry.Left(Vector2.Normalize(direction)) * half;
                    foreach (Vector2 p in new[] { line[i] - side, line[i] + side })
                    {
                        // Just above the ground, so the two do not flicker.
                        positions.Add(new Vector3(p, (_result.TerrainAt(p.X, p.Y) ?? node.Level) + 0.03f));
                        uvs.Add(new Vector2(p.X, -p.Y));
                    }
                    if (i == 0) continue;
                    int a = positions.Count - 4;
                    indices.AddRange(new[] { a, a + 2, a + 3, a, a + 3, a + 1 });
                }
                Add(node, "", node.Material, new GenMesh
                {
                    Positions = positions.ToArray(), Normals = positions.Select(_ => Vector3.UnitZ).ToArray(),
                    Uvs = uvs.ToArray(), Indices = indices.ToArray(),
                });
            }

            private void Water(MapNode node)
            {
                Vector4 r = node.Rect.Value;
                var size = new Vector3(r.Z - r.X, r.W - r.Y, 0.02f);
                var origin = new Vector3((r.X + r.Z) / 2, (r.Y + r.W) / 2, node.Surface - 0.02f);
                GenMesh mesh = MapGeometry.Prism(MapGeometry.Corners(r), origin.Z, node.Surface);
                mesh.Translate(-origin);
                _result.Objects.Add(new MapObject
                {
                    NodeId = node.Id, Mesh = mesh, Position = origin, Material = node.Material, Water = true,
                    Components = node.Components, Bounds = new BoundingBox(origin - new Vector3(size.X, size.Y, 0) / 2,
                        origin + new Vector3(size.X / 2, size.Y / 2, size.Z)),
                });
            }

            private void Light(MapNode node)
            {
                MapRoom room = node.In == null ? null : _result.Rooms.FirstOrDefault(r => r.Id == node.In);
                Vector2 at = node.Position ?? (room != null ? Centre(room.Outline) : Vector2.Zero);
                float level = room?.Level ?? node.Level;
                float z = node.Z ?? level + (node.Height ?? (room != null ? Math.Max(room.Height - 0.4f, 1) : node.Kind == "sun" ? 20 : 2.5f));
                var position = new Vector3(at, z);
                Vector3 target = node.Target ?? position + (node.Kind == "sun" ? new Vector3(6, 4, -10) : -Vector3.UnitZ);
                _result.Lights.Add(new MapLight(node.Id, node.Kind, position, target, node.Color, node.Intensity, node.Radius,
                    node.Angle, node.Shadows));
            }

            private static Vector2 Centre(Vector2[] outline) =>
                outline.Aggregate(Vector2.Zero, (sum, p) => sum + p) / outline.Length;

            // The highest floor, block or ground under a point that is not above "from".
            private float? Support(Vector2 p, float from)
            {
                float? best = null;
                void Try(float z)
                {
                    if (z <= from + 0.5f && (best == null || z > best)) best = z;
                }
                foreach (MapSlab slab in _result.Slabs)
                    if (!slab.Ceiling && MapGeometry.Inside(slab.Outline, p)) Try(slab.Top);
                if (_result.TerrainAt(p.X, p.Y) is { } ground && (best == null || ground > best)) best = ground;
                return best;
            }

            private BoundingBox BoundsOf(MapNode node, string asset, out bool missing)
            {
                missing = false;
                Vector3 size = node.Size ?? Vector3.One;
                var box = new BoundingBox(new Vector3(-size.X / 2, -size.Y / 2, 0), new Vector3(size.X / 2, size.Y / 2, size.Z));
                if (asset == "cube") return box;
                if (_sources.Bounds(asset) is { } found) return found;
                missing = true;
                Warn(node, "asset", "'" + asset + "' does not exist yet; a grey box stands in for it");
                return box;
            }

            private static BoundingBox Transform(BoundingBox box, Vector3 position, float turn, Vector3 scale)
            {
                var corners = MapGeometry.Corners(new Vector4(box.Min.X * scale.X, box.Min.Y * scale.Y, box.Max.X * scale.X, box.Max.Y * scale.Y))
                    .Select(c => MapGeometry.Turn(c, turn)).ToArray();
                Vector4 flat = MapGeometry.BoundsOf(corners);
                return new BoundingBox(position + new Vector3(flat.X, flat.Y, box.Min.Z * scale.Z),
                    position + new Vector3(flat.Z, flat.W, box.Max.Z * scale.Z));
            }

            // One asset instance; "cube" and missing assets become a box of their own size.
            private void Asset(MapNode node, string asset, string part, Vector3 position, float turn, Vector3 scale, bool drop)
            {
                BoundingBox local = BoundsOf(node, asset, out bool missing);
                float? support = Support(new Vector2(position.X, position.Y), position.Z);
                if (drop) position.Z = (support ?? position.Z) - local.Min.Z * scale.Z;
                var item = new MapObject
                {
                    NodeId = node.Id, Part = part, Position = position, RotateZ = turn, Scale = scale,
                    Components = node.Components, Bounds = Transform(local, position, turn, scale), Missing = missing,
                    Material = node.Material,
                    Gap = drop || node.Type != "place" || support == null ? 0 : position.Z + local.Min.Z * scale.Z - support.Value,
                };
                if (asset == "cube" || missing)
                {
                    Vector3 size = local.Max - local.Min;
                    item.Mesh = MapGeometry.Prism(MapGeometry.Corners(new Vector4(local.Min.X, local.Min.Y, local.Max.X, local.Max.Y)),
                        local.Min.Z, local.Min.Z + size.Z);
                    item.Mesh.Part = part;
                }
                else item.Asset = asset;
                _result.Objects.Add(item);
            }

            private void Place(MapNode node)
            {
                BoundingBox local = node.Asset == "cube" || _sources.Bounds(node.Asset) == null
                    ? new BoundingBox(-(node.Size ?? Vector3.One) / 2 * new Vector3(1, 1, 0), (node.Size ?? Vector3.One) * new Vector3(0.5f, 0.5f, 1))
                    : _sources.Bounds(node.Asset).Value;
                float turn = node.Rotate;
                Vector2 at = node.Position ?? Vector2.Zero;
                float level = node.Level;

                if (node.In != null && _result.Rooms.FirstOrDefault(r => r.Id == node.In) is { } room)
                {
                    level = room.Level;
                    if (node.Position == null) at = Centre(room.Outline);
                    if (node.Against != null)
                    {
                        // The back of the prop (+Y) turns to the wall.
                        turn += node.Against switch { "north" => 0, "east" => -90, "south" => 180, _ => 90 };
                        Vector4 r = MapGeometry.BoundsOf(room.Outline);
                        float gap = _spec.WallThickness / 2 + 0.01f;
                        BoundingBox turned = Transform(local, Vector3.Zero, turn, node.Scale);
                        float Along(float low, float high, float min, float max) =>
                            MathHelper.Lerp(low + gap - min, high - gap - max, node.At);
                        at = node.Against switch
                        {
                            "north" => new Vector2(Along(r.X, r.Z, turned.Min.X, turned.Max.X), r.W - gap - turned.Max.Y),
                            "south" => new Vector2(Along(r.X, r.Z, turned.Min.X, turned.Max.X), r.Y + gap - turned.Min.Y),
                            "east" => new Vector2(r.Z - gap - turned.Max.X, Along(r.Y, r.W, turned.Min.Y, turned.Max.Y)),
                            _ => new Vector2(r.X + gap - turned.Min.X, Along(r.Y, r.W, turned.Min.Y, turned.Max.Y)),
                        };
                    }
                }

                for (int i = 0; i < node.ArrayCount; i++)
                {
                    var position = new Vector3(at, node.Z ?? level) + node.ArrayOffset * i;
                    Asset(node, node.Asset, node.ArrayCount == 1 ? "" : (i + 1).ToString(), position, turn, node.Scale, node.Drop);
                }
            }

            private int Seed(string id)
            {
                unchecked
                {
                    uint hash = 2166136261;
                    foreach (char c in id) hash = (hash ^ c) * 16777619;
                    return (int)(hash ^ (uint)(_spec.Seed * 486187739));
                }
            }

            private void Scatter(MapNode node)
            {
                Vector2[] area = node.Outline?.ToArray() ?? MapGeometry.Corners(node.Rect.Value);
                Vector4 bounds = MapGeometry.BoundsOf(area);
                int wanted = node.Count ?? (int)Math.Min(1500, MathF.Abs(Triangulator.SignedArea(area)) * node.Density);

                var avoid = new List<(Vector2[] outline, float reach)>();
                var lines = new List<(List<Vector2> line, float reach)>();
                foreach (string id in node.Avoid)
                {
                    if (!_byId.TryGetValue(id, out MapNode other)) continue;
                    if (other.Type == "path") lines.Add((PathLine(other), other.Width.Value / 2 + 0.3f));
                    else if (other.Outline != null) avoid.Add((other.Outline.ToArray(), 0.3f));
                    else if (other.Rect != null) avoid.Add((MapGeometry.Corners(other.Rect.Value), 0.3f));
                    foreach (MapObject made in _result.Objects.Where(o => o.NodeId == id))
                        avoid.Add((MapGeometry.Corners(new Vector4(made.Bounds.Min.X, made.Bounds.Min.Y, made.Bounds.Max.X, made.Bounds.Max.Y)), 0.3f));
                }

                // Every node has its own generator, so editing one never moves another's items.
                var random = new Random(Seed(node.Id));
                var placed = new List<Vector2>();
                float total = node.Assets.Sum(a => a.Weight);
                for (int attempt = 0; attempt < wanted * 30 && placed.Count < wanted; attempt++)
                {
                    var p = new Vector2(MathHelper.Lerp(bounds.X, bounds.Z, (float)random.NextDouble()),
                        MathHelper.Lerp(bounds.Y, bounds.W, (float)random.NextDouble()));
                    if (!MapGeometry.Inside(area, p) || placed.Any(q => Vector2.DistanceSquared(p, q) < node.MinDistance * node.MinDistance))
                        continue;
                    if (avoid.Any(a => MapGeometry.Distance(a.outline, p) < a.reach)) continue;
                    if (lines.Any(l => Enumerable.Range(0, l.line.Count - 1).Any(i => MapGeometry.Distance(p, l.line[i], l.line[i + 1]) < l.reach)))
                        continue;

                    double pick = random.NextDouble() * total;
                    ScatterAsset asset = node.Assets.FirstOrDefault(a => (pick -= a.Weight) <= 0) ?? node.Assets[^1];
                    float scale = MathHelper.Lerp(node.ScaleRange.X, node.ScaleRange.Y, (float)random.NextDouble());
                    float turn = MathF.Round((float)random.NextDouble() * 360);
                    placed.Add(p);
                    Asset(node, asset.Asset, placed.Count.ToString(), new Vector3(p, node.Level), turn, new Vector3(scale), true);
                }
                if (placed.Count < wanted)
                    Warn(node, "count", "only " + placed.Count + " of " + wanted + " fit; use a smaller minDistance or a bigger area");
            }

            private void RoomContents()
            {
                foreach (MapRoom room in _result.Rooms)
                {
                    bool Within(Vector3 p) => p.Z >= room.Level - 0.1f && p.Z <= room.Level + room.Height + 0.1f &&
                                              MapGeometry.Inside(room.Outline, new Vector2(p.X, p.Y));
                    var contents = _result.Objects.Where(o => !o.Level && !o.Water && Within(o.Position)).Select(o => o.NodeId)
                        .Concat(_result.Lights.Where(l => l.Kind != "sun" && Within(l.Position)).Select(l => l.NodeId))
                        .Concat(_result.Spawns.Where(s => Within(s.Position)).Select(s => s.NodeId));
                    room.Contains.AddRange(contents.Distinct());
                }
            }
        }
    }

    /// <summary>A .sculpt file: height offsets on a terrain's grid, 16 bit, in millimetres.</summary>
    public sealed class SculptData
    {
        private const int Magic = 0x504C4353; // "SCLP"
        private const float Unit = 0.002f;

        public int Width, Depth;
        public short[] Values;

        public SculptData(int width, int depth)
        {
            Width = width;
            Depth = depth;
            Values = new short[(width + 1) * (depth + 1)];
        }

        public float Offset(int index) => Values[index] * Unit;

        public void Add(int index, float metres) =>
            Values[index] = (short)Math.Clamp(Values[index] + (int)MathF.Round(metres / Unit), short.MinValue, short.MaxValue);

        public byte[] Write()
        {
            var bytes = new byte[12 + Values.Length * 2];
            BitConverter.TryWriteBytes(bytes.AsSpan(0), Magic);
            BitConverter.TryWriteBytes(bytes.AsSpan(4), Width);
            BitConverter.TryWriteBytes(bytes.AsSpan(8), Depth);
            Buffer.BlockCopy(Values, 0, bytes, 12, Values.Length * 2);
            return bytes;
        }

        public static bool TryRead(byte[] bytes, out SculptData data)
        {
            data = null;
            if (bytes.Length < 12 || BitConverter.ToInt32(bytes, 0) != Magic) return false;
            int width = BitConverter.ToInt32(bytes, 4), depth = BitConverter.ToInt32(bytes, 8);
            if (width < 1 || depth < 1 || width > 512 || depth > 512 || bytes.Length != 12 + (width + 1) * (depth + 1) * 2) return false;
            data = new SculptData(width, depth);
            Buffer.BlockCopy(bytes, 12, data.Values, 0, data.Values.Length * 2);
            return true;
        }
    }
}
