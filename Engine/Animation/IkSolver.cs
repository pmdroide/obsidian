using System;
using Microsoft.Xna.Framework;

namespace Engine.Animation
{
    /// <summary>
    /// Inverse kinematics on joint positions in model space. Every solver answers with model-space rotation changes
    /// to apply root first, each about its own joint on top of what the bones above have already done
    /// (<see cref="AnimationPlayer.RotateBone"/>). Nothing allocates, and degenerate input gives identity, never NaN.
    /// </summary>
    public static class IkSolver
    {
        /// <summary>The most bones a chain may have.</summary>
        public const int MaxChain = 8;
        private const float Tiny = 1e-6f;
        /// <summary>A two-bone limb eases into being straight over the last part of its reach.</summary>
        private const float SoftStart = 0.98f;
        private const float Tolerance = 0.001f;

        /// <summary>
        /// An arm or leg: puts <paramref name="end"/> on <paramref name="target"/>. <paramref name="pole"/> is a point
        /// the elbow or knee points towards; without one the current bend is kept, and a straight limb bends towards
        /// <paramref name="straightBend"/>. False (and identity) for bones without a length.
        /// </summary>
        public static bool TwoBone(Vector3 root, Vector3 mid, Vector3 end, Vector3 target, Vector3? pole,
            Vector3 straightBend, out Quaternion rootChange, out Quaternion midChange)
        {
            rootChange = midChange = Quaternion.Identity;
            float upper = Vector3.Distance(root, mid), lower = Vector3.Distance(mid, end);
            if (!(upper > Tiny) || !(lower > Tiny) || !Finite(target)) return false;

            Vector3 toTarget = target - root;
            float distance = toTarget.Length();
            Vector3 aim = distance > Tiny ? toTarget / distance : Unit(end - root, Unit(mid - root, Vector3.UnitZ));

            // The easing starts no nearer than the limb is stretched now: a standing leg, nearly straight, stays as it is.
            float reach = upper + lower;
            float soft = Math.Max(reach * SoftStart, Math.Min(Vector3.Distance(root, end), reach * 0.9999f));
            if (distance > soft) distance = soft + (reach - soft) * (1 - MathF.Exp(-(distance - soft) / (reach - soft)));
            distance = Math.Max(distance, Math.Abs(upper - lower) + reach * 1e-4f);

            // Which way the middle joint points now, if the limb is bent at all.
            Vector3 current = Across(mid - root, Unit(end - root, Unit(mid - root, aim)));
            bool bent = current.LengthSquared() > upper * upper * 1e-6f;
            Vector3 bend = pole is { } point ? Across(point - root, aim) : bent ? Across(current, aim) : Across(straightBend, aim);
            if (bend.LengthSquared() < 1e-10f) bend = Across(straightBend, aim);
            if (bend.LengthSquared() < 1e-10f) bend = Across(Perpendicular(aim), aim);
            bend.Normalize();

            float cos = MathHelper.Clamp((upper * upper + distance * distance - lower * lower) / (2 * upper * distance), -1, 1);
            Vector3 newUpper = aim * cos + bend * MathF.Sqrt(1 - cos * cos);
            Vector3 newMid = root + newUpper * upper, newEnd = root + aim * distance;

            Vector3 oldUpper = Vector3.Normalize(mid - root);
            // A bent limb turns as a whole, so the elbow or knee keeps its hinge; a straight one has no hinge yet.
            rootChange = bent
                ? Frames(oldUpper, Across(current, oldUpper), newUpper, Across(bend * cos - aim * MathF.Sqrt(1 - cos * cos), newUpper) *
                    MathF.Sign(Vector3.Dot(Across(current, oldUpper), current)))
                : FromTo(oldUpper, newUpper);
            midChange = FromTo(Vector3.Transform(end - mid, rootChange), newEnd - newMid);
            return true;
        }

        /// <summary>
        /// A tail or tentacle (cyclic coordinate descent): <paramref name="joints"/> runs from the chain's root to its
        /// end, <paramref name="changes"/> gets one rotation per joint but the last. False for fewer than two joints,
        /// too many, or a chain without length.
        /// </summary>
        public static bool Chain(ReadOnlySpan<Vector3> joints, Vector3 target, Span<Quaternion> changes, int iterations = 10)
        {
            int count = joints.Length;
            for (int i = 0; i < changes.Length; i++) changes[i] = Quaternion.Identity;
            if (count < 2 || count > MaxChain + 1 || changes.Length < count - 1 || !Finite(target)) return false;

            Span<Vector3> at = stackalloc Vector3[MaxChain + 1];
            joints.CopyTo(at);
            float length = 0;
            for (int i = 1; i < count; i++) length += Vector3.Distance(at[i], at[i - 1]);
            if (!(length > Tiny)) return false;

            // A straight chain has nothing to fold with, and ten rounds do not find a fold: curl it evenly first, so
            // far that its end is as distant as the target.
            float distance = Vector3.Distance(at[0], target);
            if (Vector3.Distance(at[0], at[count - 1]) > length * 0.999f && distance < length * 0.99f && count > 2)
                Curl(at, count, target, distance);

            for (int round = 0; round < iterations && Vector3.DistanceSquared(at[count - 1], target) > Tolerance * Tolerance; round++)
                for (int i = count - 2; i >= 0; i--)
                    Turn(at, i, count, FromTo(at[count - 1] - at[i], target - at[i]));

            // The result as one change per bone, root first.
            Quaternion above = Quaternion.Identity;
            for (int i = 0; i < count - 1; i++)
            {
                Vector3 now = Vector3.Transform(joints[i + 1] - joints[i], above);
                changes[i] = FromTo(now, at[i + 1] - at[i]);
                above = Quaternion.Normalize(Quaternion.Concatenate(above, changes[i]));
            }
            return true;
        }

