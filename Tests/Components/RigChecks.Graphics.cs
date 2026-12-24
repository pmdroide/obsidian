using Engine.Animation;
using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Physics;
using Engine.Recources;
using Engine.Recources.ModelGeneration;
using System.Diagnostics;
using Engine.Renderer.Helper;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Graphics.PackedVector;

/// <summary>Checks for rigging and animation in the Model Editor that need a GPU (Docs/Research/RigEditor/PLAN.md).</summary>
internal static partial class ModelGenChecks
{
    private const string WalkingPath = "GameObjects/Player/Walking";

    // Task 0.2: a skinned model made by hand, without the pipeline, walks with the Mixamo clip.
    private static void RigSpike(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string[] names = { "mixamorig:Hips", "mixamorig:Spine", "mixamorig:LeftUpLeg", "mixamorig:LeftLeg" };
        int[] parents = { -1, 0, 0, 2 };
        Vector3[] joints = { new(0, 0, 0.93f), new(0, 0, 1.03f), new(0.1f, 0, 0.91f), new(0.1f, 0, 0.5f) };
        Vector3[] tails = { new(0, 0, 1.03f), new(0, 0, 1.45f), new(0.1f, 0, 0.5f), new(0.1f, 0, 0.08f) };

        var skeleton = new SkinningData
        {
            BoneNames = names,
            ParentIndices = parents,
            BindPose = new Matrix[names.Length],
            InverseBindPose = new Matrix[names.Length],
        };
        var vertices = new List<SkinnedVertex>();
        var indices = new List<ushort>();
        for (int b = 0; b < names.Length; b++)
        {
            Vector3 local = parents[b] < 0 ? joints[b] : joints[b] - joints[parents[b]];
            skeleton.BindPose[b] = Matrix.CreateTranslation(local);
            skeleton.InverseBindPose[b] = Matrix.CreateTranslation(-joints[b]);
            SpikeBox(vertices, indices, (joints[b] + tails[b]) / 2, new Vector3(0.12f, 0.12f, MathF.Abs(tails[b].Z - joints[b].Z)), (byte)b);
        }

        using var vertexBuffer = new VertexBuffer(graphics, SkinnedVertex.Declaration, vertices.Count, BufferUsage.None);
        vertexBuffer.SetData(vertices.ToArray());
        using var indexBuffer = new IndexBuffer(graphics, IndexElementSize.SixteenBits, indices.Count, BufferUsage.None);
        indexBuffer.SetData(indices.ToArray());
        Check(System.Runtime.CompilerServices.Unsafe.SizeOf<SkinnedVertex>() == 76, "a skinned vertex is 76 bytes");

        var root = new ModelBone { Name = "root", Transform = Matrix.Identity, ModelTransform = Matrix.Identity, Index = 0 };
#pragma warning disable CS0618
        var part = new ModelMeshPart
#pragma warning restore CS0618
        {
            VertexBuffer = vertexBuffer, IndexBuffer = indexBuffer, NumVertices = vertices.Count, PrimitiveCount = indices.Count / 3,
        };
        var mesh = new ModelMesh(graphics, new List<ModelMeshPart> { part })
        {
            Name = "body", ParentBone = root, BoundingSphere = new BoundingSphere(new Vector3(0, 0, 0.8f), 1.5f),
        };
        var model = new Model(graphics, new List<ModelBone> { root }, new List<ModelMesh> { mesh }) { Tag = skeleton };
        using MaterialEffect material = assets.MakeMaterial(Color.White, 0.6f, 0);
        part.Effect = material;
        var definition = new ModelDefinition(model, new BoundingBox(new Vector3(-0.2f, -0.2f, 0), new Vector3(0.2f, 0.2f, 1.5f)));

        using (var skin = new SkinnedMeshInstance(graphics, model))
            Check(skin.HasSkinnedBuffers, "a hand-built model is skinnable");

        Model walking = content.Load<Model>(WalkingPath);
        SkinningData source = SkinningData.From(walking);
        AnimationClip clip = source.FindClip("");
        var player = new AnimationPlayer(skeleton) { InPlace = true };
        player.SetClip(clip, source);
        float minHip = float.MaxValue, maxHip = float.MinValue, minBend = float.MaxValue, maxBend = float.MinValue;
        float maxSide = 0;
        for (int i = 0; i <= 30; i++)
        {
            player.Evaluate(clip.Duration * i / 30f);
            foreach (Matrix bone in player.BoneTransforms)
                Check(float.IsFinite(bone.Translation.LengthSquared()), "bone positions stay finite");
            Vector3 hips = player.BoneTransforms[0].Translation;
            minHip = Math.Min(minHip, hips.Z);
            maxHip = Math.Max(maxHip, hips.Z);
            maxSide = Math.Max(maxSide, MathF.Abs(hips.X));
            Vector3 thigh = Vector3.Normalize(player.BoneTransforms[3].Translation - player.BoneTransforms[2].Translation);
            Vector3 shin = Vector3.Normalize(Vector3.TransformNormal(new Vector3(0, 0, -1), player.BoneTransforms[3]));
            float bend = MathHelper.ToDegrees(MathF.Acos(Math.Clamp(Vector3.Dot(thigh, shin), -1, 1)));
            minBend = Math.Min(minBend, bend);
            maxBend = Math.Max(maxBend, bend);
        }
        Console.WriteLine($"rig spike: hips {minHip:0.###}..{maxHip:0.###} m high, {maxSide:0.###} m aside, knee {minBend:0.#}..{maxBend:0.#} degrees; " +
                          $"root transforms {source.RootTransform}");
        Check(minHip > 0.7f && maxHip < 1.2f && maxSide < 0.15f, "the hips stay upright over the walk");
        Check(maxBend - minBend > 30, "the knee turns over the clip");

        SpikeScene(graphics, content, assets, definition);
    }

