using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.ViewModels;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Color = Avalonia.Media.Color;
using Point = Avalonia.Point;
using Vector = Avalonia.Vector;
using Vector3 = Microsoft.Xna.Framework.Vector3;
using Vector4 = Microsoft.Xna.Framework.Vector4;

namespace Anvil.Controls;

// The selected part's points as dots on the model: drag one, click a line to add one, Delete removes it.
public sealed partial class ModelViewport
{
    private sealed record Dot(string Field, int Hole, int Index);

    private sealed class PointDrag
    {
        public required string Part;
        public required JsonObject Json;
        public required PointList List;
        public required int Index;
        public required Matrix World;
        public Vector3 Start;
        public Point Pressed;
        /// <summary>The fields of a point just added; dropping it without a drag keeps them.</summary>
        public JsonObject? Added;
        public JsonObject? Fields;
    }

    private Dot? _dot;
    private PointDrag? _pointDrag;

    private static Color DotColor(string field, string? shape) =>
        field == "path" ? Colors.Orange : field == "profile" && shape == "sweep" ? Colors.Cyan : Colors.White;

    // The part being edited and its points, or false when points are off or this shape has none.
    private bool Points(out string name, out PartPlace place, out List<PointList> lists)
    {
        name = "";
        place = null!;
        lists = null!;
        if (Model is not { PointMode: true, IsPartMode: true, Report: { } report } model || model.Selection.Count == 0) return false;
        name = model.Selection[^1];
        if (!report.Places.TryGetValue(name, out var found)) return false;
        place = found;
        lists = PartPoints.Of(place.Part);
        return lists.Count > 0;
    }

    private void RenderPoints(DrawingContext context, Matrix viewProjection)
    {
        if (!Points(out _, out var place, out var lists)) return;
        foreach (var list in lists)
        {
            var colour = DotColor(list.Field, place.Part.Shape);
            var at = list.Points.Select(p => Project(Vector3.Transform(p, place.World), viewProjection)).ToList();
            var line = new Pen(new SolidColorBrush(colour, 0.7), 1.5);
            foreach (var (a, b) in list.Edges)
                if (at[a] is { } from && at[b] is { } to) context.DrawLine(line, from, to);
            for (int i = 0; i < at.Count; i++)
            {
                if (at[i] is not { } p) continue;
                bool chosen = _dot == new Dot(list.Field, list.Hole, i);
                context.DrawEllipse(chosen ? Brushes.Gold : new SolidColorBrush(colour), new Pen(Brushes.Black, 1), p,
                    chosen ? 6 : 4.5, chosen ? 6 : 4.5);
            }
        }
    }

    // True when the press was on a dot or a line.
    private bool PointPressed(ModelEditorViewModel model, Point at)
    {
        if (model.Bridge == null || model.Document == null || !Points(out string name, out var place, out var lists)) return false;
        if (model.FindPart(name) is not { } json) return false;
        Matrix viewProjection = model.Bridge.GetModelPreviewViewProjection();

        PointList? hitList = null;
        int hit = -1;
        double depth = double.MaxValue;
        foreach (var list in lists)
            for (int i = 0; i < list.Points.Count; i++)
            {
                var world = Vector3.Transform(list.Points[i], place.World);
                if (Project(world, viewProjection) is not { } p || Distance(p, at) > 9) continue;
                // The nearer of two dots that cover each other.
                double w = Vector4.Transform(new Vector4(world, 1), viewProjection).W;
                if (w >= depth) continue;
                (hitList, hit, depth) = (list, i, w);
            }

        JsonObject? added = null;
        var target = (JsonObject)json.DeepClone();
        if (hitList == null)
        {
            int edge = -1;
            float along = 0;
            double nearest = 7;
            foreach (var list in lists)
                for (int e = 0; e < list.Edges.Count; e++)
                {
                    if (Project(Vector3.Transform(list.Points[list.Edges[e].A], place.World), viewProjection) is not { } a ||
                        Project(Vector3.Transform(list.Points[list.Edges[e].B], place.World), viewProjection) is not { } b)
                        continue;
                    double dx = b.X - a.X, dy = b.Y - a.Y, length = dx * dx + dy * dy;
                    double t = length < 1 ? 0 : Math.Clamp(((at.X - a.X) * dx + (at.Y - a.Y) * dy) / length, 0, 1);
                    double miss = Distance(new Point(a.X + dx * t, a.Y + dy * t), at);
                    if (miss >= nearest) continue;
                    (hitList, edge, along, nearest) = (list, e, (float)t, miss);
                }
            if (hitList == null)
            {
                _dot = null;
                return false;
            }
            added = PartPoints.Insert(json, place.Part, hitList, edge, along, out hit);
            if (added == null) return true;
            foreach (var (key, value) in added) target[key] = value?.DeepClone();
            // The list as it is with the new point, to drag it on.
            var (from, to) = hitList.Edges[edge];
            var point = Vector3.Lerp(hitList.Points[from], hitList.Points[to], along);
            hitList.Points.Insert(hit, point);
        }

        _dot = new Dot(hitList.Field, hitList.Hole, hit);
        _pointDrag = new PointDrag
        {
            Part = name, Json = target, List = hitList, Index = hit, World = place.World, Pressed = at, Added = added,
        };
        if (PointUnder(_pointDrag, at, viewProjection) is { } start) _pointDrag.Start = start;
        else _readout = "Turn the view: this point moves in a plane you are looking along";
        model.Bridge.SetModelPreviewFrameHeld(true);
        if (added != null) PreviewPoints(model, _pointDrag, added);
        InvalidateVisual();
        return true;
    }

