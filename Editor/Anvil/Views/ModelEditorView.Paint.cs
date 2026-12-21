using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;

namespace Anvil.Views;

/// <summary>Paint mode's two panels: layers on the left, the brush and the chosen layer on the right.</summary>
public partial class ModelEditorView
{
    private static readonly string[] PlainColors =
    {
        "#1B120C", "#3B2415", "#7E5230", "#C08A52", "#5D626C", "#C3C8CF", "#FFFFFF", "#000000",
        "#A32B22", "#E07B39", "#E3C04E", "#3B6E38", "#2F5D7C", "#6B3FA0",
    };

    private Panel Layers => this.FindControl<StackPanel>("LayerPanel")!;

    private void BuildLayerPanel()
    {
        Layers.Children.Clear();
        if (_model is not { PaintMode: true, Document: not null } model) return;

        var parts = model.PaintableParts();
        if (model.PaintPart == null || !parts.Contains(model.PaintPart)) model.PaintPart = parts.FirstOrDefault();
        var picker = new ComboBox { ItemsSource = parts, SelectedItem = model.PaintPart, HorizontalAlignment = HorizontalAlignment.Stretch };
        picker.SelectionChanged += (_, _) => Later(() =>
        {
            model.PaintPart = picker.SelectedItem as string;
            model.LayerId = null;
            model.RaisePaintChanged();
        });
        Layers.Children.Add(picker);
        if (model.PaintPart == null) return;

        string? material = model.MaterialOf(model.PaintPart);
        var scope = new CheckBox
        {
            Content = material == null ? "Whole material (none)" : "Whole material: " + material,
            IsChecked = model.WholeMaterial && material != null, IsEnabled = material != null, FontSize = 11,
        };
        scope.IsCheckedChanged += (_, _) => Later(() =>
        {
            model.WholeMaterial = scope.IsChecked == true;
            model.LayerId = null;
            model.RaisePaintChanged();
        });
        Layers.Children.Add(scope);

        var add = new ComboBox { PlaceholderText = "Add layer...", HorizontalAlignment = HorizontalAlignment.Stretch };
        var presets = model.PaintData("layers.json");
        add.ItemsSource = presets.Select(p => SpecDocument.Str(p, "name")).ToList();
        add.SelectionChanged += (_, _) => Later(() =>
        {
            if (add.SelectedIndex < 0 || SpecDocument.Field(presets[add.SelectedIndex], "layer") is not JsonObject layer) return;
            var fields = (JsonObject)layer.DeepClone();
            if (model.Texture.Pixel && SpecDocument.Field(presets[add.SelectedIndex], "pixel") is JsonObject changes)
                foreach (var (key, value) in changes) fields[key] = value?.DeepClone();
            model.AddLayer(fields);
        });
        Layers.Children.Add(add);

        var layers = model.Layers();
        // The list reads like a stack: the layer on top comes first.
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            JsonObject layer = layers[i];
            string id = SpecDocument.Str(layer, "id") ?? "?";
            int index = i;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto,Auto") };
            bool hidden = SpecDocument.Field(layer, "hidden") is JsonValue v && v.TryGetValue(out bool h) && h;
            var visible = new CheckBox { IsChecked = !hidden, MinWidth = 0 };
            ToolTip.SetTip(visible, "Shown");
            visible.IsCheckedChanged += (_, _) => Later(() =>
                model.LayerOp("set", id, new JsonObject { ["hidden"] = visible.IsChecked == true ? null : true }));
            var name = new ToggleButton
            {
                Content = new TextBlock { Text = id + "  (" + SpecDocument.Str(layer, "kind") + ")" }, IsChecked = model.LayerId == id, FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            name.Click += (_, _) => Later(() =>
            {
                model.LayerId = id;
                model.RaisePaintChanged();
            });
            Button Small(string text, string tip, Action click)
            {
                var button = new Button { Content = text, FontSize = 10, Padding = new Thickness(5, 2) };
                ToolTip.SetTip(button, tip);
                button.Click += (_, _) => Later(click);
                return button;
            }
            Control[] cells =
            {
                visible, name,
                Small("▲", "Up", () => model.LayerOp("move", id, index: index + 1)),
                Small("▼", "Down", () => model.LayerOp("move", id, index: index - 1)),
                Small("✕", "Delete layer", () => model.LayerOp("remove", id)),
            };
            for (int c = 0; c < cells.Length; c++)
            {
                Grid.SetColumn(cells[c], c);
                row.Children.Add(cells[c]);
            }
            Layers.Children.Add(row);
        }
        if (layers.Count == 0)
            Layers.Children.Add(new TextBlock
            {
                Text = "No layers yet. Add one, or just paint: the first stroke makes a brush layer.",
                FontSize = 11, TextWrapping = TextWrapping.Wrap, Opacity = 0.7,
            });
    }

