using System;
using System.Collections.Generic;
using System.Globalization;
using PaintTool = Engine.Recources.ModelGeneration.PaintTool;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Engine.Recources.SpecDocuments;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Vector3 = Microsoft.Xna.Framework.Vector3;
using Vector4 = Microsoft.Xna.Framework.Vector4;

namespace Anvil.Controls;

/// <summary>
/// The Model Editor's picture: the engine's preview frame, with drag handles drawn on top (possible because it is a
/// picture, not a native window). Right-drag orbits, middle-drag pans, the wheel zooms.
/// </summary>
public sealed partial class ModelViewport : Control
{
    private enum Tool { Move, Rotate, Size }

    private sealed record Handle(Point At, int Axis, int Sign);

    private readonly DispatcherTimer _timer;
    private readonly byte[] _buffer = new byte[1536 * 1536 * 4];
    private WriteableBitmap? _bitmap;
    private int _frame;
    // Held by the view model, so the toolbar buttons and the W/E/R keys are one setting.
    private Tool _tool => Model is { } model && Enum.TryParse(model.HandleTool, out Tool tool) ? tool : Tool.Move;

    private Point _last;
    private bool _orbiting, _panning, _painting;
    private Handle? _dragging;
    private Point _dragStart;
    private Vector3 _dragCentre, _dragMin, _dragMax;
    private double _dragAmount;
    private JsonObject[]? _dragOps;
    private string _readout = "";
    private (Vector3 from, Vector3 to)? _guide;

    public ModelEditorViewModel? Model => DataContext as ModelEditorViewModel;

