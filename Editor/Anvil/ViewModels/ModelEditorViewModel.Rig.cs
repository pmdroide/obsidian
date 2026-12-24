using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using XnaQuaternion = Microsoft.Xna.Framework.Quaternion;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Anvil.ViewModels;

/// <summary>
/// Rig mode: the skeleton of a generated model. Bones are changed with the same "rig" and "bone" operations an
/// assistant uses; a test pose is only looked at and never saved.
/// </summary>
public partial class ModelEditorViewModel
{
    private const string WalkClip = "GameObjects/Player/Walking";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPartMode))]
    private bool _rigMode;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditBones))]
    private bool _testPose;

    [ObservableProperty] private bool _showWeights;
    [ObservableProperty] private bool _symmetry = true;
    [ObservableProperty] private bool _playingWalk;

    /// <summary>Neither painting nor rigging: the part tools apply.</summary>
    public bool IsPartMode => !PaintMode && !RigMode;
    public bool IsEditBones => !TestPose && !Animate;

    public string? SelectedBone { get; private set; }

    /// <summary>The test pose, bone name to rotation in the bone's own space.</summary>
    public Dictionary<string, XnaQuaternion> Pose { get; } = new(StringComparer.Ordinal);

    [RelayCommand]
    private void PickRigTool(string tool)
    {
        // A file's own skeleton is never edited.
        if (HasOwnSkeleton && tool != "Animate") tool = "Test";
        Animate = tool == "Animate";
        TestPose = tool == "Test";
        OnPropertyChanged(nameof(Animate));
        // Clicking the button that is already down would otherwise leave it up.
        OnPropertyChanged(nameof(TestPose));
        OnPropertyChanged(nameof(IsEditBones));
    }

    partial void OnRigModeChanged(bool value)
    {
        if (value) PaintMode = false;
        else
        {
            TestPose = false;
            Animate = false;
            SelectedBone = null;
            ResetPose();
        }
        PushOptions();
        Refreshed?.Invoke();
    }

    partial void OnTestPoseChanged(bool value)
    {
        Pins.Clear();
        if (!value) ResetPose();
        Refreshed?.Invoke();
    }

    partial void OnShowWeightsChanged(bool value) => PushOptions();

    partial void OnPlayingWalkChanged(bool value)
    {
        _bridge?.SetModelPreviewClip(value ? WalkClip : null, value);
        Refreshed?.Invoke();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  READING
    ////////////////////////////////////////////////////////////////////////////////

    public JsonObject? Rig => Root is { } root ? SpecDocument.Field(root, "rig") as JsonObject : null;

    public List<JsonObject> BoneItems() =>
        HasOwnSkeleton ? OwnBones() : Rig is { } rig && SpecDocument.Field(rig, "bones") is JsonArray bones
            ? bones.OfType<JsonObject>().ToList() : new List<JsonObject>();

    public JsonObject? FindBone(string name) => BoneItems().FirstOrDefault(b => SpecDocument.Str(b, "name") == name);

    /// <summary>The bones as the preview draws them now.</summary>
    public IReadOnlyList<RigBone> PreviewBones() => _bridge?.GetModelPreviewBones() ?? Array.Empty<RigBone>();

    public bool CanPlayWalk => BoneItems().Count(b => SpecDocument.Str(b, "name")?.StartsWith("mixamorig:") == true) >= 10;

    // The bone on the other side, when symmetry is on and there is one.
    private string? Partner(string name) =>
        Symmetry && RigNames.Swap(name) is { } other && FindBone(other) != null ? other : null;

    ////////////////////////////////////////////////////////////////////////////////
    //  SELECTION AND POSE
    ////////////////////////////////////////////////////////////////////////////////

    public void SelectBone(string? name)
    {
        SelectedBone = name;
        TimelineChanged?.Invoke();
        if (name != null) Selection.Clear();
        PushOptions();
        Refreshed?.Invoke();
    }

    public void TurnBone(string name, XnaQuaternion rotation)
    {
        if (Animate)
        {
            Playing = false;
            if (CurrentClip == null) return;
            _pending[name] = ClipBaker.Degrees(rotation);
            PreviewPending();
            if (!Pins.ContainsKey(name)) HoldPins();
            return;
        }
        PlayingWalk = false;
        Pose[name] = rotation;
        _bridge?.SetModelPreviewPose(Pose);
        if (!Pins.ContainsKey(name)) HoldPins();
    }

    public void ResetBone()
    {
        if (SelectedBone != null && Pose.Remove(SelectedBone)) _bridge?.SetModelPreviewPose(Pose);
    }

    public void ResetPose()
    {
        Pins.Clear();
        PlayingWalk = false;
        Pose.Clear();
        _bridge?.SetModelPreviewPose(Pose);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  CHANGES
    ////////////////////////////////////////////////////////////////////////////////

    private static JsonObject BoneOp(string action, string id) => new() { ["op"] = "bone", ["action"] = action, ["id"] = id };

    private static JsonArray Triple(double x, double y, double z) =>
        new(Math.Round(x, 4), Math.Round(y, 4), Math.Round(z, 4));

    public void ApplyPreset(string preset)
    {
        Apply("add a " + preset + " rig", new JsonObject { ["op"] = "rig", ["action"] = "preset", ["preset"] = preset });
        // A preset is sized to the model's box; where the joints are inside it has to be looked at.
        if (IsImported) Status = "Check shoulders, elbows, hips and knees, then save the rig.";
    }

    public void RemoveRig()
    {
        SelectedBone = null;
        ResetPose();
        Apply("remove the rig", new JsonObject { ["op"] = "rig", ["action"] = "clear" });
    }

    /// <summary>The operations that move a joint (and what hangs below it), with its other side.</summary>
    public JsonObject[] MoveBoneOps(string name, XnaVector3 by, bool only)
    {
        JsonObject Move(string id, double x)
        {
            var op = BoneOp("move", id);
            op["by"] = Triple(x, by.Y, by.Z);
            if (only) op["only"] = true;
            return op;
        }
        var ops = new List<JsonObject> { Move(name, by.X) };
        if (Partner(name) is { } other) ops.Add(Move(other, -by.X));
        return ops.ToArray();
    }

    public void NudgeBone(double x, double y, double z)
    {
        if (SelectedBone != null)
            Apply("nudge " + SelectedBone, MoveBoneOps(SelectedBone, new XnaVector3((float)x, (float)y, (float)z), false));
    }

    public void AddChildBone()
    {
        if (SelectedBone is not { } parent || Report?.Bones.FirstOrDefault(b => b.Name == parent) is not { } built) return;
        var direction = new XnaVector3(built.Tail[0] - built.Head[0], built.Tail[1] - built.Head[1], built.Tail[2] - built.Head[2]);
        direction = direction.LengthSquared() > 1e-8f ? XnaVector3.Normalize(direction) : XnaVector3.UnitZ;

        // "arm_L" keeps its side at the end of the name, where it is looked for.
        string stem = parent, side = "";
        if (parent.Length > 2 && parent[^2] == '_' && RigNames.Swap(parent) != null) (stem, side) = (parent[..^2], parent[^2..]);
        var taken = BoneItems().Select(b => SpecDocument.Str(b, "name")).ToHashSet();
        string child = stem + "_end" + side;
        for (int n = 2; taken.Contains(child); n++) child = stem + "_end" + n + side;

        var ops = new List<JsonObject>();
        void Add(string name, string under, XnaVector3 offset)
        {
            var position = FindBone(under) is { } item ? SpecDocument.Field(item, "position")?.DeepClone() : null;
            var add = BoneOp("add", name);
            add["fields"] = new JsonObject { ["parent"] = under, ["position"] = position };
            var move = BoneOp("move", name);
            move["by"] = Triple(offset.X, offset.Y, offset.Z);
            move["only"] = true;
            ops.Add(add);
            ops.Add(move);
        }
        Add(child, parent, direction * 0.1f);
        if (Partner(parent) is { } other && RigNames.Swap(child) is { } across && !taken.Contains(across))
            Add(across, other, direction * 0.1f * new XnaVector3(-1, 1, 1));
        if (Apply("add bone " + child, ops.ToArray())) SelectBone(child);
    }

    public void RemoveBone()
    {
        if (SelectedBone is not { } name || FindBone(name) is not { } item) return;
        string? parent = SpecDocument.Str(item, "parent");
        var ops = new List<JsonObject> { BoneOp("remove", name) };
        if (Partner(name) is { } other) ops.Add(BoneOp("remove", other));
        if (Apply("delete bone " + name, ops.ToArray())) SelectBone(parent);
    }

    public void RenameBone(string to)
    {
        if (SelectedBone is not { } name || to.Length == 0 || to == name) return;
        var ops = new List<JsonObject>();
        JsonObject Rename(string from, string into)
        {
            var op = BoneOp("rename", from);
            op["to"] = into;
            return op;
        }
        ops.Add(Rename(name, to));
        if (Partner(name) is { } other && RigNames.Swap(to) is { } across) ops.Add(Rename(other, across));
        // The pose follows the name.
        if (Apply("rename bone " + name, ops.ToArray()))
        {
            if (Pose.Remove(name, out XnaQuaternion rotation)) TurnBone(to, rotation);
            SelectBone(to);
        }
    }

    /// <summary>F2: the view puts the cursor in the name box.</summary>
    public event Action? RenameRequested;

    public void RequestRename()
    {
        if (SelectedBone != null) RenameRequested?.Invoke();
    }

    public void MirrorBone()
    {
        if (SelectedBone is { } name) Apply("mirror " + name, BoneOp("mirror", name));
    }

    public void SetFalloff(double falloff)
    {
        if (Rig?.DeepClone() is not JsonObject rig) return;
        rig["falloff"] = Math.Round(falloff, 2);
        SetDocument("rig", rig);
    }

    public void SetPartBones(string part, IEnumerable<string>? bones)
    {
        var list = bones?.ToList();
        var value = list == null || list.Count == 0 ? null : new JsonArray(list.Select(b => (JsonNode)b).ToArray());
        // Chosen bones replace the weights that came with the file.
        if (!SetMeshBones(part, value))
            Apply($"bones of {part}", new JsonObject
            {
                ["op"] = "set", ["id"] = part, ["fields"] = new JsonObject { ["bones"] = value, ["skin"] = null },
            });
    }

    /// <summary>Puts back the weights an imported part's file had.</summary>
    public void UseFileWeights(string part)
    {
        if (FindPart(part) is not { } item || SpecDocument.Str(item, "file") is not { } file) return;
        if (MeshFiles.LoadMesh(file, out string error) is not { Weights: not null } mesh)
        {
            Status = error ?? "The file brought no weights";
            return;
        }
        var names = BoneItems().Select(b => SpecDocument.Str(b, "name")).ToHashSet();
        if (mesh.Bones.Any(b => !names.Contains(b)))
        {
            Status = "The file's weights name bones this rig no longer has";
            return;
        }
        Apply($"file weights of {part}", new JsonObject
        {
            ["op"] = "set", ["id"] = part,
            ["fields"] = new JsonObject
            {
                ["bones"] = null, ["skin"] = new JsonArray(mesh.Bones.Select(b => (JsonNode)b).ToArray()),
            },
        });
    }
}
