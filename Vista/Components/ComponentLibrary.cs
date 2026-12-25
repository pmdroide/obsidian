namespace Vista
{
    internal static class ComponentLibrary
    {
        public static void Register()
        {
            UIComponents.Register("split-text", () => new SplitText());
            UIComponents.Register("blur-text", () => new BlurText());
            UIComponents.Register("shiny-text", () => new ShinyText());
            UIComponents.Register("gradient-text", () => new GradientText());
            UIComponents.Register("decrypt-text", () => new DecryptText());
            UIComponents.Register("count-up", () => new CountUp());
            UIComponents.Register("rotating-text", () => new RotatingText());

            UIComponents.Register("aurora-bg", () => new ShaderSurface("Aurora", "#5b2bff #00d1ff #ff4fd8"));
            UIComponents.Register("mesh-gradient", () => new ShaderSurface("MeshGradient", "#2a1a8f #00a8c8 #c42b8f"));
            UIComponents.Register("dot-grid", () => new ShaderSurface("DotGrid", "#3a3f63 #6d4bff #27d3ff"));
            UIComponents.Register("light-rays", () => new ShaderSurface("LightRays", "#8f7bff #27d3ff #ffffff"));
            UIComponents.Register("liquid-metal", () => new ShaderSurface("LiquidMetal", "#20222e #aab4d4 #6d4bff"));
            UIComponents.Register("noise-overlay", () => new ShaderSurface("NoiseOverlay", "#ffffff #ffffff #ffffff"));

            UIComponents.RegisterBehaviour("reveal", () => new Reveal());
            UIComponents.RegisterBehaviour("tilt", () => new Tilt());
            UIComponents.RegisterBehaviour("spotlight", () => new Spotlight());
            UIComponents.RegisterBehaviour("magnetic", () => new Magnetic());
            UIComponents.RegisterBehaviour("glow-border", () => new GlowBorder());
            UIComponents.RegisterBehaviour("ripple", () => new Ripple());
            UIComponents.RegisterBehaviour("parallax", () => new Parallax());

            UIComponents.Register("pixel-image", () => new PixelImage());
            UIComponents.Register("img", () => new Picture()); // written <image>

            UIComponents.Register("scroll-view", () => new ScrollView());
            UIComponents.Register("marquee", () => new Marquee());
            UIComponents.Register("dock", () => new Dock());
            UIComponents.Register("ui-slider", () => new Slider());
            UIComponents.Register("page-transition", () => new PageTransition());
            UIComponents.Register("focus-ring", () => new FocusRing());
        }
    }
}
