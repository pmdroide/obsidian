using Engine.Components;
using Engine.Scripting;
using Engine.Editor;
using Engine.Destruction;
using Engine.Entities;
using Engine.Logic;
using Engine.Recources;
using Microsoft.Xna.Framework.Graphics;
using Engine.Renderer.Helper;
using Engine.Physics;
using Engine.Voxels;
using Microsoft.Xna.Framework;

/// <summary>
/// Destructible structures (PLAN Part B): the block grid and material table, the mesher on any grid, box merging
/// and compound colliders. Later phases add the structure files, damage, collapse and falling pieces.
/// </summary>
internal static class DestructionChecks
{
    private const float Dt = 1 / 60f;

    public static void Run()
    {
        CheckMaterials();
        CheckGrid();
        CheckDamagePower();
        CheckMesher();
        CheckBoxMerger();
        CheckCompounds();
        CheckStructureFiles();
        CheckAnalysis();
        CheckDemolitionScene();
        CheckPunchDemolitionScene();
        CheckEffectsMath();
    }

    private static void CheckEffectsMath()
    {
        Check(DestructionEffects.Falloff(1f, 5f, 40f) == 1f && DestructionEffects.Falloff(1f, 60f, 40f) == 0f &&
              DestructionEffects.Falloff(1f, 30f, 40f) < DestructionEffects.Falloff(1f, 20f, 40f) && DestructionEffects.Falloff(1f, 20f, 40f) > 0f,
            "shake is full close by, falls off with distance and is gone beyond the range");
    }

    private static void CheckMaterials()
    {
        Check(VoxelBlocks.Count == Enum.GetNames<VoxelBlock>().Length && (int)VoxelBlock.Lamp == 10 && (int)VoxelBlock.Concrete == 11 &&
              (int)VoxelBlock.RoofTile == 14 && VoxelBlocks.SurfaceCount == Enum.GetNames<VoxelSurface>().Length,
            "building blocks are appended after Lamp without renumbering anything");
        StructureMaterial concrete = StructureMaterials.Of(VoxelBlock.Concrete);
        Check(concrete.Density == 2400 && Math.Abs(concrete.CrushStrength - 1.6e6f) < 1 && concrete.Toughness == 4 &&
              StructureMaterials.Of(VoxelBlock.Metal).Toughness == 8 && StructureMaterials.Of(VoxelBlock.Plaster).Toughness == 1,
            "the material table holds the plan's values");
        Check(Math.Abs(concrete.VoxelMass(0.2f) - 19.2f) < 0.01f, "a 0.2 m concrete voxel weighs 19.2 kg");
        foreach (VoxelBlock block in new[] { VoxelBlock.Concrete, VoxelBlock.Plaster, VoxelBlock.Metal, VoxelBlock.RoofTile })
        {
            var color = new Color[VoxelTextures.Size * VoxelTextures.Size];
            var normal = new Color[color.Length];
            VoxelTextures.Paint(VoxelBlocks.Surface(block, VoxelFace.Side), color, normal);
            Check(color.Distinct().Count() > 3 && VoxelBlocks.IsSolid(block), $"{block} paints a texture and is solid");
        }
    }

    // Why a shot did nothing, and the power table of Destructible_Structures.md.
    private static void CheckDamagePower()
    {
        static (int removed, float needed, VoxelBlock block) Hit(VoxelBlock of, float radius, float power)
        {
            var grid = new VoxelGrid(10, 4, 10, 0.2f);
            grid.Fill(0, 0, 0, 9, 3, 9, of);
            var weakest = (needed: float.PositiveInfinity, block: VoxelBlock.Air);
            // The middle of the face of one voxel.
            int removed = DestructibleStructure.DamageGrid(grid, Matrix.Identity, new Vector3(1.1f, 0, 1.1f), radius, power, 1, null, ref weakest);
            return (removed, weakest.needed, weakest.block);
        }

        var rifle = Hit(VoxelBlock.Concrete, 0.15f, 5);
        Check(rifle.removed == 0 && rifle.block == VoxelBlock.Concrete && rifle.needed > 5,
            $"radius 0.15, power 5 is too weak for concrete (needs {rifle.needed:0.#})");
        Check(Hit(VoxelBlock.Concrete, 0.15f, rifle.needed).removed > 0, "and the reported power breaks a voxel");

        string doc = File.ReadAllText(Path.Combine(new Engine.Editor.EditorBridge().ContentSourceRoot, "..", "..",
            "Docs", "markdown", "Destructible_Structures.md"));
        foreach (VoxelBlock block in new[] { VoxelBlock.Plaster, VoxelBlock.RoofTile, VoxelBlock.Wood, VoxelBlock.Brick,
                     VoxelBlock.Concrete, VoxelBlock.Metal })
        {
            // The same voxel position with the least favourable noise (0.85), so the number holds anywhere.
            string row = FormattableString.Invariant($"| {block} | {StructureMaterials.Toughness(block):0.#} |");
            foreach (float radius in new[] { 0.15f, 0.3f, 0.6f, 1f })
                row += FormattableString.Invariant(
                    $" {MathF.Ceiling(StructureMaterials.Toughness(block) / ((1 - 0.01f / (radius * radius)) * 0.85f) * 10) / 10:0.0} |");
            Check(doc.Contains(row), "Destructible_Structures.md has the power row: " + row);
        }
    }

