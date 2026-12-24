using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using Engine.Animation;
using Engine.Editor;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Microsoft.Xna.Framework;

namespace Engine.Components;

/// <summary>What an IK goal does; saved by name.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum IkGoalKind { Feet, Reach, LookAt }

/// <summary>One thing an <see cref="IkComponent"/> holds the pose to.</summary>
public sealed class IkGoal
{
    public IkGoalKind Kind { get; set; } = IkGoalKind.Feet;
    /// <summary>Reach: the hand, foot or chain tip that goes to the target. LookAt: empty = the head. Feet: empty = every foot.</summary>
    public string Bone { get; set; } = "";
    /// <summary>Gameobject to reach for or look at ("Camera" = the scene's camera); scripts can give a world position instead.</summary>
    public string Target { get; set; } = "";
    /// <summary>0..1; changes are blended over the component's Blend Time.</summary>
    public float Weight { get; set; } = 1f;
    /// <summary>Feet: how far above and below its own floor the ground is looked for, in metres.</summary>
    public float StepHeight { get; set; } = 0.35f;
    /// <summary>Feet: raises the feet over the ground, for a clip whose soles sink in.</summary>
    public float SoleHeight { get; set; }
    public bool TurnFeet { get; set; } = true;
    public bool LowerHips { get; set; } = true;
    /// <summary>LookAt: the furthest the head turns from where the clip has it, in degrees.</summary>
    public float MaxAngle { get; set; } = 70f;
    /// <summary>LookAt: how much of the turn the spine and neck take, 0..1.</summary>
    public float SpineShare { get; set; } = 0.3f;

    public IkGoal Clone() => (IkGoal)MemberwiseClone();
}

/// <summary>
/// Inverse kinematics on top of the Animator during Play: feet on the ground, a hand reaching for something, a head
/// looking at it. It does no skinning of its own: the Animator calls it between its blend and the skin upload, so
/// without a playing Animator it does nothing. A limp ragdoll owns the pose and collapsed limbs are left alone.
/// </summary>
public sealed class IkComponent : GameComponent
{
    public const string TypeId = "ik";
    /// <summary>The most a foot is turned to lie on a slope.</summary>
    private const float FootTilt = 35f;
    private const float Smoothing = 0.1f;
    /// <summary>Feet rise faster than they sink: a late rise is a foot inside a step.</summary>
    private const float RiseSmoothing = 0.04f;
    /// <summary>Seconds a moving foot looks ahead for the step it is swinging into.</summary>
    private const float LookAhead = 0.15f;

    public List<IkGoal> Goals { get; set; } = new();
    /// <summary>Seconds a change of a goal's weight takes.</summary>
    public float BlendTime { get; set; } = 0.2f;

    /// <summary>Looks for the ground below a point; replaces the physics raycast (checks).</summary>
    internal Func<Vector3, float, (bool Hit, Vector3 Point, Vector3 Normal)> Ground;

    private sealed class Foot
    {
        public int Bone, Toe = -1;
        public IkPose.Limb Limb;
        /// <summary>The smoothed ground under the foot, in the world: it does not move when the gameobject climbs.</summary>
        public float Height, Offset, Found;
        /// <summary>The ankle and toe in the rest pose, in model space: where the sole stands on a floor.</summary>
        public Vector3 Rest, ToeRest;
        /// <summary>How far the clip has the sole under its standing height.</summary>
        public float Lift;
        public Vector3? Last;
        public Vector3 Normal = Vector3.UnitZ;
    }

    private sealed class State
    {
        public IkGoal Goal;
        public float Weight;
        public Vector3? Fixed;
        public int Bone = -1;
        public IkPose.Limb? Limb;
        public readonly List<int> Spine = new();
        public readonly List<Foot> Feet = new();
        public BasicEntity Target;
    }

    private readonly List<State> _states = new();
    private SkinningData _skeleton;
    private BasicEntity _owner;
    private bool _warned;

    /// <summary>True while the pose has to be made anew every frame: the ground or a target may move.</summary>
    [JsonIgnore] public bool IsActive => Enabled && Goals.Count > 0;

    /// <summary>Reach or look at a world position instead of the Target gameobject.</summary>
    public void SetTarget(int goal, Vector3 worldPosition)
    {
        if (StateOf(goal) is { } state) state.Fixed = worldPosition;
    }

    public void ClearTarget(int goal)
    {
        if (StateOf(goal) is { } state) state.Fixed = null;
    }

