using System.Diagnostics;
using System.Text.Json.Nodes;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

/// <summary>Checks for texture painting (Docs/Research/ModelGen/PLAN.md, phase 11).</summary>
internal static class PaintChecks
{
    public static void Run()
    {
        RunParser();
        RunLayerOperation();
        RunLayout();
        RunPainter();
        RunStroke();
        Console.WriteLine("Paint checks passed");
    }

    private static string Sample(string name) => File.ReadAllText(
        Path.Combine(AssetImporter.LocateEngineContentRoot(), "ModelSpecs", name + ".omodel"));

    private static void RunParser()
    {
        foreach (string name in new[] { "chest_default", "chest_pixel" })
        {
            ModelBuildResult build = ModelBuilder.Build(Sample(name));
            Check(build.Ok && build.Warnings.Count == 0 && build.Paint != null,
                name + " builds with no errors and no warnings: " + string.Join("; ", build.Errors) + string.Join("; ", build.Warnings));
        }

        const string head = "{ \"texture\": { \"style\": \"pixel\", \"palette\": [\"#000000\", \"#FFFFFF\"] }, \"parts\": [ " +
                            "{ \"name\": \"a\", \"shape\": \"box\", \"paint\": [";
        ModelSpecParser.Parse(head + "{ \"id\": \"p\", \"kind\": \"pixels\", \"colors\": { \"o\": \"#000000\" }," +
            " \"rows\": [\"oo\", \"o\", \"ox\"] } ] } ] }", out SpecReader reader);
        Check(reader.Errors.Any(e => e.Path == "parts[0].paint[0].rows[1]"), "uneven rows are reported at their path");
        Check(reader.Errors.Any(e => e.Path == "parts[0].paint[0].rows[2]" && e.Message.Contains("'x'")),
            "an unknown character is reported at its path");

        ModelSpecParser.Parse(head + "{ \"id\": \"f\", \"kind\": \"fill\", \"color\": \"#F0F0F0\" } ] } ] }", out reader);
        Check(reader.Errors.Count == 0 && reader.Warnings.Any(w => w.Message.Contains("#FFFFFF")),
            "a colour outside the palette warns and names the nearest");

        ModelSpecParser.Parse(head + "{ \"id\": \"f\", \"kind\": \"filll\" } ] } ] }", out reader);
        Check(reader.Errors.Any(e => e.Message.Contains("did you mean 'fill'")), "an unknown kind suggests the closest");

        Check(ModelBuilder.Build("{ \"parts\": [ { \"name\": \"a\", \"shape\": \"box\" } ] }").Paint == null,
            "a model without paint has no texture");
    }

    private static void RunLayerOperation()
    {
        string text = Sample("chest_default");
        var document = new SpecDocument(ModelSpecAdapter.Instance, text);
        SpecApplyResult Apply(string json) => document.Apply(document.Revision, (JsonArray)JsonNode.Parse(json), "test", "layer");
        PartSpec Part(string name) => ModelSpecParser.Parse(document.Text, out _).Parts.First(p => p.Name == name);

        SpecApplyResult added = Apply("[{\"op\":\"layer\",\"target\":\"lid\",\"action\":\"add\"," +
            "\"fields\":{\"kind\":\"fill\",\"color\":\"#FF0000\"},\"index\":0}]");
        Check(added.Ok && added.ChangedIds.SequenceEqual(new[] { "lid" }) && Part("lid").Paint[0].Id == "fill",
            "a layer is added at its index: " + string.Join("; ", added.Errors));
        Check(Apply("[{\"op\":\"layer\",\"target\":\"lid\",\"action\":\"set\",\"id\":\"fill\",\"fields\":{\"opacity\":0.5}}]").Ok &&
              Part("lid").Paint[0].Opacity == 0.5f, "a layer's fields are set");
        Check(Apply("[{\"op\":\"layer\",\"target\":\"lid\",\"action\":\"move\",\"id\":\"fill\",\"index\":2}]").Ok &&
              Part("lid").Paint[2].Id == "fill", "a layer moves");
        Check(Apply("[{\"op\":\"layer\",\"target\":\"lid\",\"action\":\"remove\",\"id\":\"fill\"}]").Ok &&
              Part("lid").Paint.Count == 2, "a layer is removed");
        Check(Apply("[{\"op\":\"layer\",\"target\":\"material:brass\",\"action\":\"add\"," +
            "\"fields\":{\"kind\":\"edges\",\"color\":\"#FFFFFF\",\"width\":0.01}}]").Ok &&
              ModelSpecParser.Parse(document.Text, out _).Materials["brass"].Paint.Count == 1, "a material takes layers");

        SpecApplyResult missing = Apply("[{\"op\":\"layer\",\"target\":\"lid\",\"action\":\"remove\",\"id\":\"mrak\"}]");
        Check(!missing.Ok && missing.Errors[0].Message.Contains("did you mean 'mark'"), "a wrong layer id is named");

        string before = document.Text;
        Apply("[{\"op\":\"layer\",\"target\":\"body\",\"action\":\"remove\",\"id\":\"ground_dirt\"}]");
        document.Undo("test");
        Check(document.Text == before, "undoing a layer operation restores the exact text");
    }

