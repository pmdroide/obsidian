using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    public sealed record MapIssue(string Severity, string Id, Vector3 Position, string Message, string Suggestion);

    /// <summary>
    /// Can a player use this map? Walks a grid over floors, stairs and terrain from the player spawn, and looks for
    /// the usual mistakes. Does not use NavGrid, which only sees the topmost surface.
    /// </summary>
    public static class MapCheck
    {
        private const float Radius = 0.35f;
        private const float BodyHeight = 1.8f;
        private const float StepHeight = 0.45f;
        private const float MaxDrop = 3;
        private const float CellSize = 0.2f;

        public static List<MapIssue> Run(MapBuildResult map)
        {
            var issues = new List<MapIssue>();
            if (!map.Ok) return issues;
            var walk = new Walker(map);

            MapSpawn player = map.Spawns.FirstOrDefault(s => s.Kind == "player");
            if (player == null)
            {
                if (map.Objects.Count > 0)
                    issues.Add(new MapIssue("info", null, Vector3.Zero, "there is no player spawn, so walking was not checked",
                        "add a node of type spawn"));
            }
            else if (walk.Blocked(new Vector2(player.Position.X, player.Position.Y), player.Position.Z))
                issues.Add(new MapIssue("error", player.NodeId, player.Position, "the player spawns inside something", "move the spawn to open floor"));
            else
            {
                walk.Flood(player.Position);
                foreach (MapRoom room in map.Rooms)
                    if (!Scenery(map, room) && !walk.Reached(room.Outline, room.Level))
                        issues.Add(new MapIssue("error", room.Id, Centre(room.Outline, room.Level),
                            "a player cannot get into this room", "add a door, or stairs up to its level"));
                foreach (MapZone zone in map.Zones)
                {
                    Vector2[] outline = MapGeometry.Corners(new Vector4(zone.Min.X, zone.Min.Y, zone.Max.X, zone.Max.Y));
                    if (!walk.Reached(outline, zone.Min.Z))
                        issues.Add(new MapIssue("warning", zone.NodeId, (zone.Min + zone.Max) / 2, "a player cannot reach this zone", "move it onto walkable ground"));
                }
                if (walk.Fall is { } fall)
                    issues.Add(new MapIssue("warning", null, fall, "a player can walk off the floor into nothing here",
                        "close the edge with a wall, or put terrain under it"));
            }

            Openings(map, issues);
            Props(map, issues);
            Rooms(map, issues);
            Stairs(map, issues);
            Ground(map, issues);
            Npcs(map, issues);
            return issues;
        }

        private static bool Scenery(MapBuildResult map, MapRoom room) => map.Spec.Nodes.FirstOrDefault(n => n.Id == room.Id)?.Scenery == true;

        /// <summary>Whether a player can walk between two points, and how far it is.</summary>
        public static (bool reachable, float distance) Walk(MapBuildResult map, Vector3 from, Vector3 to)
        {
            var walk = new Walker(map);
            float? distance = walk.Flood(from, to);
            return (distance != null, distance ?? 0);
        }

        private static Vector3 Centre(Vector2[] outline, float z) =>
            new Vector3(outline.Aggregate(Vector2.Zero, (a, b) => a + b) / outline.Length, z);

        private static void Openings(MapBuildResult map, List<MapIssue> issues)
        {
            foreach (MapOpening opening in map.Openings.Where(o => o.Type == "door"))
            {
                var middle = new Vector3((opening.From + opening.To) / 2, opening.Bottom);
                float width = Vector2.Distance(opening.From, opening.To), height = opening.Top - opening.Bottom;
                if (width < 0.8f || height < 1.9f)
                    issues.Add(new MapIssue("warning", opening.NodeId, middle,
                        "the door is " + width.ToString("0.##") + " x " + height.ToString("0.##") + " m; a player needs 0.8 x 1.9 m",
                        "set width 0.9 and height 2.1"));

                Vector2 along = Vector2.Normalize(opening.To - opening.From);
                Vector2 out_ = MapGeometry.Left(along) * (opening.Thickness / 2 + 0.4f);
                Vector2[] area = { opening.From - out_, opening.To - out_, opening.To + out_, opening.From + out_ };
                Vector4 box = MapGeometry.BoundsOf(area);
                foreach (MapObject prop in map.Objects.Where(o => !o.Level && !o.Water && o.NodeId != opening.NodeId))
                    if (prop.Bounds.Min.X < box.Z - 0.02f && prop.Bounds.Max.X > box.X + 0.02f &&
                        prop.Bounds.Min.Y < box.W - 0.02f && prop.Bounds.Max.Y > box.Y + 0.02f &&
                        prop.Bounds.Min.Z < opening.Top && prop.Bounds.Max.Z > opening.Bottom + StepHeight)
                        issues.Add(new MapIssue("warning", prop.NodeId, prop.Position, "stands in the way of '" + opening.NodeId + "'", "move it away from the door"));
            }
        }

        private static void Props(MapBuildResult map, List<MapIssue> issues)
        {
            var props = map.Objects.Where(o => !o.Level && !o.Water).ToList();
            var reported = new HashSet<(string, string)>();
            for (int i = 0; i < props.Count; i++)
            {
                MapObject a = props[i];
                if (a.Gap > 0.05f)
                    issues.Add(new MapIssue("warning", a.NodeId, a.Position, "floats " + a.Gap.ToString("0.##") + " m above the ground", "set drop to true"));
                for (int j = i + 1; j < props.Count; j++)
                {
                    MapObject b = props[j];
                    // Items of one scatter keep their own distance; frames belong to their openings.
                    if (a.NodeId == b.NodeId && a.Part.Length > 0) continue;
                    float x = Math.Min(a.Bounds.Max.X, b.Bounds.Max.X) - Math.Max(a.Bounds.Min.X, b.Bounds.Min.X);
                    float y = Math.Min(a.Bounds.Max.Y, b.Bounds.Max.Y) - Math.Max(a.Bounds.Min.Y, b.Bounds.Min.Y);
                    float z = Math.Min(a.Bounds.Max.Z, b.Bounds.Max.Z) - Math.Max(a.Bounds.Min.Z, b.Bounds.Min.Z);
                    if (x <= 0 || y <= 0 || z <= 0) continue;
                    float smaller = Math.Min(Volume(a.Bounds), Volume(b.Bounds));
                    if (x * y * z > smaller * 0.3f && reported.Add((a.NodeId, b.NodeId)))
                        issues.Add(new MapIssue("warning", b.NodeId, b.Position, "overlaps '" + a.NodeId + "'", "move one of them"));
                }
            }
        }

        private static float Volume(BoundingBox box)
        {
            Vector3 size = box.Max - box.Min;
            return Math.Max(size.X * size.Y * size.Z, 1e-6f);
        }

        private static void Rooms(MapBuildResult map, List<MapIssue> issues)
        {
            foreach (MapRoom room in map.Rooms)
            {
                MapNode node = map.Spec.Nodes.FirstOrDefault(n => n.Id == room.Id);
                Vector3 centre = Centre(room.Outline, room.Level);
                if (node?.Scenery == true) continue;
                if (room.Doors.Count == 0 && node?.Walls == null)
                    issues.Add(new MapIssue("warning", room.Id, centre, "the room has no door", "add a door or an opening"));
                bool lit = map.Lights.Any(l => l.Kind != "sun" && l.Position.Z >= room.Level && l.Position.Z <= room.Level + room.Height + 0.1f &&
                                               MapGeometry.Inside(room.Outline, new Vector2(l.Position.X, l.Position.Y)));
                if (!lit && node?.HasCeiling != false)
                    issues.Add(new MapIssue("warning", room.Id, centre, "the room has no light", "add a light with \"in\": \"" + room.Id + "\""));
            }
        }

        private static void Stairs(MapBuildResult map, List<MapIssue> issues)
        {
            foreach (MapStairs stairs in map.Stairs)
            {
                float run = Vector2.Distance(new Vector2(stairs.From.X, stairs.From.Y), new Vector2(stairs.To.X, stairs.To.Y));
                float angle = MathHelper.ToDegrees(MathF.Atan2(stairs.To.Z - stairs.From.Z, run));
                if (angle > 40.5f)
                    issues.Add(new MapIssue("warning", stairs.NodeId, stairs.From, "the stairs are " + angle.ToString("0") + " degrees steep (at most 40)",
                        "make the run at least " + ((stairs.To.Z - stairs.From.Z) * 1.2f).ToString("0.#") + " m"));
            }
        }

        private static void Ground(MapBuildResult map, List<MapIssue> issues)
        {
            if (map.Terrains.Count == 0) return;
            foreach (var floor in map.Slabs.Where(s => !s.Ceiling).GroupBy(s => s.NodeId))
                foreach (MapSlab slab in floor)
                {
                    Vector4 box = MapGeometry.BoundsOf(slab.Outline);
                    Vector3? poke = null;
                    for (float x = box.X + 0.2f; x < box.Z && poke == null; x += 0.5f)
                        for (float y = box.Y + 0.2f; y < box.W && poke == null; y += 0.5f)
                            if (MapGeometry.Inside(slab.Outline, new Vector2(x, y)) && map.TerrainAt(x, y) is { } z && z > slab.Top + 0.02f)
                                poke = new Vector3(x, y, z);
                    if (poke == null) continue;
                    issues.Add(new MapIssue("warning", floor.Key, poke.Value, "the terrain pokes through this floor",
                        "add a flatten feature under it, or raise the floor"));
                    break;
                }
        }

        private static void Npcs(MapBuildResult map, List<MapIssue> issues)
        {
            foreach (MapObject made in map.Objects.Where(o => o.Components.Any(c => c.TryGetProperty("type", out var t) && t.GetString()?.Contains("Npc", StringComparison.OrdinalIgnoreCase) == true)))
            {
                bool roofed = map.Slabs.Any(s => s.Top - s.Thickness > made.Position.Z + 0.5f &&
                                                 MapGeometry.Inside(s.Outline, new Vector2(made.Position.X, made.Position.Y)));
                if (roofed)
                    issues.Add(new MapIssue("warning", made.NodeId, made.Position,
                        "NPCs cannot navigate here (NavGrid sees only the topmost surface)", "keep NPCs on open ground"));
            }
        }

        private sealed class Walker
        {
            private readonly MapBuildResult _map;
            private readonly Vector2 _origin;
            private readonly float _cell;
            private readonly int _width, _depth;
            // Solids and surfaces by square metre, so a step only looks at what is near.
            private readonly Dictionary<(int, int), List<int>> _walls = new Dictionary<(int, int), List<int>>();
            private readonly Dictionary<(int, int), List<int>> _slabs = new Dictionary<(int, int), List<int>>();
            private readonly Dictionary<(int, int), List<int>> _props = new Dictionary<(int, int), List<int>>();
            private readonly List<MapObject> _solid;
            private readonly Dictionary<(int x, int y, int z), float> _seen = new Dictionary<(int, int, int), float>();
            public Vector3? Fall;

            public Walker(MapBuildResult map)
            {
                _map = map;
                _solid = map.Objects.Where(o => !o.Level && !o.Water && o.Bounds.Max.Z - o.Bounds.Min.Z > StepHeight).ToList();
                var min = new Vector2(float.MaxValue);
                var max = new Vector2(float.MinValue);
                void Grow(float x, float y)
                {
                    min = Vector2.Min(min, new Vector2(x, y));
                    max = Vector2.Max(max, new Vector2(x, y));
                }
                foreach (MapObject o in map.Objects) { Grow(o.Bounds.Min.X, o.Bounds.Min.Y); Grow(o.Bounds.Max.X, o.Bounds.Max.Y); }
                if (map.Objects.Count == 0) min = max = Vector2.Zero;
                _origin = min - new Vector2(1);
                Vector2 extent = max - min + new Vector2(2);
                _cell = Math.Max(CellSize, Math.Max(extent.X, extent.Y) / 1500);
                _width = (int)MathF.Ceiling(extent.X / _cell);
                _depth = (int)MathF.Ceiling(extent.Y / _cell);

                for (int i = 0; i < map.Walls.Count; i++) Index(_walls, MapGeometry.BoundsOf(map.Walls[i].Footprint), i);
                for (int i = 0; i < map.Slabs.Count; i++) Index(_slabs, MapGeometry.BoundsOf(map.Slabs[i].Outline), i);
                for (int i = 0; i < _solid.Count; i++)
                    Index(_props, new Vector4(_solid[i].Bounds.Min.X, _solid[i].Bounds.Min.Y, _solid[i].Bounds.Max.X, _solid[i].Bounds.Max.Y), i);
            }

            private static void Index(Dictionary<(int, int), List<int>> into, Vector4 box, int item)
            {
                for (int x = (int)MathF.Floor(box.X - Radius); x <= (int)MathF.Floor(box.Z + Radius); x++)
                    for (int y = (int)MathF.Floor(box.Y - Radius); y <= (int)MathF.Floor(box.W + Radius); y++)
                    {
                        if (!into.TryGetValue((x, y), out List<int> list)) into[(x, y)] = list = new List<int>();
                        list.Add(item);
                    }
            }

            private static IEnumerable<int> Near(Dictionary<(int, int), List<int>> index, Vector2 p) =>
                index.TryGetValue(((int)MathF.Floor(p.X), (int)MathF.Floor(p.Y)), out List<int> list) ? list : Enumerable.Empty<int>();

            private bool InOpening(Vector2 p, float z)
            {
                foreach (MapOpening opening in _map.Openings)
                {
                    if (opening.Bottom > z + StepHeight || opening.Top < z + BodyHeight) continue;
                    Vector2 delta = opening.To - opening.From;
                    float length = delta.Length();
                    Vector2 along = delta / length;
                    float u = Vector2.Dot(p - opening.From, along);
                    float side = MathF.Abs(MapGeometry.Cross(along, p - opening.From));
                    if (u >= Math.Min(Radius, length / 2) - 0.001f && u <= length - Math.Min(Radius, length / 2) + 0.001f &&
                        side <= opening.Thickness / 2 + Radius + 0.05f && length >= Radius * 2)
                        return true;
                }
                return false;
            }

            public bool Blocked(Vector2 p, float z)
            {
                float low = z + StepHeight, high = z + BodyHeight;
                if (!InOpening(p, z))
                    foreach (int i in Near(_walls, p))
                    {
                        MapWall wall = _map.Walls[i];
                        if (wall.Bottom < high && wall.Top > low && MapGeometry.Distance(wall.Footprint, p) < Radius) return true;
                    }
                foreach (int i in Near(_slabs, p))
                {
                    MapSlab slab = _map.Slabs[i];
                    if (slab.Top - slab.Thickness < high && slab.Top > low && MapGeometry.Distance(slab.Outline, p) < Radius) return true;
                }
                foreach (int i in Near(_props, p))
                {
                    BoundingBox box = _solid[i].Bounds;
                    if (box.Min.Z >= high || box.Max.Z <= low) continue;
                    float dx = Math.Max(Math.Max(box.Min.X - p.X, p.X - box.Max.X), 0);
                    float dy = Math.Max(Math.Max(box.Min.Y - p.Y, p.Y - box.Max.Y), 0);
                    if (dx * dx + dy * dy < Radius * Radius) return true;
                }
                return false;
            }

            // The highest surface a player at height "from" can step or drop onto.
            private float? Surface(Vector2 p, float from, out bool anything)
            {
                float? best = null;
                bool found = false;
                void Try(float z)
                {
                    found = true;
                    if (z <= from + StepHeight && z >= from - MaxDrop && (best == null || z > best)) best = z;
                }
                foreach (int i in Near(_slabs, p))
                    if (MapGeometry.Inside(_map.Slabs[i].Outline, p)) Try(_map.Slabs[i].Top);
                foreach (MapStairs stairs in _map.Stairs)
                {
                    var a = new Vector2(stairs.From.X, stairs.From.Y);
                    var b = new Vector2(stairs.To.X, stairs.To.Y);
                    float run = Vector2.Distance(a, b);
                    Vector2 along = (b - a) / run;
                    float u = Vector2.Dot(p - a, along);
                    if (u < -0.05f || u > run + 0.05f || MathF.Abs(MapGeometry.Cross(along, p - a)) > stairs.Width / 2) continue;
                    float t = Math.Clamp(u / run, 0, 1);
                    if (!stairs.Ramp) t = Math.Clamp(MathF.Ceiling(t * stairs.Steps) / stairs.Steps, 0, 1);
                    Try(MathHelper.Lerp(stairs.From.Z, stairs.To.Z, t));
                }
                if (_map.TerrainAt(p.X, p.Y) is { } ground) Try(ground);
                anything = found;
                return best;
            }

            private (int, int) CellOf(Vector2 p) => ((int)((p.X - _origin.X) / _cell), (int)((p.Y - _origin.Y) / _cell));
            private Vector2 At(int x, int y) => _origin + new Vector2(x + 0.5f, y + 0.5f) * _cell;

            /// <summary>Breadth-first from a point; returns the walking distance to <paramref name="goal"/> if reached.</summary>
            public float? Flood(Vector3 start, Vector3? goal = null)
            {
                var (sx, sy) = CellOf(new Vector2(start.X, start.Y));
                var queue = new Queue<(int x, int y, float z, float walked)>();
                float z0 = Surface(new Vector2(start.X, start.Y), start.Z, out _) ?? start.Z;
                queue.Enqueue((sx, sy, z0, 0));
                _seen[(sx, sy, (int)MathF.Round(z0 * 4))] = z0;

                while (queue.Count > 0 && _seen.Count < 3_000_000)
                {
                    var (x, y, z, walked) = queue.Dequeue();
                    if (goal is { } g && Vector2.Distance(At(x, y), new Vector2(g.X, g.Y)) <= 0.6f && MathF.Abs(g.Z - z) < 1.2f)
                        return walked;
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int nx = x + dx, ny = y + dy;
                        if (nx < 0 || ny < 0 || nx >= _width || ny >= _depth) continue;
                        Vector2 p = At(nx, ny);
                        float? next = Surface(p, z, out bool anything);
                        if (next == null)
                        {
                            // The edge of the ground is the edge of the world; walking off a floor into nothing is a hole.
                            Vector2 here = At(x, y);
                            bool onGround = _map.TerrainAt(here.X, here.Y) is { } below && MathF.Abs(below - z) < 0.05f;
                            if (!anything && !onGround && Fall == null && !Blocked(p, z)) Fall = new Vector3(p, z);
                            continue;
                        }
                        var key = (nx, ny, (int)MathF.Round(next.Value * 4));
                        if (_seen.ContainsKey(key) || Blocked(p, next.Value)) continue;
                        _seen[key] = next.Value;
                        queue.Enqueue((nx, ny, next.Value, walked + _cell));
                    }
                }
                return null;
            }

            public bool Reached(Vector2[] outline, float level) => _seen.Any(s =>
                MathF.Abs(s.Value - level) < 1 && MapGeometry.Inside(outline, At(s.Key.x, s.Key.y)));
        }
    }
}