    public void SetWeight(int goal, float value)
    {
        if (goal >= 0 && goal < Goals.Count && float.IsFinite(value)) Goals[goal].Weight = MathHelper.Clamp(value, 0, 1);
    }

    private State StateOf(int goal)
    {
        if (goal < 0 || goal >= Goals.Count) return null;
        while (_states.Count < Goals.Count) _states.Add(new State());
        return _states[goal];
    }

    public override void OnStop()
    {
        _states.Clear();
        _skeleton = null;
        _warned = false;
    }

    public override void OnChanged(BasicEntity owner) => _skeleton = null;

    public override void OnUpdate(BasicEntity owner, GameTime time)
    {
        if (_warned || owner == null || !IsActive || owner.GetComponent<AnimatorComponent>() is { Enabled: true, IsPlaying: true }) return;
        // The Animator may come later in the list and start this frame: only an Animator that is not there is certain.
        if (owner.GetComponent<AnimatorComponent>() is { Enabled: true }) return;
        _warned = true;
        EditorBridge.Log($"Inverse Kinematics: '{owner.Name}' needs a playing Animator.");
    }

    // Bone indices for the skeleton, goals and names as they are now.
    private void Resolve(SkinningData skeleton)
    {
        _skeleton = skeleton;
        while (_states.Count < Goals.Count) _states.Add(new State());
        for (int g = 0; g < Goals.Count; g++)
        {
            IkGoal goal = Goals[g];
            State state = _states[g];
            if (!ReferenceEquals(state.Goal, goal)) state.Weight = state.Goal == null ? MathHelper.Clamp(goal.Weight, 0, 1) : state.Weight;
            state.Goal = goal;
            state.Target = null;
            state.Spine.Clear();
            state.Feet.Clear();
            state.Bone = string.IsNullOrEmpty(goal.Bone) ? -1 : BoneNamed(skeleton, goal.Bone);
            state.Limb = null;

            if (goal.Kind == IkGoalKind.Feet)
            {
                for (int i = 0; i < skeleton.BoneCount; i++)
                    if ((string.IsNullOrEmpty(goal.Bone) ? IkPose.IsFoot(skeleton.BoneNames[i]) : i == state.Bone) &&
                        IkPose.LimbOf(skeleton.BoneNames, skeleton.ParentIndices, i) is { TwoBone: true } limb)
                    {
                        int toe = IndexOfChild(skeleton, i);
                        state.Feet.Add(new Foot
                        {
                            Bone = i, Limb = limb, Toe = toe,
                            Rest = RestPosition(skeleton, i), ToeRest = toe >= 0 ? RestPosition(skeleton, toe) : default,
                        });
                    }
                if (state.Feet.Count == 0) Log(skeleton, "found no feet with two bones above them");
            }
            else if (goal.Kind == IkGoalKind.Reach)
            {
                if (state.Bone >= 0) state.Limb = IkPose.LimbOf(skeleton.BoneNames, skeleton.ParentIndices, state.Bone);
                if (state.Limb == null) Log(skeleton, $"cannot reach with bone '{goal.Bone}': name a hand, foot or the tip of a chain");
            }
            else
            {
                if (state.Bone < 0 && string.IsNullOrEmpty(goal.Bone))
                    for (int i = 0; i < skeleton.BoneCount && state.Bone < 0; i++)
                        if (skeleton.BoneNames[i].EndsWith("head", StringComparison.OrdinalIgnoreCase)) state.Bone = i;
                if (state.Bone < 0) { Log(skeleton, "found no head bone to look with"); continue; }
                for (int at = skeleton.ParentIndices[state.Bone]; at >= 0; at = skeleton.ParentIndices[at])
                    if (skeleton.BoneNames[at].Contains("spine", StringComparison.OrdinalIgnoreCase) ||
                        skeleton.BoneNames[at].Contains("neck", StringComparison.OrdinalIgnoreCase))
                        state.Spine.Add(at);
                state.Spine.Reverse();
            }
        }
    }

    private static int IndexOfChild(SkinningData skeleton, int bone)
    {
        for (int i = 0; i < skeleton.BoneCount; i++)
            if (skeleton.ParentIndices[i] == bone) return i;
        return -1;
    }

    private static Vector3 RestPosition(SkinningData skeleton, int bone)
    {
        Matrix bind = Matrix.Identity;
        for (int at = bone; at >= 0; at = skeleton.ParentIndices[at]) bind *= skeleton.BindPose[at];
        return (bind * skeleton.RootTransform).Translation;
    }

