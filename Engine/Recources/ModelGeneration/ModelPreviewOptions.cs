namespace Engine.Recources.ModelGeneration
{
    /// <summary>What the model preview draws on top of the model.</summary>
    public sealed record ModelPreviewOptions
    {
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
        public int Width { get; init; } = 768;
        public int Height { get; init; } = 768;
    }
}
