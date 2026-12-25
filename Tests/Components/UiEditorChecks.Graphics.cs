using System.Diagnostics;
using Anvil.Services;
using Engine.Editor;
using Engine.Logic;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Vista;
using Vista.Editing;

internal static partial class UiEditorChecks
{
    // The preview on a real device. Set UI_SHOTS to a folder to keep the pictures.
    public static void RunGraphics(GraphicsDevice graphics, ContentManager content)
    {
        var fonts = new UIFontRegistry();
        fonts.Register("default", content.Load<SpriteFont>("Fonts/UI/Body"), isDefault: true);
        foreach (string family in new[] { "Display", "Heading", "Body", "Caption", "Hero" })
            fonts.Register(family.ToLowerInvariant(), content.Load<SpriteFont>("Fonts/UI/" + family));
        foreach (string name in new[] { "UIBox", "UIBlur", "UITextGradient", "UIFx", "Dissolve", "Aurora", "MeshGradient",
                                        "DotGrid", "LightRays", "LiquidMetal", "NoiseOverlay" })
            GameUI.Effects.Register(name, content.Load<Effect>("Shaders/UI/" + name));
        GameUI.Bind(graphics, fonts);

        string folder = Path.Combine(GameBuilder.RepoRoot, "Engine", "Content", "UI");
        string shots = Environment.GetEnvironmentVariable("UI_SHOTS");
        using var preview = new UiPreviewRenderer(graphics) { Visible = true };
        int frameId = 0;
        var frame = new byte[1280 * 720 * 4];
        preview.SetOptions(new UiPreviewOptions { Width = 1280, Height = 720 });
        foreach (string xml in Directory.GetFiles(folder, "*.xml"))
        {
            string name = Path.GetFileNameWithoutExtension(xml);
            // A script fades these in; the preview runs none, so hide the cover as the editor's eye does.
            string text = File.ReadAllText(xml);
            var cover = UISource.Xml(text).Elements.Where(e => e.Id == "fade").Select(e => e.Index).ToArray();
            preview.SetOptions(new UiPreviewOptions { Width = 1280, Height = 720, Hidden = cover });
            preview.SetDocument(text, File.ReadAllText(Path.ChangeExtension(xml, ".css")), folder, 1);
            var clock = Stopwatch.StartNew();
            preview.Render();
            clock.Stop();
            UiPreviewLayout layout = preview.Layout;
            Check(layout.Error == null && layout.Elements.Count > 1 && preview.TryGetFrame(ref frameId, frame, out int w, out int h) &&
                  w == 1280 && h == 720, $"{name} draws ({layout.Error})");
            var colours = new HashSet<int>();
            for (int i = 0; i < frame.Length; i += 4 * 97) colours.Add(BitConverter.ToInt32(frame, i));
            if (shots != null) File.WriteAllBytes(Path.Combine(shots, name + ".png"), preview.CapturePng());
            // Screens a script opens (the pause menu) are rightly empty until a state shows them.
            if (colours.Count <= 1) Console.WriteLine($"  UI preview {name}: empty until a script shows it");
            Check(colours.Count > 1 || name is not ("UIShowcase" or "DungeonHud" or "MainMenu"), name + " is not blank");
            if (name is "UIShowcase" or "DungeonHud" or "MainMenu")
                Console.WriteLine($"  UI preview {name}: {layout.Elements.Count} elements, loaded and drawn in {clock.ElapsedMilliseconds} ms");
        }

        // The same picture as the game's own loading of the files, at the window's size.
        foreach (string name in new[] { "UIShowcase", "DungeonHud", "MainMenu" })
        {
            string xml = Path.Combine(folder, name + ".xml"), css = Path.ChangeExtension(xml, ".css");
            preview.SetOptions(new UiPreviewOptions { Width = 1280, Height = 720 });
            preview.Restart();
            preview.SetDocument(File.ReadAllText(xml), File.ReadAllText(css), folder, 2);
            preview.Render();
            preview.TryGetFrame(ref frameId, frame, out _, out _);
            int different = Difference(frame, GameDrawing(graphics, fonts, xml, css));
            Check(different < 1280 * 720 / 200, $"{name}'s preview matches the game's drawing ({different} pixels differ)");
        }

        Dragging(preview, folder);
        Console.WriteLine("UI editor graphics checks passed.");
    }

