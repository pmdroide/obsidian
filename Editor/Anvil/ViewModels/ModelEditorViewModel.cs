using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.Services;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Engine.Editor;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Anvil.ViewModels;

/// <summary>A row of the part tree.</summary>
public sealed class ModelPartNode
{
    public string Name { get; init; } = "";
    public string Shape { get; init; } = "";
    public IBrush Swatch { get; init; } = Brushes.Gray;
    public ObservableCollection<ModelPartNode> Children { get; } = new();
    public bool IsExpanded { get; set; } = true;
    /// <summary>Someone else's last change touched this part.</summary>
    public bool IsChanged { get; init; }
    public IBrush NameBrush => IsChanged ? Brushes.Gold : Brushes.Gainsboro;
}

public sealed record ModelIssueRow(string Text, string? PartName, bool IsError);

/// <summary>
/// The Model Editor tab: edits a <see cref="SpecDocument"/> only through operations, so every change can be undone
/// and an assistant can work on the same document.
/// </summary>
public partial class ModelEditorViewModel : ViewModelBase
{
    public const string Author = "You";
    private static string? _clipboard;

    public static readonly (string Key, string Label)[] Templates =
    {
        ("", "New"), ("crate", "Crate"), ("table", "Table"), ("barrel", "Barrel"),
        ("lamp_post", "Lamp post"), ("stairs", "Stairs"), ("window_frame", "Window frame"),
        ("chest_default", "Painted chest"), ("chest_pixel", "Pixel chest"), ("figure", "Rigged figure"),
    };

    private IEditorBridge? _bridge;
    private Action<string, bool>? _placeKey;
    private bool _subscribed;

    public SpecDocument? Document { get; private set; }
    public ModelBuildReport? Report { get; private set; }

    public ObservableCollection<ModelPartNode> Parts { get; } = new();
    public ObservableCollection<ModelIssueRow> Issues { get; } = new();
    public ObservableCollection<SpecRevision> History { get; } = new();
    public List<string> Selection { get; } = new();

    [ObservableProperty] private string _title = "No model open";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _lastChange = "";
    [ObservableProperty] private string _stats = "";
    [ObservableProperty] private bool _isViewOnly;
    [ObservableProperty] private bool _hasDocument;
    [ObservableProperty] private bool _showJson;

    /// <summary>What dragging a handle does: "Move", "Rotate" or "Size".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMoveTool), nameof(IsRotateTool), nameof(IsSizeTool))]
    private string _handleTool = "Move";

    public bool IsMoveTool => HandleTool == "Move";
    public bool IsRotateTool => HandleTool == "Rotate";
    public bool IsSizeTool => HandleTool == "Size";

    [RelayCommand]
    private void PickHandleTool(string tool)
    {
        HandleTool = tool;
        // Clicking the button that is already down would otherwise leave it up.
        OnPropertyChanged(nameof(IsMoveTool));
        OnPropertyChanged(nameof(IsRotateTool));
        OnPropertyChanged(nameof(IsSizeTool));
    }
    [ObservableProperty] private string _jsonText = "";
    [ObservableProperty] private string _jsonError = "";
    [ObservableProperty] private bool _hasRecovery;
    [ObservableProperty] private bool _wireframe;
    [ObservableProperty] private bool _normals;
    [ObservableProperty] private bool _bounds;
    [ObservableProperty] private bool _grid = true;
    [ObservableProperty] private bool _pivot = true;
    [ObservableProperty] private bool _scaleFigure;
    [ObservableProperty] private int _snapIndex = 1;
    [ObservableProperty] private int _angleSnapIndex = 1;

    public static readonly double[] SnapSteps = { 0.01, 0.05, 0.1, 0.5 };
    public static readonly double[] AngleSteps = { 5, 15, 45 };
    public double SnapStep => SnapSteps[Math.Clamp(SnapIndex, 0, SnapSteps.Length - 1)];
    public double AngleStep => AngleSteps[Math.Clamp(AngleSnapIndex, 0, AngleSteps.Length - 1)];

    public float Yaw = 35, Pitch = 25, Distance = 1;
    public XnaVector3 Pan;
    public int PreviewWidth = 768, PreviewHeight = 768;

    /// <summary>Raised when the tree, the selection or the document changed, so the view rebuilds its panels.</summary>
    public event Action? Refreshed;
    /// <summary>Raised when something other than this editor opened or changed a model document.</summary>
    public event Action? AssistantActivity;

