using Engine.Animation;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Turns a <see cref="ClipSpec"/> into the linear tracks <see cref="AnimationPlayer"/> plays: the easing is baked
    /// at 30 frames per second, plus the exact key times, so a quick hit is not lost.
    /// </summary>
    public static class ClipBaker
    {
        private const float Rate = 30;
        /// <summary>How long before the next key a "hold" jumps.</summary>
        private const float Jump = 0.0005f;

        private readonly record struct Value<T>(float Time, T Target, ClipEase Ease);

        public static AnimationClip Bake(ClipSpec clip, SkinningData skeleton)
        {
            var tracks = new List<BoneTrack>();
            for (int bone = 0; bone < skeleton.BoneCount; bone++)
            {
                string name = skeleton.BoneNames[bone];
                var turns = Turns(clip, name);
                var moves = skeleton.ParentIndices[bone] < 0 ? Moves(clip) : new List<Value<Vector3>>();
                if (turns.Count == 0 && moves.Count == 0) continue;

                skeleton.BindPose[bone].Decompose(out Vector3 scale, out Quaternion bind, out Vector3 translation);
                float[] times = Times(clip, turns.Select(v => (v.Time, v.Ease)).Concat(moves.Select(v => (v.Time, v.Ease))));
                var track = new BoneTrack
                {
                    BoneIndex = bone,
                    Times = times,
                    Translations = new Vector3[times.Length],
                    Rotations = new Quaternion[times.Length],
                    Scales = new Vector3[times.Length],
                };
                for (int i = 0; i < times.Length; i++)
                {
                    Quaternion turn = turns.Count == 0 ? Quaternion.Identity : At(turns, times[i], Quaternion.Slerp);
                    // The same meaning as BonePose: the turn first, then the rest rotation.
                    Quaternion rotation = Quaternion.Normalize(Quaternion.Concatenate(turn, bind));
                    if (i > 0 && Quaternion.Dot(track.Rotations[i - 1], rotation) < 0)
                        rotation = new Quaternion(-rotation.X, -rotation.Y, -rotation.Z, -rotation.W);
                    track.Rotations[i] = rotation;
                    track.Translations[i] = translation + (moves.Count == 0 ? Vector3.Zero : At(moves, times[i], Vector3.Lerp));
                    track.Scales[i] = scale;
                }
                tracks.Add(track);
            }
            return new AnimationClip { Name = clip.Name, Duration = clip.Duration, Tracks = tracks.ToArray() };
        }

        /// <summary>How a bone is turned at a time of the clip; identity for a bone no key names.</summary>
        public static Quaternion TurnAt(ClipSpec clip, string bone, float time)
        {
            var turns = Turns(clip, bone);
            return turns.Count == 0 ? Quaternion.Identity : At(turns, time, Quaternion.Slerp);
        }

        /// <summary>How far the root bone is moved at a time of the clip.</summary>
        public static Vector3 RootAt(ClipSpec clip, float time)
        {
            var moves = Moves(clip);
            return moves.Count == 0 ? Vector3.Zero : At(moves, time, Vector3.Lerp);
        }

        /// <summary>The degrees (X, then Y, then Z) that give a rotation: <see cref="Turn"/> backwards.</summary>
        public static Vector3 Degrees(Quaternion rotation)
        {
            Matrix m = Matrix.CreateFromQuaternion(rotation);
            float y = MathF.Asin(Math.Clamp(-m.M13, -1f, 1f));
            // Looking along Y, X and Z turn about the same line: all of it goes to X.
            bool locked = MathF.Abs(m.M13) > 0.99999f;
            float x = locked ? MathF.Atan2(-m.M32, m.M22) : MathF.Atan2(m.M23, m.M33);
            float z = locked ? 0 : MathF.Atan2(m.M12, m.M11);
            return new Vector3(MathHelper.ToDegrees(x), MathHelper.ToDegrees(y), MathHelper.ToDegrees(z));
        }

        private static List<Value<Quaternion>> Turns(ClipSpec clip, string bone)
        {
            var turns = clip.Keys.Where(k => k.Pose.ContainsKey(bone))
                .Select(k => new Value<Quaternion>(k.Time, Turn(k.Pose[bone]), k.Ease)).ToList();
            Close(clip, turns);
            return turns;
        }

        private static List<Value<Vector3>> Moves(ClipSpec clip)
        {
            var moves = clip.Keys.Where(k => k.Root != null).Select(k => new Value<Vector3>(k.Time, k.Root.Value, k.Ease)).ToList();
            Close(clip, moves);
            return moves;
        }

        /// <summary>A key's degrees as a rotation: X, then Y, then Z, like a part's "rotation".</summary>
        public static Quaternion Turn(Vector3 degrees) =>
            Quaternion.CreateFromRotationMatrix(ModelBuilder.Rotation(degrees));

        // A looping clip ends where it starts.
        private static void Close<T>(ClipSpec clip, List<Value<T>> values)
        {
            if (!clip.Loop || values.Count == 0) return;
            values.RemoveAll(v => v.Time > clip.Duration - 0.001f && v.Time > values[0].Time);
            values.Add(new Value<T>(clip.Duration, values[0].Target, values[values.Count - 1].Ease));
        }

        private static T At<T>(List<Value<T>> values, float time, Func<T, T, float, T> mix)
        {
            if (time <= values[0].Time) return values[0].Target;
            for (int i = 1; i < values.Count; i++)
            {
                Value<T> from = values[i - 1], to = values[i];
                if (time > to.Time) continue;
                if (time >= to.Time) return to.Target;
                float t = (time - from.Time) / (to.Time - from.Time);
                if (from.Ease == ClipEase.Hold) return from.Target;
                if (from.Ease == ClipEase.Smooth) t = t * t * (3 - 2 * t);
                return mix(from.Target, to.Target, t);
            }
            return values[values.Count - 1].Target;
        }

        private static float[] Times(ClipSpec clip, IEnumerable<(float time, ClipEase ease)> keys)
        {
            var ordered = keys.OrderBy(k => k.time).ToList();
            var times = new List<float> { 0, clip.Duration };
            for (int frame = 1; frame / Rate < clip.Duration; frame++) times.Add(frame / Rate);
            for (int i = 0; i < ordered.Count; i++)
            {
                times.Add(ordered[i].time);
                // The next key of this track: a hold stays until just before it.
                if (ordered[i].ease != ClipEase.Hold) continue;
                float next = ordered.Where(k => k.time > ordered[i].time).Select(k => k.time).DefaultIfEmpty(clip.Duration).First();
                if (next - Jump > ordered[i].time) times.Add(next - Jump);
            }
            var result = new List<float>();
            foreach (float time in times.OrderBy(t => t))
                if (result.Count == 0 || time - result[result.Count - 1] > 1e-4f) result.Add(time);
            return result.ToArray();
        }
    }
}
