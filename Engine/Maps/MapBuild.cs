using System.Text.Json;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>What the compiler needs from outside the map file. Everything is optional.</summary>
    public sealed class MapSources
    {
        /// <summary>Local bounds of "model:x", "prefab:x" or "structure:x", or null when it does not exist.</summary>
        public Func<string, BoundingBox?> Bounds = _ => null;
        /// <summary>The bytes of a Content-relative file, or null.</summary>
        public Func<string, byte[]> ReadFile = _ => null;
    }

    /// <summary>A generated gameobject or light: its node, and whether a viewport move or delete can go back to the file.</summary>
    public readonly record struct MapEntry(string NodeId, bool Follows);

    /// <summary>What a map operation did. <see cref="Error"/> is set when nothing was applied.</summary>
    public sealed record MapReport(bool Ok, string Error, string MapPath, string Text, MapBuildResult Build, int Changed)
    {
        private IReadOnlyList<MapIssue> _issues;

        /// <summary>
        /// The playability check, run when first asked for: it takes much longer than applying an edit, so ask off
        /// the game thread.
        /// </summary>
        public IReadOnlyList<MapIssue> Issues => _issues ??= Build?.Ok == true ? MapCheck.Run(Build) : Array.Empty<MapIssue>();

        public static MapReport Failed(string error) => new MapReport(false, error, null, null, null, 0);

        public static MapReport Of(MapBuildResult map, string path, string text, int changed) =>
            new MapReport(map.Ok, map.Ok ? null : string.Join("; ", map.Errors.Take(5)), path, text, map, changed);
    }

    /// <summary>What an assistant needs to know to arrange an asset: metres around its origin.</summary>
    public sealed record AssetDescription(string Asset, string Type, bool Found, float[] Size, float[] Min, float[] Max,
        string Pivot, int? Triangles);

    /// <summary>Where the camera stands and what it looks at for a picture of the scene.</summary>
    public sealed record ViewCaptureRequest(Microsoft.Xna.Framework.Vector3 Position, Microsoft.Xna.Framework.Vector3 Target);

    /// <summary>One gameobject the map makes: either a mesh (relative to <see cref="Position"/>) or an asset.</summary>
    public sealed class MapObject
    {
        public string NodeId;
        /// <summary>"walls", "floor", "steps", "17" (the 17th copy); empty for the node's only object.</summary>
        public string Part = "";
        public string Key => Part.Length == 0 ? NodeId : NodeId + (char.IsDigit(Part[0]) ? "#" : "/") + Part;

        public GenMesh Mesh;
        public string Asset;
        public Vector3 Position;
        /// <summary>Degrees about Z.</summary>
        public float RotateZ;
        public Vector3 Scale = Vector3.One;
        public string Material;
        /// <summary>Level geometry: static physics and lightmapped.</summary>
        public bool Level;
        public bool Water;
        /// <summary>A grey box standing in for an asset that does not exist yet.</summary>
        public bool Missing;
        /// <summary>How far a prop placed without "drop" hangs above what is under it.</summary>
        public float Gap;
        public List<JsonElement> Components = new List<JsonElement>();
        public BoundingBox Bounds;
    }

    public sealed record MapLight(string NodeId, string Kind, Vector3 Position, Vector3 Target, Color Color, float Intensity,
        float Radius, float Angle, bool Shadows);

    public sealed record MapZone(string NodeId, Vector3 Min, Vector3 Max, string Script, List<JsonElement> Components);

    public sealed record MapSpawn(string NodeId, string Kind, Vector3 Position, string Facing, bool Camera = true);

    /// <summary>A piece of wall between two junctions: its ground outline and heights.</summary>
    public sealed record MapWall(string NodeId, Vector2[] Footprint, float Bottom, float Top, float Level);

    public sealed record MapOpening(string NodeId, string Type, Vector2 From, Vector2 To, float Bottom, float Top,
        float Thickness, float Level, IReadOnlyList<string> Rooms);

    /// <summary>A walkable slab; <see cref="Holes"/> are cut out of it.</summary>
    public sealed record MapSlab(string NodeId, Vector2[] Outline, float Top, float Thickness, bool Ceiling);

    public sealed record MapStairs(string NodeId, Vector3 From, Vector3 To, float Width, bool Ramp, int Steps);

    public sealed class MapRoom
    {
        public string Id { get; set; }
        public Vector2[] Outline;
        public float Level { get; set; }
        public float Height { get; set; }
        public float Area { get; set; }
        public List<string> Doors { get; } = new List<string>();
        public List<string> Windows { get; } = new List<string>();
        public List<string> Contains { get; } = new List<string>();
    }

    public sealed class MapBuildResult
    {
        public MapSpec Spec;
        public readonly List<SpecIssue> Errors = new List<SpecIssue>();
        public readonly List<SpecIssue> Warnings = new List<SpecIssue>();
        public readonly List<MapObject> Objects = new List<MapObject>();
        public readonly List<MapLight> Lights = new List<MapLight>();
        public readonly List<MapZone> Zones = new List<MapZone>();
        public readonly List<MapSpawn> Spawns = new List<MapSpawn>();
        public readonly List<MapRoom> Rooms = new List<MapRoom>();
        public readonly List<MapWall> Walls = new List<MapWall>();
        public readonly List<MapOpening> Openings = new List<MapOpening>();
        public readonly List<MapSlab> Slabs = new List<MapSlab>();
        public readonly List<MapStairs> Stairs = new List<MapStairs>();
        public readonly List<MapTerrain> Terrains = new List<MapTerrain>();

        public bool Ok => Errors.Count == 0;
        public int Triangles => Objects.Sum(o => o.Mesh?.TriangleCount ?? 0);

        /// <summary>The ground height of the terrain at a point, or null outside every terrain.</summary>
        public float? TerrainAt(float x, float y)
        {
            float? best = null;
            foreach (MapTerrain terrain in Terrains)
                if (terrain.HeightAt(x, y) is { } z && (best == null || z > best)) best = z;
            return best;
        }
    }

    /// <summary>A height field. Heights are world Z at the grid corners.</summary>
    public sealed class MapTerrain
    {
        public string NodeId;
        public Vector2 Origin;
        public float Cell;
        public int Width, Depth;
        public float[] Heights;

        public float Height(int x, int y) => Heights[y * (Width + 1) + x];

        public float? HeightAt(float x, float y)
        {
            float u = (x - Origin.X) / Cell, v = (y - Origin.Y) / Cell;
            if (u < 0 || v < 0 || u > Width || v > Depth) return null;
            int i = Math.Min((int)u, Width - 1), j = Math.Min((int)v, Depth - 1);
            float fu = u - i, fv = v - j;
            // Matches the triangle split of the mesh: the diagonal runs from (0,0) to (1,1).
            return fu >= fv
                ? Height(i, j) + (Height(i + 1, j) - Height(i, j)) * fu + (Height(i + 1, j + 1) - Height(i + 1, j)) * fv
                : Height(i, j) + (Height(i + 1, j + 1) - Height(i, j + 1)) * fu + (Height(i, j + 1) - Height(i, j)) * fv;
        }
    }
}
