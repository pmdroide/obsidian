using System.Text.Json.Nodes;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

/// <summary>Checks for the model generator (Docs/Research/ModelGen/PLAN.md, phases 1 and 2).</summary>
internal static partial class ModelGenChecks
{
    public static void Run()
    {
        RunParser();
        RunShapes();
        RunPoints();
        RunBuilder();
        RunObj();
        RunSamples();
    }

    private static void RunParser()
    {
        ModelSpec spec = ModelSpecParser.Parse(
            "{ // comment\n \"Name\": \"A Thing\", \"params\": { \"s\": 2, \"half\": \"=s/2\" }," +
            " \"parts\": [ { \"name\": \"a\", \"shape\": \"box\", \"size\": [\"=half\", \"=max(s,3)\", 1], }, ], }",
            out SpecReader reader);
        Check(reader.Errors.Count == 0 && spec.Key == "a_thing" && spec.Parts[0].Size == new Vector3(1, 3, 1),
            "a spec with comments, trailing commas and formulas parses");

        ModelSpecParser.Parse("{ \"parts\": [ { \"name\": \"a\", \"shape\": \"box\" }," +
            " { \"name\": \"b\", \"shape\": \"box\", \"size\": [1, -2, 1], \"colour\": 1 } ] }", out reader);
        Check(reader.Errors.Count == 1 && reader.Errors[0].Path == "parts[1].size[1]" && reader.Errors[0].Id == "b" &&
              reader.Warnings.Any(w => w.Path == "parts[1].colour"),
            "a bad size is reported at its path, an unknown field is a warning");

        ModelSpec lenient = ModelSpecParser.Parse("{ \"parts\": [ { \"name\": \"barrel\", \"shape\": \"box\", \"size\": [1, 1, 0.2]," +
            " \"bevel\": 0.5, \"bones\": [\"hand\"] } ] }", out reader);
        Check(reader.Errors.Count == 0 && reader.Warnings.Count == 2 && MathF.Abs(lenient.Parts[0].Bevel - 0.098f) < 1e-4f &&
              reader.Warnings.All(w => w.ToString().StartsWith("part 'barrel' (parts[0].")),
            "a large bevel is cut and bones without a rig are ignored, each with a warning naming the part: " +
            string.Join("; ", reader.Warnings));

        ModelSpecParser.Parse("{ \"parts\": [ { \"name\": \"a\", \"shape\": \"cilinder\" } ] }", out reader);
        Check(reader.Errors.Any(e => e.Message.Contains("did you mean 'cylinder'")), "an unknown shape suggests the closest one");

        ModelSpecParser.Parse("{ \"params\": { \"a\": \"=b\", \"b\": \"=a\" } }", out reader);
        Check(reader.Errors.Any(e => e.Path == "params.a" && e.Message.Contains("cycle")), "a param cycle is an error");
        ModelSpecParser.Parse("{ \"params\": { \"a\": \"=1/(2-2)\" } }", out reader);
        Check(reader.Errors.Any(e => e.Message.Contains("division by zero")), "division by zero is an error");
    }

    private static ModelBuildResult Build(string parts, string extra = "")
    {
        return ModelBuilder.Build("{ \"pivot\": \"origin\"" + extra + ", \"parts\": [" + parts + "] }");
    }

    private static GenMesh One(string part)
    {
        ModelBuildResult result = Build(part);
        Check(result.Ok, "builds: " + part + " " + string.Join("; ", result.Errors));
        return result.Meshes[0];
    }