    // The Animator drives it in a real frame: G-buffer and shadow passes.
    private static void SpikeScene(GraphicsDevice graphics, ContentManager content, Assets assets, ModelDefinition definition)
    {
        DrawFrame(graphics, content, assets, scene =>
        {
            var entity = new BasicEntity(definition, null, Vector3.Zero, Matrix.Identity, Vector3.One) { IsEnabled = true };
            entity.AddComponent(new AnimatorComponent { ClipSource = WalkingPath, InPlace = true });
            entity.ApplyTransformation();
            entity.RegisterInLibrary(scene.MeshMaterialLibrary);
            scene.BasicEntities.Add(entity);
            var animator = entity.GetComponent<AnimatorComponent>();
            animator.OnStart(entity);
            animator.OnUpdate(entity, new GameTime(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.3)));
            Check(animator.IsPlaying && entity.WorldTransform.Skin != null, "the Animator plays on a hand-built model");
        });
    }

    private static void SpikeBox(List<SkinnedVertex> vertices, List<ushort> indices, Vector3 centre, Vector3 size, byte bone)
    {
        Vector3 half = size / 2;
        foreach (Vector3 normal in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ })
        {
            Vector3 u = normal.X != 0 ? Vector3.UnitY : Vector3.UnitX;
            Vector3 v = Vector3.Cross(normal, u);
            int first = vertices.Count;
            foreach ((float a, float b) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
                vertices.Add(new SkinnedVertex
                {
                    Position = centre + (normal + u * a + v * b) * half,
                    Normal = normal,
                    Tangent = u,
                    Binormal = v,
                    TextureCoordinate = new Vector2(a, b),
                    BlendIndices = new Byte4(bone, 0, 0, 0),
                    BlendWeight = new Vector4(1, 0, 0, 0),
                });
            // Clockwise seen from outside, like the engine's models.
            foreach (int i in new[] { 0, 2, 1, 0, 3, 2 }) indices.Add((ushort)(first + i));
        }
    }
}

