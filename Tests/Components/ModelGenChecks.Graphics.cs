using System.Diagnostics;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Engine.Recources;
using Engine.Recources.Helper;
using Engine.Recources.ModelGeneration;
using Engine.Renderer.Helper;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

internal static partial class ModelGenChecks
{
    public static void RunGraphics(GraphicsDevice graphics, ContentManager content)
    {
        Globals.content = content;
        Shaders.Load(content);
        Spike(graphics, content);

        var assets = new Assets();
        assets.Load(content, graphics);
        Preview(graphics, assets);
        Tangents(graphics, content, assets);
        InScene(graphics, content, assets);
        RigSpike(graphics, content, assets);
        RigBuild(graphics, assets);
        RigPreview(graphics, assets);
        RigImport(graphics, content, assets);
        Import(graphics, content, assets);
        Painted(graphics, content, assets);
        McpPictures(graphics, content, assets);
        ImportedChecks.Run(graphics, content, assets);
    }

    // Task 4: models_preview and models_edit hand back real pictures, drawn on the game thread.
    private static void McpPictures(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        var scene = new MainSceneLogic();
        using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        scene.Initialize(assets, physics, graphics);
        scene.Load(content);
        var bridge = new Engine.Editor.EditorBridge();
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Editor.EditorBridge).GetMethod("Bind", hidden)!.Invoke(bridge, [scene, new EditorLogic(), assets]);
        var service = new Anvil.Mcp.EditorAutomationService();
        service.AttachBridge(bridge);
        service.Start();
        service.ReadOnly = false;
        var tools = new Anvil.Mcp.Tools.ModelTools(service);

        ModelContextProtocol.Protocol.CallToolResult Run(Task<ModelContextProtocol.Protocol.CallToolResult> task)
        {
            var timer = Stopwatch.StartNew();
            while (!task.IsCompleted && timer.Elapsed < TimeSpan.FromSeconds(30))
            {
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
                Thread.Sleep(1);
            }
            return task.GetAwaiter().GetResult();
        }
        int Pictures(ModelContextProtocol.Protocol.CallToolResult result) =>
            result.Content.Count(c => c is ModelContextProtocol.Protocol.ImageContentBlock);