    public ModelViewport()
    {
        Focusable = true;
        ClipToBounds = true;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Poll();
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
        if (!IsEffectivelyVisible || Model?.Bridge is not { } bridge) return;
        ResizeTarget();
        if (!bridge.TryGetModelPreviewFrame(ref _frame, _buffer, out int width, out int height)) return;
        if (_bitmap == null || _bitmap.PixelSize.Width != width || _bitmap.PixelSize.Height != height)
        {
            _bitmap?.Dispose();
            _bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96), PixelFormat.Bgra8888,
                AlphaFormat.Opaque);
        }
        using (var locked = _bitmap.Lock())
        {
            for (int row = 0; row < height; row++)
                Marshal.Copy(_buffer, row * width * 4, locked.Address + row * locked.RowBytes, width * 4);
        }
        InvalidateVisual();
    }

    // The engine draws at the control's size (in device pixels) once resizing settles on a new one.
    private void ResizeTarget()
    {
        var model = Model!;
        double scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        double w = Bounds.Width * scale, h = Bounds.Height * scale;
        if (w < 1 || h < 1) return;
        double fit = Math.Min(1, 1536 / Math.Max(w, h));
        int width = Math.Max(256, (int)(w * fit)), height = Math.Max(256, (int)(h * fit));
        if (Math.Abs(width - model.PreviewWidth) < 8 && Math.Abs(height - model.PreviewHeight) < 8) return;
        model.PreviewWidth = width;
        model.PreviewHeight = height;
        model.PushOptions();
    }

    private Point? Project(Vector3 point, Matrix viewProjection)
    {
        var clip = Vector4.Transform(new Vector4(point, 1), viewProjection);
        if (clip.W <= 1e-5f) return null;
        return new Point((clip.X / clip.W * 0.5 + 0.5) * Bounds.Width, (0.5 - clip.Y / clip.W * 0.5) * Bounds.Height);
    }

    // The selected part's centre and bounds, moved along while it is dragged.
    private bool Selected(out Vector3 centre, out Vector3 min, out Vector3 max)
    {
        centre = min = max = Vector3.Zero;
        var model = Model;
        if (model?.Document == null || model.Selection.Count == 0 || model.Report == null) return false;
        var part = model.Report.Parts.FirstOrDefault(p => p.Name == model.Selection[^1]);
        if (part == null) return false;
        min = new Vector3(part.Min[0], part.Min[1], part.Min[2]);
        max = new Vector3(part.Max[0], part.Max[1], part.Max[2]);
        centre = (min + max) * 0.5f;
        return true;
    }

    private static Vector3 Axis(int axis) => axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;
    private static float Get(Vector3 v, int axis) => axis == 0 ? v.X : axis == 1 ? v.Y : v.Z;
    private static readonly IBrush[] AxisBrushes = { Brushes.Red, Brushes.LimeGreen, Brushes.DodgerBlue };

    private List<Handle> Handles(Matrix viewProjection, Vector3 centre, Vector3 min, Vector3 max)
    {
        var handles = new List<Handle>();
        if (_tool == Tool.Size)
        {
            for (int axis = 0; axis < 3; axis++)
                foreach (int sign in new[] { -1, 1 })
                {
                    Vector3 face = centre + Axis(axis) * (sign > 0 ? Get(max - centre, axis) : Get(min - centre, axis));
                    if (Project(face, viewProjection) is { } p) handles.Add(new Handle(p, axis, sign));
                }
            return handles;
        }
        if (Project(centre, viewProjection) is not { } origin) return handles;
        if (_tool == Tool.Rotate)
        {
            handles.Add(new Handle(origin + new Point(70, 0), 2, 1));
            return handles;
        }
        for (int axis = 0; axis < 3; axis++)
        {
            if (Project(centre + Axis(axis), viewProjection) is not { } along) continue;
            Vector direction = along - origin;
            // An axis pointing at the camera has no length on screen and cannot be dragged.
            if (direction.Length < 4) continue;
            handles.Add(new Handle(origin + direction / direction.Length * 70, axis, 1));
        }
        return handles;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Black, bounds);
        if (_bitmap != null) context.DrawImage(_bitmap, bounds);

        var model = Model;
        if (model?.Bridge == null) return;
        Matrix viewProjection = model.Bridge.GetModelPreviewViewProjection();

        if (model.RigMode) RenderRig(context, model, viewProjection);
        bool points = Points(out _, out _, out _);
        if (points) RenderPoints(context, viewProjection);
        // The dots replace the handles while points are edited.
        if (!points && model.IsPartMode && Selected(out Vector3 centre, out Vector3 min, out Vector3 max))
        {
            if (_dragging != null) (centre, min, max) = (_dragCentre, _dragMin, _dragMax);
            if (_dragging != null && _tool == Tool.Move)
                centre += Axis(_dragging.Axis) * (float)_dragAmount;
            var origin = Project(centre, viewProjection);
            foreach (Handle handle in Handles(viewProjection, centre, min, max))
            {
                var brush = AxisBrushes[handle.Axis];
                if (_tool != Tool.Size && origin is { } from) context.DrawLine(new Pen(brush, 2), from, handle.At);
                if (_tool == Tool.Rotate && origin is { } c) context.DrawEllipse(null, new Pen(brush, 1), c, 70, 70);
                if (_tool == Tool.Size) context.DrawRectangle(brush, new Pen(Brushes.White, 1), new Rect(handle.At - new Point(5, 5), new Size(10, 10)));
                else context.DrawEllipse(brush, new Pen(Brushes.White, 1), handle.At, 6, 6);
            }
        }

        if (_guide is { } guide && Project(guide.from, viewProjection) is { } a && Project(guide.to, viewProjection) is { } b)
            context.DrawLine(new Pen(Brushes.Gold, 1, new DashStyle(new double[] { 4, 3 }, 0)), a, b);

        if (_readout.Length > 0) Label(context, _readout, _last + new Point(16, 16));
        Label(context, model.RigMode
            ? model.Animate ? "Animate: drag a ring to turn a bone  (Space play, K key, , . step, T edit bones)  Alt: no snapping"
            : model.TestPose ? "Test pose: drag a ring to turn a bone  (T animate)  Alt: no snapping"
                : "Edit bones: drag a joint, Shift: only this one  (E add child, Delete, F2 rename, T test pose)"
            : model.PaintMode
            ? model.PaintTool + " (B brush, E eraser, G fill, L line, I pick, [ ] size, X mirror)  right-drag turns"
            : points ? "Points: drag a dot, click a line to add one, Delete removes  (V leaves)  Alt: no snapping"
            : model.PointMode && model.Selection.Count > 0 ? "This shape has no points (lathe, extrude, sweep and mesh do)  (V leaves)"
            : _tool + " (W move, E rotate, R size, V points)  Alt: no snapping", new Point(8, Bounds.Height - 20));
    }

    private static void Label(DrawingContext context, string text, Point at)
    {
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            Typeface.Default, 11, Brushes.White);
        context.FillRectangle(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)),
            new Rect(at - new Point(4, 2), new Size(formatted.Width + 8, formatted.Height + 4)));
        context.DrawText(formatted, at);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        var model = Model;
        if (model == null) return;
        var point = e.GetCurrentPoint(this);
        _last = point.Position;
        e.Pointer.Capture(this);

        if (point.Properties.IsRightButtonPressed) _orbiting = true;
        else if (point.Properties.IsMiddleButtonPressed) _panning = true;
        else if (point.Properties.IsLeftButtonPressed && model.RigMode) RigPressed(model, point.Position, e.ClickCount);
        else if (point.Properties.IsLeftButtonPressed && model.PaintMode)
        {
            var (x, y) = PreviewPixel(model, point.Position);
            _painting = true;
            // Alt picks a colour with any tool.
            if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                var tool = model.PaintTool;
                model.PaintTool = PaintTool.Pick;
                model.BeginStroke(x, y);
                model.PaintTool = tool;
                _painting = false;
            }
            else model.BeginStroke(x, y);
        }
        else if (point.Properties.IsLeftButtonPressed && PointPressed(model, point.Position)) { }
        else if (point.Properties.IsLeftButtonPressed)
        {
            if (!Points(out _, out _, out _) && model.Bridge != null && Selected(out Vector3 centre, out Vector3 min, out Vector3 max))
            {
                var hit = Handles(model.Bridge.GetModelPreviewViewProjection(), centre, min, max)
                    .FirstOrDefault(h => Distance(h.At, point.Position) < 10);
                if (hit != null)
                {
                    _dragging = hit;
                    _dragStart = point.Position;
                    (_dragCentre, _dragMin, _dragMax) = (centre, min, max);
                    _dragAmount = 0;
                    _dragOps = null;
                    return;
                }
            }

            double scale = Bounds.Width > 0 ? model.PreviewWidth / Bounds.Width : 1;
            string? picked = model.Bridge?.PickModelPreviewPart((float)(point.Position.X * scale), (float)(point.Position.Y * scale));
            if (picked == null && e.ClickCount == 2) model.Frame(all: true);
            else if (model.Document != null)
                // A generated copy ("leg_2") selects the part that made it.
                model.Select(picked == null ? null : SourcePart(model, picked), e.KeyModifiers.HasFlag(KeyModifiers.Control));
        }
    }

    // Follows the tool; the other tools and the model mode keep the arrow.
    private void UpdateCursor()
    {
        Cursor? cursor = Model is not { PaintMode: true } model ? null : model.PaintTool switch
        {
            PaintTool.Brush => PaintCursors.Brush,
            PaintTool.Eraser => PaintCursors.Eraser,
            _ => null,
        };
        if (!ReferenceEquals(Cursor, cursor)) Cursor = cursor;
    }

    private static bool PaintKey(ModelEditorViewModel model, Key key)
    {
        switch (key)
        {
            case Key.B: model.PaintTool = PaintTool.Brush; break;
            case Key.E: model.PaintTool = PaintTool.Eraser; break;
            case Key.G: model.PaintTool = PaintTool.Fill; break;
            case Key.L: model.PaintTool = PaintTool.Line; break;
            case Key.I: model.PaintTool = PaintTool.Pick; break;
            case Key.X: model.BrushMirror = !model.BrushMirror; break;
            case Key.OemOpenBrackets:
                model.BrushPixels = Math.Max(1, model.BrushPixels - 1);
                model.BrushCentimetres = Math.Max(0.5, model.BrushCentimetres / 1.25);
                break;
            case Key.OemCloseBrackets:
                model.BrushPixels = Math.Min(16, model.BrushPixels + 1);
                model.BrushCentimetres = Math.Min(40, model.BrushCentimetres * 1.25);
                break;
            // Parts are not moved or deleted from the keyboard while painting.
            case Key.Delete or Key.Left or Key.Right or Key.Up or Key.Down or Key.W or Key.R: return true;
            default: return false;
        }
        model.RaisePaintChanged();
        return true;
    }

    private (float x, float y) PreviewPixel(ModelEditorViewModel model, Point at)
    {
        double scale = Bounds.Width > 0 ? model.PreviewWidth / Bounds.Width : 1;
        return ((float)(at.X * scale), (float)(at.Y * scale));
    }

    private static string? SourcePart(ModelEditorViewModel model, string name)
    {
        while (model.FindPart(name) == null)
        {
            int underscore = name.LastIndexOf('_');
            if (underscore <= 0) return null;
            name = name.Substring(0, underscore);
        }
        return name;
    }

    private static double Distance(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        UpdateCursor();
        var model = Model;
        if (model == null) return;
        Point at = e.GetPosition(this);
        Vector delta = at - _last;
        _last = at;

        if (_orbiting)
        {
            model.Yaw -= (float)delta.X * 0.5f;
            model.Pitch = Math.Clamp(model.Pitch + (float)delta.Y * 0.5f, -90, 90);
            model.PushCamera();
        }
        else if (_panning && model.Bridge != null && model.Report != null)
        {
            var size = model.Report.Bounds.Size;
            float radius = Math.Max(new Vector3(size[0], size[1], size[2]).Length() * 0.5f, 0.05f);
            float metresPerPixel = radius * 2.3f * model.Distance / (float)Math.Max(Bounds.Height, 1);
            float yaw = model.Yaw * MathF.PI / 180, pitch = model.Pitch * MathF.PI / 180;
            var right = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0);
            var up = new Vector3(-MathF.Sin(yaw) * MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Sin(pitch), MathF.Cos(pitch));
            model.Pan += (-right * (float)delta.X + up * (float)delta.Y) * metresPerPixel;
            model.PushCamera();
        }
        else if (_bone != null) RigDrag(model, at, e.KeyModifiers.HasFlag(KeyModifiers.Alt), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        else if (_pointDrag != null) DragPoint(at, e.KeyModifiers.HasFlag(KeyModifiers.Alt));
        else if (_dragging != null) Drag(at, e.KeyModifiers.HasFlag(KeyModifiers.Alt));
        else if (_painting)
        {
            var (x, y) = PreviewPixel(model, at);
            model.MoveStroke(x, y);
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Model is not { } model) return;
        model.Distance = Math.Clamp(model.Distance * MathF.Pow(0.88f, (float)e.Delta.Y), 0.05f, 20);
        model.PushCamera();
        e.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _orbiting = _panning = false;
        e.Pointer.Capture(null);
        if (Model is { } rigged) RigReleased(rigged);
        PointReleased();
        if (_painting && Model is { } model)
        {
            var (x, y) = PreviewPixel(model, e.GetPosition(this));
            model.EndStroke(x, y);
            _painting = false;
        }
        if (_dragging != null)
        {
            // One drag is one step in the history.
            if (_dragOps != null) Model?.Apply(_tool.ToString().ToLowerInvariant() + " " + Model.Selection[^1],
                _dragOps.Select(o => (JsonObject)o.DeepClone()).ToArray());
            else if (Model?.Document != null) Model.Preview(Model.Document.Text);
            _dragging = null;
            _dragOps = null;
            _guide = null;
            _readout = "";
            InvalidateVisual();
        }
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  HANDLE DRAGGING
    ////////////////////////////////////////////////////////////////////////////////

    private void Drag(Point at, bool free)
    {
        var model = Model!;
        if (model.Bridge == null || model.Document == null || _dragging == null) return;
        Matrix viewProjection = model.Bridge.GetModelPreviewViewProjection();
        string name = model.Selection[^1];
        _guide = null;

        if (_tool == Tool.Rotate)
        {
            double angle = (at.X - _dragStart.X) * 0.6;
            if (!free) angle = Math.Round(angle / model.AngleStep) * model.AngleStep;
            if (angle == _dragAmount) return;
            _dragAmount = angle;
            _readout = angle.ToString("0.#", CultureInfo.InvariantCulture) + " deg";
            _dragOps = angle == 0 ? null : new[]
            {
                new JsonObject
                {
                    ["op"] = "move", ["ids"] = new JsonArray(name), ["by"] = new JsonArray(0, 0, 0), ["rotateZ"] = angle,
                },
            };
        }
        else
        {
            // Metres along the axis: the drag measured against one metre of it on screen.
            Vector3 anchor = _dragCentre;
            if (Project(anchor, viewProjection) is not { } from || Project(anchor + Axis(_dragging.Axis), viewProjection) is not { } to)
                return;
            Vector direction = to - from;
            double length2 = direction.X * direction.X + direction.Y * direction.Y;
            if (length2 < 16) return;
            Vector moved = at - _dragStart;
            double amount = (moved.X * direction.X + moved.Y * direction.Y) / length2;
            if (!free) amount = Snap(name, _dragging, amount, 8 / Math.Sqrt(length2));
            if (amount == _dragAmount) return;
            _dragAmount = amount;
            _dragOps = amount == 0 ? null : _tool == Tool.Move ? MoveOps(name, _dragging.Axis, amount) : SizeOps(name, _dragging, amount);
            float size = Get(_dragMax - _dragMin, _dragging.Axis) + (_tool == Tool.Size ? (float)amount * _dragging.Sign : 0);
            _readout = _tool == Tool.Move
                ? (amount >= 0 ? "+" : "") + amount.ToString("0.###", CultureInfo.InvariantCulture) + " m"
                : size.ToString("0.###", CultureInfo.InvariantCulture) + " m";
        }

        if (_dragOps == null) model.Preview(model.Document.Text);
        else
        {
            var ops = new JsonArray(_dragOps.Select(o => (JsonNode)o.DeepClone()).ToArray());
            var result = model.Document.Apply(model.Document.Revision, ops, ModelEditorViewModel.Author, "drag", dryRun: true);
            if (result.Text != null) model.Preview(result.Text);
            else _dragOps = null;
        }
        InvalidateVisual();
    }

    // Faces and centres of other parts first (with a guide line), then the grid step.
    private double Snap(string name, Handle handle, double amount, double reach)
    {
        var model = Model!;
        int axis = handle.Axis;
        float[] mine = _tool == Tool.Move
            ? new[] { Get(_dragMin, axis), Get(_dragCentre, axis), Get(_dragMax, axis) }
            : new[] { Get(handle.Sign > 0 ? _dragMax : _dragMin, axis) };

        double best = Math.Min(reach, model.SnapStep * 0.75);
        double? snapped = null;
        foreach (var part in model.Report?.Parts ?? Array.Empty<Engine.Recources.ModelGeneration.ModelPartReport>())
        {
            if (part.Name == name) continue;
            foreach (float target in new[] { part.Min[axis], (part.Min[axis] + part.Max[axis]) / 2, part.Max[axis] })
                foreach (float edge in mine)
                {
                    double miss = Math.Abs(edge + amount - target);
                    if (miss >= best) continue;
                    best = miss;
                    snapped = target - edge;
                    var at = new Vector3((part.Min[0] + part.Max[0]) / 2, (part.Min[1] + part.Max[1]) / 2, (part.Min[2] + part.Max[2]) / 2);
                    Vector3 to = _dragCentre;
                    Set(ref at, axis, target);
                    Set(ref to, axis, target);
                    _guide = (at, to);
                }
        }
        return snapped ?? Math.Round(amount / model.SnapStep) * model.SnapStep;
    }

    private static void Set(ref Vector3 v, int axis, float value)
    {
        if (axis == 0) v.X = value;
        else if (axis == 1) v.Y = value;
        else v.Z = value;
    }

    // A world offset in the space of the part's parent group.
    private Vector3 ToParent(string name, Vector3 world)
    {
        Matrix parents = Matrix.Identity;
        foreach (JsonObject parent in Model!.ParentsOf(name))
            parents = Matrix.CreateScale(Vector(parent, "scale", Vector3.One)) *
                      Engine.Recources.ModelGeneration.ModelBuilder.Rotation(Vector(parent, "rotation", Vector3.Zero)) * parents;
        return Vector3.TransformNormal(world, Matrix.Invert(parents));
    }

    private static Vector3 Vector(JsonObject part, string field, Vector3 fallback)
    {
        if (SpecDocument.Field(part, field) is not JsonArray array || array.Count != 3) return fallback;
        var v = new[] { fallback.X, fallback.Y, fallback.Z };
        for (int i = 0; i < 3; i++)
            if (array[i] is JsonValue value && value.TryGetValue(out double d)) v[i] = (float)d;
        return new Vector3(v[0], v[1], v[2]);
    }

    private JsonObject[] MoveOps(string name, int axis, double amount)
    {
        Vector3 by = ToParent(name, Axis(axis) * (float)amount);
        var ids = new JsonArray(Model!.Selection.Select(n => (JsonNode)n).ToArray());
        return new[]
        {
            new JsonObject
            {
                ["op"] = "move", ["ids"] = ids,
                ["by"] = new JsonArray(Math.Round(by.X, 4), Math.Round(by.Y, 4), Math.Round(by.Z, 4)),
            },
        };
    }

    // Changes the shape's real fields; the face opposite the dragged one stays where it is.
    private JsonObject[]? SizeOps(string name, Handle handle, double amount)
    {
        var model = Model!;
        var root = model.Root;
        var part = model.FindPart(name, root);
        if (root == null || part == null) return null;
        double grow = amount * handle.Sign;
        double oldSize = Get(_dragMax - _dragMin, handle.Axis);
        if (oldSize + grow < 0.001) return null;

        // The world axis in the part's own space.
        Matrix rotation = Engine.Recources.ModelGeneration.ModelBuilder.Rotation(Vector(part, "rotation", Vector3.Zero));
        Vector3 local = Vector3.TransformNormal(ToParent(name, Axis(handle.Axis)), Matrix.Transpose(rotation));
        int axis = Math.Abs(local.X) >= Math.Abs(local.Y) && Math.Abs(local.X) >= Math.Abs(local.Z) ? 0
            : Math.Abs(local.Y) >= Math.Abs(local.Z) ? 1 : 2;

        var fields = new JsonObject();
        var parameters = new JsonObject();
        var existing = SpecDocument.Field(root, "params") as JsonObject;
        JsonNode Grown(JsonNode? node, double fallback, double by)
        {
            if (node is JsonValue v && v.TryGetValue(out string? formula))
            {
                string trimmed = formula!.TrimStart('=').Trim();
                // A lone parameter is what the person means to change; anything else keeps the formula and adds to it.
                if (existing != null && existing[trimmed] is JsonValue p && p.TryGetValue(out double value))
                {
                    parameters[trimmed] = Math.Round(value + by, 4);
                    return formula;
                }
                return "=(" + trimmed + ")" + (by < 0 ? "-" : "+") + Math.Abs(by).ToString("0.####", CultureInfo.InvariantCulture);
            }
            double old = node is JsonValue n && n.TryGetValue(out double d) ? d : fallback;
            return Math.Round(old + by, 4);
        }

        string shape = SpecDocument.Str(part, "shape") ?? "";
        bool shift = true;
        if (shape is "box" or "plane")
        {
            var size = SpecDocument.Field(part, "size") as JsonArray;
            int count = shape == "box" ? 3 : 2;
            if (axis >= count) return null;
            var result = new JsonArray();
            for (int i = 0; i < count; i++)
                result.Add(i == axis ? Grown(size?[i], 1, grow) : size?[i]?.DeepClone() ?? 1);
            fields["size"] = result;
        }
        else if (shape is "cylinder" or "cone" or "capsule" && axis == 2)
            fields["height"] = Grown(SpecDocument.Field(part, "height"), 1, grow);
        else if (shape is "cylinder" or "cone" or "capsule" or "sphere" or "torus")
        {
            if (shape == "torus" && axis == 2)
                fields["tube"] = Grown(SpecDocument.Field(part, "tube"), 0.1, grow / 2);
            else
            {
                foreach (string field in new[] { "radius", "radiusTop", "radiusBottom" })
                    if (field == "radius" || SpecDocument.Field(part, field) != null)
                        fields[field] = Grown(SpecDocument.Field(part, field), 0.5, grow / 2);
            }
        }
        else
        {
            // Drawn shapes have no size field of their own, so their scale changes.
            var scale = Vector(part, "scale", Vector3.One);
            var values = new[] { scale.X, scale.Y, scale.Z };
            values[axis] *= (float)((oldSize + grow) / Math.Max(oldSize, 0.001));
            fields["scale"] = new JsonArray(Math.Round(values[0], 4), Math.Round(values[1], 4), Math.Round(values[2], 4));
        }

        var ops = new List<JsonObject> { new JsonObject { ["op"] = "set", ["id"] = name, ["fields"] = fields } };
        if (parameters.Count > 0)
        {
            var merged = (JsonObject)existing!.DeepClone();
            foreach (var (key, value) in parameters) merged[key] = value?.DeepClone();
            ops.Add(new JsonObject { ["op"] = "document", ["fields"] = new JsonObject { ["params"] = merged } });
        }
        if (shift && SpecDocument.Field(part, "on") == null)
        {
            Vector3 by = ToParent(name, Axis(handle.Axis) * (float)(amount / 2));
            ops.Add(new JsonObject
            {
                ["op"] = "move", ["ids"] = new JsonArray(name),
                ["by"] = new JsonArray(Math.Round(by.X, 4), Math.Round(by.Y, 4), Math.Round(by.Z, 4)),
            });
        }
        return ops.ToArray();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Model is not { } model) return;
        bool control = e.KeyModifiers.HasFlag(KeyModifiers.Control);
        double step = model.SnapStep;
        e.Handled = true;
        if (model.PaintMode && !control && PaintKey(model, e.Key))
        {
            UpdateCursor();
            return;
        }
        if (model.Animate && control && ClipTimeline.Handle(model, e.Key, e.KeyModifiers) ||
            model.RigMode && !control && RigKey(model, e.Key, e.KeyModifiers.HasFlag(KeyModifiers.Shift)) ||
            model.RigMode && control && e.Key is Key.D or Key.C or Key.V)
        {
            InvalidateVisual();
            return;
        }
        if (!control && PointKey(model, e.Key))
        {
            InvalidateVisual();
            return;
        }
        switch (e.Key)
        {
            case Key.V when !control: model.PointMode = !model.PointMode; break;
            case Key.Z when control: model.UndoCommand.Execute(null); break;
            case Key.Y when control: model.RedoCommand.Execute(null); break;
            case Key.D when control: model.DuplicateCommand.Execute(null); break;
            case Key.C when control: model.Copy(); break;
            case Key.V when control: model.Paste(); break;
            case Key.W when !control: model.HandleTool = nameof(Tool.Move); break;
            case Key.E when !control: model.HandleTool = nameof(Tool.Rotate); break;
            case Key.R when !control: model.HandleTool = nameof(Tool.Size); break;
            case Key.F: model.Frame(all: false); break;
            case Key.Delete: model.DeleteCommand.Execute(null); break;
            case Key.Escape: model.Select(null, false); break;
            case Key.Left: model.Nudge(-step, 0, 0); break;
            case Key.Right: model.Nudge(step, 0, 0); break;
            case Key.Up: model.Nudge(0, e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0 : step, e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? step : 0); break;
            case Key.Down: model.Nudge(0, e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0 : -step, e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? -step : 0); break;
            default: e.Handled = false; break;
        }
        InvalidateVisual();
    }
}
