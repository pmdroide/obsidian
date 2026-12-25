namespace Engine.Recources.ModelGeneration
{
    /// <summary>What the model preview draws on top of the model.</summary>
    /// <summary>
    /// A picture standing in the world behind the model, to model against. <see cref="View"/> is "front", "side" or
    /// "top"; sizes are in metres. For front and side <see cref="Up"/> is the height of its lower edge.
    /// </summary>
    public sealed record ModelReference(string View, string Path, float Height, float Across, float Up, float Opacity);

    public sealed record ModelPreviewOptions
    {
        /// <summary>At most one per view; the one facing the camera is drawn.</summary>
        public IReadOnlyList<ModelReference> References { get; init; } = Array.Empty<ModelReference>();
        public bool Wireframe { get; init; }
        public bool Normals { get; init; }
        public bool Bounds { get; init; }
        public bool Grid { get; init; } = true;
        public bool Pivot { get; init; } = true;
        public bool ScaleFigure { get; init; }
        /// <summary>Show a painted model's texture laid flat instead of the model.</summary>
        public bool FlatTexture { get; init; }
        /// <summary>Parts that keep their colour while the rest are dimmed; empty dims nothing.</summary>
        public IReadOnlyList<string> Highlight { get; init; } = Array.Empty<string>();
        /// <summary>Colour the vertices by this bone's weight; "" colours each by its strongest bone; null = off.</summary>
        public string WeightBone { get; init; }
        /// <summary>Multiplies the model's colours (the bone pictures dim it).</summary>
        public float Brightness { get; init; } = 1;
        public int Width { get; init; } = 768;
        public int Height { get; init; } = 768;
    }
}
