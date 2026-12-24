using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// The "rig" and "bone" operations of a document with a rig. Static, so that the adapter of an imported model's
    /// .rig file can use them too. A bad request throws <see cref="ArgumentException"/> saying what to send.
    /// </summary>
    public static class RigOperations
    {
        public static readonly string[] Ops = { "rig", "bone", "clip" };
        private const string BonePrefix = "bone:";

        /// <summary>The bounds of the unrigged model in spec space, and what the pivot adds to it.</summary>
        public delegate (BoundingBox bounds, Vector3 pivot) Measure(JsonObject rootWithoutRig);

        public static bool TryRun(string op, JsonObject fields, JsonObject root, ISet<string> touched, Measure measure)
        {
            switch (op)
            {
                case "rig": Rig(fields, root, touched, measure); return true;
                case "bone": Bone(fields, root, touched); return true;
                case "clip": Clip(fields, root, touched); return true;
                default: return false;
            }
        }

        /// <summary>Items that are tracked on their own, so two people can change different ones.</summary>
        public static IEnumerable<(string id, JsonObject item)> ExtraItems(JsonObject root)
        {
            foreach (JsonObject bone in Bones(root))
                if (SpecDocument.Str(bone, "name") is { } name) yield return (BonePrefix + name, bone);
            foreach (JsonObject clip in Clips(root))
                if (SpecDocument.Str(clip, "name") is { } name) yield return (ClipPrefix + name, clip);
        }

        private const string ClipPrefix = "clip:";

        private static List<JsonObject> Clips(JsonObject root) =>
            SpecDocument.Field(root, "clips") is JsonArray clips ? clips.OfType<JsonObject>().ToList() : new List<JsonObject>();

        private static List<JsonObject> Keys(JsonObject clip) =>
            SpecDocument.Field(clip, "keys") is JsonArray keys ? keys.OfType<JsonObject>().ToList() : new List<JsonObject>();

        private static double Time(JsonObject key) =>
            SpecDocument.Field(key, "time") is JsonValue v && double.TryParse(v.ToJsonString(), CultureInfo.InvariantCulture, out double t) ? t : 0;

        // The bone each track of a clip file moves; written into the document the first time one changes.
        private static void EditFileBones(JsonObject clip, ISet<string> touched, string bone, string to)
        {
            if (SpecDocument.Str(clip, "file") is not { } file) return;
            string key = SpecDocument.Key(clip, "bones");
            List<string> names = key != null && clip[key] is JsonArray list
                ? list.Select(n => n is JsonValue v && v.TryGetValue(out string s) ? s : "").ToList()
                : MeshFiles.LoadClip(file, out _)?.Bones.ToList();
            if (names == null || !names.Contains(bone)) return;
            clip[key ?? "bones"] = new JsonArray(names.Select(n => (JsonNode)(n == bone ? to ?? "" : n)).ToArray());
            touched.Add(ClipPrefix + SpecDocument.Str(clip, "name"));
        }

        // Skin lists are by slot, so a bone that goes is replaced, never left out. Empty = no bone.
        private static void EditSkins(JsonObject root, ISet<string> touched, Func<string, string> change)
        {
            void Walk(JsonArray parts)
            {
                if (parts == null) return;
                foreach (JsonObject part in parts.OfType<JsonObject>())
                {
                    if (SpecDocument.Key(part, "skin") is { } key && part[key] is JsonArray list)
                    {
                        var old = list.Select(n => n is JsonValue v && v.TryGetValue(out string s) ? s : "").ToList();
                        var fresh = old.Select(n => n.Length == 0 ? n : change(n) ?? "").ToList();
                        if (!fresh.SequenceEqual(old))
                        {
                            if (fresh.All(n => n.Length == 0)) part.Remove(key);
                            else part[key] = new JsonArray(fresh.Select(n => (JsonNode)n).ToArray());
                            touched.Add(SpecDocument.Str(part, "name") ?? "");
                        }
                    }
                    Walk(SpecDocument.Field(part, "children") as JsonArray);
                }
            }
            Walk(SpecDocument.Field(root, "parts") as JsonArray);
        }

        // Bone names inside the clips follow a rename (to) or a removal (null).
        private static void EditPoses(JsonObject root, ISet<string> touched, string bone, string to)
        {
            foreach (JsonObject clip in Clips(root))
            {
                EditFileBones(clip, touched, bone, to);
                foreach (JsonObject key in Keys(clip))
                {
                    if (SpecDocument.Field(key, "pose") is not JsonObject pose || !pose.ContainsKey(bone)) continue;
                    JsonNode value = pose[bone];
                    pose.Remove(bone);
                    if (to != null) pose[to] = value;
                    touched.Add(ClipPrefix + SpecDocument.Str(clip, "name"));
                }
            }
        }

        private static void Clip(JsonObject op, JsonObject root, ISet<string> touched)
        {
            string action = SpecDocument.Str(op, "action");
            string id = SpecDocument.Str(op, "id");
            var fields = SpecDocument.Field(op, "fields") as JsonObject;
            string[] actions = { "add", "set", "remove", "rename", "duplicate", "key", "removeKey", "moveKey" };
            if (action == null || !actions.Contains(action))
                throw new ArgumentException("\"action\" is " + string.Join(", ", actions) + SpecReader.DidYouMean(action, actions));

            List<JsonObject> clips = Clips(root);
            var taken = clips.Select(c => SpecDocument.Str(c, "name")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string Free(string stem)
            {
                string name = stem;
                for (int n = 2; taken.Contains(name); n++) name = stem + "_" + n;
                return name;
            }
            JsonArray List()
            {
                if (SpecDocument.Field(root, "clips") is JsonArray existing) return existing;
                var created = new JsonArray();
                string parts = SpecDocument.Key(root, "parts");
                if (parts != null) root.Insert(root.IndexOf(parts), "clips", created);
                else root["clips"] = created;
                return created;
            }

            if (action == "add")
            {
                // An imported model's .rig ("model") may animate the skeleton its file brought.
                if (Bones(root).Count == 0 && SpecDocument.Key(root, "model") == null)
                    throw new ArgumentException("add a rig before clips");
                if (string.IsNullOrEmpty(id)) id = Free("clip");
                else if (taken.Contains(id)) throw new ArgumentException("clip '" + id + "' already exists");
                var added = new JsonObject { ["name"] = id, ["duration"] = 1 };
                foreach (var (key, value) in fields ?? new JsonObject())
                    if (value != null && !string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                        added[key] = value.DeepClone();
                List().Add(added);
                touched.Add(ClipPrefix + id);
                return;
            }

            if (string.IsNullOrEmpty(id)) throw new ArgumentException("needs \"id\": the name of a clip");
            JsonObject clip = clips.FirstOrDefault(c => string.Equals(SpecDocument.Str(c, "name"), id, StringComparison.OrdinalIgnoreCase)) ??
                throw new ArgumentException("no clip '" + id + "'" + SpecReader.DidYouMean(id, clips.Select(c => SpecDocument.Str(c, "name"))));
            id = SpecDocument.Str(clip, "name");
            touched.Add(ClipPrefix + id);

            double Number(string field)
            {
                if (SpecDocument.Field(op, field) is JsonValue v && v.GetValueKind() == JsonValueKind.Number &&
                    double.TryParse(v.ToJsonString(), CultureInfo.InvariantCulture, out double number)) return Math.Round(number, 4);
                throw new ArgumentException("needs \"" + field + "\" in seconds");
            }
            JsonObject KeyAt(double time) => Keys(clip).FirstOrDefault(k => Math.Abs(Time(k) - time) < 0.001);
            JsonArray KeyList()
            {
                if (SpecDocument.Field(clip, "keys") is JsonArray existing) return existing;
                var created = new JsonArray();
                clip["keys"] = created;
                return created;
            }
            void Place(JsonObject key)
            {
                JsonArray keys = KeyList();
                int at = 0;
                while (at < keys.Count && keys[at] is JsonObject other && Time(other) < Time(key)) at++;
                keys.Insert(at, key);
            }

            switch (action)
            {
                case "set":
                    if (fields == null) throw new ArgumentException("needs \"fields\": {...}");
                    foreach (var (key, value) in fields)
                    {
                        if (string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                            throw new ArgumentException("use action \"rename\" to change a clip's name");
                        string existing = SpecDocument.Key(clip, key);
                        if (value != null) clip[existing ?? key] = value.DeepClone();
                        else if (existing != null) clip.Remove(existing);
                    }
                    break;
                case "remove":
                    ((JsonArray)clip.Parent).Remove(clip);
                    break;
                case "rename":
                case "duplicate":
                {
                    string to = SpecDocument.Str(op, "to");
                    if (action == "duplicate" && string.IsNullOrWhiteSpace(to)) to = Free(id);
                    if (string.IsNullOrWhiteSpace(to)) throw new ArgumentException("needs \"to\": the new name");
                    if (action == "rename" && to == id) return;
                    if (taken.Contains(to) && !(action == "rename" && string.Equals(to, id, StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("clip '" + to + "' already exists");
                    JsonObject target = clip;
                    if (action == "duplicate")
                    {
                        target = (JsonObject)clip.DeepClone();
                        List().Add(target);
                    }
                    target[SpecDocument.Key(target, "name")] = to;
                    touched.Add(ClipPrefix + to);
                    break;
                }
                case "key":
                {
                    double time = Number("time");
                    JsonObject key = KeyAt(time);
                    if (key == null)
                    {
                        key = new JsonObject { ["time"] = time };
                        Place(key);
                    }
                    if (SpecDocument.Field(op, "pose") is JsonObject changes)
                    {
                        if (SpecDocument.Field(key, "pose") is not JsonObject pose) key["pose"] = pose = new JsonObject();
                        foreach (var (bone, value) in changes)
                        {
                            if (value == null) pose.Remove(bone);
                            else pose[bone] = value.DeepClone();
                        }
                        if (pose.Count == 0) key.Remove(SpecDocument.Key(key, "pose"));
                    }
                    foreach (string field in new[] { "root", "ease" })
                    {
                        if (SpecDocument.Key(op, field) is not { } given) continue;
                        if (op[given] != null) key[field] = op[given].DeepClone();
                        else if (SpecDocument.Key(key, field) is { } old) key.Remove(old);
                    }
                    break;
                }
                case "removeKey":
                case "moveKey":
                {
                    double time = Number("time");
                    JsonObject key = KeyAt(time) ?? throw new ArgumentException("no key at " + time + " s");
                    double to = action == "moveKey" ? Number("to") : 0;
                    if (action == "moveKey" && KeyAt(to) is { } there && there != key)
                        throw new ArgumentException("there is already a key at " + to + " s");
                    KeyList().Remove(key);
                    if (action == "moveKey")
                    {
                        key[SpecDocument.Key(key, "time")] = to;
                        Place(key);
                    }
                    break;
                }
            }
        }

        private static List<JsonObject> Bones(JsonObject root) =>
            SpecDocument.Field(SpecDocument.Field(root, "rig") as JsonObject, "bones") is JsonArray bones
                ? bones.OfType<JsonObject>().ToList() : new List<JsonObject>();

        private static string Name(JsonObject bone) => SpecDocument.Str(bone, "name");
        private static string Parent(JsonObject bone) => SpecDocument.Str(bone, "parent");

        private static void Rig(JsonObject op, JsonObject root, ISet<string> touched, Measure measure)
        {
            string action = SpecDocument.Str(op, "action");
            var before = Bones(root).Select(Name).ToList();
            if (action == "clear")
            {
                if (SpecDocument.Key(root, "rig") is { } key) root.Remove(key);
                if (SpecDocument.Key(root, "clips") is { } clips)
                {
                    foreach (JsonObject clip in Clips(root)) touched.Add(ClipPrefix + SpecDocument.Str(clip, "name"));
                    root.Remove(clips);
                }
                EditPartBones(root, touched, _ => null);
                EditSkins(root, touched, _ => null);
            }
            else if (action == "preset")
            {
                string preset = SpecDocument.Str(op, "preset");
                if (preset == null || !RigPresets.Names.Contains(preset))
                    throw new ArgumentException("\"preset\" is " + string.Join(", ", RigPresets.Names) +
                        SpecReader.DidYouMean(preset, RigPresets.Names));

                var bare = (JsonObject)root.DeepClone();
                if (SpecDocument.Key(bare, "rig") is { } old) bare.Remove(old);
                EditPartBones(bare, new HashSet<string>(), _ => null);
                if (SpecDocument.Key(bare, "clips") is { } oldClips) bare.Remove(oldClips);
                var (bounds, pivot) = measure(bare);
                JsonArray bones = RigPresets.Make(preset, bounds, pivot);

                var kept = bones.OfType<JsonObject>().Select(Name).ToHashSet(StringComparer.Ordinal);
                foreach (string gone in Bones(root).Select(Name).Where(n => !kept.Contains(n)).ToList())
                    EditPoses(root, touched, gone, null);
                JsonObject rig = EnsureRig(root);
                rig[SpecDocument.Key(rig, "bones") ?? "bones"] = bones;
                // A list keeps the names the new skeleton still has.
                var names = Bones(root).Select(Name).ToHashSet(StringComparer.Ordinal);
                EditPartBones(root, touched, name => names.Contains(name) ? name : null);
                EditSkins(root, touched, name => names.Contains(name) ? name : null);
            }
            else throw new ArgumentException("\"action\" is preset (with \"preset\") or clear");

            foreach (string name in before.Concat(Bones(root).Select(Name))) touched.Add(BonePrefix + name);
            touched.Add(SpecDocument.DocumentItem);
        }

        private static JsonObject EnsureRig(JsonObject root)
        {
            if (SpecDocument.Field(root, "rig") is JsonObject existing) return existing;
            var rig = new JsonObject();
            // Before the parts, where a person looks for it.
            string parts = SpecDocument.Key(root, "parts");
            if (SpecDocument.Key(root, "rig") is { } empty) root.Remove(empty);
            if (parts != null) root.Insert(root.IndexOf(parts), "rig", rig);
            else root["rig"] = rig;
            return rig;
        }

        // Rewrites every part's "bones": a null name leaves the list, an empty list leaves the part.
        private static void EditPartBones(JsonObject root, ISet<string> touched, Func<string, string> change)
        {
            void Walk(JsonArray parts)
            {
                if (parts == null) return;
                foreach (JsonObject part in parts.OfType<JsonObject>())
                {
                    if (SpecDocument.Key(part, "bones") is { } key && part[key] is JsonArray list)
                    {
                        var old = list.Select(n => n is JsonValue v && v.TryGetValue(out string s) ? s : null).ToList();
                        var fresh = old.Select(n => n == null ? null : change(n)).Where(n => n != null).Distinct().ToList();
                        if (!fresh.SequenceEqual(old))
                        {
                            if (fresh.Count == 0) part.Remove(key);
                            else part[key] = new JsonArray(fresh.Select(n => (JsonNode)n).ToArray());
                            touched.Add(SpecDocument.Str(part, "name") ?? "");
                        }
                    }
                    Walk(SpecDocument.Field(part, "children") as JsonArray);
                }
            }
            Walk(SpecDocument.Field(root, "parts") as JsonArray);
        }

        private static void Bone(JsonObject op, JsonObject root, ISet<string> touched)
        {
            string action = SpecDocument.Str(op, "action");
            string id = SpecDocument.Str(op, "id");
            var fields = SpecDocument.Field(op, "fields") as JsonObject;
            string[] actions = { "add", "set", "move", "rename", "remove", "mirror" };
            if (action == null || !actions.Contains(action))
                throw new ArgumentException("\"action\" is " + string.Join(", ", actions) + SpecReader.DidYouMean(action, actions));

            List<JsonObject> bones = Bones(root);
            if (action == "add")
            {
                if (fields == null) throw new ArgumentException("needs \"fields\": {\"position\": [x, y, z], \"parent\": \"...\"}");
                if (string.IsNullOrEmpty(id))
                {
                    var taken = bones.Select(Name).ToHashSet(StringComparer.Ordinal);
                    id = "bone";
                    for (int n = 2; taken.Contains(id); n++) id = "bone_" + n;
                }
                else if (bones.Any(b => Name(b) == id)) throw new ArgumentException("bone '" + id + "' already exists");

                var added = new JsonObject { ["name"] = id };
                foreach (var (key, value) in fields)
                    if (value != null && !string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                        added[key] = value.DeepClone();
                JsonObject rig = EnsureRig(root);
                if (SpecDocument.Field(rig, "bones") is not JsonArray list) rig["bones"] = list = new JsonArray();
                list.Add(added);
                touched.Add(BonePrefix + id);
                return;
            }

            if (string.IsNullOrEmpty(id)) throw new ArgumentException("needs \"id\": the name of a bone");
            JsonObject bone = bones.FirstOrDefault(b => Name(b) == id) ??
                throw new ArgumentException("no bone '" + id + "'" + SpecReader.DidYouMean(id, bones.Select(Name)));

            switch (action)
            {
                case "set":
                    if (fields == null) throw new ArgumentException("needs \"fields\": {...}");
                    foreach (var (key, value) in fields)
                    {
                        if (string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                            throw new ArgumentException("use action \"rename\" to change a bone's name");
                        string existing = SpecDocument.Key(bone, key);
                        if (value != null) bone[existing ?? key] = value.DeepClone();
                        else if (existing != null) bone.Remove(existing);
                    }
                    touched.Add(BonePrefix + id);
                    break;
                case "move":
                {
                    if (SpecDocument.Field(op, "by") is not JsonArray by || by.Count != 3 ||
                        by.Any(n => n is not JsonValue v || v.GetValueKind() != JsonValueKind.Number))
                        throw new ArgumentException("needs \"by\": [x, y, z]");
                    double[] offset = by.Select(n => n.GetValue<double>()).ToArray();
                    bool only = SpecDocument.Field(op, "only") is JsonValue flag && flag.TryGetValue(out bool set) && set;
                    foreach (JsonObject moved in only ? new List<JsonObject> { bone } : Branch(bones, bone))
                    {
                        ModelSpecAdapter.AddTo(moved, "position", offset);
                        if (!only && SpecDocument.Key(moved, "tail") != null) ModelSpecAdapter.AddTo(moved, "tail", offset);
                        touched.Add(BonePrefix + Name(moved));
                    }
                    break;
                }
                case "rename":
                {
                    string to = SpecDocument.Str(op, "to");
                    if (string.IsNullOrWhiteSpace(to)) throw new ArgumentException("needs \"to\": the new name");
                    if (to == id) return;
                    if (bones.Any(b => Name(b) == to)) throw new ArgumentException("bone '" + to + "' already exists");
                    bone[SpecDocument.Key(bone, "name")] = to;
                    foreach (JsonObject child in bones.Where(b => Parent(b) == id))
                    {
                        child[SpecDocument.Key(child, "parent")] = to;
                        touched.Add(BonePrefix + Name(child));
                    }
                    EditPartBones(root, touched, name => name == id ? to : name);
                    EditSkins(root, touched, name => name == id ? to : name);
                    EditPoses(root, touched, id, to);
                    touched.Add(BonePrefix + id);
                    touched.Add(BonePrefix + to);
                    break;
                }
                case "remove":
                {
                    string parent = Parent(bone);
                    foreach (JsonObject child in bones.Where(b => Parent(b) == id))
                    {
                        string key = SpecDocument.Key(child, "parent");
                        if (parent == null) child.Remove(key);
                        else child[key] = parent;
                        touched.Add(BonePrefix + Name(child));
                    }
                    ((JsonArray)bone.Parent).Remove(bone);
                    EditPartBones(root, touched, name => name == id ? null : name);
                    string heir = parent ?? bones.Where(b => Parent(b) == null && b != bone).Select(Name).FirstOrDefault();
                    EditSkins(root, touched, name => name == id ? heir : name);
                    EditPoses(root, touched, id, null);
                    touched.Add(BonePrefix + id);
                    break;
                }
                case "mirror":
                    Mirror(bones, bone, (JsonArray)bone.Parent, touched);
                    break;
            }
        }

        // The bone and everything below it, parents first.
        private static List<JsonObject> Branch(List<JsonObject> bones, JsonObject top)
        {
            var branch = new List<JsonObject> { top };
            for (int i = 0; i < branch.Count; i++)
                branch.AddRange(bones.Where(b => Parent(b) == Name(branch[i]) && !branch.Contains(b)));
            return branch;
        }

        private static void Mirror(List<JsonObject> bones, JsonObject top, JsonArray list, ISet<string> touched)
        {
            List<JsonObject> branch = Branch(bones, top);
            foreach (JsonObject bone in branch)
                if (RigNames.Swap(Name(bone)) == null)
                    throw new ArgumentException("'" + Name(bone) + "' has no Left/Right (or _L/_R) in its name, so it has no other side");
            var targets = branch.Select(b => RigNames.Swap(Name(b))).ToHashSet(StringComparer.Ordinal);

            foreach (JsonObject source in branch)
            {
                string name = RigNames.Swap(Name(source));
                string parent = Parent(source);
                if (parent != null && RigNames.Swap(parent) is { } across &&
                    (targets.Contains(across) || bones.Any(b => Name(b) == across)))
                    parent = across;

                JsonObject target = bones.FirstOrDefault(b => Name(b) == name);
                if (target == null)
                {
                    target = new JsonObject { ["name"] = name };
                    list.Add(target);
                }
                string before = target.ToJsonString();
                Put(target, "parent", parent == null ? null : JsonValue.Create(parent));
                Put(target, "position", Flipped(SpecDocument.Field(source, "position")));
                Put(target, "tail", Flipped(SpecDocument.Field(source, "tail")));
                if (target.ToJsonString() != before) touched.Add(BonePrefix + name);
            }
        }

        private static void Put(JsonObject into, string field, JsonNode value)
        {
            string key = SpecDocument.Key(into, field);
            if (value == null)
            {
                if (key != null) into.Remove(key);
            }
            else if (key == null || into[key]?.ToJsonString() != value.ToJsonString()) into[key ?? field] = value;
        }

        // A point across X = 0; a formula stays a formula.
        private static JsonNode Flipped(JsonNode node)
        {
            if (node is not JsonArray point || point.Count == 0) return node?.DeepClone();
            var result = (JsonArray)point.DeepClone();
            if (result[0] is JsonValue value)
            {
                if (value.TryGetValue(out string formula)) result[0] = Negated(formula);
                else if (double.TryParse(value.ToJsonString(), CultureInfo.InvariantCulture, out double x))
                    result[0] = x == 0 ? 0 : -x;
            }
            return result;
        }

        private static string Negated(string formula)
        {
            string body = formula.TrimStart('=');
            if (body.StartsWith("-(", StringComparison.Ordinal) && body.EndsWith(")", StringComparison.Ordinal))
            {
                // Unwrap only when that last bracket closes the first one.
                int depth = 0, i = 1;
                for (; i < body.Length; i++)
                    if (body[i] == '(') depth++;
                    else if (body[i] == ')' && --depth == 0) break;
                if (i == body.Length - 1) return "=" + body.Substring(2, body.Length - 3);
            }
            return "=-(" + body + ")";
        }
    }
}