    private static void CheckGrid()
    {
        var grid = new VoxelGrid(70, 40, 10, 0.2f);
        Check(grid.ChunksX == 3 && grid.ChunksY == 2 && grid.ChunksZ == 1 && grid.Extent == new Vector3(14, 8, 2),
            "a grid splits into 32-cell chunks and reports its size in metres");
        int v0 = grid.Version;
        Check(grid.Set(31, 0, 0, VoxelBlock.Brick) && grid.Version == v0 + 1 && grid.Get(31, 0, 0) == VoxelBlock.Brick &&
              !grid.Set(31, 0, 0, VoxelBlock.Brick) && !grid.Set(-1, 0, 0, VoxelBlock.Brick) && !grid.Set(0, 0, 0, (VoxelBlock)99),
            "Set changes a cell once and refuses cells outside the grid and unknown blocks");
        var dirty = new List<int>();
        grid.TakeDirtyChunks(dirty);
        Check(dirty.Count == 2 && dirty.Contains(0) && dirty.Contains(1) && grid.DirtyChunkCount == 0,
            "a cell on a chunk border dirties both chunks");
        Check(grid.Fill(0, 0, 0, 9, 9, 4, VoxelBlock.Plaster) > 0 && grid.SolidCount() == 10 * 10 * 5 + 1 - 0 && VoxelGridTouches(grid),
            "Fill and SolidCount agree");
        bool threw = false;
        try { _ = new VoxelGrid(1500, 1500, 1500, 0.2f); }
        catch (ArgumentOutOfRangeException) { threw = true; }
        Check(threw && new VoxelGrid(4, 4, 4, 0.01f).VoxelSize == 0.1f && new VoxelGrid(4, 4, 4, 9).VoxelSize == 0.5f,
            "a grid over 2 million cells is refused and the voxel size is held to 0.1 to 0.5 m");
    }

    private static bool VoxelGridTouches(VoxelGrid grid) =>
        grid.TryGetSolidBounds(out var min, out var max) && min == (0, 0, 0) && max == (31, 9, 4);

    private static void CheckMesher()
    {
        var grid = new VoxelGrid(10, 10, 10, 0.5f);
        grid.Fill(2, 2, 0, 5, 5, 3, VoxelBlock.Brick);
        VoxelChunkMesh local = VoxelMesher.Build(grid.AsSource(), 0, new VoxelMeshOptions(LocalSpace: true, TexturesPerMetre: 2, DrawUnderside: true));
        BoundingBox bounds = BoundingBox.CreateFromPoints(local.Vertices.Select(v => v.Position));
        Check(Near(bounds.Min, new Vector3(1, 1, 0)) && Near(bounds.Max, new Vector3(3, 3, 2)),
            "local-space output measures from the grid's own origin");
        Check(local.Vertices.Any(v => v.Normal.Z < -0.5f), "the underside is drawn when asked for");
        VoxelChunkMesh hidden = VoxelMesher.Build(grid.AsSource(), 0, new VoxelMeshOptions(LocalSpace: true));
        Check(!hidden.Vertices.Any(v => v.Normal.Z < -0.5f), "the underside stays hidden by default");
        // 1 m of wall = 2 texture repeats at 2 per metre, whatever the voxel size.
        float uMin = local.Vertices.Where(v => MathF.Abs(v.Normal.Y) > 0.5f).Min(v => v.TextureCoordinate.X);
        float uMax = local.Vertices.Where(v => MathF.Abs(v.Normal.Y) > 0.5f).Max(v => v.TextureCoordinate.X);
        Check(MathF.Abs((uMax - uMin) - 4) < 1e-3f, "textures repeat per metre when asked (2 m wide wall, 2 per metre = 4 repeats)");
    }