    // Off the event, since the change rebuilds the panel the control is in.
    private static void Later(Action action) => Dispatcher.UIThread.Post(action);

    private void PaintProperties(JsonObject root)
    {
        var model = _model!;
        var texture = model.Texture;

        Header("Brush");
        var tools = new WrapPanel();
        foreach (var (tool, label, key) in new[]
                 {
                     (PaintTool.Brush, "Brush", "B"), (PaintTool.Eraser, "Eraser", "E"), (PaintTool.Fill, "Fill face", "G"),
                     (PaintTool.Line, "Line", "L"), (PaintTool.Pick, "Pick", "I, or hold Alt"),
                 })
        {
            var button = new ToggleButton { Content = label, IsChecked = model.PaintTool == tool, FontSize = 11, Margin = new Thickness(0, 0, 3, 3) };
            ToolTip.SetTip(button, key);
            button.Click += (_, _) => Later(() =>
            {
                model.PaintTool = tool;
                model.RaisePaintChanged();
            });
            tools.Children.Add(button);
        }
        _properties.Children.Add(tools);

        void Color(string value)
        {
            model.BrushColor = value;
            model.RaisePaintChanged();
        }
        TextRow("Colour", "#RRGGBB", model.BrushColor, Color);
        var swatches = new WrapPanel();
        IEnumerable<string> colors = texture.Pixel && texture.Palette.Count > 0
            ? texture.Palette.Select(c => $"#{c.R:X2}{c.G:X2}{c.B:X2}") : PlainColors;
        foreach (string color in colors)
        {
            if (!Avalonia.Media.Color.TryParse(color, out var parsed)) continue;
            var swatch = new Button
            {
                Width = 20, Height = 20, MinWidth = 0, MinHeight = 0, Margin = new Thickness(0, 0, 3, 3),
                Background = new SolidColorBrush(parsed),
                BorderBrush = color.Equals(model.BrushColor, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Brushes.Black,
                BorderThickness = new Thickness(2),
            };
            ToolTip.SetTip(swatch, color);
            swatch.Click += (_, _) => Later(() => Color(color));
            swatches.Children.Add(swatch);
        }
        _properties.Children.Add(swatches);

        if (texture.Pixel)
            SliderRow("Size (px)", 1, 16, model.BrushPixels, 1, v => model.BrushPixels = v);
        else
        {
            SliderRow("Size (cm)", 0.5, 40, model.BrushCentimetres, 0.5, v => model.BrushCentimetres = v);
            SliderRow("Hardness", 0, 1, model.BrushHardness, 0.05, v => model.BrushHardness = v);
        }
        SliderRow("Opacity", 0.05, 1, model.BrushOpacity, 0.05, v => model.BrushOpacity = v);
        FlagRow("Mirror X", model.BrushMirror, v => model.BrushMirror = v);
        FlagRow("Flat texture", model.FlatTexture, v => model.FlatTexture = v);

        if (model.Layers().FirstOrDefault(l => SpecDocument.Str(l, "id") == model.LayerId) is { } layer)
            LayerProperties(root, layer);

        TextureProperties(root, texture);
    }

    private void SliderRow(string label, double minimum, double maximum, double value, double step, Action<double> set)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,40") };
        var slider = new Slider { Minimum = minimum, Maximum = maximum, Value = value, TickFrequency = step, IsSnapToTickEnabled = true };
        var shown = new TextBlock { Text = value.ToString("0.##"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property != Slider.ValueProperty) return;
            set(slider.Value);
            shown.Text = slider.Value.ToString("0.##");
        };
        Grid.SetColumn(shown, 1);
        grid.Children.Add(slider);
        grid.Children.Add(shown);
        Row(label, grid);
    }

