using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>Where the nodes of a built map are, by id. For the map tools of the editor and the command line.</summary>
    public static class MapPlaces
    {
        /// <summary>Each node's box seen from above and the height it stands at.</summary>
        public static Dictionary<string, (Vector4 box, float level)> Of(MapBuildResult map)
        {
            var places = new Dictionary<string, (Vector4 box, float level)>(StringComparer.Ordinal);
            void Add(string nodeId, float x0, float y0, float x1, float y1, float z)
            {
                // "house/door" is also the child "door" and part of the group "house".
                var keys = new List<string> { nodeId };
                if (nodeId.Contains('/')) keys.AddRange(nodeId.Split('/'));
                foreach (string key in keys)
                    places[key] = places.TryGetValue(key, out var p)
                        ? (new Vector4(Math.Min(p.box.X, x0), Math.Min(p.box.Y, y0), Math.Max(p.box.Z, x1), Math.Max(p.box.W, y1)), Math.Min(p.level, z))
                        : (new Vector4(x0, y0, x1, y1), z);
            }
            void Outline(string nodeId, Vector2[] points, float z)
            {
                Vector4 b = MapGeometry.BoundsOf(points);
                Add(nodeId, b.X, b.Y, b.Z, b.W, z);
            }
            foreach (MapRoom room in map.Rooms) Outline(room.Id, room.Outline, room.Level);
            foreach (MapWall wall in map.Walls) Outline(wall.NodeId, wall.Footprint, wall.Level);
            foreach (MapOpening o in map.Openings) Outline(o.NodeId, new[] { o.From, o.To }, o.Level);
            foreach (MapSlab s in map.Slabs.Where(s => !s.Ceiling)) Outline(s.NodeId, s.Outline, s.Top);
            foreach (MapStairs s in map.Stairs) Outline(s.NodeId, new[] { new Vector2(s.From.X, s.From.Y), new Vector2(s.To.X, s.To.Y) }, s.From.Z);
            foreach (MapObject o in map.Objects) Add(o.NodeId, o.Bounds.Min.X, o.Bounds.Min.Y, o.Bounds.Max.X, o.Bounds.Max.Y, o.Bounds.Min.Z);
            foreach (MapZone z in map.Zones) Add(z.NodeId, z.Min.X, z.Min.Y, z.Max.X, z.Max.Y, z.Min.Z);
            foreach (MapSpawn s in map.Spawns) Add(s.NodeId, s.Position.X, s.Position.Y, s.Position.X, s.Position.Y, s.Position.Z);
            foreach (MapLight l in map.Lights.Where(l => l.Kind != "sun"))
                Add(l.NodeId, l.Position.X, l.Position.Y, l.Position.X, l.Position.Y, l.Position.Z);
            return places;
        }

        /// <summary>A node's middle first, then spots around inside it; null when no node of that id builds anything.</summary>
        public static List<Vector3> Spots(MapBuildResult map, string nodeId)
        {
            if (!Of(map).TryGetValue(nodeId, out var place)) return null;
            var spots = new List<Vector3>();
            foreach (float fx in new[] { 0.5f, 0.2f, 0.8f })
                foreach (float fy in new[] { 0.5f, 0.2f, 0.8f })
                    spots.Add(new Vector3(MathHelper.Lerp(place.box.X, place.box.Z, fx), MathHelper.Lerp(place.box.Y, place.box.W, fy), place.level));
            return spots;
        }

        /// <summary>Whether a player can walk from one set of spots to another. Something may stand on the middle of a
        /// room, so a node is reached when any spot of it is.</summary>
        public static (bool reachable, float distance) Walk(MapBuildResult map, List<Vector3> from, List<Vector3> to) =>
            from.Take(3).SelectMany(a => to.Select(b => MapCheck.Walk(map, a, b))).FirstOrDefault(w => w.reachable);
    }
}