    // The full name, or the name without its "mixamorig:" prefix.
    private static int BoneNamed(SkinningData skeleton, string name)
    {
        int found = skeleton.FindBone(name);
        for (int i = 0; found < 0 && i < skeleton.BoneCount; i++)
            if (skeleton.BoneNames[i].EndsWith(":" + name, StringComparison.OrdinalIgnoreCase)) found = i;
        return found;
    }

    private void Log(SkinningData skeleton, string what) => EditorBridge.Log($"Inverse Kinematics: '{_owner?.Name}' {what}.");

    /// <summary>Changes the Animator's pose of this frame (game thread).</summary>
    public void Apply(AnimationPlayer player, BasicEntity owner, float seconds)
    {
        if (!IsActive || player == null || owner == null) return;
        _owner = owner;
        if (!ReferenceEquals(_skeleton, player.Skeleton) || _states.Count != Goals.Count || Changed()) Resolve(player.Skeleton);

        Matrix world = BoneObject.WorldOf(owner);
        Matrix inverse = Matrix.Invert(world);
        float blend = BlendTime > 0 ? seconds / BlendTime : 1;
        // Feet first (they may lower the hips), then looking (it turns the spine), then reaching from where that left the arm.
        for (int pass = 0; pass < 3; pass++)
        for (int g = 0; g < _states.Count && g < Goals.Count; g++)
        {
            State state = _states[g];
            if (state.Goal.Kind != (pass == 0 ? IkGoalKind.Feet : pass == 1 ? IkGoalKind.LookAt : IkGoalKind.Reach)) continue;
            float wanted = MathHelper.Clamp(state.Goal.Weight, 0, 1);
            state.Weight = wanted > state.Weight ? Math.Min(wanted, state.Weight + blend) : Math.Max(wanted, state.Weight - blend);
            if (state.Weight <= 0) continue;
            if (state.Goal.Kind == IkGoalKind.Feet) Feet(player, owner, state, world, inverse, seconds);
            else if (TargetOf(state) is { } target)
            {
                Vector3 local = Vector3.Transform(target, inverse);
                if (state.Goal.Kind == IkGoalKind.Reach) Reach(player, owner, state, local);
                else Look(player, owner, state, local);
            }
        }
    }

    private bool Changed()
    {
        for (int i = 0; i < Goals.Count; i++)
            if (!ReferenceEquals(_states[i].Goal, Goals[i])) return true;
        return false;
    }

    private Vector3? TargetOf(State state)
    {
        if (state.Fixed is { } position) return position;
        string name = state.Goal.Target;
        if (string.IsNullOrEmpty(name)) return null;
        List<BasicEntity> entities = GameFlow.SceneLogic?.BasicEntities;
        if (state.Target != null && state.Target.Name == name && entities != null && entities.Contains(state.Target))
            return state.Target.Position;
        state.Target = null;
        if (entities != null)
            for (int i = 0; i < entities.Count && state.Target == null; i++)
                if (entities[i].Name == name) state.Target = entities[i];
        if (state.Target != null) return state.Target.Position;
        return name == "Camera" ? GameFlow.SceneLogic?.Camera?.Position : null;
    }

    private static bool Collapsed(BasicEntity owner, SkinningData skeleton, int bone)
    {
        if (owner.CollapsedBones.Count == 0) return false;
        for (int at = bone; at >= 0; at = skeleton.ParentIndices[at])
            if (owner.CollapsedBones.Contains(skeleton.BoneNames[at])) return true;
        return false;
    }

    private static Quaternion RotationOf(Matrix matrix)
    {
        matrix.Decompose(out _, out Quaternion rotation, out _);
        return rotation;
    }

