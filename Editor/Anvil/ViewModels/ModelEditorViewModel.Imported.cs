using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.Services;
using Avalonia.Threading;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Anvil.ViewModels;

/// <summary>
/// An imported model's .rig: the same Rig mode as a generated model, without its parts and paint. A skeleton the file
/// brought is locked; it can be posed, animated and solved with IK.
/// </summary>
public partial class ModelEditorViewModel
{
    private ImportedModel? _imported;
    private bool _sizeAsked;

    public bool IsImported => _imported != null;
    public bool HasOwnSkeleton => _imported?.Skeleton != null;
    public bool IsGenerated => HasDocument && !IsImported;
    public IReadOnlyList<string> MeshNames => _imported?.Meshes ?? Array.Empty<string>();
    public string ImportTip => IsImported ? "Save rig" : "Import as Asset";

    private void SetImported(ImportedModel? imported)
    {
        _imported = imported;
        _sizeAsked = false;
        OnPropertyChanged(nameof(IsImported));
        OnPropertyChanged(nameof(HasOwnSkeleton));
        OnPropertyChanged(nameof(IsGenerated));
        OnPropertyChanged(nameof(ImportTip));
    }

    /// <summary>Opens the .rig of an imported model; <paramref name="otherwise"/> runs for any other model.</summary>
    private void OpenImported(string key, Action otherwise) =>
        _bridge!.EnqueueReadImportedModel(key, source => Dispatcher.UIThread.Post(() =>
        {
            if (source == null)
            {
                otherwise();
                return;
            }
            var open = SpecDocumentStore.All.FirstOrDefault(d => d.Adapter is RigFileAdapter a && a.Model.Key == key);
            Open(open ?? SpecDocumentStore.OpenRig(source, _bridge.GetRigFile(key) ?? RigFile.Template(key), Author));
        }));

    // Called by Open: what kind of document this is, and Rig mode for an imported one.
    private void ShowKind(SpecDocument document)
    {
        SetImported((document.Adapter as RigFileAdapter)?.Model);
        if (!IsImported) return;
        PaintMode = false;
        RigMode = true;
        PickRigTool(HasOwnSkeleton ? "Test" : "");
        Status = HasOwnSkeleton ? "The file brings its own skeleton: pose it, or animate clips."
            : "Imported model: pick a skeleton on the left.";
    }

    // The bones of a file's own skeleton, shaped like a rig's, so the list and selection work the same.
    private List<JsonObject> OwnBones() => Report?.Bones.Select(b => new JsonObject
    {
        ["name"] = b.Name, ["parent"] = b.Parent,
        ["position"] = new JsonArray(b.Head[0], b.Head[1], b.Head[2]),
    }).ToList() ?? new List<JsonObject>();

    /// <summary>A mesh without a bone list has no item in the file yet.</summary>
    private bool SetMeshBones(string mesh, JsonArray? bones)
    {
        if (!IsImported) return false;
        if (FindPart(mesh) != null) return false;
        if (bones != null)
            Apply("bones of " + mesh, new JsonObject { ["op"] = "add", ["item"] = new JsonObject { ["name"] = mesh, ["bones"] = bones } });
        return true;
    }

    /// <summary>The height of the imported meshes as the file's scale and rotation have them, in metres.</summary>
    public float ImportedHeight
    {
        get
        {
            if (_imported == null || Root is not { } root) return 0;
            BoundingBox box = _imported.Bounds(Matrix.CreateScale(Number(root, "scale", 1)) * ModelBuilder.Rotation(Turned(root)));
            return box.Max.Z - box.Min.Z;
        }
    }

    private static float Number(JsonObject root, string name, float fallback) =>
        SpecDocument.Field(root, name) is JsonValue v && float.TryParse(v.ToJsonString(),
            System.Globalization.CultureInfo.InvariantCulture, out float number) ? number : fallback;

    private static Vector3 Turned(JsonObject root)
    {
        if (SpecDocument.Field(root, "rotation") is not JsonArray { Count: 3 } a) return Vector3.Zero;
        float At(int i) => float.Parse(a[i]!.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
        return new Vector3(At(0), At(1), At(2));
    }

    /// <summary>Which way the file has up, and how tall the model should be.</summary>
    public static readonly (string Name, Vector3 Rotation)[] UpAxes =
    {
        ("Z up", Vector3.Zero), ("Y up", new Vector3(90, 0, 0)), ("X up", new Vector3(0, -90, 0)), ("Upside down", new Vector3(180, 0, 0)),
    };

    public string UpAxis => Root is { } root && UpAxes.FirstOrDefault(a => a.Rotation == Turned(root)).Name is { } name ? name : "Other";

    public void SetUpAxis(string name)
    {
        var (_, rotation) = UpAxes.FirstOrDefault(a => a.Name == name);
        SetDocument("rotation", new JsonArray(rotation.X, rotation.Y, rotation.Z));
    }

    public void SetImportedHeight(double metres)
    {
        if (_imported == null || Root is not { } root || metres <= 0) return;
        BoundingBox box = _imported.Bounds(ModelBuilder.Rotation(Turned(root)));
        if (box.Max.Z - box.Min.Z < 1e-6f) return;
        SetDocument("scale", Math.Round(metres / (box.Max.Z - box.Min.Z), 6));
    }

    // Changing the size of a model that is placed is asked once before it is saved. True: the save waits for that.
    private bool AskAboutSize(Action save)
    {
        if (_imported == null || _bridge == null || Root is not { } root || _sizeAsked) return false;
        if (Number(root, "scale", 1) == 1 && Turned(root) == Vector3.Zero) return false;
        _sizeAsked = true;
        _bridge.EnqueueCountInstances(_imported.Key, placed => Dispatcher.UIThread.Post(() =>
        {
            if (placed == 0) save();
            else Status = $"{placed} placed gameobject(s) will change size or direction. Press Save rig again to go ahead.";
        }));
        return true;
    }
}
