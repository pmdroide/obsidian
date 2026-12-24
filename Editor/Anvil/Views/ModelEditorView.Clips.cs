using System;
using System.Globalization;
using System.Linq;
using Anvil.Controls;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Anvil.Views;

// Animate: the bar above the timeline.
public partial class ModelEditorView
{
    private static readonly double[] Speeds = { 0.25, 0.5, 1, 2 };

    private ToggleButton? _play;
    private TextBlock? _time;

    private void BuildClipPanel()
    {
        if (this.FindControl<WrapPanel>("ClipBar") is not { } bar) return;
        // Not while someone types in it; the next change rebuilds.
        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is TextBox typing && typing.Parent == bar) _viewport.Focus();
        bar.Children.Clear();
        _play = null;
        _time = null;
        if (_model is not { Animate: true } model || model.Document == null) return;

        T Add<T>(T control) where T : Control
        {
            control.Margin = new Thickness(0, 0, 4, 4);
            control.VerticalAlignment = VerticalAlignment.Center;
            bar.Children.Add(control);
            return control;
        }
        Button Icon(string icon, string name, Action click, bool enabled = true)
        {
            var button = Add(Iconed(new Button { IsEnabled = enabled }, icon, name));
            button.Click += (_, _) => Later(click);
            return button;
        }
        ToggleButton Switch(string icon, string name, bool on, Action<bool> changed)
        {
            var button = Add(Iconed(new ToggleButton { IsChecked = on }, icon, name));
            button.IsCheckedChanged += (_, _) => changed(button.IsChecked == true);
            return button;
        }

        var names = model.ClipNames();
        bool any = names.Count > 0;
        var combo = Add(new ComboBox { ItemsSource = names, SelectedItem = model.ClipName, MinWidth = 110, FontSize = 11, IsEnabled = any });
        ToolTip.SetTip(combo, "Clip");
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is string picked) Later(() => model.PickClip(picked));
        };
        Icon("Plus", "New clip", model.NewClip);
        if (model.CanPlayWalk)
        {
            Icon("Activity", "Add an Idle clip (breathing, 3 s)", () => model.AddPresetClip("Idle"));
            Icon("Hand", "Add a Wave clip", () => model.AddPresetClip("Wave"));
            Icon("ArrowUpFromLine", "Add a Jump clip (crouch to landing)", () => model.AddPresetClip("Jump"));
        }
        Icon("Copy", "Duplicate clip", model.DuplicateClip, any);
        Icon("Trash2", "Delete clip", model.DeleteClip, any);
        if (model.CurrentClip is not { } clip) return;

        void Typed(string value, string tip, double width, Action<string> commit)
        {
            var box = Add(new TextBox { Text = value, Width = width, FontSize = 11, MinHeight = 0 });
            ToolTip.SetTip(box, tip);
            bool done = false;
            void Commit()
            {
                if (done || box.Text == value) return;
                done = true;
                Later(() => commit(box.Text?.Trim() ?? ""));
            }
            box.LostFocus += (_, _) => Commit();
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Commit(); };
        }
        Typed(clip.Name, "Rename clip", 100, model.RenameClip);
        Typed(clip.Duration.ToString("0.###", CultureInfo.InvariantCulture), "Length in seconds", 52, text =>
        {
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                model.SetClipField("duration", seconds);
        });
        Switch("Repeat", "Loop", clip.Loop, on => Later(() => model.SetClipField("loop", on)));

        if (clip.File != null) Icon("PencilLine", "Edit keys (turns the clip from the file into keys)", model.EditKeys);
        Icon("SkipBack", "Previous key (,)", () => model.StepKey(-1));
        _play = Switch("Play", "Play / pause (Space)", model.Playing, on => model.Playing = on);
        Icon("SkipForward", "Next key (.)", () => model.StepKey(1));
        var speed = Add(new ComboBox
        {
            ItemsSource = Speeds.Select(s => s.ToString(CultureInfo.InvariantCulture) + "x").ToList(),
            SelectedIndex = Math.Max(0, Array.IndexOf(Speeds, model.Speed)), FontSize = 11, Width = 72,
        });
        ToolTip.SetTip(speed, "Preview speed");
        speed.SelectionChanged += (_, _) => model.Speed = Speeds[Math.Max(0, speed.SelectedIndex)];
        _time = Add(new TextBlock { FontSize = 11, Width = 76 });

        Switch("CircleDot", "Auto key: every change at the playhead is kept", model.AutoKey, on => model.AutoKey = on);
        // The same mark as a key on the timeline.
        Icon("Diamond", "Key (K)", model.KeyNow).Content = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M6,0 L12,6 6,12 0,6 Z"), Fill = ClipTimeline.KeyBrush,
            Width = 16, Height = 16, Stretch = Stretch.None, Margin = new Thickness(2, 2, -2, -2),
        };
        var ease = Add(new ComboBox { ItemsSource = new[] { "smooth", "linear", "hold" }, PlaceholderText = "ease", FontSize = 11, Width = 92 });
        ToolTip.SetTip(ease, "The way from the selected keys to the next ones");
        ease.SelectionChanged += (_, _) =>
        {
            if (ease.SelectedItem is string picked) Later(() => model.SetEase(picked));
        };
        Icon("Clipboard", "Copy keys (Ctrl+C)", model.CopyKeys);
        Icon("ClipboardPaste", "Paste at the playhead (Ctrl+V)", () => model.PasteKeys(false));
        Icon("FlipHorizontal2", "Paste mirrored to the other side (Ctrl+Shift+V)", () => model.PasteKeys(true));
        Icon("Delete", "Delete selected keys (Delete)", model.DeleteKeys);
        var onion = Add(new CheckBox { Content = "Onion skin", IsChecked = model.OnionSkin, FontSize = 11 });
        ToolTip.SetTip(onion, "Faint bones of the previous and next key");
        onion.IsCheckedChanged += (_, _) =>
        {
            model.OnionSkin = onion.IsChecked == true;
            _viewport.InvalidateVisual();
        };
        ShowTime();
    }

    // The playhead moved: no rebuild, only what shows it.
    private void ShowTime()
    {
        if (_model == null) return;
        if (_time != null)
            _time.Text = _model.Playhead.ToString("0.00", CultureInfo.InvariantCulture) + " s" + (_model.HasPending ? " *" : "");
        if (_play != null && _play.IsChecked != _model.Playing) _play.IsChecked = _model.Playing;
        _viewport.InvalidateVisual();
        // The preview poses on the engine's thread: draw the bones again once it has.
        DispatcherTimer.RunOnce(_viewport.InvalidateVisual, TimeSpan.FromMilliseconds(60));
    }
}
