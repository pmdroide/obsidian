using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Anvil.ViewModels;
using Engine.Animation;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Engine.Recources.ModelGeneration;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Quaternion = Microsoft.Xna.Framework.Quaternion;
using Vector3 = Microsoft.Xna.Framework.Vector3;

namespace Anvil.Controls;

/// <summary>Rig mode's overlay: the bones over the picture, joint dragging and the test pose's rings.</summary>
public sealed partial class ModelViewport
{
    private const double RingPixels = 55;

    // A joint being dragged (Axis -1 = in the view plane) or a ring being turned.
    private string? _bone;
    private int _boneAxis;
    private bool _turning, _rootDrag;
    private Vector3 _rootStart, _limbEnd;
    private bool _limbDrag, _poleDrag;
    private (Dictionary<string, Quaternion> Turns, Vector3 Root) _limbFrom;
    private Vector3 _boneStart, _boneMoved;
    private Quaternion _boneRotation, _parentRotation;
    private double _ringStart;
    private Point _boneFrom;

    private static float Degrees(float radians) => radians * 180 / MathF.PI;

    // Camera right, up and forward, from the orbit angles.
    private static (Vector3 right, Vector3 up, Vector3 forward) CameraAxes(ModelEditorViewModel model)
    {
        float yaw = model.Yaw * MathF.PI / 180, pitch = model.Pitch * MathF.PI / 180;
        var right = new Vector3(MathF.Cos(yaw), MathF.Sin(yaw), 0);
        var up = new Vector3(-MathF.Sin(yaw) * MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Sin(pitch), MathF.Cos(pitch));
        return (right, up, Vector3.Cross(up, right));
    }

    private double PixelsPerMetre(ModelEditorViewModel model, Vector3 at, Matrix viewProjection) =>
        Project(at, viewProjection) is { } a && Project(at + CameraAxes(model).right, viewProjection) is { } b
            ? Math.Max(Distance(a, b), 1) : 100;

    private List<Point> Ring(ModelEditorViewModel model, Vector3 centre, int axis, Matrix viewProjection)
    {
        float radius = (float)(RingPixels / PixelsPerMetre(model, centre, viewProjection));
        Vector3 a = Axis((axis + 1) % 3), b = Axis((axis + 2) % 3);
        var points = new List<Point>();
        for (int i = 0; i <= 48; i++)
        {
            float angle = i / 48f * MathF.Tau;
            if (Project(centre + (a * MathF.Cos(angle) + b * MathF.Sin(angle)) * radius, viewProjection) is { } p) points.Add(p);
        }
        return points;
    }

