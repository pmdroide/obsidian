using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Engine.Editor;
using Vista.Editing;
using Vector2 = Microsoft.Xna.Framework.Vector2;
using XnaPoint = Microsoft.Xna.Framework.Point;

namespace Anvil.Controls;

/// <summary>
/// The UI Editor's picture: the engine's preview with selection, handles and guides drawn over it. Screen = pan + preview
/// pixel × zoom; UI units = preview pixel ÷ the layout's scale.
/// </summary>
public sealed class UiCanvas : Control
{
    private enum Mode { None, Move, Resize, Box, Pan }

    private readonly DispatcherTimer _timer;
    private byte[] _buffer = Array.Empty<byte>();
    private WriteableBitmap? _bitmap;
    private int _frame, _diskTick;

    private double _zoom = 1;
    private Vector _pan;
    private bool _fit = true;

    private Mode _mode;
    private Point _start, _last;
    private bool _dragged, _reclick;
    private int _handleX, _handleY;
    private Rect _startBounds;
    private List<(UiPreviewElement Box, int Id)> _moving = new();
    private float _dx, _dy;
    private readonly List<(Point From, Point To, string Text)> _guides = new();

    public UiEditorViewModel? Editor => DataContext as UiEditorViewModel;
    public event Action? ZoomChanged;
    public double Zoom => _zoom;

