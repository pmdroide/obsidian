using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.Controls;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Threading;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;

namespace Anvil.Views;

public partial class ModelEditorView : UserControl
{
    private sealed record Field(string Name, string Label, string Kind, string Unit = "m");

    // One table drives the property fields, so a new shape parameter needs a line here and no XAML.
    private static readonly Field[] Fields =
    {
        new("size", "Size", "vector"), new("bevel", "Bevel", "number"), new("radius", "Radius", "number"),
        new("radiusTop", "Top radius", "number"), new("radiusBottom", "Bottom radius", "number"),
        new("height", "Height", "number"), new("tube", "Tube radius", "number"), new("depth", "Depth", "number"),
        new("segments", "Segments", "number", "3-128"), new("rings", "Rings", "number", ""),
        new("sides", "Sides", "number", "3-128"), new("caps", "End caps", "flag", ""),
        new("angle", "Sweep angle", "number", "deg"), new("twist", "Twist", "number", "deg"),
        new("closedPath", "Closed path", "flag", ""), new("hardPoints", "Creased points", "json", ""),
        new("profile", "Profile", "points", ""), new("outline", "Outline", "points", ""),
        new("holes", "Holes", "json", ""), new("path", "Path", "json", "[[x,y,z],...]"),
        new("vertices", "Vertices", "json", ""), new("faces", "Faces", "json", ""), new("uvs", "UVs", "json", ""),
    };

