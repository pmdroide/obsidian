using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Anvil.Services;
using Avalonia.Input;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Engine.Editor;
using Engine.Logic;
using Engine.Maps;
using Engine.Recources.SpecDocuments;
using Vector2 = Microsoft.Xna.Framework.Vector2;
using Vector3 = Microsoft.Xna.Framework.Vector3;
using Vector4 = Microsoft.Xna.Framework.Vector4;

namespace Anvil.ViewModels;

public sealed record MapOutlineRow(string Id, string Text, bool IsSelected, bool IsLocked);
public sealed record MapIssueRow(string Text, string? NodeId, Vector3? Position, bool IsError, string? Fix, MapIssue? Issue);
public sealed record MapPropertyRow(string Field, string Value);
public sealed record MapTemplate(string Name, string Json, MapBuildResult Preview);

/// <summary>
/// The Map Editor tab: draws and edits the open scene's map. Every change is an operation on the shared
/// <see cref="MapSession"/> document, so it is applied to the scene, can be undone and mixes with an assistant's.
/// </summary>
public partial class MapEditorViewModel : ViewModelBase
{
    public const string Author = "You";
    private static List<JsonObject> _clipboard = new();

    public static readonly (string Id, Key Key, string Label)[] Tools =
    {
        ("select", Key.V, "Select (V)"), ("room", Key.R, "Room (R)"), ("wall", Key.W, "Wall (W)"), ("floor", Key.F1, "Floor"),
        ("path", Key.P, "Path (P)"), ("door", Key.D, "Door (D)"), ("window", Key.N, "Window (N)"), ("opening", Key.F2, "Opening"),
        ("stairs", Key.S, "Stairs (S)"), ("place", Key.A, "Place (A)"), ("scatter", Key.C, "Scatter (C)"),
        ("light", Key.L, "Light (L)"), ("zone", Key.Z, "Zone (Z)"), ("spawn", Key.O, "Spawn (O)"),
    };

    public static readonly double[] GridSizes = { 0.1, 0.25, 0.5, 1 };

    private IEditorBridge? _bridge;
    private bool _subscribed, _visible;
    private int _checked;
    private Action? _showInScene;

    public ObservableCollection<MapOutlineRow> Outline { get; } = new();
    public ObservableCollection<MapIssueRow> Issues { get; } = new();
    public ObservableCollection<SpecRevision> History { get; } = new();
    public ObservableCollection<MapPropertyRow> Properties { get; } = new();
    public ObservableCollection<string> LevelNames { get; } = new();
    public ObservableCollection<string> Assets { get; } = new();
    public List<MapTemplate> Templates { get; private set; } = new();
    public HashSet<string> Selection { get; } = new(StringComparer.Ordinal);

    [ObservableProperty] private bool _hasMap;
    [ObservableProperty] private string _tool = "select";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _cursor = "";
    [ObservableProperty] private string _title = "No map";
    [ObservableProperty] private int _gridIndex = 2;
    [ObservableProperty] private int _levelIndex;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _assetSearch = "";
    [ObservableProperty] private string? _selectedAsset = "cube";
    [ObservableProperty] private string _jsonText = "";
    [ObservableProperty] private string _newName = "New Map";
    [ObservableProperty] private bool _discardUnsaved;
    [ObservableProperty] private string _propertiesTitle = "Nothing selected";

    /// <summary>The plan needs drawing again.</summary>
    public event Action? Redraw;
    public event Action? FrameRequested;
    public event Action? ToolChanged;

    public MapBuildResult? Build => MapSession.Report?.Build;
    public double GridSize => GridSizes[Math.Clamp(GridIndex, 0, GridSizes.Length - 1)];
    public bool IsDragTool => Tool is "room" or "floor" or "zone" or "scatter" or "stairs";
    public Vector3? Camera { get; private set; }
    public Vector3 CameraForward { get; private set; }
    public float CameraFieldOfView { get; private set; }
    /// <summary>Outline, under the cursor, what the camera would see if it looked there.</summary>
    public bool ShowCameraFrame { get; set; }

    private List<float> _levels = new() { 0 };
    public float Level => _levels[Math.Clamp(LevelIndex, 0, _levels.Count - 1)];

