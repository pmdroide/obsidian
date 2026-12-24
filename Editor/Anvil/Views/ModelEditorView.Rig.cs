using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.Controls;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Engine.Recources.SpecDocuments;

namespace Anvil.Views;

/// <summary>Rig mode's two panels: the bone tree on the left; the bone, part or rig settings on the right.</summary>
public partial class ModelEditorView
{
    private static readonly (string Preset, string Icon, string Help)[] Presets =
    {
        ("humanoid", "PersonStanding", "Humanoid: stand the figure in a T-pose, facing the front view"),
        ("quadruped", "Dog", "Four legs: the animal faces the front view"),
        ("chain", "Link2", "Single chain: a row of bones along the longest side, for tails, ropes and plants"),
        ("single", "Bone", "Single bone: one bone for everything, to build up from"),
    };

    private void BuildRigPanel()
    {
        var panel = this.FindControl<StackPanel>("RigPanel")!;
        panel.Children.Clear();
        if (_model is not { RigMode: true, Document: not null } model) return;

        List<JsonObject> bones = model.BoneItems();
        if (bones.Count == 0)
        {
            panel.Children.Add(new TextBlock { Text = "Add a skeleton", FontWeight = FontWeight.SemiBold, FontSize = 12 });
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var (preset, icon, help) in Presets)
            {
                var button = Iconed(new Button { Margin = new Thickness(0, 0, 4, 4) }, icon, help);
                button.Click += (_, _) => Later(() => model.ApplyPreset(preset));
                row.Children.Add(button);
            }
            panel.Children.Add(row);
            MeshList(panel);
            return;
        }

