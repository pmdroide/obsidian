using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;

namespace Anvil.Services;

/// <summary>
/// The documents open in Anvil, shared by the editor tabs and the MCP tools, so a person and an assistant edit the
/// same one. Thread-safe; <see cref="Opened"/> and <see cref="Changed"/> are raised on the caller's thread.
/// </summary>
public static class SpecDocumentStore
{
    private const int Limit = 32;
    private static readonly object Sync = new();
    private static readonly List<SpecDocument> Documents = new();

    public static event Action<SpecDocument>? Opened;
    public static event Action<SpecDocument, SpecRevision, IReadOnlyList<string>>? Changed;

    public static string RecoveryDirectory { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Anvil", "Recovery");

    public static IReadOnlyList<SpecDocument> All { get { lock (Sync) return Documents.ToList(); } }

    public static SpecDocument? Find(string? docId)
    {
        lock (Sync) return Documents.FirstOrDefault(d => d.DocId == docId);
    }

    public static SpecDocument OpenModel(string text, string author, string? filePath = null)
    {
        // The check reads geometry and clip files, so their folders have to be known before it runs.
        if (filePath != null) MeshFiles.Register(PaintFiles.FolderOf(filePath));
        if (Directory.Exists(RecoveryDirectory))
            MeshFiles.Register(Directory.GetDirectories(RecoveryDirectory, "*" + PaintFiles.FolderExtension));
        var document = new SpecDocument(ModelSpecAdapter.Instance, text, filePath, author: author)
            { RecoveryDirectory = RecoveryDirectory };
        document.Changed += (d, revision, ids) => Changed?.Invoke(d, revision, ids);
        Add(document);
        Opened?.Invoke(document);
        return document;
    }

    public static SpecDocument OpenRig(ImportedModel model, string text, string author)
    {
        var document = new SpecDocument(new RigFileAdapter(model), text, author: author) { RecoveryDirectory = RecoveryDirectory };
        document.Changed += (d, revision, ids) => Changed?.Invoke(d, revision, ids);
        Add(document);
        Opened?.Invoke(document);
        return document;
    }

    public static SpecDocument OpenMap(string text, string author)
    {
        // A map is kept by saving its scene; like the scene it has no recovery copy.
        var document = new SpecDocument(new Engine.Maps.MapSpecAdapter(), text, author: author);
        document.Changed += (d, revision, ids) => Changed?.Invoke(d, revision, ids);
        Add(document);
        return document;
    }

    private static void Add(SpecDocument document)
    {
        lock (Sync)
        {
            Documents.Add(document);
            // The oldest saved documents make room; unsaved work is never dropped.
            while (Documents.Count > Limit && Documents.FirstOrDefault(d => !d.IsDirty) is { } old)
            {
                old.Dispose();
                Documents.Remove(old);
            }
        }
    }

    /// <summary>Where new brush files of a document go.</summary>
    public static string PaintSaveFolder(SpecDocument document) =>
        Path.Combine(RecoveryDirectory, document.DocId + PaintFiles.FolderExtension);

    /// <summary>
    /// Everywhere a document's brush files may be. Their names are content hashes, so searching more folders than
    /// needed (a recovered document has a new ID) cannot find the wrong picture.
    /// </summary>
    public static IReadOnlyList<string> PaintFolders(SpecDocument document, string? contentRoot)
    {
        var folders = new List<string> { PaintSaveFolder(document) };
        if (document.FilePath != null) folders.Add(PaintFiles.FolderOf(document.FilePath));
        // An imported model's rig paints nothing.
        if (contentRoot != null && document.Kind == "model")
        {
            string key = ModelSpecParser.Parse(document.Text, out _).Key;
            folders.Add(Path.Combine(contentRoot, "GameObjects", "Models", key, key + PaintFiles.FolderExtension));
            folders.Add(Path.Combine(contentRoot, "ModelSpecs", key + PaintFiles.FolderExtension));
        }
        if (Directory.Exists(RecoveryDirectory))
            folders.AddRange(Directory.GetDirectories(RecoveryDirectory, "*" + PaintFiles.FolderExtension));
        // Geometry and clip files sit beside the brush pictures.
        MeshFiles.Register(folders);
        return folders;
    }

    /// <summary>Unsaved documents left by an earlier run, newest first.</summary>
    public static IReadOnlyList<string> RecoveryFiles() => !Directory.Exists(RecoveryDirectory)
        ? Array.Empty<string>()
        : Directory.GetFiles(RecoveryDirectory, "*.modelrecovery")
            .Concat(Directory.GetFiles(RecoveryDirectory, "*.rigrecovery"))
            .Where(f => Find(Path.GetFileNameWithoutExtension(f)) == null)
            .OrderByDescending(File.GetLastWriteTimeUtc).ToList();

    /// <summary>Forgets a document's recovery copy once its work is stored (imported) or thrown away.</summary>
    public static void MarkStored(SpecDocument document)
    {
        try { File.Delete(Path.Combine(RecoveryDirectory, document.DocId + "." + document.Kind + "recovery")); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
