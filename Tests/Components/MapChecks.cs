using System.Text.Json.Nodes;
using Engine.Maps;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

internal static partial class MapChecks
{
    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
    }

    private static string Folder()
    {
        string folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "Engine", "Content"))) folder = Path.GetDirectoryName(folder)!;
        return Path.Combine(folder, "Engine", "Content", "Maps", "Templates");
    }

    private static string Map(string nodes) => "{\"materials\":{\"a\":{\"color\":\"#808080\"},\"b\":{\"color\":\"#905040\"}}," +
        "\"defaults\":{\"wall\":\"a\",\"floor\":\"a\"},\"nodes\":[" + nodes + "]}";

    private static MapBuildResult Compile(string nodes) => MapCompiler.Compile(Map(nodes));

    private const string TwoRooms =
        "{\"id\":\"one\",\"type\":\"room\",\"rect\":[0,0,4,4]},{\"id\":\"two\",\"type\":\"room\",\"rect\":[4,0,8,4]}";

    public static void Run()
    {
        Parsing();
        Walls();
        Openings();
        StairsAndSlabs();
        Outdoors();
        Playability();
        Templates();
        Editing();
        NoSharedWall();
        StructuresAndSpawns();
        Console.WriteLine("Map checks passed.");
    }

    private static void Parsing()
    {
        MapBuildResult result = Compile(
            "{\"id\":\"kitchen\",\"type\":\"room\",\"rect\":[0,0,4,4]},{\"id\":\"d\",\"type\":\"door\",\"in\":\"kitchn\",\"wall\":\"south\"}," +
            "{\"id\":\"p\",\"type\":\"path\",\"points\":[[0,0],[1,1]],\"material\":\"asphalt\"}");
        Check(result.Errors.Any(e => e.Path == "nodes[1].in" && e.Message.Contains("'kitchen'")),
            "an unknown room names the path and suggests the closest id: " + string.Join("; ", result.Errors));
        Check(result.Errors.Any(e => e.Path == "nodes[2].material"), "a missing material is reported where it is used");
        Check(Compile("{\"id\":\"x\",\"type\":\"rom\"}").Errors.Any(e => e.Message.Contains("'room'")), "a misspelled type is suggested");
    }

    private static void Walls()
    {
        MapBuildResult result = Compile(TwoRooms);
        Check(result.Ok, string.Join("; ", result.Errors));
        Check(result.Walls.Count(w => w.Footprint.All(p => MathF.Abs(p.X - 4) < 0.11f)) == 1, "a shared edge is one wall");
        foreach (MapObject o in result.Objects) Check(o.Mesh.OpenEdges() == 0, o.Key + " is watertight");
        // No two walls cover the same ground: sample just inside each footprint.
        for (int i = 0; i < result.Walls.Count; i++)
        {
            Vector2[] f = result.Walls[i].Footprint;
            for (int s = 1; s < 20; s++)
            for (int t = 1; t < 4; t++)
            {
                Vector2 p = Vector2.Lerp(Vector2.Lerp(f[0], f[1], s / 20f), Vector2.Lerp(f[3], f[2], s / 20f), t / 4f);
                int others = result.Walls.Where((w, j) => j != i).Count(w => MapGeometry.Inside(w.Footprint, p));
                Check(others == 0, $"walls do not overlap at {p.X:0.###},{p.Y:0.###}");
            }
        }
        // A T-junction and a free wall at an angle stay sound.
        result = Compile(TwoRooms + ",{\"id\":\"w\",\"type\":\"wall\",\"points\":[[2,0],[2,-3],[0,-4]]}");
        Check(result.Ok && result.Objects.All(o => o.Mesh.OpenEdges() == 0), "T-junctions and angled walls are watertight");
        result = Compile("{\"id\":\"one\",\"type\":\"room\",\"rect\":[0,0,4,4]},{\"id\":\"two\",\"type\":\"room\",\"rect\":[4,0,8,4],\"wall\":\"b\"}");
        Check(result.Objects.Any(o => o.Key == "two/walls" && o.Material == "b") &&
              result.Objects.Any(o => o.Key == "one/walls" && o.Material == "a"), "each side of a shared wall keeps its own material");
    }

    private static void Openings()
    {
        MapBuildResult result = Compile(TwoRooms + ",{\"id\":\"d\",\"type\":\"door\",\"between\":[\"one\",\"two\"]}," +
            "{\"id\":\"n\",\"type\":\"window\",\"in\":\"one\",\"wall\":\"west\"}");
        Check(result.Ok, string.Join("; ", result.Errors));
        Check(result.Openings.Count == 2 && result.Openings[0].Rooms.SequenceEqual(new[] { "one", "two" }), "a door joins two rooms");
        Check(result.Rooms[0].Doors.SequenceEqual(new[] { "d" }) && result.Rooms[0].Windows.SequenceEqual(new[] { "n" }), "rooms list their openings");
        Check(result.Objects.All(o => o.Mesh.OpenEdges() == 0), "walls with holes are watertight");
        Check(Compile(TwoRooms + ",{\"id\":\"d\",\"type\":\"door\",\"in\":\"one\",\"wall\":\"south\",\"width\":6}").Errors
            .Any(e => e.Path.EndsWith(".width")), "an opening wider than its wall is an error");
        Check(Compile(TwoRooms + ",{\"id\":\"d\",\"type\":\"door\",\"in\":\"one\",\"wall\":\"south\"},{\"id\":\"e\",\"type\":\"door\",\"in\":\"one\",\"wall\":\"south\"}")
            .Errors.Any(e => e.Message.Contains("overlaps")), "two openings in one place are an error");
        Check(Compile("{\"id\":\"one\",\"type\":\"room\",\"rect\":[0,0,4,4]},{\"id\":\"two\",\"type\":\"room\",\"rect\":[5,0,9,4]}," +
                      "{\"id\":\"d\",\"type\":\"door\",\"between\":[\"one\",\"two\"]}").Errors.Any(e => e.Message.Contains("do not share")),
            "a door between rooms that do not touch is an error");
    }

    private static void StairsAndSlabs()
    {
        MapBuildResult result = Compile("{\"id\":\"low\",\"type\":\"room\",\"rect\":[0,0,6,6]}," +
            "{\"id\":\"high\",\"type\":\"room\",\"rect\":[0,0,6,6],\"level\":3.2}," +
            "{\"id\":\"s\",\"type\":\"stairs\",\"from\":[1,1,0],\"to\":[1,5,3.2]}");
        Check(result.Ok, string.Join("; ", result.Errors));
        MapStairs stairs = result.Stairs.Single();
        Check(MathF.Abs(result.Objects.Single(o => o.NodeId == "s").Bounds.Max.Z - 3.2f) < 1e-3f && stairs.Steps == 18, "stairs arrive at the upper floor");
        Check(!result.Slabs.Any(s => s.Top > 2.5f && !s.Ceiling && s.Top < 3.3f && MapGeometry.Inside(s.Outline, new Vector2(1, 3))),
            "the floor above has a hole over the stairs");
        Check(!result.Objects.Any(o => o.Key == "low/ceiling"), "a floor in the ceiling's band takes its place");
    }

    private static void Outdoors()
    {
        const string nodes = "{\"id\":\"g\",\"type\":\"terrain\",\"rect\":[-40,-40,40,40],\"features\":[{\"kind\":\"hill\",\"at\":[10,10],\"radius\":12,\"height\":4},{\"kind\":\"noise\",\"height\":0.3}]}," +
            "{\"id\":\"s\",\"type\":\"scatter\",\"assets\":[\"cube\"],\"rect\":[-30,-30,30,30],\"count\":40,\"minDistance\":3,\"avoid\":[\"r\"]}," +
            "{\"id\":\"r\",\"type\":\"path\",\"points\":[[-35,0],[35,0]],\"width\":4}";
        MapBuildResult a = Compile(nodes), b = Compile(nodes);
        Check(a.Ok, string.Join("; ", a.Errors));
        string Hash(MapBuildResult m) => string.Join("|", m.Objects.Select(o => o.Key + o.Position + o.RotateZ + string.Join(",", o.Mesh?.Positions.Select(p => p.ToString()) ?? Array.Empty<string>())));
        Check(Hash(a) == Hash(b), "the same file gives the same map");
        var scattered = a.Objects.Where(o => o.NodeId == "s").ToList();
        Check(scattered.Count == 40, "scatter places what was asked");
        foreach (MapObject o in scattered)
        {
            Check(MathF.Abs(o.Position.Z - a.TerrainAt(o.Position.X, o.Position.Y)!.Value) < 0.01f, "scatter rests on the ground");
            Check(MathF.Abs(o.Position.Y) > 2.2f, "scatter keeps off the path");
            Check(scattered.All(p => p == o || Vector2.Distance(new Vector2(p.Position.X, p.Position.Y), new Vector2(o.Position.X, o.Position.Y)) >= 2.999f), "minDistance holds");
        }
        var chunks = a.Objects.Where(o => o.NodeId == "g").ToList();
        Check(chunks.Count == 4, "a large terrain is split into chunks");
        Vector3[] world = chunks.SelectMany(c => c.Mesh.Positions.Select(p => p + c.Position)).ToArray();
        Check(world.Where(p => MathF.Abs(p.X - 24) < 1e-3f).GroupBy(p => MathF.Round(p.Y)).All(g => g.Max(p => p.Z) - g.Min(p => p.Z) < 1e-3f),
            "chunk borders match");
        MapBuildResult missing = Compile("{\"id\":\"p\",\"type\":\"place\",\"asset\":\"model:nothing\",\"at\":[0,0]}");
        Check(missing.Ok && missing.Objects.Single().Missing && missing.Warnings.Count == 1, "a missing asset is a grey box and a warning");
    }

    private static void Playability()
    {
        const string start = ",{\"id\":\"start\",\"type\":\"spawn\",\"at\":[2,2]},{\"id\":\"l1\",\"type\":\"light\",\"in\":\"one\"},{\"id\":\"l2\",\"type\":\"light\",\"in\":\"two\"}";
        const string door = ",{\"id\":\"d\",\"type\":\"door\",\"between\":[\"one\",\"two\"]}";
        List<MapIssue> Issues(string nodes) => MapCheck.Run(Compile(nodes));
        var clean = Issues(TwoRooms + door + start);
        Check(clean.Count == 0, "two joined rooms are clean: " + string.Join("; ", clean.Select(i => i.Id + " " + i.Message)));
        Check(Issues(TwoRooms + start).Any(i => i.Id == "two" && i.Message.Contains("cannot get into")), "a closed room is unreachable");
        Check(Issues(TwoRooms + door.Replace("}", ",\"width\":0.6}") + start).Count(i => i.Id == "d") == 1, "a narrow door is reported once");
        Check(Issues(TwoRooms + door + start + ",{\"id\":\"box\",\"type\":\"place\",\"asset\":\"cube\",\"at\":[3.5,2]}").Any(i => i.Id == "box"),
            "a prop in front of a door is reported");
        Check(Issues(TwoRooms + door + start + ",{\"id\":\"up\",\"type\":\"place\",\"asset\":\"cube\",\"at\":[1,1,2],\"drop\":false}")
            .Count(i => i.Message.Contains("floats")) == 1, "a floating prop is reported");
        Check(MapCheck.Walk(Compile(TwoRooms + door + start), new Vector3(2, 2, 0), new Vector3(6, 2, 0)) is { reachable: true, distance: > 3 },
            "walking distance is measured through the door");
    }

    private static void Templates()
    {
        foreach (string file in Directory.GetFiles(Folder(), "*.omap"))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            MapBuildResult result = MapCompiler.Compile(File.ReadAllText(file));
            Check(result.Ok && result.Warnings.Count == 0, name + " compiles cleanly: " + string.Join("; ", result.Errors.Concat(result.Warnings)));
            List<MapIssue> issues = MapCheck.Run(result);
            Check(issues.Count == 0, name + " passes the playability check: " +
                string.Join("; ", issues.Select(i => i.Id + " " + i.Message + " " + i.Position)));
            foreach (float level in MapPlan.Levels(result)) Check(MapPlan.Build(result, level) != null, "plan");
        }
        Check(Directory.GetFiles(Folder(), "*.omap").Length == 6, "there are six templates");
    }

    // The message says which of the three reasons there is.
    private static void NoSharedWall()
    {
        string Why(string second) => string.Join("; ", Compile("{\"id\":\"one\",\"type\":\"room\",\"rect\":[0,0,4,4]}," + second +
            ",{\"id\":\"d\",\"type\":\"door\",\"between\":[\"one\",\"two\"]}").Errors);
        string left = Why("{\"id\":\"two\",\"type\":\"room\",\"rect\":[4,0,8,4],\"walls\":[\"north\",\"east\",\"south\"]}");
        // The first room's east wall is still there, so the door has a wall to go in.
        Check(left.Length == 0 || left.Contains("\"walls\" list leaves it out"), "a side left out is named: " + left);
        string both = string.Join("; ", Compile("{\"id\":\"one\",\"type\":\"room\",\"rect\":[0,0,4,4],\"walls\":[\"north\"]}," +
            "{\"id\":\"two\",\"type\":\"room\",\"rect\":[4,0,8,4],\"walls\":[\"north\"]}," +
            "{\"id\":\"d\",\"type\":\"door\",\"between\":[\"one\",\"two\"]}").Errors);
        Check(both.Contains("has no east wall there"), "a missing wall says which: " + both);
        Check(Why("{\"id\":\"two\",\"type\":\"room\",\"rect\":[4,3.8,8,8]}").Contains("touch along only 0.2 m"), "a short edge is named");
        Check(Why("{\"id\":\"two\",\"type\":\"room\",\"rect\":[5,0,8,4]}").Contains("gap of 1 m"), "a gap is measured");
    }

    private static void StructuresAndSpawns()
    {
        var sources = new MapSources { Bounds = _ => new BoundingBox(Vector3.Zero, new Vector3(4, 2, 3)) };
        BoundingBox Built(string fields) => MapCompiler.Compile(Map("{\"id\":\"s\",\"type\":\"structure\",\"structure\":\"Structures/x.structure\"," +
            "\"at\":[10,20]" + fields + "}"), sources).Objects.Single().Bounds;
        bool Near(Vector3 a, float x, float y) => MathF.Abs(a.X - x) < 0.001f && MathF.Abs(a.Y - y) < 0.001f;
        Check(Near(Built("").Min, 10, 20) && Near(Built("").Max, 14, 22), "a structure stands with its least corner at \"at\"");
        BoundingBox centred = Built(",\"anchor\":\"centre\""), turned = Built(",\"anchor\":\"centre\",\"rotate\":90");
        Check(Near(centred.Min, 8, 19) && Near(centred.Max, 12, 21), "anchored at its centre it surrounds \"at\"");
        Check(Near(turned.Min, 9, 18) && Near(turned.Max, 11, 22), "and it turns around \"at\": " + turned);

        MapBuildResult spawns = Compile("{\"id\":\"p\",\"type\":\"spawn\",\"at\":[0,0],\"camera\":false}");
        Check(spawns.Ok && !spawns.Spawns[0].Camera, "a spawn can leave the camera alone");
        MapBuildResult house = Compile("{\"id\":\"h\",\"type\":\"room\",\"rect\":[0,0,6,4],\"scenery\":true,\"roof\":\"gable\"}," +
            "{\"id\":\"p\",\"type\":\"spawn\",\"at\":[-3,0]}");
        Check(house.Ok && house.Objects.Any(o => o.Part == "roof" && o.Mesh.OpenEdges() == 0), "a gable roof is one closed mesh: " +
            string.Join("; ", house.Errors));
        Check(!MapCheck.Run(house).Any(i => i.Id == "h"), "a scenery room needs no way in, door or light");
        Check(!Compile("{\"id\":\"h\",\"type\":\"room\",\"outline\":[[0,0],[4,0],[0,4]],\"roof\":\"gable\"}").Ok,
            "a gable roof on an outline is refused");
    }

    private static void Editing()
    {
        var document = new SpecDocument(new MapSpecAdapter(), Map(TwoRooms + ",{\"id\":\"d\",\"type\":\"door\",\"in\":\"one\",\"wall\":\"south\"}"));
        SpecApplyResult Apply(string ops) => document.Apply(document.Revision, (JsonArray)JsonNode.Parse(ops)!, "test", "edit");
        Check(Apply("[{\"op\":\"rename\",\"id\":\"one\",\"to\":\"hall\"}]").Ok && document.Text.Contains("\"in\": \"hall\""), "renaming a room keeps its door");
        Check(Apply("[{\"op\":\"move\",\"ids\":[\"hall\",\"two\"],\"by\":[1,2,0]}]").Ok &&
              ((MapBuildResult)new MapSpecAdapter().Check(document.Text).Result).Rooms[0].Outline[0] == new Vector2(1, 2), "rooms move by their rect");
        Check(Apply("[{\"op\":\"set\",\"id\":\"two\",\"fields\":{\"locked\":true}}]").Ok, "a node can be locked");
        Check(!Apply("[{\"op\":\"move\",\"ids\":[\"two\"],\"by\":[1,0,0]}]").Ok && !Apply("[{\"op\":\"remove\",\"ids\":[\"two\"]}]").Ok,
            "a locked node is not moved or removed");
        Check(Apply("[{\"op\":\"set\",\"id\":\"two\",\"fields\":{\"locked\":false}}]").Ok, "and can be unlocked");
        document.Dispose();
    }
}