// Tasks 2.1 and 2.2: rigged builds, import, restart and re-import with a placed instance.
internal static partial class ModelGenChecks
{
    private static string Figure() => File.ReadAllText(SamplePath("figure"));

    private static void RigBuild(GraphicsDevice graphics, Assets assets)
    {
        ModelBuildResult build = ModelBuilder.Build(Figure());
        Check(build.Ok, "the figure builds");

        foreach (bool preview in new[] { false, true })
        {
            ModelDefinition model = GeneratedModelFactory.CreateModel(graphics, assets, build, preview: preview);
            SkinningData skeleton = SkinningData.From(model.Model);
            Check(skeleton != null && skeleton.BoneCount == 22, "a rigged build has its skeleton");
            Check(model.Model.Meshes.Count == (preview ? build.Meshes.Count : build.Meshes.Select(m => m.Material).Distinct().Count()),
                "the preview keeps one mesh per part, otherwise one per material");

            var identity = Enumerable.Repeat(Matrix.Identity, skeleton.BoneCount).ToArray();
            var buffers = model.Model.Meshes.SelectMany(m => m.MeshParts).Select(p => p.VertexBuffer).ToList();
            using (var skin = new SkinnedMeshInstance(graphics, model.Model))
            {
                Check(skin.HasSkinnedBuffers, "and can be skinned");
                skin.Update(identity);
                foreach (VertexBuffer buffer in buffers)
                {
                    var source = new SkinnedVertex[buffer.VertexCount];
                    buffer.GetData(source);
                    byte[] posed = skin.PosedVertexData(buffer);
                    for (int v = 0; v < source.Length; v++)
                        Check(Vector3.Distance(source[v].Position, new Vector3(BitConverter.ToSingle(posed, v * 76),
                                  BitConverter.ToSingle(posed, v * 76 + 4), BitConverter.ToSingle(posed, v * 76 + 8))) < 1e-4f,
                            "the bind pose is the model as built");
                }
            }
            GeneratedModelFactory.Dispose(model);
            Check(buffers.All(b => b.IsDisposed), "dispose frees the buffers");
        }

        ModelDefinition plain = GeneratedModelFactory.CreateModel(graphics, assets, ModelBuilder.Build(Crate()));
        VertexBuffer first = plain.Model.Meshes[0].MeshParts[0].VertexBuffer;
        Check(SkinningData.From(plain.Model) == null && first.VertexDeclaration.VertexStride == 56, "a static model stays static");
        GeneratedModelFactory.Dispose(plain);
        Check(first.IsDisposed, "and is freed too");
    }

    private static void RigImport(GraphicsDevice graphics, ContentManager content, Assets assets)
    {
        string root = AssetImporter.LocateEngineContentRoot();
        string manifest = Path.Combine(root, "Content.mgcb");
        byte[] before = File.ReadAllBytes(manifest);
        const string key = "zz_rig_check";
        var importer = new AssetImporter(content, graphics, assets);
        var scene = new MainSceneLogic();
        using var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        scene.Initialize(assets, physics, graphics);
        scene.Load(content);
        var bridge = new Engine.Editor.EditorBridge();
        var hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Editor.EditorBridge).GetMethod("Bind", hidden)!.Invoke(bridge, [scene, new EditorLogic(), assets]);

        ModelImportReport Import(string json)
        {
            ModelImportReport? report = null;
            bridge.EnqueueImportGeneratedModel(json, r => report = r);
            var timer = Stopwatch.StartNew();
            while (report == null && timer.Elapsed < TimeSpan.FromMinutes(3))
                typeof(Engine.Editor.EditorBridge).GetMethod("DrainAndPublish", hidden)!.Invoke(bridge, null);
            Check(report is { Ok: true }, "the figure imports: " + report?.Error);
            return report!;
        }

