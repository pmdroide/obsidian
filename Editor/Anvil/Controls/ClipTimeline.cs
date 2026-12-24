using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Engine.Recources.SpecDocuments;

namespace Anvil.Controls;

/// <summary>
/// The timeline of Animate in the Model Editor: a seconds ruler, a summary row, then a row for the root and for each
/// bone that has keys (and the selected one). Click or drag the ruler to scrub; drag diamonds to retime them (snaps to
/// 0.05 s, 0.1 s with Shift); drag across empty rows to box select; drag the end handle to change the length.
/// </summary>
public class ClipTimeline : Control
{
    private const double LabelWidth = 110;
    private const double RulerHeight = 20;
    private const double RowHeight = 17;

    private static readonly IBrush Background = new SolidColorBrush(Color.Parse("#1A1A1A"));
    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.Parse("#232323"));
    private static readonly IBrush LabelBrush = new SolidColorBrush(Color.Parse("#8A8A8A"));
    private static readonly IBrush ChosenBrush = new SolidColorBrush(Color.Parse("#F2B84B"));
    internal static readonly IBrush KeyBrush = new SolidColorBrush(Color.Parse("#4ED18A"));
    private static readonly IBrush EndBrush = new SolidColorBrush(Color.Parse("#5A5A5A"));
    private static readonly IBrush PlayheadBrush = new SolidColorBrush(Color.Parse("#E06C5A"));
    private static readonly IBrush BoxBrush = new SolidColorBrush(Colors.White, 0.12);
    private static readonly IPen TickPen = new Pen(new SolidColorBrush(Color.Parse("#333333")), 1);
    private static readonly IPen PlayheadPen = new Pen(PlayheadBrush, 1.5);
    private static readonly IPen SelectedPen = new Pen(Brushes.White, 1.5);
    private static readonly Typeface Face = new(FontFamily.Default);

    private enum DragMode { None, Scrub, Keys, Box, End }

    private ModelEditorViewModel? _vm;
    private DragMode _mode;
    private Point _from, _at;
    private double _keyFrom, _moved;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Stopwatch _clock = new();

    public ClipTimeline()
    {
        ClipToBounds = true;
        Focusable = true;
        _timer.Tick += (_, _) =>
        {
            double elapsed = _clock.Elapsed.TotalSeconds;
            _clock.Restart();
            _vm?.Tick(elapsed);
            if (_vm is not { Playing: true }) _timer.Stop();
        };
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_vm != null) _vm.TimelineChanged -= Changed;
        _vm = DataContext as ModelEditorViewModel;
        if (_vm != null) _vm.TimelineChanged += Changed;
        Changed();
    }

    private void Changed()
    {
        if (_vm is { Playing: true } && !_timer.IsEnabled)
        {
            _clock.Restart();
            _timer.Start();
        }
        Height = RulerHeight + RowHeight * Math.Max(1, Rows().Count) + 4;
        InvalidateVisual();
    }

    private double Duration => Math.Max(0.01, _vm?.CurrentClip?.Duration ?? 1);
    private double TrackWidth => Math.Max(1, Bounds.Width - LabelWidth - 22);
    private double X(double time) => LabelWidth + time / Duration * TrackWidth;
    private double TimeAt(double x) => Math.Clamp((x - LabelWidth) / TrackWidth * Duration, 0, Duration);
    private static double RowY(int row) => RulerHeight + row * RowHeight;

    // A row: its label, its bone (null = the summary of all) and its keys.
    private List<(string Label, string? Bone, List<ClipEntry> Keys)> Rows()
    {
        var rows = new List<(string, string?, List<ClipEntry>)>();
        if (_vm?.CurrentClip == null) return rows;
        var entries = _vm.ClipEntries();
        // A clip from a file has no keys until "Edit keys" makes them.
        if (_vm.CurrentClip.File != null) return rows;
        rows.Add(("All", null, entries));
        bool rootChosen = _vm.SelectedBone != null && _vm.FindBone(_vm.SelectedBone) is { } chosen &&
                          SpecDocument.Str(chosen, "parent") == null;
        var root = entries.Where(e => e.Bone == ModelEditorViewModel.RootRow).ToList();
        if (root.Count > 0 || rootChosen) rows.Add(("Root", ModelEditorViewModel.RootRow, root));
        foreach (string name in _vm.BoneItems().Select(b => SpecDocument.Str(b, "name") ?? ""))
        {
            var own = entries.Where(e => e.Bone == name).ToList();
            if (own.Count > 0 || name == _vm.SelectedBone) rows.Add((name.Substring(name.IndexOf(':') + 1), name, own));
        }
        return rows;
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Background, bounds);
        if (_vm?.CurrentClip is not { } clip)
        {
            DrawText(context, "New clip (+) to start animating", new Point(8, 4), LabelBrush, 11);
            return;
        }

        double step = new[] { 0.1, 0.25, 0.5, 1, 2, 5, 10 }.FirstOrDefault(s => TrackWidth / (Duration / s) >= 60, 30);
        for (double t = 0; t <= Duration + 1e-6; t += step)
        {
            context.DrawLine(TickPen, new Point(X(t), RulerHeight - 6), new Point(X(t), bounds.Height));
            DrawText(context, t.ToString(step < 1 ? "0.0#" : "0", CultureInfo.InvariantCulture) + "s", new Point(X(t) + 3, 2), LabelBrush, 10);
        }

        var rows = Rows();
        for (int row = 0; row < rows.Count; row++)
        {
            var (label, bone, keys) = rows[row];
            double y = RowY(row), middle = y + RowHeight / 2;
            context.FillRectangle(TrackBrush, new Rect(LabelWidth, y + 1, TrackWidth, RowHeight - 2));
            DrawText(context, label, new Point(8, y + 1), bone != null && bone == _vm.SelectedBone ? ChosenBrush : LabelBrush, 11);
            foreach (var group in keys.GroupBy(k => k.Time))
            {
                bool selected = group.Any(_vm.SelectedKeys.Contains);
                double x = X(group.Key + (_mode == DragMode.Keys && selected ? _moved : 0));
                var diamond = new StreamGeometry();
                using (var g = diamond.Open())
                {
                    g.BeginFigure(new Point(x, middle - 5.5), true);
                    g.LineTo(new Point(x + 5.5, middle));
                    g.LineTo(new Point(x, middle + 5.5));
                    g.LineTo(new Point(x - 5.5, middle));
                    g.EndFigure(true);
                }
                context.DrawGeometry(bone == null ? EndBrush : KeyBrush, selected ? SelectedPen : null, diamond);
            }
        }

        if (clip.File != null)
        {
            context.FillRectangle(TrackBrush, new Rect(LabelWidth, RulerHeight + 1, TrackWidth, RowHeight - 2));
            context.FillRectangle(EndBrush, new Rect(LabelWidth, RulerHeight + 5, TrackWidth, RowHeight - 10), 3);
            DrawText(context, "From file", new Point(8, RulerHeight + 1), LabelBrush, 11);
        }

        context.FillRectangle(EndBrush, new Rect(X(Duration) + 6, RulerHeight, 5, bounds.Height - RulerHeight), 2);
        if (_mode == DragMode.End)
            context.DrawLine(SelectedPen, new Point(_at.X, 0), new Point(_at.X, bounds.Height));
        if (_mode == DragMode.Box) context.FillRectangle(BoxBrush, new Rect(_from, _at));
        double px = X(_vm.Playhead);
        context.DrawLine(PlayheadPen, new Point(px, 0), new Point(px, bounds.Height));
    }

    // The keys under a point: one row's, or in the summary row everything at that time.
    private List<ClipEntry> KeysAt(Point at)
    {
        var rows = Rows();
        int row = (int)((at.Y - RulerHeight) / RowHeight);
        if (at.Y < RulerHeight || row < 0 || row >= rows.Count) return new List<ClipEntry>();
        var near = rows[row].Keys.Where(k => Math.Abs(X(k.Time) - at.X) <= 6).OrderBy(k => Math.Abs(X(k.Time) - at.X)).ToList();
        return near.Count == 0 ? near : near.Where(k => k.Time == near[0].Time).ToList();
    }

    // Scrubbing catches on the ends and on keys.
    private double SnapTime(double x)
    {
        var near = _vm!.ClipEntries().Select(k => k.Time).Append(0).Append(Duration)
            .Where(t => Math.Abs(X(t) - x) <= 5).OrderBy(t => Math.Abs(X(t) - x)).Cast<double?>().FirstOrDefault();
        return near ?? Math.Round(TimeAt(x), 2);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_vm?.CurrentClip == null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        _vm.Playing = false;
        _from = _at = e.GetPosition(this);
        _moved = 0;
        bool toggle = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        if (_from.Y < RulerHeight)
        {
            _mode = DragMode.Scrub;
            _vm.Scrub(SnapTime(_from.X));
        }
        else if (KeysAt(_from) is { Count: > 0 } hit)
        {
            _mode = DragMode.Keys;
            _keyFrom = hit[0].Time;
            if (toggle && hit.All(_vm.SelectedKeys.Contains))
            {
                _vm.SelectedKeys.ExceptWith(hit);
                _mode = DragMode.None;
            }
            else if (!hit.All(_vm.SelectedKeys.Contains)) _vm.SelectKeys(hit, toggle);
            var rows = Rows();
            int row = (int)((_from.Y - RulerHeight) / RowHeight);
            if (row < rows.Count && rows[row].Bone is { Length: > 0 } bone && _vm.SelectedBone != bone) _vm.SelectBone(bone);
        }
        else _mode = Math.Abs(_from.X - X(Duration) - 8) < 6 ? DragMode.End : DragMode.Box;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_vm == null || _mode == DragMode.None) return;
        _at = e.GetPosition(this);
        if (_mode == DragMode.Scrub) _vm.Scrub(SnapTime(_at.X));
        else if (_mode == DragMode.Keys && Math.Abs(_at.X - _from.X) > 3)
        {
            double snap = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : 0.05;
            double to = Math.Round((_keyFrom + (_at.X - _from.X) / TrackWidth * Duration) / snap) * snap;
            _moved = to - _keyFrom;
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        var mode = _mode;
        _mode = DragMode.None;
        if (_vm == null) return;
        _at = e.GetPosition(this);
        if (mode == DragMode.Keys && _moved != 0) _vm.MoveKeys(_moved);
        else if (mode == DragMode.End)
        {
            double to = Math.Round(Math.Max(0, (_at.X - LabelWidth) / TrackWidth * Duration) / 0.05) * 0.05;
            // A clip never gets shorter than its last key.
            double last = _vm.ClipEntries().Select(k => k.Time).DefaultIfEmpty(0).Max();
            _vm.SetClipField("duration", Math.Round(Math.Clamp(to, Math.Max(0.05, last), 60), 3));
        }
        else if (mode == DragMode.Box)
        {
            bool add = e.KeyModifiers.HasFlag(KeyModifiers.Control);
            if (Math.Abs(_at.X - _from.X) < 4 && Math.Abs(_at.Y - _from.Y) < 4)
            {
                _vm.SelectKeys(Array.Empty<ClipEntry>(), add);
                _vm.Scrub(SnapTime(_at.X));
            }
            else
            {
                var box = new Rect(new Point(Math.Min(_from.X, _at.X), Math.Min(_from.Y, _at.Y)),
                    new Point(Math.Max(_from.X, _at.X), Math.Max(_from.Y, _at.Y)));
                _vm.SelectKeys(Rows().SelectMany((row, i) => row.Keys.Where(k =>
                    box.Contains(new Point(X(k.Time), RowY(i) + RowHeight / 2)))).ToList(), add);
            }
        }
        _moved = 0;
        InvalidateVisual();
    }

    /// <summary>Animate's keys, shared with the viewport; false when the key is not one of them.</summary>
    public static bool Handle(ModelEditorViewModel model, Key key, KeyModifiers modifiers)
    {
        bool control = modifiers.HasFlag(KeyModifiers.Control);
        switch (key)
        {
            case Key.C when control: model.CopyKeys(); break;
            case Key.V when control: model.PasteKeys(modifiers.HasFlag(KeyModifiers.Shift)); break;
            case Key.Space when !control: model.Playing = !model.Playing; break;
            case Key.K when !control: model.KeyNow(); break;
            case Key.OemComma when !control: model.StepKey(-1); break;
            case Key.OemPeriod when !control: model.StepKey(1); break;
            case Key.Delete when !control: model.DeleteKeys(); break;
            default: return false;
        }
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (_vm != null && Handle(_vm, e.Key, e.KeyModifiers)) e.Handled = true;
        else base.OnKeyDown(e);
    }

    private static void DrawText(DrawingContext context, string text, Point at, IBrush brush, double size) =>
        context.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush), at);
}
