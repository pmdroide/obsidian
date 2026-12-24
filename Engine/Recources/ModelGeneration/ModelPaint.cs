using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>The "texture" block of an .omodel: how its paint layers are baked.</summary>
    public sealed class TextureSpec
    {
        public const int DefaultDensity = 512, PixelDensity = 32;
        public const int MaxLayers = 16, MaxPaletteColors = 64, MaxPixelRows = 64, MaxSize = 2048;

        public bool Pixel;
        /// <summary>Texture pixels per metre.</summary>
        public int Density = DefaultDensity;
        public int Seed;
        public float Dither;
        public readonly List<Color> Palette = new List<Color>();
    }

    public enum PaintKind { Fill, Gradient, Stripes, Noise, Edges, Stroke, Pixels, Brush, Image }

    /// <summary>One paint layer. Which fields count depends on <see cref="Kind"/>.</summary>
    public sealed class PaintLayer
    {
        public static readonly string[] Kinds = { "fill", "gradient", "stripes", "noise", "edges", "stroke", "pixels", "brush", "image" };
        public static readonly string[] Faces = { "all", "front", "back", "left", "right", "top", "bottom", "side" };

        public static readonly string[] CommonFields =
            { "id", "kind", "face", "rect", "opacity", "hidden", "roughness", "metallic" };

        public static readonly IReadOnlyDictionary<PaintKind, string[]> KindFields = new Dictionary<PaintKind, string[]>
        {
            [PaintKind.Fill] = new[] { "color" },
            [PaintKind.Gradient] = new[] { "from", "to", "direction" },
            [PaintKind.Stripes] = new[] { "width", "along", "colors", "gap", "gapColor" },
            [PaintKind.Noise] = new[] { "color", "scale", "stretch", "threshold" },
            [PaintKind.Edges] = new[] { "color", "width", "breakup" },
            [PaintKind.Stroke] = new[] { "points", "color", "size", "hardness" },
            [PaintKind.Pixels] = new[] { "rows", "colors", "at" },
            [PaintKind.Brush] = new[] { "files" },
            [PaintKind.Image] = new[] { "files" },
        };

        public string Id = "";
        public PaintKind Kind;
        public string Face = "all";
        /// <summary>[x0, y0, x1, y1] as 0..1 of the face, from its lower left.</summary>
        public Vector4 Rect = new Vector4(0, 0, 1, 1);
        public bool HasRect;
        public float Opacity = 1;
        public bool Hidden;
        public float? Roughness, Metallic;

        public Color Color = Color.Gray;
        /// <summary>gradient ends, alpha included.</summary>
        public Color From = Color.Black, To = Color.White;
        public bool Right;
        public float Width = 0.1f;
        public bool AlongY;
        public List<Color> Colors = new List<Color>();
        public float Gap;
        public Color GapColor = Color.Black;
        public float Scale = 0.1f;
        public Vector2 Stretch = Vector2.One;
        public float? Threshold;
        public float Breakup;
        public List<Vector2> Points = new List<Vector2>();
        public float Size = 0.05f;
        public float Hardness = 0.8f;
        public List<string> Rows = new List<string>();
        public Dictionary<char, Color> Ink = new Dictionary<char, Color>();
        public Vector2 At = new Vector2(0.5f, 0.5f);
        /// <summary>brush: face name to a PNG in the model's paint folder.</summary>
        public Dictionary<string, string> Files = new Dictionary<string, string>();

        /// <summary>Everything that changes the picture, for the bake cache.</summary>
        internal void Sign(System.Text.StringBuilder text)
        {
            text.Append(Id).Append('|').Append((int)Kind).Append(Face).Append(Rect).Append(Opacity).Append(Hidden)
                .Append(Roughness).Append('/').Append(Metallic).Append(Color.PackedValue).Append(',')
                .Append(From.PackedValue).Append(',').Append(To.PackedValue).Append(Right).Append(Width).Append(AlongY);
            foreach (Color c in Colors) text.Append(c.PackedValue).Append(',');
            text.Append(Gap).Append(GapColor.PackedValue).Append(Scale).Append(Stretch).Append(Threshold)
                .Append(Breakup).Append(Size).Append(Hardness).Append(At);
            foreach (Vector2 p in Points) text.Append(p);
            foreach (string row in Rows) text.Append(row).Append('\n');
            foreach (var (key, value) in Ink) text.Append(key).Append(value.PackedValue);
            foreach (var (face, file) in Files) text.Append(face).Append(file);
            text.Append(';');
        }
    }
}
