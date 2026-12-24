using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using Obsidian.Shaders;

namespace Obsidian.ContentPipeline
{
    /// <summary>The stock effect processor, plus the shader's default values in a file beside the .xnb.</summary>
    [ContentProcessor(DisplayName = "Effect - Obsidian")]
    public class ObsidianEffectProcessor : EffectProcessor
    {
        public override CompiledEffectContent Process(EffectContent input, ContentProcessorContext context)
        {
            CompiledEffectContent effect = base.Process(input, context);
            string path = Path.ChangeExtension(context.OutputFilename, ShaderDefaultsFile.Extension);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try { ShaderDefaultsFile.Write(path, ShaderDefaultsFile.Read(input.Identity.SourceFilename)); }
            catch (InvalidDataException e) { throw new InvalidContentException(e.Message, input.Identity); }
            context.AddOutputFile(path);
            return effect;
        }
    }
}
