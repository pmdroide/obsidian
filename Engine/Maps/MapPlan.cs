using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    public enum PlanKind { Terrain, Water, Path, Floor, Room, Zone, Stairs, Wall, Door, Window, Opening, Prop, Light, Spawn }

    /// <summary>One shape of the top view. <see cref="Points"/> is closed unless the kind is a line.</summary>
    public sealed record PlanShape(PlanKind Kind, string NodeId, Vector2[] Points, float Level, float Radius = 0,
        string Text = null, bool Below = false);

    /// <summary>
    /// The top view of one level, as 2D shapes. The Map Editor and the plan pictures for assistants both draw this,
    /// so both see the same map.
    /// </summary>
    public static class MapPlan
    {
        public static List<float> Levels(MapBuildResult map)
        {
            var levels = map.Rooms.Select(r => r.Level).Concat(map.Walls.Select(w => w.Level))
                .Concat(map.Spec.Levels.Values).Append(0).Select(l => MathF.Round(l, 2)).Distinct().OrderBy(l => l).ToList();
            return levels;
        }

        public static List<PlanShape> Build(MapBuildResult map, float level)
        {
            var shapes = new List<PlanShape>();
            bool Here(float z) => z > level - 0.5f && z < level + 2.5f;
            float below = Levels(map).Where(l => l < level - 0.5f).DefaultIfEmpty(float.NaN).Max();

            foreach (MapTerrain terrain in map.Terrains) Contours(shapes, terrain);

            foreach (MapObject water in map.Objects.Where(o => o.Water))
                shapes.Add(new PlanShape(PlanKind.Water, water.NodeId, Box(water.Bounds), level));
            foreach (MapNode path in Nodes(map.Spec.Nodes).Where(n => n.Type == "path" && n.Points != null))
                shapes.Add(new PlanShape(PlanKind.Path, path.Id, path.Points.ToArray(), level, path.Width.Value / 2));

            foreach (MapSlab slab in map.Slabs.Where(s => !s.Ceiling && Here(s.Top)))
                shapes.Add(new PlanShape(PlanKind.Floor, slab.NodeId, slab.Outline, slab.Top));
            foreach (MapRoom room in map.Rooms.Where(r => Here(r.Level)))
                shapes.Add(new PlanShape(PlanKind.Room, room.Id, room.Outline, room.Level,
                    Text: room.Id + "  " + room.Area.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " m2"));
            foreach (MapZone zone in map.Zones.Where(z => Here(z.Min.Z)))
                shapes.Add(new PlanShape(PlanKind.Zone, zone.NodeId,
                    MapGeometry.Corners(new Vector4(zone.Min.X, zone.Min.Y, zone.Max.X, zone.Max.Y)), zone.Min.Z, Text: zone.NodeId));
            foreach (MapStairs stairs in map.Stairs.Where(s => Here(s.From.Z) || Here(s.To.Z - 0.6f)))
                shapes.Add(new PlanShape(PlanKind.Stairs, stairs.NodeId,
                    new[] { new Vector2(stairs.From.X, stairs.From.Y), new Vector2(stairs.To.X, stairs.To.Y) },
                    stairs.From.Z, stairs.Width / 2, stairs.Steps.ToString()));

            foreach (MapWall wall in map.Walls)
                if (Here(wall.Level)) shapes.Add(new PlanShape(PlanKind.Wall, wall.NodeId, wall.Footprint, wall.Level));
                else if (MathF.Abs(wall.Level - below) < 0.5f)
                    shapes.Add(new PlanShape(PlanKind.Wall, wall.NodeId, wall.Footprint, wall.Level, Below: true));
            foreach (MapOpening opening in map.Openings.Where(o => Here(o.Level)))
            {
                PlanKind kind = opening.Type == "door" ? PlanKind.Door : opening.Type == "window" ? PlanKind.Window : PlanKind.Opening;
                shapes.Add(new PlanShape(kind, opening.NodeId, new[] { opening.From, opening.To }, opening.Level, opening.Thickness / 2));
            }

            foreach (MapObject prop in map.Objects.Where(o => !o.Level && !o.Water && Here(o.Position.Z)))
                shapes.Add(new PlanShape(PlanKind.Prop, prop.NodeId, Box(prop.Bounds), prop.Position.Z, Text: prop.NodeId));
            foreach (MapLight light in map.Lights.Where(l => l.Kind != "sun" && Here(l.Position.Z - 0.5f)))
                shapes.Add(new PlanShape(PlanKind.Light, light.NodeId, new[] { new Vector2(light.Position.X, light.Position.Y) },
                    light.Position.Z, light.Radius, light.NodeId));
            foreach (MapSpawn spawn in map.Spawns.Where(s => Here(s.Position.Z)))
                shapes.Add(new PlanShape(PlanKind.Spawn, spawn.NodeId, new[] { new Vector2(spawn.Position.X, spawn.Position.Y) },
                    spawn.Position.Z, 0.35f, spawn.NodeId + " " + spawn.Facing));
            return shapes;
        }

        private static Vector2[] Box(BoundingBox b) => MapGeometry.Corners(new Vector4(b.Min.X, b.Min.Y, b.Max.X, b.Max.Y));

        private static IEnumerable<MapNode> Nodes(IEnumerable<MapNode> nodes) =>
            nodes.SelectMany(n => new[] { n }.Concat(Nodes(n.Children)));

        // A line wherever the ground crosses a whole metre.
        private static void Contours(List<PlanShape> shapes, MapTerrain terrain)
        {
            shapes.Add(new PlanShape(PlanKind.Terrain, terrain.NodeId, MapGeometry.Corners(new Vector4(terrain.Origin.X, terrain.Origin.Y,
                terrain.Origin.X + terrain.Width * terrain.Cell, terrain.Origin.Y + terrain.Depth * terrain.Cell)), 0));
            for (int y = 0; y < terrain.Depth; y++)
                for (int x = 0; x < terrain.Width; x++)
                {
                    var p = new[] { new Vector2(x, y), new Vector2(x + 1, y), new Vector2(x + 1, y + 1), new Vector2(x, y + 1) };
                    float[] h = { terrain.Height(x, y), terrain.Height(x + 1, y), terrain.Height(x + 1, y + 1), terrain.Height(x, y + 1) };
                    for (float level = MathF.Floor(h.Min()) + 1; level <= h.Max(); level++)
                    {
                        var cross = new List<Vector2>();
                        for (int i = 0; i < 4; i++)
                        {
                            float a = h[i], b = h[(i + 1) % 4];
                            if (a < level != b < level)
                                cross.Add(terrain.Origin + Vector2.Lerp(p[i], p[(i + 1) % 4], (level - a) / (b - a)) * terrain.Cell);
                        }
                        if (cross.Count >= 2)
                            shapes.Add(new PlanShape(PlanKind.Terrain, terrain.NodeId, new[] { cross[0], cross[1] }, level));
                    }
                }
        }
    }
}
