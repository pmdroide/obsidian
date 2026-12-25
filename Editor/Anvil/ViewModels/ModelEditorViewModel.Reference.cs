using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Engine.Recources.ModelGeneration;
using Engine.Renderer.Helper;

namespace Anvil.ViewModels;

/// <summary>Where one reference picture stands, remembered per model and view.</summary>
public sealed class ReferenceSettings
{
    public string Path { get; set; } = "";
    public float Height { get; set; } = 1.75f;
    public float Across { get; set; }
    public float Up { get; set; }
    public float Opacity { get; set; } = 0.5f;
}

public partial class ModelEditorViewModel
{
    private Dictionary<string, Dictionary<string, ReferenceSettings>>? _references;

    /// <summary>Where the reference settings are kept; the pictures stay where they are.</summary>
    public string ReferenceFile { get; set; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Anvil", "ModelEditor", "references.json");

    private Dictionary<string, Dictionary<string, ReferenceSettings>> AllReferences
    {
        get
        {
            if (_references != null) return _references;
            try
            {
                if (File.Exists(ReferenceFile))
                    _references = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, ReferenceSettings>>>(
                        File.ReadAllText(ReferenceFile));
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            return _references ??= new();
        }
    }

    private string ReferenceKey => Document?.FilePath ?? Title;

    /// <summary>"front", "side" or "top", from where the camera is now.</summary>
    public string ReferenceView => ModelPreviewRenderer.ReferenceView(Yaw, Pitch);

    public ReferenceSettings? Reference =>
        AllReferences.TryGetValue(ReferenceKey, out var views) && views.TryGetValue(ReferenceView, out var settings) ? settings : null;

    private IReadOnlyList<ModelReference> References() => !AllReferences.TryGetValue(ReferenceKey, out var views)
        ? Array.Empty<ModelReference>()
        : views.Select(v => new ModelReference(v.Key, v.Value.Path, v.Value.Height, v.Value.Across, v.Value.Up, v.Value.Opacity)).ToArray();

    /// <summary>Puts a picture behind the model for the current view, as tall as the model, and turns the camera to it.</summary>
    public void SetReference(string path)
    {
        string view = ReferenceView;
        if (!AllReferences.TryGetValue(ReferenceKey, out var views)) AllReferences[ReferenceKey] = views = new();
        var settings = views.TryGetValue(view, out var old) ? old : new ReferenceSettings();
        if (old == null && Report?.Bounds is { } bounds)
        {
            float size = view == "top" ? bounds.Size[1] : bounds.Size[2];
            if (size > 0.01f) settings.Height = MathF.Round(size, 2);
        }
        settings.Path = path;
        views[view] = settings;
        ViewFromCommand.Execute(view == "side" ? "Side" : view == "top" ? "Top" : "Front");
        SaveReferences();
    }

    public void RemoveReference()
    {
        if (!AllReferences.TryGetValue(ReferenceKey, out var views) || !views.Remove(ReferenceView)) return;
        SaveReferences();
    }

    /// <summary>After changing <see cref="Reference"/>'s values.</summary>
    public void SaveReferences()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(ReferenceFile)!);
            File.WriteAllText(ReferenceFile, JsonSerializer.Serialize(AllReferences));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        PushOptions();
    }
}
