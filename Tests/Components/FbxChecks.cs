using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;
using Engine.Animation;
using Engine.Recources;
using Engine.Recources.ModelGeneration;

/// <summary>CPU checks for FBX export (Docs/Research/FbxExchange/PLAN.md, phase 1).</summary>
internal static class FbxChecks
{
    public static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "fbx-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Figure(folder);
            Static(folder);
            Painted(folder);
            Unwritable(folder);
            Pictures(folder);
            SideFiles(folder);
        }
        finally { try { Directory.Delete(folder, true); } catch { /* temp folder */ } }
        Console.WriteLine("FBX checks passed");
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("FBX check failed: " + what);
    }

    private static ModelBuildResult Sample(string name) => ModelBuilder.Build(File.ReadAllText(
        Path.Combine(AssetImporter.LocateEngineContentRoot(), "ModelSpecs", name + ".omodel")));

    private static (List<string> files, Node root) Export(string folder, string name)
    {
        ModelBuildResult build = Sample(name);
        SkinningData skeleton = build.Bones.Count == 0
            ? null : GeneratedModelFactory.Skeleton(build.Bones, build.Spec.Clips);
        var files = FbxWriter.Write(build, skeleton, Path.Combine(folder, name + ".fbx")).ToList();
        return (files, Read(File.ReadAllBytes(files[0])));
    }

    // The side files of an .omodel: they read back as written, say what is wrong, and follow the bones.
    private static void SideFiles(string folder)
    {
        string side = Path.Combine(folder, "side.paint");
        var mesh = new MeshData
        {
            Points = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1) },
            Triangles = new[] { 0, 1, 2 },
            Normals = new[] { -Vector3.UnitY, -Vector3.UnitY, -Vector3.UnitY },
            Uvs = new[] { Vector2.Zero, Vector2.UnitX, Vector2.UnitY },
            Bones = new[] { "low", "high" },
            Slots = new byte[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0 },
            Weights = new[] { new Vector4(1, 0, 0, 0), new Vector4(1, 0, 0, 0), new Vector4(0.25f, 0.75f, 0, 0) },
        };
        string meshFile = MeshFiles.Save(side, mesh);
        MeshData read = MeshFiles.LoadMesh(meshFile, out string error);
        Check(read != null && read.Points.SequenceEqual(mesh.Points) && read.Weights.SequenceEqual(mesh.Weights) &&
              read.Bones.SequenceEqual(mesh.Bones) && MeshFiles.Save(side, mesh) == meshFile, "a mesh file reads back: " + error);

        var times = Enumerable.Range(0, 61).Select(i => i / 30f).ToArray();
        var clip = new ClipData
        {
            Duration = 2, Bones = new[] { "high" },
            Tracks = new[]
            {
                new ClipDataTrack
                {
                    Times = times,
                    Rotations = times.Select(t => ClipBaker.Turn(new Vector3(40 * MathF.Sin(t * 3), 25 * t, 0))).ToArray(),
                },
            },
        };
        string clipFile = MeshFiles.Save(side, clip);

        byte[] bytes = MeshFiles.Encode(mesh);
        foreach (var (name, broken) in new[]
                 {
                     ("0000000000000000000a.omesh", bytes[..(bytes.Length / 2)]),
                     ("0000000000000000000b.omesh", new byte[] { 1, 2, 3 }),
                     // A point count that would not fit in the file.
                     ("0000000000000000000c.omesh", bytes[..8].Concat(BitConverter.GetBytes(int.MaxValue)).Concat(bytes[12..]).ToArray()),
                 })
        {
            File.WriteAllBytes(Path.Combine(side, name), broken);
            Check(MeshFiles.LoadMesh(name, out error) == null && error.Contains("broken"), name + " is refused: " + error);
        }
        Check(MeshFiles.LoadMesh("00000000000000000000.omesh", out error) == null && error.Contains("missing"), "missing");

        string text = "{\"version\":1,\"name\":\"t\",\"pivot\":\"origin\"," +
                      "\"rig\":{\"bones\":[{\"name\":\"low\",\"position\":[0,0,0]}," +
                      "{\"name\":\"high\",\"parent\":\"low\",\"position\":[0,0,0.5]}]}," +
                      "\"clips\":[{\"name\":\"move\",\"duration\":2,\"file\":\"" + clipFile + "\"}]," +
                      "\"parts\":[{\"name\":\"a\",\"shape\":\"imported\",\"file\":\"" + meshFile + "\",\"skin\":[\"low\",\"high\"]}]}";
        ModelBuildResult build = ModelBuilder.Build(text);
        Check(build.Ok, "a document with side files builds: " + string.Join("; ", build.Errors));
        GenMesh built = build.Meshes[0];
        int top = Array.FindIndex(built.Positions, p => p.Z > 0.5f);
        Check(Math.Abs(RigWeights.WeightOf(built, top, 1) - 0.75f) < 1e-4f, "it uses the file's weights");
        Check(ModelBuilder.Build(text.Replace(meshFile, "00000000000000000000.omesh")).Errors
            .Any(e => e.ToString().Contains("00000000000000000000.omesh")), "a missing file is an error that names it");

        // Renaming and removing a bone keeps the weights and the motion.
        foreach (string op in new[]
                 {
                     "{\"op\":\"bone\",\"action\":\"rename\",\"id\":\"high\",\"to\":\"top\"}",
                     "{\"op\":\"bone\",\"action\":\"remove\",\"id\":\"high\"}",
                 })
        {
            var document = new SpecDocument(ModelSpecAdapter.Instance, text);
            var applied = document.Apply(document.Revision, (JsonArray)JsonNode.Parse("[" + op + "]")!, "check", "edit");
            Check(applied.Ok, "bone edit: " + string.Join("; ", applied.Errors));
            ModelBuildResult after = ModelBuilder.Build(document.Text);
            Check(after.Ok && after.Meshes[0].BoneWeights.All(w => Math.Abs(w.X + w.Y + w.Z + w.W - 1) < 1e-4f),
                "weights still add up to 1: " + string.Join("; ", after.Errors));
        }

        // "Edit keys" moves like the file does.
        ClipSpec spec = build.Spec.Clips[0];
        JsonArray keys = ClipBaker.Keys(spec, out float off);
        Check(off <= 0.5f && keys.Count is > 2 and < 61, $"{keys.Count} keys, {off} degrees off");
        var keyed = (JsonObject)JsonNode.Parse(text)!;
        var item = (JsonObject)keyed["clips"]![0]!;
        item.Remove("file");
        item["keys"] = keys;
        ModelBuildResult rekeyed = ModelBuilder.Build(keyed.ToJsonString());
        Check(rekeyed.Ok, "the keys are a valid clip: " + string.Join("; ", rekeyed.Errors));
        foreach (float t in times)
        {
            float dot = Math.Abs(Quaternion.Dot(ClipBaker.TurnAt(spec, "high", t), ClipBaker.TurnAt(rekeyed.Spec.Clips[0], "high", t)));
            Check(MathHelper.ToDegrees(2 * MathF.Acos(Math.Min(1, dot))) < 0.7f, "keys follow the file at " + t);
        }
    }

    private static void Figure(string folder)
    {
        var (_, root) = Export(folder, "figure");
        Node objects = root.One("Objects");
        var connections = root.One("Connections").Kids
            .Select(c => (child: (long)c.Props[1], parent: (long)c.Props[2])).ToList();
        Check(objects.All("Geometry").Count() == 12, "one geometry per part");
        Check(objects.All("Model").Count(m => (string)m.Props[2] == "LimbNode") == 22, "one limb node per bone");

        var stacks = objects.All("AnimationStack").ToList();
        Check(stacks.Count == 2, "one stack per clip");
        var curves = objects.All("AnimationCurve").ToDictionary(c => (long)c.Props[0]);
        var curveNodes = objects.All("AnimationCurveNode").Select(c => (long)c.Props[0]).ToHashSet();
        ClipDurations(out Dictionary<string, float> durations);
        foreach (Node stack in stacks)
        {
            string name = ((string)stack.Props[1]).Split('\0')[0];
            long layer = connections.Single(c => c.parent == (long)stack.Props[0]).child;
            var nodes = connections.Where(c => c.parent == layer && curveNodes.Contains(c.child)).Select(c => c.child)
                .ToHashSet();
            var own = connections.Where(c => nodes.Contains(c.parent) && curves.ContainsKey(c.child))
                .Select(c => curves[c.child]).ToList();
            Check(own.Count == 22 * 9, name + ": every bone has nine curves");
            long end = (long)Math.Round(durations[name] * (double)FbxWriter.TicksPerSecond);
            foreach (Node curve in own)
            {
                var times = (long[])curve.One("KeyTime").Props[0];
                Check(times.Zip(times.Skip(1)).All(p => p.First < p.Second), name + ": key times rise");
                Check(times[^1] == end, name + ": the last key is at the clip's end");
            }
        }
        Check(objects.All("AnimationLayer").All(l => l.Marker), "an empty layer has its end marker");

        var totals = new Dictionary<(long geometry, int point), double>();
        var skins = objects.All("Deformer").Where(d => (string)d.Props[2] == "Skin").ToDictionary(d => (long)d.Props[0]);
        foreach (Node cluster in objects.All("Deformer").Where(d => (string)d.Props[2] == "Cluster"))
        {
            long skin = connections.Single(c => c.child == (long)cluster.Props[0]).parent;
            long geometry = connections.Single(c => c.child == skin && skins.ContainsKey(skin)).parent;
            var indexes = (int[])cluster.One("Indexes").Props[0];
            var weights = (double[])cluster.One("Weights").Props[0];
            for (int i = 0; i < indexes.Length; i++)
                totals[(geometry, indexes[i])] = totals.GetValueOrDefault((geometry, indexes[i])) + weights[i];
        }
        int points = objects.All("Geometry").Sum(g => ((double[])g.One("Vertices").Props[0]).Length / 3);
        Check(totals.Count == points && totals.Values.All(w => Math.Abs(w - 1) < 1e-4),
            "every point's weights add up to 1");
    }

    private static void ClipDurations(out Dictionary<string, float> durations) =>
        durations = Sample("figure").Spec.Clips.ToDictionary(c => c.Name, c => c.Duration);

    private static void Static(string folder)
    {
        var (files, root) = Export(folder, "crate");
        Node objects = root.One("Objects");
        Check(files.Count == 1 && !objects.Kids.Any(k => k.Name is "Deformer" or "Pose" or "AnimationStack"),
            "a model without bones has no skin, pose or animation");
    }

    private static void Painted(string folder)
    {
        var (files, root) = Export(folder, "chest_pixel");
        var names = root.One("Objects").All("Texture").Select(t => (string)t.One("FileName").Props[0]).ToList();
        Check(files.Count == 4 && names.Count == 3 && names.All(n => File.Exists(Path.Combine(folder, n))),
            "a painted model writes three pictures and refers to them by name");
    }

    private static void Unwritable(string folder)
    {
        string path = Path.Combine(folder, "locked.fbx");
        File.WriteAllText(path, "keep me");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            bool threw = false;
            try { FbxWriter.Write(Sample("crate"), null, path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { threw = true; }
            Check(threw && File.ReadAllText(path) == "keep me" && !File.Exists(path + ".tmp"),
                "a failed export throws and leaves the old file");
        }
        finally { File.SetAttributes(path, FileAttributes.Normal); }
    }

    // Only the pictures a model file needs come along: it may sit in Downloads.
    private static void Pictures(string folder)
    {
        string source = Path.Combine(folder, "pictures");
        Directory.CreateDirectory(Path.Combine(source, "tex"));
        File.WriteAllText(Path.Combine(source, "thing.obj"), "mtllib thing.mtl\nv 0 0 0\n");
        File.WriteAllText(Path.Combine(source, "thing.mtl"), "newmtl a\nmap_Kd tex/Wood.png\n");
        foreach (string name in new[] { "tex/Wood.png", "holiday.png", "thing_Normal.png", "other_BaseColor.png" })
            File.WriteAllText(Path.Combine(source, name), "");
        string[] Names() => AssetImporter.PicturesFor(Path.Combine(source, "thing.obj")).Select(Path.GetFileName)
            .OrderBy(n => n, StringComparer.Ordinal).ToArray()!;
        Check(Names().SequenceEqual(new[] { "Wood.png", "thing_Normal.png" }),
            "the pictures the file names, and those named after it: " + string.Join(", ", Names()));
        File.Delete(Path.Combine(source, "tex", "Wood.png"));
        File.Delete(Path.Combine(source, "thing_Normal.png"));
        Check(Names().SequenceEqual(new[] { "other_BaseColor.png" }), "without one, the pictures named by convention");
    }

    // A small reader of binary FBX 7.4: the node tree, with compressed arrays.
    private sealed class Node
    {
        public string Name = "";
        public readonly List<object> Props = new();
        public readonly List<Node> Kids = new();
        /// <summary>The list of children was closed by an empty record.</summary>
        public bool Marker;

        public IEnumerable<Node> All(string name) => Kids.Where(k => k.Name == name);
        public Node One(string name) => Kids.Single(k => k.Name == name);
    }

    private static Node Read(byte[] bytes)
    {
        Check(Encoding.ASCII.GetString(bytes, 0, 20) == "Kaydara FBX Binary  " && BitConverter.ToUInt32(bytes, 23) == 7400,
            "the header says binary FBX 7.4");
        var root = new Node();
        using var reader = new BinaryReader(new MemoryStream(bytes));
        reader.BaseStream.Position = 27;
        while (ReadNode(reader) is { } node) root.Kids.Add(node);
        return root;
    }

    private static Node? ReadNode(BinaryReader reader)
    {
        uint end = reader.ReadUInt32(), count = reader.ReadUInt32(), length = reader.ReadUInt32();
        var node = new Node { Name = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadByte())) };
        if (end == 0) return null;
        long start = reader.BaseStream.Position;
        for (int i = 0; i < count; i++) node.Props.Add(ReadProperty(reader));
        Check(reader.BaseStream.Position - start == length, node.Name + ": the property length is right");
        while (reader.BaseStream.Position < end)
        {
            Node? child = ReadNode(reader);
            if (child == null) node.Marker = true;
            else node.Kids.Add(child);
        }
        Check(reader.BaseStream.Position == end, node.Name + ": the end offset lands on the next node");
        return node;
    }

    private static object ReadProperty(BinaryReader reader)
    {
        char type = (char)reader.ReadByte();
        switch (type)
        {
            case 'C': return reader.ReadByte() != 0;
            case 'I': return reader.ReadInt32();
            case 'L': return reader.ReadInt64();
            case 'D': return reader.ReadDouble();
            case 'S': return Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
            case 'R': return reader.ReadBytes(reader.ReadInt32());
        }
        int count = reader.ReadInt32();
        bool packed = reader.ReadInt32() == 1;
        byte[] data = reader.ReadBytes(reader.ReadInt32());
        if (packed)
        {
            using var zlib = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
            using var raw = new MemoryStream();
            zlib.CopyTo(raw);
            data = raw.ToArray();
        }
        Array values = type switch
        {
            'i' => new int[count], 'l' => new long[count], 'f' => new float[count], 'd' => new double[count],
            _ => throw new InvalidOperationException("FBX check failed: unknown property type " + type),
        };
        Buffer.BlockCopy(data, 0, values, 0, data.Length);
        return values;
    }
}