    private static void CheckBoxMerger()
    {
        // A 6 x 3 x 0.2 m wall at 0.2 m voxels with a 1.2 x 2.2 m door.
        var grid = new VoxelGrid(30, 1, 15, 0.2f);
        grid.Fill(0, 0, 0, 29, 0, 14, VoxelBlock.Brick);
        grid.Fill(12, 0, 0, 17, 0, 10, VoxelBlock.Air);
        List<CellBox> boxes = BoxMerger.Merge(grid.Cells, 30, 1, 15, 0, 0, 0, 29, 0, 14);
        Check(boxes.Count < 10 && boxes.Sum(b => b.Volume) == grid.SolidCount(), $"a wall with a door merges into {boxes.Count} boxes covering every cell once");
        List<CellBox> coarse = BoxMerger.Merge(grid.Cells, 30, 1, 15, 0, 0, 0, 29, 0, 14, coarse: 2);
        Check(coarse.Count <= boxes.Count, "half-resolution merging never makes more boxes");
        Check(BoxMerger.Merge(new byte[8], 2, 2, 2, 0, 0, 0, 1, 1, 1).Count == 0, "an empty grid has no boxes");
    }

    private static void CheckCompounds()
    {
        // A floor made of boxes holds a dropped box.
        using (var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f)))
        {
            var floor = new List<PhysicsSystem.ColliderBox> { new(new Vector3(0, 0, -0.1f), new Vector3(10, 10, 0.2f), 1) };
            physics.AddStaticCompound(floor, Vector3.Zero, Quaternion.Identity, out _);
            BodyDrop(physics, out float z);
            Check(MathF.Abs(z - 0.25f) < 0.05f, $"a box dropped on a compound floor rests on it (z = {z:0.000})");
        }

        // A wall with a window: a small ball passes the hole and is stopped by the wall beside it.
        using (var physics = new PhysicsSystem(Vector3.Zero))
        {
            var wall = new List<PhysicsSystem.ColliderBox>
            {
                new(new Vector3(-1.5f, 0, 1), new Vector3(2, 0.4f, 2), 1),   // left of the window
                new(new Vector3(1.5f, 0, 1), new Vector3(2, 0.4f, 2), 1),    // right of the window
                new(new Vector3(0, 0, 0.25f), new Vector3(1, 0.4f, 0.5f), 1), // under it
                new(new Vector3(0, 0, 1.75f), new Vector3(1, 0.4f, 0.5f), 1), // above it
            };
            physics.AddStaticCompound(wall, Vector3.Zero, Quaternion.Identity, out _);
            var through = physics.AddDynamicBox(new Vector3(0, -2, 1), 0.3f, 0.3f, 0.3f, 1);
            var blocked = physics.AddDynamicBox(new Vector3(1.5f, -2, 1), 0.3f, 0.3f, 0.3f, 1);
            physics.SetBodyVelocity(through, new Vector3(0, 4, 0), Vector3.Zero);
            physics.SetBodyVelocity(blocked, new Vector3(0, 4, 0), Vector3.Zero);
            for (int i = 0; i < 120; i++) physics.Step(Dt);
            physics.GetBodyPose(through, out Vector3 a, out _);
            physics.GetBodyPose(blocked, out Vector3 b, out _);
            Check(a.Y > 1.5f && b.Y < -0.2f, $"a box passes the window hole (y = {a.Y:0.0}) and is stopped by the wall beside it (y = {b.Y:0.0})");
        }

        // An L-shaped body: its centre of mass comes from the boxes' masses, and it rests on its long foot.
        using (var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f)))
        {
            var l = new List<PhysicsSystem.ColliderBox>
            {
                new(new Vector3(0, 0, 0.1f), new Vector3(2, 0.4f, 0.2f), 400),
                new(new Vector3(-0.8f, 0, 0.7f), new Vector3(0.4f, 0.4f, 1.0f), 100),
            };
            var body = new BodyHandle_(physics.AddDynamicCompound(l, new Vector3(0, 0, 0), Quaternion.Identity, out Vector3 center, out float mass));
            Check(Math.Abs(mass - 500) < 0.01f && Math.Abs(center.X - (-0.8f * 100) / 500) < 0.01f && center.Z > 0.1f && center.Z < 0.3f,
                $"the centre of mass follows the box masses (centre {center})");
            physics.AddStaticCompound(new List<PhysicsSystem.ColliderBox> { new(new Vector3(0, 0, -0.5f), new Vector3(10, 10, 1), 1) },
                Vector3.Zero, Quaternion.Identity, out _);
            for (int i = 0; i < 240; i++) physics.Step(Dt);
            physics.GetBodyPose(body.Handle, out _, out Quaternion q);
            Check(Vector3.Transform(Vector3.UnitZ, q).Z > 0.95f, "the L-shaped body stays upright on its foot");
        }

        // Creating and removing many compounds does not grow the buffer pool.
        using (var physics = new PhysicsSystem(new Vector3(0, 0, -9.81f)))
        {
            var boxes = new List<PhysicsSystem.ColliderBox>();
            for (int i = 0; i < 8; i++) boxes.Add(new(new Vector3(i, 0, 0), Vector3.One, 1));
            for (int i = 0; i < 20; i++) physics.RemoveStatic(physics.AddStaticCompound(boxes, Vector3.Zero, Quaternion.Identity, out _));
            int before = physics.Simulation.Shapes[new BepuPhysics.Collidables.Box(1, 1, 1).TypeId].Capacity;
            for (int i = 0; i < 1000; i++)
            {
                physics.RemoveStatic(physics.AddStaticCompound(boxes, Vector3.Zero, Quaternion.Identity, out _));
                if (i % 10 == 0) physics.RemoveDynamic(physics.AddDynamicCompound(boxes, Vector3.Zero, Quaternion.Identity, out _, out _));
            }
            int after = physics.Simulation.Shapes[new BepuPhysics.Collidables.Box(1, 1, 1).TypeId].Capacity;
            Check(after <= Math.Max(before, 64), $"creating and removing 1000 compounds frees every child shape (box slots {before} to {after})");
        }
    }


    private static string ContentFolder()
    {
        string dir = AppContext.BaseDirectory;
        while (dir != null && !Directory.Exists(Path.Combine(dir, "Engine", "Content", "Structures"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir ?? ".", "Engine", "Content");
    }

    private static VoxelGrid LoadStructure(string name)
    {
        string path = StructureFile.Find(ContentFolder(), name) ?? throw new Exception("missing structure " + name);
        if (!StructureFile.TryLoad(path, out StructureDefinition def, out List<string> errors)) throw new Exception(string.Join("; ", errors));
        return StructureFile.Build(def);
    }

    private static AnalysisResult Analyze(VoxelGrid grid, float strengthScale = 1, bool stress = false) =>
        StructureAnalysis.Analyze(grid.CopyCells(), grid.SizeX, grid.SizeY, grid.SizeZ, grid.VoxelSize, true, true, strengthScale, stress);

    private static void CheckStructureFiles()
    {
        Check(!StructureFile.TryParse("{ \"size\": [4,4,4], \"ops\": [ { \"op\": \"box\", \"min\": [0,0], \"max\": [1,1,1], \"material\": \"Gold\" }, { \"op\": \"melt\" } ] }",
                  out _, out List<string> errors) &&
              errors.Any(e => e.StartsWith("$.ops[0].min")) && errors.Any(e => e.StartsWith("$.ops[0].material")) && errors.Any(e => e.StartsWith("$.ops[1].op")),
            "structure files report every error with its JSON path (" + string.Join(" | ", errors) + ")");
        Check(StructureFile.TryParse("{ \"size\": [4,4,4], \"voxelSize\": 0.2, \"ops\": [ { \"op\": \"box\", \"min\": [0,0,0], \"max\": [1,1,1], \"material\": \"Brick\" }," +
                                     " { \"op\": \"clear\", \"min\": [0.2,0.2,0.2], \"max\": [0.6,0.6,0.6] } ] }", out StructureDefinition def, out _) &&
              StructureFile.Build(def) is { } grid && grid.SolidCount() == 125 - 8 && grid.Get(0, 0, 0) == VoxelBlock.Brick && grid.Get(1, 1, 1) == VoxelBlock.Air,
            "box and clear steps fill whole voxels in metres");
        var roof = new StructureDefinition { VoxelSize = 0.2f, Size = new Vector3(4, 4, 2) };
        StructureFile.TryParse("{ \"size\": [4,4,2], \"ops\": [ { \"op\": \"gable\", \"min\": [0,0,0], \"max\": [4,4,2], \"thickness\": 0.2, \"axis\": \"x\", \"material\": \"RoofTile\" } ] }", out roof, out _);
        VoxelGrid gable = StructureFile.Build(roof);
        Console.WriteLine($"  gable: {gable.Get(10,10,5)} {gable.Get(10,10,9)} {gable.Get(10,0,0)} {gable.SolidCount()}");
        Check(gable.Get(10, 10, 5) == VoxelBlock.Air && gable.Get(10, 10, 9) == VoxelBlock.RoofTile && gable.Get(10, 0, 0) == VoxelBlock.RoofTile && gable.SolidCount() > 100,
            "a gable is a pitched shell with its end walls");
        foreach (string name in StructureFile.List(ContentFolder()))
        {
            VoxelGrid shipped = LoadStructure(name);
            AnalysisResult result = Analyze(shipped);
            Check(shipped.SolidCount() > 0 && result.Failures.Count == 0 && result.Loose.Count == 0,
                $"the shipped structure '{name}' loads and stands untouched (integrity {result.Integrity:0.00}, {result.Failures.Count} failures {string.Join(",", result.Failures.Select(f => f.Kind + ":" + f.Ratio.ToString("0.00")))}, {result.Loose.Count} loose)");
        }
    }

    private static void CheckDemolitionScene()
    {
        string content = new Engine.Editor.EditorBridge().ContentSourceRoot;
        var assets = new Assets
        {
            Cube = new ModelDefinition(null, new BoundingBox(-Vector3.One, Vector3.One)),
            Capsule = new ModelDefinition(null, new BoundingBox(new Vector3(-0.5f, -0.5f, -1), new Vector3(0.5f, 0.5f, 1))),
        };
        var scene = SceneSerialization.LoadFromFile(Path.Combine(content, "Scenes", "DemolitionTest.obsc"), assets);
        var structures = scene.BasicEntities.Select(e => e.GetComponent<DestructibleComponent>()).Where(c => c != null).ToList();
        Check(structures.Count >= 8 && structures.All(c => StructureFile.Find(content, c.Structure) != null),
            $"the demolition scene has {structures.Count} destructibles, each with its structure file");
        Check(File.ReadAllText(Path.Combine(content, "System", "SceneList.json")).Contains("Scenes/DemolitionTest.obsc"),
            "the demolition scene is in the scene list");
        Check(scene.BasicEntities.Any(e => e.Components.OfType<ScriptBehaviourComponent>().Any(c => c.ScriptId == "demolition-test")) &&
              ScriptRegistry.Find("demolition-test") != null, "the demolition scene's script is registered");
    }

    private static void CheckPunchDemolitionScene()
    {
        string content = new Engine.Editor.EditorBridge().ContentSourceRoot;
        var assets = new Assets
        {
            Cube = new ModelDefinition(null, new BoundingBox(-Vector3.One, Vector3.One)),
            Capsule = new ModelDefinition(null, new BoundingBox(new Vector3(-0.5f, -0.5f, -1), new Vector3(0.5f, 0.5f, 1))),
        };
        var scene = SceneSerialization.LoadFromFile(Path.Combine(content, "Scenes", "PunchDemolition.obsc"), assets);
        var structures = scene.BasicEntities.Select(e => e.GetComponent<DestructibleComponent>()).Where(c => c != null).ToList();
        Check(structures.Count >= 3 && structures.All(c => StructureFile.Find(content, c.Structure) != null),
            $"the punch demolition scene has {structures.Count} destructibles, each with its structure file");
        // Characters need the real model assets, so look at the file text instead of the loaded scene.
        string text = File.ReadAllText(Path.Combine(content, "Scenes", "PunchDemolition.obsc"));
        Check(text.Contains("\"Roof Enemy 1\"") && text.Contains("\"Enemy Spawn 1\"") && scene.BasicEntities.Any(e => e.Name == "Player"),
            "the punch demolition scene has a player, spawn pads and roof enemies");
        Check(File.ReadAllText(Path.Combine(content, "System", "SceneList.json")).Contains("Scenes/PunchDemolition.obsc"),
            "the punch demolition scene is in the scene list");
    }

    private static void CheckAnalysis()
    {
        VoxelGrid building = LoadStructure("pillar_building");
        AnalysisResult intact = Analyze(building);
        Console.WriteLine($"  pillar building: {building.SolidCount()} cells, integrity {intact.Integrity:0.000}, {intact.Failures.Count} failures, {intact.Loose.Count} loose, {intact.Sections} sections, {intact.Milliseconds:0.0} ms");
        float tons = 0;
        foreach (byte b in building.Cells) if (b != 0) tons += StructureMaterials.Of(b).VoxelMass(0.2f);
        Console.WriteLine($"  anchored mass {intact.AnchoredMass / 1000:0} t; weight {tons / 1000:0} t; failures: " + string.Join(", ", intact.Failures.GroupBy(f => f.Kind).Select(g => g.Key + "x" + g.Count() + " max " + g.Max(f => f.Ratio).ToString("0.00"))));
        foreach (var f in intact.Failures.Take(6)) Console.WriteLine($"    {f.Kind} at {f.Point} mass {f.Mass:0} cells {f.Cells.Length}");
        Check(intact.Failures.Count == 0 && intact.Loose.Count == 0 && intact.Integrity > 0.7f && intact.Integrity < 0.95f,
            $"the pillar building stands untouched, its pillars at {intact.Integrity:0.00} of their strength");
        // Remove any one pillar: the other three can't take it.
        foreach (var (x, y) in new[] { (11, 11), (35, 11), (11, 35), (35, 35) })
        {
            VoxelGrid cut = LoadStructure("pillar_building");
            cut.Fill(x, y, 0, x + 3, y + 3, 14, VoxelBlock.Air);
            AnalysisResult broken = Analyze(cut);
            Console.WriteLine($"    pillar {x},{y} removed: integrity {broken.Integrity:0.00}, failures {string.Join(",", broken.Failures.Select(f => f.Kind + ":" + f.Ratio.ToString("0.00")))}");
            Check(broken.Failures.Any(f => f.Kind == FailureKind.Crush && f.Ratio > 1), $"removing the pillar at ({x},{y}) overloads the other three");
        }
        // A million-cell grid (a 10 m cube of 0.1 m voxels) holding a hollow concrete box with 0.3 m walls.
        var big = new VoxelGrid(100, 100, 100, 0.1f);
        big.Fill(0, 0, 0, 99, 99, 99, VoxelBlock.Concrete);
        big.Fill(3, 3, 3, 96, 96, 96, VoxelBlock.Air);
        Analyze(big);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var phases = new List<string>();
        typeof(StructureAnalysis).GetField("Phases", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, phases);
        AnalysisResult bigResult = Analyze(big);
        Console.WriteLine("  phases: " + string.Join(", ", phases));
        Console.WriteLine($"  {big.SolidCount()} cells analysed in {timer.Elapsed.TotalMilliseconds:0} ms ({bigResult.Sections} sections)");
        Check(timer.Elapsed.TotalMilliseconds < 50, $"a million-cell grid holding {big.SolidCount()} voxels is analysed in under 50 ms ({timer.Elapsed.TotalMilliseconds:0} ms)");
        VoxelGrid cutStrong = LoadStructure("pillar_building");
        cutStrong.Fill(11, 11, 0, 14, 14, 14, VoxelBlock.Air);
        AnalysisResult survives = Analyze(cutStrong, 2);
        Check(!survives.Failures.Any(f => f.Kind == FailureKind.Crush), "with StrengthScale 2 the building survives losing one pillar");
    }

    private static void BodyDrop(PhysicsSystem physics, out float z)
    {
        var body = physics.AddDynamicBox(new Vector3(0, 0, 1.5f), 0.5f, 0.5f, 0.5f, 5);
        for (int i = 0; i < 180; i++) physics.Step(Dt);
        physics.GetBodyPose(body, out Vector3 p, out _);
        z = p.Z;
    }

    private readonly record struct BodyHandle_(BepuPhysics.BodyHandle Handle);

    /// <summary>The runtime on a real graphics device: build, damage, collapse, Stop restore.</summary>
    public static void RunGraphics(GraphicsDevice graphics, Microsoft.Xna.Framework.Content.ContentManager content)
    {
        var previousContent = Globals.content;
        Globals.content = content;
        try { RunGraphicsCore(graphics); }
        finally { Globals.content = previousContent; }
    }

    private static void RunGraphicsCore(GraphicsDevice graphics)
    {
        var library = new MeshMaterialLibrary(graphics);
        using var physicsSystem = new PhysicsSystem(new Vector3(0, 0, -9.81f));
        var scenePhysics = new ScenePhysics(physicsSystem);
        using var system = new DestructibleSystem(graphics, library, scenePhysics, () => null);
        var scene = new Scene();
        var model = new ModelDefinition(null, new BoundingBox(-Vector3.One, Vector3.One));
        var entity = new BasicEntity(model, null, new Vector3(0, 0, 0), Matrix.Identity, Vector3.One) { IsEnabled = true };
        var component = new DestructibleComponent { Structure = "pillar_building" };
        entity.Components.Add(component);
        scene.BasicEntities.Add(entity);

        void Frames(bool playing, int count)
        {
            for (int i = 0; i < count; i++)
            {
                system.Update(scene, playing, Dt);
                scenePhysics.Update(scene.BasicEntities, Dt, simulate: playing);
                Thread.Sleep(3); // the analysis runs on a worker thread, in real time
            }
        }

        Frames(false, 30);
        int whole = component.VoxelCount;
        Check(component.Error == null && whole > 10000, $"the structure builds while editing ({whole} voxels, error: {component.Error})");
        Check(component.Damage(new Vector3(2.6f, 2.6f, 1.5f), 0.5f, 6, Vector3.UnitX) == 0, "damage does nothing while editing");
        Frames(true, 5);
        int shakes = 0;
        system.Effects.Shaken += (_, _, _, _) => shakes++;
        // Heavy punches (radius 0.5, power 6) must keep digging into a concrete pillar, not stop after a dent.
        var punchPoint = new Vector3(2.2f, 2.6f, 2.0f);
        int dug = 0, punches = 0;
        for (int i = 0; i < 3; i++)
        {
            int n = component.Damage(punchPoint + new Vector3(0.1f * i, 0f, 0f), 0.5f, 6f, Vector3.UnitX);
            if (n > 0) punches++;
            dug += n;
        }
        Check(punches == 3 && dug >= 6, $"three heavy punches in a row each dig into a concrete pillar ({dug} voxels)");
        Frames(true, 3);
        Vector3 pillar = new Vector3(2.6f, 2.6f, 1.5f);
        int removed = component.Damage(pillar, 0.6f, 8, Vector3.UnitX);
        Check(removed > 0 && component.VoxelCount == whole - dug - removed, $"a hit removes voxels ({removed}) and only those");
        int far = component.Damage(new Vector3(20, 20, 20), 0.5f, 8, Vector3.UnitX);
        Check(far == 0, "a hit in empty air removes nothing");
        // Remove the whole pillar cross-section so the floor loses a support.
        for (float z = 0.2f; z < 3f; z += 0.5f) component.Damage(new Vector3(2.6f, 2.6f, z), 0.7f, 10, Vector3.UnitX);
        for (int t = 0; t < 6; t++) { Frames(true, 60); Console.WriteLine($"  t={t + 1}s integrity {component.Integrity:0.00}, pieces {component.PieceCount}, voxels {component.VoxelCount}/{whole}"); }
        Console.WriteLine($"  after pillar loss: integrity {component.Integrity:0.00}, pieces {component.PieceCount}, voxels {component.VoxelCount}/{whole}");
        Check(component.PieceCount > 0 || component.VoxelCount < whole - dug - removed,
            $"losing a pillar breaks things off ({component.PieceCount} pieces, {component.VoxelCount} voxels left)");
        Check(shakes > 0, $"the collapse and its warning shake the world ({shakes} shakes)");
        Frames(true, 60 * 6);
        Frames(false, 5);
        Check(component.VoxelCount == whole && component.PieceCount == 0, "Stop restores the building and removes the pieces");
        entity.Components.Remove(component);
        Frames(false, 3);
        Check(system.PieceCount == 0, "removing the component cleans up");
    }

    private static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 1e-3f;

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
