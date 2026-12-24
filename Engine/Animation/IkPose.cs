using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Engine.Animation
{
    /// <summary>
    /// A pose to solve: <see cref="Turns"/> (bone name to rotation on top of the rest pose, as in
    /// <see cref="BonePose"/>) and the root's offset. <see cref="Bone"/>'s joint goes to <see cref="Target"/> (both
    /// empty to only hold the pins); <see cref="Pins"/> stay where they were in <see cref="PinTurns"/>.
    /// </summary>
    public sealed record IkPoseRequest(IReadOnlyDictionary<string, Quaternion> Turns, Vector3 Root)
    {
        public string Bone { get; init; }
        public Vector3? Target { get; init; }
        public Vector3? Pole { get; init; }
        public IReadOnlyList<string> Pins { get; init; } = Array.Empty<string>();
        public IReadOnlyDictionary<string, Quaternion> PinTurns { get; init; }
        public Vector3 PinRoot { get; init; }
    }

    /// <summary>Posing a skeleton by where its hands and feet go: the answer is ordinary bone rotations.</summary>
    public static class IkPose
    {
        /// <summary>The bones IK moves when one is dragged: its ancestors (root first) and itself.</summary>
        public readonly record struct Limb(IReadOnlyList<int> Bones, bool TwoBone);

        /// <summary>
        /// A hand or foot moves the two bones above it; the last bone of a chain moves the chain (up to
        /// <see cref="IkSolver.MaxChain"/> bones without a fork). Null for any other bone.
        /// </summary>
        public static Limb? LimbOf(IReadOnlyList<string> names, IReadOnlyList<int> parents, int bone)
        {
            if (bone < 0 || bone >= names.Count) return null;
            int parent = parents[bone];
            if (parent < 0) return null;
            if (IsHandOrFoot(names[bone]) && parents[parent] >= 0)
                return new Limb(new[] { parents[parent], parent, bone }, true);
            if (Children(parents, bone) > 0) return null;

            var chain = new List<int> { bone, parent };
            for (int at = parents[parent]; at >= 0 && chain.Count <= IkSolver.MaxChain && parents[at] >= 0 &&
                                           Children(parents, at) == 1; at = parents[at])
                chain.Add(at);
            chain.Reverse();
            return new Limb(chain, false);
        }

        public static bool IsFoot(string name) => Ends(name, "foot");
        public static bool IsHandOrFoot(string name) => Ends(name, "hand") || IsFoot(name);

        // "mixamorig:LeftHand", "hand_L", "Foot.R"; not fingers such as "LeftHandIndex1".
        private static bool Ends(string name, string word)
        {
            if (name == null) return false;
            name = name.Substring(name.LastIndexOf(':') + 1);
            if (name.Length > 2 && (name[^2] == '_' || name[^2] == '.') && "lrLR".IndexOf(name[^1]) >= 0) name = name[..^2];
            return name.EndsWith(word, StringComparison.OrdinalIgnoreCase);
        }

        private static int Children(IReadOnlyList<int> parents, int bone)
        {
            int count = 0;
            for (int i = 0; i < parents.Count; i++)
                if (parents[i] == bone) count++;
            return count;
        }

        /// <summary>The turns that changed, by bone name; empty when nothing could be solved.</summary>
        public static Dictionary<string, Quaternion> Solve(SkinningData skeleton, IkPoseRequest request)
        {
            var result = new Dictionary<string, Quaternion>(StringComparer.Ordinal);
            if (skeleton == null) return result;
            AnimationPlayer player = Pose(skeleton, request.Turns, request.Root);
            var changed = new HashSet<int>();

            if (request.Target is { } target && skeleton.FindBone(request.Bone) is var dragged && dragged >= 0 &&
                LimbOf(skeleton.BoneNames, skeleton.ParentIndices, dragged) is { } limb)
                Reach(player, limb, target, request.Pole, null, changed);

            if (request.Pins.Count > 0 && request.PinTurns != null)
            {
                AnimationPlayer pinned = Pose(skeleton, request.PinTurns, request.PinRoot);
                foreach (string name in request.Pins)
                {
                    int bone = skeleton.FindBone(name);
                    // The dragged limb goes where it is dragged, pinned or not.
                    if (bone < 0 || name == request.Bone && request.Target != null ||
                        LimbOf(skeleton.BoneNames, skeleton.ParentIndices, bone) is not { } held) continue;
                    Matrix was = pinned.BoneTransforms[bone];
                    Reach(player, held, was.Translation, null, RotationOf(was), changed);
                }
            }

            foreach (int bone in changed)
            {
                int parent = skeleton.ParentIndices[bone];
                Quaternion above = RotationOf(parent >= 0 ? player.BoneTransforms[parent] : skeleton.RootTransform);
                Quaternion local = Quaternion.Concatenate(RotationOf(player.BoneTransforms[bone]), Quaternion.Inverse(above));
                // local = turn, then the rest rotation.
                Quaternion turn = Quaternion.Concatenate(local, Quaternion.Inverse(RotationOf(skeleton.BindPose[bone])));
                result[skeleton.BoneNames[bone]] = Quaternion.Normalize(turn);
            }
            return result;
        }

        private static AnimationPlayer Pose(SkinningData skeleton, IReadOnlyDictionary<string, Quaternion> turns, Vector3 root)
        {
            var pose = new BonePose();
            pose.Load(turns);
            var player = new AnimationPlayer(skeleton) { Overrides = pose };
            player.Evaluate(0);
            player.MoveRoot(root);
            return player;
        }

        // Puts the limb's last joint on the target; the last bone keeps the way it faces (or takes `facing`).
        private static void Reach(AnimationPlayer player, Limb limb, Vector3 target, Vector3? pole, Quaternion? facing, HashSet<int> changed)
        {
            var bones = limb.Bones;
            int end = bones[bones.Count - 1];
            Quaternion keep = facing ?? RotationOf(player.BoneTransforms[end]);
            if (limb.TwoBone)
            {
                // A straight knee bends forwards (the front view's way), a straight elbow backwards.
                Vector3 straight = IsFoot(player.Skeleton.BoneNames[end]) ? -Vector3.UnitY : Vector3.UnitY;
                if (!IkSolver.TwoBone(player.BoneTransforms[bones[0]].Translation, player.BoneTransforms[bones[1]].Translation,
                        player.BoneTransforms[end].Translation, target, pole, straight, out Quaternion first, out Quaternion second))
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
            foreach (int bone in bones) changed.Add(bone);
        }

        private static Quaternion RotationOf(Matrix matrix)
        {
            matrix.Decompose(out _, out Quaternion rotation, out _);
            return rotation;
        }
    }
}