    partial void OnToolChanged(string value)
    {
        Status = value switch
        {
            "room" or "floor" or "zone" or "scatter" => "Drag a rectangle.",
            "wall" or "path" => "Click points; Enter or double-click finishes.",
            "door" or "window" or "opening" => "Click a wall.",
            "stairs" => "Drag from the lower to the upper end.",
            "place" => "Pick an asset, then click to place it. Esc stops.",
            "light" or "spawn" => "Click to place.",
            _ => "",
        };
        ToolChanged?.Invoke();
        Redraw?.Invoke();
    }

    partial void OnLevelIndexChanged(int value) => Redraw?.Invoke();
    partial void OnSearchChanged(string value) => RebuildOutline();
    partial void OnAssetSearchChanged(string value) => ListAssets();

    public void AttachBridge(IEditorBridge bridge, Action showInScene)
    {
        _bridge = bridge;
        _showInScene = showInScene;
        MapSession.Attach(bridge);
        if (_subscribed) return;
        _subscribed = true;
        MapSession.Changed += () => Dispatcher.UIThread.Post(Refresh);
        bridge.SelectionChanged += id => Dispatcher.UIThread.Post(() => FollowSceneSelection(id));
        bridge.SnapshotUpdated += snapshot =>
        {
            var camera = snapshot.Where(o => o.Kind == EditorObjectKind.Camera).Select(o => (EditorObjectSnapshot?)o).FirstOrDefault();
            if (!_visible || camera is not { } seen || Camera is { } old && Vector3.DistanceSquared(old, seen.Position) < 0.04f &&
                Vector3.DistanceSquared(CameraForward, seen.CameraForward) < 0.001f && MathF.Abs(CameraFieldOfView - seen.CameraFieldOfView) < 0.01f) return;
            Camera = seen.Position;
            CameraForward = seen.CameraForward;
            CameraFieldOfView = seen.CameraFieldOfView;
            Dispatcher.UIThread.Post(() => Redraw?.Invoke());
        };
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (!visible || _bridge == null) return;
        if (Templates.Count == 0) LoadTemplates();
        ListAssets();
        MapSession.Refresh();
        Refresh();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  DOCUMENT
    ////////////////////////////////////////////////////////////////////////////////

    private SpecDocument? Document => MapSession.Document;

    private JsonObject? Root()
    {
        try { return Document == null ? null : SpecDocument.Parse(Document.Text); }
        catch (JsonException) { return null; }
    }

    private List<(JsonObject item, JsonArray list, IReadOnlyList<JsonObject> parents)> Items() =>
        Root() is { } root && Document != null ? Document.Items(root).ToList() : new();

    private static string Id(JsonObject item) => SpecDocument.Str(item, "id") ?? "";
    private JsonObject? Find(string id) => Items().Select(e => e.item).FirstOrDefault(i => Id(i) == id);

    public bool Apply(string label, params JsonObject[] ops)
    {
        if (Document == null || ops.Length == 0) return false;
        var batch = new JsonArray(ops.Select(o => (JsonNode)o).ToArray());
        SpecApplyResult result = Document.Apply(Document.Revision, batch, Author, label);
        Status = result.Ok ? label : string.Join("\n", result.Errors.Take(3));
        return result.Ok;
    }

    private void Refresh()
    {
        SpecDocument? document = Document;
        if (HasMap != (document != null))
        {
            HasMap = document != null;
            Selection.Clear();
            if (HasMap) FrameRequested?.Invoke();
        }
        if (document == null)
        {
            Title = "No map";
            Outline.Clear();
            Issues.Clear();
            History.Clear();
            Properties.Clear();
            Redraw?.Invoke();
            return;
        }
        Title = MapSession.Path ?? "Map";
        JsonText = document.Text;
        History.Clear();
        foreach (SpecRevision revision in document.History.Reverse()) History.Add(revision);

        if (Build is { } build)
        {
            float current = Level;
            _levels = MapPlan.Levels(build);
            var names = _levels.Select(l => (build.Spec.Levels.FirstOrDefault(p => MathF.Abs(p.Value - l) < 0.01f).Key ?? "Level") +
                                            " " + l.ToString("0.##", CultureInfo.InvariantCulture) + " m").ToList();
            if (!names.SequenceEqual(LevelNames))
            {
                LevelNames.Clear();
                foreach (string name in names) LevelNames.Add(name);
                LevelIndex = Math.Max(_levels.FindIndex(l => MathF.Abs(l - current) < 0.01f), 0);
                // Refilling the list cleared the box's selection even when the index did not change.
                // Once the box has its new items; a value it already "has" would be ignored.
                Dispatcher.UIThread.Post(() => { int shown = LevelIndex; LevelIndex = -1; LevelIndex = shown; },
                    DispatcherPriority.Background);
            }
            CheckInBackground();
        }
        var ids = Items().Select(e => Id(e.item)).ToHashSet(StringComparer.Ordinal);
        Selection.RemoveWhere(id => !ids.Contains(id));
        RebuildOutline();
        RebuildProperties();
        Redraw?.Invoke();
    }

    // The walking check takes a tenth of a second or more, so it runs off the UI thread.
    private void CheckInBackground()
    {
        MapReport? report = MapSession.Report;
        if (report == null) return;
        int run = ++_checked;
        Task.Run(() => report.Issues).ContinueWith(task => Dispatcher.UIThread.Post(() =>
        {
            if (run != _checked) return;
            Issues.Clear();
            foreach (var error in report.Build.Errors) Issues.Add(new MapIssueRow(error.ToString(), error.Id, null, true, null, null));
            if (!task.IsFaulted)
                foreach (MapIssue issue in task.Result)
                    Issues.Add(new MapIssueRow((issue.Id == null ? "" : issue.Id + ": ") + issue.Message + " - " + issue.Suggestion,
                        issue.Id, issue.Position, issue.Severity == "error", FixFor(issue), issue));
            foreach (var warning in report.Build.Warnings) Issues.Add(new MapIssueRow(warning.ToString(), warning.Id, null, false, null, null));
        }));
    }

    private static string? FixFor(MapIssue issue) =>
        issue.Message.StartsWith("the door is ") ? "Widen" : issue.Message.StartsWith("floats ") ? "Drop" : null;

    [RelayCommand]
    private void Fix(MapIssueRow row)
    {
        if (Document == null || row.NodeId == null || row.Fix == null) return;
        var fields = row.Fix == "Widen" ? new JsonObject { ["width"] = 0.9, ["height"] = 2.1 } : new JsonObject { ["drop"] = true };
        Apply("fix " + row.NodeId, new JsonObject
        {
            ["op"] = "set", ["id"] = MapSession.DocumentId(Document, row.NodeId), ["fields"] = fields,
        });
    }

    [RelayCommand]
    private void GoTo(MapIssueRow row)
    {
        if (row.NodeId != null) Select(row.NodeId, false);
        if (row.Position is { } position) LevelIndex = Math.Max(_levels.FindLastIndex(l => l <= position.Z + 0.5f), 0);
    }

    public void Undo() => Document?.Undo(Author);
    public void Redo() => Document?.Redo(Author);
    [RelayCommand] private void UndoStep() => Undo();
    [RelayCommand] private void RedoStep() => Redo();

    [RelayCommand]
    private void ApplyJson()
    {
        if (Document == null) return;
        JsonNode? spec;
        try { spec = JsonNode.Parse(JsonText, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip }); }
        catch (JsonException e) { Status = e.Message; return; }
        Apply("edit JSON", new JsonObject { ["op"] = "replace", ["spec"] = spec });
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  SELECTION, OUTLINE, PROPERTIES
    ////////////////////////////////////////////////////////////////////////////////

    public bool IsSelected(string nodeId) =>
        Selection.Count > 0 && Document != null && (Selection.Contains(nodeId) ||
        nodeId.Contains('/') && Selection.Contains(MapSession.DocumentId(Document, nodeId)));

    public void Select(string? nodeId, bool add)
    {
        string? id = nodeId == null || Document == null ? null : MapSession.DocumentId(Document, nodeId);
        if (!add) Selection.Clear();
        if (id != null && !(add && Selection.Remove(id))) Selection.Add(id);
        SelectInScene(nodeId);
        RebuildOutline();
        RebuildProperties();
        Redraw?.Invoke();
    }

    private bool _fromScene;

    private void SelectInScene(string? nodeId)
    {
        if (_bridge == null || _fromScene) return;
        if (nodeId == null) { _bridge.RequestSelect(null); return; }
        var found = _bridge.Snapshot.Where(o => o.MapNode != null &&
            (o.MapNode == nodeId || o.MapNode.StartsWith(nodeId + "/") || o.MapNode.StartsWith(nodeId + "#")))
            .Select(o => (int?)o.Id).FirstOrDefault();
        if (found != null) _bridge.RequestSelect(found);
    }

    private void FollowSceneSelection(int? id)
    {
        if (_bridge == null || !_visible || id == null || Document == null) return;
        string? node = _bridge.Snapshot.Where(o => o.Id == id).Select(o => o.MapNode).FirstOrDefault();
        if (node == null) return;
        int end = node.LastIndexOf('#');
        if (end > 0) node = node[..end];
        int slash = node.LastIndexOf('/');
        if (Build?.Objects.FirstOrDefault(o => o.Key == node || o.Key.StartsWith(node + "#")) is { } made) node = made.NodeId;
        else if (slash > 0) node = node[..slash];
        if (IsSelected(node)) return;
        _fromScene = true;
        Select(node, false);
        _fromScene = false;
    }

    private void RebuildOutline()
    {
        Outline.Clear();
        foreach (var (item, _, parents) in Items())
        {
            string id = Id(item), type = SpecDocument.Str(item, "type") ?? "group";
            if (Search.Length > 0 && !id.Contains(Search, StringComparison.OrdinalIgnoreCase) &&
                !type.Contains(Search, StringComparison.OrdinalIgnoreCase)) continue;
            bool locked = item["locked"] is JsonValue v && v.TryGetValue(out bool l) && l;
            string room = SpecDocument.Str(item, "in") is { } inside ? "  in " + inside : "";
            Outline.Add(new MapOutlineRow(id, new string(' ', parents.Count * 3) + id + "  (" + type + ")" + room,
                Selection.Contains(id), locked));
        }
    }

    [RelayCommand] private void SelectRow(MapOutlineRow row) => Select(row.Id, false);

    [RelayCommand]
    private void ToggleLock(MapOutlineRow row) => Apply((row.IsLocked ? "unlock " : "lock ") + row.Id,
        new JsonObject { ["op"] = "set", ["id"] = row.Id, ["fields"] = new JsonObject { ["locked"] = !row.IsLocked } });

    private static readonly JsonSerializerOptions Readable = new()
        { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private void RebuildProperties()
    {
        Properties.Clear();
        var selected = Items().Select(e => e.item).Where(i => Selection.Contains(Id(i))).ToList();
        if (selected.Count == 0)
        {
            PropertiesTitle = "The map";
            var root = Root();
            if (root == null) return;
            foreach (string field in new[] { "name", "seed", "levels", "materials", "defaults" })
                Properties.Add(new MapPropertyRow(field, Show(SpecDocument.Field(root, field))));
            return;
        }
        string[] types = selected.Select(i => SpecDocument.Str(i, "type") ?? "group").Distinct().ToArray();
        PropertiesTitle = selected.Count == 1 ? Id(selected[0]) + " (" + types[0] + ")" : selected.Count + " nodes";
        var fields = types.Select(t => (MapSpecParser.TypeFields.TryGetValue(t, out var f) ? f : Array.Empty<string>()).AsEnumerable())
            .Aggregate((a, b) => a.Intersect(b)).Concat(new[] { "name", "level" }).Distinct();
        foreach (string field in fields)
        {
            var values = selected.Select(i => Show(SpecDocument.Field(i, field))).Distinct().ToList();
            Properties.Add(new MapPropertyRow(field, values.Count == 1 ? values[0] : "(differs)"));
        }
    }

    private static string Show(JsonNode? node) => node == null ? "" :
        node is JsonValue v && v.TryGetValue(out string? text) ? text ?? "" : node.ToJsonString(Readable);

    /// <summary>A property box lost focus: JSON if it reads as JSON, else text; empty removes the field.</summary>
    public void SetProperty(string field, string value)
    {
        if (value == "(differs)" || Properties.FirstOrDefault(p => p.Field == field)?.Value == value) return;
        JsonNode? node = null;
        if (value.Trim().Length > 0)
        {
            try { node = JsonNode.Parse(value); }
            catch (JsonException) { node = JsonValue.Create(value); }
        }
        if (Selection.Count == 0)
            Apply("set " + field, new JsonObject { ["op"] = "document", ["fields"] = new JsonObject { [field] = node } });
        else
            Apply("set " + field, Selection.Select(id => new JsonObject
            {
                ["op"] = "set", ["id"] = id, ["fields"] = new JsonObject { [field] = node?.DeepClone() },
            }).ToArray());
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  EDITING
    ////////////////////////////////////////////////////////////////////////////////

    private static double N(float value) => Math.Round(value, 3);
    private static JsonArray Point(Vector2 p) => new(N(p.X), N(p.Y));
    private static JsonArray Rect(Vector2 a, Vector2 b) =>
        new(N(Math.Min(a.X, b.X)), N(Math.Min(a.Y, b.Y)), N(Math.Max(a.X, b.X)), N(Math.Max(a.Y, b.Y)));

    private string NewId(string stem)
    {
        var taken = Items().Select(e => Id(e.item)).ToHashSet(StringComparer.Ordinal);
        for (int n = 1; ; n++)
            if (!taken.Contains(stem + "_" + n)) return stem + "_" + n;
    }

    private void Add(JsonObject node, bool select = true)
    {
        if (Level != 0 && node["level"] == null)
        {
            string? name = Build?.Spec.Levels.FirstOrDefault(p => MathF.Abs(p.Value - Level) < 0.01f).Key;
            node["level"] = name != null ? JsonValue.Create(name) : JsonValue.Create(N(Level));
        }
        string id = (string)node["id"]!;
        if (Apply("add " + id, new JsonObject { ["op"] = "add", ["item"] = node }) && select) Select(id, false);
    }

    private JsonObject Node(string type, string? stem = null) => new() { ["id"] = NewId(stem ?? type), ["type"] = type };

    /// <summary>A rectangle or stairs dragged from one point to another.</summary>
    public void Drag(Vector2 from, Vector2 to)
    {
        if (Tool == "stairs")
        {
            var node = Node("stairs");
            float above = _levels.Where(l => l > Level + 0.5f).DefaultIfEmpty(Level + 3.2f).Min();
            node["from"] = new JsonArray(N(from.X), N(from.Y), N(Level));
            node["to"] = new JsonArray(N(to.X), N(to.Y), N(above));
            node["width"] = 1.1;
            Add(node);
            return;
        }
        if (Math.Abs(to.X - from.X) < 0.2f || Math.Abs(to.Y - from.Y) < 0.2f) return;
        var made = Node(Tool);
        made["rect"] = Rect(from, to);
        if (Tool == "scatter")
        {
            made["assets"] = new JsonArray(SelectedAsset ?? "cube");
            made["count"] = 12;
            made["minDistance"] = 1;
        }
        Add(made);
    }

    public void AddLine(List<Vector2> points)
    {
        var node = Node(Tool);
        var list = new JsonArray(points.Select(p => (JsonNode)Point(p)).ToArray());
        node["points"] = list;
        if (Tool == "path") node["width"] = 3;
        Add(node);
    }

    public void Place(Vector2 at)
    {
        if (Tool == "place")
        {
            string asset = SelectedAsset ?? "cube";
            string stem = asset.Split(':', '/')[^1].Split('.')[0].ToLowerInvariant();
            stem = new string(stem.Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray());
            var node = Node(asset.StartsWith("structure:") ? "structure" : "place", stem.Length == 0 ? "prop" : stem);
            if (asset.StartsWith("structure:"))
            {
                node["structure"] = asset["structure:".Length..];
                node["anchor"] = "centre"; // lands where it was clicked
            }
            else node["asset"] = asset;
            if (asset == "cube") node["size"] = new JsonArray(1, 1, 1);
            node["at"] = Point(at);
            Add(node, select: false);
        }
        else if (Tool is "light" or "spawn")
        {
            var node = Node(Tool);
            node["at"] = Point(at);
            if (Tool == "spawn" && Build?.Spawns.Any(s => s.Kind == "player") == true) node["kind"] = "enemy";
            Add(node);
        }
    }

    /// <summary>A door or window on the wall nearest to a click.</summary>
    public void AddOpening(Vector2 at)
    {
        if (Build == null) return;
        (string owner, string field, JsonNode? value, float offset, float distance) best = ("", "", null, 0, 0.6f);
        void Try(Vector2 a, Vector2 b, string owner, string field, JsonNode value)
        {
            float length = Vector2.Distance(a, b);
            if (length < 0.1f) return;
            Vector2 along = (b - a) / length;
            float t = Math.Clamp(Vector2.Dot(at - a, along), 0, length);
            float distance = Vector2.Distance(at, a + along * t);
            // "offset" is measured from the west or south end.
            bool backwards = Math.Abs(along.X) > Math.Abs(along.Y) ? along.X < 0 : along.Y < 0;
            if (distance < best.distance) best = (owner, field, value, backwards ? length - t : t, distance);
        }
        foreach (MapRoom room in Build.Rooms.Where(r => MathF.Abs(r.Level - Level) < 0.5f))
        {
            JsonObject? item = Find(room.Id);
            if (item == null) continue;
            bool rectangle = SpecDocument.Field(item, "rect") != null;
            for (int i = 0; i < room.Outline.Length; i++)
                Try(room.Outline[i], room.Outline[(i + 1) % room.Outline.Length], room.Id, "wall",
                    rectangle ? JsonValue.Create(new[] { "south", "east", "north", "west" }[i])! : JsonValue.Create(i)!);
        }
        foreach (var (item, _, _) in Items().Where(e => SpecDocument.Str(e.item, "type") == "wall"))
            if (SpecDocument.Field(item, "points") is JsonArray points)
                for (int i = 0; i + 1 < points.Count; i++)
                    if (points[i] is JsonArray a && points[i + 1] is JsonArray b)
                        Try(new Vector2((float)Number(a[0]), (float)Number(a[1])), new Vector2((float)Number(b[0]), (float)Number(b[1])),
                            Id(item), "segment", JsonValue.Create(i)!);
        if (best.value == null) { Status = "Click on a wall."; return; }

        var node = Node(Tool);
        node[best.field == "segment" ? "on" : "in"] = best.owner;
        node[best.field] = best.value;
        float width = Tool == "window" ? 1.2f : 0.9f;
        node["offset"] = Math.Round(Math.Max(Math.Round(best.offset / GridSize) * GridSize, width / 2 + 0.1), 3);
        node["width"] = N(width);
        Add(node);
    }

    private static double Number(JsonNode? node) => node is JsonValue v && v.TryGetValue(out double d) ? d :
        node is JsonValue w && w.TryGetValue(out int i) ? i : 0;

    public void Move(Vector2 by)
    {
        if (Selection.Count == 0 || by == Vector2.Zero) return;
        Apply("move " + string.Join(", ", Selection), Ids("move", ("by", new JsonArray(N(by.X), N(by.Y), 0))));
    }

    private JsonObject Ids(string op, params (string, JsonNode)[] more)
    {
        var result = new JsonObject { ["op"] = op, ["ids"] = new JsonArray(Selection.Select(n => (JsonNode)n).ToArray()) };
        foreach (var (name, value) in more) result[name] = value;
        return result;
    }

    public void Delete()
    {
        if (Selection.Count > 0) Apply("delete " + string.Join(", ", Selection), Ids("remove", ("cascade", JsonValue.Create(true)!)));
    }

    public void Duplicate()
    {
        if (Selection.Count > 0)
            Apply("duplicate " + string.Join(", ", Selection), Ids("duplicate", ("by", new JsonArray(GridSize * 2, -GridSize * 2, 0))));
    }

    public void Copy() => _clipboard = Items().Select(e => e.item).Where(i => Selection.Contains(Id(i)))
        .Select(i => (JsonObject)i.DeepClone()).ToList();

    public void Paste(Vector2 at)
    {
        if (_clipboard.Count == 0 || Document == null) return;
        var taken = Items().Select(e => Id(e.item)).ToHashSet(StringComparer.Ordinal);
        var adapter = new MapSpecAdapter();
        var centres = _clipboard.Select(adapter.Position).ToList();
        var by = new[] { at.X - centres.Average(c => c[0]), at.Y - centres.Average(c => c[1]), 0.0 };
        var ops = new List<JsonObject>();
        var ids = new List<string>();
        foreach (JsonObject source in _clipboard)
        {
            var copy = (JsonObject)source.DeepClone();
            string id = Id(copy);
            for (int n = 2; taken.Contains(id); n++) id = Id(source) + "_" + n;
            taken.Add(id);
            copy["id"] = id;
            copy.Remove("locked");
            adapter.Move(copy, by, 0, new double[3]);
            ops.Add(new JsonObject { ["op"] = "add", ["item"] = copy });
            ids.Add(id);
        }
        if (!Apply("paste " + string.Join(", ", ids), ops.ToArray())) return;
        Selection.Clear();
        foreach (string id in ids) Selection.Add(id);
        RebuildOutline();
        RebuildProperties();
    }

    public void RotateOrTool()
    {
        if (Selection.Count == 0) { Tool = "room"; return; }
        Apply("rotate " + string.Join(", ", Selection), Ids("move", ("rotateZ", JsonValue.Create(45.0)!)));
    }

    public void SelectIn(Vector2 a, Vector2 b, MapBuildResult? build)
    {
        if (build == null || Document == null) return;
        var min = Vector2.Min(a, b);
        var max = Vector2.Max(a, b);
        Selection.Clear();
        foreach (PlanShape shape in MapPlan.Build(build, Level))
            if (!shape.Below && shape.Kind is not (PlanKind.Terrain or PlanKind.Wall) &&
                shape.Points.All(p => p.X >= min.X && p.X <= max.X && p.Y >= min.Y && p.Y <= max.Y))
                Selection.Add(MapSession.DocumentId(Document, shape.NodeId));
        RebuildOutline();
        RebuildProperties();
    }

    /// <summary>The rectangle of the one selected node that has one, for its resize handles.</summary>
    public Vector4? SelectedRect()
    {
        if (Selection.Count != 1) return null;
        var found = Items().FirstOrDefault(e => Id(e.item) == Selection.First());
        if (found.item == null || found.parents.Count > 0 || SpecDocument.Field(found.item, "rect") is not JsonArray r || r.Count != 4)
            return null;
        return new Vector4((float)Number(r[0]), (float)Number(r[1]), (float)Number(r[2]), (float)Number(r[3]));
    }

    /// <summary>Handles 0-3 are the corners, 4-7 the south, east, north and west edges.</summary>
    public void Resize(int handle, Vector2 to)
    {
        if (SelectedRect() is not { } old) return;
        var rect = old;
        if (handle is 0 or 3 or 7) rect.X = Math.Min(to.X, old.Z - 0.2f);
        if (handle is 1 or 2 or 5) rect.Z = Math.Max(to.X, old.X + 0.2f);
        if (handle is 0 or 1 or 4) rect.Y = Math.Min(to.Y, old.W - 0.2f);
        if (handle is 2 or 3 or 6) rect.W = Math.Max(to.Y, old.Y + 0.2f);

        string id = Selection.First();
        var ops = new List<JsonObject> { SetRect(id, rect) };
        // Rooms sharing a wall with this one follow it, so the wall stays shared.
        var item = Find(id);
        if (item != null && SpecDocument.Str(item, "type") == "room")
            foreach (var (other, _, parents) in Items())
            {
                if (parents.Count > 0 || Id(other) == id || SpecDocument.Str(other, "type") != "room" ||
                    Show(SpecDocument.Field(other, "level")) != Show(SpecDocument.Field(item, "level")) ||
                    SpecDocument.Field(other, "rect") is not JsonArray r || r.Count != 4) continue;
                var o = new Vector4((float)Number(r[0]), (float)Number(r[1]), (float)Number(r[2]), (float)Number(r[3]));
                var moved = o;
                bool Same(float a, float b) => MathF.Abs(a - b) < 0.01f;
                bool alongY = o.Y < old.W - 0.01f && o.W > old.Y + 0.01f, alongX = o.X < old.Z - 0.01f && o.Z > old.X + 0.01f;
                if (alongY && Same(o.X, old.Z)) moved.X = rect.Z;
                if (alongY && Same(o.Z, old.X)) moved.Z = rect.X;
                if (alongX && Same(o.Y, old.W)) moved.Y = rect.W;
                if (alongX && Same(o.W, old.Y)) moved.W = rect.Y;
                if (moved != o) ops.Add(SetRect(Id(other), moved));
            }
        Apply("resize " + id, ops.ToArray());
    }

    private static JsonObject SetRect(string id, Vector4 r) => new()
    {
        ["op"] = "set", ["id"] = id, ["fields"] = new JsonObject { ["rect"] = new JsonArray(N(r.X), N(r.Y), N(r.Z), N(r.W)) },
    };

    ////////////////////////////////////////////////////////////////////////////////
    //  NEW MAPS AND ASSETS
    ////////////////////////////////////////////////////////////////////////////////

    private void LoadTemplates()
    {
        string folder = Path.Combine(_bridge!.ContentSourceRoot, "Maps", "Templates");
        if (!Directory.Exists(folder)) return;
        Templates = Directory.GetFiles(folder, "*.omap").OrderBy(f => f).Select(file =>
        {
            string json = File.ReadAllText(file);
            return new MapTemplate(Path.GetFileNameWithoutExtension(file).Replace('_', ' '), json, MapCompiler.Compile(json));
        }).ToList();
        OnPropertyChanged(nameof(Templates));
    }

    private void ListAssets()
    {
        if (_bridge == null) return;
        var all = new List<string> { "cube" };
        all.AddRange(_bridge.AvailableModelKeys.Select(k => "model:" + k));
        all.AddRange(Engine.Logic.Prefab.List().Select(p => "prefab:" + p));
        string content = _bridge.ContentSourceRoot;
        if (Directory.Exists(content))
            all.AddRange(Directory.EnumerateFiles(content, "*.structure", SearchOption.AllDirectories)
                .Select(f => "structure:" + Path.GetRelativePath(content, f).Replace('\\', '/'))
                .Where(f => !f.StartsWith("structure:bin/") && !f.StartsWith("structure:obj/")));
        string? keep = SelectedAsset;
        Assets.Clear();
        foreach (string asset in all.Where(a => a.Contains(AssetSearch, StringComparison.OrdinalIgnoreCase))) Assets.Add(asset);
        SelectedAsset = keep != null && Assets.Contains(keep) ? keep : Assets.FirstOrDefault();
    }

    [RelayCommand]
    private void NewMap(MapTemplate template)
    {
        if (_bridge == null) return;
        Status = "Creating...";
        _bridge.EnqueueCreateMap(NewName, template.Json, DiscardUnsaved, report => Dispatcher.UIThread.Post(() => Created(report)));
    }

    [RelayCommand]
    private void AddToScene()
    {
        if (_bridge == null) return;
        string path = Path.Combine(_bridge.ContentSourceRoot, "Maps", NewName.Trim() + MapSpec.Extension);
        if (NewName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || NewName.Trim().Length == 0) { Status = "Give the map a file name."; return; }
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "{\n  \"version\": 1,\n  \"name\": " + JsonSerializer.Serialize(NewName.Trim()) + ",\n  \"nodes\": []\n}\n");
        }
        _bridge.EnqueueAttachMap("Maps/" + NewName.Trim() + MapSpec.Extension,
            report => Dispatcher.UIThread.Post(() => Created(report)));
    }

    private void Created(MapReport report)
    {
        Status = report.Ok ? "Save the scene (Ctrl+S) to keep the map." : report.Error ?? "";
        if (!report.Ok) return;
        DiscardUnsaved = false;
        MapSession.Refresh();
        Refresh();
        FrameRequested?.Invoke();
        _showInScene?.Invoke();
    }

    [RelayCommand] private void Frame() => FrameRequested?.Invoke();
    [RelayCommand] private void PickTool(string tool) => Tool = tool;
}