    private static byte[] GameDrawing(GraphicsDevice graphics, UIFontRegistry fonts, string xml, string css)
    {
        bool reduced = UIMotion.Reduced;
        using var target = new RenderTarget2D(graphics, 1280, 720);
        using var renderer = new UIRenderer(graphics, GameUI.Effects);
        using var ui = new UIManager(graphics, fonts) { ReferenceHeight = 1080, ViewSize = new Point(1280, 720), PreviewTime = 1f };
        try
        {
            UIMotion.Reduced = true;
            ui.Load(xml, css);
            for (int i = 0; i < 2; i++)
            {
                ui.SetPointer(new Vector2(-10000, -10000), false, 0, false);
                ui.Update(new GameTime());
            }
            ui.Prepare(renderer);
            graphics.SetRenderTarget(target);
            graphics.Clear(new Color(20, 22, 27));
            ui.Draw(renderer);
            graphics.SetRenderTarget(null);
            var pixels = new byte[1280 * 720 * 4];
            target.GetData(pixels);
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
            return pixels;
        }
        finally { UIMotion.Reduced = reduced; }
    }

    private static int Difference(byte[] a, byte[] b)
    {
        int count = 0;
        for (int i = 0; i < a.Length; i += 4)
            if (Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]) > 24) count++;
        return count;
    }

    // Drag, hide and scroll move what they say in the picture and leave the document alone.
    private static void Dragging(UiPreviewRenderer preview, string folder)
    {
        const string xml = "<div id=\"root\"><div id=\"box\"></div><scroll-view id=\"list\"><div id=\"row\"></div><div id=\"low\"></div></scroll-view></div>";
        const string css = "#root { width: 1920px; height: 1080px; } #box { position: absolute; left: 100px; top: 100px; width: 200px; height: 100px; background-color: #ff0000; }" +
                           "#list { position: absolute; left: 0px; top: 500px; width: 400px; height: 200px; overflow: hidden; }" +
                           "#row { position: absolute; top: 0px; height: 100px; } #low { position: absolute; top: 600px; height: 100px; }";
        preview.SetDocument(xml, css, folder, 3);
        preview.Render();
        UiPreviewElement Element(int id) => preview.Layout.Elements.Single(e => e.Id == id);
        Check(preview.Layout.Scale > 0.66f && preview.Layout.Scale < 0.67f && Element(1).Position == new Vector2(100, 100) &&
              Math.Abs(Element(1).Corners[0].X - 66.7f) < 1, "the layout reports boxes in units and pixels");
        preview.SetDrags(new[] { new UiPreviewDrag(1, new Vector2(20, 0), new Vector2(200, 100)) });
        preview.Render();
        Check(Math.Abs(Element(1).Position.X - 130) < 1 && Math.Abs(Element(1).Size.X - 300) < 1, "a drag moves and resizes the picture");
        preview.SetDrags(null);
        preview.SetOptions(new UiPreviewOptions { Width = 1280, Height = 720, Hidden = new[] { 1 } });
        preview.Render();
        Check(!Element(1).Visible, "a hidden element is not shown");
        Check(Element(4).Position.Y == 1100 && Element(3).Clip != null, "children of a clipping element are clipped");
        preview.ScrollTo(4);
        preview.Render();
        preview.ScrollTo(4);
        preview.Render();
        Check(Element(4).Position.Y < 700, "choosing an element scrolls to it: " + Element(4).Position.Y);
        float scrolled = Element(4).Position.Y;
        preview.SetDocument(xml, css, folder, 4);
        preview.Render();
        Check(Math.Abs(Element(4).Position.Y - scrolled) < 2 && preview.Layout.Revision == 4, "an edit keeps the scroll position");
    }
}
