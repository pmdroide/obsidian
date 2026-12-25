using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Maps;
using Engine.Physics;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

internal static partial class MapChecks
{
    public static void RunGraphics(GraphicsDevice graphics, ContentManager content)
    {
        var assets = new Assets();
        assets.Load(content, graphics);
        var logic = new MainSceneLogic();
        using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        logic.Initialize(assets, physics, graphics);
        logic.Load(content);
        var editor = new EditorLogic();
        var bridge = new Engine.Editor.EditorBridge();
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Editor.EditorBridge).GetMethod("Bind", hidden)!.Invoke(bridge, [logic, editor, assets]);
        void Pump(int frames = 1)
        {
            for (int i = 0; i < frames; i++)
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
        }
        MapReport Run(Action<Action<MapReport>> operation)
        {
            MapReport report = null;
            operation(r => report = r);
            Pump();
            Check(report != null, "the map operation answered");
            return report;
        }

        const string name = "zz_component_check";
        string mapFile = Path.Combine(GameInfo.SourceContentRoot, "Maps", name + ".omap");
        string scenePath = Path.Combine(AppContext.BaseDirectory, "modelgen-output", name + ".obsc");
        Directory.CreateDirectory(Path.GetDirectoryName(scenePath)!);
        string template = File.ReadAllText(Path.Combine(Folder(), "corner_shop.omap"));
        File.Delete(MapScene.FullPath(MapScene.PathFor(name)));
        try
        {
            logic.ActiveScene.IsDirty = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            MapReport made = Run(done => bridge.EnqueueCreateMap(name, template, false, done));
            Check(made.Ok, "a template becomes a scene: " + made.Error);
            Console.WriteLine($"  corner shop created in {clock.Elapsed.TotalMilliseconds:0} ms, {made.Changed} objects");
            Scene scene = logic.ActiveScene;
            BasicEntity Find(string key) => scene.BasicEntities.SingleOrDefault(e => e.MapNode == key);
            Check(Find("shop/walls") != null && Find("counter") != null && scene.PointLights.Count == 2 &&
                  scene.DirectionalLights.Count == 1, "walls, props and lights are in the scene");
            Check(Find("shop/walls").Physics?.BodyType == PhysicsBodyType.Static && Find("shop/walls").LightmapStatic,
                "level geometry is static and lightmapped");
            Check(!bridge.AvailableModelKeys.Any(k => k.StartsWith("map:")), "generated models are not offered as assets");
            Check(MathF.Abs(scene.MainCamera.Position.Z - 1.7f) < 0.3f, "the game camera stands at the player spawn");

            // Editing the map: only what differs is rebuilt, IDs and hand-added components stay.
            BasicEntity counter = Find("counter");
            counter.AddComponent(new ScriptBehaviourComponent());
            var ids = scene.BasicEntities.ToDictionary(e => e.MapNode!, e => e.Id);
            var objects = scene.BasicEntities.ToDictionary(e => e.MapNode!, e => e);
            string wider = template.Replace("\"at\": 0.5, \"width\": 1.2", "\"at\": 0.5, \"width\": 1.6")
                .Replace("\"at\": 0.3 },\n    { \"id\": \"shelves\"", "\"at\": 0.6 },\n    { \"id\": \"shelves\"");
            wider = wider.Replace("\r\n", "\n").Replace("\"north\", \"at\": 0.3", "\"north\", \"at\": 0.6");
            Check(wider != template, "the check edits the template");
            clock.Restart();
            MapReport applied = Run(done => bridge.EnqueueApplyMap(wider, 1, done));
            Console.WriteLine($"  an edited map applied in {clock.Elapsed.TotalMilliseconds:0} ms, {applied.Changed} objects rebuilt");
            Check(applied.Ok && applied.Changed is > 0 and < 5, "only the touched objects are rebuilt: " + applied.Changed);
            Check(scene.BasicEntities.All(e => ids[e.MapNode!] == e.Id), "gameobject IDs survive an edit");
            Check(ReferenceEquals(Find("storage/floor"), objects["storage/floor"]), "an untouched object is left alone");
            Check(Find("counter").GetComponent<ScriptBehaviourComponent>() != null, "a component added by hand stays");

            var sources = MapScene.Sources(assets);
            for (int pass = 0; pass < 2; pass++)
            {
                clock.Restart();
                MapBuildResult compiled = MapCompiler.Compile(wider, sources);
                double compile = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                MapScene.Sync(logic, assets, compiled);
                double sync = clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                MapCheck.Run(compiled);
                Console.WriteLine($"  compile {compile:0.0} ms, sync {sync:0.0} ms, check {clock.Elapsed.TotalMilliseconds:0.0} ms");
            }

            // Moving a prop with the gizmo reports a move; deleting a wall puts it back.
            var edits = new List<MapGizmoEdit>();
            bridge.MapObjectsMoved += list => edits.AddRange(list);
            Find("counter").Position += new Vector3(0.5f, 0, 0);
            Pump(6);
            Check(edits.Count == 1 && edits[0].NodeId == "counter" && MathF.Abs(edits[0].By.X - 0.5f) < 1e-4f && !edits[0].Removed,
                "a moved prop is reported to the map");
            edits.Clear();
            logic.EditorDelete(Find("shop/walls").Id);
            Pump(6);
            Check(edits.Count == 0 && Find("shop/walls") != null, "deleted level geometry comes back");

            // Save, load, identical.
            Check(logic.SceneManager.SaveScene(scenePath) && File.Exists(mapFile), "saving writes the scene and its map");
            var before = scene.BasicEntities.Select(e => (e.MapNode, e.Id, e.Position)).OrderBy(e => e.Id).ToList();
            string savedText = File.ReadAllText(scenePath);
            Check(savedText.Contains("\"Map\"") && savedText.Contains("\"MapNode\""), "the scene records the link");
            logic.SceneManager.NewScene();
            Scene loaded = logic.SceneManager.LoadScene(scenePath);
            var after = loaded.BasicEntities.Select(e => (e.MapNode, e.Id, e.Position)).OrderBy(e => e.Id).ToList();
            Check(before.SequenceEqual(after) && !loaded.IsDirty, "a saved map scene loads the same");
            // A rotation goes through a matrix, so its last digit may differ, as in any scene.
            string Rounded(string json) => System.Text.RegularExpressions.Regex.Replace(json, @"-?\d+\.\d+",
                m => double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture).ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
            Check(logic.SceneManager.SaveScene(scenePath) && Rounded(File.ReadAllText(scenePath)) == Rounded(savedText), "and saves the same scene");

            // The map file changed while the scene was closed.
            logic.SceneManager.NewScene();
            File.WriteAllText(mapFile, wider.Replace("\"size\": [2, 0.6, 1.8]", "\"size\": [2, 0.6, 2.2]"));
            loaded = logic.SceneManager.LoadScene(scenePath);
            BasicEntity shelves = loaded.BasicEntities.Single(e => e.MapNode == "shelves");
            Check(shelves.ModelDefinition.BoundingBox.Max.Z > 2.1f && shelves.Id == ids["shelves"], "a newer map updates the scene");

            // The map is gone: load what can be loaded, never overwrite.
            logic.SceneManager.NewScene();
            File.Delete(mapFile);
            loaded = logic.SceneManager.LoadScene(scenePath);
            Check(loaded.MapMissing, "a missing map is noticed");
            string untouched = File.ReadAllText(scenePath);
            Check(!logic.SceneManager.SaveScene(scenePath) && File.ReadAllText(scenePath) == untouched, "and the scene is not overwritten");

            // A picture borrows the camera and gives it back.
            byte[] picture = null;
            Vector3 camera = logic.Camera.Position;
            bridge.EnqueueCaptureView(new ViewCaptureRequest(new Vector3(5, 5, 5), Vector3.Zero), (png, _) => picture = png);
            Pump();
            for (int i = 0; i < 60 && picture == null; i++)
                typeof(Engine.Editor.EditorBridge).GetMethod("CaptureAfterDraw", hidden)!.Invoke(bridge, [graphics]);
            Check(picture is { Length: > 100 } && logic.Camera.Position == camera, "a capture returns a picture and restores the view");
            RunTools(bridge, logic, graphics, Pump);
            // Near the limits (task 6.4).
            string big = "{\"name\":\"big\",\"materials\":{\"g\":{\"color\":\"#4F6B35\"}},\"nodes\":[" +
                "{\"id\":\"ground\",\"type\":\"terrain\",\"rect\":[-100,-100,100,100],\"material\":\"g\"}," +
                "{\"id\":\"s\",\"type\":\"scatter\",\"assets\":[\"cube\"],\"rect\":[-95,-95,95,95],\"count\":1400,\"minDistance\":2}]}";
            clock.Restart();
            MapBuildResult large = MapCompiler.Compile(big, MapScene.Sources(assets));
            Check(large.Ok, string.Join("; ", large.Errors));
            double compileLarge = clock.Elapsed.TotalMilliseconds;
            clock.Restart();
            int count = MapScene.Sync(logic, assets, large);
            double createLarge = clock.Elapsed.TotalMilliseconds;
            MapBuildResult nudged = MapCompiler.Compile(big.Replace("\"count\":1400", "\"count\":1401"), MapScene.Sources(assets));
            clock.Restart();
            int rebuilt = MapScene.Sync(logic, assets, nudged);
            Console.WriteLine($"  {count} objects: compile {compileLarge:0} ms, create {createLarge:0} ms, " +
                              $"one more item {clock.Elapsed.TotalMilliseconds:0.0} ms ({rebuilt} changed)");

            // A structure node makes a Destructible that knows the structure by its bare name.
            logic.SceneManager.NewScene();
            MapBuildResult wall = MapCompiler.Compile("{\"name\":\"s\",\"nodes\":[{\"id\":\"w\",\"type\":\"structure\"," +
                "\"structure\":\"Structures/brick_wall.structure\",\"at\":[0,0]}]}", MapScene.Sources(assets));
            Check(wall.Ok && wall.Warnings.Count == 0, "a structure node compiles: " + string.Join("; ", wall.Errors.Concat(wall.Warnings)));
            MapScene.Sync(logic, assets, wall);
            var destructible = logic.ActiveScene.BasicEntities.Single(e => e.MapNode == "w").GetComponent<Engine.Components.DestructibleComponent>();
            Check(destructible?.Structure == "brick_wall", "the Destructible gets the bare name: " + destructible?.Structure);
            logic.SceneManager.NewScene();
        }
        finally
        {
            File.Delete(mapFile);
        }
        Console.WriteLine("Map scene checks passed.");
    }
}