        try
        {
            string json = Figure().Replace("\"name\": \"figure\"", "\"name\": \"" + key + "\"");
            Import(json);
            ModelDefinition definition = assets.FindModel(key);
            Check(SkinningData.From(definition.Model) is { BoneCount: 22 } &&
                  GeneratedModelFactory.FindSkeleton(definition.AssetPath) == definition.Model, "the import has a skeleton");

            var restarted = new Assets();
            restarted.Load(content, graphics);
            Check(SkinningData.From(restarted.FindModel(key)?.Model) is { BoneCount: 22 } again && again.FindClip("Wave") != null &&
                  again.FindClip("Idle") != null, "and after a restart, with its clips");

            var entity = new BasicEntity(definition, null, Vector3.Zero, Matrix.Identity, Vector3.One)
                { IsEnabled = true, Name = "walker" };
            entity.AddComponent(new AnimatorComponent { ClipSource = WalkingPath, InPlace = true });
            entity.ApplyTransformation();
            entity.RegisterInLibrary(scene.MeshMaterialLibrary);
            scene.BasicEntities.Add(entity);
            var turned = Quaternion.CreateFromAxisAngle(Vector3.UnitX, 0.4f);
            entity.BonePose.Load(new Dictionary<string, Quaternion> { ["mixamorig:Head"] = turned });
            int id = entity.Id;
            VertexBuffer old = definition.Model.Meshes[0].MeshParts[0].VertexBuffer;

            Import(json.Replace("\"=h*0.82\"", "\"=h*0.83\""));
            BasicEntity rebuilt = scene.BasicEntities.Single(e => e.Name == "walker");
            SkinningData skeleton = SkinningData.From(rebuilt.Model);
            Check(rebuilt.Id == id && skeleton != null && rebuilt.GetComponent<AnimatorComponent>() != null &&
                  Math.Abs(rebuilt.BonePose.Get(skeleton, skeleton.FindBone("mixamorig:Head")).X - turned.X) < 1e-4f &&
                  old.IsDisposed, "a re-import keeps the instance's ID, Animator and pose, and frees the old buffers");
            var animator = rebuilt.GetComponent<AnimatorComponent>();
            animator.OnStart(rebuilt);
            animator.OnUpdate(rebuilt, new GameTime(TimeSpan.FromSeconds(0.3), TimeSpan.FromSeconds(0.3)));
            Check(animator.IsPlaying && animator.Player.IsRetargeted, "and it walks");
            animator.OnStop();

            // The clip made in the Model Editor, blended in from the shared walk.
            animator = new AnimatorComponent { InPlace = true, StartAction = "Walk" };
            animator.Actions.Add(new AnimationAction { Name = "Walk", ClipSource = WalkingPath });
            animator.Actions.Add(new AnimationAction { Name = "Wave", ClipName = "Wave" });
            animator.OnStart(rebuilt);
            void Step(double at) => animator.OnUpdate(rebuilt, new GameTime(TimeSpan.FromSeconds(at), TimeSpan.FromSeconds(0.1)));
            Step(0.1);
            Check(animator.IsPlaying && animator.Player.IsRetargeted, "an action walks");
            Check(animator.Play("Wave"), "the clip made in the Model Editor is an action");
            Step(0.2);
            Check(animator.IsFading && animator.CurrentClip.Name == "Wave" && !animator.Player.IsRetargeted,
                "and it crossfades from the walk");
            animator.OnStop();
            DrawFrame(graphics, content, assets, (assets.FindModel(key), null));

            // Without a rig and back.
            int start = json.IndexOf("\"rig\"", StringComparison.Ordinal), end = json.IndexOf("\"parts\"", StringComparison.Ordinal);
            string bare = System.Text.RegularExpressions.Regex.Replace(json.Remove(start, end - start),
                ",\\s*\"bones\": \\[[^\\]]*\\]", "");
            Import(bare);
            Check(SkinningData.From(assets.FindModel(key).Model) == null, "an import without the rig is static again");
            Import(json);
            Check(SkinningData.From(assets.FindModel(key).Model) != null, "and rigged again");
        }
        finally
        {
            assets.UnregisterModel(key);
            importer.DeleteModelContent(key);
            File.WriteAllBytes(manifest, before);
        }
    }
}

