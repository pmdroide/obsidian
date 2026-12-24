using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Animation;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using XnaQuaternion = Microsoft.Xna.Framework.Quaternion;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Anvil.ViewModels;

/// <summary>One thing on the timeline: a bone's (or, with an empty bone, the root's) value at a time.</summary>
public readonly record struct ClipEntry(string Bone, double Time);

/// <summary>
/// Animate, the third Rig mode tool. The preview shows the open clip at the playhead; every change is a "clip"
/// operation. With Auto key off a change is only previewed (the operation run dry) until Key is pressed.
/// </summary>
public partial class ModelEditorViewModel
{
    public const string RootRow = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditBones))]
    private bool _animate;

    [ObservableProperty] private bool _autoKey = true;
    [ObservableProperty] private bool _onionSkin;
    [ObservableProperty] private bool _playing;

    public double Speed = 1;
    public double Playhead { get; private set; }
    public HashSet<ClipEntry> SelectedKeys { get; } = new();

    /// <summary>The playhead or the key selection changed: the timeline redraws.</summary>
    public event Action? TimelineChanged;

    private string? _clip;
    // Unkeyed changes at the playhead.
    private readonly Dictionary<string, XnaVector3> _pending = new(StringComparer.Ordinal);
    private XnaVector3? _pendingRoot;
    private (string? Text, ClipSpec? Clip) _parsed;
    private readonly List<(string Bone, double Offset, JsonNode Value, string? Ease)> _keyClipboard = new();

    partial void OnAnimateChanged(bool value)
    {
        Playing = false;
        DropPending();
        Pins.Clear();
        SelectedKeys.Clear();
        if (value) ShowClip();
        else _bridge?.SetModelPreviewClip(null, false);
        Refreshed?.Invoke();
    }

    partial void OnPlayingChanged(bool value)
    {
        if (value)
        {
            DropPending();
            if (CurrentClip is { } clip && Playhead >= clip.Duration - 0.001) Playhead = 0;
        }
        TimelineChanged?.Invoke();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  THE OPEN CLIP
    ////////////////////////////////////////////////////////////////////////////////

    public List<JsonObject> ClipItems() =>
        Root is { } root && SpecDocument.Field(root, "clips") is JsonArray clips
            ? clips.OfType<JsonObject>().ToList() : new List<JsonObject>();

    public List<string> ClipNames() => ClipItems().Select(c => SpecDocument.Str(c, "name") ?? "").ToList();

    /// <summary>The clip on the timeline; the first one when the chosen one is gone.</summary>
    public string? ClipName
    {
        get
        {
            var names = ClipNames();
            return _clip != null && names.Contains(_clip) ? _clip : names.FirstOrDefault();
        }
    }

    private JsonObject? ClipItem() => ClipItems().FirstOrDefault(c => SpecDocument.Str(c, "name") == ClipName);

    /// <summary>The open clip as the parser reads it (formulas worked out).</summary>
    public ClipSpec? CurrentClip
    {
        get
        {
            string? text = Document?.Text, name = ClipName;
            if (text == null || name == null) return null;
            if (_parsed.Text != text || _parsed.Clip?.Name != name)
                _parsed = (text, (IsImported ? RigFile.Build(text, _imported!, bind: false).Spec : ModelSpecParser.Parse(text, out _))
                    ?.Clips.FirstOrDefault(c => c.Name == name));
            return _parsed.Clip;
        }
    }

    public void PickClip(string? name)
    {
        if (name == null || name == ClipName) return;
        _clip = name;
        Playhead = 0;
        SelectedKeys.Clear();
        DropPending();
        ShowClip();
        Refreshed?.Invoke();
    }

    /// <summary>Puts the preview on the open clip at the playhead.</summary>
    public void ShowClip()
    {
        if (!Animate) return;
        _bridge?.SetModelPreviewClip(null, false, ClipName);
        _bridge?.SetModelPreviewClipTime((float)Playhead);
        TimelineChanged?.Invoke();
    }

    public void Scrub(double time)
    {
        if (CurrentClip is not { } clip) return;
        time = Math.Round(Math.Clamp(time, 0, clip.Duration), 3);
        if (time == Playhead) return;
        DropPending();
        Playhead = time;
        ShowClip();
    }

    /// <summary>Moves a playing clip on; a clip that does not loop stops at its end.</summary>
    public void Tick(double seconds)
    {
        if (!Playing || CurrentClip is not { } clip) { Playing = false; return; }
        double next = Playhead + seconds * Speed;
        if (next >= clip.Duration)
        {
            if (clip.Loop) next %= clip.Duration;
            else { next = clip.Duration; Playing = false; }
        }
        Playhead = next;
        ShowClip();
    }

    public void StepKey(int direction)
    {
        if (CurrentClip is not { } clip) return;
        var times = clip.Keys.Select(k => Math.Round((double)k.Time, 3));
        double? to = direction > 0
            ? times.Where(t => t > Playhead + 0.0005).Cast<double?>().FirstOrDefault()
            : times.Where(t => t < Playhead - 0.0005).Cast<double?>().LastOrDefault();
        if (to is { } time) Scrub(time);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  CLIPS
    ////////////////////////////////////////////////////////////////////////////////

    private static JsonObject ClipOp(string action, string? id) =>
        new() { ["op"] = "clip", ["action"] = action, ["id"] = id };

    /// <summary>Turns a clip that came from a file into keys, which can be changed one by one.</summary>
    public void EditKeys()
    {
        if (CurrentClip is not { File: not null } clip || ClipName is not { } name) return;
        var keys = ClipBaker.Keys(clip, out float off);
        if (keys.Count == 0)
        {
            Status = "The clip's file is missing";
            return;
        }
        var op = ClipOp("set", name);
        op["fields"] = new JsonObject { ["keys"] = keys, ["file"] = null, ["bones"] = null };
        int count = keys.Count;
        if (!Apply("edit keys of " + name, op)) return;
        Status = off > 0.51f
            ? $"{count} keys, up to {off:0.#} degrees away from the file"
            : $"{count} keys, within half a degree of the file";
    }

    private void OpenAfter(string? name)
    {
        _clip = name;
        Playhead = 0;
        SelectedKeys.Clear();
        ShowClip();
        Refreshed?.Invoke();
    }

    private string FreeClipName(string stem)
    {
        var taken = ClipNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
        string name = stem;
        for (int n = 2; taken.Contains(name); n++) name = stem + "_" + n;
        return name;
    }

    public void NewClip()
    {
        DropPending();
        string name = FreeClipName("Clip");
        var add = ClipOp("add", name);
        add["fields"] = new JsonObject { ["duration"] = 1, ["loop"] = true };
        if (Apply("new clip " + name, add)) OpenAfter(name);
    }

    /// <summary>Adds an ordinary, editable clip for the humanoid rig: Idle, Wave or Jump.</summary>
    public void AddPresetClip(string preset)
    {
        DropPending();
        string name = FreeClipName(preset);
        var add = ClipOp("add", name);
        add["fields"] = ClipPresets.Fields(preset, BoneItems().Select(b => SpecDocument.Str(b, "name") ?? "").ToHashSet());
        if (Apply("add the " + preset + " clip", add)) OpenAfter(name);
    }

    public void DuplicateClip()
    {
        if (ClipName is not { } from) return;
        DropPending();
        var op = ClipOp("duplicate", from);
        string name = FreeClipName(from);
        op["to"] = name;
        if (Apply("duplicate clip " + from, op)) OpenAfter(name);
    }

    public void RenameClip(string to)
    {
        if (ClipName is not { } from || to.Length == 0 || to == from) return;
        var op = ClipOp("rename", from);
        op["to"] = to;
        DropPending();
        if (Apply("rename clip " + from, op)) OpenAfter(to);
    }

    public void DeleteClip()
    {
        if (ClipName is not { } name) return;
        DropPending();
        if (Apply("delete clip " + name, ClipOp("remove", name))) OpenAfter(null);
    }

    public void SetClipField(string field, JsonNode value)
    {
        if (ClipName is not { } name) return;
        DropPending();
        var op = ClipOp("set", name);
        op["fields"] = new JsonObject { [field] = value };
        if (Apply("set clip " + field, op)) Scrub(Math.Min(Playhead, CurrentClip?.Duration ?? 0));
        Refreshed?.Invoke();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  POSING AT THE PLAYHEAD
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>How a bone is turned now: the test pose's, or the clip's at the playhead.</summary>
    public XnaQuaternion CurrentTurn(string bone)
    {
        if (!Animate) return Pose.TryGetValue(bone, out XnaQuaternion q) ? q : XnaQuaternion.Identity;
        if (_pending.TryGetValue(bone, out XnaVector3 degrees)) return ClipBaker.Turn(degrees);
        return CurrentClip is { } clip ? ClipBaker.TurnAt(clip, bone, (float)Playhead) : XnaQuaternion.Identity;
    }

    public XnaVector3 CurrentRoot() =>
        _pendingRoot ?? (CurrentClip is { } clip ? ClipBaker.RootAt(clip, (float)Playhead) : XnaVector3.Zero);

    public void MoveRoot(XnaVector3 to)
    {
        if (CurrentClip == null) return;
        _pendingRoot = to;
        PreviewPending();
        HoldPins();
    }

    private JsonObject? PendingOp()
    {
        if (ClipName is not { } name || _pending.Count == 0 && _pendingRoot == null) return null;
        var op = ClipOp("key", name);
        op["time"] = Math.Round(Playhead, 3);
        if (_pending.Count > 0)
            op["pose"] = new JsonObject(_pending.Select(p =>
                new KeyValuePair<string, JsonNode?>(p.Key, Triple(p.Value.X, p.Value.Y, p.Value.Z))));
        if (_pendingRoot is { } root) op["root"] = Triple(root.X, root.Y, root.Z);
        return op;
    }

    private void PreviewPending()
    {
        if (Document == null || PendingOp() is not { } op) return;
        var result = Document.Apply(Document.Revision, new JsonArray(op), Author, "drag", dryRun: true);
        if (result.Text != null) Preview(result.Text);
    }

    private void DropPending()
    {
        if (_pending.Count == 0 && _pendingRoot == null) return;
        _pending.Clear();
        _pendingRoot = null;
        if (Document != null) Preview(Document.Text);
    }

    public bool HasPending => _pending.Count > 0 || _pendingRoot != null;

    /// <summary>A drag ended: with Auto key it becomes one key, one undo step.</summary>
    public void EndPose()
    {
        // The last IK answer is still on its way: key when it is here.
        if (_ikBusy) { _ikReleased = true; return; }
        if (Animate && AutoKey) KeyPending();
        else TimelineChanged?.Invoke();
    }

    private bool KeyPending()
    {
        if (PendingOp() is not { } op || !Apply("key " + ClipName + " at " +
                Math.Round(Playhead, 3).ToString(System.Globalization.CultureInfo.InvariantCulture) + " s", op)) return false;
        _pending.Clear();
        _pendingRoot = null;
        ShowClip();
        return true;
    }

    /// <summary>The Key button and K: keeps the unkeyed changes, or keys the selected bone as it is.</summary>
    public void KeyNow()
    {
        if (HasPending) { KeyPending(); return; }
        if (SelectedBone is not { } bone || CurrentClip == null) return;
        _pending[bone] = ClipBaker.Degrees(CurrentTurn(bone));
        KeyPending();
    }

    public void ResetKeyedBone()
    {
        if (SelectedBone is not { } bone || CurrentClip == null) return;
        _pending[bone] = XnaVector3.Zero;
        if (FindBone(bone) is { } item && SpecDocument.Str(item, "parent") == null) _pendingRoot = XnaVector3.Zero;
        PreviewPending();
        EndPose();
    }

    /// <summary>The bones at another time of the clip (onion skin).</summary>
    public IReadOnlyList<RigBone> BonesAt(double time)
    {
        if (CurrentClip is not { } clip || Report is not { } report || report.Bones.Count == 0) return Array.Empty<RigBone>();
        var built = report.Bones.Select(b => new RigBone(b.Name,
            report.Bones.ToList().FindIndex(o => o.Name == b.Parent),
            new XnaVector3(b.Head[0], b.Head[1], b.Head[2]), new XnaVector3(b.Tail[0], b.Tail[1], b.Tail[2]))).ToList();
        var skeleton = GeneratedModelFactory.Skeleton(built);
        var player = new AnimationPlayer(skeleton);
        player.SetClip(ClipBaker.Bake(clip, skeleton), skeleton);
        player.Evaluate((float)time);
        return built.Select((b, i) => b with
        {
            Head = player.BoneTransforms[i].Translation,
            Tail = XnaVector3.Transform(b.Tail - b.Head, player.BoneTransforms[i]),
        }).ToList();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  KEYS
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>Everything the open clip holds, as the timeline shows it.</summary>
    public List<ClipEntry> ClipEntries()
    {
        var entries = new List<ClipEntry>();
        if (CurrentClip is not { } clip) return entries;
        foreach (ClipKey key in clip.Keys)
        {
            double time = Math.Round((double)key.Time, 3);
            entries.AddRange(key.Pose.Keys.Select(bone => new ClipEntry(bone, time)));
            if (key.Root != null) entries.Add(new ClipEntry(RootRow, time));
        }
        return entries;
    }

    private static double TimeOf(JsonObject key) =>
        SpecDocument.Field(key, "time") is JsonValue v && double.TryParse(v.ToJsonString(),
            System.Globalization.CultureInfo.InvariantCulture, out double t) ? Math.Round(t, 3) : 0;

    private static JsonNode? ValueOf(JsonObject key, string bone) =>
        bone == RootRow ? SpecDocument.Field(key, "root")
        : SpecDocument.Field(key, "pose") is JsonObject pose ? pose[bone] : null;

    private static void Take(JsonObject key, string bone)
    {
        if (bone == RootRow) { if (SpecDocument.Key(key, "root") is { } root) key.Remove(root); return; }
        if (SpecDocument.Field(key, "pose") is JsonObject pose) pose.Remove(bone);
    }

    private static void Put(List<JsonObject> keys, double time, string bone, JsonNode value, string? ease)
    {
        JsonObject? key = keys.FirstOrDefault(k => Math.Abs(TimeOf(k) - time) < 0.001);
        if (key == null)
        {
            key = new JsonObject { ["time"] = time };
            if (ease != null) key["ease"] = ease;
            keys.Add(key);
        }
        if (bone == RootRow) { key[SpecDocument.Key(key, "root") ?? "root"] = value; return; }
        if (SpecDocument.Field(key, "pose") is not JsonObject pose) key["pose"] = pose = new JsonObject();
        pose[bone] = value;
    }

    // Changes the clip's key list as a whole: one operation, one undo step. Keys left with nothing go.
    private bool EditKeys(string label, Action<List<JsonObject>> edit)
    {
        if (ClipName is not { } name || ClipItem() is not { } clip) return false;
        DropPending();
        var keys = SpecDocument.Field(clip, "keys") is JsonArray list
            ? list.OfType<JsonObject>().Select(k => (JsonObject)k.DeepClone()).ToList() : new List<JsonObject>();
        edit(keys);
        foreach (JsonObject key in keys)
            if (SpecDocument.Field(key, "pose") is JsonObject { Count: 0 })
                key.Remove(SpecDocument.Key(key, "pose")!);
        var kept = keys.Where(k => SpecDocument.Field(k, "pose") != null || SpecDocument.Field(k, "root") != null)
            .OrderBy(TimeOf).Select(k => (JsonNode)k).ToArray();
        var op = ClipOp("set", name);
        op["fields"] = new JsonObject { ["keys"] = new JsonArray(kept) };
        bool ok = Apply(label, op);
        if (ok) ShowClip();
        return ok;
    }

    private List<(ClipEntry Entry, JsonNode Value, string? Ease)> Picked(List<JsonObject> keys)
    {
        var picked = new List<(ClipEntry, JsonNode, string?)>();
        foreach (ClipEntry entry in SelectedKeys.OrderBy(e => e.Time))
            if (keys.FirstOrDefault(k => Math.Abs(TimeOf(k) - entry.Time) < 0.001) is { } key &&
                ValueOf(key, entry.Bone) is { } value)
                picked.Add((entry, value.DeepClone(), SpecDocument.Str(key, "ease")));
        return picked;
    }

    /// <summary>Retimes the selected keys; they stay inside the clip.</summary>
    public void MoveKeys(double by)
    {
        if (CurrentClip is not { } clip || SelectedKeys.Count == 0) return;
        by = Math.Clamp(by, -SelectedKeys.Min(e => e.Time), clip.Duration - SelectedKeys.Max(e => e.Time));
        if (Math.Abs(by) < 0.001) return;
        var moved = new List<ClipEntry>();
        if (EditKeys("move keys", keys =>
            {
                var picked = Picked(keys);
                foreach (var (entry, _, _) in picked)
                    if (keys.FirstOrDefault(k => Math.Abs(TimeOf(k) - entry.Time) < 0.001) is { } key) Take(key, entry.Bone);
                foreach (var (entry, value, ease) in picked)
                {
                    double to = Math.Round(entry.Time + by, 3);
                    Put(keys, to, entry.Bone, value, ease);
                    moved.Add(new ClipEntry(entry.Bone, to));
                }
            }))
        {
            SelectedKeys.Clear();
            SelectedKeys.UnionWith(moved);
            TimelineChanged?.Invoke();
        }
    }

    public void DeleteKeys()
    {
        if (SelectedKeys.Count == 0) return;
        if (EditKeys("delete keys", keys =>
            {
                foreach (ClipEntry entry in SelectedKeys)
                    if (keys.FirstOrDefault(k => Math.Abs(TimeOf(k) - entry.Time) < 0.001) is { } key) Take(key, entry.Bone);
            })) SelectedKeys.Clear();
        TimelineChanged?.Invoke();
    }

    /// <summary>The way from the selected keys to the next ones (a key's ease holds for all its bones).</summary>
    public void SetEase(string ease)
    {
        if (SelectedKeys.Count == 0) return;
        EditKeys("ease " + ease, keys =>
        {
            foreach (JsonObject key in keys.Where(k => SelectedKeys.Any(e => Math.Abs(TimeOf(k) - e.Time) < 0.001)))
                key[SpecDocument.Key(key, "ease") ?? "ease"] = ease;
        });
    }

    public void CopyKeys()
    {
        if (ClipItem() is not { } clip || SelectedKeys.Count == 0 ||
            SpecDocument.Field(clip, "keys") is not JsonArray list) return;
        var picked = Picked(list.OfType<JsonObject>().ToList());
        if (picked.Count == 0) return;
        double first = picked.Min(p => p.Entry.Time);
        _keyClipboard.Clear();
        _keyClipboard.AddRange(picked.Select(p => (p.Entry.Bone, p.Entry.Time - first, p.Value, p.Ease)));
    }

    /// <summary>Pastes at the playhead; mirrored, each bone goes to the other side and Y and Z are negated.</summary>
    public void PasteKeys(bool mirrored)
    {
        if (CurrentClip is not { } clip || _keyClipboard.Count == 0) return;
        var bones = BoneItems().Select(b => SpecDocument.Str(b, "name") ?? "").ToHashSet();
        var pasted = new List<ClipEntry>();
        if (EditKeys(mirrored ? "paste mirrored" : "paste keys", keys =>
            {
                foreach (var (bone, offset, value, ease) in _keyClipboard)
                {
                    string target = mirrored && bone != RootRow && RigNames.Swap(bone) is { } other && bones.Contains(other) ? other : bone;
                    double time = Math.Round(Playhead + offset, 3);
                    if (time > clip.Duration + 0.0005 || target != RootRow && !bones.Contains(target)) continue;
                    JsonNode copy = value.DeepClone();
                    if (mirrored && copy is JsonArray triple)
                        // A mirror over X = 0: a turn keeps X and negates Y and Z; a movement negates X.
                        for (int i = 0; i < triple.Count; i++)
                            if (bone == RootRow ? i == 0 : i > 0) triple[i] = Negated(triple[i]);
                    Put(keys, time, target, copy, ease);
                    pasted.Add(new ClipEntry(target, time));
                }
            }))
        {
            SelectedKeys.Clear();
            SelectedKeys.UnionWith(pasted);
            TimelineChanged?.Invoke();
        }
    }

    private static JsonNode? Negated(JsonNode? node)
    {
        if (node is not JsonValue value) return node?.DeepClone();
        if (value.TryGetValue(out string? formula)) return "=-(" + formula!.TrimStart('=') + ")";
        double number = double.Parse(value.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture);
        return number == 0 ? 0 : -number;
    }

    public void SelectKeys(IEnumerable<ClipEntry> entries, bool add)
    {
        if (!add) SelectedKeys.Clear();
        SelectedKeys.UnionWith(entries);
        TimelineChanged?.Invoke();
    }
}