    public UiCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Poll();
        DataContextChanged += (_, _) =>
        {
            if (Editor == null) return;
            Editor.SelectionChanged += InvalidateVisual;
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _timer.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    private void Poll()
    {
        if (!IsEffectivelyVisible || Editor is not { Bridge: { } bridge, HasDocument: true } editor) return;
        if (++_diskTick % 30 == 0) editor.CheckDisk();
        var (width, height) = editor.CanvasSize;
        if (_buffer.Length < width * height * 4) _buffer = new byte[width * height * 4];
        if (!bridge.TryGetUiPreviewFrame(ref _frame, _buffer, out width, out height)) return;
        if (_bitmap == null || _bitmap.PixelSize.Width != width || _bitmap.PixelSize.Height != height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888,
                AlphaFormat.Opaque);
        }
        using (var locked = _bitmap.Lock())
            for (int row = 0; row < height; row++)
                Marshal.Copy(_buffer, row * width * 4, locked.Address + row * locked.RowBytes, width * 4);
        if (_fit) Fit();
        editor.OnFrame();
        InvalidateVisual();
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  VIEW
    ////////////////////////////////////////////////////////////////////////////////

    public void Fit()
    {
        _fit = true;
        if (_bitmap == null || Bounds.Width < 40 || Bounds.Height < 40) return;
        var size = _bitmap.PixelSize;
        SetView(Math.Min((Bounds.Width - 24) / size.Width, (Bounds.Height - 24) / size.Height), null);
    }

    public void ActualSize()
    {
        _fit = false;
        SetView(1, null);
    }

    // Zooms about a screen point, or centres the picture.
    private void SetView(double zoom, Point? about)
    {
        if (_bitmap == null) return;
        zoom = Math.Clamp(zoom, 0.05, 8);
        if (about is { } at) _pan = (Vector)at - ((Vector)at - _pan) * (zoom / _zoom);
        else _pan = new Vector((Bounds.Width - _bitmap.PixelSize.Width * zoom) / 2,
            (Bounds.Height - _bitmap.PixelSize.Height * zoom) / 2);
        _zoom = zoom;
        ZoomChanged?.Invoke();
        InvalidateVisual();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (_fit) Fit();
    }

    private Point Screen(Vector2 pixel) => new(_pan.X + pixel.X * _zoom, _pan.Y + pixel.Y * _zoom);
    private Point FromUnits(float x, float y) => Screen(new Vector2(x, y) * Editor!.Layout.Scale);
    private Vector2 Pixel(Point screen) => new((float)((screen.X - _pan.X) / _zoom), (float)((screen.Y - _pan.Y) / _zoom));

    private Rect BoundsOf(UiPreviewElement element)
    {
        var points = element.Corners.Select(Screen).ToList();
        return new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)),
            new Point(points.Max(p => p.X), points.Max(p => p.Y)));
    }

    private IEnumerable<UiPreviewElement> SelectedBoxes() =>
        Editor!.Selected.Select(Editor.Placed).Where(b => b != null).Select(b => b!);

    ////////////////////////////////////////////////////////////////////////////////
    //  DRAW
    ////////////////////////////////////////////////////////////////////////////////

    private static readonly IPen Outline = new Pen(new SolidColorBrush(Color.FromRgb(56, 189, 248)), 1.5);
    private static readonly IPen Guide = new Pen(new SolidColorBrush(Color.FromRgb(244, 114, 182)), 1);
    private static readonly IPen Band = new Pen(Brushes.White, 1, DashStyle.Dash);

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(new SolidColorBrush(Color.FromRgb(12, 13, 16)), new Rect(Bounds.Size));
        if (_bitmap == null || Editor is not { HasDocument: true }) return;
        var size = _bitmap.PixelSize;
        context.DrawImage(_bitmap, new Rect(_pan.X, _pan.Y, size.Width * _zoom, size.Height * _zoom));

        Vector offset = _mode == Mode.Move && _dragged
            ? new Vector(_dx, _dy) * Editor.Layout.Scale * _zoom : default;
        foreach (UiPreviewElement element in SelectedBoxes())
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(Screen(element.Corners[0]) + offset, false);
                for (int i = 1; i < 4; i++) g.LineTo(Screen(element.Corners[i]) + offset);
                g.EndFigure(true);
            }
            context.DrawGeometry(null, Outline, geometry);
        }
        if (_mode == Mode.None && Editor.Selected.Count == 1 && Editor.Placed(Editor.Selected[0]) is { } single &&
            !single.Transformed && !Editor.IsUntouchable(single.Id))
            foreach (var (_, _, at) in Handles(BoundsOf(single)))
                context.DrawRectangle(Brushes.White, Outline, new Rect(at.X - 4, at.Y - 4, 8, 8));

        foreach (var (from, to, text) in _guides)
        {
            context.DrawLine(Guide, from, to);
            if (text.Length == 0) continue;
            var label = new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface.Default, 11, Guide.Brush);
            context.DrawText(label, new Point(from.X + 4, from.Y + 4));
        }
        if (_mode == Mode.Box && _dragged) context.DrawRectangle(null, Band, new Rect(_start, _last));
    }

    private static IEnumerable<(int X, int Y, Point At)> Handles(Rect r)
    {
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                if (x != 0 || y != 0)
                    yield return (x, y, new Point(r.Center.X + x * r.Width / 2, r.Center.Y + y * r.Height / 2));
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  PICKING
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>The elements under a screen point that can be chosen, front first.</summary>
    private List<int> Hits(Point screen)
    {
        var editor = Editor!;
        var layout = editor.Layout;
        Vector2 p = Pixel(screen);
        var hits = new List<int>();
        foreach (UiPreviewElement e in layout.Elements.Reverse())
        {
            if (!e.Visible || e.Clip is { } clip && !clip.Contains((int)p.X, (int)p.Y) || !Inside(e.Corners, p)) continue;
            if (editor.Source?.Element(e.Id) is not { IsWrapper: false } node || editor.IsUntouchable(e.Id)) continue;
            // Full-screen layers that let clicks through and hold nothing (noise, transitions) are in the way.
            bool full = e.Size.X * layout.Scale >= layout.Width - 2 && e.Size.Y * layout.Scale >= layout.Height - 2;
            if (full && !e.PointerEvents && node.Children.Count == 0) continue;
            hits.Add(e.Id);
        }
        return hits;
    }

    private static bool Inside(Vector2[] quad, Vector2 p)
    {
        bool? side = null;
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = quad[i], b = quad[(i + 1) % 4];
            float cross = (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);
            if (cross == 0) continue;
            if (side is { } s && s != cross > 0) return false;
            side = cross > 0;
        }
        return side != null;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  POINTER
    ////////////////////////////////////////////////////////////////////////////////

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Editor is not { HasDocument: true } editor) return;
        Focus();
        var point = e.GetCurrentPoint(this);
        _start = _last = point.Position;
        _dragged = _reclick = false;
        _dx = _dy = 0;
        _guides.Clear();
        e.Pointer.Capture(this);
        if (point.Properties.IsMiddleButtonPressed) { _mode = Mode.Pan; return; }
        if (!point.Properties.IsLeftButtonPressed) return;

        if (editor.Selected.Count == 1 && editor.Placed(editor.Selected[0]) is { Transformed: false } single &&
            !editor.IsUntouchable(single.Id))
            foreach (var (x, y, at) in Handles(BoundsOf(single)))
                if (Math.Abs(at.X - _start.X) <= 7 && Math.Abs(at.Y - _start.Y) <= 7)
                {
                    (_handleX, _handleY) = (x, y);
                    BeginDrag(Mode.Resize);
                    return;
                }

        var hits = Hits(_start);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) { ShowList(hits); _mode = Mode.None; return; }
        bool add = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if (hits.Count == 0)
        {
            if (!add) editor.Select(Array.Empty<int>());
            _mode = Mode.Box;
            return;
        }
        int? current = hits.Where(editor.Selected.Contains).Cast<int?>().FirstOrDefault();
        if (add)
        {
            editor.Select(editor.Selected.Contains(hits[0])
                ? editor.Selected.Where(i => i != hits[0]).ToList() : editor.Selected.Append(hits[0]).ToList());
            _mode = Mode.None;
            return;
        }
        // Pressing on the selection drags it; a click without a drag then picks the next one below.
        if (current == null) editor.Select(new[] { hits[0] });
        else _reclick = true;
        BeginDrag(Mode.Move);
        InvalidateVisual();
    }

    private void BeginDrag(Mode mode)
    {
        _mode = mode;
        _moving = SelectedBoxes().Where(b => !Editor!.IsUntouchable(b.Id)).Select(b => (b, b.Id)).ToList();
        if (_moving.Count == 0) { _mode = Mode.None; return; }
        var all = _moving.Select(m => new Rect(m.Box.Position.X, m.Box.Position.Y, m.Box.Size.X, m.Box.Size.Y)).ToList();
        _startBounds = all.Aggregate((a, b) => a.Union(b));
    }

    private void ShowList(List<int> hits)
    {
        if (Editor == null || hits.Count == 0) return;
        var menu = new ContextMenu();
        foreach (int id in hits)
        {
            var item = new MenuItem { Header = Editor.Node(id)?.Name ?? id.ToString() };
            item.Click += (_, _) => Editor.Select(new[] { id });
            menu.Items.Add(item);
        }
        menu.Open(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Editor == null || _mode == Mode.None) return;
        Point at = e.GetPosition(this);
        Vector step = at - _last;
        _last = at;
        Vector total = at - _start;
        _dragged |= Math.Abs(total.X) + Math.Abs(total.Y) > 3;
        if (_mode == Mode.Pan)
        {
            _fit = false;
            _pan += step;
        }
        else if (_dragged && _mode is Mode.Move or Mode.Resize)
        {
            float scale = Editor.Layout.Scale;
            // Whole units: a screen pixel is rarely a round number of them.
            _dx = MathF.Round((float)(total.X / _zoom / scale));
            _dy = MathF.Round((float)(total.Y / _zoom / scale));
            if (_mode == Mode.Resize) { _dx *= Math.Abs(_handleX); _dy *= Math.Abs(_handleY); }
            else if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            {
                if (Math.Abs(_dx) > Math.Abs(_dy)) _dy = 0;
                else _dx = 0;
            }
            _guides.Clear();
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Control)) Snap();
            Editor.Bridge?.SetUiPreviewDrag(_moving.Select(m =>
            {
                var (l, t, r, b) = Edges();
                return new UiPreviewDrag(m.Id, new Vector2(l, t) * scale,
                    _mode == Mode.Resize ? new Vector2(m.Box.Size.X + r - l, m.Box.Size.Y + b - t) * scale : null);
            }).ToArray());
        }
        InvalidateVisual();
    }

    // How far each edge goes.
    private (float Left, float Top, float Right, float Bottom) Edges() => _mode == Mode.Resize
        ? (_handleX < 0 ? _dx : 0, _handleY < 0 ? _dy : 0, _handleX > 0 ? _dx : 0, _handleY > 0 ? _dy : 0)
        : (_dx, _dy, _dx, _dy);

    // Edges and centres of the parent and the siblings, within six screen pixels.
    private void Snap()
    {
        var editor = Editor!;
        if (_moving.Count == 0 || editor.Source?.Element(_moving[0].Id) is not { Parent: { } parent }) return;
        float limit = (float)(6 / _zoom / editor.Layout.Scale);
        var box = editor.ParentBox(_moving[0].Id);
        var others = new List<Rect> { new(box.X, box.Y, box.Width, box.Height) };
        foreach (UIXmlElement sibling in parent.Children)
            if (!editor.Selected.Contains(sibling.Index) && editor.Placed(sibling.Index) is { Visible: true } placed)
                others.Add(new Rect(placed.Position.X, placed.Position.Y, placed.Size.X, placed.Size.Y));

        void Axis(bool horizontal, ref float delta, int handle)
        {
            double start = horizontal ? _startBounds.X : _startBounds.Y, size = horizontal ? _startBounds.Width : _startBounds.Height;
            var mine = _mode == Mode.Move ? new[] { start, start + size / 2, start + size }
                : handle < 0 ? new[] { start } : handle > 0 ? new[] { start + size } : Array.Empty<double>();
            double best = limit, line = double.NaN;
            Rect with = default;
            foreach (Rect other in others)
            {
                double o = horizontal ? other.X : other.Y, s = horizontal ? other.Width : other.Height;
                foreach (double target in new[] { o, o + s / 2, o + s })
                    foreach (double edge in mine)
                        if (Math.Abs(target - edge - delta) < best)
                        {
                            best = Math.Abs(target - edge - delta);
                            line = target;
                            with = other;
                        }
            }
            if (double.IsNaN(line))
            {
                // No edge is near: the leading edge goes to the grid, measured from the parent.
                if (!editor.Grid || mine.Length == 0) return;
                double origin = horizontal ? box.X : box.Y, edge = mine[0] + delta - origin;
                delta += (float)(Math.Round(edge / 8) * 8 - edge);
                return;
            }
            var moved = mine.Select(edge => edge + 0).ToList();
            delta = (float)moved.Select(edge => line - edge).OrderBy(d => Math.Abs(d - (horizontal ? _dx : _dy))).First();
            float from = (float)Math.Min(horizontal ? with.Y : with.X, horizontal ? _startBounds.Y + _dy : _startBounds.X + _dx);
            float to = (float)Math.Max(horizontal ? with.Bottom : with.Right,
                horizontal ? _startBounds.Bottom + _dy : _startBounds.Right + _dx);
            double parentStart = horizontal ? box.X : box.Y;
            string text = UIPlacement.Px((float)(line - parentStart));
            _guides.Add(horizontal ? (FromUnits((float)line, from), FromUnits((float)line, to), text)
                : (FromUnits(from, (float)line), FromUnits(to, (float)line), text));
        }

        if (_mode == Mode.Move || _handleX != 0) Axis(true, ref _dx, _handleX);
        if (_mode == Mode.Move || _handleY != 0) Axis(false, ref _dy, _handleY);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        var mode = _mode;
        e.Pointer.Capture(null);
        _guides.Clear();
        if (Editor is not { } editor) { _mode = Mode.None; return; }
        if (mode is Mode.Move or Mode.Resize && _dragged)
        {
            var (l, t, r, b) = Edges();
            _mode = Mode.None;
            editor.Move(_moving.Select(m => (m.Id, l, t, r, b)).ToList(), mode == Mode.Move ? "move" : "resize");
            // Refused or nothing to write: put the picture back.
            editor.Bridge?.SetUiPreviewDrag(Array.Empty<UiPreviewDrag>());
        }
        else if (mode == Mode.Move && _reclick)
        {
            var hits = Hits(_start);
            int at = hits.FindIndex(editor.Selected.Contains);
            if (hits.Count > 1) editor.Select(new[] { hits[(at + 1) % hits.Count] });
        }
        else if (mode == Mode.Box && _dragged)
        {
            var band = new Rect(_start, _last).Normalize();
            editor.Select(editor.Layout.Elements
                .Where(el => el.Visible && !editor.IsUntouchable(el.Id) && band.Contains(BoundsOf(el)))
                .Select(el => el.Id).ToList());
        }
        _mode = Mode.None;
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Editor is not { HasDocument: true } editor) return;
        Point at = e.GetPosition(this);
        e.Handled = true;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            _fit = false;
            SetView(_zoom * Math.Pow(1.15, e.Delta.Y), at);
            return;
        }
        Vector2 p = Pixel(at);
        if (editor.Layout.Elements.Any(el => el.Scrolls && el.Visible && Inside(el.Corners, p)))
            editor.Scroll(new XnaPoint((int)p.X, (int)p.Y), (float)e.Delta.Y);
        else
        {
            _fit = false;
            _pan += new Vector(e.Delta.X * 60, e.Delta.Y * 60);
            InvalidateVisual();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Editor is not { HasSelection: true } editor) return;
        float step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        var (dx, dy) = e.Key switch
        {
            Key.Left => (-step, 0f), Key.Right => (step, 0f), Key.Up => (0f, -step), Key.Down => (0f, step), _ => (0f, 0f),
        };
        if (dx != 0 || dy != 0)
        {
            editor.Move(editor.Selected.Where(i => !editor.IsUntouchable(i)).Select(i => (i, dx, dy, dx, dy)).ToList(), "nudge");
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && editor.Selected.Count > 0 &&
                 editor.Source?.Element(editor.Selected[0])?.Parent is { } parent)
        {
            editor.Select(parent.IsWrapper ? Array.Empty<int>() : new[] { parent.Index });
            e.Handled = true;
        }
    }
}
