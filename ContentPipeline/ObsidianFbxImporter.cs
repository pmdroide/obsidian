using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
namespace Obsidian.ContentPipeline
{
    [ContentImporter(".fbx", DisplayName = "Fbx Importer - Obsidian", DefaultProcessor = "ModelProcessor")]
    public class ObsidianFbxImporter : ContentImporter<NodeContent>
    {
        public override NodeContent Import(string filename, ContentImporterContext context) =>
            new FbxImporter { IgnoreFbxUpDirection = false }.Import(filename, context);
    }
}