    private static void RunLayout()
    {
        ModelSpec spec = ModelSpecParser.Parse(Sample("chest_default"), out _);
        PaintLayout layout = PaintLayout.Build(spec), again = PaintLayout.Build(spec);
        var charts = layout.Parts.SelectMany(p => p.Charts).ToList();
        int pad = layout.Padding;
        Check(charts.Count == 24 && layout.Width <= 2048 && layout.Height <= 2048,
            "four boxes make 24 charts: " + charts.Count + " in " + layout.Width + "x" + layout.Height);
        for (int i = 0; i < charts.Count; i++)
        {
            PaintChart a = charts[i];
            Check(a.X >= pad && a.Y >= pad && a.X + a.Width <= layout.Width && a.Y + a.Height <= layout.Height,
                "a chart is inside the texture");
            for (int j = i + 1; j < charts.Count; j++)
            {
                PaintChart b = charts[j];
                Check(a.X + a.Width + pad <= b.X - pad || b.X + b.Width + pad <= a.X - pad ||
                      a.Y + a.Height + pad <= b.Y - pad || b.Y + b.Height + pad <= a.Y - pad, "charts do not overlap");
            }
        }
        Check(charts.Zip(again.Parts.SelectMany(p => p.Charts)).All(c => c.First.X == c.Second.X && c.First.Y == c.Second.Y),
            "the same spec gives the same layout");

        // Front and back are readable: seen from outside, u runs right and v runs down.
        foreach (string json in new[] { "box", "cylinder", "sphere", "torus", "lathe", "extrude", "sweep" }.Select(shape =>
            "{ \"pivot\": \"origin\", \"parts\": [ { \"name\": \"a\", \"shape\": \"" + shape + "\", " + Parameters(shape) +
            "\"paint\": [ { \"id\": \"f\", \"kind\": \"fill\", \"color\": \"#FF0000\" } ] } ] }"))
        {
            ModelBuildResult build = ModelBuilder.Build(json);
            Check(build.Ok && build.Paint != null, "painted shape builds: " + json + string.Join("; ", build.Errors));
            GenMesh mesh = build.Meshes[0];
            Check(mesh.Painted && mesh.Uvs.All(u => u.X >= 0 && u.X <= 1 && u.Y >= 0 && u.Y <= 1), "UVs stay inside: " + json);
            int mirrored = 0, total = 0;
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                Vector3 p0 = mesh.Positions[mesh.Indices[t]], p1 = mesh.Positions[mesh.Indices[t + 1]], p2 = mesh.Positions[mesh.Indices[t + 2]];
                Vector2 a = mesh.Uvs[mesh.Indices[t + 1]] - mesh.Uvs[mesh.Indices[t]];
                Vector2 b = mesh.Uvs[mesh.Indices[t + 2]] - mesh.Uvs[mesh.Indices[t]];
                if (Vector3.Cross(p1 - p0, p2 - p0).LengthSquared() < 1e-12f) continue;
                total++;
                // Counter-clockwise from outside, with V down, is a negative area in the texture.
                if (a.X * b.Y - a.Y * b.X > 1e-12f) mirrored++;
            }
            Check(total > 0 && mirrored == 0, mirrored + " of " + total + " triangles are mirrored: " + json);
        }