    // Puts the limb's last joint on a model-space point, keeping the way that joint faces.
    private static void Solve(AnimationPlayer player, IkPose.Limb limb, Vector3 target)
    {
        IReadOnlyList<int> bones = limb.Bones;
        int end = bones[bones.Count - 1];
        Quaternion keep = RotationOf(player.BoneTransforms[end]);
        if (limb.TwoBone)
        {
            Vector3 straight = IkPose.IsFoot(player.Skeleton.BoneNames[end]) ? -Vector3.UnitY : Vector3.UnitY;
            if (!IkSolver.TwoBone(player.BoneTransforms[bones[0]].Translation, player.BoneTransforms[bones[1]].Translation,
                    player.BoneTransforms[end].Translation, target, null, straight, out Quaternion first, out Quaternion second))
                return;
            player.RotateBone(bones[0], first);
            player.RotateBone(bones[1], second);
        }
        else
        {
            Span<Vector3> joints = stackalloc Vector3[IkSolver.MaxChain + 1];
            Span<Quaternion> changes = stackalloc Quaternion[IkSolver.MaxChain];
            for (int i = 0; i < bones.Count; i++) joints[i] = player.BoneTransforms[bones[i]].Translation;
            if (!IkSolver.Chain(joints.Slice(0, bones.Count), target, changes)) return;
            for (int i = 0; i < bones.Count - 1; i++) player.RotateBone(bones[i], changes[i]);
        }
        player.RotateBone(end, Quaternion.Normalize(Quaternion.Concatenate(
            Quaternion.Inverse(RotationOf(player.BoneTransforms[end])), keep)));
    }

    private void Reach(AnimationPlayer player, BasicEntity owner, State state, Vector3 target)
    {
        if (state.Limb is not { } limb || Collapsed(owner, player.Skeleton, state.Bone)) return;
        Vector3 now = player.BoneTransforms[state.Bone].Translation;
        Solve(player, limb, Vector3.Lerp(now, target, state.Weight));
    }

    private void Look(AnimationPlayer player, BasicEntity owner, State state, Vector3 target)
    {
        int head = state.Bone;
        if (head < 0 || Collapsed(owner, player.Skeleton, head)) return;
        // The head faces the front view (-Y) in the rest pose; the clip has turned that with it.
        Quaternion rest = Quaternion.Identity;
        for (int at = head; at >= 0; at = player.Skeleton.ParentIndices[at])
            rest = Quaternion.Concatenate(rest, RotationOf(player.Skeleton.BindPose[at]));
        rest = Quaternion.Concatenate(rest, RotationOf(player.Skeleton.RootTransform));
        Vector3 forward = Vector3.Transform(-Vector3.UnitY,
            Quaternion.Concatenate(Quaternion.Inverse(rest), RotationOf(player.BoneTransforms[head])));

        Quaternion turn = IkSolver.LookAt(player.BoneTransforms[head].Translation, target, forward, state.Goal.MaxAngle);
        turn = Quaternion.Slerp(Quaternion.Identity, turn, state.Weight);
        Vector3 aim = Vector3.Transform(forward, turn);
        if (state.Spine.Count > 0)
        {
            Quaternion part = Quaternion.Slerp(Quaternion.Identity, turn,
                MathHelper.Clamp(state.Goal.SpineShare, 0, 1) / state.Spine.Count);
            foreach (int bone in state.Spine) player.RotateBone(bone, part);
        }
        // What the spine has not done, the head does.
        Vector3 faced = Vector3.Transform(-Vector3.UnitY,
            Quaternion.Concatenate(Quaternion.Inverse(rest), RotationOf(player.BoneTransforms[head])));
        player.RotateBone(head, IkSolver.FromTo(faced, aim));
    }