        var done = new HashSet<string>();
        // "open" says for each level above whether more bones follow there, so its line runs on.
        void Add(string? parent, List<bool> open)
        {
            var children = bones.Where(b => SpecDocument.Str(b, "parent") == parent).ToList();
            for (int i = 0; i < children.Count; i++)
            {
                string name = SpecDocument.Str(children[i], "name") ?? "?";
                if (!done.Add(name)) continue;
                bool last = i == children.Count - 1;
                var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 20 };
                if (parent != null)
                {
                    foreach (bool runs in open) row.Children.Add(Guide(vertical: runs, stopsHalfway: false, branch: false));
                    row.Children.Add(Guide(vertical: true, stopsHalfway: last, branch: true));
                }
                var button = new ToggleButton
                {
                    // The shared prefix says nothing in the list.
                    Content = new TextBlock { Text = name.Substring(name.IndexOf(':') + 1) },
                    IsChecked = model.SelectedBone == name, FontSize = 11, Padding = new Thickness(4, 1), MinHeight = 0,
                    Background = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center,
                };
                ToolTip.SetTip(button, name);
                button.Click += (_, _) => Later(() =>
                {
                    model.SelectBone(name);
                    // So that the bone's keys (P, K, E, Delete) work straight away.
                    _viewport.Focus();
                });
                row.Children.Add(button);
                panel.Children.Add(row);
                Add(name, parent == null ? open : new List<bool>(open) { !last });
            }
        }
        panel.Spacing = 0;
        Add(null, new List<bool>());
        MeshList(panel);
    }

    // An imported model has no part list: its meshes are picked here, to say which bones move them.
    private void MeshList(StackPanel panel)
    {
        var model = _model!;
        if (!model.IsImported || model.HasOwnSkeleton) return;
        panel.Children.Add(new TextBlock { Text = "Meshes", FontWeight = FontWeight.SemiBold, FontSize = 12, Margin = new Thickness(0, 10, 0, 2) });
        foreach (string mesh in model.MeshNames)
        {
            var button = new ToggleButton
            {
                Content = new TextBlock { Text = mesh }, IsChecked = model.Selection.Contains(mesh), FontSize = 11,
                Padding = new Thickness(4, 1), MinHeight = 0, Background = Brushes.Transparent,
            };
            button.Click += (_, _) => Later(() => model.Select(mesh, false));
            panel.Children.Add(button);
        }
    }

    private void SizeProperties(JsonObject root)
    {
        var model = _model!;
        Header("Size and direction");
        ComboRow("Up", ViewModels.ModelEditorViewModel.UpAxes.Select(a => a.Name).ToList(), model.UpAxis, model.SetUpAxis);
        float height = model.ImportedHeight;
        NumberRow(root, "Height", "m", System.Text.Json.Nodes.JsonValue.Create(Math.Round(height, 3)), value =>
        {
            if (value != null && double.TryParse(value.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture, out double metres))
                model.SetImportedHeight(metres);
        });
        if (height > 10) _properties.Children.Add(Note("This model is very tall. Set the height it should have, in metres."));
    }

    private static Control Guide(bool vertical, bool stopsHalfway, bool branch)
    {
        var cell = new Canvas { Width = 14, Height = 20 };
        var brush = new SolidColorBrush(Color.FromRgb(105, 105, 115));
        void Line(double x, double y, double width, double height)
        {
            var line = new Border { Width = width, Height = height, Background = brush };
            Canvas.SetLeft(line, x);
            Canvas.SetTop(line, y);
            cell.Children.Add(line);
        }
        if (vertical) Line(6, 0, 1, stopsHalfway ? 10 : 20);
        if (branch) Line(6, 10, 8, 1);
        return cell;
    }

    private void RigProperties(JsonObject root)
    {
        var model = _model!;
        if (model.IsImported)
        {
            var editable = Iconed(new Button(), "PencilRuler", "Make editable: a copy as a model that can be changed");
            editable.Click += (_, _) => Later(model.MakeEditable);
            _properties.Children.Add(editable);
        }
        if (model.IsImported && !model.HasOwnSkeleton) SizeProperties(root);
        if (model.BoneItems().Count == 0)
        {
            Header("Rig");
            _properties.Children.Add(Note("No skeleton yet. Pick one on the left."));
            return;
        }

        if (model.SelectedBone is { } boneName && model.FindBone(boneName) is { } bone) BoneProperties(root, bone, boneName);
        else if (model.Selection.LastOrDefault() is { } partName && (model.FindPart(partName, root) ??
                     (model.MeshNames.Contains(partName) ? new JsonObject { ["name"] = partName } : null)) is { } part)
            BindingProperties(root, part, partName);
        else if (model.HasOwnSkeleton)
        {
            Header("Skeleton");
            _properties.Children.Add(Note($"{model.BoneItems().Count} bones from the file. They are locked; pose and animate them."));
        }
        else SkeletonProperties(root);

        Header("View");
        FlagRow("Show weights", model.ShowWeights, v => model.ShowWeights = v);
        if (model.ShowWeights)
            _properties.Children.Add(Note(model.SelectedBone == null
                ? "One colour per strongest bone. Select a bone to see its weights."
                : "Red follows the bone fully, green half, blue not at all."));
        if (model.Animate) Buttons(("RotateCcw", "Key this bone at rest", model.ResetKeyedBone));
        else if (model.TestPose)
        {
            Buttons(("RotateCcw", "Reset bone", model.ResetBone), ("ListRestart", "Reset all bones", model.ResetPose));
            var walk = Iconed(new ToggleButton { IsChecked = model.PlayingWalk, IsEnabled = model.CanPlayWalk }, "Footprints",
                "Play walk (needs a humanoid rig with mixamorig: bone names)");
            walk.Click += (_, _) => Later(() => model.PlayingWalk = walk.IsChecked == true);
            _properties.Children.Add(walk);
        }
    }

    private void BoneProperties(JsonObject root, JsonObject bone, string name)
    {
        var model = _model!;
        Header("Bone \"" + name + "\"");
        TextRow("Name", "", name, model.RenameBone);
        _properties.Children.Add(Note("Parent: " + (SpecDocument.Str(bone, "parent") ?? "none (root)")));
        if (!model.IsEditBones && model.LimbOf(name) != null)
        {
            var pin = Iconed(new ToggleButton { IsChecked = model.Pins.ContainsKey(name) }, "Pin",
                "Pin here: it stays put while the body moves (P)");
            pin.Click += (_, _) => Later(model.TogglePin);
            _properties.Children.Add(pin);
            _properties.Children.Add(Note("Move (W) drags it and the bones above follow; the purple knob points the elbow or knee. E turns it."));
            return;
        }
        if (model.Animate)
        {
            _properties.Children.Add(Note(SpecDocument.Str(bone, "parent") == null
                ? "Drag a ring to turn the bone, or the Move handles to move the whole body."
                : "Drag a ring to turn the bone at the playhead."));
            return;
        }
        if (model.TestPose)
        {
            _properties.Children.Add(Note("Drag a ring to turn the bone. The pose is only for looking."));
            return;
        }
        VectorRow(root, "Position", "m", bone, "position", 3, 0, v => model.Apply("move " + name,
            new JsonObject { ["op"] = "bone", ["action"] = "set", ["id"] = name, ["fields"] = new JsonObject { ["position"] = v } }));
        Buttons(("Plus", "Add child bone (E)", model.AddChildBone), ("FlipHorizontal2", "Mirror to the other side", model.MirrorBone),
            ("Trash2", "Delete bone (Delete)", model.RemoveBone));
        FlagRow("Symmetry", model.Symmetry, v => model.Symmetry = v);
    }

    private void BindingProperties(JsonObject root, JsonObject part, string name)
    {
        var model = _model!;
        Header("Part \"" + name + "\"");
        var bones = model.BoneItems().Select(b => SpecDocument.Str(b, "name") ?? "").ToList();
        var follows = (SpecDocument.Field(part, "bones") as JsonArray)?.Select(n => (string?)n ?? "").ToList() ?? new List<string>();
        string mode = follows.Count == 0 ? "Automatic" : follows.Count == 1 ? "One bone" : "These bones";
        if (_pickingBones == name) mode = "These bones";
        ComboRow("Follows", new List<string> { "Automatic", "One bone", "These bones" }, mode, chosen =>
        {
            _pickingBones = chosen == "These bones" ? name : null;
            if (chosen == "Automatic") model.SetPartBones(name, null);
            else if (chosen == "One bone") model.SetPartBones(name, new[] { follows.FirstOrDefault() ?? bones[0] });
            else Refresh();
        });
        if (SpecDocument.Str(part, "shape") == "imported")
        {
            var weights = Iconed(new Button { IsEnabled = SpecDocument.Field(part, "skin") == null }, "Weight", "Use the file's weights");
            weights.Click += (_, _) => Later(() => model.UseFileWeights(name));
            _properties.Children.Add(weights);
        }
        if (mode == "One bone")
            ComboRow("Bone", bones, follows[0], chosen => model.SetPartBones(name, new[] { chosen }));
        else if (mode == "These bones")
            foreach (string bone in bones)
            {
                var box = new CheckBox { Content = bone, IsChecked = follows.Contains(bone), FontSize = 10.5, MinHeight = 0 };
                box.IsCheckedChanged += (_, _) => Later(() =>
                {
                    var next = follows.Where(b => b != bone).ToList();
                    if (box.IsChecked == true) next.Add(bone);
                    model.SetPartBones(name, next);
                });
                _properties.Children.Add(box);
            }
        NumberRow(root, "Loops", "extra cuts across the part, so it can bend", SpecDocument.Field(part, "loops"),
            v => model.Set(name, "loops", v));
    }

    // The part whose "These bones" list is open before it has any.
    private string? _pickingBones;

    private void SkeletonProperties(JsonObject root)
    {
        var model = _model!;
        Header("Rig");
        _properties.Children.Add(Note(model.BoneItems().Count + " bones. Click a joint to edit it, or a part to say what it follows."));
        double falloff = model.Rig is { } rig && SpecDocument.Field(rig, "falloff") is JsonValue v && v.TryGetValue(out double f) ? f : 4;
        var slider = new Slider { Minimum = 1, Maximum = 12, Value = falloff, TickFrequency = 0.5, IsSnapToTickEnabled = true };
        ToolTip.SetTip(slider, "Soft (left) to tight (right)");
        // One step in the history per drag.
        slider.AddHandler(PointerReleasedEvent, (_, _) => Later(() =>
        {
            if (Math.Abs(slider.Value - falloff) > 1e-6) model.SetFalloff(slider.Value);
        }), Avalonia.Interactivity.RoutingStrategies.Tunnel | Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        Row("Joint softness", slider, "soft to tight");

        // Asks first: the icon and name change, and the second click removes.
        var remove = Iconed(new Button(), "Trash2", "Remove rig");
        bool asked = false;
        void Ask(bool value)
        {
            asked = value;
            string name = value ? "Click again to remove the rig" : "Remove rig";
            ((LucideIcon)remove.Content!).Foreground = value ? Brushes.OrangeRed : Brushes.Gainsboro;
            ToolTip.SetTip(remove, name);
            ToolTip.SetIsOpen(remove, value);
            Avalonia.Automation.AutomationProperties.SetName(remove, name);
        }
        remove.Click += (_, _) =>
        {
            if (asked) Later(model.RemoveRig);
            else Ask(true);
        };
        remove.LostFocus += (_, _) => Ask(false);
        _properties.Children.Add(remove);
    }

    private static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };

    private void Buttons(params (string Icon, string Name, Action Click)[] buttons)
    {
        var row = new WrapPanel();
        foreach (var (icon, name, click) in buttons)
        {
            var button = Iconed(new Button { Margin = new Thickness(0, 0, 4, 4) }, icon, name);
            button.Click += (_, _) => Later(click);
            row.Children.Add(button);
        }
        _properties.Children.Add(row);
    }
}
