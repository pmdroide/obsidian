using System.Text.Json.Nodes;

namespace Engine.Recources.SpecDocuments
{
    public sealed record SpecCheck(IReadOnlyList<SpecIssue> Errors, IReadOnlyList<string> Warnings, object Result = null);

    /// <summary>
    /// What a <see cref="SpecDocument"/> needs to know about a format: where the items are, what names them, how
    /// they refer to each other and how to check the whole document. The document knows nothing else.
    /// </summary>
    public abstract class SpecAdapter
    {
        public abstract string Kind { get; }
        public abstract string ListField { get; }
        public abstract string IdField { get; }
        public virtual string ChildrenField => "children";
        /// <summary>The field that says what an item is, used to name new items ("box_3").</summary>
        public abstract string TypeField { get; }

        /// <summary>The list field the "layer" operation edits on items and materials, or null when there is none.</summary>
        public virtual string LayerField => null;

        /// <summary>Errors block an edit, warnings do not.</summary>
        public abstract SpecCheck Check(string json);

        /// <summary>Operations of this format beyond the common ones.</summary>
        public virtual IEnumerable<string> ExtraOps => Array.Empty<string>();

        /// <summary>Runs one of the <see cref="ExtraOps"/> on <paramref name="root"/>; false when it is not one.
        /// Adds the IDs it changes to <paramref name="touched"/>; throws <see cref="ArgumentException"/>.</summary>
        public virtual bool TryRun(string op, JsonObject fields, JsonObject root, ISet<string> touched) => false;

        /// <summary>Things outside the list that are tracked on their own for conflicts.</summary>
        public virtual IEnumerable<(string id, JsonObject item)> ExtraItems(JsonObject root) =>
            Array.Empty<(string, JsonObject)>();

        /// <summary>The IDs of other items this one is placed against.</summary>
        public abstract IEnumerable<string> References(JsonObject item);

        /// <summary>A locked item cannot be changed until an operation sets "locked" to false.</summary>
        public virtual bool IsLocked(JsonObject item) => false;

        public abstract void RenameReference(JsonObject item, string from, string to);

        /// <summary>Moves one item by an offset, turning it by <paramref name="rotateZ"/> degrees about <paramref name="centre"/>.</summary>
        public abstract void Move(JsonObject item, double[] by, double rotateZ, double[] centre);

        /// <summary>The point an item turns around when several are moved together.</summary>
        public abstract double[] Position(JsonObject item);

        /// <summary>Rewrites an item's own placement so it stays put under a new parent.</summary>
        public abstract void Reparent(JsonObject item, IReadOnlyList<JsonObject> oldParents,
            IReadOnlyList<JsonObject> newParents, object checkResult);
    }
}
