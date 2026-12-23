using System.Text.Json;
using Anvil.Mcp;
using Anvil.Mcp.Tools;
using Engine.Logic;
using Engine.Maps;
using Microsoft.Xna.Framework.Graphics;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

internal static partial class MapChecks
{
    /// <summary>The map MCP tools against a real bridge and scene, with this thread as the game thread.</summary>
    private static void RunTools(Engine.Editor.EditorBridge bridge, MainSceneLogic logic, GraphicsDevice graphics, Action<int> pump)
    {
        var captureAfterDraw = typeof(Engine.Editor.EditorBridge).GetMethod("CaptureAfterDraw",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        T Wait<T>(Task<T> task)
        {
            var deadline = DateTime.UtcNow.AddSeconds(60);
            while (!task.IsCompleted)
            {
                Check(DateTime.UtcNow < deadline, "the map tool answered in time");
                pump(1);
                captureAfterDraw.Invoke(bridge, [graphics]);
                Thread.Sleep(1);
            }
            return task.GetAwaiter().GetResult();
        }
        string Refused(Task<CallToolResult> task)
        {
            try { Wait(task); }
            catch (McpException e) { return e.Message; }
            return "";
        }
        static JsonElement Body(CallToolResult result) =>
            JsonDocument.Parse(result.Content.OfType<TextContentBlock>().First().Text).RootElement;
        static List<byte[]> Pictures(CallToolResult result) =>
            result.Content.OfType<ImageContentBlock>().Select(i => i.DecodedData.ToArray()).ToList();
        static JsonElement Value(object value) => JsonSerializer.SerializeToElement(value);

        const string name = "zz_tool_check";
        string mapFile = Path.Combine(Engine.Recources.GameInfo.SourceContentRoot, "Maps", name + ".omap");
        File.Delete(mapFile);
        var service = new EditorAutomationService();
        service.AttachBridge(bridge);
        service.Start();
        service.ReadOnly = false;
        var tools = new MapTools(service);
        var models = new ModelTools(service);
        string Generation() => Wait(service.CaptureAsync(default)).State.SceneGeneration;
        try
        {
            Check(tools.Schema("tools").Contains("maps_create") && tools.Schema().Contains("## nodes"), "the schema comes with the editor");
            Check(Body(tools.List()).GetProperty("templates").GetArrayLength() == 6, "the templates are listed");

            logic.ActiveScene.IsDirty = true;
            Check(Refused(tools.Create("t-dirty", Generation(), name, default, template: "corner_shop")).Contains("UNSAVED_CHANGES"),
                "an unsaved scene is not thrown away");
            var made = Body(Wait(tools.Create("t-create", Generation(), name, default, template: "corner_shop", discardUnsaved: true)));
            string docId = made.GetProperty("docId").GetString()!, generation = made.GetProperty("sceneGeneration").GetString()!;
            Check(made.GetProperty("report").GetProperty("ok").GetBoolean() && logic.ActiveScene.MapPath == "Maps/" + name + ".omap",
                "maps_create makes a scene with the map");

            var outline = Body(Wait(tools.Get(default)));
            int revision = outline.GetProperty("revision").GetInt32();
            Check(outline.GetProperty("docId").GetString() == docId && outline.GetProperty("nodes").EnumerateArray()
                    .Any(n => n.GetProperty("id").GetString() == "shop" && n.GetProperty("area").GetDouble() > 10),
                "maps_get outlines the rooms with their size");
            var one = Body(Wait(tools.Get(default, full: true, ids: new[] { "counter" })));
            Check(one.GetProperty("count").GetInt32() == 1, "and filters by id");

            var lamp = Value(new object[] { new { op = "add", item = new { id = "crate", type = "place", asset = "cube", @in = "storage" } } });
            var dry = Body(Wait(tools.Edit("t-dry", generation, docId, revision, lamp, "try a crate", default, dryRun: true)));
            Check(dry.GetProperty("dryRun").GetBoolean() && logic.ActiveScene.BasicEntities.All(e => e.MapNode != "crate"),
                "a dry run changes nothing");
            var edited = Wait(tools.Edit("t-edit", generation, docId, revision, lamp, "add a crate", default, preview: true));
            Check(Body(edited).GetProperty("report").GetProperty("ok").GetBoolean() && Pictures(edited).Count >= 1 &&
                  logic.ActiveScene.BasicEntities.Any(e => e.MapNode == "crate"), "maps_edit changes the scene and returns a plan");
            var repeat = Wait(tools.Edit("t-edit", generation, docId, revision, lamp, "add a crate", default, preview: true));
            Check(Body(repeat).GetRawText() == Body(edited).GetRawText(), "a retried edit is not applied twice");
            var clash = Value(new object[] { new { op = "set", id = "crate", fields = new { asset = "cube", size = new[] { 1, 1, 1 } } } });
            Check(Refused(tools.Edit("t-old", generation, docId, revision, clash, "stale", default)).Contains("REVISION_CONFLICT"),
                "an old edit of a node that changed since is refused");
            Check(Refused(tools.Edit("t-scene", "nope", docId, revision, lamp, "stale scene", default)).Contains("SCENE_CHANGED"),
                "an edit for another scene is refused");

            var walk = Body(Wait(tools.Check(default, Value("start"), Value("storage"))));
            Check(walk.GetProperty("walk").GetProperty("reachable").GetBoolean() &&
                  walk.GetProperty("walk").GetProperty("distance").GetDouble() > 3, "maps_check says the storage can be walked to");

            var plan = Pictures(Wait(tools.Preview(default)));
            Check(plan.Count >= 1 && plan[0].Length > 1000 && plan[0][1] == (byte)'P', "maps_preview draws the plan");
            File.WriteAllBytes(Path.Combine(AppContext.BaseDirectory, "modelgen-output", "plan.png"), plan[0]);
            var near = Pictures(Wait(tools.Preview(default, focus: "storage", size: 512)));
            Check(near.Count == 1, "and can zoom to one node");

            var sizes = Body(Wait(tools.Describe(new[] { "cube", "model:nothing" }, default))).GetProperty("assets");
            Check(sizes[0].GetProperty("size")[0].GetDouble() == 2 && sizes[0].GetProperty("pivot").GetString() == "centre" &&
                  !sizes[1].GetProperty("found").GetBoolean(), "assets_describe gives metres and pivots");

            var shot = Pictures(Wait(tools.Capture(default, node: "shop")));
            Check(shot.Count == 1 && shot[0].Length > 100, "scene_capture frames a node");

            var undone = Body(Wait(models.Undo("t-undo", docId)));
            pump(2);
            Check(undone.GetProperty("revision").GetInt32() > revision && logic.ActiveScene.BasicEntities.All(e => e.MapNode != "crate"),
                "documents_undo takes the map and the scene back");

            service.ReadOnly = true;
            Check(Refused(tools.Edit("t-readonly", generation, docId, revision, lamp, "no", default)).Contains("READ_ONLY"),
                "map writes are refused while read-only");
            service.ReadOnly = false;

            Check(Refused(tools.Open("t-open-dirty", Generation(), "Scenes/DemolitionTest.obsc", default)).Contains("UNSAVED_CHANGES"),
                "scene_open keeps unsaved work");
            Check(Refused(tools.Open("t-outside", Generation(), "../Program.cs", default, discardUnsaved: true)).Contains("NOT_FOUND"),
                "and only opens scenes in Content/Scenes");
            logic.ActiveScene.IsDirty = false;
            Check(Refused(tools.Get(default)).Length == 0, "the map is still open");
        }
        finally
        {
            service.Stop(true);
            File.Delete(mapFile);
        }
        Console.WriteLine("Map tool checks passed.");
    }
}
