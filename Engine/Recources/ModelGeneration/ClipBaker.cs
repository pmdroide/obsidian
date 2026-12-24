using System.Text.Json.Nodes;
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

        /// <summary>
        /// Keys that move like a clip file does: the ends first, then the worst moment again and again until every
        /// bone is within half a degree, or there are <see cref="ClipSpec.MaxKeys"/>. <paramref name="off"/> is the
        /// largest angle still wrong, in degrees.
        /// </summary>
        public static JsonArray Keys(ClipSpec clip, out float off)
        {
            const float Close = 0.5f, RootClose = 0.005f;
            off = 0;
            ClipData data = clip.File == null ? null : MeshFiles.LoadClip(clip.File, out _);
            if (data == null) return new JsonArray();

            IReadOnlyList<string> names = clip.FileBones ?? (IReadOnlyList<string>)data.Bones;
            var bones = names.Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();
            // Every moment the file has a key, a millisecond apart at least.
            var moments = new SortedSet<float> { 0, MathF.Round(clip.Duration, 3) };
            foreach (ClipDataTrack track in data.Tracks)
                foreach (float t in track.Times)
                    if (t > 0 && t < clip.Duration) moments.Add(MathF.Round(t, 3));
            foreach (float t in data.RootTimes)
                if (t > 0 && t < clip.Duration) moments.Add(MathF.Round(t, 3));
            float[] times = moments.ToArray();

            var turns = bones.Select(b => Turns(clip, b)).ToList();
            var moves = Moves(clip);
            var wanted = bones.Select((_, b) => times.Select(t => At(turns[b], t, Quaternion.Slerp)).ToArray()).ToList();
            Vector3[] root = times.Select(t => moves.Count == 0 ? Vector3.Zero : At(moves, t, Vector3.Lerp)).ToArray();
            bool moving = moves.Any(m => m.Target.LengthSquared() > 1e-8f);

            var degrees = new Vector3[bones.Count][];
            var made = new Quaternion[bones.Count][];
            for (int b = 0; b < bones.Count; b++)
            {
                degrees[b] = wanted[b].Select(q => Round(Degrees(q), 2)).ToArray();
                made[b] = degrees[b].Select(Turn).ToArray();
            }

            // Scored by how many times over the limit, so bones and the root compare.
            var score = new float[times.Length];
            var angle = new float[times.Length];
            var chosen = new SortedSet<int> { 0, times.Length - 1 };
            void Measure(int from, int to)
            {
                for (int i = from; i <= to; i++)
                {
                    float t = i == from || i == to ? (i == from ? 0 : 1) : (times[i] - times[from]) / (times[to] - times[from]);
                    float worst = 0;
                    for (int b = 0; b < bones.Count; b++)
                    {
                        Quaternion got = Quaternion.Slerp(made[b][from], made[b][to], t);
                        float dot = Math.Min(1, MathF.Abs(Quaternion.Dot(got, wanted[b][i])));
                        worst = Math.Max(worst, MathHelper.ToDegrees(2 * MathF.Acos(dot)));
                    }
                    angle[i] = worst;
                    score[i] = worst / Close;
                    if (moving)
                        score[i] = Math.Max(score[i], Vector3.Distance(Vector3.Lerp(root[from], root[to], t), root[i]) / RootClose);
                    // A key is as good as it gets.
                    if (i == from || i == to) score[i] = 0;
                }
            }
            Measure(0, times.Length - 1);

            while (chosen.Count < ClipSpec.MaxKeys)
            {
                int worst = 0;
                for (int i = 1; i < times.Length; i++)
                    if (score[i] > score[worst]) worst = i;
                if (score[worst] <= 1) break;
                int before = chosen.GetViewBetween(0, worst).Max, after = chosen.GetViewBetween(worst, times.Length - 1).Min;
                chosen.Add(worst);
                Measure(before, worst);
                Measure(worst, after);
            }
            off = angle.Max();

            var keys = new JsonArray();
            foreach (int i in chosen)
            {
                var pose = new JsonObject();
                for (int b = 0; b < bones.Count; b++)
                    // A bone that never leaves its rest pose needs no keys.
                    if (degrees[b].Any(d => d.LengthSquared() > 0.001f)) pose[bones[b]] = Numbers(degrees[b][i]);
                var key = new JsonObject { ["time"] = Math.Round((double)times[i], 3), ["ease"] = "linear" };
                if (pose.Count > 0) key["pose"] = pose;
                if (moving) key["root"] = Numbers(Round(root[i], 4));
                keys.Add(key);
            }
            return keys;
        }

        private static Vector3 Round(Vector3 v, int digits) =>
            new Vector3(MathF.Round(v.X, digits), MathF.Round(v.Y, digits), MathF.Round(v.Z, digits));

        private static JsonArray Numbers(Vector3 v) =>
            new JsonArray(Math.Round((double)v.X, 4), Math.Round((double)v.Y, 4), Math.Round((double)v.Z, 4));

        // The file's track for a bone, or null. Files are read once and kept.
        private static ClipDataTrack Track(ClipSpec clip, string bone, out ClipData data)
        {
            data = MeshFiles.LoadClip(clip.File, out _);
            if (data == null) return null;
            IReadOnlyList<string> names = clip.FileBones ?? (IReadOnlyList<string>)data.Bones;
            for (int i = 0; i < names.Count && i < data.Tracks.Length; i++)
                if (names[i] == bone) return data.Tracks[i];
            return null;
        }

        private static List<Value<Quaternion>> Turns(ClipSpec clip, string bone)
        {
            List<Value<Quaternion>> turns;
            if (clip.File != null)
            {
                turns = new List<Value<Quaternion>>();
                if (Track(clip, bone, out _) is { } track)
                    for (int i = 0; i < track.Times.Length; i++)
                        turns.Add(new Value<Quaternion>(track.Times[i], track.Rotations[i], ClipEase.Linear));
            }
            else
                turns = clip.Keys.Where(k => k.Pose.ContainsKey(bone))
                    .Select(k => new Value<Quaternion>(k.Time, Turn(k.Pose[bone]), k.Ease)).ToList();
            Close(clip, turns);
            return turns;
        }

        private static List<Value<Vector3>> Moves(ClipSpec clip)
        {
            List<Value<Vector3>> moves;
            if (clip.File != null)
            {
                moves = new List<Value<Vector3>>();
                if (MeshFiles.LoadClip(clip.File, out _) is { } data)
                    for (int i = 0; i < data.RootTimes.Length; i++)
                        moves.Add(new Value<Vector3>(data.RootTimes[i], data.RootMoves[i], ClipEase.Linear));
            }
            else
                moves = clip.Keys.Where(k => k.Root != null).Select(k => new Value<Vector3>(k.Time, k.Root.Value, k.Ease)).ToList();
            Close(clip, moves);
            return moves;
        }

        private static T At<T>(List<Value<T>> values, float time, Func<T, T, float, T> mix)
        {
            if (time <= values[0].Time) return values[0].Target;
            // The first key at or after the time; a clip file can have thousands.
            int low = 1, high = values.Count;
            while (low < high)
            {
                int middle = (low + high) / 2;
                if (values[middle].Time < time) low = middle + 1;
                else high = middle;
            }
            if (low == values.Count) return values[values.Count - 1].Target;
            Value<T> from = values[low - 1], to = values[low];
            if (time >= to.Time) return to.Target;
            float t = (time - from.Time) / (to.Time - from.Time);
            if (from.Ease == ClipEase.Hold) return from.Target;
            if (from.Ease == ClipEase.Smooth) t = t * t * (3 - 2 * t);
            return mix(from.Target, to.Target, t);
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
