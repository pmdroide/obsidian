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
        Exchange(graphics, content, assets);
        Console.WriteLine("Imported model checks passed");
    }

    // FBX exchange: a written or downloaded file arrives in the engine's space, and never over another model.
    private static void Exchange(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string root = AssetImporter.LocateEngineContentRoot();
        string manifest = Path.Combine(root, "Content.mgcb");
        byte[] before = File.ReadAllBytes(manifest);
        const string figureKey = "zz_fbx_figure", botKey = "zz_fbx_bot", partsKey = "zz_fbx_parts", owned = "zz_fbx_owned",
            rigKey = "zz_fbx_rig", postKey = "zz_fbx_post";
        var importer = new AssetImporter(content, graphics, assets);
        var scene = new MainSceneLogic();
        using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        scene.Initialize(assets, physics, graphics);
        scene.Load(content);
        var bridge = new Engine.Editor.EditorBridge();
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Editor.EditorBridge).GetMethod("Bind", hidden)!.Invoke(bridge, [scene, new EditorLogic(), assets]);
        string Import(string file)
        {
            string? key = null;
            bridge.EnqueueImportModel(file, k => key = k ?? "");
            var timer = Stopwatch.StartNew();
            while (key == null && timer.Elapsed < TimeSpan.FromMinutes(3))
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
            return key ?? "";
        }

        string folder = Path.Combine(Path.GetTempPath(), "obsidian-exchange-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string ownedFolder = Path.Combine(root, "GameObjects", "Models", owned);
        try
        {
            ModelBuildResult figure = ModelBuilder.Build(File.ReadAllText(Path.Combine(root, "ModelSpecs", "figure.omodel")));
            SkinningData rig = GeneratedModelFactory.Skeleton(figure.Bones, figure.Spec.Clips);
            string file = Path.Combine(folder, figureKey + ".fbx");
            FbxWriter.Write(figure, rig, file);
            Check(Import(file) == figureKey, "an exported figure imports");
            BoundingBox box = assets.ImportedSource(figureKey).Bounds(Matrix.Identity), expected = figure.Bounds();
            Check(Vector3.Distance(box.Min, expected.Min) < 0.001f && Vector3.Distance(box.Max, expected.Max) < 0.001f,
                $"it keeps its size and stands up: {box.Min} {box.Max}");
            SkinningData imported = SkinningData.From(assets.FindModel(figureKey).Model);
            Check(imported is { BoneCount: 22 } && imported.RootTransform == Matrix.Identity &&
                  imported.Clips.Select(c => c.Name).OrderBy(n => n).SequenceEqual(new[] { "Idle", "Wave" }),
                "it keeps its bones and clips, with nothing above the root");
            Matrix[] source = Pose(rig, rig.FindClip("Wave"), rig, 0.4f), got = Pose(imported, imported.FindClip("Wave"), imported, 0.4f);
            float worst = 0;
            for (int i = 0; i < rig.BoneCount; i++)
                worst = Math.Max(worst, Vector3.Distance(source[i].Translation, got[imported.FindBone(rig.BoneNames[i])].Translation));
            Check(worst < 0.001f, "Wave poses it as before: " + worst);

            file = Path.Combine(folder, botKey + ".fbx");
            File.Copy(Path.Combine(root, "GameObjects", "Player", "Y Bot.fbx"), file);
            Check(Import(file) == botKey, "a Mixamo character imports");
            box = assets.ImportedSource(botKey).Bounds(Matrix.Identity);
            Check(box.Max.Z - box.Min.Z is > 1.75f and < 1.85f, "a Mixamo character is about 1.8 m tall: " + (box.Max.Z - box.Min.Z));
            SkinningData bot = SkinningData.From(assets.FindModel(botKey).Model);
            SkinningData walking = SkinningData.From(content.Load<Model>("GameObjects/Player/Walking"));
            int hips = Array.FindIndex(bot.BoneNames, n => n.EndsWith("Hips"));
            AnimationClip walk = walking.FindClip("");
            for (int i = 0; i < 10; i++)
            {
                float z = Pose(bot, walk, walking, walk.Duration * i / 10)[hips].Translation.Z;
                Check(z is > 0.85f and < 1.05f, "Walking keeps the hips at their height: " + z);
            }

            file = Path.Combine(folder, partsKey + ".fbx");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "parts.fbx"), file);
            Check(Import(file) == partsKey, "a static file of separate parts imports");
            ImportedModel parts = assets.ImportedSource(partsKey);
            foreach (var (name, min, max) in new[]
                     {
                         ("base", new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, 0.5f, 1)),
                         ("far", new Vector3(2, -0.5f, 1.5f), new Vector3(4, 0.5f, 2.5f)),
                         ("child", new Vector3(2, 0.5f, 1.5f), new Vector3(4, 1.5f, 2.5f)),
                         ("mirror", new Vector3(-3.5f, -0.5f, 0.5f), new Vector3(-2.5f, 0.5f, 1.5f)),
                     })
            {
                var points = parts.Parts.Where(p => p.Mesh.Part == name).SelectMany(p => p.Mesh.Positions).ToList();
                Check(points.Count > 0, "there is a part " + name);
                BoundingBox at = BoundingBox.CreateFromPoints(points);
                Check(Vector3.Distance(at.Min, min) < 0.001f && Vector3.Distance(at.Max, max) < 0.001f,
                    $"'{name}' is where it was in the file: {at.Min} {at.Max}");
            }

            FromBlender(assets, folder, rigKey, postKey, Import, bridge);

            // A key that a generated model owns is never written into.
            Directory.CreateDirectory(ownedFolder);
            string spec = Path.Combine(ownedFolder, owned + ".omodel");
            File.WriteAllText(spec, "{}");
            file = Path.Combine(folder, owned + ".fbx");
            FbxWriter.Write(figure, rig, file);
            Check(Import(file) == owned + "_2" && Directory.GetFiles(ownedFolder).SequenceEqual(new[] { spec }) &&
                  File.ReadAllText(spec) == "{}", "a generated model's folder is left alone");
            Check(Import(file) == owned + "_2", "importing the file again replaces its own import");

            LoadedIntoTheModelEditor(bridge, root, folder, manifest, figureKey);
        }
        finally
        {
            foreach (string key in new[] { figureKey, botKey, partsKey, owned + "_2", rigKey, postKey })
            {
                assets.UnregisterModel(key);
                importer.DeleteModelContent(key);
            }
            if (Directory.Exists(ownedFolder)) Directory.Delete(ownedFolder, true);
            File.WriteAllBytes(manifest, before);
            Directory.Delete(folder, true);
        }
    }

    // Files as Blender writes them (made with Blender 5.2, default FBX settings). rig_two_meshes: a 0.4 x 0.3 x 2 m
    // column of two skinned boxes whose objects are rotated and moved differently, with a bone "root" at the floor and
    // "tip" 1 m above it that bends. static_zup: a 0.2 x 0.4 x 2 m post exported with Z up.
    private static void FromBlender(Assets assets, string folder, string rigKey, string postKey,
        Func<string, string> import, Engine.Editor.EditorBridge bridge)
    {
        var rigBox = new BoundingBox(new Vector3(-0.2f, -0.15f, 0), new Vector3(0.2f, 0.15f, 2));
        var postBox = new BoundingBox(new Vector3(-0.1f, -0.2f, 0), new Vector3(0.1f, 0.2f, 2));
        static bool Same(BoundingBox a, BoundingBox b) =>
            Vector3.Distance(a.Min, b.Min) < 0.001f && Vector3.Distance(a.Max, b.Max) < 0.001f;

        string Copy(string fixture, string key)
        {
            string file = Path.Combine(folder, key + ".fbx");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), file);
            return file;
        }

        string rigFile = Copy("rig_two_meshes.fbx", rigKey);
        Check(import(rigFile) == rigKey, "a Blender rig with rotated meshes imports");
        BoundingBox box = assets.ImportedSource(rigKey).Bounds(Matrix.Identity);
        Check(Same(box, rigBox), $"its meshes are where Blender had them: {box.Min} {box.Max}");
        SkinningData rig = SkinningData.From(assets.FindModel(rigKey).Model);
        int tip = rig.FindBone("tip");
        Vector3 at = Pose(rig, null, rig, 0)[tip].Translation;
        Check(Vector3.Distance(at, Vector3.UnitZ) < 0.001f, "its tip bone is 1 m up: " + at);
        AnimationClip bend = rig.FindClip("");
        for (int i = 0; i < 5; i++)
        {
            at = Pose(rig, bend, rig, bend.Duration * i / 4)[tip].Translation;
            Check(Vector3.Distance(at, Vector3.UnitZ) < 0.001f, "bending does not stretch the bone: " + at);
        }

        // A file with one static mesh, the way Import builds every new FBX.
        string postFile = Copy("static_zup.fbx", postKey);
        Check(import(postFile) == postKey, "a static Z-up file imports");
        box = assets.ImportedSource(postKey).Bounds(Matrix.Identity);
        Check(Same(box, postBox), $"it stands up: {box.Min} {box.Max}");

        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var (file, expected) in new[] { (rigFile, rigBox), (postFile, postBox) })
        {
            ConvertedModel? loaded = null;
            string? error = null;
            bridge.EnqueueReadModelFile(file, Path.Combine(folder, "blender" + PaintFiles.FolderExtension),
                (model, failed) => (loaded, error) = (model, failed ?? ""));
            var timer = Stopwatch.StartNew();
            while (error == null && timer.Elapsed < TimeSpan.FromMinutes(3))
            {
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
                Thread.Sleep(5);
            }
            Check(loaded != null, "it loads into the Model Editor: " + error);
            ModelBuildResult build = ModelBuilder.Build(loaded!.Text);
            Check(build.Ok && Same(build.Bounds(), expected), $"loaded, it keeps its size and stands up: {build.Bounds().Min} {build.Bounds().Max}");
        }
    }

    // Load in the Model Editor: the file becomes an ordinary document that moves as the file did.
    private static void LoadedIntoTheModelEditor(Engine.Editor.EditorBridge bridge, string root, string folder,
        string manifest, string figureKey)
    {
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        byte[] before = File.ReadAllBytes(manifest);
        string[] Temps() => Directory.GetDirectories(Path.GetTempPath(), "obsidian-load-*");
        int temps = Temps().Length;

        ConvertedModel Wait(Action<Action<ConvertedModel, string>> start)
        {
            ConvertedModel? result = null;
            string? error = null;
            start((model, failed) => (result, error) = (model, failed ?? ""));
            var timer = Stopwatch.StartNew();
            while (error == null && timer.Elapsed < TimeSpan.FromMinutes(3))
            {
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
                Thread.Sleep(5);
            }
            Check(result != null, "the file loads: " + error);
            return result!;
        }
        string side = Path.Combine(folder, "side" + PaintFiles.FolderExtension);
        ConvertedModel Load(string file) => Wait(done => bridge.EnqueueReadModelFile(file, side, done));
        ModelBuildResult Built(ConvertedModel model)
        {
            ModelBuildResult build = ModelBuilder.Build(model.Text);
            Check(build.Ok, "the loaded document builds: " + string.Join("; ", build.Errors));
            return build;
        }

        // The exported figure comes back the same size, with the same weights, moving the same way.
        ModelBuildResult figure = ModelBuilder.Build(File.ReadAllText(Path.Combine(root, "ModelSpecs", "figure.omodel")));
        ConvertedModel loaded = Load(Path.Combine(folder, figureKey + ".fbx"));
        ModelBuildResult back = Built(loaded);
        Check(Vector3.Distance(back.Bounds().Min, figure.Bounds().Min) < 0.001f &&
              Vector3.Distance(back.Bounds().Max, figure.Bounds().Max) < 0.001f, "a loaded figure keeps its size: " + loaded.Summary);
        SameMotion(figure, back, "Wave", 0.001f, 0.01f);

        // Changing it and reading it back is the same text, and twice the size is twice the size.
        var json = (System.Text.Json.Nodes.JsonObject)System.Text.Json.Nodes.JsonNode.Parse(loaded.Text)!;
        Check(ModelTransform.Applies(json), "a loaded model can be scaled");
        foreach (var (key, value) in ModelTransform.Apply(json, 2, Vector3.Zero, side).ToList())
            json[key] = value!.DeepClone();
        ModelBuildResult doubled = ModelBuilder.Build(json.ToJsonString());
        Check(doubled.Ok && Math.Abs(doubled.Bounds().Max.Z - back.Bounds().Max.Z * 2) < 0.002f, "scaling it doubles it");

        Built(Wait(done => bridge.EnqueueMakeEditable(figureKey, null, side, done)));

        // A downloaded clip moves its joints where the file did.
        string walkingFile = Path.Combine(root, "GameObjects", "Player", "Walking.fbx");
        ModelBuildResult walking = Built(Load(walkingFile));
        Check(walking.Spec.Clips.Count > 0 && walking.Bones.Count > 20, "Walking brings its skeleton and clip");

        // Paint comes across as a picture on each painted part.
        ModelBuildResult chest = ModelBuilder.Build(File.ReadAllText(Path.Combine(root, "ModelSpecs", "chest_pixel.omodel")));
        string chestFile = Path.Combine(folder, "chest.fbx");
        FbxWriter.Write(chest, null, chestFile);
        ModelBuildResult painted = Built(Load(chestFile));
        PaintImages? images = painted.Textures(new[] { side }), original = chest.Textures();
        Check(images != null && original != null, "a painted model keeps its pictures");
        Check(Vector3.Distance(painted.Bounds().Min, chest.Bounds().Min) < 0.001f &&
              Vector3.Distance(painted.Bounds().Max, chest.Bounds().Max) < 0.001f, "a loaded static model stands the same way");
        Check(Matching(chest, original!, painted, images!) >= 90, "the picture lands where it was painted");

        Check(File.ReadAllBytes(manifest).SequenceEqual(before), "loading leaves Content.mgcb alone");
        Check(Temps().Length == temps, "loading leaves no temporary folder");
    }

    private static Vector3[] Skinned(GenMesh mesh, SkinningData skeleton, Matrix[] pose) =>
        mesh.Positions.Select((p, v) =>
        {
            Vector4 w = mesh.BoneWeights[v];
            var result = Vector3.Zero;
            for (int k = 0; k < 4; k++)
            {
                int bone = mesh.BoneIndices[v * 4 + k];
                float weight = k == 0 ? w.X : k == 1 ? w.Y : k == 2 ? w.Z : w.W;
                if (weight > 0) result += weight * Vector3.Transform(p, skeleton.InverseBindPose[bone] * pose[bone]);
            }
            return result;
        }).ToArray();

    private static void SameMotion(ModelBuildResult source, ModelBuildResult loaded, string clip, float metres, float weights)
    {
        SkinningData a = GeneratedModelFactory.Skeleton(source.Bones, source.Spec.Clips),
            b = GeneratedModelFactory.Skeleton(loaded.Bones, loaded.Spec.Clips);
        static (int, int, int) At(Vector3 p) => ((int)MathF.Round(p.X * 500), (int)MathF.Round(p.Y * 500), (int)MathF.Round(p.Z * 500));
        foreach (float time in new[] { 0.2f, 0.4f, 0.9f })
        {
            var expected = new Dictionary<(int, int, int), List<(Vector3 rest, Vector3 posed, GenMesh mesh, int vertex)>>();
            Matrix[] pose = Pose(a, a.FindClip(clip), a, time);
            foreach (GenMesh mesh in source.Meshes)
            {
                Vector3[] posed = Skinned(mesh, a, pose);
                for (int v = 0; v < posed.Length; v++)
                {
                    if (!expected.TryGetValue(At(mesh.Positions[v]), out var list)) expected[At(mesh.Positions[v])] = list = new();
                    list.Add((mesh.Positions[v], posed[v], mesh, v));
                }
            }
            pose = Pose(b, b.FindClip(clip), b, time);
            foreach (GenMesh mesh in loaded.Meshes)
            {
                Vector3[] posed = Skinned(mesh, b, pose);
                for (int v = 0; v < posed.Length; v++)
                {
                    float best = float.MaxValue, off = float.MaxValue;
                    var (x, y, z) = At(mesh.Positions[v]);
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!expected.TryGetValue((x + dx, y + dy, z + dz), out var list)) continue;
                        foreach (var one in list)
                        {
                            float distance = Vector3.Distance(one.posed, posed[v]);
                            if (distance >= best || Vector3.Distance(one.rest, mesh.Positions[v]) > 0.001f) continue;
                            best = distance;
                            off = 0;
                            for (int bone = 0; bone < loaded.Bones.Count; bone++)
                            {
                                int there = a.FindBone(loaded.Bones[bone].Name);
                                off = Math.Max(off, Math.Abs(RigWeights.WeightOf(mesh, v, bone) -
                                                             RigWeights.WeightOf(one.mesh, one.vertex, there)));
                            }
                        }
                    }
                    Check(best < metres, $"'{mesh.Part}' moves as before at {time} s: {best}");
                    Check(off < weights, $"'{mesh.Part}' keeps its weights: {off}");
                }
            }
        }
    }

    // Of 100 places on the surface, how many have the colour they had.
    private static int Matching(ModelBuildResult source, PaintImages sourceImages, ModelBuildResult loaded, PaintImages images)
    {
        static IEnumerable<(Vector3 at, Vector2 uv)> Middles(ModelBuildResult build) => build.Meshes.SelectMany(m =>
            Enumerable.Range(0, m.Indices.Length / 3).Select(t =>
            {
                int i = m.Indices[t * 3], j = m.Indices[t * 3 + 1], k = m.Indices[t * 3 + 2];
                // Not the middle, which in a model of squares falls on pixel edges. The corners are put in one order first,
                // as the file may start a triangle at another one.
                var order = new[] { i, j, k }.OrderBy(v => MathF.Round(m.Positions[v].X, 3))
                    .ThenBy(v => MathF.Round(m.Positions[v].Y, 3)).ThenBy(v => MathF.Round(m.Positions[v].Z, 3)).ToArray();
                (i, j, k) = (order[0], order[1], order[2]);
                return (m.Positions[i] * 0.527f + m.Positions[j] * 0.312f + m.Positions[k] * 0.161f,
                    m.Uvs[i] * 0.527f + m.Uvs[j] * 0.312f + m.Uvs[k] * 0.161f);
            }));
        static Color Sample(PaintImages image, Vector2 uv) =>
            image.Base[Math.Clamp((int)(uv.Y * image.Height), 0, image.Height - 1) * image.Width +
                       Math.Clamp((int)(uv.X * image.Width), 0, image.Width - 1)];

        var was = Middles(source).ToList();
        var now = Middles(loaded).ToList();
        int good = 0;
        for (int n = 0; n < 100; n++)
        {
            var (at, uv) = now[n * now.Count / 100];
            var near = was.Where(w => Vector3.DistanceSquared(w.at, at) < 1e-6f).ToList();
            Color color = Sample(images, uv);
            if (near.Any(w =>
                {
                    Color expected = Sample(sourceImages, w.uv);
                    return Math.Abs(expected.R - color.R) + Math.Abs(expected.G - color.G) + Math.Abs(expected.B - color.B) < 40;
                })) good++;
        }
        Console.WriteLine($"  picture: {good} of 100 places match");
        return good;
    }

    private static Matrix[] Pose(SkinningData skeleton, AnimationClip clip, SkinningData clipSkeleton, float time)
    {
        var player = new AnimationPlayer(skeleton);
        player.SetClip(clip, clipSkeleton);
        player.Evaluate(time);
        return player.BoneTransforms;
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
