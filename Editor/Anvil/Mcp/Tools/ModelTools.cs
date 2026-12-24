using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Anvil.Services;
using Engine.Editor;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Anvil.Mcp.Tools;

/// <summary>Generated models: documents shared with the Model Editor tab, pictures of them, and their import.</summary>
[McpServerToolType]
public sealed class ModelTools(EditorAutomationService editor)
{
    /// <summary>Who the editor's history says made a change that came over MCP.</summary>
    public const string Author = "Assistant";

    private const int MaxImageBytes = 2_200_000; // under 3 MiB once base64 encoded
    private static readonly TimeSpan EngineTimeout = TimeSpan.FromSeconds(30);
    private static readonly string[] Views =
        { "sheet", "front", "back", "left", "right", "top", "iso", "iso_back", "texture", "texture_grid", "rig", "bend" };
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    [McpServerTool(Name = "models_get_schema", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Call this first. How to write a .omodel spec (metres, Z up, pivot at the base) and the edit operations. topic: shapes, parts, placing, operations, painting, pixel_art, rigging, animation, checking, examples or tips; omit for everything.")]
    public string Schema(string? topic = null)
    {
        using var stream = typeof(ModelTools).Assembly.GetManifestResourceStream("Model_Authoring.md")
                           ?? throw new McpException("NOT_FOUND: The authoring document is missing from this build.");
        string text = new StreamReader(stream).ReadToEnd().Replace("\r\n", "\n");
        if (string.IsNullOrEmpty(topic)) return text;
        int start = text.IndexOf("\n## " + topic.ToLowerInvariant(), StringComparison.Ordinal);
        if (start < 0) throw new McpException("INVALID_ARGUMENT: topic must be shapes, parts, placing, operations, painting, pixel_art, rigging, animation, checking, examples or tips.");
        int end = text.IndexOf("\n## ", start + 4, StringComparison.Ordinal);
        return text.Substring(start + 1, (end < 0 ? text.Length : end) - start - 1);
    }

    [McpServerTool(Name = "models_list", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("List generated model assets, sample specs and open documents with triangles and size in metres, and imported models (source imported; rigged says whether they have a .rig). Filter with contains; page with offset and limit (1-50).")]
    public CallToolResult List(string? contains = null, int offset = 0, int limit = 20)
    {
        if (offset < 0 || limit is < 1 or > 50 || contains?.Length > 256) throw new McpException("INVALID_ARGUMENT: Invalid filter or pagination.");
        var bridge = editor.RequireBridge();
        var found = new List<(string source, string name, string? docId, int? revision, Func<string?> spec)>();
        foreach (var d in SpecDocumentStore.All.Where(d => d.Kind == "model" || d.Kind == RigFile.Kind))
            found.Add(("open", NameOf(d), d.DocId, d.Revision, () => d.Text));
        foreach (string key in bridge.AvailableModelKeys.ToArray())
            if (bridge.GetGeneratedModelSpec(key) is { } spec) found.Add(("asset", key, null, null, () => spec));
            else found.Add(("imported", key, null, null, () => bridge.GetRigFile(key)));
        string samples = Path.Combine(bridge.ContentSourceRoot, "ModelSpecs");
        if (Directory.Exists(samples))
            foreach (string file in Directory.GetFiles(samples, "*" + ModelSpec.Extension))
                found.Add(("sample", Path.GetFileNameWithoutExtension(file), null, null, () => File.ReadAllText(file)));
        var matches = found.Where(f => contains == null || f.name.Contains(contains, StringComparison.OrdinalIgnoreCase)).ToArray();
        var page = matches.Skip(offset).Take(limit).Select(f =>
        {
            // Measuring an imported model needs its meshes: open it for that.
            if (f.source == "imported")
                return (object)new { f.source, f.name, rigged = f.spec() != null };
            var open = f.docId == null ? null : SpecDocumentStore.Find(f.docId);
            var report = open != null ? Report(open) : ModelBuilder.Build(f.spec()!).Report();
            return new { f.source, f.name, f.docId, f.revision, report.Ok, report.Triangles, size = report.Bounds?.Size };
        }).ToArray();
        return Result(new { total = matches.Length, offset, nextOffset = offset + page.Length < matches.Length ? (int?)(offset + page.Length) : null, models = page });
    }

    [McpServerTool(Name = "models_open", Destructive = false, OpenWorld = false)]
    [Description("Open a model document and get its docId, revision and build report. Give exactly one of: newName (empty model), sample (crate, table, barrel, lamp_post, stairs, window_frame, chest_default, chest_pixel, figure), modelKey (a generated asset, or an imported model: that opens its .rig, to give it a skeleton and clips) or spec (a whole .omodel object). The Model Editor tab shows it without taking focus. Call models_get_schema first.")]
    public Task<CallToolResult> Open(string requestId, string? newName = null, string? sample = null, string? modelKey = null, JsonElement? spec = null)
    {
        return editor.DocumentWrite(requestId, new { newName, sample, modelKey, spec = spec?.GetRawText() }, async () =>
        {
            var bridge = editor.RequireBridge();
            if (new[] { newName != null, sample != null, modelKey != null, spec != null }.Count(given => given) != 1)
                throw new McpException("INVALID_ARGUMENT: give exactly one of newName, sample, modelKey or spec.");
            string text;
            if (newName != null)
                text = SpecDocument.Write(new JsonObject { ["version"] = 1, ["name"] = newName, ["parts"] = new JsonArray() });
            else if (sample != null)
            {
                string path = Path.Combine(bridge.ContentSourceRoot, "ModelSpecs", Path.GetFileName(sample) + ModelSpec.Extension);
                if (!File.Exists(path)) throw new McpException("NOT_FOUND: no sample has that name; see models_list.");
                text = File.ReadAllText(path);
            }
            else if (modelKey != null)
            {
                if (bridge.GetGeneratedModelSpec(modelKey) is not { } generated) return await OpenImported(modelKey);
                text = generated;
            }
            else text = spec!.Value.GetRawText();

            var document = SpecDocumentStore.OpenModel(text, Author);
            return Result(new { document.DocId, document.Revision, report = Report(document) });
        });
    }

    private async Task<CallToolResult> OpenImported(string key)
    {
        var bridge = editor.RequireBridge();
        var read = new TaskCompletionSource<ImportedModel?>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.EnqueueReadImportedModel(key, model => read.TrySetResult(model));
        var source = await read.Task.WaitAsync(EngineTimeout)
                     ?? throw new McpException("NOT_FOUND: no model has that key; see models_list.");
        var document = SpecDocumentStore.All.FirstOrDefault(d => d.Adapter is RigFileAdapter a && a.Model.Key == key)
                       ?? SpecDocumentStore.OpenRig(source, bridge.GetRigFile(key) ?? RigFile.Template(key), Author);
        return Result(new
        {
            document.DocId, document.Revision, kind = RigFile.Kind, meshes = source.Meshes,
            ownSkeleton = source.Skeleton != null, report = Report(document),
        });
    }

    private static ModelBuildReport Report(SpecDocument document) => document.Adapter is RigFileAdapter rig
        ? RigFile.Build(document.Text, rig.Model).Report()
        : ModelBuilder.Build(document.Text).Report();

    [McpServerTool(Name = "models_get", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("The spec text of an open document (docId) or a generated asset (modelKey). ids returns only those parts.")]
    public CallToolResult Get(string? docId = null, string? modelKey = null, string[]? ids = null)
    {
        var bridge = editor.RequireBridge();
        SpecDocument? document = docId == null ? null : Document(docId);
        string text = document?.Text
                      ?? (modelKey == null ? null : bridge.GetGeneratedModelSpec(modelKey) ?? bridge.GetRigFile(modelKey))
                      ?? throw new McpException("NOT_FOUND: give a docId from models_open, or a generated or rigged modelKey.");
        if (ids is not { Length: > 0 }) return Result(new { docId, revision = document?.Revision, spec = text });
        var parsed = SpecDocument.Parse(text);
        var found = new SpecDocument(document?.Adapter ?? ModelSpecAdapter.Instance, text);
        var selected = found.Items(parsed).Select(i => i.item)
            .Where(i => ids.Contains(SpecDocument.Str(i, "name"))).Select(i => i.DeepClone()).ToArray();
        found.Dispose();
        return Result(new { docId, revision = document?.Revision, parts = selected });
    }

    [McpServerTool(Name = "models_edit", Destructive = false, OpenWorld = false)]
    [Description("Apply a batch of operations (add, set, move, duplicate, remove, rename, reparent, document, replace, layer, rig, bone, clip) to a document as one undo step, and optionally look at the result: preview lists views (sheet, iso, front, ...). Returns the new revision and report. dryRun only validates. On REVISION_CONFLICT read again with models_get.")]
    public async Task<CallToolResult> Edit(string requestId, string docId, int baseRevision, JsonElement ops, string label,
        CancellationToken cancellationToken, string[]? preview = null, bool dryRun = false, int size = 768)
    {
        CheckViews(preview, size);
        var (summary, text) = editor.DocumentWrite(requestId, new { docId, baseRevision, ops = ops.GetRawText(), label, dryRun }, () =>
        {
            var document = Document(docId);
            if (ops.ValueKind != JsonValueKind.Array) throw new McpException("INVALID_ARGUMENT: ops must be an array of operations.");
            if (string.IsNullOrWhiteSpace(label) || label.Length > 200) throw new McpException("INVALID_ARGUMENT: label must say what changes, in 1 to 200 characters.");
            var result = document.Apply(baseRevision, (JsonArray)JsonNode.Parse(ops.GetRawText())!, Author, label, dryRun);
            if (!result.Ok) Refuse(result);
            string now = result.Text ?? document.Text;
            return Tuple.Create<object, string>(new
            {
                docId, result.Revision, dryRun, result.ChangedIds, report = (result.Check as ModelBuildResult)?.Report(),
            }, now);
        });
        var reply = Result(summary);
        if (preview is { Length: > 0 }) await AddPictures(reply, text, null, preview, size, null, cancellationToken, Folders(docId));
        return reply;
    }

    [McpServerTool(Name = "models_preview", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Pictures of a document (docId), an asset (modelKey) or an inline spec. views: sheet (default: front, right, top and iso with sizes), front, back, left, right, top, iso, iso_back, and for a painted model texture (the flat texture) and texture_grid (with pixel lines and face sizes), and for a rigged model rig (bones and names, front and right) and bend (every bone turned, to spot bad weights), and for a model with clips clip:<name> (six moments with their times) or clip:<name>@<seconds>. size 256-1024. highlight names parts. Changes nothing.")]
    public async Task<CallToolResult> Preview(CancellationToken cancellationToken, string? docId = null, string? modelKey = null,
        JsonElement? spec = null, string[]? views = null, int size = 768, string[]? highlight = null)
    {
        views = views is { Length: > 0 } ? views : new[] { "sheet" };
        CheckViews(views, size);
        if (new[] { docId != null, modelKey != null, spec != null }.Count(given => given) != 1)
            throw new McpException("INVALID_ARGUMENT: give exactly one of docId, modelKey or spec.");
        var bridge = editor.RequireBridge();
        string? text = docId != null ? Document(docId).Text
            : spec?.GetRawText() ?? bridge.GetGeneratedModelSpec(modelKey!) ?? bridge.GetRigFile(modelKey!);
        var reply = Result(new { docId, modelKey, views });
        await AddPictures(reply, text, text == null ? modelKey : null, views, size, highlight, cancellationToken, Folders(docId));
        return reply;
    }

    [McpServerTool(Name = "models_import", Destructive = false, OpenWorld = false, UseStructuredContent = true)]
    [Description("Import (or re-import) a document as a model asset; for an imported model's document this saves its .rig onto the model. Returns at once; poll editor_get_operation with the same requestId for the modelKey, then place it with scene_create_object. Edit mode only.")]
    public EditorOperationStatus Import(string requestId, string docId)
    {
        var document = Document(docId);
        return editor.StartModelImport(requestId, docId, document.Revision, document.Text, () => SpecDocumentStore.MarkStored(document),
            SpecDocumentStore.PaintFolders(document, editor.RequireBridge().ContentSourceRoot));
    }

    [McpServerTool(Name = "documents_undo", Destructive = false, OpenWorld = false)]
    [Description("Undo steps (default 1) of a model or map document, or go back to toRevision. The change shows in the editor's history.")]
    public Task<CallToolResult> Undo(string requestId, string docId, int steps = 1, int? toRevision = null)
    {
        return editor.DocumentWrite(requestId, new { docId, steps, toRevision, undo = true }, async () =>
        {
            var document = Document(docId);
            bool map = document.Kind == "map";
            if (map && MapSession.Refresh() != document)
                throw new McpException("DOCUMENT_NOT_FOUND: that docId is not the open scene's map; read maps_get again.");
            if (steps < 1) throw new McpException("INVALID_ARGUMENT: steps must be at least 1.");
            var result = toRevision is { } revision ? document.RestoreRevision(revision, Author) : document.Undo(Author, steps);
            if (!result.Ok) Refuse(result);
            if (!map) return Result(new { docId, result.Revision, report = Report(document) });
            // The scene follows the document; answer once it has.
            if (MapSession.Applied is { } applied) await applied.WaitAsync(EngineTimeout);
            return Result(new { docId, result.Revision });
        });
    }

    private IReadOnlyList<string>? Folders(string? docId) => docId == null ? null
        : SpecDocumentStore.PaintFolders(Document(docId), editor.RequireBridge().ContentSourceRoot);

    private static SpecDocument Document(string docId) => SpecDocumentStore.Find(docId)
        ?? throw new McpException("DOCUMENT_NOT_FOUND: no open document has that docId; see models_list or models_open.");

    private static void Refuse(SpecApplyResult result) =>
        throw new McpException($"{result.Code ?? "INVALID"}: {string.Join("; ", result.Errors.Take(10))}. Nothing changed; the document is at revision {result.Revision}.");

    private static string NameOf(SpecDocument document)
    {
        if (document.Adapter is RigFileAdapter rig) return rig.Model.Key;
        try { return SpecDocument.Str(SpecDocument.Parse(document.Text), "name") ?? "model"; }
        catch (JsonException) { return "model"; }
    }

    private static CallToolResult Result(object value) => new()
    {
        Content = new List<ContentBlock> { new TextContentBlock { Text = JsonSerializer.Serialize(value, Json) } },
    };

    private static void CheckViews(string[]? views, int size)
    {
        if (size is < 256 or > 1024) throw new McpException("INVALID_ARGUMENT: size must be 256 to 1024.");
        if (views != null && (views.Length > 8 || views.Any(v => !Views.Contains(v) && !v.StartsWith("clip:", StringComparison.Ordinal))))
            throw new McpException("INVALID_ARGUMENT: views are " + string.Join(", ", Views) + ", clip:<name> or clip:<name>@<seconds>.");
    }

    // Smaller pictures rather than a result the host cuts off.
    private async Task AddPictures(CallToolResult reply, string? spec, string? modelKey, string[] views, int size,
        string[]? highlight, CancellationToken ct, IReadOnlyList<string>? paintFolders = null)
    {
        var bridge = editor.RequireBridge();
        while (true)
        {
            var done = new TaskCompletionSource<IReadOnlyList<byte[]>>(TaskCreationOptions.RunContinuationsAsynchronously);
            bridge.EnqueueCaptureModelPreview(spec, modelKey, views, size, highlight, (pictures, _) => done.TrySetResult(pictures), paintFolders);
            IReadOnlyList<byte[]> images;
            try { images = await done.Task.WaitAsync(EngineTimeout, ct); }
            catch (TimeoutException) { throw new McpException("EDITOR_NOT_READY: The engine did not draw the pictures in time."); }
            if (images.Count == 0) throw new McpException("NO_PICTURE: nothing to draw; check the report for errors, and that the model has parts.");
            if (images.Sum(i => (long)i.Length) <= MaxImageBytes || size <= 256)
            {
                foreach (byte[] png in images) reply.Content.Add(ImageContentBlock.FromBytes(png, "image/png"));
                return;
            }
            size = Math.Max(256, size * 7 / 10);
        }
    }
}