    private void RenderRig(DrawingContext context, ModelEditorViewModel model, Matrix viewProjection)
    {
        var bones = model.PreviewBones();
        if (model.Animate && model.OnionSkin && !model.Playing) RenderOnion(context, model, viewProjection);
        var outline = new Pen(new SolidColorBrush(Color.FromArgb(230, 255, 214, 120)), 1);
        var chosen = new Pen(Brushes.Orange, 2);
        foreach (RigBone bone in bones)
        {
            if (Project(bone.Head, viewProjection) is not { } head || Project(bone.Tail, viewProjection) is not { } tail) continue;
            bool selected = bone.Name == model.SelectedBone;
            // A thin diamond, widest near the head.
            Vector along = tail - head;
            if (along.Length > 4)
            {
                var side = new Vector(-along.Y, along.X) / along.Length * Math.Min(5, along.Length * 0.12);
                Point middle = head + along * 0.2;
                var pen = selected ? chosen : outline;
                context.DrawLine(pen, head, middle + side);
                context.DrawLine(pen, middle + side, tail);
                context.DrawLine(pen, tail, middle - side);
                context.DrawLine(pen, middle - side, head);
            }
            context.DrawEllipse(selected ? Brushes.Orange : Brushes.White, new Pen(Brushes.Black, 1), head,
                selected ? 5.5 : 3.5, selected ? 5.5 : 3.5);
        }

        if (bones.FirstOrDefault(b => b.Name == model.SelectedBone) is not { } current ||
            Project(current.Head, viewProjection) is not { } origin) return;
        foreach (RigBone pinned in bones.Where(b => model.Pins.ContainsKey(b.Name)))
            if (Project(pinned.Head, viewProjection) is { } at)
                context.DrawRectangle(null, new Pen(PinBrush, 2), new Rect(at.X - 7, at.Y - 7, 14, 14));
        Label(context, current.Name, origin + new Point(10, -18));
        if (MovesLimb(model, current.Name) is { } limb)
        {
            foreach (Handle handle in BoneHandles(current.Head, viewProjection))
            {
                context.DrawLine(new Pen(AxisBrushes[handle.Axis], 2), origin, handle.At);
                context.DrawEllipse(AxisBrushes[handle.Axis], new Pen(Brushes.White, 1), handle.At, 5, 5);
            }
            if (PolePoint(model, limb, bones) is { } pole && Project(pole.At, viewProjection) is { } knob &&
                Project(pole.Joint, viewProjection) is { } joint)
            {
                context.DrawLine(new Pen(PinBrush, 1, DashStyle.Dash), joint, knob);
                context.DrawEllipse(PinBrush, new Pen(Brushes.White, 1), knob, 6, 6);
            }
            return;
        }
        // Animate has both: rings turn the bone, and the root also has the move handles.
        if (model.TestPose || model.Animate)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                var ring = Ring(model, current.Head, axis, viewProjection);
                var pen = new Pen(AxisBrushes[axis], _turning && _boneAxis == axis ? 3 : 1.5);
                for (int i = 1; i < ring.Count; i++) context.DrawLine(pen, ring[i - 1], ring[i]);
            }
        }
        if (_tool == Tool.Move && (model.IsEditBones || model.Animate && IsRoot(model, current.Name)))
            foreach (Handle handle in BoneHandles(current.Head, viewProjection))
            {
                context.DrawLine(new Pen(AxisBrushes[handle.Axis], 2), origin, handle.At);
                context.DrawEllipse(AxisBrushes[handle.Axis], new Pen(Brushes.White, 1), handle.At, 5, 5);
            }
    }

    private static bool IsRoot(ModelEditorViewModel model, string bone) =>
        model.FindBone(bone) is { } item && Engine.Recources.SpecDocuments.SpecDocument.Str(item, "parent") == null;

    // The bones at the previous and next key, faint.
    private void RenderOnion(DrawingContext context, ModelEditorViewModel model, Matrix viewProjection)
    {
        var times = model.ClipEntries().Select(e => e.Time).Distinct().OrderBy(t => t).ToList();
        foreach (var (found, color) in new[]
                 {
                     (times.Where(t => t < model.Playhead - 0.001).Cast<double?>().LastOrDefault(), Color.FromArgb(120, 120, 170, 255)),
                     (times.Where(t => t > model.Playhead + 0.001).Cast<double?>().FirstOrDefault(), Color.FromArgb(120, 140, 230, 150)),
                 })
        {
            if (found is not { } time) continue;
            var pen = new Pen(new SolidColorBrush(color), 1.5);
            foreach (RigBone bone in model.BonesAt(time))
                if (Project(bone.Head, viewProjection) is { } head && Project(bone.Tail, viewProjection) is { } tail)
                    context.DrawLine(pen, head, tail);
        }
    }

    private static readonly IBrush PinBrush = new SolidColorBrush(Color.FromRgb(200, 120, 255));

    // With the Move tool a hand, foot or chain tip is moved with IK; the rotate tool (E) turns it like any bone.
    private IkPose.Limb? MovesLimb(ModelEditorViewModel model, string bone) =>
        (model.TestPose || model.Animate) && _tool == Tool.Move ? model.LimbOf(bone) : null;

    // Out from the elbow or knee, the way it points.
    private static (Vector3 At, Vector3 Joint)? PolePoint(ModelEditorViewModel model, IkPose.Limb limb, IReadOnlyList<RigBone> bones)
    {
        if (!limb.TwoBone) return null;
        var names = model.BoneItems().Select(b => Engine.Recources.SpecDocuments.SpecDocument.Str(b, "name")).ToList();
        var chain = limb.Bones.Select(i => bones.FirstOrDefault(b => b.Name == names[i])).ToList();
        if (chain.Any(b => b == null)) return null;
        Vector3 root = chain[0]!.Head, joint = chain[1]!.Head, along = chain[2]!.Head - root;
        along = along.LengthSquared() > 1e-8f ? Vector3.Normalize(along) : Vector3.UnitZ;
        Vector3 out_ = joint - root - along * Vector3.Dot(joint - root, along);
        out_ = out_.Length() > 0.01f ? Vector3.Normalize(out_) : IkPose.IsFoot(names[limb.Bones[2]]) ? -Vector3.UnitY : Vector3.UnitY;
        return (joint + out_ * 0.3f, joint);
    }

    private IEnumerable<Handle> BoneHandles(Vector3 head, Matrix viewProjection)
    {
        if (Project(head, viewProjection) is not { } origin) yield break;
        for (int axis = 0; axis < 3; axis++)
        {
            if (Project(head + Axis(axis), viewProjection) is not { } along) continue;
            Vector direction = along - origin;
            if (direction.Length >= 4) yield return new Handle(origin + direction / direction.Length * 55, axis, 1);
        }
    }

    private static double SegmentDistance(Point p, Point a, Point b)
    {
        Vector ab = b - a, ap = p - a;
        double length = ab.X * ab.X + ab.Y * ab.Y;
        double t = length < 1e-9 ? 0 : Math.Clamp((ap.X * ab.X + ap.Y * ab.Y) / length, 0, 1);
        return Distance(p, a + ab * t);
    }

    private void RigPressed(ModelEditorViewModel model, Point at, int clicks)
    {
        if (model.Bridge == null) return;
        Matrix viewProjection = model.Bridge.GetModelPreviewViewProjection();
        var bones = model.PreviewBones();
        _boneFrom = at;
        _boneMoved = Vector3.Zero;
        _dragOps = null;

        _rootDrag = false;
        _limbDrag = false;
        _poleDrag = false;
        if (model.Animate) model.Playing = false;
        if (bones.FirstOrDefault(b => b.Name == model.SelectedBone) is { } current)
        {
            if (MovesLimb(model, current.Name) is { } limb)
            {
                if (PolePoint(model, limb, bones) is { } pole && Project(pole.At, viewProjection) is { } knob && Distance(knob, at) < 10)
                {
                    StartLimb(model, current, -1, pole.At, true);
                    return;
                }
                if (BoneHandles(current.Head, viewProjection).FirstOrDefault(h => Distance(h.At, at) < 9) is { } grabbed)
                {
                    StartLimb(model, current, grabbed.Axis, current.Head, false);
                    return;
                }
            }
            else if (model.TestPose || model.Animate)
            {
                for (int axis = 0; axis < 3; axis++)
                {
                    var ring = Ring(model, current.Head, axis, viewProjection);
                    if (!ring.Skip(1).Select((p, i) => SegmentDistance(at, ring[i], p)).Any(d => d < 7)) continue;
                    StartTurn(model, current, axis, viewProjection, at);
                    return;
                }
            }
            if (_tool == Tool.Move && (model.IsEditBones || model.Animate && IsRoot(model, current.Name)) &&
                BoneHandles(current.Head, viewProjection).FirstOrDefault(h => Distance(h.At, at) < 9) is { } handle)
            {
                (_bone, _boneAxis, _boneStart) = (current.Name, handle.Axis, current.Head);
                if (model.Animate) (_rootDrag, _rootStart) = (true, model.CurrentRoot());
                return;
            }
        }

        // The nearest joint, else the nearest bone, else the part under the mouse.
        RigBone? hit = bones.Select(b => (b, d: Project(b.Head, viewProjection) is { } p ? Distance(p, at) : 1e9))
            .Where(x => x.d < 10).OrderBy(x => x.d).Select(x => x.b).FirstOrDefault();
        bool joint = hit != null;
        hit ??= bones.Select(b => (b, d: Project(b.Head, viewProjection) is { } h && Project(b.Tail, viewProjection) is { } t
                ? SegmentDistance(at, h, t) : 1e9))
            .Where(x => x.d < 6).OrderBy(x => x.d).Select(x => x.b).FirstOrDefault();
        if (hit != null)
        {
            model.SelectBone(hit.Name);
            // Pressing a joint and dragging moves it straight away, in the view plane.
            if (joint && MovesLimb(model, hit.Name) != null) StartLimb(model, hit, -1, hit.Head, false);
            else if (joint && _tool == Tool.Move && (model.IsEditBones || model.Animate && IsRoot(model, hit.Name)))
            {
                (_bone, _boneAxis, _boneStart) = (hit.Name, -1, hit.Head);
                if (model.Animate) (_rootDrag, _rootStart) = (true, model.CurrentRoot());
            }
            return;
        }

        var (x, y) = PreviewPixel(model, at);
        string? picked = model.Bridge.PickModelPreviewPart(x, y);
        if (picked == null && clicks == 2) model.Frame(all: true);
        model.Select(picked == null ? null : SourcePart(model, picked), false);
    }

    private void StartLimb(ModelEditorViewModel model, RigBone bone, int axis, Vector3 from, bool pole)
    {
        (_bone, _boneAxis, _boneStart, _limbDrag, _poleDrag) = (bone.Name, axis, from, true, pole);
        _limbFrom = model.PoseNow();
        _limbEnd = bone.Head;
    }

    private void StartTurn(ModelEditorViewModel model, RigBone bone, int axis, Matrix viewProjection, Point at)
    {
        if (Project(bone.Head, viewProjection) is not { } centre) return;
        model.PlayingWalk = false;
        (_bone, _boneAxis, _turning, _boneStart) = (bone.Name, axis, true, bone.Head);
        _boneRotation = model.CurrentTurn(bone.Name);
        // Bind rotations are identity, so a bone's parent is turned by the poses above it.
        _parentRotation = Quaternion.Identity;
        var names = model.BoneItems().ToDictionary(
            b => Engine.Recources.SpecDocuments.SpecDocument.Str(b, "name") ?? "",
            b => Engine.Recources.SpecDocuments.SpecDocument.Str(b, "parent"));
        for (string? parent = names.GetValueOrDefault(bone.Name); parent != null; parent = names.GetValueOrDefault(parent))
            _parentRotation = Quaternion.Concatenate(_parentRotation, model.CurrentTurn(parent));
        _ringStart = Math.Atan2(-(at.Y - centre.Y), at.X - centre.X);
    }

    private void RigDrag(ModelEditorViewModel model, Point at, bool free, bool only)
    {
        if (_bone == null || model.Bridge == null || model.Document == null) return;
        Matrix viewProjection = model.Bridge.GetModelPreviewViewProjection();

        if (_turning)
        {
            if (Project(_boneStart, viewProjection) is not { } centre) return;
            double angle = Math.Atan2(-(at.Y - centre.Y), at.X - centre.X) - _ringStart;
            angle = Math.IEEERemainder(angle, Math.Tau);
            double step = model.AngleStep * Math.PI / 180;
            if (!free) angle = Math.Round(angle / step) * step;
            // Counter-clockwise on screen is a positive turn when the axis points at the viewer.
            float sign = Vector3.Dot(Axis(_boneAxis), CameraAxes(model).forward) <= 0 ? 1 : -1;
            var turn = Quaternion.CreateFromAxisAngle(Axis(_boneAxis), (float)angle * sign);
            Quaternion world = Quaternion.Concatenate(Quaternion.Concatenate(_boneRotation, _parentRotation), turn);
            model.TurnBone(_bone, Quaternion.Normalize(Quaternion.Concatenate(world, Quaternion.Inverse(_parentRotation))));
            _readout = Degrees((float)angle).ToString("0", CultureInfo.InvariantCulture) + " deg";
            InvalidateVisual();
            return;
        }

        // A click that wobbles is not a move.
        if (_dragOps == null && Distance(at, _boneFrom) < 4) return;
        Vector3 by;
        if (_boneAxis < 0)
        {
            var (right, up, _) = CameraAxes(model);
            double scale = PixelsPerMetre(model, _boneStart, viewProjection);
            by = right * (float)((at.X - _boneFrom.X) / scale) - up * (float)((at.Y - _boneFrom.Y) / scale);
        }
        else
        {
            if (Project(_boneStart, viewProjection) is not { } from ||
                Project(_boneStart + Axis(_boneAxis), viewProjection) is not { } to) return;
            Vector direction = to - from, moved = at - _boneFrom;
            double length = direction.X * direction.X + direction.Y * direction.Y;
            if (length < 16) return;
            by = Axis(_boneAxis) * (float)((moved.X * direction.X + moved.Y * direction.Y) / length);
        }
        if (_limbDrag)
        {
            _dragOps = Array.Empty<JsonObject>();
            _readout = _poleDrag ? "pole" : string.Format(CultureInfo.InvariantCulture, "{0:0.###}, {1:0.###}, {2:0.###} m", by.X, by.Y, by.Z);
            // Dragging the pole keeps the hand or foot where it is.
            model.DragLimb(_limbFrom, _bone, _poleDrag ? _limbEnd : _boneStart + by, _poleDrag ? _boneStart + by : null);
            InvalidateVisual();
            return;
        }
        if (_rootDrag)
        {
            float snap = (float)model.SnapStep;
            if (!free) by = new Vector3(MathF.Round(by.X / snap), MathF.Round(by.Y / snap), MathF.Round(by.Z / snap)) * snap;
            // A click that moves nothing keys nothing.
            if (by == _boneMoved) return;
            _boneMoved = by;
            _readout = string.Format(CultureInfo.InvariantCulture, "{0:0.###}, {1:0.###}, {2:0.###} m", by.X, by.Y, by.Z);
            model.MoveRoot(_rootStart + by);
            InvalidateVisual();
            return;
        }
        if (!free) by = SnapJoint(model, by);
        if (by == _boneMoved && _dragOps != null) return;
        _boneMoved = by;
        _readout = string.Format(CultureInfo.InvariantCulture, "{0:0.###}, {1:0.###}, {2:0.###} m", by.X, by.Y, by.Z);
        _dragOps = model.MoveBoneOps(_bone, by, only);
        var ops = new JsonArray(_dragOps.Select(o => (JsonNode)o.DeepClone()).ToArray());
        var result = model.Document.Apply(model.Document.Revision, ops, ModelEditorViewModel.Author, "drag", dryRun: true);
        if (result.Text != null) model.Preview(result.Text);
        else _dragOps = null;
        InvalidateVisual();
    }

    // The grid step along what was moved; across a limb, its middle when close enough.
    private static Vector3 SnapJoint(ModelEditorViewModel model, Vector3 by)
    {
        float step = (float)model.SnapStep;
        var move = new[] { by.X, by.Y, by.Z };
        for (int i = 0; i < 3; i++) move[i] = MathF.Round(move[i] / step) * step;
        var built = model.Report?.Bones.FirstOrDefault(b => b.Name == model.SelectedBone);
        if (built == null) return new Vector3(move[0], move[1], move[2]);

        var head = new[] { built.Head[0] + by.X, built.Head[1] + by.Y, built.Head[2] + by.Z };
        var part = model.Report!.Parts
            .Where(p => Enumerable.Range(0, 3).All(i => head[i] >= p.Min[i] - 0.02f && head[i] <= p.Max[i] + 0.02f))
            .OrderBy(p => (p.Max[0] - p.Min[0]) * (p.Max[1] - p.Min[1]) * (p.Max[2] - p.Min[2])).FirstOrDefault();
        if (part != null)
        {
            int along = Enumerable.Range(0, 3).OrderByDescending(i => part.Max[i] - part.Min[i]).First();
            for (int i = 0; i < 3; i++)
            {
                float middle = (part.Min[i] + part.Max[i]) * 0.5f;
                if (i != along && Math.Abs(head[i] - middle) < Math.Max(step, (part.Max[i] - part.Min[i]) * 0.2f))
                    move[i] = middle - built.Head[i];
            }
        }
        return new Vector3(move[0], move[1], move[2]);
    }

    private void RigReleased(ModelEditorViewModel model)
    {
        if (_bone == null) return;
        if (model.Animate || _limbDrag) model.EndPose();
        else if (!_turning && _dragOps != null)
            model.Apply("move " + _bone, _dragOps.Select(o => (JsonObject)o.DeepClone()).ToArray());
        _bone = null;
        _turning = false;
        _rootDrag = false;
        _limbDrag = false;
        _dragOps = null;
        _readout = "";
        InvalidateVisual();
    }

    // True when the key belongs to rig mode, so the part shortcuts never act in it.
    private bool RigKey(ModelEditorViewModel model, Key key, bool shift)
    {
        double step = model.SnapStep;
        if (model.Animate && ClipTimeline.Handle(model, key, shift ? KeyModifiers.Shift : KeyModifiers.None)) return true;
        switch (key)
        {
            case Key.T: model.PickRigToolCommand.Execute(model.TestPose ? "Animate" : model.Animate ? "Edit" : "Test"); break;
            case Key.W: model.HandleTool = nameof(Tool.Move); break;
            case Key.E when model.IsEditBones: model.AddChildBone(); break;
            case Key.E: model.HandleTool = nameof(Tool.Rotate); break;
            case Key.P when !model.IsEditBones: model.TogglePin(); break;
            case Key.Delete when model.IsEditBones: model.RemoveBone(); break;
            case Key.F2: model.RequestRename(); break;
            case Key.F: FrameBone(model); break;
            case Key.Escape: model.SelectBone(null); model.Select(null, false); break;
            case Key.Left when model.IsEditBones: model.NudgeBone(-step, 0, 0); break;
            case Key.Right when model.IsEditBones: model.NudgeBone(step, 0, 0); break;
            case Key.Up when model.IsEditBones: model.NudgeBone(0, shift ? 0 : step, shift ? step : 0); break;
            case Key.Down when model.IsEditBones: model.NudgeBone(0, shift ? 0 : -step, shift ? -step : 0); break;
            case Key.E or Key.R or Key.Delete or Key.Left or Key.Right or Key.Up or Key.Down: break;
            default: return false;
        }
        return true;
    }

    private void FrameBone(ModelEditorViewModel model)
    {
        model.Frame(all: true);
        if (model.Report is not { } report ||
            report.Bones.FirstOrDefault(b => b.Name == model.SelectedBone) is not { } bone) return;
        var centre = new Vector3(report.Bounds.Min[0] + report.Bounds.Max[0], report.Bounds.Min[1] + report.Bounds.Max[1],
            report.Bounds.Min[2] + report.Bounds.Max[2]) * 0.5f;
        model.Pan = new Vector3(bone.Head[0], bone.Head[1], bone.Head[2]) - centre;
        model.Distance = 0.35f;
        model.PushCamera();
    }
}
