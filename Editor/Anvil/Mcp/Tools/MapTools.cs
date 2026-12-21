using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Anvil.Services;
using Engine.Editor;
using Engine.Maps;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Anvil.Mcp.Tools;

/// <summary>The map of the open scene, shared with the Map Editor tab, plus opening and picturing scenes.</summary>
[McpServerToolType]
public sealed class MapTools(EditorAutomationService editor)
{
    private const int MaxImageBytes = 2_200_000; // under 3 MiB once base64 encoded
    private const int MaxOps = 200;
    private static readonly TimeSpan EngineTimeout = TimeSpan.FromSeconds(30);
    private static readonly Regex MapName = new("^[A-Za-z0-9_ -]{1,64}$");
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [McpServerTool(Name = "maps_get_schema", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Call this first. How to write a .omap (rooms, doors, stairs, terrain, props, lights; metres, Z up), the edit operations and a good order of work. topic: examples, nodes, rules, sizes, operations, checking or tools; omit for everything.")]
    public string Schema(string? topic = null)
    {
        using var stream = typeof(MapTools).Assembly.GetManifestResourceStream("Map_Authoring.md")
                           ?? throw new McpException("NOT_FOUND: The authoring document is missing from this build.");
        string text = new StreamReader(stream).ReadToEnd().Replace("\r\n", "\n");
        if (string.IsNullOrEmpty(topic)) return text;
        int start = text.IndexOf("\n## " + topic.ToLowerInvariant(), StringComparison.Ordinal);
        if (start < 0) throw new McpException("INVALID_ARGUMENT: topic must be examples, nodes, rules, sizes, operations, checking or tools.");
        int end = text.IndexOf("\n## ", start + 4, StringComparison.Ordinal);
        return text.Substring(start + 1, (end < 0 ? text.Length : end) - start - 1);
    }

    [McpServerTool(Name = "maps_list", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Saved maps and the templates to start from, with node counts and the size in metres of what they build. Also says which map the open scene has.")]
    public CallToolResult List()
    {
        var bridge = Bridge();
        object Describe(string file)
        {
            string name = Path.GetFileNameWithoutExtension(file);
            try
            {
                MapBuildResult map = MapCompiler.Compile(File.ReadAllText(file));
                Vector4 area = PlanPicture.Extent(map);
                return new { name, ok = map.Ok, nodes = map.Spec.Nodes.Count, size = new[] { Round(area.Z - area.X - 2), Round(area.W - area.Y - 2) } };
            }
            catch (Exception e) when (e is IOException or JsonException) { return new { name, ok = false, nodes = 0, size = new[] { 0d, 0d } }; }
        }
        object[] Folder(string folder) => Directory.Exists(folder)
            ? Directory.GetFiles(folder, "*" + MapSpec.Extension).OrderBy(f => f).Select(Describe).ToArray()
            : Array.Empty<object>();
        string maps = Path.Combine(bridge.ContentSourceRoot, "Maps");
        return Result(new { open = bridge.CurrentMapPath, maps = Folder(maps), templates = Folder(Path.Combine(maps, "Templates")) });
    }

    [McpServerTool(Name = "maps_create", Destructive = true, OpenWorld = false)]
    [Description("Make a new scene with a map, from a template (maps_list) or a whole spec. Fails with UNSAVED_CHANGES if the open scene has unsaved changes, unless discardUnsaved. With attach, adds a new map to the open scene instead (spec or template optional). Writes nothing until scene_save, except with attach. Returns docId and the report.")]
    public Task<CallToolResult> Create(string requestId, string sceneGeneration, string name, CancellationToken cancellationToken,
        string? template = null, JsonElement? spec = null, bool attach = false, bool discardUnsaved = false)
    {
        return editor.DocumentWrite(requestId, new { sceneGeneration, name, template, spec = spec?.GetRawText(), attach, discardUnsaved, create = true },
            async () =>
            {
                var bridge = editor.RequireBridge(write: true);
                await Current(sceneGeneration, cancellationToken);
                if (!MapName.IsMatch(name) || name.Trim() != name)
                    throw new McpException("INVALID_ARGUMENT: name uses 1 to 64 letters, digits, spaces, '_' and '-'.");
                if (template != null && spec != null) throw new McpException("INVALID_ARGUMENT: give template or spec, not both.");
                string maps = Path.Combine(bridge.ContentSourceRoot, "Maps");
                string? text = spec?.GetRawText();
                if (template != null)
                {
                    string file = Path.Combine(maps, "Templates", Path.GetFileName(template) + MapSpec.Extension);
                    if (!File.Exists(file)) throw new McpException("NOT_FOUND: no template has that name; see maps_list.");
                    text = File.ReadAllText(file);
                }
                if (!attach && text == null) throw new McpException("INVALID_ARGUMENT: give a template or a spec.");

                MapSession.Attach(bridge);
                MapReport report;
                if (attach)
                {
                    string path = Path.Combine(maps, name + MapSpec.Extension);
                    if (File.Exists(path)) throw new McpException("ALREADY_EXISTS: a map file of that name exists.");
                    Directory.CreateDirectory(maps);
                    File.WriteAllText(path, text ?? SpecDocument.Write(new JsonObject { ["version"] = 1, ["name"] = name, ["nodes"] = new JsonArray() }));
                    report = await Answer<MapReport>(done => bridge.EnqueueAttachMap("Maps/" + name + MapSpec.Extension, done), cancellationToken);
                    if (!report.Ok) File.Delete(path);
                }
                else report = await Answer<MapReport>(done => bridge.EnqueueCreateMap(name, text!, discardUnsaved, done), cancellationToken);
                if (!report.Ok) throw new McpException(Coded(report.Error));

                await Applied(cancellationToken);
                SpecDocument? document = MapSession.Refresh();
                await Applied(cancellationToken);
                var status = editor.Status((await editor.CaptureAsync(cancellationToken)).State);
                return Result(new
                {
                    document?.DocId, document?.Revision, report.MapPath, status.SceneGeneration,
                    report = Summary(report), issues = report.Issues.Select(Issue).ToArray(),
                });
            });
    }

    [McpServerTool(Name = "maps_get", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("The open scene's map: docId, revision and, by default, a short outline (ids, types, rooms with sizes). full gives the nodes as written. Filter with ids, type, level (metres) or rect [x0,y0,x1,y1].")]
    public async Task<CallToolResult> Get(CancellationToken cancellationToken, bool full = false, string[]? ids = null,
        string? type = null, float? level = null, float[]? rect = null)
    {
        if (rect != null && rect.Length != 4) throw new McpException("INVALID_ARGUMENT: rect is [x0, y0, x1, y1].");
        var (document, report) = await OpenMap(cancellationToken);
        var root = SpecDocument.Parse(document.Text);
        var places = Places(report.Build!);
        bool Wanted(JsonObject item)
        {
            string id = SpecDocument.Str(item, "id") ?? "";
            if (ids is { Length: > 0 } && !ids.Contains(id)) return false;
            if (type != null && SpecDocument.Str(item, "type") != type) return false;
            if (level == null && rect == null) return true;
            if (!places.TryGetValue(id, out var place)) return false;
            if (level is { } z && MathF.Abs(place.level - z) > 0.5f) return false;
            return rect == null || (place.box.X <= rect[2] && place.box.Z >= rect[0] && place.box.Y <= rect[3] && place.box.W >= rect[1]);
        }
        var items = document.Items(root).Select(e => e.item).Where(Wanted).ToList();
        object nodes;
        if (full) nodes = items.Select(i => i.DeepClone()).ToArray();
        else
            nodes = items.Select(item =>
            {
                var line = new JsonObject();
                foreach (string field in new[] { "id", "type", "name", "use", "in", "on", "between", "kind", "asset", "at", "level", "count", "locked" })
                    if (SpecDocument.Field(item, field) is { } value) line[field] = value.DeepClone();
                if (report.Build!.Rooms.FirstOrDefault(r => r.Id == SpecDocument.Str(item, "id")) is { } room)
                {
                    Vector4 box = MapGeometry.BoundsOf(room.Outline);
                    line["rect"] = new JsonArray(Round(box.X), Round(box.Y), Round(box.Z), Round(box.W));
                    line["area"] = Round(room.Area);
                }
                return line;
            }).ToArray();
        var head = new JsonObject();
        foreach (string field in new[] { "name", "levels", "defaults", "materials", "groups" })
            if (ids == null && type == null && level == null && rect == null && SpecDocument.Field(root, field) is { } value)
                head[field] = full ? value.DeepClone() : value is JsonObject o ? new JsonArray(o.Select(p => (JsonNode)p.Key).ToArray()) : value.DeepClone();
        return Result(new { document.DocId, document.Revision, report.MapPath, map = head, count = items.Count, nodes });
    }

    [McpServerTool(Name = "maps_edit", Destructive = false, OpenWorld = false)]
    [Description("Apply up to 200 operations (add, set, move, duplicate, remove, rename, reparent, document, replace) to the open map as one undo step; the scene changes at once. Returns the new revision, the changed ids, the report and only the issues this edit created. preview adds plan pictures; dryRun only validates. On REVISION_CONFLICT a person or another edit got there first: read again with maps_get.")]
    public async Task<CallToolResult> Edit(string requestId, string sceneGeneration, string docId, int baseRevision, JsonElement ops,
        string label, CancellationToken cancellationToken, bool preview = false, bool dryRun = false)
    {
        var (summary, report) = await editor.DocumentWrite(requestId, new { sceneGeneration, docId, baseRevision, ops = ops.GetRawText(), label, dryRun },
            async () =>
            {
                await Current(sceneGeneration, cancellationToken);
                if (ops.ValueKind != JsonValueKind.Array || ops.GetArrayLength() is < 1 or > MaxOps)
                    throw new McpException($"INVALID_ARGUMENT: ops is an array of 1 to {MaxOps} operations.");
                if (string.IsNullOrWhiteSpace(label) || label.Length > 200)
                    throw new McpException("INVALID_ARGUMENT: label must say what changes, in 1 to 200 characters.");
                var (document, before) = await OpenMap(cancellationToken);
                if (document.DocId != docId)
                    throw new McpException("DOCUMENT_NOT_FOUND: that docId is not the open scene's map; read maps_get again.");
                var known = before.Issues.Select(i => i.ToString()).ToHashSet();
                var result = document.Apply(baseRevision, (JsonArray)JsonNode.Parse(ops.GetRawText())!, ModelTools.Author, label, dryRun);
                if (!result.Ok) Refuse(result);
                if (dryRun) return Tuple.Create<object, MapReport>(new { docId, result.Revision, dryRun, result.ChangedIds }, before);

                MapReport after = await Applied(cancellationToken) ?? before;
                if (!after.Ok)
                    throw new McpException($"{Coded(after.Error)}. The document is at revision {document.Revision} but the scene did not change; use documents_undo.");
                var fresh = after.Issues.Where(i => !known.Contains(i.ToString())).Select(Issue).ToArray();
                return Tuple.Create<object, MapReport>(new
                {
                    docId, result.Revision, result.ChangedIds, report = Summary(after), newIssues = fresh,
                    issuesInAll = after.Issues.Count,
                }, after);
            });
        var reply = Result(summary);
        if (preview && !dryRun) AddPlans(reply, report.Build!, null, null, 768);
        return reply;
    }

    [McpServerTool(Name = "maps_preview", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("A labelled top view per level (node ids, metre grid with coordinates, north up) of the open map, or of a saved map or template by name. level picks one; rect [x0,y0,x1,y1] or focus (a node id) zooms in. size 256-1536. Quick, and the viewport is not touched.")]
    public async Task<CallToolResult> Preview(CancellationToken cancellationToken, string? name = null, float? level = null,
        float[]? rect = null, string? focus = null, int size = 1024)
    {
        if (size is < 256 or > 1536) throw new McpException("INVALID_ARGUMENT: size must be 256 to 1536.");
        if (rect != null && rect.Length != 4) throw new McpException("INVALID_ARGUMENT: rect is [x0, y0, x1, y1].");
        var map = name == null ? (await OpenMap(cancellationToken)).report.Build! : Named(name);
        Vector4? area = rect == null ? null : new Vector4(rect[0], rect[1], rect[2], rect[3]);
        if (focus != null)
        {
            if (!Places(map).TryGetValue(focus, out var place)) throw new McpException("NOT_FOUND: no node of that id builds anything.");
            area = new Vector4(place.box.X - 2, place.box.Y - 2, place.box.Z + 2, place.box.W + 2);
            level ??= MapPlan.Levels(map).Where(l => l <= place.level + 0.5f).DefaultIfEmpty(0).Max();
        }
        var reply = Result(new { name, levels = MapPlan.Levels(map) });
        AddPlans(reply, map, level, area, size);
        return reply;
    }

    [McpServerTool(Name = "maps_check", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("The playability check of the open map: every issue with its node, place and a fix. With from and to (node ids or [x,y,z] points) also says whether a player can walk there and how far it is.")]
    public async Task<CallToolResult> Check(CancellationToken cancellationToken, JsonElement? from = null, JsonElement? to = null)
    {
        var (document, report) = await OpenMap(cancellationToken);
        object? walk = null;
        if (from != null || to != null)
        {
            if (from == null || to == null) throw new McpException("INVALID_ARGUMENT: give both from and to.");
            var starts = Points(report.Build!, from.Value);
            var ends = Points(report.Build!, to.Value);
            // Something may stand on the middle of a room, so a node is reached when any spot of it is.
            var found = starts.Take(3).SelectMany(a => ends.Select(b => MapCheck.Walk(report.Build!, a, b)))
                .FirstOrDefault(w => w.reachable);
            walk = new { found.reachable, distance = Round(found.distance) };
        }
        return Result(new { document.DocId, document.Revision, report = Summary(report), issues = report.Issues.Select(Issue).ToArray(), walk });
    }

    [McpServerTool(Name = "scene_open", Destructive = true, OpenWorld = false)]
    [Description("Open a scene under Content/Scenes, such as Scenes/Level.obsc. Fails with UNSAVED_CHANGES if the open scene has unsaved changes, unless discardUnsaved. Returns the new sceneGeneration.")]
    public Task<CallToolResult> Open(string requestId, string sceneGeneration, string path, CancellationToken cancellationToken,
        bool discardUnsaved = false)
    {
        return editor.DocumentWrite(requestId, new { sceneGeneration, path, discardUnsaved, open = true }, async () =>
        {
            var bridge = editor.RequireBridge(write: true);
            var state = await Current(sceneGeneration, cancellationToken);
            if (state.IsDirty && !discardUnsaved)
                throw new McpException("UNSAVED_CHANGES: the open scene has unsaved changes; scene_save it or pass discardUnsaved.");
            string root = Path.GetFullPath(Path.Combine(bridge.ContentSourceRoot, "Scenes")) + Path.DirectorySeparatorChar;
            string full = Path.GetFullPath(Path.Combine(bridge.ContentSourceRoot, path));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
                throw new McpException("NOT_FOUND: give an existing scene under Content/Scenes, such as Scenes/Level.obsc.");
            bridge.EnqueueLoadScene(Path.GetRelativePath(bridge.ContentSourceRoot, full).Replace('\\', '/'));
            var deadline = DateTime.UtcNow + EngineTimeout;
            while (true)
            {
                var now = (await editor.CaptureAsync(cancellationToken)).State;
                if (now.SceneGeneration != state.SceneGeneration) return Result(editor.Status(now));
                if (DateTime.UtcNow > deadline) throw new McpException("SCENE_LOAD_FAILED: the scene did not open; see the editor's console.");
                await Task.Delay(100, cancellationToken);
            }
        });
    }

    [McpServerTool(Name = "scene_capture", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("A picture of the real, lit scene in the viewport. Give position and target ([x,y,z]), or objectId, or node (a map node id) to frame it. Works for every scene; the editor camera is put back.")]
    public async Task<CallToolResult> Capture(CancellationToken cancellationToken, float[]? position = null, float[]? target = null,
        int? objectId = null, string? node = null)
    {
        var bridge = Bridge();
        Vector3 eye, look;
        if (position != null || target != null)
        {
            if (position is not { Length: 3 } || target is not { Length: 3 })
                throw new McpException("INVALID_ARGUMENT: position and target are both [x, y, z].");
            eye = new Vector3(position[0], position[1], position[2]);
            look = new Vector3(target[0], target[1], target[2]);
            if (Vector3.DistanceSquared(eye, look) < 0.01f) throw new McpException("INVALID_ARGUMENT: position and target are the same point.");
        }
        else
        {
            float reach = 8;
            if (node != null)
            {
                var (_, report) = await OpenMap(cancellationToken);
                if (!Places(report.Build!).TryGetValue(node, out var place)) throw new McpException("NOT_FOUND: no node of that id builds anything.");
                look = new Vector3((place.box.X + place.box.Z) / 2, (place.box.Y + place.box.W) / 2, place.level + 0.8f);
                reach = Math.Max(new Vector2(place.box.Z - place.box.X, place.box.W - place.box.Y).Length() * 1.1f, 4);
            }
            else if (objectId != null)
            {
                var state = (await editor.CaptureAsync(cancellationToken)).State;
                var found = state.Objects.FirstOrDefault(o => o.Id == objectId);
                if (found.Name == null) throw new McpException("OBJECT_NOT_FOUND: no object has that id; see scene_list_objects.");
                look = found.Position;
            }
            else throw new McpException("INVALID_ARGUMENT: give position and target, or objectId, or node.");
            eye = look + Vector3.Normalize(new Vector3(-0.6f, -1, 0.75f)) * reach;
        }
        var done = new TaskCompletionSource<(byte[]? png, string? error)>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.EnqueueCaptureView(new ViewCaptureRequest(eye, look), (png, error) => done.TrySetResult((png, error)));
        (byte[]? png, string? error) picture;
        try { picture = await done.Task.WaitAsync(EngineTimeout, cancellationToken); }
        catch (TimeoutException) { throw new McpException("EDITOR_NOT_READY: The engine did not draw the picture in time."); }
        if (picture.png == null) throw new McpException("NO_PICTURE: " + picture.error);
        var reply = Result(new { position = new[] { eye.X, eye.Y, eye.Z }, target = new[] { look.X, look.Y, look.Z } });
        if (picture.png.Length > MaxImageBytes) throw new McpException("NO_PICTURE: the picture is too large; make the viewport smaller.");
        reply.Content.Add(ImageContentBlock.FromBytes(picture.png, "image/png"));
        return reply;
    }

    [McpServerTool(Name = "assets_describe", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Size in metres, bounds around the pivot, pivot and triangles of up to 50 assets: \"model:x\" (or just x), \"prefab:x\", \"structure:path\" or \"cube\". Ask before arranging furniture.")]
    public async Task<CallToolResult> Describe(string[] assets, CancellationToken cancellationToken)
    {
        if (assets is not { Length: > 0 and <= 50 } || assets.Any(a => string.IsNullOrWhiteSpace(a) || a.Length > 256))
            throw new McpException("INVALID_ARGUMENT: give 1 to 50 asset names.");
        var bridge = Bridge();
        var described = await Answer<AssetDescription[]>(done => bridge.EnqueueDescribeAssets(assets, done), cancellationToken);
        return Result(new { assets = described });
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  SHARED
    ////////////////////////////////////////////////////////////////////////////////

    private IEditorBridge Bridge()
    {
        var bridge = editor.RequireBridge();
        MapSession.Attach(bridge);
        return bridge;
    }

    private async Task<EditorAutomationState> Current(string sceneGeneration, CancellationToken ct)
    {
        var state = (await editor.CaptureAsync(ct)).State;
        if (state.SceneGeneration != sceneGeneration)
            throw new McpException("SCENE_CHANGED: Read editor_get_status again and use its sceneGeneration.");
        if (state.Mode != Engine.Logic.GameMode.Edit) throw new McpException("WRONG_MODE: Stop Play before changing the scene.");
        return state;
    }

    private static async Task<T> Answer<T>(Action<Action<T>> ask, CancellationToken ct)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        ask(value => done.TrySetResult(value));
        try { return await done.Task.WaitAsync(EngineTimeout, ct); }
        catch (TimeoutException) { throw new McpException("EDITOR_NOT_READY: The engine did not respond in time."); }
    }

    /// <summary>The answer to the newest change of the map, or null when nothing was sent.</summary>
    private static async Task<MapReport?> Applied(CancellationToken ct)
    {
        while (MapSession.Applied is { } sent)
        {
            MapReport report;
            try { report = await sent.WaitAsync(EngineTimeout, ct); }
            catch (TimeoutException) { throw new McpException("EDITOR_NOT_READY: The engine did not apply the map in time."); }
            // A newer change replaced this one before it was built.
            if (report.Error != "superseded" || ReferenceEquals(sent, MapSession.Applied)) return report;
        }
        return null;
    }

    private async Task<(SpecDocument document, MapReport report)> OpenMap(CancellationToken ct)
    {
        Bridge();
        await Applied(ct);
        SpecDocument document = MapSession.Refresh()
                                ?? throw new McpException("NO_MAP: the open scene has no map; use maps_create or scene_open.");
        MapReport? report = await Applied(ct) ?? MapSession.Report;
        if (report?.Build == null) throw new McpException("NO_MAP: the map has not been built: " + (report?.Error ?? "try again"));
        return (document, report);
    }

    private MapBuildResult Named(string name)
    {
        string maps = Path.Combine(Bridge().ContentSourceRoot, "Maps"), file = Path.GetFileName(name) + MapSpec.Extension;
        string path = File.Exists(Path.Combine(maps, file)) ? Path.Combine(maps, file) : Path.Combine(maps, "Templates", file);
        if (!File.Exists(path)) throw new McpException("NOT_FOUND: no map or template has that name; see maps_list.");
        return MapCompiler.Compile(File.ReadAllText(path));
    }

    /// <summary>Where each node's things are: its box seen from above and the height it stands at.</summary>
    private static Dictionary<string, (Vector4 box, float level)> Places(MapBuildResult map)
    {
        var places = new Dictionary<string, (Vector4 box, float level)>(StringComparer.Ordinal);
        void Add(string nodeId, float x0, float y0, float x1, float y1, float z)
        {
            // "house/door" is also the child "door" and part of the group "house".
            var keys = new List<string> { nodeId };
            if (nodeId.Contains('/')) keys.AddRange(nodeId.Split('/'));
            foreach (string key in keys)
                places[key] = places.TryGetValue(key, out var p)
                    ? (new Vector4(Math.Min(p.box.X, x0), Math.Min(p.box.Y, y0), Math.Max(p.box.Z, x1), Math.Max(p.box.W, y1)), Math.Min(p.level, z))
                    : (new Vector4(x0, y0, x1, y1), z);
        }
        void Outline(string nodeId, Vector2[] points, float z)
        {
            Vector4 b = MapGeometry.BoundsOf(points);
            Add(nodeId, b.X, b.Y, b.Z, b.W, z);
        }
        foreach (MapRoom room in map.Rooms) Outline(room.Id, room.Outline, room.Level);
        foreach (MapWall wall in map.Walls) Outline(wall.NodeId, wall.Footprint, wall.Level);
        foreach (MapOpening o in map.Openings) Outline(o.NodeId, new[] { o.From, o.To }, o.Level);
        foreach (MapSlab s in map.Slabs.Where(s => !s.Ceiling)) Outline(s.NodeId, s.Outline, s.Top);
        foreach (MapStairs s in map.Stairs) Outline(s.NodeId, new[] { new Vector2(s.From.X, s.From.Y), new Vector2(s.To.X, s.To.Y) }, s.From.Z);
        foreach (MapObject o in map.Objects) Add(o.NodeId, o.Bounds.Min.X, o.Bounds.Min.Y, o.Bounds.Max.X, o.Bounds.Max.Y, o.Bounds.Min.Z);
        foreach (MapZone z in map.Zones) Add(z.NodeId, z.Min.X, z.Min.Y, z.Max.X, z.Max.Y, z.Min.Z);
        foreach (MapSpawn s in map.Spawns) Add(s.NodeId, s.Position.X, s.Position.Y, s.Position.X, s.Position.Y, s.Position.Z);
        foreach (MapLight l in map.Lights.Where(l => l.Kind != "sun"))
            Add(l.NodeId, l.Position.X, l.Position.Y, l.Position.X, l.Position.Y, l.Position.Z);
        return places;
    }

    // A point as given, or for a node its middle first and then spots around inside it.
    private static List<Vector3> Points(MapBuildResult map, JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() is 2 or 3 && value.EnumerateArray().All(v => v.ValueKind == JsonValueKind.Number))
        {
            float[] p = value.EnumerateArray().Select(v => v.GetSingle()).ToArray();
            return new List<Vector3> { new(p[0], p[1], p.Length == 3 ? p[2] : 0) };
        }
        if (value.ValueKind == JsonValueKind.String && Places(map).TryGetValue(value.GetString()!, out var place))
        {
            var spots = new List<Vector3>();
            foreach (float fx in new[] { 0.5f, 0.2f, 0.8f })
                foreach (float fy in new[] { 0.5f, 0.2f, 0.8f })
                    spots.Add(new Vector3(MathHelper.Lerp(place.box.X, place.box.Z, fx), MathHelper.Lerp(place.box.Y, place.box.W, fy), place.level));
            return spots;
        }
        throw new McpException("INVALID_ARGUMENT: from and to are node ids that build something, or [x, y, z] points.");
    }

    private static void AddPlans(CallToolResult reply, MapBuildResult map, float? level, Vector4? area, int size)
    {
        var levels = level is { } one ? new List<float> { one } : MapPlan.Levels(map).Take(4).ToList();
        while (true)
        {
            var pictures = levels.Select(l => PlanPicture.Draw(map, l, area ?? PlanPicture.Extent(map), size)).ToList();
            if (pictures.Sum(p => (long)p.Length) <= MaxImageBytes || size <= 256)
            {
                foreach (byte[] png in pictures) reply.Content.Add(ImageContentBlock.FromBytes(png, "image/png"));
                return;
            }
            size = Math.Max(256, size * 7 / 10);
        }
    }

    private static object Summary(MapReport report) => new
    {
        report.Ok,
        report.Error,
        rooms = report.Build?.Rooms.Count,
        objects = report.Build?.Objects.Count,
        lights = report.Build?.Lights.Count,
        warnings = report.Build?.Warnings.Take(20).Select(w => w.ToString()).ToArray(),
    };

    private static object Issue(MapIssue issue) => new
    {
        issue.Severity, issue.Id,
        at = new[] { Round(issue.Position.X), Round(issue.Position.Y), Round(issue.Position.Z) },
        issue.Message, issue.Suggestion,
    };

    private static double Round(double value) => Math.Round(value, 2);

    // Bridge errors that start with a code keep it.
    private static string Coded(string? error) =>
        error != null && error.StartsWith("UNSAVED_CHANGES", StringComparison.Ordinal) ? error : "MAP_FAILED: " + error;

    private static void Refuse(SpecApplyResult result) =>
        throw new McpException($"{result.Code ?? "INVALID"}: {string.Join("; ", result.Errors.Take(10))}. Nothing changed; the document is at revision {result.Revision}.");

    private static CallToolResult Result(object value) => new()
    {
        Content = new List<ContentBlock> { new TextContentBlock { Text = JsonSerializer.Serialize(value, Json) } },
    };
}
