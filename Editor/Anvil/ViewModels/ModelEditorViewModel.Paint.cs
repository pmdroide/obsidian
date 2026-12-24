using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.Services;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace Anvil.ViewModels;

/// <summary>Paint mode: the brush and the layers. Every change is an operation on the same document.</summary>
public partial class ModelEditorViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPartMode))]
    private bool _paintMode;
    [ObservableProperty] private bool _flatTexture;

    public PaintTool PaintTool = PaintTool.Brush;
    public string BrushColor = "#A32B22";
    /// <summary>Centimetres across; in the pixel style, pixels.</summary>
    public double BrushCentimetres = 4, BrushPixels = 1;
    public double BrushHardness = 0.8, BrushOpacity = 1;
    public bool BrushMirror, WholeMaterial;
    /// <summary>The part whose layers are listed.</summary>
    public string? PaintPart;
    public string? LayerId;

    private bool _stroking;

    /// <summary>The brush or the layer selection changed: the panels rebuild, the model does not.</summary>
    public event Action? PaintChanged;

    public void RaisePaintChanged() => PaintChanged?.Invoke();

    partial void OnPaintModeChanged(bool value)
    {
        if (value) RigMode = false;
        if (value) PaintPart = Selection.LastOrDefault() ?? PaintPart;
        if (Document != null) Preview(Document.Text);
        PushOptions();
        Refreshed?.Invoke();
    }

    partial void OnFlatTextureChanged(bool value) => PushOptions();

    public TextureSpec Texture => Document == null ? new TextureSpec()
        : ModelSpecParser.Parse(Document.Text, out _).Texture ?? new TextureSpec();

    /// <summary>The names of every part with a shape, in tree order.</summary>
    public List<string> PaintableParts()
    {
        var root = Root;
        return root == null || Document == null ? new List<string>()
            : Document.Items(root).Where(i => SpecDocument.Str(i.item, "shape") != null)
                .Select(i => SpecDocument.Str(i.item, "name") ?? "").ToList();
    }

    public string? MaterialOf(string part)
    {
        var root = Root;
        if (root == null || FindPart(part, root) is not { } item) return null;
        string? name = SpecDocument.Str(item, "material");
        return SpecDocument.Field(root, "materials") is JsonObject materials && name != null &&
               SpecDocument.Field(materials, name) is JsonObject ? name : null;
    }

    /// <summary>What the layer list edits: the part, or its material.</summary>
    public string? LayerTarget => PaintPart == null ? null
        : WholeMaterial && MaterialOf(PaintPart) is { } material ? "material:" + material : PaintPart;

    /// <summary>The target's layers, bottom first as they are stored.</summary>
    public List<JsonObject> Layers()
    {
        var root = Root;
        if (root == null || LayerTarget is not { } target) return new List<JsonObject>();
        JsonObject? owner = target.StartsWith("material:")
            ? SpecDocument.Field(SpecDocument.Field(root, "materials") as JsonObject ?? new JsonObject(),
                target.Substring(9)) as JsonObject
            : FindPart(target, root);
        return (owner == null ? null : SpecDocument.Field(owner, "paint") as JsonArray)?.OfType<JsonObject>().ToList()
               ?? new List<JsonObject>();
    }

    public bool LayerOp(string action, string? id, JsonObject? fields = null, int? index = null)
    {
        if (LayerTarget is not { } target) return false;
        var op = new JsonObject { ["op"] = "layer", ["target"] = target, ["action"] = action };
        if (id != null) op["id"] = id;
        if (fields != null) op["fields"] = fields;
        if (index != null) op["index"] = index;
        return Apply($"{action} paint layer of {target}", op);
    }

    public void AddLayer(JsonObject layer)
    {
        var fields = (JsonObject)layer.DeepClone();
        string? wanted = SpecDocument.Str(fields, "id");
        fields.Remove("id");
        if (!LayerOp("add", wanted, fields)) return;
        LayerId = SpecDocument.Str(Layers().LastOrDefault()!, "id");
        RaisePaintChanged();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  STROKES (positions are pixels of the preview)
    ////////////////////////////////////////////////////////////////////////////////

    public void BeginStroke(float x, float y)
    {
        if (Bridge == null || Document == null) return;
        if (PaintTool == PaintTool.Pick)
        {
            PickColor(x, y);
            return;
        }
        if (Bridge.PickModelPreviewPart(x, y) is { } hit && !FlatTexture) PaintPart = SourcePartName(hit) ?? PaintPart;
        _stroking = true;
        bool pixel = Texture.Pixel;
        Bridge.EnqueuePaintBegin(new PaintStrokeSettings
        {
            Tool = PaintTool,
            Color = ParseColor(BrushColor),
            Opacity = (float)BrushOpacity,
            Size = pixel ? (float)BrushPixels : (float)(BrushCentimetres / 100),
            Hardness = (float)BrushHardness,
            Mirror = BrushMirror,
            WholeMaterial = WholeMaterial,
            LayerId = LayerId,
            Folders = SpecDocumentStore.PaintFolders(Document, Bridge.ContentSourceRoot),
            SaveFolder = SpecDocumentStore.PaintSaveFolder(Document),
        });
        Bridge.EnqueuePaintMove(x, y);
    }

    public void MoveStroke(float x, float y)
    {
        if (PaintTool == PaintTool.Pick) PickColor(x, y);
        // A line is drawn from its two ends on release.
        else if (_stroking && PaintTool is not (PaintTool.Line or PaintTool.Fill)) Bridge?.EnqueuePaintMove(x, y);
    }

    public void EndStroke(float x, float y)
    {
        if (!_stroking || Bridge == null) return;
        _stroking = false;
        if (PaintTool == PaintTool.Line) Bridge.EnqueuePaintMove(x, y);
        var document = Document;
        Bridge.EnqueuePaintEnd(result => Dispatcher.UIThread.Post(() =>
        {
            if (result != null && document == Document) Commit(result);
        }));
    }

    // One stroke is one operation.
    private void Commit(PaintStrokeResult result)
    {
        var files = new JsonObject();
        foreach (var (face, file) in result.Files) files[face] = file;
        WholeMaterial = result.Target.StartsWith("material:");
        if (!WholeMaterial) PaintPart = result.Target;
        var op = new JsonObject { ["op"] = "layer", ["target"] = result.Target };
        if (result.LayerId == null)
        {
            op["action"] = "add";
            op["fields"] = new JsonObject { ["kind"] = "brush", ["files"] = files };
        }
        else
        {
            op["action"] = "set";
            op["id"] = result.LayerId;
            op["fields"] = new JsonObject { ["files"] = files };
        }
        if (!Apply("paint stroke on " + result.Target, op))
        {
            if (Document != null) Preview(Document.Text);
            return;
        }
        LayerId = result.LayerId ?? SpecDocument.Str(Layers().LastOrDefault(l => SpecDocument.Str(l, "kind") == "brush")!, "id");
        RaisePaintChanged();
    }

    private void PickColor(float x, float y)
    {
        if (Bridge?.PickModelPreviewColor(x, y) is not { } color) return;
        BrushColor = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        RaisePaintChanged();
    }

    public string? SourcePartName(string name)
    {
        while (FindPart(name) == null)
        {
            int underscore = name.LastIndexOf('_');
            if (underscore <= 0) return null;
            name = name.Substring(0, underscore);
        }
        return name;
    }

    private static XnaColor ParseColor(string text) =>
        ModelSpecParser.TryColor(text, out XnaColor color) ? color : XnaColor.Black;

    /// <summary>A list from Content/ModelSpecs/paint, which people can add to.</summary>
    public List<JsonObject> PaintData(string file)
    {
        if (Bridge == null) return new List<JsonObject>();
        try
        {
            string path = Path.Combine(Bridge.ContentSourceRoot, "ModelSpecs", "paint", file);
            return (JsonNode.Parse(File.ReadAllText(path), null, SpecReader.Options) as JsonArray)?.OfType<JsonObject>().ToList()
                   ?? new List<JsonObject>();
        }
        catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException)
        {
            Status = "Could not read " + file + ": " + ex.Message;
            return new List<JsonObject>();
        }
    }
}