    private void Feet(AnimationPlayer player, BasicEntity owner, State state, Matrix world, Matrix inverse, float seconds)
    {
        if (state.Feet.Count == 0) return;
        float ease = seconds > 0 ? 1 - MathF.Exp(-seconds / Smoothing) : 0;
        float rise = seconds > 0 ? 1 - MathF.Exp(-seconds / RiseSmoothing) : 0;
        float step = Math.Max(state.Goal.StepHeight, 0);
        float floor = owner.Position.Z;
        float lowest = 0;
        foreach (Foot foot in state.Feet)
        {
            Vector3 at = Vector3.Transform(player.BoneTransforms[foot.Bone].Translation, world);
            Vector3 ahead = Vector3.Zero;
            if (foot.Last is { } last && seconds > 0)
            {
                ahead = (at - last) * (LookAhead / seconds);
                ahead.Z = 0;
                // A teleport is not a swing.
                if (ahead.LengthSquared() > 0.25f) ahead = Vector3.Zero;
            }
            foot.Last = at;

            // The sole, not only the ankle: the highest ground under the foot and under its toe.
            float under = float.MinValue, coming = float.MinValue;
            Vector3 normal = Vector3.UnitZ;
            Probe(owner, at, floor, step, ref under, ref normal);
            Vector3 toe = foot.Toe >= 0 ? Vector3.Transform(player.BoneTransforms[foot.Toe].Translation, world) : at;
            if (foot.Toe >= 0) Probe(owner, toe, floor, step, ref under, ref normal);
            if (ahead.LengthSquared() > 0.0004f)
            {
                Vector3 unused = default;
                Probe(owner, toe + ahead, floor, step, ref coming, ref unused);
            }

            // A clip made for other proportions can put the soles under the floor it was standing on.
            foot.Lift = Math.Max(0, Vector3.Transform(foot.Rest, world).Z - at.Z);
            if (foot.Toe >= 0) foot.Lift = Math.Max(foot.Lift, Vector3.Transform(foot.ToeRest, world).Z - toe.Z);

            // Nothing within reach (a jump, a ledge): the effect fades out and the clip's foot is left alone.
            bool hit = under > float.MinValue;
            foot.Found += ((hit ? 1 : 0) - foot.Found) * ease;
            if (hit)
            {
                if (foot.Found <= ease) foot.Height = floor;
                float wanted = Math.Max(under, coming) + state.Goal.SoleHeight;
                foot.Height += (wanted - foot.Height) * (wanted > foot.Height ? rise : ease);
                // Never inside what is under it now.
                if (seconds > 0) foot.Height = Math.Max(foot.Height, under + state.Goal.SoleHeight);
                foot.Offset = foot.Height - floor;
                foot.Normal = Vector3.Lerp(foot.Normal, normal, ease);
            }
            lowest = Math.Min(lowest, foot.Offset * foot.Found);
        }

        // Where the clip has each foot, before the hips move.
        Span<Vector3> targets = state.Feet.Count <= 16 ? stackalloc Vector3[state.Feet.Count] : new Vector3[state.Feet.Count];
        for (int i = 0; i < state.Feet.Count; i++)
        {
            Foot foot = state.Feet[i];
            Vector3 at = Vector3.Transform(player.BoneTransforms[foot.Bone].Translation, world);
            targets[i] = Vector3.Transform(at + new Vector3(0, 0, (foot.Offset + foot.Lift) * foot.Found * state.Weight), inverse);
        }
        Span<Quaternion> facing = state.Feet.Count <= 16 ? stackalloc Quaternion[state.Feet.Count] : new Quaternion[state.Feet.Count];
        for (int i = 0; i < state.Feet.Count; i++) facing[i] = RotationOf(player.BoneTransforms[state.Feet[i].Bone]);

        if (state.Goal.LowerHips && lowest < 0)
            player.MoveRoot(Vector3.TransformNormal(new Vector3(0, 0, lowest * state.Weight), inverse));

        for (int i = 0; i < state.Feet.Count; i++)
        {
            Foot foot = state.Feet[i];
            if (Collapsed(owner, player.Skeleton, foot.Bone)) continue;
            Solve(player, foot.Limb, targets[i]);
            Quaternion wanted = facing[i];
            if (state.Goal.TurnFeet && foot.Found > 0.01f)
            {
                Vector3 up = Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ, inverse));
                Vector3 normal = Vector3.TransformNormal(foot.Normal, inverse);
                Quaternion tilt = IkSolver.LookAt(Vector3.Zero, normal, up, FootTilt);
                wanted = Quaternion.Concatenate(wanted, Quaternion.Slerp(Quaternion.Identity, tilt, foot.Found * state.Weight));
            }
            player.RotateBone(foot.Bone, Quaternion.Normalize(Quaternion.Concatenate(
                Quaternion.Inverse(RotationOf(player.BoneTransforms[foot.Bone])), wanted)));
        }
    }

    // Raises height (and takes the normal) if the ground below this point is higher.
    private void Probe(BasicEntity owner, Vector3 at, float floor, float step, ref float height, ref Vector3 normal)
    {
        var above = new Vector3(at.X, at.Y, floor + step);
        var (hit, point, surface) = Ground != null ? Ground(above, step * 2) : Cast(owner, above, step * 2);
        if (!hit || point.Z <= height) return;
        height = point.Z;
        normal = surface;
    }

    private static (bool, Vector3, Vector3) Cast(BasicEntity owner, Vector3 from, float distance)
    {
        ScenePhysics scene = owner.PhysicsScene ?? ScenePhysics.Current;
        return scene != null && scene.Raycast(from, -Vector3.UnitZ, distance, out RaycastHit hit, owner)
            ? (true, hit.Point, hit.Normal) : (false, default, Vector3.UnitZ);
    }
}
