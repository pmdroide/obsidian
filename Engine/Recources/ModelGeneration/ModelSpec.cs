using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>A parsed .omodel (Docs/Agent/Model_Authoring.md). Formulas are already evaluated.</summary>
    public sealed class ModelSpec
    {
        public const int CurrentVersion = 1;
        public const string Extension = ".omodel";
        public const string DefaultMaterial = "default";

        public string Name = "model";
        public string Key = "model";
        public ModelPivot Pivot = ModelPivot.Base;
        public float SmoothAngle = 30;
        public readonly List<KeyValuePair<string, float>> Params = new List<KeyValuePair<string, float>>();
        public readonly Dictionary<string, ModelMaterialSpec> Materials = new Dictionary<string, ModelMaterialSpec>();
        public readonly List<PartSpec> Parts = new List<PartSpec>();
        /// <summary>The "texture" block, or null.</summary>
        public TextureSpec Texture;
        /// <summary>The "rig" block, or null.</summary>
        public RigSpec Rig;
        public List<ClipSpec> Clips = new List<ClipSpec>();
    }

    public enum ModelPivot { Base, Center, Origin }

    public sealed class ModelMaterialSpec
    {
        public Color Color = new Color(128, 128, 128);
        public float Roughness = 0.6f;
        public float Metallic;
        /// <summary>Glow, 0 to 8. Map materials only.</summary>
        public float Emissive;
        /// <summary>Content-relative .mat file whose values win over the three above, or null.</summary>
        public string Mat;
        /// <summary>Layers for every part that uses this material, under the part's own.</summary>
        public readonly List<PaintLayer> Paint = new List<PaintLayer>();
    }

    public sealed class PartSpec
    {
        public string Name;
        /// <summary>Null for a group (a part with children and no shape).</summary>
        public string Shape;
        /// <summary>JSON path in the source, for error messages.</summary>
        public string Path;

        public Vector3 Position;
        public Vector3 Rotation;
        public Vector3 Scale = Vector3.One;
        public string Material = ModelSpec.DefaultMaterial;
        public float? SmoothAngle;
        public float UvScale = 1;
        /// <summary>The bones that may move this part; null = automatic (a group's list counts for its children).</summary>
        public List<string> Bones;
        /// <summary>Extra edge loops along the shape's Z, so it can bend.</summary>
        public int Loops;

        public string On;
        public string OnFace;

        public int ArrayCount = 1;
        public Vector3 ArrayOffset;
        public Vector3 ArrayRotation;
        public int RadialCount = 1;
        public int RadialAxis = 2;
        public float RadialAngle = 360;
        /// <summary>Mirrored axes (0 = x, 1 = y, 2 = z).</summary>
        public readonly List<int> Mirror = new List<int>();

        public readonly List<PartSpec> Children = new List<PartSpec>();
        public readonly List<PaintLayer> Paint = new List<PaintLayer>();

        // Shape parameters. Which ones count depends on Shape.
        public Vector3 Size = Vector3.One;
        public float Bevel;
        public float Radius = 0.5f;
        public float RadiusTop = 0.5f;
        public float RadiusBottom = 0.5f;
        public float Height = 1;
        public float Tube = 0.1f;
        public float Depth = 1;
        public float Angle = 360;
        public float Twist;
        public int Segments = 24;
        public int Rings = 16;
        public int Sides = 12;
        public bool Caps = true;
        public bool ClosedPath;
        /// <summary>lathe: [r, z]; sweep: the closed cross section.</summary>
        public List<Vector2> Profile;
        public readonly List<int> HardPoints = new List<int>();
        public List<Vector2> Outline;
        public readonly List<List<Vector2>> Holes = new List<List<Vector2>>();
        public List<Vector3> SweepPath;
        public List<Vector3> Vertices;
        public List<int[]> Faces;
        public List<Vector2> Uvs;
        /// <summary>imported: the .omesh with the geometry.</summary>
        public string File;
        /// <summary>imported: the bones the file's weights refer to, by slot; null = automatic weights.</summary>
        public List<string> Skin;
    }
}