    private static void Solid(string part, int triangles, Vector3 size, bool convex = true)
    {
        GenMesh mesh = One(part);
        BoundingBox box = mesh.Bounds();
        Check(mesh.TriangleCount == triangles, part + " has " + mesh.TriangleCount + " triangles, expected " + triangles);
        Check(mesh.OpenEdges() == 0, part + " is watertight (" + mesh.OpenEdges() + " open edges)");
        Check(Near(box.Max - box.Min, size, 1e-3f), part + " is " + (box.Max - box.Min) + ", expected " + size);
        Check(mesh.Normals.All(n => Math.Abs(n.Length() - 1) < 1e-3f), part + " has unit normals");
        Check(Volume(mesh) > 0, part + " faces outwards (positive volume)");
        if (!convex) return;
        Vector3 centre = (box.Min + box.Max) / 2;
        for (int t = 0; t < mesh.Indices.Length; t += 3)
        {
            Vector3 a = mesh.Positions[mesh.Indices[t]], b = mesh.Positions[mesh.Indices[t + 1]], c = mesh.Positions[mesh.Indices[t + 2]];
            Check(Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3 - centre) > 0, part + " has no inside-out triangle");
        }
    }

    private static float Volume(GenMesh mesh)
    {
        float volume = 0;
        for (int t = 0; t < mesh.Indices.Length; t += 3)
            volume += Vector3.Dot(mesh.Positions[mesh.Indices[t]],
                Vector3.Cross(mesh.Positions[mesh.Indices[t + 1]], mesh.Positions[mesh.Indices[t + 2]]));
        return volume / 6;
    }

    private static bool Near(Vector3 a, Vector3 b, float tolerance) =>
        Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance && Math.Abs(a.Z - b.Z) <= tolerance;

    private static void RunShapes()
    {
        Solid("{\"name\":\"p\",\"shape\":\"box\",\"size\":[1,2,3]}", 12, new Vector3(1, 2, 3));
        Solid("{\"name\":\"p\",\"shape\":\"box\",\"size\":[1,2,3],\"bevel\":0.05}", 44, new Vector3(1, 2, 3));
        Solid("{\"name\":\"p\",\"shape\":\"cylinder\",\"radius\":0.5,\"height\":2,\"segments\":16}", 60, new Vector3(1, 1, 2));
        Solid("{\"name\":\"p\",\"shape\":\"cone\",\"radius\":0.5,\"height\":1,\"segments\":16}", 30, new Vector3(1, 1, 1));
        Solid("{\"name\":\"p\",\"shape\":\"sphere\",\"radius\":0.5,\"segments\":16,\"rings\":8}", 224, new Vector3(1, 1, 1));
        Solid("{\"name\":\"p\",\"shape\":\"capsule\",\"radius\":0.25,\"height\":1,\"segments\":16,\"rings\":8}", 256, new Vector3(0.5f, 0.5f, 1));
        Solid("{\"name\":\"p\",\"shape\":\"capsule\",\"radius\":0.5,\"height\":1,\"segments\":16,\"rings\":8}", 224, new Vector3(1, 1, 1));
        Solid("{\"name\":\"p\",\"shape\":\"torus\",\"radius\":0.5,\"tube\":0.1,\"segments\":16,\"sides\":8}", 256, new Vector3(1.2f, 1.2f, 0.2f), false);
        Solid("{\"name\":\"p\",\"shape\":\"lathe\",\"segments\":16,\"profile\":[[0,0],[0.5,0],[0.5,1],[0,1]]}", 64, new Vector3(1, 1, 1));
        // The same profile written from the top down still faces outwards.
        Solid("{\"name\":\"p\",\"shape\":\"lathe\",\"segments\":16,\"profile\":[[0,1],[0.5,1],[0.5,0],[0,0]]}", 64, new Vector3(1, 1, 1));
        Solid("{\"name\":\"p\",\"shape\":\"lathe\",\"segments\":16,\"angle\":180,\"profile\":[[0,0],[0.5,0],[0.5,1],[0,1]]}", 36, new Vector3(1, 0.5f, 1), false);
        Solid("{\"name\":\"p\",\"shape\":\"extrude\",\"depth\":0.5,\"outline\":[[0,0],[2,0],[2,1],[1,1],[1,2],[0,2]]}", 20, new Vector3(2, 2, 0.5f), false);
        Solid("{\"name\":\"p\",\"shape\":\"extrude\",\"depth\":0.2,\"outline\":[[0,0],[1,0],[1,1],[0,1]]," +
              "\"holes\":[[[0.2,0.2],[0.8,0.2],[0.8,0.8],[0.2,0.8]]]}", 32, new Vector3(1, 1, 0.2f), false);
        Solid("{\"name\":\"p\",\"shape\":\"sweep\",\"profile\":[[-0.1,-0.1],[0.1,-0.1],[0.1,0.1],[-0.1,0.1]]," +
              "\"path\":[[0,0,0],[0,0,1],[1,0,1]]}", 20, new Vector3(1.1f, 0.2f, 1.1f), false);
        Solid("{\"name\":\"p\",\"shape\":\"sweep\",\"closedPath\":true,\"profile\":[[-0.1,-0.1],[0.1,-0.1],[0.1,0.1],[-0.1,0.1]]," +
              "\"path\":[[-1,-1,0],[1,-1,0],[1,1,0],[-1,1,0]]}", 32, new Vector3(2.2f, 2.2f, 0.2f), false);
        Solid("{\"name\":\"p\",\"shape\":\"mesh\",\"vertices\":[[0,0,0],[1,0,0],[0,1,0],[0,0,1]]," +
              "\"faces\":[[0,2,1],[0,1,3],[0,3,2],[1,2,3]]}", 4, new Vector3(1, 1, 1), false);
        Check(One("{\"name\":\"p\",\"shape\":\"plane\",\"size\":[2,1]}").Normals.All(n => n == Vector3.UnitZ), "a plane faces up");

        GenMesh cylinder = One("{\"name\":\"p\",\"shape\":\"cylinder\",\"radius\":0.5,\"height\":1,\"segments\":32}");
        Check(cylinder.Positions.Where((p, i) => Math.Abs(cylinder.Normals[i].Z) < 0.5f)
                  .All(p => Math.Abs(new Vector2(p.X, p.Y).Length() - 0.5f) < 1e-4f) &&
              cylinder.Normals.All(n => Math.Abs(n.Z) < 1e-3f || Math.Abs(Math.Abs(n.Z) - 1) < 1e-3f),
            "cylinder sides are smooth and the cap edge is hard");
    }

    private static void RunBuilder()
    {
        const string cube = "\"shape\":\"box\",\"size\":[1,1,1]";

        ModelBuildResult result = Build("{\"name\":\"a\",\"shape\":\"box\",\"size\":[1,1,1],\"position\":[2,0,0],\"mirror\":[\"x\",\"y\"]}");
        Check(result.Meshes.Count == 4 && result.Meshes.All(m => Volume(m) > 0), "mirrored copies still face outwards");
        Check(result.Meshes.Select(m => m.Part).SequenceEqual(new[] { "a", "a_1", "a_2", "a_3" }), "copies are numbered");
        Check(result.Warnings.Any(w => w.Contains("overlaps")), "a copy in the same place is warned about");

        result = Build("{\"name\":\"a\"," + cube + ",\"array\":{\"count\":4,\"offset\":[1,0,0]}}");
        Check(result.TriangleCount == 48 && result.Warnings.Count == 0, "an array of 4 has 4x the triangles and no warnings");

        result = ModelBuilder.Build("{\"parts\":[{\"name\":\"a\"," + cube + ",\"position\":[3,4,5]}]}");
        Check(Near(result.Bounds().Min, new Vector3(-0.5f, -0.5f, 0), 1e-4f), "pivot base puts the bottom centre on the origin");

        foreach (string face in ModelSpecParser.Faces.Where(f => f != "center"))
        {
            result = ModelBuilder.Build("{\"parts\":[{\"name\":\"a\"," + cube + "},{\"name\":\"b\",\"shape\":\"box\",\"size\":[0.5,0.5,0.5],\"on\":\"a." + face + "\"}]}");
            Check(result.Ok && result.Warnings.Count == 0 && result.OpenEdges == 0, "on a." + face + " touches");
        }
        result = Build("{\"name\":\"b\",\"shape\":\"box\",\"size\":[0.5,0.5,0.5],\"on\":\"a.top\"},{\"name\":\"a\"," + cube + "}");
        Check(result.Ok && Math.Abs(result.Meshes[0].Bounds().Min.Z - 0.5f) < 1e-4f, "on works in any order");
        result = Build("{\"name\":\"a\"," + cube + "},{\"name\":\"b\"," + cube + ",\"on\":\"a.top\",\"position\":[0,0,0.03]}");
        Check(result.Warnings.Any(w => w.Contains("'b' floats 3 cm") || w.Contains("'a' floats 3 cm")), "a part lifted 3 cm floats");
        result = Build("{\"name\":\"a\"," + cube + ",\"on\":\"b.top\"},{\"name\":\"b\"," + cube + ",\"on\":\"a.top\"}");
        Check(result.Errors.Any(e => e.Message.Contains("circle")), "parts placed on each other are an error");
        result = Build("{\"name\":\"a\"," + cube + ",\"rotation\":[0,0,45]},{\"name\":\"b\"," + cube + ",\"on\":\"a.top\"}");
        Check(!result.Ok, "on against a part turned 45 degrees is an error");

        result = Build("{\"name\":\"g\",\"position\":[0,0,1],\"rotation\":[0,0,90],\"children\":[{\"name\":\"c\"," + cube + ",\"position\":[2,0,0]}]}");
        Check(Near((result.Bounds().Min + result.Bounds().Max) / 2, new Vector3(0, 2, 1), 1e-4f), "a group moves and turns its children");

        result = Build("{\"name\":\"a\"," + cube + ",\"radialArray\":{\"count\":4},\"position\":[3,0,0]}");
        Check(Near(result.Bounds().Min, new Vector3(-3.5f, -3.5f, -0.5f), 1e-3f), "a radial array goes round the axis");
    }

    private static void RunObj()
    {
        ModelBuildResult result = ModelBuilder.Build(File.ReadAllText(SamplePath("crate")));
        string folder = Path.Combine(Path.GetTempPath(), "modelgen-" + Guid.NewGuid().ToString("N"));
        try
        {
            string[] lines = File.ReadAllLines(ObjWriter.Write(result, folder, "crate"));
            Check(lines.Count(l => l.StartsWith("v ")) == result.VertexCount &&
                  lines.Count(l => l.StartsWith("vn ")) == result.VertexCount &&
                  lines.Count(l => l.StartsWith("f ")) == result.TriangleCount &&
                  lines.Count(l => l.StartsWith("o ")) == result.Meshes.Count, "the OBJ holds what was built");
            Check(File.ReadAllText(Path.Combine(folder, "crate.mtl")).Contains("newmtl wood"), "the MTL lists the materials");
        }
        finally { try { Directory.Delete(folder, true); } catch { /* temp folder */ } }
    }

    public static string SamplePath(string name) =>
        Path.Combine(AssetImporter.LocateEngineContentRoot(), "ModelSpecs", name + ".omodel");

    private static void RunSamples()
    {
        foreach (string name in new[] { "crate", "table", "barrel", "lamp_post", "stairs", "window_frame", "figure" })
        {
            ModelBuildResult result = ModelBuilder.Build(File.ReadAllText(SamplePath(name)));
            Check(result.Ok && result.Warnings.Count == 0 && result.TriangleCount > 0, "sample " + name + " is clean: " +
                string.Join("; ", result.Errors.Select(e => e.ToString()).Concat(result.Warnings)));
        }
    }

    // Removing points by the 3D dots: a mesh stays closed and a lathe keeps its creases on the same points.
    private static void RunPoints()
    {
        JsonObject Edit(string json, int index, out ModelBuildResult result)
        {
            var document = (JsonObject)JsonNode.Parse(json);
            var part = (JsonObject)document["parts"][0];
            var spec = ModelBuilder.Build(json).Places["p"].Part;
            var fields = PartPoints.Remove(part, spec, PartPoints.Of(spec)[0], index);
            foreach (var (key, value) in fields) part[key] = value.DeepClone();
            result = ModelBuilder.Build(document.ToJsonString());
            return part;
        }

        Edit("{\"parts\":[{\"name\":\"p\",\"shape\":\"mesh\",\"vertices\":" +
             "[[0,0,0],[1,0,0],[1,1,0],[0,1,0],[0,0,1],[1,0,1],[1,1,1],[0,1,1]],\"faces\":" +
             "[[0,3,2,1],[4,5,6,7],[0,1,5,4],[1,2,6,5],[2,3,7,6],[3,0,4,7]]}]}", 6, out var cube);
        Check(cube.Ok && cube.OpenEdges == 0 && cube.Places["p"].Part.Vertices.Count == 7,
            "removing a mesh corner leaves the mesh closed: " + cube.OpenEdges);
        var lathe = Edit("{\"parts\":[{\"name\":\"p\",\"shape\":\"lathe\",\"profile\":" +
            "[[0,0],[0.2,0],[0.3,0.2],[0.2,0.4],[0,0.4]],\"hardPoints\":[1,3]}]}", 2, out var turned);
        Check(turned.Ok && lathe["hardPoints"].ToJsonString() == "[1,2]", "creases follow their points: " + lathe["hardPoints"]);

        // Every fixed shape converts to a closed mesh of the same size.
        foreach (string shape in new[]
        {
            "\"box\",\"size\":[1,2,3]", "\"box\",\"size\":[1,1,1],\"bevel\":0.1", "\"cylinder\",\"radius\":0.5,\"height\":1",
            "\"cone\",\"radius\":0.5,\"height\":1", "\"sphere\",\"radius\":0.5", "\"capsule\",\"radius\":0.2,\"height\":1",
            "\"torus\",\"radius\":0.5,\"tube\":0.1", "\"box\",\"size\":[1,1,1],\"loops\":2",
            "\"lathe\",\"profile\":[[0,0],[0.2,0],[0.2,0.4],[0,0.4]]",
            "\"extrude\",\"outline\":[[0,0],[1,0],[0,1]],\"depth\":0.2",
            "\"sweep\",\"profile\":[[0,0],[0.1,0],[0.1,0.1]],\"path\":[[0,0,0],[0,0,1],[1,0,1]]",
        })
        {
            var document = (JsonObject)JsonNode.Parse("{\"parts\":[{\"name\":\"p\",\"shape\":" + shape + "}]}");
            var before = ModelBuilder.Build(document.ToJsonString());
            var part = (JsonObject)document["parts"][0];
            var fields = PartPoints.ToMesh(before.Places["p"].Part, out string error);
            Check(fields != null, shape + " converts: " + error);
            foreach (var (key, value) in fields)
                if (value == null) part.Remove(key);
                else part[key] = value.DeepClone();
            var after = ModelBuilder.Build(document.ToJsonString());
            Check(after.Ok && after.Warnings.Count == before.Warnings.Count && after.OpenEdges == 0 &&
                  after.TriangleCount == before.TriangleCount &&
                  Vector3.Distance(after.Bounds().Max - after.Bounds().Min, before.Bounds().Max - before.Bounds().Min) < 0.001f,
                $"{shape} is the same as a mesh: {after.TriangleCount} of {before.TriangleCount}, open {after.OpenEdges}, " +
                string.Join("; ", after.Errors.Concat<object>(after.Warnings)));
        }
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("ModelGen check failed: " + what);
    }
}
