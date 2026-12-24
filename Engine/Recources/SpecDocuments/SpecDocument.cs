using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Engine.Recources.SpecDocuments
{
    public sealed record SpecApplyResult(bool Ok, int Revision, IReadOnlyList<SpecIssue> Errors,
        IReadOnlyList<string> Warnings, IReadOnlyList<string> ChangedIds, string Code = null, object Check = null)
    {
        /// <summary>For a dry run: the text the document would get.</summary>
        public string Text { get; init; }
    }

    public sealed record SpecRevision(int Revision, string Author, string Label, DateTime At);

    /// <summary>
    /// A spec that a person and an assistant edit together. Every change is a list of operations (or an undo) that
    /// raises <see cref="Revision"/> by one; a batch with an error changes nothing. Thread-safe.
    /// </summary>
    public sealed class SpecDocument : IDisposable
    {
        public const string RevisionConflict = "REVISION_CONFLICT";
        public const string Invalid = "INVALID";
        private const int HistoryLimit = 100;
        /// <summary>Stands for the top-level fields in conflict checks.</summary>
        public const string DocumentItem = "$document";

        private readonly object _sync = new object();
        private readonly Dictionary<string, int> _changedAt = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<(SpecRevision info, string text)> _history = new List<(SpecRevision, string)>();
        private readonly List<string> _undo = new List<string>();
        private readonly List<string> _redo = new List<string>();
        private Timer _recoveryTimer;

        public SpecAdapter Adapter { get; }
        public string DocId { get; }
        public string Kind => Adapter.Kind;
        public string Text { get; private set; }
        public int Revision { get; private set; } = 1;
        public string FilePath { get; private set; }
        public bool IsDirty { get; private set; }
        /// <summary>When set, a dirty document is copied there 2 s after its last change.</summary>
        public string RecoveryDirectory { get; set; }

        /// <summary>Raised after every applied change, on the thread that made it.</summary>
        public event Action<SpecDocument, SpecRevision, IReadOnlyList<string>> Changed;

        public SpecDocument(SpecAdapter adapter, string text, string filePath = null, string docId = null, string author = "")
        {
            Adapter = adapter ?? throw new ArgumentNullException(nameof(adapter));
            Text = text ?? "";
            FilePath = filePath;
            DocId = docId ?? adapter.Kind + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            _history.Add((new SpecRevision(1, author, "open", DateTime.UtcNow), Text));
        }

        public IReadOnlyList<SpecRevision> History
        {
            get { lock (_sync) return _history.Select(h => h.info).ToList(); }
        }

        public bool CanUndo { get { lock (_sync) return _undo.Count > 0; } }
        public bool CanRedo { get { lock (_sync) return _redo.Count > 0; } }

        public string TextAt(int revision)
        {
            lock (_sync) return _history.FirstOrDefault(h => h.info.Revision == revision).text;
        }

        public SpecCheck Check() => Adapter.Check(Text);

        public void Save(string path = null)
        {
            lock (_sync)
            {
                FilePath = path ?? FilePath ?? throw new InvalidOperationException("The document has no file yet.");
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(FilePath)));
                string temp = FilePath + ".tmp";
                File.WriteAllText(temp, Text, new UTF8Encoding(false));
                File.Move(temp, FilePath, overwrite: true);
                IsDirty = false;
                DeleteRecovery();
            }
        }

        /// <summary>The work is kept somewhere other than <see cref="FilePath"/>, such as an imported asset.</summary>
        /// <summary>For a document made from something else, which no file holds yet.</summary>
        public void MarkUnsaved()
        {
            lock (_sync)
            {
                IsDirty = true;
                ScheduleRecovery();
            }
        }

        public void MarkSaved()
        {
            lock (_sync)
            {
                IsDirty = false;
                DeleteRecovery();
            }
        }

        public SpecApplyResult Apply(int baseRevision, JsonArray ops, string author, string label, bool dryRun = false)
        {
            SpecRevision info;
            SpecApplyResult result;
            lock (_sync)
            {
                if (baseRevision > Revision || baseRevision < 1)
                    return Fail(RevisionConflict, "baseRevision", "there is no revision " + baseRevision + " (now " + Revision + ")");
                if (ops == null || ops.Count == 0) return Fail(Invalid, "ops", "no operations");
                if (ops.Count > 200) return Fail(Invalid, "ops", "more than 200 operations in one batch");

                JsonObject root;
                try { root = Parse(Text); }
                catch (JsonException ex)
                {
                    // Only "replace" can repair text that does not parse.
                    if (ops.Count != 1 || Str(ops[0] as JsonObject, "op") != "replace")
                        return Fail(Invalid, "", "the document is not valid JSON, send one replace: " + ex.Message);
                    root = new JsonObject();
                }

                var touched = new HashSet<string>(StringComparer.Ordinal);
                var edit = new Edit(this, root, touched);
                for (int i = 0; i < ops.Count; i++)
                {
                    try { edit.Run(ops[i] as JsonObject); }
                    catch (OpException ex) { return Fail(Invalid, "ops[" + i + "]" + ex.Field, ex.Message, ex.Id); }
                    catch (Exception ex) when (ex is InvalidOperationException or FormatException or ArgumentException)
                    {
                        return Fail(Invalid, "ops[" + i + "]", ex.Message);
                    }
                }

                if (baseRevision < Revision)
                {
                    var conflicts = touched.Where(id => _changedAt.TryGetValue(id, out int at) && at > baseRevision).ToList();
                    if (edit.Replaced) conflicts.Add(DocumentItem);
                    if (conflicts.Count > 0)
                        return new SpecApplyResult(false, Revision,
                            conflicts.Select(id => new SpecIssue("", "'" + id + "' changed after revision " + baseRevision +
                                "; read it again", id)).ToList(),
                            Array.Empty<string>(), conflicts, RevisionConflict);
                }

                string text = edit.ReplacementText ?? Write(edit.Root);
                SpecCheck check = Adapter.Check(text);
                if (check.Errors.Count > 0)
                    return new SpecApplyResult(false, Revision, check.Errors, check.Warnings, Array.Empty<string>(), Invalid, check.Result);

                List<string> changed = Difference(Text, text);
                if (dryRun || text == Text)
                    return new SpecApplyResult(true, Revision, check.Errors, check.Warnings, changed, null, check.Result) { Text = text };

                _undo.Add(Text);
                if (_undo.Count > HistoryLimit) _undo.RemoveAt(0);
                _redo.Clear();
                info = Commit(text, author, label, changed);
                result = new SpecApplyResult(true, Revision, check.Errors, check.Warnings, changed, null, check.Result);
            }
            Changed?.Invoke(this, info, result.ChangedIds);
            return result;
        }

        /// <summary>Undo is itself a new revision, so the number never goes back.</summary>
        public SpecApplyResult Undo(string author, int steps = 1) => Step(_undo, _redo, author, "undo", steps);

        public SpecApplyResult Redo(string author, int steps = 1) => Step(_redo, _undo, author, "redo", steps);

        public SpecApplyResult RestoreRevision(int revision, string author)
        {
            SpecRevision info;
            SpecApplyResult result;
            lock (_sync)
            {
                string text = TextAt(revision);
                if (text == null) return Fail(Invalid, "toRevision", "revision " + revision + " is no longer kept");
                List<string> changed = Difference(Text, text);
                if (text == Text) return Unchanged(changed);
                _undo.Add(Text);
                _redo.Clear();
                info = Commit(text, author, "back to revision " + revision, changed);
                result = Unchanged(changed);
            }
            Changed?.Invoke(this, info, result.ChangedIds);
            return result;
        }

        private SpecApplyResult Step(List<string> from, List<string> to, string author, string label, int steps)
        {
            SpecRevision info;
            SpecApplyResult result;
            lock (_sync)
            {
                if (from.Count == 0) return Fail(Invalid, "", "nothing to " + label);
                string text = Text;
                for (int i = 0; i < Math.Max(1, steps) && from.Count > 0; i++)
                {
                    to.Add(text);
                    text = from[from.Count - 1];
                    from.RemoveAt(from.Count - 1);
                }
                List<string> changed = Difference(Text, text);
                info = Commit(text, author, label, changed);
                result = Unchanged(changed);
            }
            Changed?.Invoke(this, info, result.ChangedIds);
            return result;
        }

        private SpecApplyResult Unchanged(IReadOnlyList<string> changed)
        {
            SpecCheck check = Adapter.Check(Text);
            return new SpecApplyResult(true, Revision, check.Errors, check.Warnings, changed, null, check.Result);
        }

        private SpecRevision Commit(string text, string author, string label, List<string> changed)
        {
            Text = text;
            Revision++;
            IsDirty = true;
            foreach (string id in changed) _changedAt[id] = Revision;
            var info = new SpecRevision(Revision, author, label, DateTime.UtcNow);
            _history.Add((info, text));
            if (_history.Count > HistoryLimit) _history.RemoveAt(0);
            ScheduleRecovery();
            return info;
        }

        private SpecApplyResult Fail(string code, string path, string message, string id = null) =>
            new SpecApplyResult(false, Revision, new[] { new SpecIssue(path, message, id) },
                Array.Empty<string>(), Array.Empty<string>(), code);

        private void ScheduleRecovery()
        {
            if (RecoveryDirectory == null) return;
            _recoveryTimer ??= new Timer(_ => WriteRecovery());
            _recoveryTimer.Change(2000, Timeout.Infinite);
        }

        private string RecoveryPath => Path.Combine(RecoveryDirectory, DocId + "." + Kind + "recovery");

        public void WriteRecovery()
        {
            lock (_sync)
            {
                if (RecoveryDirectory == null || !IsDirty) return;
                try
                {
                    Directory.CreateDirectory(RecoveryDirectory);
                    File.WriteAllText(RecoveryPath, Text);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Editor.EditorBridge.Log("SpecDocument: could not write the recovery copy: " + ex.Message);
                }
            }
        }

        private void DeleteRecovery()
        {
            if (RecoveryDirectory == null) return;
            try { File.Delete(RecoveryPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        public void Dispose() => _recoveryTimer?.Dispose();

        ////////////////////////////////////////////////////////////////////////////////
        //  JSON
        ////////////////////////////////////////////////////////////////////////////////

        public static JsonObject Parse(string text) =>
            JsonNode.Parse(text, null, SpecReader.Options) as JsonObject ?? throw new JsonException("the root must be an object");

        /// <summary>Indented, with lists of numbers and small points kept on one line. Key order is preserved.</summary>
        public static string Write(JsonNode node)
        {
            var text = new StringBuilder();
            Write(text, node, 0);
            return text.ToString();
        }

        private static void Write(StringBuilder text, JsonNode node, int indent)
        {
            if (node is JsonObject obj && obj.Count > 0)
            {
                text.Append('{');
                bool first = true;
                foreach (var (key, value) in obj)
                {
                    if (!first) text.Append(',');
                    first = false;
                    text.Append('\n').Append(' ', indent + 2).Append(Quote(key)).Append(": ");
                    Write(text, value, indent + 2);
                }
                text.Append('\n').Append(' ', indent).Append('}');
            }
            else if (node is JsonArray array && array.Count > 0 && !IsFlat(array))
            {
                text.Append('[');
                for (int i = 0; i < array.Count; i++)
                {
                    if (i > 0) text.Append(',');
                    text.Append('\n').Append(' ', indent + 2);
                    Write(text, array[i], indent + 2);
                }
                text.Append('\n').Append(' ', indent).Append(']');
            }
            else if (node is JsonArray flat)
            {
                text.Append('[');
                for (int i = 0; i < flat.Count; i++)
                {
                    if (i > 0) text.Append(", ");
                    Write(text, flat[i], indent);
                }
                text.Append(']');
            }
            else if (node is JsonValue value && value.TryGetValue(out string s)) text.Append(Quote(s));
            else text.Append(node?.ToJsonString() ?? "null");
        }

        private static string Quote(string s) => JsonSerializer.Serialize(s, Relaxed);

        private static readonly JsonSerializerOptions Relaxed = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        private static bool IsFlat(JsonArray array) =>
            array.All(n => n is JsonValue || (n is JsonArray inner && inner.All(v => v is JsonValue)));

        public static string Str(JsonObject obj, string name) =>
            Field(obj, name) is JsonValue value && value.TryGetValue(out string text) ? text : null;

        /// <summary>A field by name, ignoring case.</summary>
        public static JsonNode Field(JsonObject obj, string name)
        {
            if (obj == null) return null;
            string key = Key(obj, name);
            return key == null ? null : obj[key];
        }

        public static string Key(JsonObject obj, string name) =>
            obj.Select(p => p.Key).FirstOrDefault(k => string.Equals(k, name, StringComparison.OrdinalIgnoreCase));

        /// <summary>Every item with its parent list and ancestors, depth first.</summary>
        public IEnumerable<(JsonObject item, JsonArray list, IReadOnlyList<JsonObject> parents)> Items(JsonObject root)
        {
            var stack = new List<(JsonObject, JsonArray, IReadOnlyList<JsonObject>)>();
            void Walk(JsonArray list, List<JsonObject> parents)
            {
                if (list == null) return;
                foreach (JsonNode node in list)
                {
                    if (node is not JsonObject item) continue;
                    stack.Add((item, list, parents.ToArray()));
                    if (Field(item, Adapter.ChildrenField) is JsonArray children)
                    {
                        parents.Add(item);
                        Walk(children, parents);
                        parents.RemoveAt(parents.Count - 1);
                    }
                }
            }
            Walk(Field(root, Adapter.ListField) as JsonArray, new List<JsonObject>());
            return stack;
        }

        // The IDs whose own content (not their children's) differs, added and removed ones included.
        private List<string> Difference(string before, string after)
        {
            Dictionary<string, string> Snapshot(string text)
            {
                var items = new Dictionary<string, string>(StringComparer.Ordinal);
                JsonObject root;
                try { root = Parse(text); }
                catch (JsonException) { return items; }
                foreach (var (item, _, parents) in Items(root))
                {
                    var own = (JsonObject)item.DeepClone();
                    string children = Key(own, Adapter.ChildrenField);
                    if (children != null) own.Remove(children);
                    string parent = parents.Count > 0 ? Str(parents[parents.Count - 1], Adapter.IdField) : "";
                    items[Str(item, Adapter.IdField) ?? ""] = parent + "|" + own.ToJsonString();
                }
                string list = Key(root, Adapter.ListField);
                if (list != null) root.Remove(list);
                foreach (var (id, item) in Adapter.ExtraItems(root).ToList())
                {
                    items[id] = item.ToJsonString();
                    (item.Parent as JsonArray)?.Remove(item);
                }
                items[DocumentItem] = root.ToJsonString();
                return items;
            }

            Dictionary<string, string> a = Snapshot(before), b = Snapshot(after);
            return a.Keys.Union(b.Keys)
                .Where(id => !a.TryGetValue(id, out string x) || !b.TryGetValue(id, out string y) || x != y)
                .ToList();
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  OPERATIONS
        ////////////////////////////////////////////////////////////////////////////////

        private sealed class OpException : Exception
        {
            public readonly string Field;
            public readonly string Id;

            public OpException(string message, string field = "", string id = null) : base(message)
            {
                Field = field.Length > 0 ? "." + field : "";
                Id = id;
            }
        }

        private sealed class Edit
        {
            private readonly SpecDocument _document;
            private readonly HashSet<string> _touched;
            private readonly SpecAdapter _adapter;
            public JsonObject Root;
            public string ReplacementText;
            public bool Replaced;

            public Edit(SpecDocument document, JsonObject root, HashSet<string> touched)
            {
                _document = document;
                _adapter = document.Adapter;
                Root = root;
                _touched = touched;
            }

            public void Run(JsonObject op)
            {
                if (op == null) throw new OpException("an operation is an object with \"op\"");
                string name = Str(op, "op");
                if (name != "replace" && ReplacementText != null)
                {
                    Root = Parse(ReplacementText);
                    ReplacementText = null;
                }
                switch (name)
                {
                    case "add": Add(op); break;
                    case "set": Set(op); break;
                    case "move": Move(op); break;
                    case "duplicate": Duplicate(op); break;
                    case "remove": Remove(op); break;
                    case "rename": Rename(op); break;
                    case "reparent": Reparent(op); break;
                    case "document": Document(op); break;
                    case "replace": Replace(op); break;
                    case "layer" when _adapter.LayerField != null: Layer(op); break;
                    default:
                        if (_adapter.TryRun(name, op, Root, _touched)) break;
                        throw new OpException("unknown op '" + name + "'" + SpecReader.DidYouMean(name, new[]
                                { "add", "set", "move", "duplicate", "remove", "rename", "reparent", "document", "replace", "layer" }
                            .Concat(_adapter.ExtraOps)), "op");
                }
            }

            private string IdOf(JsonObject item) => Str(item, _adapter.IdField);

            private (JsonObject item, JsonArray list, IReadOnlyList<JsonObject> parents) Find(string id, string field)
            {
                var all = _document.Items(Root).ToList();
                var found = all.FirstOrDefault(e => IdOf(e.item) == id);
                if (found.item == null)
                    throw new OpException("no item '" + id + "'" +
                        SpecReader.DidYouMean(id, all.Select(e => IdOf(e.item)).Where(i => i != null)), field, id);
                return found;
            }

            private List<string> Ids(JsonObject op)
            {
                var ids = new List<string>();
                if (Field(op, "ids") is JsonArray array)
                    foreach (JsonNode node in array) ids.Add((string)node);
                else if (Str(op, "id") is string one) ids.Add(one);
                if (ids.Count == 0 || ids.Any(string.IsNullOrEmpty)) throw new OpException("needs \"ids\": [\"...\"]", "ids");
                return ids;
            }

            private static double[] Offset(JsonObject op, bool required)
            {
                if (Field(op, "by") is not JsonArray by)
                {
                    if (required) throw new OpException("needs \"by\": [x, y, z]", "by");
                    return new double[3];
                }
                if (by.Count is < 2 or > 3) throw new OpException("must be [x, y, z]", "by");
                var result = new double[3];
                for (int i = 0; i < by.Count; i++) result[i] = Number(by[i], "by");
                return result;
            }

            private static double Number(JsonNode node, string field)
            {
                if (node is JsonValue value && value.GetValueKind() == JsonValueKind.Number) return value.GetValue<double>();
                throw new OpException("must be a number", field);
            }

            private JsonArray ListOf(JsonObject parent)
            {
                string name = parent == null ? _adapter.ListField : _adapter.ChildrenField;
                JsonObject owner = parent ?? Root;
                if (Field(owner, name) is JsonArray list) return list;
                var created = new JsonArray();
                owner[name] = created;
                return created;
            }

            private HashSet<string> AllIds() =>
                _document.Items(Root).Select(e => IdOf(e.item)).Where(i => i != null).ToHashSet(StringComparer.Ordinal);

            private static string Unused(string wanted, HashSet<string> taken)
            {
                if (!taken.Contains(wanted)) return wanted;
                // "box_2" continues the numbering of "box".
                int underscore = wanted.LastIndexOf('_');
                string stem = underscore > 0 && int.TryParse(wanted.AsSpan(underscore + 1), out _)
                    ? wanted.Substring(0, underscore) : wanted;
                for (int n = 2; ; n++)
                    if (!taken.Contains(stem + "_" + n)) return stem + "_" + n;
            }

            private void Add(JsonObject op)
            {
                if (Field(op, "item") is not JsonObject source) throw new OpException("needs \"item\": {...}", "item");
                var item = (JsonObject)source.DeepClone();
                HashSet<string> taken = AllIds();
                if (string.IsNullOrEmpty(IdOf(item)))
                {
                    string type = Str(item, _adapter.TypeField) ?? "group";
                    string id = type;
                    for (int n = 1; taken.Contains(id = type + "_" + n); n++) { }
                    var named = new JsonObject { [_adapter.IdField] = id };
                    foreach (var (key, value) in item)
                        if (!string.Equals(key, _adapter.IdField, StringComparison.OrdinalIgnoreCase))
                            named[key] = value?.DeepClone();
                    item = named;
                }
                else if (taken.Contains(IdOf(item)))
                    throw new OpException("'" + IdOf(item) + "' already exists", "item." + _adapter.IdField, IdOf(item));

                string parentId = Str(op, "parent");
                JsonObject parent = parentId == null ? null : Find(parentId, "parent").item;
                JsonArray list = ListOf(parent);
                string after = Str(op, "after");
                int at = list.Count;
                if (after != null)
                {
                    var sibling = Find(after, "after");
                    list = sibling.list;
                    at = list.IndexOf(sibling.item) + 1;
                }
                list.Insert(at, item);
                _touched.Add(IdOf(item));
            }

            private void Set(JsonObject op)
            {
                string id = Str(op, "id") ?? throw new OpException("needs \"id\"", "id");
                if (Field(op, "fields") is not JsonObject fields) throw new OpException("needs \"fields\": {...}", "fields");
                JsonObject item = Find(id, "id").item;
                if (!(Field(fields, "locked") is JsonValue unlock && unlock.TryGetValue(out bool locked) && !locked))
                    Unlocked(item);
                Merge(item, fields, _adapter.IdField);
                _touched.Add(id);
            }

            private static void Merge(JsonObject into, JsonObject fields, string idField)
            {
                foreach (var (key, value) in fields)
                {
                    if (idField != null && string.Equals(key, idField, StringComparison.OrdinalIgnoreCase))
                        throw new OpException("use rename to change the " + idField, "fields." + key);
                    string existing = Key(into, key);
                    if (value == null)
                    {
                        if (existing != null) into.Remove(existing);
                    }
                    else into[existing ?? key] = value.DeepClone();
                }
            }

            private void Move(JsonObject op)
            {
                List<string> ids = Ids(op);
                double rotateZ = Field(op, "rotateZ") is JsonNode angle ? Number(angle, "rotateZ") : 0;
                double[] by = Offset(op, rotateZ == 0);
                var items = ids.Select(id => Find(id, "ids").item).ToList();
                items.ForEach(Unlocked);
                var centre = new double[3];
                foreach (JsonObject item in items)
                {
                    double[] p = _adapter.Position(item);
                    for (int i = 0; i < 3; i++) centre[i] += p[i] / items.Count;
                }
                foreach (JsonObject item in items)
                {
                    _adapter.Move(item, by, rotateZ, centre);
                    _touched.Add(IdOf(item));
                }
            }

            private void Duplicate(JsonObject op)
            {
                List<string> ids = Ids(op);
                double[] by = Offset(op, false);
                int count = Field(op, "count") is JsonNode n ? (int)Number(n, "count") : 1;
                if (count is < 1 or > 100) throw new OpException("must be from 1 to 100", "count");

                HashSet<string> taken = AllIds();
                foreach (string id in ids)
                {
                    var source = Find(id, "ids");
                    int at = source.list.IndexOf(source.item);
                    for (int c = 1; c <= count; c++)
                    {
                        var copy = (JsonObject)source.item.DeepClone();
                        var renamed = new Dictionary<string, string>();
                        var inside = new List<JsonObject> { copy };
                        for (int i = 0; i < inside.Count; i++)
                        {
                            if (Field(inside[i], _adapter.ChildrenField) is JsonArray children)
                                inside.AddRange(children.OfType<JsonObject>());
                            string old = IdOf(inside[i]);
                            if (old == null) continue;
                            string fresh = Unused(old, taken);
                            taken.Add(fresh);
                            renamed[old] = fresh;
                            inside[i][Key(inside[i], _adapter.IdField)] = fresh;
                            _touched.Add(fresh);
                        }
                        foreach (JsonObject item in inside)
                            foreach (var (from, to) in renamed)
                                _adapter.RenameReference(item, from, to);
                        var offset = new[] { by[0] * c, by[1] * c, by[2] * c };
                        _adapter.Move(copy, offset, 0, _adapter.Position(copy));
                        source.list.Insert(at + c, copy);
                    }
                }
            }

            private void Remove(JsonObject op)
            {
                List<string> ids = Ids(op);
                bool cascade = Field(op, "cascade") is JsonValue v && v.TryGetValue(out bool flag) && flag;
                var removing = new HashSet<string>(StringComparer.Ordinal);
                void Include(JsonObject item)
                {
                    if (IdOf(item) is string id) removing.Add(id);
                    if (Field(item, _adapter.ChildrenField) is JsonArray children)
                        foreach (JsonObject child in children.OfType<JsonObject>()) Include(child);
                }
                foreach (string id in ids) Include(Find(id, "ids").item);
                foreach (var entry in _document.Items(Root).Where(e => removing.Contains(IdOf(e.item)))) Unlocked(entry.item);

                while (true)
                {
                    var dependents = _document.Items(Root)
                        .Where(e => !removing.Contains(IdOf(e.item)) && _adapter.References(e.item).Any(removing.Contains))
                        .Select(e => e.item).ToList();
                    if (dependents.Count == 0) break;
                    if (!cascade)
                        throw new OpException(string.Join(", ", dependents.Select(IdOf)) +
                            " are placed against what you remove; remove them too or send cascade: true", "ids");
                    foreach (JsonObject item in dependents) Include(item);
                }

                foreach (var entry in _document.Items(Root).Where(e => removing.Contains(IdOf(e.item))).ToList())
                {
                    entry.list.Remove(entry.item);
                    _touched.Add(IdOf(entry.item));
                }
            }

            private void Rename(JsonObject op)
            {
                string id = Str(op, "id") ?? throw new OpException("needs \"id\"", "id");
                string to = Str(op, "to");
                if (string.IsNullOrWhiteSpace(to)) throw new OpException("needs \"to\"", "to");
                JsonObject item = Find(id, "id").item;
                if (to == id) return;
                Unlocked(item);
                if (AllIds().Contains(to)) throw new OpException("'" + to + "' already exists", "to", to);
                item[Key(item, _adapter.IdField)] = to;
                _touched.Add(id);
                _touched.Add(to);
                foreach (var entry in _document.Items(Root))
                    if (_adapter.References(entry.item).Contains(id))
                    {
                        _adapter.RenameReference(entry.item, id, to);
                        _touched.Add(IdOf(entry.item));
                    }
            }

            private void Reparent(JsonObject op)
            {
                List<string> ids = Ids(op);
                string parentId = Str(op, "parent");
                object checkResult = _adapter.Check(Write(Root)).Result;
                foreach (string id in ids)
                {
                    var source = Find(id, "ids");
                    Unlocked(source.item);
                    var parents = new List<JsonObject>();
                    JsonObject parent = null;
                    if (parentId != null)
                    {
                        var target = Find(parentId, "parent");
                        parent = target.item;
                        parents.AddRange(target.parents);
                        parents.Add(parent);
                        if (parents.Contains(source.item)) throw new OpException("cannot move an item into itself", "parent", id);
                    }
                    _adapter.Reparent(source.item, source.parents, parents, checkResult);
                    source.list.Remove(source.item);
                    ListOf(parent).Add(source.item);
                    _touched.Add(id);
                }
            }

            // One paint layer of an item ("target": its name) or of a material ("material:<name>").
            private void Layer(JsonObject op)
            {
                string target = Str(op, "target") ?? throw new OpException("needs \"target\": a part name or material:<name>", "target");
                JsonObject owner;
                string touched;
                if (target.StartsWith("material:", StringComparison.Ordinal))
                {
                    string name = target.Substring("material:".Length);
                    var materials = Field(Root, "materials") as JsonObject;
                    owner = Field(materials, name) as JsonObject ?? throw new OpException("no material '" + name + "'" +
                        SpecReader.DidYouMean(name, materials?.Select(p => p.Key)), "target");
                    touched = DocumentItem;
                }
                else
                {
                    owner = Find(target, "target").item;
                    Unlocked(owner);
                    touched = target;
                }

                string field = _adapter.LayerField;
                if (Field(owner, field) is not JsonArray list) owner[field] = list = new JsonArray();
                var layers = list.OfType<JsonObject>().ToList();
                string action = Str(op, "action") ?? "";
                string id = Str(op, "id");

                JsonObject Existing()
                {
                    if (string.IsNullOrEmpty(id)) throw new OpException("needs \"id\"", "id");
                    return layers.FirstOrDefault(l => Str(l, "id") == id) ?? throw new OpException("'" + target +
                        "' has no layer '" + id + "'" + SpecReader.DidYouMean(id, layers.Select(l => Str(l, "id"))), "id");
                }
                int Index(int fallback, int last) =>
                    Field(op, "index") is JsonNode node ? Math.Clamp((int)Number(node, "index"), 0, last) : fallback;

                switch (action)
                {
                    case "add":
                    {
                        if (Field(op, "fields") is not JsonObject fields) throw new OpException("needs \"fields\": {...}", "fields");
                        string wanted = id ?? Str(fields, "id") ?? Str(fields, "kind") ?? "layer";
                        string fresh = Unused(wanted, layers.Select(l => Str(l, "id")).Where(i => i != null).ToHashSet(StringComparer.Ordinal));
                        var layer = new JsonObject { ["id"] = fresh };
                        foreach (var (key, value) in fields)
                            if (!string.Equals(key, "id", StringComparison.OrdinalIgnoreCase)) layer[key] = value?.DeepClone();
                        list.Insert(Index(list.Count, list.Count), layer);
                        break;
                    }
                    case "set":
                    {
                        if (Field(op, "fields") is not JsonObject fields) throw new OpException("needs \"fields\": {...}", "fields");
                        Merge(Existing(), fields, null);
                        break;
                    }
                    case "remove":
                        list.Remove(Existing());
                        break;
                    case "move":
                    {
                        JsonObject layer = Existing();
                        if (Field(op, "index") == null) throw new OpException("needs \"index\"", "index");
                        list.Remove(layer);
                        list.Insert(Index(list.Count, list.Count), layer);
                        break;
                    }
                    default:
                        throw new OpException("\"action\" is add, set, remove or move" +
                            SpecReader.DidYouMean(action, new[] { "add", "set", "remove", "move" }), "action");
                }
                if (list.Count == 0) owner.Remove(Key(owner, field));
                _touched.Add(touched);
            }

            private void Unlocked(JsonObject item)
            {
                if (_adapter.IsLocked(item))
                    throw new OpException("'" + IdOf(item) + "' is locked; set \"locked\": false first", "id", IdOf(item));
            }

            private void Document(JsonObject op)
            {
                if (Field(op, "fields") is not JsonObject fields) throw new OpException("needs \"fields\": {...}", "fields");
                if (Key(fields, _adapter.ListField) != null)
                    throw new OpException("edit " + _adapter.ListField + " with add, set and remove", "fields." + _adapter.ListField);
                Merge(Root, fields, null);
                _touched.Add(DocumentItem);
            }

            private void Replace(JsonObject op)
            {
                Replaced = true;
                _touched.Add(DocumentItem);
                JsonNode spec = Field(op, "spec");
                if (spec is JsonObject obj)
                {
                    Root = (JsonObject)obj.DeepClone();
                    ReplacementText = null;
                }
                // Text keeps the author's comments and layout (the JSON pane).
                else if (spec is JsonValue value && value.TryGetValue(out string text)) ReplacementText = text;
                else throw new OpException("needs \"spec\": {...} or its text", "spec");
            }
        }
    }
}
