using System.Reflection;
using Anvil.Controls;
using Anvil.Services;
using Anvil.ViewModels;
using Anvil.Views;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Engine.Editor;
using Engine.Logic;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework.Graphics;
using Vista.Editing;

internal static partial class UiEditorChecks
{
    // The real tab in an off-screen, unfocused window, with the engine drawing its picture and mouse events fed to the canvas.
    public static void RunView(GraphicsDevice graphics)
    {
        Exception failure = null;
        var thread = new Thread(() =>
        {
            try { ViewSteps(graphics); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Exception("UI editor view check failed: " + failure.Message, failure);
    }

    // The script component's button finds the document each UI script opens.
    private static void ScriptDocuments()
    {
        string Of(string id) => string.Join(",", Anvil.Models.ScriptBehaviourComponentViewModel.FindUiDocuments(
            Engine.Scripting.ScriptRegistry.All.Single(s => s.ScriptType.Name == id).ScriptType, Array.Empty<string>()));
        Check(Of("MainMenuScript") == "UI/MainMenu" && Of("PauseMenuScript") == "UI/PauseMenu" &&
              Of("DungeonHudScript") == "UI/DungeonHud" && Of("UIShowcaseScript") == "UI/UIShowcase" && Of("SpinExampleScript") == "",
            "scripts name their documents: " + Of("MainMenuScript") + " " + Of("UIShowcaseScript"));
        Check(Anvil.Models.ScriptBehaviourComponentViewModel.FindUiDocuments(null, new[] { "UI/PunchGame", "other" }).Single() == "UI/PunchGame",
            "a field naming a document wins");
    }

    // A reference picture stands behind the model in the real Model Editor, per view, and is remembered.
    private static void References(GraphicsDevice graphics, EditorBridge bridge, Window window, string content,
        Action<int> pump, Action<string> picture)
    {
        string png = Path.Combine(content, "reference.png");
        using (var texture = new Texture2D(graphics, 64, 128))
        {
            var colours = new Microsoft.Xna.Framework.Color[64 * 128];
            for (int i = 0; i < colours.Length; i++)
                colours[i] = i % 64 < 4 || i % 64 > 59 || i / 64 < 4 || i / 64 > 123 ? Microsoft.Xna.Framework.Color.White
                    : new Microsoft.Xna.Framework.Color(0, 220, 0);
            texture.SetData(colours);
            using var stream = File.Create(png);
            texture.SaveAsPng(stream, 64, 128);
        }
        var assets = new Engine.Recources.Assets();
        typeof(Engine.Recources.Assets).GetProperty("GraphicsDevice")!.SetValue(assets, graphics);
        typeof(EditorBridge).GetField("_assets", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(bridge, assets);
        var renderer = new ModelPreviewRenderer(graphics);
        typeof(EditorBridge).GetField("_preview", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(bridge, renderer);
        var render = typeof(EditorBridge).GetMethod("RenderModelPreview", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var vm = new ModelEditorViewModel { ReferenceFile = Path.Combine(content, "state", "references.json") };
        vm.AttachBridge(bridge, (_, _) => { });
        window.Content = new ModelEditorView { DataContext = vm };
        var frame = new byte[1536 * 1536 * 4];
        int id = 0, width = 0, height = 0;
        void Wait()
        {
            for (int i = 0; i < 6; i++)
            {
                pump(100);
                render.Invoke(bridge, null);
                if (renderer.TryGetFrame(ref id, frame, out int w, out int h)) (width, height) = (w, h);
            }
        }
        int Green()
        {
            int count = 0;
            for (int i = 0; i < width * height * 4; i += 4)
                if (frame[i + 1] > 90 && frame[i + 1] > frame[i] + 40 && frame[i + 1] > frame[i + 2] + 40) count++;
            return count;
        }

        vm.SetVisible(true);
        vm.NewModelCommand.Execute(null);
        vm.AddShapeCommand.Execute("box");
        vm.ViewFromCommand.Execute("Front");
        Wait();
        int before = Green();
        vm.SetReference(png);
        // Taller than the model, so it shows round it.
        vm.Reference!.Height = 3;
        vm.SaveReferences();
        Wait();
        int shown = Green();
        picture("model-reference");
        // The clay box is in front of it.
        int clay = 0;
        for (int i = 0; i < width * height * 4; i += 4)
            if (frame[i + 2] > frame[i + 1] + 15 && frame[i + 1] > frame[i] + 5) clay++;
        Check(clay > 2000, "the model is drawn over the picture: " + clay + " clay pixels");
        Check(vm.ReferenceView == "front" && shown > before + 2000, $"the picture shows behind the model: {before} then {shown} green pixels");
        vm.ViewFromCommand.Execute("Side");
        Wait();
        Check(vm.Reference == null && Green() < before + 500, "the side view has its own picture, here none");
        vm.ViewFromCommand.Execute("Front");
        Wait();
        Check(File.ReadAllText(vm.ReferenceFile).Contains("reference.png") && vm.Reference!.Path == png, "it is remembered");
        vm.RemoveReference();
        Wait();
        Dots(vm, (ModelEditorView)window.Content!, window, Wait, picture);
        Check(Green() < before + 500, "removing takes it away");
        Check(renderer.ViewNames().Count > 0 && width > 0, "the model is still drawn");
    }

    // The dots on the model: drag one, add one on a line and delete it, on each kind of shape.
    private static void Dots(ModelEditorViewModel vm, ModelEditorView view, Window window, Action wait, Action<string> picture)
    {
        var viewport = view.FindControl<Anvil.Controls.ModelViewport>("Viewport")!;
        var pointer = new Avalonia.Input.Pointer(7, PointerType.Mouse, true);
        void Mouse(Point from, Point to)
        {
            Point Root(Point p) => viewport.TranslatePoint(p, window)!.Value;
            var down = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
            var held = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
            var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
            viewport.RaiseEvent(new PointerPressedEventArgs(viewport, pointer, window, Root(from), 0, down, KeyModifiers.None));
            wait();
            if (from != to)
                viewport.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, viewport, pointer, window, Root(to), 1, held, KeyModifiers.None));
            wait();
            viewport.RaiseEvent(new PointerReleasedEventArgs(viewport, pointer, window, Root(to), 2, up, KeyModifiers.None, MouseButton.Left));
            wait();
        }
        void Key(Avalonia.Input.Key key)
        {
            viewport.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, Source = viewport });
            wait();
        }
        string part = "";
        Engine.Recources.ModelGeneration.PartPlace Place() => vm.Report!.Places[part];
        Engine.Recources.ModelGeneration.PointList List(string field) =>
            Engine.Recources.ModelGeneration.PartPoints.Of(Place().Part).First(l => l.Field == field);
        Point Screen(Microsoft.Xna.Framework.Vector3 local)
        {
            var clip = Microsoft.Xna.Framework.Vector4.Transform(
                new Microsoft.Xna.Framework.Vector4(Microsoft.Xna.Framework.Vector3.Transform(local, Place().World), 1),
                vm.Bridge!.GetModelPreviewViewProjection());
            return new Point((clip.X / clip.W * 0.5 + 0.5) * viewport.Bounds.Width, (0.5 - clip.Y / clip.W * 0.5) * viewport.Bounds.Height);
        }
        Point Middle(string field, int edge)
        {
            var list = List(field);
            return Screen(Microsoft.Xna.Framework.Vector3.Lerp(list.Points[list.Edges[edge].A], list.Points[list.Edges[edge].B], 0.5f));
        }

        vm.PointMode = true;
        foreach (var (shape, field, look) in new[] { ("lathe", "profile", "Front"), ("extrude", "outline", "Top"), ("sweep", "path", "Front"), ("mesh", "vertices", "Front") })
        {
            vm.NewModelCommand.Execute(null);
            wait();
            if (shape == "mesh")
                vm.Apply("add mesh", new System.Text.Json.Nodes.JsonObject
                {
                    ["op"] = "add", ["item"] = System.Text.Json.Nodes.JsonNode.Parse(
                        "{\"name\":\"mesh\",\"shape\":\"mesh\",\"vertices\":[[-0.5,0,0],[0.5,0,0],[0,0.5,0],[0,0,0.8]]," +
                        "\"faces\":[[0,2,1],[0,1,3],[1,2,3],[2,0,3]]}"),
                });
            else vm.AddShapeCommand.Execute(shape);
            wait();
            part = vm.Report!.Parts[^1].Name;
            vm.Select(part, false);
            vm.ViewFromCommand.Execute(look);
            wait();
            int Count() => List(field).Points.Count;
            int count = Count();

            // Drag a dot right and check that its number changed.
            var before = List(field).Points[1];
            Point dot = Screen(before);
            Mouse(dot, dot + new Vector(60, 0));
            var after = List(field).Points[1];
            Check(Count() == count && after.X > before.X + 0.03f, $"{shape}: dragging a dot moves it: {before} to {after}, {vm.JsonError}");

            // A click on a line adds a dot there; Delete takes it away again, not the part.
            Point middle = Middle(field, 0);
            Mouse(middle, middle);
            Check(Count() == count + 1, $"{shape}: clicking a line adds a dot: {Count()} of {count}");
            picture("model-points-" + shape);
            Key(Avalonia.Input.Key.Delete);
            Check(Count() == count && vm.Report!.Parts.Any(p => p.Name == part), $"{shape}: Delete removes the dot: {Count()} of {count}");
            if (shape == "mesh")
                Check(vm.Report!.Parts.Count > 0 && Place().Part.Faces.Count == 4, "the mesh is as it was: " + Place().Part.Faces.Count);
            vm.UndoCommand.Execute(null);
            wait();
            Check(Count() == count + 1, shape + ": one change is one undo");
        }
        vm.PointMode = false;

        // The button's action: a box becomes a mesh with eight dots, and one undo gives the box back.
        vm.NewModelCommand.Execute(null);
        wait();
        part = vm.Report!.Parts[^1].Name;
        vm.Select(part, false);
        wait();
        vm.ConvertToMesh();
        wait();
        picture("model-converted");
        Check(vm.PointMode && Place().Part.Shape == "mesh" && Place().Part.Vertices.Count == 8, "a converted box has 8 dots: " + vm.JsonError);
        vm.UndoCommand.Execute(null);
        wait();
        Check(Place().Part.Shape == "box", "undo brings the box back");
        vm.PointMode = false;
    }

    private static void ViewSteps(GraphicsDevice graphics)
    {
        string shots = Environment.GetEnvironmentVariable("UI_SHOTS");
        string content = Path.Combine(Path.GetTempPath(), "obsidian-ui-view-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(content, "UI"));
        foreach (string extension in new[] { ".xml", ".css" })
            File.Copy(Path.Combine(GameBuilder.RepoRoot, "Engine", "Content", "UI", "UIShowcase" + extension),
                Path.Combine(content, "UI", "UIShowcase" + extension));
        Window window = null;
        try
        {
            AppBuilder.Configure<Anvil.App>().UsePlatformDetect().SetupWithoutStarting();

            var bridge = new EditorBridge();
            var preview = new UiPreviewRenderer(graphics);
            typeof(EditorBridge).GetField("_uiPreview", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(bridge, preview);
            typeof(EditorBridge).GetMethod("Bind", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(bridge,
                new object[] { new MainSceneLogic(), new EditorLogic(), new Engine.Recources.Assets() });
            var drain = typeof(EditorBridge).GetMethod("DrainAndPublish", BindingFlags.Instance | BindingFlags.NonPublic)!;

            var vm = new UiEditorViewModel();
            vm.AttachBridge(bridge, new UiDocumentStore(content, Path.Combine(content, "state", "UiEditor")));
            var view = new UiEditorView { DataContext = vm };
            window = new Window
            {
                Width = 1366, Height = 768, Content = view, ShowActivated = false, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Position = new PixelPoint(-4000, -4000),
                RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark,
            };
            window.Show();

            void Pump(int milliseconds = 250)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < milliseconds)
                {
                    drain.Invoke(bridge, null);
                    preview.Render();
                    using var stop = new CancellationTokenSource(20);
                    Dispatcher.UIThread.MainLoop(stop.Token);
                }
            }
            void Picture(string name)
            {
                if (shots == null) return;
                using var bitmap = new RenderTargetBitmap(new PixelSize(1366, 768));
                bitmap.Render(window);
                bitmap.Save(Path.Combine(shots, name + ".png"));
            }

            vm.SetVisible(true);
            Pump();
            Picture("editor-start");
            vm.Open("UI/UIShowcase");
            Pump(900);
            var canvas = view.FindControl<UiCanvas>("Canvas")!;
            string xmlPath = vm.Document!.XmlPath, cssPath = vm.Document.CssPath;
            byte[] xmlBytes = File.ReadAllBytes(xmlPath), cssBytes = File.ReadAllBytes(cssPath);
            UITexts opened = vm.Document.Texts;
            Picture("editor-opened");

            int Find(Func<UIXmlElement, bool> match) => vm.Source!.Elements.First(match).Index;
            int Id(string id) => Find(e => e.Id == id);
            Vista.Editing.UISpan Span(int element) => vm.Source!.Element(element)!.Span;

            // Hide #intro with the tree's eye.
            vm.ToggleHidden(vm.Node(Id("intro")));
            Pump();
            Check(!vm.Placed(Id("intro"))!.Visible && vm.Document.Texts == opened, "the eye hides it without touching the file");

            // Choose #worlds: the page scrolls to it.
            vm.Select(new[] { Id("worlds") });
            vm.Bridge!.ScrollUiPreviewTo(Id("worlds"));
            Pump(600);
            Check(vm.Placed(Id("worlds"))!.Position.Y < 1080 && vm.Placed(Id("worlds"))!.Position.Y > -960, "the page scrolled to #worlds");

            var cards = vm.Source!.Elements.Where(e => e.Classes.Contains("card")).Select(e => e.Index).ToList();
            int second = cards[1];
            Point Screen(float x, float y)
            {
                // The canvas's own mapping: screen = pan + preview pixel * zoom.
                var pan = (Vector)typeof(UiCanvas).GetField("_pan", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(canvas)!;
                double zoom = canvas.Zoom * vm.Layout.Scale;
                return new Point(pan.X + x * zoom, pan.Y + y * zoom);
            }
            var pointer = new Avalonia.Input.Pointer(1, PointerType.Mouse, true);
            void Mouse(Point from, Point to, KeyModifiers keys = KeyModifiers.None)
            {
                Point Root(Point p) => canvas.TranslatePoint(p, window)!.Value;
                var down = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
                var held = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
                var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
                canvas.RaiseEvent(new PointerPressedEventArgs(canvas, pointer, window, Root(from), 0, down, keys));
                if (from != to)
                    canvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, canvas, pointer, window, Root(to), 1, held, keys));
                canvas.RaiseEvent(new PointerReleasedEventArgs(canvas, pointer, window, Root(to), 2, up, keys, MouseButton.Left));
                Pump(300);
            }

            // Click the second card's title area, then drag it 100 units right.
            vm.Select(Array.Empty<int>());
            var card = vm.Placed(second)!;
            Point grab = Screen(card.Position.X + 200, card.Position.Y + 480);
            Mouse(grab, grab);
            Check(vm.Selected.Count == 1 && vm.Selected[0] == second, "a click selects the card: " + string.Join(",", vm.Selected.Select(i => vm.Node(i)?.Name)));
            float before = card.Position.X;
            Picture("editor-selected");
            Mouse(grab, grab + new Vector(100 * canvas.Zoom * vm.Layout.Scale, 0), KeyModifiers.Control);
            Check(Math.Abs(vm.Placed(second)!.Position.X - before - 100) < 3 && System.Text.RegularExpressions.Regex.IsMatch(vm.Document.Xml, "style=\"left: (539|540|541)px;\""),
                $"dragging moves the card and writes its own left: {vm.Placed(second)!.Position.X - before}, {Span(second).Of(vm.Document.Xml).Split('\n')[0]}");

            // Resize a card's picture: the rule is shared, and the editor says so.
            int art = vm.Source!.Element(second)!.Children[0].Index;
            vm.Select(new[] { art });
            Pump();
            Check(vm.Affects == "Changes 3 elements" || vm.Affects.StartsWith("Changes "), "shared rules are announced: " + vm.Affects);
            var box = vm.Placed(art)!;
            Point corner = Screen(box.Position.X + box.Size.X, box.Position.Y + box.Size.Y);
            Mouse(corner, corner + new Vector(0, -40 * canvas.Zoom * vm.Layout.Scale), KeyModifiers.Control);
            Check(Math.Abs(vm.Placed(art)!.Size.Y - (box.Size.Y - 40)) < 3 && System.Text.RegularExpressions.Regex.IsMatch(vm.Document.Css, "height: (249|250|251)px; border-radius: 12px"),
                "a handle resizes: " + vm.Placed(art)!.Size.Y);
            Picture("editor-resized");

            // Change a title from the inspector.
            int title = Find(e => e.Classes.Contains("card-title"));
            vm.Select(new[] { title });
            Pump();
            vm.SetText("Still Water");
            Pump();
            Check(vm.Document.Xml.Contains(">Still Water</div>"), "the text changes");

            // Nudge, duplicate, delete, move in the tree.
            vm.Select(new[] { second });
            Pump();
            vm.Duplicate();
            Pump();
            vm.Select(new[] { cards[0], second });
            Pump();
            vm.AlignCommand.Execute("top");
            vm.Select(new[] { second });
            vm.Delete();
            Pump();
            vm.Select(new[] { Find(e => e.Classes.Contains("card-body")) });
            Pump();
            vm.AddCommand.Execute("box");
            Pump(400);
            int added = vm.Selected.Single();
            var placed = vm.Placed(added)!;
            vm.Reparent(added, Id("worlds"), 0);
            Pump(400);
            var moved = vm.Placed(vm.Selected.Single())!;
            Check(Math.Abs(moved.Position.X - placed.Position.X) < 2 && Math.Abs(moved.Position.Y - placed.Position.Y) < 2,
                $"moving in the tree keeps the place: {placed.Position} to {moved.Position}");

            // Undo all: the files' text is back, byte for byte.
            while (vm.Document.CanUndo) vm.UndoCommand.Execute(null);
            Pump(400);
            Check(vm.Document.Texts == opened && !vm.Document.IsDirty && !vm.Title.EndsWith("*"), "undo all gives the opened text");

            // Save one move: one value differs.
            vm.Select(new[] { second });
            Pump();
            vm.Move(new[] { (second, 10f, 0f, 10f, 0f) }, "nudge");
            Check(vm.Title.EndsWith("*") && vm.Unsaved.Single() == "UI/UIShowcase", "unsaved work is marked");
            vm.SaveCommand.Execute(null);
            string wrote = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(xmlPath)),
                had = System.Text.Encoding.UTF8.GetString(xmlBytes);
            const string cardStyle = "<div class=\"card\" style=\"left: 440px;\"";
            Check(wrote == had.Replace(cardStyle, cardStyle.Replace("440", "450")) && wrote != had &&
                  File.ReadAllBytes(cssPath).SequenceEqual(cssBytes), "one move saves one value");

            // Held from the right stays right on a wider screen.
            vm.ShowStartCommand.Execute(null);
            vm.NewName = "Anchored";
            vm.Template = "HUD";
            vm.CreateCommand.Execute(null);
            Pump(400);
            int score = Id("score");
            vm.Select(new[] { score });
            Pump();
            vm.Move(new[] { (score, -20f, 0f, -20f, 0f) }, "move");
            Pump(300);
            vm.SizeIndex = 1;
            Pump(600);
            var held = vm.Placed(score)!;
            Check(vm.Document!.Css.Contains("right: 60px") && Math.Abs(held.Position.X + held.Size.X - (vm.Layout.Width / vm.Layout.Scale - 60)) < 2,
                "a right anchor holds at 2560x1080");
            Picture("editor-hud-wide");
            ScriptDocuments();
            References(graphics, bridge, window, content, Pump, Picture);
        }
        finally
        {
            window?.Close();
            try { Directory.Delete(content, true); } catch (IOException) { }
        }
    }
}