    private void LayerProperties(JsonObject root, JsonObject layer)
    {
        var model = _model!;
        string id = SpecDocument.Str(layer, "id") ?? "";
        if (!Enum.TryParse(SpecDocument.Str(layer, "kind"), true, out PaintKind kind)) return;
        Header("Layer \"" + id + "\"");

        void Set(string field, JsonNode? value)
        {
            if (model.LayerOp("set", id, new JsonObject { [field] = value }) && field == "id")
                model.LayerId = value?.GetValue<string>();
        }
        ComboRow("Face", PaintLayer.Faces.ToList(), SpecDocument.Str(layer, "face") ?? "all",
            v => Set("face", v == "all" ? null : v));
        NumberRow(root, "Opacity", "0-1", SpecDocument.Field(layer, "opacity"), v => Set("opacity", v));

        // A brush layer's files are written by painting, not by typing.
        foreach (string field in PaintLayer.KindFields[kind].Where(f => f != "files")
                     .Concat(new[] { "rect", "roughness", "metallic" }))
        {
            JsonNode? value = SpecDocument.Field(layer, field);
            string text = value == null ? "" : value is JsonValue s && s.TryGetValue(out string? plain)
                ? plain : value.ToJsonString(Readable);
            TextRow(field, "", text, typed =>
            {
                JsonNode? next = null;
                try
                {
                    if (typed.Length > 0)
                        next = typed.StartsWith('[') || typed.StartsWith('{') ? JsonNode.Parse(typed)
                            : double.TryParse(typed.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                                System.Globalization.CultureInfo.InvariantCulture, out double number) ? number : typed;
                }
                catch (System.Text.Json.JsonException)
                {
                    model.Status = field + ": not valid JSON";
                    return;
                }
                Set(field, next);
            });
        }
    }

    private void TextureProperties(JsonObject root, TextureSpec texture)
    {
        var model = _model!;
        var current = SpecDocument.Field(root, "texture") as JsonObject;
        void Set(string field, JsonNode? value)
        {
            var next = current?.DeepClone() as JsonObject ?? new JsonObject();
            if (value == null) next.Remove(field);
            else next[field] = value;
            model.SetDocument("texture", next);
        }

        Header("Texture");
        ComboRow("Style", new List<string> { "default", "pixel" }, texture.Pixel ? "pixel" : "default", style =>
        {
            var next = current?.DeepClone() as JsonObject ?? new JsonObject();
            next["style"] = style;
            // The two styles count density very differently.
            next.Remove("density");
            model.SetDocument("texture", next);
        });
        NumberRow(root, "Density", "pixels per metre", current == null ? null : SpecDocument.Field(current, "density"),
            v => Set("density", v));
        if (!texture.Pixel) return;
        NumberRow(root, "Dither", "0-1", current == null ? null : SpecDocument.Field(current, "dither"), v => Set("dither", v));
        var palettes = model.PaintData("palettes.json");
        var combo = new ComboBox
        {
            PlaceholderText = texture.Palette.Count == 0 ? "none" : texture.Palette.Count + " colours",
            ItemsSource = palettes.Select(p => SpecDocument.Str(p, "name")).ToList(),
            HorizontalAlignment = HorizontalAlignment.Stretch, FontSize = 11,
        };
        combo.SelectionChanged += (_, _) => Later(() =>
        {
            if (combo.SelectedIndex >= 0) Set("palette", SpecDocument.Field(palettes[combo.SelectedIndex], "colors")?.DeepClone());
        });
        Row("Palette", combo);
    }
}
