using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Engine.Editor;
using Engine.Maps;
using Engine.Recources.SpecDocuments;

namespace Anvil.Services;

/// <summary>
/// The map of the open scene as one shared document: the Map Editor, viewport edits and the MCP tools all change
/// it here, and every change is applied to the scene.
/// </summary>
public static class MapSession
{
    private static readonly object Sync = new();
    private static IEditorBridge? _bridge;
    private static SpecDocument? _document;
    private static string? _path, _seen;
    private static int _sent, _pending;
    private static Task<MapReport>? _applied;

    /// <summary>The last applied compile of <see cref="Document"/>.</summary>
    public static MapReport? Report { get; private set; }
    public static SpecDocument? Document { get { lock (Sync) return _document; } }
    public static string? Path { get { lock (Sync) return _path; } }
    /// <summary>The answer to the change sent last; null when nothing has been sent.</summary>
    public static Task<MapReport>? Applied { get { lock (Sync) return _applied; } }

    /// <summary>The document, its text or the report changed. Raised on the caller's thread.</summary>
    public static event Action? Changed;
    /// <summary>A change made by someone other than the Map Editor.</summary>
    public static event Action<SpecRevision>? Edited;

    public static void Attach(IEditorBridge bridge)
    {
        lock (Sync)
        {
            if (ReferenceEquals(bridge, _bridge)) return;
            if (_bridge != null)
            {
                _bridge.MapObjectsMoved -= OnViewportEdits;
                _bridge.SnapshotUpdated -= OnSnapshot;
            }
            _bridge = bridge;
            _document = null;
            _path = _seen = null;
            _pending = 0;
            _applied = null;
            Report = null;
            bridge.MapObjectsMoved += OnViewportEdits;
            bridge.SnapshotUpdated += OnSnapshot;
        }
    }

    private static void OnSnapshot(IReadOnlyList<EditorObjectSnapshot> _) => Refresh();

    /// <summary>Follows the open scene: opens its map as a document, or drops the old one.</summary>
    public static SpecDocument? Refresh()
    {
        SpecDocument? opened = null;
        lock (Sync)
        {
            // While an edit is on its way the scene still holds the older text.
            if (_bridge == null || _pending > 0) return _document;
            string? path = _bridge.CurrentMapPath, text = _bridge.CurrentMapText;
            if (path == null || text == null)
            {
                if (_document == null) return null;
                _document = null;
                _path = _seen = null;
                Report = null;
            }
            else
            {
                if (_document != null && path == _path && (text == _seen || text == _document.Text))
                {
                    _seen = text;
                    return _document;
                }
                _document = opened = SpecDocumentStore.OpenMap(text, "You");
                _document.Changed += OnDocumentChanged;
                _path = path;
                _seen = text;
                Report = null;
            }
        }
        Changed?.Invoke();
        if (opened != null) Send(opened);
        return opened;
    }

    private static void OnDocumentChanged(SpecDocument document, SpecRevision revision, IReadOnlyList<string> ids)
    {
        if (!ReferenceEquals(document, Document)) return;
        Edited?.Invoke(revision);
        Send(document);
        Changed?.Invoke();
    }

    private static void Send(SpecDocument document)
    {
        IEditorBridge? bridge;
        int number;
        var answer = new TaskCompletionSource<MapReport>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (Sync)
        {
            bridge = _bridge;
            if (bridge == null) return;
            number = ++_sent;
            _pending++;
            _applied = answer.Task;
        }
        bridge.EnqueueApplyMap(document.Text, number, report =>
        {
            answer.TrySetResult(report);
            lock (Sync)
            {
                if (_pending > 0) _pending--;
                if (!ReferenceEquals(document, _document) || report.Build == null) return;
                Report = report;
                if (report.Ok) _seen = report.Text;
            }
            Changed?.Invoke();
        });
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  VIEWPORT EDITS
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>The id in the file of a compiled node: "house/door" is the child "door"; a repeated group is edited as a whole.</summary>
    public static string DocumentId(SpecDocument document, string nodeId)
    {
        if (!nodeId.Contains('/')) return nodeId;
        var items = document.Items(SpecDocument.Parse(document.Text)).Select(e => e.item).ToList();
        JsonObject? Find(string id) => items.FirstOrDefault(i => SpecDocument.Str(i, "id") == id);
        string[] parts = nodeId.Split('/');
        for (int i = 0; i < parts.Length - 1; i++)
            if (Find(parts[i]) is { } group && SpecDocument.Field(group, "use") != null) return parts[i];
        return Find(nodeId) != null ? nodeId : parts[^1];
    }

    private static void OnViewportEdits(IReadOnlyList<MapGizmoEdit> edits)
    {
        SpecDocument? document = Refresh() ?? Document;
        if (document == null) return;
        var ops = new JsonArray();
        var items = document.Items(SpecDocument.Parse(document.Text)).Select(e => e.item).ToList();
        foreach (MapGizmoEdit edit in edits)
        {
            string id = DocumentId(document, edit.NodeId);
            JsonObject? item = items.FirstOrDefault(i => SpecDocument.Str(i, "id") == id);
            if (item == null) continue;
            if (edit.Removed)
                ops.Add(new JsonObject { ["op"] = "remove", ["ids"] = new JsonArray(id), ["cascade"] = true });
            else if (SpecDocument.Field(item, "at") is JsonArray)
                ops.Add(new JsonObject { ["op"] = "move", ["ids"] = new JsonArray(id), ["by"] = new JsonArray(edit.By.X, edit.By.Y, edit.By.Z) });
            else if (Position(edit.NodeId) is { } from)
            {
                // Placed against a wall or in the middle of a room: from now on it stands where it was put.
                var fields = new JsonObject
                {
                    ["at"] = new JsonArray(Round(from.X + edit.By.X), Round(from.Y + edit.By.Y)),
                };
                if (SpecDocument.Field(item, "against") != null) fields["against"] = null;
                ops.Add(new JsonObject { ["op"] = "set", ["id"] = id, ["fields"] = fields });
            }
        }
        if (ops.Count > 0) document.Apply(document.Revision, ops, "You", "move in viewport");
    }

    private static Microsoft.Xna.Framework.Vector3? Position(string nodeId)
    {
        MapBuildResult? build = Report?.Build;
        if (build == null) return null;
        if (build.Objects.FirstOrDefault(o => o.NodeId == nodeId) is { } made) return made.Position;
        return build.Lights.FirstOrDefault(l => l.NodeId == nodeId)?.Position;
    }

    private static double Round(double value) => Math.Round(value, 3);
}
