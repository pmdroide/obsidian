using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Anvil.Controls;

/// <summary>
/// Draws the 2D points of a lathe profile, extrude outline or sweep cross section. Click a segment to add a point,
/// drag to move it, Delete removes the selected one. <see cref="Edited"/> fires once per finished change.
/// </summary>
public sealed class ProfileCanvas : Control
{
    private readonly List<Point> _points = new();
    private bool _closed;
    private int _selected = -1;
    private bool _dragging, _changed;
    private double _scale = 100;
    private Point _centre;

    public string Caption { get; set; } = "";
    public double SnapStep { get; set; } = 0.05;
    public event Action<IReadOnlyList<Point>>? Edited;

    public ProfileCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        Height = 240;
    }

    public void Show(IEnumerable<Point> points, bool closed)
    {
        _points.Clear();
        _points.AddRange(points);
        _closed = closed;
        _selected = -1;
        Fit();
        InvalidateVisual();
    }

    private void Fit()
    {
        double width = Bounds.Width > 0 ? Bounds.Width : 260, height = Bounds.Height > 0 ? Bounds.Height : 240;
        if (_points.Count == 0) return;
        double minX = _points.Min(p => p.X), maxX = _points.Max(p => p.X);
        double minY = _points.Min(p => p.Y), maxY = _points.Max(p => p.Y);
        double span = Math.Max(Math.Max(maxX - minX, maxY - minY), 0.1);
        _scale = (Math.Min(width, height) - 48) / span;
        _centre = new Point((minX + maxX) / 2, (minY + maxY) / 2);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Fit();
    }

    // Y runs upwards in the model and downwards on screen.
    private Point ToScreen(Point p) => new(Bounds.Width / 2 + (p.X - _centre.X) * _scale, Bounds.Height / 2 - (p.Y - _centre.Y) * _scale);

    private Point FromScreen(Point p)
    {
        double x = _centre.X + (p.X - Bounds.Width / 2) / _scale, y = _centre.Y - (p.Y - Bounds.Height / 2) / _scale;
        return new Point(Math.Round(x / SnapStep) * SnapStep, Math.Round(y / SnapStep) * SnapStep);
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(new SolidColorBrush(Color.Parse("#161616")), new Rect(Bounds.Size));
        double cell = 0.1;
        while (cell * _scale < 12) cell *= 5;
        var grid = new Pen(new SolidColorBrush(Color.Parse("#2B2B2B")), 1);
        var axis = new Pen(new SolidColorBrush(Color.Parse("#555555")), 1);
        double left = _centre.X - Bounds.Width / 2 / _scale, bottom = _centre.Y - Bounds.Height / 2 / _scale;
        for (double x = Math.Floor(left / cell) * cell; x < left + Bounds.Width / _scale; x += cell)
            context.DrawLine(Math.Abs(x) < cell / 2 ? axis : grid, ToScreen(new Point(x, bottom)), ToScreen(new Point(x, bottom + Bounds.Height / _scale)));
        for (double y = Math.Floor(bottom / cell) * cell; y < bottom + Bounds.Height / _scale; y += cell)
            context.DrawLine(Math.Abs(y) < cell / 2 ? axis : grid, ToScreen(new Point(left, y)), ToScreen(new Point(left + Bounds.Width / _scale, y)));

        var line = new Pen(new SolidColorBrush(Color.Parse("#3273eb")), 2);
        for (int i = 0; i < Segments(); i++)
            context.DrawLine(line, ToScreen(_points[i]), ToScreen(_points[(i + 1) % _points.Count]));
        for (int i = 0; i < _points.Count; i++)
            context.DrawEllipse(i == _selected ? Brushes.Gold : Brushes.White, null, ToScreen(_points[i]), 5, 5);

        string text = Caption;
        if (_selected >= 0 && _selected < _points.Count)
            text += string.Format(CultureInfo.InvariantCulture, "  ({0:0.###}, {1:0.###})", _points[_selected].X, _points[_selected].Y);
        context.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Typeface.Default,
            11, Brushes.LightGray), new Point(6, 4));
    }

    private int Segments() => _points.Count < 2 ? 0 : _closed ? _points.Count : _points.Count - 1;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        Point at = e.GetPosition(this);
        _selected = -1;
        for (int i = 0; i < _points.Count; i++)
            if (Near(ToScreen(_points[i]), at, 9)) _selected = i;

        if (_selected < 0)
        {
            for (int i = 0; i < Segments(); i++)
            {
                Point a = ToScreen(_points[i]), b = ToScreen(_points[(i + 1) % _points.Count]);
                double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
                double t = length < 1 ? 0 : Math.Clamp(((at.X - a.X) * dx + (at.Y - a.Y) * dy) / length, 0, 1);
                if (!Near(new Point(a.X + dx * t, a.Y + dy * t), at, 7)) continue;
                _points.Insert(i + 1, FromScreen(at));
                _selected = i + 1;
                _changed = true;
                break;
            }
        }
        _dragging = _selected >= 0;
        if (_dragging) e.Pointer.Capture(this);
        InvalidateVisual();
    }

    private static bool Near(Point a, Point b, double reach) =>
        (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y) <= reach * reach;

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        Point moved = FromScreen(e.GetPosition(this));
        if (moved == _points[_selected]) return;
        _points[_selected] = moved;
        _changed = true;
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
        Commit();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key != Key.Delete || _selected < 0 || _points.Count <= (_closed ? 3 : 2)) return;
        _points.RemoveAt(_selected);
        _selected = -1;
        _changed = true;
        e.Handled = true;
        Commit();
    }

    private void Commit()
    {
        InvalidateVisual();
        if (!_changed) return;
        _changed = false;
        Edited?.Invoke(_points.ToList());
    }
}