    private HashSet<string> _changedByOthers = new();

    public IEditorBridge? Bridge => _bridge;

    public void AttachBridge(IEditorBridge bridge, Action<string, bool> placeKey)
    {
        _bridge = bridge;
        _placeKey = placeKey;
        if (_subscribed) return;
        _subscribed = true;
        SpecDocumentStore.Opened += document => Dispatcher.UIThread.Post(() =>
        {
            if (document.History.FirstOrDefault()?.Author == Author) return;
            // Shown only if nothing else is open, so nobody's work is replaced under them.
            if (Document == null) Open(document);
            AssistantActivity?.Invoke();
        });
        SpecDocumentStore.Changed += (document, revision, ids) => Dispatcher.UIThread.Post(() =>
        {
            if (revision.Author != Author) AssistantActivity?.Invoke();
            if (document != Document) return;
            _changedByOthers = revision.Author == Author ? new() : ids.ToHashSet();
            if (revision.Author != Author)
                LastChange = $"{revision.Author}: {revision.Label}";
            Rebuild();
        });
        HasRecovery = SpecDocumentStore.RecoveryFiles().Count > 0;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  OPENING
    ////////////////////////////////////////////////////////////////////////////////

    public static string TemplateText(IEditorBridge bridge, string key)
    {
        if (string.IsNullOrEmpty(key))
            return "{\n  \"version\": 1,\n  \"name\": \"New Model\",\n  \"materials\": {\n" +
                   "    \"clay\": { \"color\": \"#B07A55\", \"roughness\": 0.7 }\n  },\n  \"parts\": [\n" +
                   "    { \"shape\": \"box\", \"name\": \"cube\", \"size\": [1, 1, 1], \"position\": [0, 0, 0.5], \"material\": \"clay\" }\n  ]\n}";
        return File.ReadAllText(Path.Combine(bridge.ContentSourceRoot, "ModelSpecs", key + ModelSpec.Extension));
    }

    [RelayCommand]
    private void NewModel(string? template)
    {
        if (_bridge == null) return;
        try { Open(SpecDocumentStore.OpenModel(TemplateText(_bridge, template ?? ""), Author)); }
        catch (IOException ex) { Status = "Could not read the template: " + ex.Message; }
    }

    public void Open(SpecDocument document)
    {
        Document = document;
        HasDocument = true;
        IsViewOnly = false;
        Selection.Clear();
        SelectedBone = null;
        ResetPose();
        LastChange = "";
        Status = "";
        Frame(all: true);
        ShowKind(document);
        Rebuild();
    }

    /// <summary>Assets > Open in Model Editor: a generated model opens its spec, any other model is view-only.</summary>
    public void OpenModelKey(string key)
    {
        if (_bridge == null) return;
        if (_bridge.GetGeneratedModelSpec(key) is { } spec)
        {
            var open = SpecDocumentStore.All.FirstOrDefault(d => d.Text == spec);
            Open(open ?? SpecDocumentStore.OpenModel(spec, Author));
            return;
        }

        OpenImported(key, () => ViewOnly(key));
    }

    private void ViewOnly(string key)
    {
        RigMode = false;
        Document = null;
        ShowUnsaved();
        SetImported(null);
        HasDocument = false;
        IsViewOnly = true;
        Selection.Clear();
        Parts.Clear();
        Issues.Clear();
        History.Clear();
        Title = key;
        Status = "Imported model: not generated from a spec (view only).";
        Frame(all: true);
        _bridge!.EnqueuePreviewExistingModel(key, report => Dispatcher.UIThread.Post(() =>
        {
            Report = report;
            Stats = Describe(report);
            Refreshed?.Invoke();
        }));
        Refreshed?.Invoke();
    }

    [RelayCommand]
    private void Recover()
    {
        foreach (string file in SpecDocumentStore.RecoveryFiles().Take(1))
        {
            string text = File.ReadAllText(file);
            if (RigFile.IsRigFile(text) && SpecDocument.Str(SpecDocument.Parse(text), "model") is { } key)
                _bridge?.EnqueueReadImportedModel(key, source => Dispatcher.UIThread.Post(() =>
                {
                    // Kept when the model is gone: nothing can be checked against it.
                    if (source == null) return;
                    File.Delete(file);
                    Open(SpecDocumentStore.OpenRig(source, text, Author));
                    Status = "Recovered unsaved work.";
                }));
            else
            {
                File.Delete(file);
                Open(SpecDocumentStore.OpenModel(text, Author));
                Status = "Recovered unsaved work.";
            }
        }
        HasRecovery = SpecDocumentStore.RecoveryFiles().Count > 0;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  DOCUMENT
    ////////////////////////////////////////////////////////////////////////////////

    public JsonObject? Root
    {
        get
        {
            if (Document == null) return null;
            try { return SpecDocument.Parse(Document.Text); }
            catch (System.Text.Json.JsonException) { return null; }
        }
    }

    public JsonObject? FindPart(string name, JsonObject? root = null)
    {
        root ??= Root;
        return root == null || Document == null ? null
            : Document.Items(root).Select(i => i.item).FirstOrDefault(i => SpecDocument.Str(i, "name") == name);
    }

    public IReadOnlyList<JsonObject> ParentsOf(string name)
    {
        var root = Root;
        if (root == null || Document == null) return Array.Empty<JsonObject>();
        return Document.Items(root).FirstOrDefault(i => SpecDocument.Str(i.item, "name") == name).parents
               ?? Array.Empty<JsonObject>();
    }

    private void Rebuild()
    {
        if (Document == null) return;
        var root = Root;
        Title = SpecDocument.Str(root!, "name") ?? "model";
        Parts.Clear();
        if (root != null)
            AddNodes(SpecDocument.Field(root, "parts") as JsonArray, Parts, SpecDocument.Field(root, "materials") as JsonObject,
                _changedByOthers);
        var names = root == null ? new HashSet<string>() :
            Document.Items(root).Select(i => SpecDocument.Str(i.item, "name") ?? "").ToHashSet();
        names.UnionWith(MeshNames);
        Selection.RemoveAll(n => !names.Contains(n));
        if (SelectedBone != null && FindBone(SelectedBone) == null) SelectedBone = null;
        History.Clear();
        foreach (var revision in Document.History.Reverse()) History.Add(revision);
        ShowUnsaved();
        if (!ShowJson || JsonError.Length == 0) JsonText = Document.Text;
        Preview(Document.Text);
        PushOptions();
        Refreshed?.Invoke();
    }

    private static void AddNodes(JsonArray? parts, ObservableCollection<ModelPartNode> into, JsonObject? materials,
        HashSet<string> changed)
    {
        if (parts == null) return;
        foreach (var part in parts.OfType<JsonObject>())
        {
            string material = SpecDocument.Str(part, "material") ?? "";
            var swatch = materials != null && SpecDocument.Field(materials, material) is JsonObject m &&
                         Color.TryParse(SpecDocument.Str(m, "color"), out var color) ? (IBrush)new SolidColorBrush(color) : Brushes.Gray;
            var node = new ModelPartNode
            {
                Name = SpecDocument.Str(part, "name") ?? "?",
                Shape = SpecDocument.Str(part, "shape") ?? "group",
                Swatch = swatch,
                IsChanged = changed.Contains(SpecDocument.Str(part, "name") ?? ""),
            };
            AddNodes(SpecDocument.Field(part, "children") as JsonArray, node.Children, materials, changed);
            into.Add(node);
        }
    }

    /// <summary>Builds <paramref name="text"/> into the preview; during a drag this is not yet a revision.</summary>
    public void Preview(string text)
    {
        IReadOnlyList<string>? folders = Document == null || _bridge == null
            ? null : SpecDocumentStore.PaintFolders(Document, _bridge.ContentSourceRoot);
        _bridge?.EnqueueBuildModelPreview(text, report => Dispatcher.UIThread.Post(() =>
        {
            if (report == null) return;
            Report = report;
            Stats = Describe(report);
            Issues.Clear();
            foreach (var error in report.Errors) Issues.Add(new ModelIssueRow(error.ToString(), error.Id, true));
            foreach (string warning in report.Warnings)
                Issues.Add(new ModelIssueRow(warning, warning.Split('\'').ElementAtOrDefault(1), false));
        }), folders, PaintMode);
    }

    private static string Describe(ModelBuildReport? report)
    {
        if (report == null) return "";
        var size = report.Bounds.Size;
        return string.Format(CultureInfo.InvariantCulture, "{0:0.##} x {1:0.##} x {2:0.##} m, {3} triangles, {4}",
            size[0], size[1], size[2], report.Triangles,
            report.OpenEdges == 0 ? "watertight" : report.OpenEdges + " open edges");
    }

    /// <summary>Applies one batch of operations; errors go to the status line and the document stays.</summary>
    public bool Apply(string label, params JsonObject[] ops)
    {
        if (Document == null || ops.Length == 0) return false;
        var batch = new JsonArray(ops.Select(o => (JsonNode)o).ToArray());
        SpecApplyResult result = Document.Apply(Document.Revision, batch, Author, label);
        Status = result.Ok ? "" : string.Join("\n", result.Errors.Take(3));
        if (result.Ok) LastChange = $"{Author}: {label}";
        else
        {
            Issues.Clear();
            foreach (var error in result.Errors) Issues.Add(new ModelIssueRow(error.ToString(), error.Id, true));
            Refreshed?.Invoke();
        }
        return result.Ok;
    }

    public void Set(string part, string field, JsonNode? value) => Apply($"set {field} of {part}",
        new JsonObject { ["op"] = "set", ["id"] = part, ["fields"] = new JsonObject { [field] = value } });

    public void SetDocument(string field, JsonNode? value) => Apply("set " + field,
        new JsonObject { ["op"] = "document", ["fields"] = new JsonObject { [field] = value } });

    public void Select(string? name, bool add)
    {
        if (!add) Selection.Clear();
        SelectedBone = null;
        if (name != null)
        {
            if (add && Selection.Contains(name)) Selection.Remove(name);
            else Selection.Add(name);
        }
        PushOptions();
        Refreshed?.Invoke();
    }

    [RelayCommand]
    private void AddShape(string shape)
    {
        var item = new JsonObject { ["shape"] = shape };
        JsonArray V(params double[] v) => new(v.Select(x => (JsonNode)x).ToArray());
        switch (shape)
        {
            case "box": item["size"] = V(0.5, 0.5, 0.5); break;
            case "plane": item["size"] = V(0.5, 0.5); break;
            case "cylinder":
            case "cone": item["radius"] = 0.25; item["height"] = 0.5; break;
            case "sphere": item["radius"] = 0.25; break;
            case "capsule": item["radius"] = 0.15; item["height"] = 0.5; break;
            case "torus": item["radius"] = 0.25; item["tube"] = 0.06; break;
            case "lathe":
                item["profile"] = new JsonArray(V(0, 0), V(0.2, 0), V(0.25, 0.2), V(0.12, 0.4), V(0.15, 0.5), V(0, 0.5));
                break;
            case "extrude":
                item["outline"] = new JsonArray(V(-0.25, -0.25), V(0.25, -0.25), V(0, 0.25));
                item["depth"] = 0.2;
                break;
            case "sweep":
                item["profile"] = new JsonArray(V(-0.03, -0.03), V(0.03, -0.03), V(0.03, 0.03), V(-0.03, 0.03));
                item["path"] = new JsonArray(V(0, 0, 0), V(0, 0, 0.4), V(0.3, 0, 0.6));
                break;
        }
        var root = Root;
        if (root != null && SpecDocument.Field(root, "materials") is JsonObject materials && materials.Count > 0)
            item["material"] = materials.First().Key;

        // On top of the selected part, as a sibling of it.
        var op = new JsonObject { ["op"] = "add", ["item"] = item };
        string? under = Selection.LastOrDefault();
        if (under != null && FindPart(under) != null)
        {
            item["on"] = under + ".top";
            op["after"] = under;
        }
        var before = root == null || Document == null ? new HashSet<string>() :
            Document.Items(root).Select(i => SpecDocument.Str(i.item, "name") ?? "").ToHashSet();
        if (!Apply("add " + shape, op) && under != null)
        {
            // The part below is turned, so nothing can rest on it: add beside the origin instead.
            item.Remove("on");
            var plain = (JsonObject)item.DeepClone();
            Apply("add " + shape, new JsonObject { ["op"] = "add", ["item"] = plain });
        }
        var after = Root;
        if (after != null && Document != null)
        {
            string? added = Document.Items(after).Select(i => SpecDocument.Str(i.item, "name"))
                .FirstOrDefault(n => n != null && !before.Contains(n));
            if (added != null) Select(added, false);
        }
    }

    private JsonObject Ids(string op) => new()
        { ["op"] = op, ["ids"] = new JsonArray(Selection.Select(n => (JsonNode)n).ToArray()) };

    [RelayCommand]
    private void Delete()
    {
        if (Selection.Count == 0) return;
        var op = Ids("remove");
        op["cascade"] = true;
        Apply("delete " + string.Join(", ", Selection), op);
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (Selection.Count == 0) return;
        var op = Ids("duplicate");
        op["by"] = new JsonArray(SnapStep * 4, 0.0, 0.0);
        Apply("duplicate " + string.Join(", ", Selection), op);
    }

    [RelayCommand]
    private void Mirror(string axis)
    {
        foreach (string name in Selection.ToList())
        {
            var mirror = FindPart(name) is { } part && SpecDocument.Field(part, "mirror") is JsonArray old
                ? old.Select(n => (string)n!).ToList() : new List<string>();
            if (!mirror.Remove(axis)) mirror.Add(axis);
            Set(name, "mirror", mirror.Count == 0 ? null : new JsonArray(mirror.Select(a => (JsonNode)a).ToArray()));
        }
    }

    [RelayCommand]
    private void MakeArray()
    {
        if (Selection.LastOrDefault() is { } name)
            Set(name, "array", new JsonObject { ["count"] = 3, ["offset"] = new JsonArray(0.6, 0.0, 0.0) });
    }

    [RelayCommand]
    private void Group()
    {
        if (Selection.Count == 0 || Document == null) return;
        var root = Root;
        if (root == null) return;
        var taken = Document.Items(root).Select(i => SpecDocument.Str(i.item, "name") ?? "").ToHashSet();
        string group = "group";
        for (int n = 2; taken.Contains(group); n++) group = "group_" + n;
        var move = Ids("reparent");
        move["parent"] = group;
        Apply("group " + string.Join(", ", Selection),
            new JsonObject { ["op"] = "add", ["item"] = new JsonObject { ["name"] = group, ["children"] = new JsonArray() } }, move);
    }

    public void Nudge(double x, double y, double z)
    {
        if (Selection.Count == 0) return;
        var op = Ids("move");
        op["by"] = new JsonArray(x, y, z);
        Apply("nudge " + string.Join(", ", Selection), op);
    }

    public void Copy()
    {
        var parts = Selection.Select(n => FindPart(n)).Where(p => p != null).Select(p => p!.ToJsonString());
        string text = "[" + string.Join(",", parts) + "]";
        if (text.Length > 2) _clipboard = text;
    }

    public void Paste()
    {
        if (_clipboard == null || Document == null || JsonNode.Parse(_clipboard) is not JsonArray parts) return;
        var root = Root;
        if (root == null) return;
        var taken = Document.Items(root).Select(i => SpecDocument.Str(i.item, "name") ?? "").ToHashSet();
        var ops = new List<JsonObject>();
        foreach (var part in parts.OfType<JsonObject>())
        {
            var copy = (JsonObject)part.DeepClone();
            copy.Remove("on");
            Rename(copy, taken);
            // Materials from another document may not exist here.
            string? material = SpecDocument.Str(copy, "material");
            if (material != null && (SpecDocument.Field(root, "materials") as JsonObject)?.ContainsKey(material) != true)
                copy.Remove("material");
            ops.Add(new JsonObject { ["op"] = "add", ["item"] = copy });
        }
        Apply("paste", ops.ToArray());

        static void Rename(JsonObject part, HashSet<string> taken)
        {
            string name = SpecDocument.Str(part, "name") ?? "part";
            string fresh = name;
            for (int n = 2; !taken.Add(fresh); n++) fresh = name + "_" + n;
            part["name"] = fresh;
            if (SpecDocument.Field(part, "children") is JsonArray children)
                foreach (var child in children.OfType<JsonObject>()) Rename(child, taken);
        }
    }

    [RelayCommand]
    private void Undo()
    {
        var result = Document?.Undo(Author);
        Status = result is { Ok: false } ? result.Errors[0].Message : "";
    }

    [RelayCommand]
    private void Redo()
    {
        var result = Document?.Redo(Author);
        Status = result is { Ok: false } ? result.Errors[0].Message : "";
    }

    [RelayCommand]
    private void Restore(SpecRevision? revision)
    {
        if (revision != null) Document?.RestoreRevision(revision.Revision, Author);
    }

    /// <summary>The JSON pane: typing replaces the document once it parses and builds.</summary>
    public void ApplyJson(string text)
    {
        if (Document == null || text == Document.Text) return;
        var result = Document.Apply(Document.Revision,
            new JsonArray(new JsonObject { ["op"] = "replace", ["spec"] = text }), Author, "edit JSON");
        JsonError = result.Ok ? "" : string.Join("\n", result.Errors.Take(5));
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  VIEW AND IMPORT
    ////////////////////////////////////////////////////////////////////////////////

    public void SetVisible(bool visible)
    {
        _bridge?.SetModelPreviewVisible(visible);
        if (visible) PushCamera();
    }

    public void PushCamera() => _bridge?.SetModelPreviewCamera(Yaw, Pitch, Distance, Pan);

    public void PushOptions() => _bridge?.SetModelPreviewOptions(new ModelPreviewOptions
    {
        Wireframe = Wireframe, Normals = Normals, Bounds = Bounds, Grid = Grid, Pivot = Pivot, ScaleFigure = ScaleFigure,
        Highlight = PaintMode ? Array.Empty<string>() : Selection.ToList(), Width = PreviewWidth, Height = PreviewHeight,
        FlatTexture = PaintMode && FlatTexture,
        WeightBone = RigMode && ShowWeights ? SelectedBone ?? "" : null,
        Brightness = RigMode ? 0.75f : 1,
        References = References(),
    });

    partial void OnWireframeChanged(bool value) => PushOptions();
    partial void OnNormalsChanged(bool value) => PushOptions();
    partial void OnBoundsChanged(bool value) => PushOptions();
    partial void OnGridChanged(bool value) => PushOptions();
    partial void OnPivotChanged(bool value) => PushOptions();
    partial void OnScaleFigureChanged(bool value) => PushOptions();

    public void Frame(bool all)
    {
        Distance = 1;
        Pan = XnaVector3.Zero;
        if (!all && Selection.LastOrDefault() is { } name && Report != null &&
            Report.Parts.FirstOrDefault(p => p.Name == name) is { } part)
        {
            var min = new XnaVector3(part.Min[0], part.Min[1], part.Min[2]);
            var max = new XnaVector3(part.Max[0], part.Max[1], part.Max[2]);
            var whole = new XnaVector3(Report.Bounds.Min[0] + Report.Bounds.Max[0], Report.Bounds.Min[1] + Report.Bounds.Max[1],
                Report.Bounds.Min[2] + Report.Bounds.Max[2]) * 0.5f;
            Pan = (min + max) * 0.5f - whole;
            Distance = Math.Clamp((max - min).Length() / Math.Max(0.001f, new XnaVector3(Report.Bounds.Size[0],
                Report.Bounds.Size[1], Report.Bounds.Size[2]).Length()) * 1.6f, 0.15f, 1);
        }
        PushCamera();
    }

    [RelayCommand]
    private void ViewFrom(string view)
    {
        (Yaw, Pitch) = view switch { "Front" => (0f, 0f), "Side" => (90f, 0f), "Top" => (0f, 90f), _ => (35f, 25f) };
        PushCamera();
    }

    [RelayCommand]
    private void Import() => ImportThen(_ => { });

    [RelayCommand]
    private void PlaceInScene() => ImportThen(key => _placeKey?.Invoke(key, Report?.Bones.Count > 0));

    private void ImportThen(Action<string> then)
    {
        if (_bridge == null || Document == null || AskAboutSize(() => ImportThen(then))) return;
        var document = Document;
        Status = IsImported ? "Saving the rig..." : "Importing (the content build takes a few seconds)...";
        _bridge.EnqueueImportGeneratedModel(document.Text, result => Dispatcher.UIThread.Post(() =>
        {
            Status = result.Ok
                ? (IsImported ? "Saved the rig of " : result.Reimported ? "Re-imported as " : "Imported as ") + result.ModelKey +
                  (Report?.Bones.Count > 0 ? $" with a skeleton ({Report.Bones.Count} bones)" : "")
                : "Import failed: " + result.Error;
            if (!result.Ok) return;
            Stored(document);
            then(result.ModelKey);
        }), SpecDocumentStore.PaintFolders(document, _bridge.ContentSourceRoot));
    }
}
