using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Engine.Maps;
using XnaVector2 = Microsoft.Xna.Framework.Vector2;

namespace Anvil.Controls;

/// <summary>
/// The top view of a map: draws <see cref="MapPlan"/> and turns the mouse and keys into edits through the view
/// model. North is up.
/// </summary>
public sealed class MapPlanCanvas : Control
{
    public static readonly StyledProperty<MapEditorViewModel?> ModelProperty =
        AvaloniaProperty.Register<MapPlanCanvas, MapEditorViewModel?>(nameof(Model));

    public MapEditorViewModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>A picture only, for the template list.</summary>
    public MapBuildResult? Preview { get; set; }

    private double _scale = 20; // pixels per metre
    private Vector _offset;
    private bool _framed, _panning, _space, _boxing, _moving;
    private Point _last, _pressed;
    private XnaVector2 _from, _cursor;
    private int _handle = -1;
    private readonly List<XnaVector2> _points = new();

    public MapPlanCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    private MapBuildResult? Build => Preview ?? Model?.Build;
    private float Level => Model?.Level ?? 0;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != ModelProperty || Model == null) return;
        Model.Redraw += InvalidateVisual;
        Model.FrameRequested += () => { _framed = false; InvalidateVisual(); };
        Model.ToolChanged += () => { _points.Clear(); InvalidateVisual(); };
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  VIEW
    ////////////////////////////////////////////////////////////////////////////////

    private Point Screen(XnaVector2 p) => new(_offset.X + p.X * _scale, _offset.Y - p.Y * _scale);
    private XnaVector2 World(Point p) => new((float)((p.X - _offset.X) / _scale), (float)((_offset.Y - p.Y) / _scale));

    private void Frame()
    {
        if (Bounds.Width < 1 || Build == null) return;
        // What was built, not the whole ground under it.
        IEnumerable<XnaVector2> Corners(IEnumerable<MapObject> objects) => objects.SelectMany(o => new[]
        {
            new XnaVector2(o.Bounds.Min.X, o.Bounds.Min.Y), new XnaVector2(o.Bounds.Max.X, o.Bounds.Max.Y),
        });
        var points = Build.Walls.SelectMany(w => w.Footprint).Concat(Corners(Build.Objects.Where(o => !o.Level && !o.Water)))
            .Concat(Build.Spawns.Select(s => new XnaVector2(s.Position.X, s.Position.Y))).ToList();
        if (points.Count < 2) points = Corners(Build.Objects).ToList();
        if (points.Count == 0) points = new() { new XnaVector2(-10, -10), new XnaVector2(10, 10) };
        float x0 = points.Min(p => p.X), x1 = points.Max(p => p.X), y0 = points.Min(p => p.Y), y1 = points.Max(p => p.Y);
        _scale = Math.Clamp(Math.Min(Bounds.Width / Math.Max(x1 - x0, 1), Bounds.Height / Math.Max(y1 - y0, 1)) * 0.9, 2, 200);
        _offset = new Vector(Bounds.Width / 2 - (x0 + x1) / 2 * _scale, Bounds.Height / 2 + (y0 + y1) / 2 * _scale);
        _framed = true;
    }

    private static readonly Typeface Face = Typeface.Default;

    private static FormattedText Text(string text, double size, IBrush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, size, brush);

    private static IBrush Brush(string color) => new SolidColorBrush(Color.Parse(color));
    private static readonly IBrush Back = Brush("#15171B"), GridLine = Brush("#22262D"), Axis = Brush("#39414D"),
        WallFill = Brush("#C9CCD4"), Below = Brush("#3A3F49"), FloorFill = Brush("#2A2F38"), WaterFill = Brush("#66287FB0"),
        PathFill = Brush("#66555055"), PropFill = Brush("#8870A85C"), Selected = Brush("#FFC857"), Label = Brush("#9AA3B2"),
        ZoneFill = Brush("#334FB0C8"), LightFill = Brush("#FFE27A"), SpawnFill = Brush("#E06C5A"), Glass = Brush("#6FC3E8"),
        DoorFill = Brush("#D99A55"), StairLine = Brush("#8FB2FF"), Contour = Brush("#3E5A3A"), Draft = Brush("#7FD1FF");

    private StreamGeometry Shape(IReadOnlyList<XnaVector2> points, bool closed = true)
    {
        var geometry = new StreamGeometry();
        using StreamGeometryContext context = geometry.Open();
        context.BeginFigure(Screen(points[0]), closed);
        foreach (XnaVector2 p in points.Skip(1)) context.LineTo(Screen(p));
        context.EndFigure(closed);
        return geometry;
    }

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Back, new Rect(Bounds.Size));
        if (!_framed) Frame();
        DrawGrid(context);
        if (Build == null) return;

        foreach (PlanShape shape in MapPlan.Build(Build, Level))
        {
            bool selected = Model?.IsSelected(shape.NodeId) == true;
            var outline = selected ? new Pen(Selected, 2) : null;
            switch (shape.Kind)
            {
                case PlanKind.Terrain:
                    context.DrawGeometry(null, new Pen(selected ? Selected : Contour, 1), Shape(shape.Points, shape.Points.Length > 2));
                    break;
                case PlanKind.Water: context.DrawGeometry(WaterFill, outline, Shape(shape.Points)); break;
                case PlanKind.Path:
                    context.DrawGeometry(null, new Pen(selected ? Selected : PathFill, shape.Radius * 2 * _scale, lineJoin: PenLineJoin.Round),
                        Shape(shape.Points, false));
                    break;
                case PlanKind.Floor: context.DrawGeometry(FloorFill, outline, Shape(shape.Points)); break;
                case PlanKind.Room:
                {
                    if (selected) context.DrawGeometry(null, outline, Shape(shape.Points));
                    var centre = shape.Points.Aggregate(XnaVector2.Zero, (a, b) => a + b) / shape.Points.Length;
                    var label = Text(shape.Text ?? "", 11, Label);
                    if (_scale > 9) context.DrawText(label, Screen(centre) - new Point(label.Width / 2, -8));
                    break;
                }
                case PlanKind.Zone: context.DrawGeometry(ZoneFill, outline, Shape(shape.Points)); break;
                case PlanKind.Wall:
                    context.DrawGeometry(shape.Below ? Below : selected ? Selected : WallFill, null, Shape(shape.Points));
                    break;
                case PlanKind.Door:
                case PlanKind.Window:
                case PlanKind.Opening:
                {
                    IBrush brush = selected ? Selected : shape.Kind == PlanKind.Window ? Glass : shape.Kind == PlanKind.Door ? DoorFill : Back;
                    context.DrawLine(new Pen(Back, shape.Radius * 2 * _scale + 2), Screen(shape.Points[0]), Screen(shape.Points[1]));
                    context.DrawLine(new Pen(brush, Math.Max(shape.Radius * _scale, 2)), Screen(shape.Points[0]), Screen(shape.Points[1]));
                    break;
                }
                case PlanKind.Stairs:
                {
                    XnaVector2 a = shape.Points[0], b = shape.Points[1], along = XnaVector2.Normalize(b - a);
                    XnaVector2 side = new XnaVector2(-along.Y, along.X) * shape.Radius;
                    var pen = new Pen(selected ? Selected : StairLine, 1);
                    context.DrawGeometry(null, pen, Shape(new[] { a - side, b - side, b + side, a + side }));
                    int steps = int.TryParse(shape.Text, out int n) && n > 0 ? n : 10;
                    for (int i = 1; i < steps; i++)
                    {
                        XnaVector2 p = XnaVector2.Lerp(a, b, i / (float)steps);
                        context.DrawLine(pen, Screen(p - side), Screen(p + side));
                    }
                    context.DrawLine(new Pen(pen.Brush, 2), Screen(a), Screen(b));
                    context.DrawEllipse(pen.Brush, null, Screen(b), 4, 4);
                    break;
                }
                case PlanKind.Prop: context.DrawGeometry(PropFill, outline, Shape(shape.Points)); break;
                case PlanKind.Light:
                    context.DrawEllipse(LightFill, outline, Screen(shape.Points[0]), 5, 5);
                    if (selected) context.DrawEllipse(null, new Pen(LightFill, 1), Screen(shape.Points[0]), shape.Radius * _scale, shape.Radius * _scale);
                    break;
                case PlanKind.Spawn:
                    context.DrawEllipse(SpawnFill, outline, Screen(shape.Points[0]), shape.Radius * _scale, shape.Radius * _scale);
                    break;
            }
        }
        if (Preview != null) return;

        DrawHandles(context);
        if (Model?.Camera is { } camera)
        {
            Point eye = Screen(new XnaVector2(camera.X, camera.Y));
            context.DrawEllipse(null, new Pen(Draft, 2), eye, 6, 6);
        }
        if (Model is { ShowCameraFrame: true, Camera: { } position } &&
            CameraFrame.Corners(position, Model.CameraForward, Model.CameraFieldOfView, Level, _cursor) is { } frame)
        {
            var pen = new Pen(LightFill, 1.5);
            for (int i = 0; i < frame.Length; i++) context.DrawLine(pen, Screen(frame[i]), Screen(frame[(i + 1) % frame.Length]));
        }
        DrawDraft(context);
    }

    private void DrawGrid(DrawingContext context)
    {
        if (Preview != null) return;
        double step = _scale < 8 ? 10 : _scale < 25 ? 5 : 1;
        XnaVector2 min = World(new Point(0, Bounds.Height)), max = World(new Point(Bounds.Width, 0));
        for (double x = Math.Floor(min.X / step) * step; x <= max.X; x += step)
        {
            double sx = _offset.X + x * _scale;
            context.DrawLine(new Pen(Math.Abs(x) < 0.001 ? Axis : GridLine, 1), new Point(sx, 0), new Point(sx, Bounds.Height));
            context.DrawText(Text(x.ToString("0"), 9, Label), new Point(sx + 2, 1));
        }
        for (double y = Math.Floor(min.Y / step) * step; y <= max.Y; y += step)
        {
            double sy = _offset.Y - y * _scale;
            context.DrawLine(new Pen(Math.Abs(y) < 0.001 ? Axis : GridLine, 1), new Point(0, sy), new Point(Bounds.Width, sy));
            context.DrawText(Text(y.ToString("0"), 9, Label), new Point(2, sy - 11));
        }
    }

    private void DrawHandles(DrawingContext context)
    {
        if (Model?.SelectedRect() is not { } rect) return;
        foreach (XnaVector2 p in Handles(rect))
            context.DrawRectangle(Selected, null, new Rect(Screen(p) - new Point(4, 4), new Size(8, 8)));
    }

    // Corners, then the middles of south, east, north and west.
    private static XnaVector2[] Handles(Microsoft.Xna.Framework.Vector4 r) => new XnaVector2[]
    {
        new(r.X, r.Y), new(r.Z, r.Y), new(r.Z, r.W), new(r.X, r.W),
        new((r.X + r.Z) / 2, r.Y), new(r.Z, (r.Y + r.W) / 2), new((r.X + r.Z) / 2, r.W), new(r.X, (r.Y + r.W) / 2),
    };

    private void DrawDraft(DrawingContext context)
    {
        if (Model == null) return;
        var pen = new Pen(Draft, 1.5, DashStyle.Dash);
        void Size(string text, Point at) => context.DrawText(Text(text, 12, Draft), at + new Point(12, 12));
        string Metres(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);

        if (_boxing || Model.IsDragTool && _pressed != default)
        {
            XnaVector2 to = _cursor;
            if (Model.Tool == "stairs")
            {
                context.DrawLine(pen, Screen(_from), Screen(to));
                Size(Metres(XnaVector2.Distance(_from, to)) + " m", Screen(to));
            }
            else
            {
                context.DrawRectangle(null, pen, new Rect(Screen(_from), Screen(to)).Normalize());
                if (!_boxing) Size(Metres(Math.Abs(to.X - _from.X)) + " x " + Metres(Math.Abs(to.Y - _from.Y)) + " m", Screen(to));
            }
        }
        if (_moving && Model.Tool == "select")
        {
            XnaVector2 by = _cursor - _from;
            Size(Metres(by.X) + ", " + Metres(by.Y), Screen(_cursor));
        }
        if (_points.Count > 0)
        {
            var line = _points.Append(_cursor).ToList();
            for (int i = 1; i < line.Count; i++) context.DrawLine(pen, Screen(line[i - 1]), Screen(line[i]));
            Size(Metres(XnaVector2.Distance(_points[^1], _cursor)) + " m", Screen(_cursor));
        }
        if (Model.Tool != "select") context.DrawEllipse(Draft, null, Screen(_cursor), 3, 3);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  INPUT
    ////////////////////////////////////////////////////////////////////////////////

    // Wall ends and room corners first, then the grid. Alt turns snapping off.
    private XnaVector2 Snap(XnaVector2 p, KeyModifiers modifiers)
    {
        if (Model == null || modifiers.HasFlag(KeyModifiers.Alt)) return new XnaVector2(MathF.Round(p.X, 3), MathF.Round(p.Y, 3));
        float reach = (float)(9 / _scale);
        if (Build != null)
            foreach (MapRoom room in Build.Rooms.Where(r => !Model.IsSelected(r.Id) && MathF.Abs(r.Level - Level) < 0.5f))
                foreach (XnaVector2 corner in room.Outline)
                    if (XnaVector2.Distance(corner, p) < reach) return corner;
        float grid = (float)Model.GridSize;
        return new XnaVector2(MathF.Round(MathF.Round(p.X / grid) * grid, 3), MathF.Round(MathF.Round(p.Y / grid) * grid, 3));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Model == null) return;
        Focus();
        Point at = e.GetPosition(this);
        _last = at;
        var properties = e.GetCurrentPoint(this).Properties;
        if (properties.IsMiddleButtonPressed || _space)
        {
            _panning = true;
            e.Pointer.Capture(this);
            return;
        }
        if (properties.IsRightButtonPressed) return;
        XnaVector2 raw = World(at), snapped = Snap(raw, e.KeyModifiers);
        _from = _cursor = snapped;
        e.Pointer.Capture(this);

        switch (Model.Tool)
        {
            case "select":
                _handle = -1;
                if (Model.SelectedRect() is { } rect)
                    _handle = Array.FindIndex(Handles(rect), h => XnaVector2.Distance(h, raw) < 8 / _scale);
                if (_handle >= 0) { _pressed = at; return; }
                string? hit = Hit(raw);
                if (hit != null)
                {
                    if (!Model.IsSelected(hit) || e.KeyModifiers.HasFlag(KeyModifiers.Control))
                        Model.Select(hit, e.KeyModifiers.HasFlag(KeyModifiers.Control));
                    _moving = true;
                }
                else
                {
                    Model.Select(null, false);
                    _boxing = true;
                    _from = raw;
                }
                _pressed = at;
                break;
            case "room" or "floor" or "zone" or "scatter" or "stairs":
                _pressed = at;
                break;
            case "wall" or "path":
                _points.Add(snapped);
                if (e.ClickCount > 1) FinishPoints();
                break;
            case "door" or "window" or "opening":
                Model.AddOpening(raw);
                break;
            default:
                Model.Place(snapped);
                break;
        }
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Model == null) return;
        Point at = e.GetPosition(this);
        if (_panning)
        {
            _offset += at - _last;
            _last = at;
            InvalidateVisual();
            return;
        }
        XnaVector2 raw = World(at);
        _cursor = _boxing ? raw : Snap(raw, e.KeyModifiers);
        Model.Cursor = _cursor.X.ToString("0.00", CultureInfo.InvariantCulture) + ", " + _cursor.Y.ToString("0.00", CultureInfo.InvariantCulture);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        if (Model == null) return;
        bool dragged = _pressed != default && Distance(e.GetPosition(this), _pressed) > 4;
        if (_panning) _panning = false;
        else if (_handle >= 0 && dragged) Model.Resize(_handle, _cursor);
        else if (_boxing && dragged) Model.SelectIn(_from, _cursor, Build);
        else if (_moving && dragged) Model.Move(_cursor - _from);
        else if (Model.IsDragTool && _pressed != default && dragged) Model.Drag(_from, _cursor);
        _pressed = default;
        _boxing = _moving = false;
        _handle = -1;
        InvalidateVisual();
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        Point at = e.GetPosition(this);
        XnaVector2 under = World(at);
        _scale = Math.Clamp(_scale * Math.Pow(1.15, e.Delta.Y), 2, 300);
        _offset = new Vector(at.X - under.X * _scale, at.Y + under.Y * _scale);
        InvalidateVisual();
        e.Handled = true;
    }

    private void FinishPoints()
    {
        // The second click of a double click adds the same point again.
        var points = _points.Where((p, i) => i == 0 || XnaVector2.Distance(p, _points[i - 1]) > 0.01f).ToList();
        _points.Clear();
        if (points.Count > 1) Model?.AddLine(points);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Model == null) return;
        bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        float step = (float)Model.GridSize;
        e.Handled = true;
        if (e.Key == Key.Space) _space = true;
        else if (e.Key == Key.Enter) FinishPoints();
        else if (e.Key == Key.Escape)
        {
            _points.Clear();
            Model.Tool = "select";
        }
        else if (control && e.Key == Key.Z) Model.Undo();
        else if (control && e.Key == Key.Y) Model.Redo();
        else if (control && e.Key == Key.D) Model.Duplicate();
        else if (control && e.Key == Key.C) Model.Copy();
        else if (control && e.Key == Key.V) Model.Paste(_cursor);
        else if (e.Key == Key.Delete) Model.Delete();
        else if (e.Key == Key.F) { _framed = false; }
        else if (e.Key == Key.Left) Model.Move(new XnaVector2(-step, 0));
        else if (e.Key == Key.Right) Model.Move(new XnaVector2(step, 0));
        else if (e.Key == Key.Up) Model.Move(new XnaVector2(0, step));
        else if (e.Key == Key.Down) Model.Move(new XnaVector2(0, -step));
        else if (e.Key == Key.R) Model.RotateOrTool();
        else if (!control && MapEditorViewModel.Tools.FirstOrDefault(t => t.Key == e.Key) is { Id: not null } tool) Model.Tool = tool.Id;
        else e.Handled = false;
        InvalidateVisual();
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space) _space = false;
    }

    // The smallest thing under the cursor wins, so a prop in a room is picked before the room.
    private string? Hit(XnaVector2 p)
    {
        if (Build == null) return null;
        float reach = (float)(6 / _scale);
        string? best = null;
        double score = double.MaxValue;
        foreach (PlanShape shape in MapPlan.Build(Build, Level))
        {
            if (shape.Below || shape.Kind == PlanKind.Terrain) continue;
            double size;
            if (shape.Kind is PlanKind.Light or PlanKind.Spawn)
                size = XnaVector2.Distance(shape.Points[0], p) < Math.Max(reach, shape.Kind == PlanKind.Spawn ? shape.Radius : 0) ? 0 : -1;
            else if (shape.Kind is PlanKind.Door or PlanKind.Window or PlanKind.Opening or PlanKind.Stairs or PlanKind.Path)
            {
                float width = Math.Max(shape.Radius, reach);
                size = Enumerable.Range(1, shape.Points.Length - 1)
                    .Any(i => ToSegment(p, shape.Points[i - 1], shape.Points[i]) <= width)
                    ? shape.Kind == PlanKind.Path ? 1e6 : 0.01 : -1;
            }
            else if (MapGeometry.Inside(shape.Points, p))
            {
                var box = MapGeometry.BoundsOf(shape.Points);
                size = (box.Z - box.X) * (box.W - box.Y) + (shape.Kind is PlanKind.Floor ? 0.5 : 0);
                if (shape.Kind == PlanKind.Wall) size = 0.02;
            }
            else size = -1;
            if (size >= 0 && size < score)
            {
                score = size;
                best = shape.NodeId;
            }
        }
        return best;
    }

    private static float ToSegment(XnaVector2 p, XnaVector2 a, XnaVector2 b)
    {
        XnaVector2 along = b - a;
        float t = along.LengthSquared() < 1e-9f ? 0 : Math.Clamp(XnaVector2.Dot(p - a, along) / along.LengthSquared(), 0, 1);
        return XnaVector2.Distance(p, a + along * t);
    }
}
