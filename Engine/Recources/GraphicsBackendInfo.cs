namespace Engine.Recources
{
    /// <summary>
    /// The graphics backend this build was made for (MSBuild property <c>ObsidianBackend</c>).
    /// Everything that names it asks here.
    /// </summary>
    public static class GraphicsBackendInfo
    {
        /// <summary>Every backend's content platform, for cleaning up what any of them built.</summary>
        public static readonly string[] AllContentPlatforms = { "Windows", "DesktopVK", "WindowsDX12" };

#if VULKAN
        public const string Name = "Vulkan";
        /// <summary>mgcb's /platform, and the folder under Content/bin.</summary>
        public const string ContentPlatform = "DesktopVK";
        public const bool IsDirectX11 = false;
#elif DX12
        public const string Name = "DX12";
        public const string ContentPlatform = "WindowsDX12";
        public const bool IsDirectX11 = false;
#else
        public const string Name = "DX11";
        public const string ContentPlatform = "Windows";
        public const bool IsDirectX11 = true;
#endif
    }
}