        PartPaint body = layout.Parts.First(p => p.Part.Name == "body");
        PaintChart front = body.Charts.First(c => c.Face == "front");
        Check(front.Width == 512 && front.Height == 230, "the body's front is 512 x 230, is " + front.Width + " x " + front.Height);
    }

    private static string Parameters(string shape) => shape switch
    {
        "lathe" => "\"profile\": [[0.3, 0], [0.5, 0.4], [0.2, 0.8]], \"angle\": 270, ",
        "extrude" => "\"outline\": [[0, 0], [1, 0], [1, 0.4], [0.4, 0.4], [0.4, 1], [0, 1]], \"depth\": 0.3, ",
        "sweep" => "\"profile\": [[-0.05, -0.05], [0.05, -0.05], [0.05, 0.05], [-0.05, 0.05]], \"path\": [[0, 0, 0], [0, 0, 1], [1, 0, 1]], ",
        _ => "",
    };

    private static void RunPainter()
    {
        foreach (string name in new[] { "chest_default", "chest_pixel" })
        {
            ModelSpec spec = ModelSpecParser.Parse(Sample(name), out _);
            PaintLayout layout = PaintLayout.Build(spec);
            var clock = Stopwatch.StartNew();
            PaintImages first = ModelPainter.Bake(spec, layout);
            double full = clock.Elapsed.TotalMilliseconds;
            spec.Parts.First(p => p.Name == "lid").Paint[0].Opacity = 0.51f;
            clock.Restart();
            PaintImages changed = ModelPainter.Bake(spec, layout);
            Console.WriteLine($"{name}: {layout.Width}x{layout.Height} at {layout.Density}, full {full:0} ms, one part {clock.Elapsed.TotalMilliseconds:0} ms");
            Check(!changed.Base.SequenceEqual(first.Base), "a changed layer changes the picture");
            spec.Parts.First(p => p.Name == "lid").Paint[0].Opacity = name == "chest_default" ? 0.9f : 1;
            Check(ModelPainter.Bake(spec, layout).Base.SequenceEqual(first.Base), "two bakes are identical");
            Dump(name, first);

            if (spec.Texture.Pixel)
            {
                var palette = spec.Texture.Palette.ToHashSet();
                foreach (PaintChart chart in layout.Parts.SelectMany(p => p.Charts))
                    for (int y = chart.Y; y < chart.Y + chart.Height; y++)
                        for (int x = chart.X; x < chart.X + chart.Width; x++)
                            Check(palette.Contains(first.Base[y * layout.Width + x]), "a pixel chest has only palette colours");
            }
            else
            {
                PartPaint band = layout.Parts.First(p => p.Part.Name == "band");
                var rough = band.Charts.SelectMany(c => Enumerable.Range(0, c.Width * c.Height)
                    .Select(i => first.Roughness[(c.Y + i / c.Width) * layout.Width + c.X + i % c.Width].R)).ToList();
                Check(rough.Max() > 200 && rough.Min() < 90, "rust is rough and worn iron is not: " + rough.Min() + ".." + rough.Max());
            }
        }
    }

    private static void RunStroke()
    {
        const string json = "{ \"parts\": [ { \"name\": \"a\", \"shape\": \"box\", \"size\": [1, 1, 1] } ] }";
        string folder = Path.Combine(Path.GetTempPath(), "obsidian-paint-" + Guid.NewGuid().ToString("N"));
        try
        {
            ModelBuildResult build = ModelBuilder.Build(json, true);
            PartPaint part = build.Paint.Parts[0];
            var settings = new PaintStrokeSettings
            {
                Color = new Color(200, 20, 20), Size = 0.1f, Hardness = 1, Folders = new[] { folder }, SaveFolder = folder,
            };
            var stroke = new PaintStroke(build, settings);
            stroke.Hit(part, "front", new Vector2(0.25f, 0.5f));
            stroke.Hit(part, "front", new Vector2(0.35f, 0.5f));
            Check(stroke.TakeChanges().Count > 100, "a stroke changes texture pixels at once");
            PaintStrokeResult result = stroke.Finish();
            Check(result is { Target: "a", LayerId: null } && result.Files.Keys.SequenceEqual(new[] { "front" }),
                "a stroke writes one file for the face it touched");
            string name = result.Files["front"];
            PaintImage saved = PaintFiles.Decode(File.ReadAllBytes(Path.Combine(folder, name)));
            Check(saved.Width == 512 && saved.Pixels[256 * 512 + 150].R == 200 && saved.Pixels[0].A == 0,
                "the saved picture is the face, clear outside the stroke");

            // The layer that points at the file shows it, where the brush was.
            string painted = json.Replace("[1, 1, 1] }", "[1, 1, 1], \"paint\": [ { \"id\": \"brush\", \"kind\": \"brush\", " +
                "\"files\": { \"front\": \"" + name + "\" } } ] }");
            ModelBuildResult after = ModelBuilder.Build(painted);
            PaintImages images = after.Textures(new[] { folder });
            PaintChart front = after.Paint.Parts[0].Charts.First(c => c.Face == "front");
            Color At(float u, float v) => images.Base[(front.Y + (int)((1 - v) * front.Height)) * images.Width +
                                                      front.X + (int)(u * front.Width)];
            Check(At(0.3f, 0.5f).R == 200 && At(0.8f, 0.5f) == new Color(128, 128, 128), "the bake draws the brush layer");

            var eraser = new PaintStroke(after, settings with { Tool = PaintTool.Eraser, Size = 0.3f });
            eraser.Hit(after.Paint.Parts[0], "front", new Vector2(0.3f, 0.5f));
            Check(eraser.TakeChanges().Values.Any(c => c == new Color(128, 128, 128)), "the eraser shows what is underneath");
            PaintStrokeResult erased = eraser.Finish();
            Check(erased.LayerId == "brush" && erased.Files["front"] != name && File.Exists(Path.Combine(folder, name)),
                "a new stroke writes a new file and keeps the old one for undo");
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    // Set PAINT_DUMP to a folder to look at the textures (PPM files).
    private static void Dump(string name, PaintImages images)
    {
        string folder = Environment.GetEnvironmentVariable("PAINT_DUMP");
        if (folder == null) return;
        using FileStream file = File.Create(Path.Combine(folder, name + ".ppm"));
        byte[] header = System.Text.Encoding.ASCII.GetBytes($"P6 {images.Width} {images.Height} 255\n");
        file.Write(header);
        foreach (Color c in images.Base) file.Write(new[] { c.R, c.G, c.B });
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Paint check failed: " + what);
    }
}
