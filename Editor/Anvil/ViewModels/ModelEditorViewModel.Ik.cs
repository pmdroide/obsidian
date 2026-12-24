using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Threading;
using Engine.Animation;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using XnaQuaternion = Microsoft.Xna.Framework.Quaternion;
using XnaVector3 = Microsoft.Xna.Framework.Vector3;

namespace Anvil.ViewModels;

/// <summary>
/// Posing with IK (Test pose and Animate): a hand, foot or chain tip is dragged and the bones above follow; pinned
/// ones stay put while the body moves. The engine solves, and the answer is ordinary bone turns, so it is posed or
/// keyed like any other. One request is on its way at a time. Pins are view state, not saved.
/// </summary>
public partial class ModelEditorViewModel
{
    /// <summary>Pinned bones and the pose they were pinned in.</summary>
    public Dictionary<string, (Dictionary<string, XnaQuaternion> Turns, XnaVector3 Root)> Pins { get; } = new(StringComparer.Ordinal);

    private bool _ikBusy, _ikReleased;
    private IkPoseRequest? _ikNext;

    public IkPose.Limb? LimbOf(string bone)
    {
        var items = BoneItems();
        var names = items.Select(b => SpecDocument.Str(b, "name") ?? "").ToList();
        var parents = items.Select(b => names.IndexOf(SpecDocument.Str(b, "parent") ?? "")).ToList();
        return IkPose.LimbOf(names, parents, names.IndexOf(bone));
    }

    /// <summary>Every bone's turn and the root's offset, as they are now.</summary>
    public (Dictionary<string, XnaQuaternion> Turns, XnaVector3 Root) PoseNow() =>
        (BoneItems().Select(b => SpecDocument.Str(b, "name") ?? "").ToDictionary(n => n, CurrentTurn, StringComparer.Ordinal),
            Animate ? CurrentRoot() : XnaVector3.Zero);

    public void TogglePin()
    {
        if (SelectedBone is not { } bone) return;
        if (!Pins.Remove(bone))
        {
            if (LimbOf(bone) == null) { Status = "Only hands, feet and the ends of chains can be pinned"; return; }
            // One pose holds all pins: pinning another takes it anew.
            var now = PoseNow();
            foreach (string other in Pins.Keys.ToList()) Pins[other] = now;
            Pins[bone] = now;
        }
        Status = Pins.Count == 0 ? "" : "Pinned: " + string.Join(", ", Pins.Keys.Select(n => n.Substring(n.IndexOf(':') + 1)));
        Refreshed?.Invoke();
    }

    /// <summary>Drags a limb: <paramref name="from"/> is the pose at the start of the drag, so nothing drifts.</summary>
    public void DragLimb((Dictionary<string, XnaQuaternion> Turns, XnaVector3 Root) from, string bone, XnaVector3 target, XnaVector3? pole)
    {
        if (Animate && CurrentClip == null) return;
        PlayingWalk = false;
        Request(new IkPoseRequest(from.Turns, from.Root) { Bone = bone, Target = target, Pole = pole });
    }

    // The body moved: the pinned limbs are solved back to where they were.
    private void HoldPins()
    {
        if (Pins.Count == 0) return;
        var (turns, root) = PoseNow();
        Request(new IkPoseRequest(turns, root));
    }

    private void Request(IkPoseRequest request)
    {
        if (_bridge == null) return;
        if (Pins.Count > 0)
        {
            var (turns, root) = Pins.Values.First();
            request = request with { Pins = Pins.Keys.ToList(), PinTurns = turns, PinRoot = root };
        }
        if (_ikBusy) { _ikNext = request; return; }
        _ikBusy = true;
        _bridge.EnqueuePoseIk(request, result => Dispatcher.UIThread.Post(() => Solved(result)));
    }

    private void Solved(IReadOnlyDictionary<string, XnaQuaternion> turns)
    {
        _ikBusy = false;
        foreach (var (bone, turn) in turns)
        {
            if (Animate) _pending[bone] = ClipBaker.Degrees(turn);
            else if (TestPose) Pose[bone] = turn;
        }
        if (turns.Count > 0)
        {
            if (Animate) PreviewPending();
            else if (TestPose) _bridge?.SetModelPreviewPose(Pose);
        }
        if (_ikNext is { } next)
        {
            _ikNext = null;
            Request(next);
            return;
        }
        if (_ikReleased)
        {
            _ikReleased = false;
            EndPose();
        }
        TimelineChanged?.Invoke();
    }
}
