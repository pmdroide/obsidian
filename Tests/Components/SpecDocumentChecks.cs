using System.Text.Json.Nodes;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;

/// <summary>Checks for the shared document: operations, revisions, conflicts and undo.</summary>
internal static class SpecDocumentChecks
{
    private const string Start =
        "{ \"name\": \"t\", \"parts\": [" +
        " { \"name\": \"base\", \"shape\": \"box\", \"size\": [1, 1, 1] }," +
        " { \"name\": \"hat\", \"shape\": \"box\", \"size\": [0.5, 0.5, 0.5], \"on\": \"base.top\" } ] }";

    public static void Run()
    {
        using var document = new SpecDocument(ModelSpecAdapter.Instance, Start);

        SpecApplyResult result = Apply(document, 1, "{\"op\":\"add\",\"item\":{\"shape\":\"sphere\",\"radius\":0.2,\"position\":[0.6,0,0]}}");
        Check(result.Ok && document.Revision == 2 && Text(document).Contains("\"sphere_1\""), "add names the new part");

        string before = Text(document);
        result = Apply(document, 2, "{\"op\":\"set\",\"id\":\"base\",\"fields\":{\"size\":[2,2,2]}}",
            "{\"op\":\"set\",\"id\":\"hat\",\"fields\":{\"size\":[1,-1,1]}}");
        Check(!result.Ok && result.Errors[0].Path == "parts[1].size[1]" && Text(document) == before && document.Revision == 2,
            "a failing batch changes nothing and names the field");
        result = Apply(document, 2, "{\"op\":\"set\",\"id\":\"bas\",\"fields\":{}}");
        Check(!result.Ok && result.Errors[0].Message.Contains("did you mean 'base'"), "an unknown ID suggests one");

        result = Apply(document, 2, "{\"op\":\"set\",\"id\":\"base\",\"fields\":{\"size\":[2,2,2]}}");
        string bigger = Text(document);
        Check(result.Ok && result.ChangedIds.SequenceEqual(new[] { "base" }), "set reports what changed");
        Check(document.Undo("me").Ok && Text(document) == before && document.Revision == 4, "undo is a new revision");
        Check(document.Redo("me").Ok && Text(document) == bigger && document.Revision == 5, "redo gives identical text");

        // Two writers from the same revision.
        result = Apply(document, 5, "{\"op\":\"set\",\"id\":\"sphere_1\",\"fields\":{\"radius\":0.3}}");
        Check(result.Ok && Apply(document, 5, "{\"op\":\"move\",\"ids\":[\"hat\"],\"by\":[0.1,0,0]}").Ok,
            "an old revision is fine for another item");
        result = Apply(document, 5, "{\"op\":\"set\",\"id\":\"hat\",\"fields\":{\"shape\":\"sphere\"}}");
        Check(!result.Ok && result.Code == SpecDocument.RevisionConflict && result.ChangedIds.Contains("hat"),
            "the same item is a conflict");

        result = Apply(document, document.Revision, "{\"op\":\"rename\",\"id\":\"base\",\"to\":\"body\"}");
        Check(result.Ok && Text(document).Contains("\"body.top\""), "rename updates 'on'");

        result = Apply(document, document.Revision, "{\"op\":\"remove\",\"ids\":[\"body\"]}");
        Check(!result.Ok && result.Errors[0].Message.Contains("hat"), "removing a support names what rests on it");

        result = Apply(document, document.Revision, "{\"op\":\"duplicate\",\"ids\":[\"sphere_1\"],\"by\":[0,0.6,0],\"count\":2}");
        Check(result.Ok && Text(document).Contains("\"sphere_2\"") && Text(document).Contains("\"sphere_3\""), "duplicate makes new IDs");

        result = Apply(document, document.Revision, "{\"op\":\"add\",\"item\":{\"name\":\"group\",\"position\":[0,0,1],\"children\":[]}}",
            "{\"op\":\"reparent\",\"ids\":[\"sphere_1\"],\"parent\":\"group\"}");
        Check(result.Ok, "reparent: " + string.Join("; ", result.Errors));
        var build = (ModelBuildResult)result.Check;
        var moved = build.Meshes.First(m => m.Part == "sphere_1").Bounds();
        var still = build.Meshes.First(m => m.Part == "sphere_2").Bounds();
        Check(Math.Abs(moved.Min.Z - still.Min.Z) < 1e-3f, "reparent keeps the world position");

        result = Apply(document, document.Revision, "{\"op\":\"document\",\"fields\":{\"name\":\"renamed\"}}");
        Check(result.Ok && Text(document).Contains("\"renamed\""), "document sets top-level fields");
        result = Apply(document, document.Revision, "{\"op\":\"remove\",\"ids\":[\"body\"],\"cascade\":true}");
        Check(result.Ok && !Text(document).Contains("\"hat\""), "cascade removes what rested on it");

        result = document.Apply(document.Revision, (JsonArray)JsonNode.Parse("[{\"op\":\"replace\",\"spec\":\"{ \\\"parts\\\": [ \"}]")!, "me", "typing");
        Check(!result.Ok, "text that does not parse never replaces the document");
        result = Apply(document, document.Revision, "{\"op\":\"replace\",\"spec\":{\"parts\":[]}}");
        Check(result.Ok, "replace swaps the whole document");
        Check(document.RestoreRevision(1, "me").Ok && Text(document) == Start, "history can go back to a revision");
    }

    private static SpecApplyResult Apply(SpecDocument document, int revision, params string[] ops) =>
        document.Apply(revision, new JsonArray(ops.Select(o => JsonNode.Parse(o)).ToArray()), "test", "test");

    private static string Text(SpecDocument document) => document.Text;

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("SpecDocument check failed: " + what);
    }
}