    // Where the cursor's ray meets the plane the point moves in, in the part's space.
    private Vector3? PointUnder(PointDrag drag, Point at, Matrix viewProjection)
    {
        Matrix inverse = Matrix.Invert(viewProjection);
        Vector3 Unproject(Point p, float z)
        {
            var v = Vector4.Transform(new Vector4((float)(p.X / Bounds.Width * 2 - 1), (float)(1 - p.Y / Bounds.Height * 2), z, 1), inverse);
            return new Vector3(v.X, v.Y, v.Z) / v.W;
        }

        Vector3 origin = Unproject(at, 0), direction = Vector3.Normalize(Unproject(at, 1) - origin);
        var list = drag.List;
        Vector3 through, normal;
        if (list.Flat)
        {
            Matrix toLocal = Matrix.Invert(drag.World);
            Vector3 end = Vector3.Transform(origin + direction, toLocal);
            origin = Vector3.Transform(origin, toLocal);
            direction = Vector3.Normalize(end - origin);
            (through, normal) = (list.Origin, list.Normal);
        }
        else
        {
            // Free points move in the plane facing the camera.
            var middle = new Point(Bounds.Width / 2, Bounds.Height / 2);
            normal = Vector3.Normalize(Unproject(middle, 1) - Unproject(middle, 0));
            through = Vector3.Transform(list.Points[drag.Index], drag.World);
        }
        float facing = Vector3.Dot(direction, normal);
        if (MathF.Abs(facing) < 0.08f) return null;
        Vector3 hit = origin + direction * (Vector3.Dot(through - origin, normal) / facing);
        return list.Flat ? hit : Vector3.Transform(hit, Matrix.Invert(drag.World));
    }

    private void DragPoint(Point at, bool free)
    {
        var model = Model!;
        var drag = _pointDrag!;
        // A click on a dot only selects it.
        if (model.Bridge == null || drag.Fields == null && Distance(at, drag.Pressed) < 3) return;
        if (PointUnder(drag, at, model.Bridge.GetModelPreviewViewProjection()) is not { } now)
        {
            _readout = "Turn the view: this point moves in a plane you are looking along";
            InvalidateVisual();
            return;
        }
        float snap = free ? 0 : (float)Math.Min(model.SnapStep, 0.05);
        var moved = PartPoints.Move(drag.Json, drag.List, drag.Index, drag.Start, now, snap);
        var fields = drag.Added == null ? new JsonObject() : (JsonObject)drag.Added.DeepClone();
        if (moved != null)
            foreach (var (key, value) in moved) fields[key] = value?.DeepClone();
        if (fields.Count == 0)
        {
            drag.Fields = null;
            if (model.Document != null) model.Preview(model.Document.Text);
            return;
        }
        if (PreviewPoints(model, drag, fields)) drag.Fields = fields;
        var coordinates = drag.List.Coordinates(drag.List.Points[drag.Index] + (now - drag.Start));
        _readout = drag.List.Flat ? $"{coordinates.X:0.###}, {coordinates.Y:0.###}"
            : $"{coordinates.X:0.###}, {coordinates.Y:0.###}, {coordinates.Z:0.###}";
        InvalidateVisual();
    }

    private static JsonObject SetOp(string part, JsonObject fields) =>
        new() { ["op"] = "set", ["id"] = part, ["fields"] = fields.DeepClone() };

    // False when the shape would not build (an outline crossing itself); the dot stays at the last good place.
    private static bool PreviewPoints(ModelEditorViewModel model, PointDrag drag, JsonObject fields)
    {
        if (model.Document == null) return false;
        var result = model.Document.Apply(model.Document.Revision, new JsonArray(SetOp(drag.Part, fields)),
            ModelEditorViewModel.Author, "points", dryRun: true);
        if (result.Text == null) return false;
        model.Preview(result.Text);
        return true;
    }

    private void PointReleased()
    {
        if (_pointDrag is not { } drag || Model is not { } model) return;
        _pointDrag = null;
        _readout = "";
        model.Bridge?.SetModelPreviewFrameHeld(false);
        var fields = drag.Fields ?? drag.Added;
        if (fields != null) model.Apply((drag.Added != null ? "add a point to " : "move a point of ") + drag.Part, SetOp(drag.Part, fields));
        else if (model.Document != null) model.Preview(model.Document.Text);
        InvalidateVisual();
    }

    // Delete and Escape act on the chosen dot; in points mode Delete never removes the part.
    private bool PointKey(ModelEditorViewModel model, Key key)
    {
        if (!model.PointMode || !model.IsPartMode) return false;
        if (key == Key.Escape && _dot != null)
        {
            _dot = null;
            return true;
        }
        if (key != Key.Delete || !Points(out string name, out var place, out var lists)) return false;
        var list = lists.FirstOrDefault(l => _dot != null && l.Field == _dot.Field && l.Hole == _dot.Hole);
        if (list != null && model.FindPart(name) is { } json && PartPoints.Remove(json, place.Part, list, _dot!.Index) is { } fields)
        {
            model.Apply("remove a point from " + name, SetOp(name, fields));
            _dot = null;
        }
        return true;
    }
}
