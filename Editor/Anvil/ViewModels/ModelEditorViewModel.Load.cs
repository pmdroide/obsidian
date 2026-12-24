using System;
using System.IO;
using System.Text.Json.Nodes;
using Anvil.Services;
using Avalonia.Threading;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;

namespace Anvil.ViewModels;

/// <summary>
/// Models from other programs: an .fbx or .obj, or an imported asset, becomes a new ordinary document.
/// </summary>
public partial class ModelEditorViewModel
{
    // Where the converter writes the side files of a new document; every recovery folder is searched.
    private static string NewPaintFolder() =>
        Path.Combine(SpecDocumentStore.RecoveryDirectory, Guid.NewGuid().ToString("N") + PaintFiles.FolderExtension);

    private void LoadModelFile(string path)
    {
        if (_bridge == null) return;
        string name = Path.GetFileName(path);
        Status = "Loading " + name + " (the content build takes a few seconds)...";
        var before = Document;
        _bridge.EnqueueReadModelFile(path, NewPaintFolder(), (model, error) =>
            Dispatcher.UIThread.Post(() => Arrived(name, before, model, error)));
    }

    /// <summary>Turns the imported model that is open, with its rig, into a new document. The asset stays as it is.</summary>
    public void MakeEditable()
    {
        if (_bridge == null || _imported == null || Document is not { } document) return;
        string key = _imported.Key;
        Status = "Making " + key + " editable...";
        _bridge.EnqueueMakeEditable(key, document.Text, NewPaintFolder(), (model, error) =>
            Dispatcher.UIThread.Post(() => Arrived(key, document, model, error)));
    }

    private void Arrived(string name, Engine.Recources.SpecDocuments.SpecDocument? before, ConvertedModel? model, string? error)
    {
        if (model == null)
        {
            Status = "Could not load " + name + ": " + error;
            return;
        }
        var document = SpecDocumentStore.OpenModel(model.Text, Author);
        document.MarkUnsaved();
        // Someone moved on to another model while this one was being read.
        if (Document != before)
        {
            Status = name + " is ready and kept in the open documents. " + model.Summary;
            return;
        }
        Open(document);
        Status = "Loaded " + name + ": " + model.Summary;
    }

    /// <summary>A loaded model can be scaled and turned as a whole.</summary>
    public bool CanTransform => !IsImported && Root is { } root && ModelTransform.Applies(root);

    public void TransformModel(float scale, Vector3 degrees)
    {
        if (Document is not { } document || Root is not { } root || !CanTransform || scale <= 0) return;
        try
        {
            var fields = ModelTransform.Apply(root, scale, degrees, SpecDocumentStore.PaintSaveFolder(document));
            Apply(degrees == Vector3.Zero ? "resize the model" : "turn the model",
                new JsonObject { ["op"] = "document", ["fields"] = fields });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = "Could not write the clips: " + ex.Message;
        }
    }
}
