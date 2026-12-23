using System.Text.Json;
using Engine.Components;
using Engine.Editor;
using Engine.Particles;
using Engine.Physics;
using Microsoft.Xna.Framework;
using Anvil.Models;

/// <summary>
/// Dismemberment and the punch game: the component's registration and save round-trip, the body-part mesh
/// closing, the camera near plane, and the PunchTest sample content.
/// </summary>
internal static class DismemberChecks
{
    public static void Run()
    {
        CheckComponent();
        CheckBodyPartClose();
        CheckPunchContent();
    }

    private static void CheckComponent()
    {
        Check(ComponentRegistry.Find(DismemberComponent.TypeId)?.ComponentType == typeof(DismemberComponent) &&
              ComponentEditorRegistry.Supports(DismemberComponent.TypeId),
            "Dismemberment is registered and offered in Add Component");
        var c = new DismemberComponent { PiecesPerPart = 99, BreakForce = float.NaN, FallBurstSpeed = 9, Effect = BreakEffect.Blood };
        Check(c.ClampedPiecesPerPart == 12 && c.ClampedBreakForce == 4 && c.ClampedFallBurstSpeed == 9, "invalid Dismemberment values are clamped");
        c.BreakForce = 6;
        var record = ComponentRegistry.Capture(c);
        Check(!record.Data.TryGetProperty(nameof(DismemberComponent.IsFullyBurst), out _) &&
              ComponentRegistry.Restore(record) is DismemberComponent { FallBurstSpeed: 9, Effect: BreakEffect.Blood },
            "saved Dismemberment records round-trip their settings without runtime state");
    }

    private static void CheckBodyPartClose()
    {
        // An open tube (two rings, no caps) must come out closed after Close().
        var mesh = new FractureMesh();
        const int n = 8;
        for (int ring = 0; ring < 2; ring++)
            for (int i = 0; i < n; i++)
            {
                float a = i * MathHelper.TwoPi / n;
                mesh.Vertices.Add(new FractureVertex { Position = new Vector3(MathF.Cos(a) * 0.1f, MathF.Sin(a) * 0.1f, ring * 0.5f), Normal = Vector3.UnitX });
            }
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            Quad(mesh, i, j, n + j, n + i);
        }
        int added = BodyPartMesh.Close(mesh);
        Check(added > 0 && Math.Abs(MeshFracture.SignedVolume(mesh)) > 0.005f, "an open limb tube is capped into a closed solid");
    }

    private static void Quad(FractureMesh m, int a, int b, int c, int d)
    {
        m.AddTriangle(a, b, c, 0);
        m.AddTriangle(a, c, d, 0);
    }

    private static void CheckPunchContent()
    {
        string content = new EditorBridge().ContentSourceRoot;
        Check(File.Exists(Path.Combine(content, "Scenes", "PunchTest.obsc")) && File.Exists(Path.Combine(content, "Prefabs", "PunchEnemy.prefab")) &&
              File.Exists(Path.Combine(content, "UI", "PunchGame.xml")) && File.Exists(Path.Combine(content, "UI", "PunchGame.css")),
            "the punch game ships its scene, enemy prefab and HUD");
        var list = JsonDocument.Parse(File.ReadAllText(Path.Combine(content, "System", "SceneList.json")));
        Check(list.RootElement.GetProperty("Scenes").EnumerateArray().Any(s => s.GetString() == "Scenes/PunchTest.obsc"), "the punch scene is in the scene list");
        string scene = File.ReadAllText(Path.Combine(content, "Scenes", "PunchTest.obsc"));
        Check(scene.Contains("punch-player") && scene.Contains("punch-game") && scene.Contains("\"NearPlane\"") && scene.Contains("Enemy Spawn"),
            "the punch scene has its player, game manager, near plane and spawns");
        var sceneJson = JsonDocument.Parse(scene);
        Check(sceneJson.RootElement.GetProperty("Entities").EnumerateArray().All(e =>
                !e.TryGetProperty("Rotation", out var r) || r.ValueKind == JsonValueKind.Array && r.EnumerateArray().All(n => n.ValueKind == JsonValueKind.Number)),
            "every punch scene object has a numeric rotation (or none)");
        string prefab = File.ReadAllText(Path.Combine(content, "Prefabs", "PunchEnemy.prefab"));
        Check(prefab.Contains("punch-enemy") && prefab.Contains("dismember") && prefab.Contains("ragdoll") && prefab.Contains("npc"),
            "the enemy prefab carries its ragdoll, NPC, dismemberment and script");
        var cam = new Engine.Entities.Camera(Vector3.Zero, Vector3.UnitY);
        cam.NearPlane = 0.001f;
        Check(cam.NearPlane >= 0.05f, "the camera near plane is clamped");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception("FAIL: " + description);
        Console.WriteLine("PASS: " + description);
    }
}