        /// <summary>Turns <paramref name="forward"/> towards the target, at most <paramref name="maxDegrees"/> far.</summary>
        public static Quaternion LookAt(Vector3 joint, Vector3 target, Vector3 forward, float maxDegrees)
        {
            Vector3 to = target - joint;
            if (!Finite(target) || !(to.LengthSquared() > Tiny * Tiny) || !(forward.LengthSquared() > Tiny * Tiny)) return Quaternion.Identity;
            Quaternion turn = FromTo(forward, to);
            float angle = 2 * MathF.Acos(MathHelper.Clamp(MathF.Abs(turn.W), 0, 1));
            float max = MathHelper.ToRadians(Math.Max(maxDegrees, 0));
            return angle <= max ? turn : Quaternion.Slerp(Quaternion.Identity, turn.W < 0 ? -turn : turn, max / angle);
        }

        /// <summary>The shortest turn that points <paramref name="from"/> along <paramref name="to"/>.</summary>
        public static Quaternion FromTo(Vector3 from, Vector3 to)
        {
            float a = from.Length(), b = to.Length();
            if (!(a > Tiny) || !(b > Tiny)) return Quaternion.Identity;
            from /= a;
            to /= b;
            Vector3 axis = Vector3.Cross(from, to);
            float sin = axis.Length(), cos = Vector3.Dot(from, to);
            if (sin < 1e-7f)
                return cos > 0 ? Quaternion.Identity : Quaternion.CreateFromAxisAngle(Vector3.Normalize(Perpendicular(from)), MathF.PI);
            return Quaternion.CreateFromAxisAngle(axis / sin, MathF.Atan2(sin, cos));
        }

        // The turn that takes one pair of perpendicular directions onto another.
        private static Quaternion Frames(Vector3 fromX, Vector3 fromY, Vector3 toX, Vector3 toY)
        {
            Quaternion first = FromTo(fromX, toX);
            Vector3 moved = Across(Vector3.Transform(fromY, first), toX), wanted = Across(toY, toX);
            if (!(moved.LengthSquared() > 1e-12f) || !(wanted.LengthSquared() > 1e-12f)) return first;
            float angle = MathF.Atan2(Vector3.Dot(Vector3.Cross(moved, wanted), toX), Vector3.Dot(moved, wanted));
            return Quaternion.Normalize(Quaternion.Concatenate(first, Quaternion.CreateFromAxisAngle(toX, angle)));
        }

        private static void Curl(Span<Vector3> at, int count, Vector3 target, float distance)
        {
            Vector3 line = Unit(at[count - 1] - at[0], Vector3.UnitZ);
            Vector3 axis = Unit(Vector3.Cross(line, target - at[0]), Unit(Perpendicular(line), Vector3.UnitX));
            Span<Vector3> tried = stackalloc Vector3[MaxChain + 1];
            float low = 0, high = MathF.Tau / (count - 1);
            for (int step = 0; step < 20; step++)
            {
                float angle = (low + high) * 0.5f;
                at.Slice(0, count).CopyTo(tried);
                var bend = Quaternion.CreateFromAxisAngle(axis, angle);
                for (int i = 1; i < count - 1; i++) Turn(tried, i, count, bend);
                if (Vector3.Distance(tried[0], tried[count - 1]) > distance) low = angle; else high = angle;
            }
            var found = Quaternion.CreateFromAxisAngle(axis, (low + high) * 0.5f);
            for (int i = 1; i < count - 1; i++) Turn(at, i, count, found);
            // And point its end at the target.
            Turn(at, 0, count, FromTo(at[count - 1] - at[0], target - at[0]));
        }

        private static void Turn(Span<Vector3> at, int joint, int count, Quaternion change)
        {
            for (int k = joint + 1; k < count; k++) at[k] = at[joint] + Vector3.Transform(at[k] - at[joint], change);
        }

        // The part of v at right angles to a unit direction.
        private static Vector3 Across(Vector3 v, Vector3 unit) => v - unit * Vector3.Dot(v, unit);

        private static Vector3 Perpendicular(Vector3 v) =>
            Vector3.Cross(v, MathF.Abs(v.X) < MathF.Abs(v.Z) ? Vector3.UnitX : Vector3.UnitZ);

        private static Vector3 Unit(Vector3 v, Vector3 otherwise) => v.LengthSquared() > Tiny * Tiny ? Vector3.Normalize(v) : otherwise;

        private static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    }
}
