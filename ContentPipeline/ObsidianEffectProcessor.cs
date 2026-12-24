using Microsoft.Xna.Framework.Content.Pipeline;
using Microsoft.Xna.Framework.Content.Pipeline.Graphics;
using Microsoft.Xna.Framework.Content.Pipeline.Processors;
using Obsidian.Shaders;

namespace Obsidian.ContentPipeline
{
    /// <summary>
    /// The stock effect processor, plus what Vulkan and DirectX 12 need: the shader's default values in a file beside
    /// the .xnb, and registers on its textures and samplers (<see cref="ShaderRegisters"/>).
    /// </summary>
    [ContentProcessor(DisplayName = "Effect - Obsidian")]
    public class ObsidianEffectProcessor : EffectProcessor
    {
        public override CompiledEffectContent Process(EffectContent input, ContentProcessorContext context)
        {
            CompiledEffectContent effect;
            // DirectX 11 assigns slots itself, so its build is exactly the stock one.
            if (context.TargetPlatform is TargetPlatform.DesktopVK or TargetPlatform.WindowsDX12)
                effect = ProcessWithRegisters(input, context);
            else
                effect = base.Process(input, context);
            string path = Path.ChangeExtension(context.OutputFilename, ShaderDefaultsFile.Extension);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try { ShaderDefaultsFile.Write(path, ShaderDefaultsFile.Read(input.Identity.SourceFilename)); }
            catch (InvalidDataException e) { throw new InvalidContentException(e.Message, input.Identity); }
            context.AddOutputFile(path);
            return effect;
        }

        private CompiledEffectContent ProcessWithRegisters(EffectContent input, ContentProcessorContext context)
        {
            var included = new List<string>();
            string code;
            try { code = ShaderRegisters.Assign(input.Identity.SourceFilename, included, context.TargetPlatform == TargetPlatform.WindowsDX12); }
            catch (InvalidDataException e) { throw new InvalidContentException(e.Message, input.Identity); }

            // The compiler reads a file, so write the source it should see. Its #line directives name the real ones.
            string file = Path.Combine(context.IntermediateDirectory, "registers",
                Guid.NewGuid().ToString("N"), Path.GetFileName(input.Identity.SourceFilename));
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllText(file, code);
            try
            {
                if (context.TargetPlatform == TargetPlatform.WindowsDX12) DirectX12ReflectionFix.Apply();
                CompiledEffectContent effect = base.Process(
                    new EffectContent { Name = input.Name, EffectCode = code, Identity = new ContentIdentity(file) }, context);
                foreach (string include in included) context.AddDependency(include);
                return effect;
            }
            finally { Directory.Delete(Path.GetDirectoryName(file), recursive: true); }
        }
    }
}
