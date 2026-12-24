using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Anvil.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;

namespace Anvil.ViewModels;

/// <summary>Saving a model document to a .omodel file, loading one, and the "*" for work that is not saved.</summary>
public partial class ModelEditorViewModel
{
    /// <summary>The open document has changes that are neither in a file nor imported.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DocumentLabel))]
    private bool _unsaved;

    public string DocumentLabel => Unsaved ? Title + " *" : Title;

    partial void OnTitleChanged(string value) => OnPropertyChanged(nameof(DocumentLabel));

    /// <summary>Where the file dialogs start.</summary>
    public string? SpecsFolder => _bridge == null ? null : Path.Combine(_bridge.ContentSourceRoot, "ModelSpecs");

    private void ShowUnsaved() => Unsaved = Document?.IsDirty == true;

    /// <summary>Importing keeps the work of a document that has no file; one with a file stays unsaved until it is written.</summary>
    private void Stored(SpecDocument document)
    {
        SpecDocumentStore.MarkStored(document);
        if (document.FilePath == null) document.MarkSaved();
        ShowUnsaved();
    }

    public void SaveTo(string path)
    {
        if (_bridge == null || Document is not { } document || IsImported) return;
        try
        {
            // Brush layers are pictures beside the spec; the ones it uses move with it.
            var folders = SpecDocumentStore.PaintFolders(document, _bridge.ContentSourceRoot);
            string target = PaintFiles.FolderOf(path);
            foreach (string name in MeshFiles.Referenced.Matches(document.Text).Select(m => m.Value).Distinct())
            {
                string to = Path.Combine(target, name);
                if (File.Exists(to) || PaintFiles.Find(name, folders) is not { } from) continue;
                Directory.CreateDirectory(target);
                File.Copy(from, to);
            }
            document.Save(path);
            ShowUnsaved();
            Status = "Saved " + Path.GetFileName(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Could not save: " + ex.Message;
        }
    }

    public void LoadFrom(string path)
    {
        path = Path.GetFullPath(path);
        string extension = Path.GetExtension(path).ToLowerInvariant();
        if (extension is ".fbx" or ".obj")
        {
            LoadModelFile(path);
            return;
        }
        // A file that is open with unsaved changes comes back as it is in the editor, not as on disk.
        var open = SpecDocumentStore.All.FirstOrDefault(d => d.IsDirty && string.Equals(d.FilePath, path, StringComparison.OrdinalIgnoreCase));
        try
        {
            if (open == null)
            {
                string text = File.ReadAllText(path);
                SpecDocument.Parse(text);
                if (RigFile.IsRigFile(text))
                {
                    Status = "A rig belongs to its imported model: open that model from Assets.";
                    return;
                }
                open = SpecDocumentStore.OpenModel(text, Author, path);
            }
            Open(open);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Status = "Could not load " + Path.GetFileName(path) + ": " + ex.Message;
        }
    }
}