    // Keeps "+" and quotes in formulas readable in the text fields.
    private static readonly System.Text.Json.JsonSerializerOptions Readable = new()
        { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly Dictionary<string, string> ShapeIcons = new()
    {
        ["box"] = "Box", ["plane"] = "SquareDashed", ["cylinder"] = "Cylinder", ["cone"] = "Cone", ["sphere"] = "Globe",
        ["capsule"] = "Pill", ["torus"] = "Torus", ["lathe"] = "Amphora", ["extrude"] = "ArrowUpFromLine", ["sweep"] = "Spline",
    };

    // Buttons show an icon; the name appears on hover (and is what UI Automation reads).
    private static T Iconed<T>(T button, string icon, string name) where T : Button
    {
        button.Content = new LucideIcon { Icon = icon };
        button.Classes.Add("icon");
        ToolTip.SetTip(button, name);
        AutomationProperties.SetName(button, name);
        return button;
    }

    private readonly ModelViewport _viewport;
    private readonly StackPanel _properties;
    private readonly TreeView _tree;
    private readonly DispatcherTimer _jsonTimer;
    private ModelEditorViewModel? _model;
    private bool _syncing;

    public ModelEditorView()
    {
        InitializeComponent();
        WireReference();
        _viewport = this.FindControl<ModelViewport>("Viewport")!;
        _properties = this.FindControl<StackPanel>("Properties")!;
        _tree = this.FindControl<TreeView>("PartTree")!;

        var palette = this.FindControl<WrapPanel>("Palette")!;
        foreach (string shape in ModelSpecParser.Shapes.Where(s => s is not ("mesh" or "imported")))
        {
            var button = Iconed(new Button { Margin = new Thickness(0, 0, 4, 4) }, ShapeIcons.GetValueOrDefault(shape, "Box"), shape);
            button.Click += (_, _) => _model?.AddShapeCommand.Execute(shape);
            palette.Children.Add(button);
        }

        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.S || e.KeyModifiers != KeyModifiers.Control) return;
            OnSave(this, new Avalonia.Interactivity.RoutedEventArgs());
            e.Handled = true;
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        var templates = this.FindControl<ComboBox>("TemplatePicker")!;
        templates.ItemsSource = ModelEditorViewModel.Templates.Select(t => t.Label).ToList();
        templates.SelectionChanged += (_, _) =>
        {
            int index = templates.SelectedIndex;
            if (index < 0) return;
            _model?.NewModelCommand.Execute(ModelEditorViewModel.Templates[index].Key);
            templates.SelectedIndex = -1;
        };

        _tree.SelectionChanged += (_, _) =>
        {
            if (_syncing || _model == null) return;
            var names = _tree.SelectedItems.OfType<ModelPartNode>().Select(n => n.Name).ToList();
            if (names.Count == 0 || names.SequenceEqual(_model.Selection)) return;
            _model.Selection.Clear();
            _model.Selection.AddRange(names);
            _model.PushOptions();
            BuildProperties();
            _viewport.InvalidateVisual();
        };
        _tree.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (_model == null) return;
            if (e.Key == Key.Delete) { _model.DeleteCommand.Execute(null); e.Handled = true; }
            if (e.Key == Key.F2) { FocusName(); e.Handled = true; }
        }, RoutingStrategies.Tunnel);

        this.FindControl<ListBox>("IssueList")!.SelectionChanged += (sender, _) =>
        {
            if (sender is ListBox { SelectedItem: ModelIssueRow { PartName: { } name } } && _model?.FindPart(name) != null)
                _model.Select(name, false);
            else if (sender is ListBox { SelectedItem: ModelIssueRow { PartName: { } bone } } && _model?.RigMode == true &&
                     _model.FindBone(bone) != null)
                _model.SelectBone(bone);
        };
        var history = this.FindControl<ListBox>("HistoryList")!;
        history.DoubleTapped += (_, _) => _model?.RestoreCommand.Execute(history.SelectedItem as SpecRevision);

        // One replace per pause in typing.
        _jsonTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        var json = this.FindControl<TextBox>("JsonBox")!;
        _jsonTimer.Tick += (_, _) => { _jsonTimer.Stop(); _model?.ApplyJson(json.Text ?? ""); };
        json.TextChanged += (_, _) =>
        {
            if (!json.IsKeyboardFocusWithin) return;
            _jsonTimer.Stop();
            _jsonTimer.Start();
        };

        DataContextChanged += (_, _) =>
        {
            if (_model != null)
            {
                _model.Refreshed -= Refresh;
            _model.TimelineChanged -= ShowTime;
                _model.PaintChanged -= Refresh;
                _model.RenameRequested -= FocusName;
            }
            _model = DataContext as ModelEditorViewModel;
            if (_model != null)
            {
                _model.Refreshed += Refresh;
                _model.TimelineChanged += ShowTime;
                _model.PaintChanged += Refresh;
                _model.RenameRequested += FocusName;
            }
        };
    }

    // The first box of the properties is the name.
    private void FocusName() => _properties.Children.OfType<Grid>().SelectMany(g => g.Children).OfType<TextBox>().FirstOrDefault()?.Focus();

    private void Refresh()
    {
        SyncTree();
        BuildLayerPanel();
        BuildRigPanel();
        BuildProperties();
        BuildClipPanel();
        // An undo or an assistant's edit may have changed the clip on the timeline.
        _model?.ShowClip();
        _viewport.InvalidateVisual();
    }

    private void SyncTree()
    {
        if (_model == null) return;
        _syncing = true;
        _tree.SelectedItems.Clear();
        void Walk(IEnumerable<ModelPartNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (_model!.Selection.Contains(node.Name)) _tree.SelectedItems.Add(node);
                Walk(node.Children);
            }
        }
        Walk(_model.Parts);
        _syncing = false;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PROPERTIES
    ////////////////////////////////////////////////////////////////////////////////

    private void BuildProperties()
    {
        // Never pull a box out from under someone typing in it; the next change rebuilds.
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox focused &&
            focused.GetLogicalAncestors().Contains(_properties))
            _viewport.Focus();
        _properties.Children.Clear();
        if (_model?.Document == null || _model.Root is not { } root) return;
        if (_model.PaintMode)
        {
            PaintProperties(root);
            return;
        }

        if (_model.RigMode)
        {
            RigProperties(root);
            return;
        }

        string? selected = _model.Selection.LastOrDefault();
        var part = selected == null ? null : _model.FindPart(selected, root);
        if (part == null) ModelProperties(root);
        else PartProperties(root, part, selected!);
    }

    private void PartProperties(JsonObject root, JsonObject part, string name)
    {
        var model = _model!;
        string shape = SpecDocument.Str(part, "shape") ?? "group";
        Header(shape + " \"" + name + "\"");
        TextRow("Name", "", name, text =>
        {
            if (model.Apply("rename " + name, new JsonObject { ["op"] = "rename", ["id"] = name, ["to"] = text }))
                model.Select(text, false);
        });
        VectorRow(root, "Position", "m", part, "position", 3, 0, v => model.Set(name, "position", v));
        VectorRow(root, "Rotation", "deg", part, "rotation", 3, 0, v => model.Set(name, "rotation", v));
        VectorRow(root, "Scale", "x", part, "scale", 3, 1, v => model.Set(name, "scale", v));

        if (SpecDocument.Field(root, "materials") is JsonObject materials)
            ComboRow("Material", materials.Select(m => m.Key).Prepend("default").ToList(),
                SpecDocument.Str(part, "material") ?? "default", value => model.Set(name, "material", value == "default" ? null : value));
        TextRow("Placed on", "part.face", SpecDocument.Str(part, "on") ?? "", text => model.Set(name, "on", text.Length == 0 ? null : text));

        if (ModelSpecParser.ShapeFields.TryGetValue(shape, out string[]? names))
        {
            Header("Shape");
            foreach (Field field in Fields.Where(f => names.Contains(f.Name)))
            {
                if (field.Kind == "vector")
                    VectorRow(root, field.Label, field.Unit, part, field.Name, shape == "plane" ? 2 : 3, 1,
                        v => model.Set(name, field.Name, v));
                else if (field.Kind == "number")
                    NumberRow(root, field.Label, field.Unit, SpecDocument.Field(part, field.Name), v => model.Set(name, field.Name, v));
                else if (field.Kind == "flag")
                    FlagRow(field.Label, SpecDocument.Field(part, field.Name) is JsonValue b && b.TryGetValue(out bool on) ? on : field.Name == "caps",
                        v => model.Set(name, field.Name, v));
                else if (field.Kind == "points") ProfileRow(root, part, name, shape, field.Name);
                else
                    TextRow(field.Label, field.Unit, SpecDocument.Field(part, field.Name)?.ToJsonString(Readable) ?? "", text =>
                    {
                        try { model.Set(name, field.Name, text.Length == 0 ? null : JsonNode.Parse(text)); }
                        catch (System.Text.Json.JsonException) { model.Status = field.Label + ": not valid JSON"; }
                    });
            }
        }

        if (PartPoints.CanConvert(shape))
        {
            var convert = Iconed(new Button { HorizontalAlignment = HorizontalAlignment.Left }, "Grid3x3", "Convert to mesh");
            convert.Click += (_, _) => model.ConvertToMesh();
            _properties.Children.Add(convert);
        }

        Header("Copies");
        var array = SpecDocument.Field(part, "array") as JsonObject;
        NumberRow(root, "Array count", "", array == null ? null : SpecDocument.Field(array, "count"), v =>
        {
            var next = array?.DeepClone() as JsonObject ?? new JsonObject { ["offset"] = new JsonArray(0.6, 0, 0) };
            next["count"] = v;
            model.Set(name, "array", v == null ? null : next);
        });
        if (array != null)
            VectorRow(root, "Array offset", "m", array, "offset", 3, 0, v =>
            {
                var next = (JsonObject)array.DeepClone();
                next["offset"] = v;
                model.Set(name, "array", next);
            });
        var mirror = (SpecDocument.Field(part, "mirror") as JsonArray)?.Select(m => (string?)m).ToList() ?? new List<string?>();
        foreach (string axis in new[] { "x", "y", "z" })
            FlagRow("Mirror " + axis.ToUpperInvariant(), mirror.Contains(axis), _ => model.MirrorCommand.Execute(axis));
    }

    private void ModelProperties(JsonObject root)
    {
        var model = _model!;
        Header("Model");
        TextRow("Name", "", SpecDocument.Str(root, "name") ?? "", text => model.SetDocument("name", text));
        ComboRow("Pivot", new List<string> { "base", "center", "origin" }, SpecDocument.Str(root, "pivot") ?? "base",
            v => model.SetDocument("pivot", v));
        NumberRow(root, "Smooth angle", "deg", SpecDocument.Field(root, "smoothAngle"), v => model.SetDocument("smoothAngle", v));

        // A loaded model can be made taller or turned as a whole.
        if (model.CanTransform && model.Report is { } report)
        {
            Header("Size and direction");
            double height = report.Bounds.Size[2];
            NumberRow(root, "Height", "m", System.Text.Json.Nodes.JsonValue.Create(Math.Round(height, 3)), value =>
            {
                if (value != null && double.TryParse(value.ToJsonString(), System.Globalization.CultureInfo.InvariantCulture,
                        out double metres) && height > 1e-4 && Math.Abs(metres - height) > 1e-3)
                    model.TransformModel((float)(metres / height), default);
            });
            var turns = new (string Name, float X, float Y, float Z)[]
            {
                ("Y up to Z up", 90, 0, 0), ("X up to Z up", 0, -90, 0), ("Upside down", 180, 0, 0), ("Quarter turn", 0, 0, 90),
            };
            ComboRow("Turn", new[] { "-" }.Concat(turns.Select(t => t.Name)).ToList(), "-", chosen =>
            {
                var turn = turns.FirstOrDefault(t => t.Name == chosen);
                if (turn.Name != null) model.TransformModel(1, new Microsoft.Xna.Framework.Vector3(turn.X, turn.Y, turn.Z));
            });
        }

        if (SpecDocument.Field(root, "params") is JsonObject parameters && parameters.Count > 0)
        {
            Header("Parameters");
            foreach (var (key, node) in parameters.ToList())
                ParameterRow(root, parameters, key, node);
        }

        Header("Materials");
        var materials = SpecDocument.Field(root, "materials") as JsonObject ?? new JsonObject();
        foreach (var (key, node) in materials.ToList())
        {
            if (node is not JsonObject material) continue;
            void Change(string field, JsonNode? value)
            {
                var all = (JsonObject)materials.DeepClone();
                var one = (JsonObject)all[key]!;
                if (value == null) one.Remove(field);
                else one[field] = value;
                model.SetDocument("materials", all);
            }
            _properties.Children.Add(new TextBlock { Text = key, FontWeight = FontWeight.SemiBold, FontSize = 11.5 });
            var picker = new ColorPicker { HorizontalAlignment = HorizontalAlignment.Left };
            picker.Color = Color.TryParse(SpecDocument.Str(material, "color"), out var color) ? color : Colors.Gray;
            var chosen = picker.Color;
            picker.ColorChanged += (_, e) => chosen = e.NewColor;
            // Committed when the picker is left, so a drag over the wheel is one step.
            picker.LostFocus += (_, _) =>
            {
                if (chosen != (Color.TryParse(SpecDocument.Str(material, "color"), out var old) ? old : Colors.Gray))
                    Change("color", $"#{chosen.R:X2}{chosen.G:X2}{chosen.B:X2}");
            };
            Row("Colour", picker);
            TextRow("Hex", "#RRGGBB", SpecDocument.Str(material, "color") ?? "#808080", v => Change("color", v));
            NumberRow(root, "Roughness", "0-1", SpecDocument.Field(material, "roughness"), v => Change("roughness", v));
            NumberRow(root, "Metallic", "0-1", SpecDocument.Field(material, "metallic"), v => Change("metallic", v));
            TextRow(".mat file", "optional", SpecDocument.Str(material, "mat") ?? "", v => Change("mat", v.Length == 0 ? null : v));
        }
        var add = Iconed(new Button(), "SquarePlus", "Add material");
        add.Click += (_, _) =>
        {
            var all = (JsonObject)materials.DeepClone();
            string key = "material";
            for (int n = 2; all.ContainsKey(key); n++) key = "material_" + n;
            all[key] = new JsonObject { ["color"] = "#A0A0A0", ["roughness"] = 0.6 };
            model.SetDocument("materials", all);
        };
        _properties.Children.Add(add);
    }

    private void ParameterRow(JsonObject root, JsonObject parameters, string key, JsonNode? node)
    {
        void Change(JsonNode? value)
        {
            var next = (JsonObject)parameters.DeepClone();
            next[key] = value;
            _model!.SetDocument("params", next);
        }
        NumberRow(root, key, "", node, Change);
        if (node is not JsonValue value || !value.TryGetValue(out double number)) return;

        var slider = new Slider { Minimum = 0, Maximum = Math.Max(Math.Abs(number) * 2, 1), Value = number };
        double start = number;
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != Slider.ValueProperty || _model?.Document == null) return;
            // Live preview while sliding; one history step on release.
            var next = (JsonObject)parameters.DeepClone();
            next[key] = Math.Round(slider.Value, 3);
            var op = new JsonObject { ["op"] = "document", ["fields"] = new JsonObject { ["params"] = next } };
            var result = _model.Document.Apply(_model.Document.Revision, new JsonArray(op), ModelEditorViewModel.Author, "slide", dryRun: true);
            if (result.Text != null) _model.Preview(result.Text);
        };
        slider.AddHandler(PointerReleasedEvent, (_, _) =>
        {
            if (Math.Abs(slider.Value - start) > 1e-6) Change(Math.Round(slider.Value, 3));
        }, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        _properties.Children.Add(slider);
    }

    // Points are drawn with their formulas worked out; a point that is not moved keeps its formula.
    private void ProfileRow(JsonObject root, JsonObject part, string name, string shape, string field)
    {
        var originals = new Dictionary<Point, JsonNode>();
        var shown = new List<Point>();
        foreach (var node in (SpecDocument.Field(part, field) as JsonArray)?.OfType<JsonArray>() ?? Enumerable.Empty<JsonArray>())
        {
            if (node.Count != 2 || Coordinate(root, node[0]) is not { } x || Coordinate(root, node[1]) is not { } y) continue;
            var point = new Point(x, y);
            shown.Add(point);
            originals[point] = node;
        }

        var canvas = new ProfileCanvas
        {
            Caption = field + " (" + (shape == "lathe" ? "radius, height" : "x, y") + ")",
            SnapStep = Math.Min(_model!.SnapStep, 0.05),
        };
        canvas.Show(shown, closed: shape != "lathe");
        canvas.Edited += edited =>
        {
            var list = new JsonArray(edited.Select(p => originals.TryGetValue(p, out var old)
                ? old.DeepClone()
                : new JsonArray(Math.Round(shape == "lathe" ? Math.Max(0, p.X) : p.X, 4), Math.Round(p.Y, 4))).ToArray());
            _model!.Set(name, field, list);
        };
        _properties.Children.Add(canvas);
    }

    private static double? Coordinate(JsonObject root, JsonNode? node) => node is not JsonValue value ? null
        : value.TryGetValue(out double number) ? number
        : value.TryGetValue(out string? formula) ? Evaluate(root, formula!) : null;

    private void Header(string text) => _properties.Children.Add(new TextBlock
        { Text = text, FontWeight = FontWeight.SemiBold, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) });

    private void Row(string label, Control editor, string unit = "")
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("96,*") };
        var caption = new TextBlock { Text = label, FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        if (unit.Length > 0) ToolTip.SetTip(caption, unit);
        grid.Children.Add(caption);
        Grid.SetColumn(editor, 1);
        grid.Children.Add(editor);
        _properties.Children.Add(grid);
    }

    // Commits on Enter or when the box is left, and only when the text changed.
    private static TextBox Box(string text, Action<string> commit)
    {
        var box = new TextBox { Text = text, FontSize = 11, MinWidth = 0, MinHeight = 24, Padding = new Thickness(4, 2) };
        string last = text;
        void Commit()
        {
            string now = box.Text ?? "";
            if (now == last) return;
            last = now;
            // Off the event, since committing rebuilds the panel this box is in.
            Dispatcher.UIThread.Post(() => commit(now.Trim()));
        }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        box.LostFocus += (_, _) => Commit();
        return box;
    }

    private void TextRow(string label, string unit, string value, Action<string> commit)
    {
        var box = Box(value, commit);
        box.PlaceholderText = unit;
        Row(label, box, unit);
    }

    private static string Show(JsonNode? node) => node switch
    {
        null => "",
        JsonValue v when v.TryGetValue(out string? s) => s!,
        _ => node.ToJsonString(Readable),
    };

    // A number (a comma is read as the decimal point) or a formula starting with "=".
    private JsonNode? Parse(string text, string label)
    {
        if (text.Length == 0) return null;
        if (text.StartsWith("=")) return text;
        if (double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            return number;
        _model!.Status = label + ": type a number or a formula starting with =";
        return text;
    }

    private void NumberRow(JsonObject root, string label, string unit, JsonNode? value, Action<JsonNode?> commit)
    {
        var box = Box(Show(value), text => commit(Parse(text, label)));
        if (value is JsonValue v && v.TryGetValue(out string? formula) && Evaluate(root, formula!) is { } result)
            ToolTip.SetTip(box, "= " + result.ToString("0.####", CultureInfo.InvariantCulture));
        box.PlaceholderText = "default";
        Row(label, box, unit);
    }

    private static double? Evaluate(JsonObject root, string formula)
    {
        var values = new Dictionary<string, double>();
        if (SpecDocument.Field(root, "params") is JsonObject parameters)
            foreach (var (key, node) in parameters)
                if (node is JsonValue v)
                {
                    if (v.TryGetValue(out double number)) values[key] = number;
                    else if (v.TryGetValue(out string? nested) && SpecFormula.TryEvaluate(nested!, values, out double computed, out _))
                        values[key] = computed;
                }
        return SpecFormula.TryEvaluate(formula, values, out double result, out _) ? result : null;
    }

    private void VectorRow(JsonObject root, string label, string unit, JsonObject owner, string field, int count,
        double fallback, Action<JsonNode?> commit)
    {
        var values = SpecDocument.Field(owner, field) as JsonArray;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(count == 3 ? "*,*,*" : "*,*") };
        var current = Enumerable.Range(0, count)
            .Select(i => values != null && i < values.Count ? values[i]!.DeepClone() : JsonValue.Create(fallback)!).ToArray();
        for (int i = 0; i < count; i++)
        {
            int axis = i;
            var box = Box(Show(current[i]), text =>
            {
                current[axis] = Parse(text, label) ?? fallback;
                commit(new JsonArray(current.Select(n => n.DeepClone()).ToArray()));
            });
            if (current[i] is JsonValue v && v.TryGetValue(out string? formula) && Evaluate(root, formula!) is { } result)
                ToolTip.SetTip(box, "= " + result.ToString("0.####", CultureInfo.InvariantCulture));
            box.Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0);
            Grid.SetColumn(box, i);
            grid.Children.Add(box);
        }
        Row(label, grid, unit);
    }

    private void FlagRow(string label, bool value, Action<bool> commit)
    {
        var box = new CheckBox { IsChecked = value };
        box.IsCheckedChanged += (_, _) => Dispatcher.UIThread.Post(() => commit(box.IsChecked == true));
        Row(label, box);
    }

    private void ComboRow(string label, List<string> items, string value, Action<string> commit)
    {
        var combo = new ComboBox { ItemsSource = items, SelectedItem = value, HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 11 };
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string chosen && chosen != value) Dispatcher.UIThread.Post(() => commit(chosen));
        };
        Row(label, combo);
    }

    private static readonly FilePickerFileType[] SpecFiles = { new("Model") { Patterns = new[] { "*.omodel" } } };
    private static readonly FilePickerFileType[] LoadFiles =
    {
        new("Models") { Patterns = new[] { "*.omodel", "*.fbx", "*.obj", "*.FBX", "*.OBJ" } },
        new("Obsidian model") { Patterns = new[] { "*.omodel" } },
        new("FBX") { Patterns = new[] { "*.fbx", "*.FBX" } },
        new("OBJ") { Patterns = new[] { "*.obj", "*.OBJ" } },
    };

    // An imported model's document is saved onto the model; a generated one to the file it came from, or a picked one.
    private async void OnSave(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_model is not { Document: { } document } model) return;
        if (model.IsImported)
        {
            model.ImportCommand.Execute(null);
            return;
        }
        if (document.FilePath != null)
        {
            model.SaveTo(document.FilePath);
            return;
        }
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save model", DefaultExtension = "omodel", FileTypeChoices = SpecFiles, ShowOverwritePrompt = true,
            SuggestedFileName = model.Title.ToLowerInvariant().Replace(' ', '_'),
            SuggestedStartLocation = model.SpecsFolder is { } folder ? await storage.TryGetFolderFromPathAsync(folder) : null,
        });
        // Another document may have been opened while the dialog was up.
        if (file?.TryGetLocalPath() is { } path && model.Document == document) model.SaveTo(path);
    }

    private static readonly FilePickerFileType[] FbxFiles = { new("FBX") { Patterns = new[] { "*.fbx" } } };

    /// <summary>Where the last export of this session went.</summary>
    private static string? _exportFolder;

    private async void OnExportFbx(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_model is not { Document: { } document } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export FBX", DefaultExtension = "fbx", FileTypeChoices = FbxFiles, ShowOverwritePrompt = true,
            SuggestedFileName = model.Title.ToLowerInvariant().Replace(' ', '_'),
            SuggestedStartLocation = _exportFolder == null ? null : await storage.TryGetFolderFromPathAsync(_exportFolder),
        });
        // Another document may have been opened while the dialog was up.
        if (file?.TryGetLocalPath() is not { } path || model.Document != document) return;
        _exportFolder = System.IO.Path.GetDirectoryName(path);
        await model.ExportFbx(path);
    }

    private bool _showingReference;

    // The flyout edits the picture of the view the camera is on when it opens.
    private void WireReference()
    {
        var flyout = (Flyout)this.FindControl<Button>("ReferenceButton")!.Flyout!;
        var height = this.FindControl<NumericUpDown>("ReferenceHeight")!;
        var across = this.FindControl<NumericUpDown>("ReferenceAcross")!;
        var up = this.FindControl<NumericUpDown>("ReferenceUp")!;
        var opacity = this.FindControl<Slider>("ReferenceOpacity")!;

        void Show()
        {
            if (_model is not { } model) return;
            _showingReference = true;
            var settings = model.Reference;
            this.FindControl<TextBlock>("ReferenceTitle")!.Text = "Reference, " + model.ReferenceView + " view";
            this.FindControl<TextBlock>("ReferenceName")!.Text = settings == null ? "No picture for this view."
                : System.IO.File.Exists(settings.Path) ? System.IO.Path.GetFileName(settings.Path) : "File not found: " + settings.Path;
            this.FindControl<Grid>("ReferenceValues")!.IsEnabled = settings != null;
            this.FindControl<Button>("ReferenceRemove")!.IsEnabled = settings != null;
            height.Value = (decimal)(settings?.Height ?? 1.75f);
            across.Value = (decimal)(settings?.Across ?? 0);
            up.Value = (decimal)(settings?.Up ?? 0);
            opacity.Value = settings?.Opacity ?? 0.5f;
            _showingReference = false;
        }

        void Change()
        {
            if (_showingReference || _model is not { Reference: { } settings } model) return;
            settings.Height = (float)(height.Value ?? 1.75m);
            settings.Across = (float)(across.Value ?? 0);
            settings.Up = (float)(up.Value ?? 0);
            settings.Opacity = (float)opacity.Value;
            model.SaveReferences();
        }

        flyout.Opened += (_, _) => Show();
        height.ValueChanged += (_, _) => Change();
        across.ValueChanged += (_, _) => Change();
        up.ValueChanged += (_, _) => Change();
        opacity.ValueChanged += (_, _) => Change();
        this.FindControl<Button>("ReferenceRemove")!.Click += (_, _) => { _model?.RemoveReference(); Show(); };
        this.FindControl<Button>("ReferenceLoad")!.Click += async (_, _) =>
        {
            if (_model is not { } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
            flyout.Hide();
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Reference picture for the " + model.ReferenceView + " view",
                FileTypeFilter = new[] { new FilePickerFileType("Pictures") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg" } } },
            });
            if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) model.SetReference(path);
        };
    }

    private async void OnLoad(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_model is not { } model || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Load model", FileTypeFilter = LoadFiles,
            SuggestedStartLocation = model.SpecsFolder is { } folder ? await storage.TryGetFolderFromPathAsync(folder) : null,
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path) model.LoadFrom(path);
    }
}
