using System.Text.Json;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>A parsed .omap (Docs/Agent/Map_Authoring.md). Metres, Z up; formulas are already evaluated.</summary>
    public sealed class MapSpec
    {
        public const int CurrentVersion = 1;
        public const string Extension = ".omap";

        public string Name = "map";
        public int Seed = 1;
        public readonly Dictionary<string, float> Levels = new Dictionary<string, float>(StringComparer.Ordinal);
        public readonly Dictionary<string, ModelMaterialSpec> Materials = new Dictionary<string, ModelMaterialSpec>(StringComparer.Ordinal);

        public float WallHeight = 3;
        public float WallThickness = 0.2f;
        public string WallMaterial;
        public string FloorMaterial;
        public string CeilingMaterial;

        public readonly List<MapNode> Nodes = new List<MapNode>();
    }

    public sealed class ScatterAsset
    {
        public string Asset;
        public float Weight = 1;
    }

    public sealed class TerrainFeature
    {
        public string Kind;
        public Vector2 At;
        public float Radius = 5;
        public float Height = 1;
        public float Falloff = 2;
        public float Scale = 10;
        public Vector4 Rect;
        public readonly List<Vector2> Points = new List<Vector2>();
    }

    /// <summary>One node. Which fields count depends on <see cref="Type"/>.</summary>
    public sealed class MapNode
    {
        public string Id;
        public string Type;
        public string Name;
        /// <summary>JSON path in the source, for error messages.</summary>
        public string Path;
        /// <summary>Position in the file; the first room owns a shared wall.</summary>
        public int Order;
        public float Level;
        public bool Locked;
        public readonly List<string> Tags = new List<string>();
        /// <summary>Components in the scene's record format.</summary>
        public readonly List<JsonElement> Components = new List<JsonElement>();

        /// <summary>x0, y0, x1, y1 with x0 &lt; x1 and y0 &lt; y1.</summary>
        public Vector4? Rect;
        /// <summary>Counter-clockwise.</summary>
        public List<Vector2> Outline;
        public List<Vector2> Points;
        public float? Height;
        public float? Thickness;
        public bool Closed;

        public string Wall;
        public string Floor;
        public string Ceiling;
        public bool HasCeiling = true;
        public List<string> Walls;
        public string Material;

        // Openings.
        public string In;
        public string Side;
        public int? SideIndex;
        public string[] Between;
        public string On;
        public int Segment;
        public float At = 0.5f;
        public float? Offset;
        public float? Width;
        public float Sill;
        public string Asset;

        // Stairs.
        public Vector3 From;
        public Vector3 To;
        public float Step = 0.18f;

        // Placing.
        public Vector3? Size;
        public Vector2? Position;
        public float? Z;
        public float Rotate;
        public Vector3 Scale = Vector3.One;
        public Vector2 ScaleRange = Vector2.One;
        public bool Drop = true;
        public string Against;
        public int ArrayCount = 1;
        public Vector3 ArrayOffset;
        public string Structure;
        /// <summary>A structure's "at" is its least corner ("corner") or the middle of its footprint ("centre").</summary>
        public string Anchor = "corner";
        /// <summary>A player spawn that moves the scene's camera there.</summary>
        public bool Camera = true;
        /// <summary>A room nobody has to reach.</summary>
        public bool Scenery;
        /// <summary>"gable", or null for a flat top.</summary>
        public string Roof;
        public float RoofHeight = 1.5f;

        // Terrain and paths.
        public float Cell = 1;
        public readonly List<TerrainFeature> Features = new List<TerrainFeature>();
        public string SlopeMaterial;
        public float SlopeAngle = 40;
        public string Sculpt;
        public bool Smooth;
        public bool FlattenTerrain;
        public float Surface;
        public float Depth = 1;

        // Scatter.
        public readonly List<ScatterAsset> Assets = new List<ScatterAsset>();
        public int? Count;
        public float Density;
        public float MinDistance = 1;
        public bool AlignToSlope;
        public readonly List<string> Avoid = new List<string>();

        // Lights, zones and spawns.
        public string Kind;
        public Color Color = Color.White;
        public float Intensity = 5;
        public float Radius = 8;
        public float Angle = 45;
        public Vector3? Target;
        public bool Shadows;
        public string Script;
        public string Facing;

        // Groups.
        public readonly List<MapNode> Children = new List<MapNode>();
        public string Use;
    }
}
