using System.Diagnostics;
using Engine.Animation;
using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

// Phase 7: imported models. Writes into Engine/Content under a zz_ key and puts it back.
internal static class ImportedChecks
{
    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Imported check failed: " + what);
    }

    public static void Run(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        Skeleton(graphics, content, assets);
        Rig(graphics, content, assets);
        Console.WriteLine("Imported model checks passed");
    }

    // 7.1: an FBX keeps the skeleton and clips it brings, also one imported before that was so.
    private static void Skeleton(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string root = AssetImporter.LocateEngineContentRoot();
        string manifest = Path.Combine(root, "Content.mgcb");
        byte[] before = File.ReadAllBytes(manifest);
        const string key = "zz_fbx_check", old = "zz_old_check";
        var importer = new AssetImporter(content, graphics, assets);
        var scene = new MainSceneLogic();
        using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        scene.Initialize(assets, physics, graphics);
        scene.Load(content);
        var bridge = new Engine.Editor.EditorBridge();
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Editor.EditorBridge).GetMethod("Bind", hidden)!.Invoke(bridge, [scene, new EditorLogic(), assets]);

        // Its own folder: the importer copies every texture beside a model.
        string folder = Path.Combine(Path.GetTempPath(), "obsidian-fbx-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string source = Path.Combine(folder, "bot.fbx");
        File.Copy(Path.Combine(root, "GameObjects", "Player", "Y Bot.fbx"), source);
        try
        {
            Check(importer.ImportFbx(source, key, out _) == key, "a Mixamo character imports");
            ModelDefinition definition = assets.FindModel(key);
            Check(SkinningData.From(definition.Model) is { BoneCount: > 50 } own && own.Clips.Length > 0, "with its skeleton and clip");

            var entity = new BasicEntity(definition, null, Vector3.Zero, Matrix.Identity, Vector3.One)
                { IsEnabled = true, Name = "imported" };
            foreach (string clip in new[] { "", "GameObjects/Player/Walking" })
            {
                var animator = new AnimatorComponent { ClipSource = clip, InPlace = true };
                animator.OnStart(entity);
                animator.OnUpdate(entity, new GameTime(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.3)));
                Check(animator.IsPlaying, clip.Length == 0 ? "it plays its own clip" : "it retargets Walking");
                animator.OnStop();
            }
            Check(RagdollRig.For(definition.Model, RagdollSkeletonType.Auto) != null, "it can be a ragdoll");

            var restarted = new Assets();
            restarted.Load(content, graphics);
            Check(SkinningData.From(restarted.FindModel(key)?.Model) is { BoneCount: > 50 }, "and keeps it after a restart");

            // As it was imported before skeletons were kept.
            importer.FbxProcessor = "ModelProcessor";
            Check(importer.ImportFbx(source, old, out _) == old && SkinningData.From(assets.FindModel(old).Model) == null,
                "the old way loses the skeleton");
            var placed = new BasicEntity(assets.FindModel(old), null, new Vector3(1, 2, 3), Matrix.Identity, Vector3.One)
                { IsEnabled = true, Name = "placed" };
            placed.RegisterInLibrary(scene.MeshMaterialLibrary);
            scene.BasicEntities.Add(placed);
            int id = placed.Id;
            bridge.EnqueueReimportWithSkeleton(old);
            var timer = Stopwatch.StartNew();
            while (SkinningData.From(assets.FindModel(old)?.Model) == null && timer.Elapsed < TimeSpan.FromMinutes(3))
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
            BasicEntity rebuilt = scene.BasicEntities.Single(e => e.Name == "placed");
            Check(rebuilt.Id == id && rebuilt.Position == new Vector3(1, 2, 3) && SkinningData.From(rebuilt.Model) != null &&
                  rebuilt.ModelDefinition == assets.FindModel(old),
                "Re-import with Skeleton brings it back and keeps the placed instance");
            Check(!importer.ReimportWithSkeleton(old, out string twice) && twice.Contains("already"), "once is enough");
        }
        finally
        {
            foreach (string imported in new[] { key, old })
            {
                assets.UnregisterModel(imported);
                importer.DeleteModelContent(imported);
            }
            File.WriteAllBytes(manifest, before);
            Directory.Delete(folder, true);
        }
    }

    // 7.2 and 7.3: a static OBJ of the sample figure is rigged by its .rig and walks.
    private static void Rig(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string root = AssetImporter.LocateEngineContentRoot();
        string manifest = Path.Combine(root, "Content.mgcb");
        byte[] before = File.ReadAllBytes(manifest);
        const string key = "zz_static_check";
        var importer = new AssetImporter(content, graphics, assets);
        var scene = new MainSceneLogic();
        using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        scene.Initialize(assets, physics, graphics);
        scene.Load(content);
        var bridge = new Engine.Editor.EditorBridge();
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Editor.EditorBridge).GetMethod("Bind", hidden)!.Invoke(bridge, [scene, new EditorLogic(), assets]);
        void Drain(Func<bool> done)
        {
            var timer = Stopwatch.StartNew();
            while (!done() && timer.Elapsed < TimeSpan.FromMinutes(3))
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
        }

        string folder = Path.Combine(Path.GetTempPath(), "obsidian-obj-check-" + Guid.NewGuid().ToString("N"));
        ModelBuildResult figure = ModelBuilder.Build(File.ReadAllText(Path.Combine(root, "ModelSpecs", "figure.omodel")));
        string obj = ObjWriter.Write(figure, folder, key);
        try
        {
            Check(importer.ImportFbx(obj, key, out _) == key, "a static OBJ imports");
            ModelDefinition definition = assets.FindModel(key);
            var placed = new BasicEntity(definition, null, Vector3.Zero, Matrix.Identity, Vector3.One)
                { IsEnabled = true, Name = "static" };
            placed.RegisterInLibrary(scene.MeshMaterialLibrary);
            scene.BasicEntities.Add(placed);
            BoundingBox size = definition.BoundingBox;

            ImportedModel source = assets.ImportedSource(key);
            Check(source is { Skeleton: null } && source.Parts.Count > 0 && source.Meshes.Distinct().Count() == source.Meshes.Count,
                "its meshes are read");

            // The document: a preset, a bone list and a clip, by the same operations a generated model has.
            var document = new SpecDocument(new RigFileAdapter(source), RigFile.Template(key));
            string mesh = source.Meshes[0];
            var applied = document.Apply(document.Revision, System.Text.Json.Nodes.JsonNode.Parse(
                "[{\"op\":\"rig\",\"action\":\"preset\",\"preset\":\"humanoid\"}," +
                "{\"op\":\"add\",\"item\":{\"name\":" + System.Text.Json.JsonSerializer.Serialize(mesh) + ",\"bones\":[\"mixamorig:Hips\"]}}," +
                "{\"op\":\"clip\",\"action\":\"add\",\"id\":\"Nod\"}]")!.AsArray(), "check", "rig");
            Check(applied.Ok, "a preset, a bone list and a clip are accepted: " + string.Join("; ", applied.Errors));
            ModelBuildResult build = RigFile.Build(document.Text, source);
            Check(build.Ok && build.Bones.Count == 22 && build.Meshes.All(m => m.BoneWeights != null), "they build with weights");
            var wrong = RigFile.Build(document.Text.Replace("\"version\": 1", "\"version\": 2"), source);
            Check(!wrong.Ok, "another version is an error");

            ModelImportReport? report = null;
            bridge.EnqueueImportGeneratedModel(document.Text, r => report = r);
            Drain(() => report != null);
            Check(report is { Ok: true }, "the rig saves: " + report?.Error);
            BasicEntity rebuilt = scene.BasicEntities.Single(e => e.Name == "static");
            Check(SkinningData.From(rebuilt.Model) is { BoneCount: 22 } && rebuilt.Id == placed.Id &&
                  definition.BoundingBox == size, "the placed instance is rigged, keeps its ID and size");

            var animator = new AnimatorComponent { ClipSource = "GameObjects/Player/Walking", InPlace = true };
            animator.OnStart(rebuilt);
            animator.OnUpdate(rebuilt, new GameTime(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.3)));
            Check(animator.IsPlaying && animator.Player.IsRetargeted, "and walks");
            animator.OnStop();

            // An assistant opens the same rig over MCP.
            var service = new Anvil.Mcp.EditorAutomationService();
            service.AttachBridge(bridge);
            service.Start();
            service.ReadOnly = false;
            var tools = new Anvil.Mcp.Tools.ModelTools(service);
            var call = tools.Open("imported-open", modelKey: key);
            Drain(() => call.IsCompleted);
            string reply = ((ModelContextProtocol.Protocol.TextContentBlock)call.Result.Content[0]).Text;
            Check(reply.Contains("\"kind\":\"rig\"") && reply.Contains("\"ownSkeleton\":false"), "models_open opens its rig: " + reply);
            var picture = tools.Preview(default, modelKey: key, views: new[] { "rig" }, size: 256);
            Drain(() => picture.IsCompleted);
            Check(picture.Result.Content.Any(c => c is ModelContextProtocol.Protocol.ImageContentBlock), "and pictures it");
            int placedCount = -1;
            bridge.EnqueueCountInstances(key, n => placedCount = n);
            Drain(() => placedCount >= 0);
            Check(placedCount == 1, "placed gameobjects are counted");
            service.Stop(detach: true);

            var restarted = new Assets();
            restarted.Load(content, graphics);
            Check(SkinningData.From(restarted.FindModel(key)?.Model) is { BoneCount: 22 } again && again.FindClip("Nod") != null,
                "the rig is there after a restart");

            // A newer file under the same key keeps the rig.
            string newer = null;
            bridge.EnqueueImportModel(obj, k => newer = k ?? "");
            Drain(() => newer != null);
            Check(newer == key && SkinningData.From(assets.FindModel(key).Model) is { BoneCount: 22 } &&
                  SkinningData.From(scene.BasicEntities.Single(e => e.Name == "static").Model) != null,
                "a newer file keeps the key, the rig and the instance: " + newer);

            // One that no longer fits is left off.
            File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "Content", "GameObjects", "Models", key, key + ".rig"),
                document.Text.Replace(mesh, "gone"));
            assets.ApplyRig(key);
            Check(SkinningData.From(assets.FindModel(key).Model) == null, "a rig for meshes that are gone loads static");
        }
        finally
        {
            assets.UnregisterModel(key);
            importer.DeleteModelContent(key);
            File.WriteAllBytes(manifest, before);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }
}
