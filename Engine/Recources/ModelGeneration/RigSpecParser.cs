using System.Text.Json;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Reads the "rig" block. Its own class because an imported model's .rig file holds the same block. Errors go to
    /// the reader with their JSON path.
    /// </summary>
    public static class RigSpecParser
    {
        private static readonly string[] RigFields = { "falloff", "bones" };
        private static readonly string[] BoneFields = { "name", "parent", "position", "tail" };
        private const float MinLength = 0.01f;

        private sealed class Raw
        {
            public string Name, ParentName, Path;
            public Vector3 Position;
            public Vector3? Tail;
            public int Parent = -1;
        }

        /// <summary>
        /// Null when the root has no rig. <paramref name="names"/> gets every bone name the block mentions, also when
        /// it has errors, so that a part's "bones" list is not reported a second time.
        /// </summary>
        public static RigSpec Read(SpecReader reader, JsonElement root, HashSet<string> names)
        {
            if (!SpecReader.TryGet(root, "rig", out JsonElement element) || !reader.Object(element, "rig")) return null;
            reader.CheckFields(element, "rig", RigFields);
            var rig = new RigSpec
            {
                Falloff = reader.Number(element, "falloff", "rig", RigSpec.DefaultFalloff, 1, 12),
            };

            if (!SpecReader.TryGet(element, "bones", out JsonElement bones) || bones.ValueKind != JsonValueKind.Array ||
                bones.GetArrayLength() < 1 || bones.GetArrayLength() > RigSpec.MaxBones)
            {
                reader.Error("rig.bones", "a rig needs a list of 1 to " + RigSpec.MaxBones + " bones");
                return rig;
            }

            var raws = new List<Raw>();
            int i = 0;
            foreach (JsonElement item in bones.EnumerateArray())
            {
                string path = "rig.bones[" + i++ + "]";
                reader.Id = null;
                if (!reader.Object(item, path)) continue;
                reader.CheckFields(item, path, BoneFields);
                var raw = new Raw { Path = path, Name = reader.Text(item, "name", path, null) };
                reader.Id = raw.Name == null ? null : "bone:" + raw.Name;
                if (string.IsNullOrEmpty(raw.Name))
                {
                    reader.Error(path + ".name", "every bone needs a name");
                    continue;
                }
                if (raw.Name.Length > 64 || raw.Name.Any(c => char.IsWhiteSpace(c) || c == '.'))
                    reader.Error(path + ".name", "a bone name has no spaces or dots and at most 64 characters");
                if (!names.Add(raw.Name))
                {
                    reader.Error(path + ".name", "another bone is already named '" + raw.Name + "'");
                    continue;
                }
                raw.ParentName = reader.Text(item, "parent", path, null);
                if (!SpecReader.TryGet(item, "position", out _))
                    reader.Error(path + ".position", "a bone needs a position [x, y, z]");
                raw.Position = reader.Vector(item, "position", path, Vector3.Zero);
                if (SpecReader.TryGet(item, "tail", out _)) raw.Tail = reader.Vector(item, "tail", path, raw.Position);
                raws.Add(raw);
            }
            reader.Id = null;
            Resolve(reader, rig, raws);
            return rig;
        }

        private static readonly string[] ClipFields = { "name", "duration", "loop", "keys", "file", "bones" };
        private static readonly string[] KeyFields = { "time", "pose", "root", "ease" };

        /// <summary>The "clips" block; <paramref name="bones"/> are the names the rig mentions.</summary>
        public static List<ClipSpec> ReadClips(SpecReader reader, JsonElement root, HashSet<string> bones, bool ownSkeleton = false)
        {
            var clips = new List<ClipSpec>();
            if (!SpecReader.TryGet(root, "clips", out JsonElement element)) return clips;
            if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() > ClipSpec.MaxClips)
            {
                reader.Error("clips", "a list of up to " + ClipSpec.MaxClips + " clips");
                return clips;
            }
            if (element.GetArrayLength() > 0 && !ownSkeleton && !SpecReader.TryGet(root, "rig", out _))
                reader.Error("clips", "clips need a \"rig\"");

            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int i = 0;
            foreach (JsonElement item in element.EnumerateArray())
            {
                string path = "clips[" + i++ + "]";
                reader.Id = null;
                if (!reader.Object(item, path)) continue;
                reader.CheckFields(item, path, ClipFields);
                string name = reader.Text(item, "name", path, null);
                reader.Id = name == null ? null : "clip:" + name;
                if (string.IsNullOrWhiteSpace(name) || name.Length > 64) reader.Error(path + ".name", "every clip needs a name of up to 64 characters");
                else if (!names.Add(name)) reader.Error(path + ".name", "another clip is already named '" + name + "'");

                var clip = new ClipSpec
                {
                    Name = name,
                    Duration = reader.Number(item, "duration", path, 1, 0.01f, ClipSpec.MaxDuration),
                    Loop = reader.Flag(item, "loop", path, false),
                };
                ReadClipFile(reader, item, path, clip, bones);
                if (SpecReader.TryGet(item, "keys", out JsonElement keys))
                {
                    if (keys.ValueKind != JsonValueKind.Array || keys.GetArrayLength() > ClipSpec.MaxKeys)
                        reader.Error(path + ".keys", "a list of up to " + ClipSpec.MaxKeys + " keys");
                    else
                    {
                        int k = 0;
                        foreach (JsonElement key in keys.EnumerateArray())
                            if (ReadKey(reader, key, path + ".keys[" + k++ + "]", clip.Duration, bones) is { } read) clip.Keys.Add(read);
                    }
                }
                clip.Keys.Sort((a, b) => a.Time.CompareTo(b.Time));
                for (int k = 1; k < clip.Keys.Count; k++)
                    if (clip.Keys[k].Time - clip.Keys[k - 1].Time < 0.0009f)
                        reader.Error(path + ".keys", "two keys at " + clip.Keys[k].Time + " s: keys are at least 1 ms apart");
                clips.Add(clip);
            }
            reader.Id = null;
            return clips;
        }

        private static void ReadClipFile(SpecReader reader, JsonElement item, string path, ClipSpec clip, HashSet<string> bones)
        {
            clip.File = reader.Text(item, "file", path, null);
            bool named = SpecReader.TryGet(item, "bones", out JsonElement list);
            if (clip.File == null)
            {
                if (named) reader.Error(path + ".bones", "only a clip with a \"file\" lists bones");
                return;
            }
            if (SpecReader.TryGet(item, "keys", out _)) reader.Error(path + ".keys", "a clip has a \"file\" or \"keys\", not both");
            ClipData data = MeshFiles.LoadClip(clip.File, out string error);
            if (data == null) reader.Error(path + ".file", error);
            if (!named) return;
            if (list.ValueKind != JsonValueKind.Array || list.EnumerateArray().Any(b => b.ValueKind != JsonValueKind.String))
            {
                reader.Error(path + ".bones", "must be a list of bone names");
                return;
            }
            clip.FileBones = list.EnumerateArray().Select(b => b.GetString()).ToList();
            foreach (string bone in clip.FileBones)
                if (bone.Length > 0 && !bones.Contains(bone))
                    reader.Error(path + ".bones", "no bone named '" + bone + "'" + SpecReader.DidYouMean(bone, bones));
        }

        private static ClipKey ReadKey(SpecReader reader, JsonElement element, string path, float duration, HashSet<string> bones)
        {
            if (!reader.Object(element, path)) return null;
            reader.CheckFields(element, path, KeyFields);
            if (!SpecReader.TryGet(element, "time", out _)) reader.Error(path + ".time", "a key needs a time in seconds");
            var key = new ClipKey { Time = reader.Number(element, "time", path, 0, 0, ClipSpec.MaxDuration) };
            if (key.Time > duration + 0.0005f) reader.Error(path + ".time", "this is after the clip's end (" + duration + " s)");

            string ease = reader.Text(element, "ease", path, "smooth");
            if (!Enum.TryParse(ease, true, out key.Ease) || !Enum.IsDefined(key.Ease))
                reader.Error(path + ".ease", "smooth, linear or hold");
            if (SpecReader.TryGet(element, "root", out _)) key.Root = reader.Vector(element, "root", path, Vector3.Zero);
            if (SpecReader.TryGet(element, "pose", out JsonElement pose) && reader.Object(pose, path + ".pose"))
                foreach (JsonProperty bone in pose.EnumerateObject())
                {
                    if (!bones.Contains(bone.Name))
                        reader.Error(path + ".pose", "no bone named '" + bone.Name + "'" + SpecReader.DidYouMean(bone.Name, bones));
                    else if (reader.TryVector3(bone.Value, path + ".pose." + bone.Name, out Vector3 degrees))
                        key.Pose[bone.Name] = degrees;
                }
            return key;
        }

        // Parent indices, one root, no cycles; then the bones parents first, with their tails.
        private static void Resolve(SpecReader reader, RigSpec rig, List<Raw> raws)
        {
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < raws.Count; i++) index[raws[i].Name] = i;

            var orphan = new bool[raws.Count];
            for (int i = 0; i < raws.Count; i++)
            {
                Raw raw = raws[i];
                if (raw.ParentName == null) continue;
                if (index.TryGetValue(raw.ParentName, out int parent)) raw.Parent = parent;
                else
                {
                    orphan[i] = true;
                    reader.Errors.Add(new SpecIssue(raw.Path + ".parent", "no bone named '" + raw.ParentName + "'" +
                        SpecReader.DidYouMean(raw.ParentName, index.Keys), "bone:" + raw.Name));
                }
            }

            // A bone whose chain of parents does not end is in a circle (or hangs below one).
            var reported = new bool[raws.Count];
            bool cycle = false;
            for (int i = 0; i < raws.Count; i++)
            {
                var seen = new HashSet<int>();
                int at = i;
                while (at >= 0 && seen.Add(at)) at = raws[at].Parent;
                if (at < 0 || reported[at]) continue;
                for (int k = at; !reported[k]; k = raws[k].Parent) reported[k] = true;
                reader.Errors.Add(new SpecIssue(raws[at].Path + ".parent", "these bones are each other's parents (a cycle)",
                    "bone:" + raws[at].Name));
                cycle = true;
            }
            if (cycle) return;

            var roots = Enumerable.Range(0, raws.Count).Where(i => raws[i].Parent < 0 && !orphan[i]).ToList();
            foreach (int extra in roots.Skip(1))
                reader.Errors.Add(new SpecIssue(raws[extra].Path + ".parent", "a rig has one root: give '" + raws[extra].Name +
                    "' a parent (only '" + raws[roots[0]].Name + "' has none)", "bone:" + raws[extra].Name));
            if (raws.Count == 0) return;

            // Parents first, otherwise in the order written.
            var order = new List<int>();
            var placed = new bool[raws.Count];
            void Place(int i)
            {
                if (placed[i]) return;
                placed[i] = true;
                if (raws[i].Parent >= 0) Place(raws[i].Parent);
                order.Add(i);
            }
            for (int i = 0; i < raws.Count; i++) Place(i);

            var newIndex = new int[raws.Count];
            for (int i = 0; i < order.Count; i++) newIndex[order[i]] = i;
            foreach (int i in order)
                rig.Bones.Add(new BoneSpec
                {
                    Name = raws[i].Name,
                    Position = raws[i].Position,
                    Parent = raws[i].Parent < 0 ? -1 : newIndex[raws[i].Parent],
                });
            Tails(rig, order.Select(i => raws[i].Tail).ToList());
        }

        // Unwritten tails: towards the children; a bone without any goes half its parent's length further.
        private static void Tails(RigSpec rig, List<Vector3?> written)
        {
            for (int i = 0; i < rig.Bones.Count; i++)
            {
                BoneSpec bone = rig.Bones[i];
                var children = rig.Bones.Where(b => b.Parent == i).ToList();
                Vector3 direction = Vector3.UnitZ;
                float length = 0.1f;
                if (bone.Parent >= 0)
                {
                    BoneSpec parent = rig.Bones[bone.Parent];
                    Vector3 along = parent.Tail - parent.Position;
                    if (along.LengthSquared() > 1e-8f) direction = Vector3.Normalize(along);
                    length = along.Length() / 2;
                }

                Vector3 tail;
                if (written[i] is { } own) tail = own;
                else if (children.Count > 0)
                {
                    tail = Vector3.Zero;
                    foreach (BoneSpec child in children) tail += child.Position;
                    tail /= children.Count;
                }
                else tail = bone.Position + direction * length;

                Vector3 offset = tail - bone.Position;
                if (offset.Length() < MinLength)
                    tail = bone.Position + (offset.LengthSquared() > 1e-10f ? Vector3.Normalize(offset) : direction) * MinLength;
                bone.Tail = tail;
            }
        }
    }
}
