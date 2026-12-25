namespace Engine.Recources.SpecDocuments
{
    /// <summary>
    /// One problem found in a spec document. <see cref="Path"/> is the JSON path of the field to fix
    /// ("parts[2].radius") and <see cref="Id"/> the part or node it belongs to, when known.
    /// </summary>
    public sealed record SpecIssue(string Path, string Message, string Id = null)
    {
        public override string ToString() => string.IsNullOrEmpty(Path) ? Message
            // A model part is easier to find by its name than by its number.
            : Id != null && Path.StartsWith("parts[", System.StringComparison.Ordinal) ? "part '" + Id + "' (" + Path + "): " + Message
            : Path + ": " + Message;
    }
}
