using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Engine.Recources.ModelGeneration;

namespace Anvil.ViewModels;

public partial class ModelEditorViewModel
{
    /// <summary>The selected part's points show as dots on the model, to drag, add and delete.</summary>
    [ObservableProperty] private bool _pointMode;

    // A redraw, so the dots come and go at once.
    partial void OnPointModeChanged(bool value) => PushOptions();

    /// <summary>Makes the selected shape an editable mesh and shows its dots; one undo brings the shape back.</summary>
    public void ConvertToMesh()
    {
        if (Selection.LastOrDefault() is not { } name || Report == null || !Report.Places.TryGetValue(name, out var place)) return;
        var fields = PartPoints.ToMesh(place.Part, out string error);
        if (fields == null)
        {
            JsonError = "Not converted: " + error;
            return;
        }
        bool painted = place.Part.Paint is { Count: > 0 };
        if (!Apply("convert " + name + " to a mesh",
                new System.Text.Json.Nodes.JsonObject { ["op"] = "set", ["id"] = name, ["fields"] = fields })) return;
        PointMode = true;
        if (painted) JsonError = "Converted. The part's paint layers belonged to the old faces and were removed (Undo restores them).";
    }
}