        using var spec = System.Text.Json.JsonDocument.Parse(Crate(),
            new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip });
        var preview = Run(tools.Preview(default, spec: spec.RootElement, views: new[] { "sheet", "iso" }, size: 512));
        Check(Pictures(preview) == 2, "models_preview returns a picture per view");
        var opened = (ModelContextProtocol.Protocol.TextContentBlock)Run(tools.Open("gfx-open", sample: "table")).Content[0];
        string docId = System.Text.Json.JsonDocument.Parse(opened.Text).RootElement.GetProperty("docId").GetString();
        using var ops = System.Text.Json.JsonDocument.Parse("[{\"op\":\"document\",\"fields\":{\"name\":\"checked\"}}]");
        var edited = Run(tools.Edit("gfx-edit", docId, 1, ops.RootElement, "rename", default, preview: new[] { "iso" }));
        Check(Pictures(edited) == 1, "models_edit can look at its own result");
        service.Stop(detach: true);
    }

    public static string OutputFolder => Directory.CreateDirectory(
        Path.Combine(AppContext.BaseDirectory, "modelgen-output")).FullName;

    private static string Crate() => File.ReadAllText(SamplePath("crate"));

    // Task 2.2: the preview draws the model in the middle of the picture, over a background.
    private static void Preview(GraphicsDevice graphics, Assets assets)
    {
        ModelBuildResult build = ModelBuilder.Build(Crate());
        using var renderer = new ModelPreviewRenderer(graphics) { Visible = true };
        renderer.SetModel(GeneratedModelFactory.CreateModel(graphics, assets, build), build, true);

        renderer.RenderIfDirty();
        int frame = 0;
        var buffer = new byte[1536 * 1536 * 4];
        Check(renderer.TryGetFrame(ref frame, buffer, out int width, out int height) && width == 768, "a live frame is ready");
        Check(!renderer.TryGetFrame(ref frame, buffer, out _, out _), "an unchanged frame is not copied again");
        int centre = (height / 2 * width + width / 2) * 4;
        Check(buffer[centre + 2] > buffer[centre] * 1.3f, "the wooden crate is in the middle of the picture");
        Check(buffer[0] >= buffer[2], "the corner is background");
        Check(renderer.Pick(width / 2f, height / 2f) != null && renderer.Pick(4, 4) == null, "picking finds a part, not the sky");

        foreach (string view in new[] { "iso", "sheet", "front", "top" })
        {
            byte[] png = renderer.CapturePng(view, 768);
            Check(png is { Length: > 1000 }, view + " is captured");
            File.WriteAllBytes(Path.Combine(OutputFolder, "crate_" + view + ".png"), png);
        }
        foreach (string sample in new[] { "table", "barrel", "lamp_post", "stairs", "window_frame" })
        {
            ModelBuildResult other = ModelBuilder.Build(File.ReadAllText(SamplePath(sample)));
            renderer.SetModel(GeneratedModelFactory.CreateModel(graphics, assets, other), other, true);
            File.WriteAllBytes(Path.Combine(OutputFolder, sample + "_sheet.png"), renderer.CapturePng("sheet", 1024));
        }
    }

    // Task 2.1: the in-memory tangent frames point the same way as the importer's.
    private static void Tangents(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        ModelBuildResult build = ModelBuilder.Build(
            "{\"pivot\":\"origin\",\"parts\":[{\"name\":\"a\",\"shape\":\"box\",\"size\":[1,1,1]}]}");
        ModelDefinition own = GeneratedModelFactory.CreateModel(graphics, assets, build);
        string folder = Path.Combine(Path.GetTempPath(), "modelgen-tangent-" + Guid.NewGuid().ToString("N"));
        try
        {
            ObjWriter.Write(build, folder, "cube");
            BuildObj(folder, "cube");
            using var manager = new ContentManager(content.ServiceProvider, Path.Combine(folder, "bin"));
            VoxelVertex[] mine = Vertices(own.Model.Meshes[0].MeshParts[0]);
            VoxelVertex[] theirs = Vertices(manager.Load<Model>("cube").Meshes[0].MeshParts[0]);
            foreach (VoxelVertex v in mine)
            {
                VoxelVertex match = theirs.First(t => Vector3.DistanceSquared(t.Position, v.Position) < 1e-6f &&
                                                      Vector3.Dot(t.Normal, v.Normal) > 0.99f);
                Check(Vector2.DistanceSquared(match.TextureCoordinate, v.TextureCoordinate) < 1e-4f &&
                      Vector3.Dot(match.Tangent, v.Tangent) > 0.9f && Vector3.Dot(match.Binormal, v.Binormal) > 0.9f,
                    $"tangents match the importer at {v.Position} {v.Normal}: {v.Tangent}/{v.Binormal} " +
                    $"against {match.Tangent}/{match.Binormal}, uv {v.TextureCoordinate}/{match.TextureCoordinate}");
            }
        }
        finally { try { Directory.Delete(folder, true); } catch { /* temp folder */ } }
        GeneratedModelFactory.Dispose(own);
    }

    private static VoxelVertex[] Vertices(ModelMeshPart part)
    {
        var vertices = new VoxelVertex[part.NumVertices];
        Check(part.VertexBuffer.VertexDeclaration.VertexStride == 56, "the importer uses the same vertex layout");
        part.VertexBuffer.GetData(part.VertexOffset * 56, vertices, 0, part.NumVertices, 56);
        return vertices;
    }

    // Task 2.1: an in-memory model is a normal gameobject: deferred frame, normal map, physics triangles.
    private static void InScene(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        ModelBuildResult build = ModelBuilder.Build(Crate());
        ModelDefinition model = GeneratedModelFactory.CreateModel(graphics, assets, build);
        using var normal = new Texture2D(graphics, 2, 2);
        normal.SetData(Enumerable.Repeat(new Color(128, 128, 255), 4).ToArray());
        MaterialEffect mapped = assets.MakeMaterial(Color.White, 0.5f, 0, normalMap: normal);

        ModelDataExtractor.GetVerticesAndIndicesFromModel(model.Model, out Vector3[] vertices, out int[] indices);
        Check(vertices.Length == build.VertexCount && indices.Length == build.TriangleCount * 3, "physics can read the mesh");

        DrawFrame(graphics, content, assets, (model, null), (model, mapped));
        GeneratedModelFactory.Dispose(model);
    }

    private static void DrawFrame(GraphicsDevice graphics, ContentManager content, Assets assets,
        params (ModelDefinition model, MaterialEffect material)[] objects) =>
        DrawFrame(graphics, content, assets, scene =>
        {
            float x = -1.2f;
            foreach (var (model, material) in objects)
            {
                var entity = new BasicEntity(model, material, new Vector3(x, 0, 0), Matrix.Identity, Vector3.One)
                    { IsEnabled = true };
                entity.ApplyTransformation();
                entity.RegisterInLibrary(scene.MeshMaterialLibrary);
                scene.BasicEntities.Add(entity);
                x += 2.4f;
            }
        });

    private static void DrawFrame(GraphicsDevice graphics, ContentManager content, Assets assets,
        Action<MainSceneLogic> fill)
    {
        int oldWidth = GameSettings.g_screenwidth, oldHeight = GameSettings.g_screenheight;
        GameSettings.g_screenwidth = GameSettings.g_screenheight = 256;
        try
        {
            var renderer = new Engine.Renderer.Renderer();
            renderer.Load(content, new ShaderManager(content, graphics));
            renderer.Initialize(graphics, assets);
            var scene = new MainSceneLogic();
            using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
            scene.Initialize(assets, physics, graphics);
            scene.Load(content);
            fill(scene);
            var time = new GameTime(TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(16));
            for (int frame = 0; frame < 3; frame++)
                renderer.Draw(scene.Camera, scene.MeshMaterialLibrary, scene.BasicEntities, scene.Decals,
                    scene.PointLights, scene.DirectionalLights, scene.EnvironmentSample, scene.DebugEntities,
                    default, time, scene.Lighting, scene.ActiveScene.Lighting, scene.ActiveScene);
            graphics.SetRenderTarget(null);
        }
        finally
        {
            GameSettings.g_screenwidth = oldWidth;
            GameSettings.g_screenheight = oldHeight;
        }
    }

    // Task 2.3: import, restart, re-import. Writes into the repo's content and puts it back.
    private static void Import(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string root = AssetImporter.LocateEngineContentRoot();
        string manifest = Path.Combine(root, "Content.mgcb");
        byte[] before = File.ReadAllBytes(manifest);
        const string key = "zz_modelgen_check";
        var importer = new AssetImporter(content, graphics, assets);
        try
        {
            string json = Crate().Replace("\"wooden_crate\"", "\"" + key + "\"");
            ModelImportReport report = GeneratedModelImporter.Import(assets, importer, json, root);
            Check(report.Ok && report.ModelKey == key && !report.Reimported, "the crate imports: " + report.Error);
            CheckMaterials(assets, key, new Color(154, 154, 154));
            Check(GeneratedModelImporter.ReadSpec(root, key) == json, "the source spec is kept with the model");

            var restarted = new Assets();
            restarted.Load(content, graphics);
            Check(restarted.FindModel(key) != null && restarted.HasOwnMaterials(key), "a restart finds the model again");
            CheckMaterials(restarted, key, new Color(154, 154, 154));

            string changed = json.Replace("\"#9A9A9A\"", "\"#3060C0\"").Replace("\"size\": 1.0", "\"size\": 0.6");
            report = GeneratedModelImporter.Import(assets, importer, changed, root);
            Check(report.Ok && report.ModelKey == key && report.Reimported, "a second import keeps the key: " + report.Error);
            CheckMaterials(assets, key, new Color(0x30, 0x60, 0xC0));
            Check(assets.FindModel(key).BoundingBox.Max.Z < 0.7f, "the re-import shows the new size");

            DrawFrame(graphics, content, assets, (assets.FindModel(key), null));
        }
        finally
        {
            assets.UnregisterModel(key);
            importer.DeleteModelContent(key);
            File.WriteAllBytes(manifest, before);
        }
    }

    // Part C, task 12.2: paint is imported as textures, found again after a restart and replaced by a re-import.
    private static void Painted(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string root = AssetImporter.LocateEngineContentRoot();
        string manifest = Path.Combine(root, "Content.mgcb");
        byte[] before = File.ReadAllBytes(manifest);
        const string key = "zz_paint_check";
        var importer = new AssetImporter(content, graphics, assets);
        string dump = Environment.GetEnvironmentVariable("PAINT_DUMP");
        string strokes = Path.Combine(Path.GetTempPath(), "obsidian-paint-" + Guid.NewGuid().ToString("N"));
        try
        {
            // A hand-painted file goes with the model, wherever the editor kept it.
            string file = PaintFiles.Save(strokes, new PaintImage(2, 2, Enumerable.Repeat(Color.Red, 4).ToArray()));
            string handPainted = "{ \"name\": \"" + key + "\", \"parts\": [ { \"name\": \"body\", \"shape\": \"box\", \"paint\": [ " +
                                 "{ \"id\": \"brush\", \"kind\": \"brush\", \"files\": { \"front\": \"" + file + "\" } } ] } ] }";
            ModelImportReport brushed = GeneratedModelImporter.Import(assets, importer, handPainted, root, new[] { strokes });
            Check(brushed.Ok && File.Exists(Path.Combine(root, "GameObjects", "Models", key, key + PaintFiles.FolderExtension, file)),
                "brush files are imported with the model: " + brushed.Error);
            Check(Pixels(BodyTexture(assets, key)).Contains(Color.Red), "and baked into its texture");
            Check(GeneratedModelImporter.Import(assets, importer, handPainted, root).Ok &&
                  Pixels(BodyTexture(assets, key)).Contains(Color.Red), "a re-import finds them in the model's own folder");
            assets.UnregisterModel(key);
            content.UnloadAsset($"GameObjects/Models/{key}/{key}");
            foreach (string texture in GeneratedModelFactory.TextureNames(key)) content.UnloadAsset(texture);
            importer.DeleteModelContent(key);

            foreach (string name in new[] { "chest_default", "chest_pixel" })
            {
                string json = File.ReadAllText(Path.Combine(root, "ModelSpecs", name + ".omodel"));
                using (var renderer = new Engine.Renderer.Helper.ModelPreviewRenderer(graphics))
                {
                    ModelBuildResult build = ModelBuilder.Build(json);
                    renderer.SetModel(GeneratedModelFactory.CreateModel(graphics, assets, build), build, true);
                    foreach (string view in new[] { "iso", "iso_back", "texture_grid" })
                    {
                        byte[] png = renderer.CapturePng(view, 1024);
                        Check(png is { Length: > 1000 }, name + " has a " + view + " picture");
                        if (dump != null) File.WriteAllBytes(Path.Combine(dump, name + "_" + view + ".png"), png);
                    }
                }

                json = json.Replace("\"painted_chest\"", "\"" + key + "\"").Replace("\"pixel_chest\"", "\"" + key + "\"");
                ModelImportReport report = GeneratedModelImporter.Import(assets, importer, json, root);
                Check(report.Ok && report.ModelKey == key, name + " imports: " + report.Error);
                Texture2D first = BodyTexture(assets, key);
                Check(name != "chest_pixel" || Math.Max(first.Width, first.Height) >= 1024, "pixel textures are saved enlarged");
                Color[] pixels = Pixels(first);

                var restarted = new Assets();
                restarted.Load(content, graphics);
                Check(BodyTexture(restarted, key) != null, "a restart binds the textures again");

                // The wood's colour, everywhere it is written.
                string changed = json.Replace("#7E5230", "#3060C0");
                report = GeneratedModelImporter.Import(assets, importer, changed, root);
                Check(report.Ok && report.Reimported, name + " imports again: " + report.Error);
                Check(!Pixels(BodyTexture(assets, key)).SequenceEqual(pixels), "a re-import replaces the textures");
                DrawFrame(graphics, content, assets, (assets.FindModel(key), null));
                assets.UnregisterModel(key);
                content.UnloadAsset($"GameObjects/Models/{key}/{key}");
                foreach (string texture in GeneratedModelFactory.TextureNames(key)) content.UnloadAsset(texture);
                importer.DeleteModelContent(key);
            }
        }
        finally
        {
            assets.UnregisterModel(key);
            importer.DeleteModelContent(key);
            File.WriteAllBytes(manifest, before);
            if (Directory.Exists(strokes)) Directory.Delete(strokes, true);
        }
    }

    private static Texture2D BodyTexture(Assets assets, string key)
    {
        ModelMesh body = assets.FindModel(key).Model.Meshes.First(m => m.Name == "body");
        var material = (MaterialEffect)body.MeshParts[0].Effect;
        Check(material.HasDiffuse && material.HasRoughnessMap && material.HasMetallic, "a painted part has its three maps");
        return material.AlbedoMap;
    }

    private static Color[] Pixels(Texture2D texture)
    {
        var pixels = new Color[texture.Width * texture.Height];
        texture.GetData(pixels);
        return pixels;
    }

    private static void CheckMaterials(Assets assets, string key, Color band)
    {
        ModelMesh[] meshes = assets.FindModel(key).Model.Meshes.ToArray();
        Check(meshes.Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "band", "band_1", "body" }),
            "mesh names survive the content build: " + string.Join(", ", meshes.Select(m => m.Name)));
        var metal = (MaterialEffect)meshes.First(m => m.Name == "band_1").MeshParts[0].Effect;
        var wood = (MaterialEffect)meshes.First(m => m.Name == "body").MeshParts[0].Effect;
        Check(metal.Metallic == 1 && metal.Roughness == 0.35f && wood.Metallic == 0 && wood.Roughness == 0.8f &&
              Vector3.Distance(metal.DiffuseColor, band.ToVector3()) < 0.01f, "each part has its spec material");
    }

    // PLAN.md task 0.2: what the importer does to our OBJ.
    private static void Spike(GraphicsDevice graphics, ContentManager content)
    {
        ModelBuildResult build = ModelBuilder.Build(
            "{\"pivot\":\"origin\",\"materials\":{\"red\":{\"color\":\"#FF0000\"},\"grey\":{\"color\":\"#808080\"}}," +
            "\"parts\":[{\"name\":\"body\",\"shape\":\"box\",\"size\":[1,1,0.9],\"position\":[0,0,0.45],\"material\":\"grey\"}," +
            "{\"name\":\"lid_top\",\"shape\":\"box\",\"size\":[1,1,0.1],\"position\":[0,0,0.95],\"material\":\"red\"}]}");
        string folder = Path.Combine(Path.GetTempPath(), "modelgen-spike-" + Guid.NewGuid().ToString("N"));
        try
        {
            ObjWriter.Write(build, folder, "spike");
            BuildObj(folder, "spike");
            using var manager = new ContentManager(content.ServiceProvider, Path.Combine(folder, "bin"));
            Model model = manager.Load<Model>("spike");

            var all = new List<Vector3>();
            foreach (ModelMesh mesh in model.Meshes)
            {
                foreach (ModelMeshPart part in mesh.MeshParts)
                {
                    int stride = part.VertexBuffer.VertexDeclaration.VertexStride;
                    var elements = part.VertexBuffer.VertexDeclaration.GetVertexElements();
                    int normalOffset = elements.First(e => e.VertexElementUsage == VertexElementUsage.Normal).Offset;
                    var vertices = new byte[part.NumVertices * stride];
                    part.VertexBuffer.GetData(part.VertexOffset * stride, vertices, 0, vertices.Length);
                    var indices = new short[part.PrimitiveCount * 3];
                    part.IndexBuffer.GetData(part.StartIndex * 2, indices, 0, indices.Length);
                    Vector3 Read(int vertex, int offset) => Matrix.Identity is var _
                        ? new Vector3(BitConverter.ToSingle(vertices, vertex * stride + offset),
                            BitConverter.ToSingle(vertices, vertex * stride + offset + 4),
                            BitConverter.ToSingle(vertices, vertex * stride + offset + 8))
                        : default;
                    Matrix bone = mesh.ParentBone.Transform;
                    int agree = 0, disagree = 0;
                    for (int t = 0; t < indices.Length; t += 3)
                    {
                        Vector3 a = Read((ushort)indices[t], 0), b = Read((ushort)indices[t + 1], 0), c = Read((ushort)indices[t + 2], 0);
                        float dot = Vector3.Dot(Vector3.Cross(b - a, c - a), Read((ushort)indices[t], normalOffset));
                        if (dot > 0) agree++; else disagree++;
                    }
                    for (int v = 0; v < part.NumVertices; v++) all.Add(Vector3.Transform(Read(v, 0), bone));
                    var basic = (BasicEffect)part.Effect;
                    Console.WriteLine($"spike: mesh '{mesh.Name}', colour {basic.DiffuseColor}, {part.PrimitiveCount} triangles, " +
                                      $"counter-clockwise {agree}, clockwise {disagree}, bone identity {bone == Matrix.Identity}, " +
                                      $"elements {string.Join(",", elements.Select(e => e.VertexElementUsage))}");
                }
            }
            BoundingBox box = BoundingBox.CreateFromPoints(all);
            Console.WriteLine($"spike: bounds {box.Min} to {box.Max}");
        }
        finally { try { Directory.Delete(folder, true); } catch { /* the content manager may still hold a file */ } }
    }

    private static void BuildObj(string folder, string key)
    {
        File.WriteAllText(Path.Combine(folder, "Content.mgcb"),
            "/outputDir:bin\n/intermediateDir:obj\n/platform:Windows\n/config:\n/profile:HiDef\n/compress:False\n\n" +
            $"#begin {key}.obj\n/importer:FbxImporter\n/processor:ModelProcessor\n" +
            "/processorParam:ColorKeyEnabled=True\n/processorParam:DefaultEffect=BasicEffect\n" +
            "/processorParam:GenerateTangentFrames=True\n/processorParam:SwapWindingOrder=False\n/processorParam:Scale=1\n" +
            $"/build:{key}.obj\n");
        (string exe, string prefix) = AssetImporter.LocateMgcb();
        var start = new ProcessStartInfo(exe, prefix + "/@:Content.mgcb")
        {
            WorkingDirectory = folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
        };
        using Process process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Check(process.ExitCode == 0, "mgcb builds the generated OBJ: " + output + error.Result);
    }
}
