using System;
using System.IO;
using Microsoft.Xna.Framework.Content;

namespace Engine.Recources
{
    /// <summary>
    /// Loads .xnb files from any folder. A plain ContentManager only opens files through TitleContainer,
    /// which refuses absolute paths on Vulkan and DirectX 12.
    /// </summary>
    internal sealed class FileContentManager : ContentManager
    {
        public FileContentManager(IServiceProvider services, string folder) : base(services, folder) { }

        protected override Stream OpenStream(string assetName) =>
            File.OpenRead(Path.Combine(RootDirectory, assetName + ".xnb"));
    }
}