// Tasks 2.3 and 2.4: the preview poses the rig, colours weights and takes the rig pictures.
internal static partial class ModelGenChecks
{
    private static int Differs(byte[] a, byte[] b) => a.Zip(b).Count(p => Math.Abs(p.First - p.Second) > 8);

    private static void RigPreview(GraphicsDevice graphics, Assets assets)
    {
        ModelBuildResult build = ModelBuilder.Build(Figure());
        using var renderer = new ModelPreviewRenderer(graphics) { Visible = true };
        renderer.SetModel(GeneratedModelFactory.CreateModel(graphics, assets, build, preview: true), build, true);
        renderer.SetCamera(0, 0, 1);
        var buffer = new byte[1536 * 1536 * 4];
        int frame = 0;
        byte[] Frame()
        {
            renderer.RenderIfDirty();
            Check(renderer.TryGetFrame(ref frame, buffer, out int w, out int h), "a new frame is drawn");
            return buffer.Take(w * h * 4).ToArray();
        }
        byte[] rest = Frame();
        Vector3 hand = renderer.GetBones().Single(b => b.Name == "mixamorig:LeftHand").Head;
        renderer.SetPose(new Dictionary<string, Quaternion>
            { ["mixamorig:LeftForeArm"] = Quaternion.CreateFromAxisAngle(Vector3.UnitY, 1.2f) });
        byte[] bent = Frame();
        Check(Differs(bent, rest) > 2000 && Vector3.Distance(renderer.GetBones().Single(b => b.Name == "mixamorig:LeftHand").Head, hand) > 0.1f,
            "a bent elbow changes the picture and moves the hand bone");
        renderer.SetPose(null);
        // Antialiasing is not exact from one draw to the next; a changed pose moves thousands of bytes.
        Check(Differs(Frame(), rest) < 500, "clearing the pose gives the first frame back");

        renderer.SetClip(WalkingPath, false);
        renderer.SetClipTime(0.3f);
        Check(Differs(Frame(), rest) > 2000, "a clip poses the preview");
        File.WriteAllBytes(Path.Combine(OutputFolder, "figure_walk.png"), renderer.CapturePng("iso", 768));
        renderer.SetClip(null, false);
        Frame();

        renderer.SetOptions(new ModelPreviewOptions { WeightBone = "mixamorig:LeftForeArm" });
        renderer.SetCamera(0, 0, 1);
        Check(Differs(Frame(), rest) > 2000, "weights are coloured");
        File.WriteAllBytes(Path.Combine(OutputFolder, "figure_weights.png"), renderer.CapturePng("front", 768));
        renderer.SetOptions(new ModelPreviewOptions { WeightBone = "" });
        File.WriteAllBytes(Path.Combine(OutputFolder, "figure_bones.png"), renderer.CapturePng("front", 768));
        renderer.SetOptions(new ModelPreviewOptions());

        foreach (var (view, file) in new[] { ("clip:Wave", "figure_clip_wave.png"), ("clip:Idle@1.5", "figure_clip_idle.png") })
        {
            byte[] png = renderer.CapturePng(view, 768);
            Check(png is { Length: > 1000 }, view + " gives a picture");
            File.WriteAllBytes(Path.Combine(OutputFolder, file), png);
        }
        Check(renderer.CapturePng("clip:Nope", 512) == null, "an unknown clip has no picture");

        foreach (string view in new[] { "rig", "bend" })
        {
            byte[] png = renderer.CapturePng(view, 1024);
            Check(png is { Length: > 1000 }, view + " gives a picture");
            File.WriteAllBytes(Path.Combine(OutputFolder, "figure_" + view + ".png"), png);
        }

        ModelBuildResult crate = ModelBuilder.Build(Crate());
        renderer.SetModel(GeneratedModelFactory.CreateModel(graphics, assets, crate, preview: true), crate, true);
        Check(renderer.CapturePng("rig", 512) == null && renderer.CapturePng("bend", 512) == null, "a static model has no rig pictures");
    }
}
