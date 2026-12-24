using Engine.Animation;
using Engine.Components;
using Engine.Entities;
using Engine.Recources;
using Microsoft.Xna.Framework;

// Phase 6.3: the Inverse Kinematics component.
internal static partial class IkChecks
{
    private static void Component()
    {
        var authored = new IkComponent
        {
            BlendTime = 0.5f,
            Goals =
            {
                new IkGoal { StepHeight = 0.4f, TurnFeet = false },
                new IkGoal { Kind = IkGoalKind.Reach, Bone = "mixamorig:RightHand", Target = "Ball", Weight = 0.5f },
                new IkGoal { Kind = IkGoalKind.LookAt, Target = "Camera", MaxAngle = 40 },
            },
        };
        ComponentRecord record = ComponentRegistry.Capture(authored);
        Check(record.Type == "ik" && record.Data.ToString()!.Contains("\"LookAt\""), "it saves under 'ik' with its kinds by name");
        var restored = (IkComponent)ComponentRegistry.Restore(record);
        Check(restored.Goals.Count == 3 && restored.BlendTime == 0.5f && restored.Goals[1] is { Kind: IkGoalKind.Reach, Target: "Ball", Weight: 0.5f },
            "and loads again");
        var copy = (IkComponent)ComponentRegistry.Copy(authored);
        copy.Goals[0].StepHeight = 1;
        Check(authored.Goals[0].StepHeight == 0.4f, "a clone has goals of its own");
        Goals();
    }

    private static void Goals()
    {
        // Hips 1 m up, two legs with a slightly bent knee, a head on a spine and one arm.
        var names = new[] { "Hips", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
            "Spine", "Neck", "Head", "RightArm", "RightForeArm", "RightHand" };
        var parents = new[] { -1, 0, 1, 2, 0, 4, 5, 0, 7, 8, 7, 10, 11 };
        var heads = new Vector3[]
        {
            new(0, 0, 1), new(0.1f, 0, 1), new(0.1f, -0.05f, 0.55f), new(0.1f, 0, 0.1f),
            new(-0.1f, 0, 1), new(-0.1f, -0.05f, 0.55f), new(-0.1f, 0, 0.1f),
            new(0, 0, 1.2f), new(0, 0, 1.45f), new(0, 0, 1.55f),
            new(-0.2f, 0, 1.4f), new(-0.45f, 0.03f, 1.4f), new(-0.7f, 0, 1.4f),
        };
        var skeleton = new SkinningData
        {
            BoneNames = names,
            ParentIndices = parents,
            BindPose = heads.Select((h, i) => Matrix.CreateTranslation(parents[i] < 0 ? h : h - heads[parents[i]])).ToArray(),
            InverseBindPose = heads.Select(h => Matrix.CreateTranslation(-h)).ToArray(),
        };
        var owner = new BasicEntity(new ModelDefinition(null, new BoundingBox(-Vector3.One, Vector3.One)), null,
            new Vector3(3, 2, 0.5f), Matrix.CreateRotationZ(1.2f), Vector3.One) { IsEnabled = true, Name = "walker" };
        var player = new AnimationPlayer(skeleton);
        Matrix world = Matrix.CreateScale(owner.Scale) * owner.RotationMatrix * Matrix.CreateTranslation(owner.Position);
        float ground = owner.Position.Z;
        bool there = true;
        var normal = Vector3.UnitZ;
        var ik = new IkComponent { BlendTime = 0, Goals = { new IkGoal() } };
        // The ground is only raised or lowered under the left foot.
        Vector3 leftRest = Vector3.Transform(heads[3], world);
        ik.Ground = (from, distance) =>
        {
            bool left = Vector2.Distance(new Vector2(from.X, from.Y), new Vector2(leftRest.X, leftRest.Y)) < 0.05f;
            float height = left ? ground : owner.Position.Z;
            return (there && from.Z - height <= distance, new Vector3(from.X, from.Y, height), left ? normal : Vector3.UnitZ);
        };

        Vector3 Run(int bone, int frames = 120)
        {
            for (int i = 0; i < frames; i++)
            {
                player.Evaluate(0);
                ik.Apply(player, owner, 1 / 60f);
            }
            return Vector3.Transform(player.BoneTransforms[bone].Translation, world);
        }
        Vector3 Rest(int bone) => Vector3.Transform(heads[bone], world);

        Check(Vector3.Distance(Run(3), Rest(3)) < 0.002f, "flat ground changes nothing");
        player.Evaluate(0);
        player.MoveRoot(new Vector3(0, 0, -0.08f));
        ik.Apply(player, owner, 1 / 60f);
        Check(Vector3.Distance(Vector3.Transform(player.BoneTransforms[3].Translation, world), Rest(3)) < 0.003f,
            "a clip that puts the feet under its floor is lifted back onto it");
        ground = owner.Position.Z + 0.2f;
        Check(Vector3.Distance(Run(3), Rest(3) + new Vector3(0, 0, 0.2f)) < 0.003f && Vector3.Distance(Run(6), Rest(6)) < 0.003f &&
              Vector3.Distance(Run(0), Rest(0)) < 0.002f, "a raised foot goes up on the step, the other and the hips stay");
        ground = owner.Position.Z - 0.2f;
        Check(Vector3.Distance(Run(3), Rest(3) - new Vector3(0, 0, 0.2f)) < 0.003f && Vector3.Distance(Run(6), Rest(6)) < 0.005f &&
              Math.Abs(Run(0).Z - (Rest(0).Z - 0.2f)) < 0.003f, "a lowered one takes the hips down with it");
        ground = owner.Position.Z;
        normal = Vector3.Normalize(new Vector3(0.3f, 0, 1));
        Run(3);
        Vector3 soleUp = Vector3.TransformNormal(Vector3.TransformNormal(Vector3.UnitZ, player.BoneTransforms[3]), world);
        Check(Vector3.Dot(Vector3.Normalize(soleUp), normal) > 0.999f, "the foot lies on the slope");
        normal = Vector3.UnitZ;
        ground = owner.Position.Z + 0.2f;
        Run(3);
        there = false;
        Check(Vector3.Distance(Run(3), Rest(3)) < 0.003f, "with no ground the clip's foot comes back");

        // Reach and look: world positions from a script.
        ik.Goals = new List<IkGoal>
        {
            new() { Kind = IkGoalKind.Reach, Bone = "RightHand" }, new() { Kind = IkGoalKind.LookAt },
        };
        var hand = Vector3.Transform(new Vector3(-0.45f, -0.35f, 1.2f), world);
        var sight = Vector3.Transform(new Vector3(1.5f, -1.5f, 1.55f), world);
        ik.SetTarget(0, hand);
        ik.SetTarget(1, sight);
        Check(Vector3.Distance(Run(12), hand) < 0.002f, "a hand reaches its target");
        Vector3 faced = Vector3.TransformNormal(Vector3.TransformNormal(-Vector3.UnitY, player.BoneTransforms[9]), world);
        Vector3 head = Vector3.Transform(player.BoneTransforms[9].Translation, world);
        Check(Vector3.Dot(Vector3.Normalize(faced), Vector3.Normalize(sight - head)) > 0.999f, "and the head looks at its own");
        ik.SetWeight(0, 0);
        Check(Vector3.Distance(Run(12, 1), Rest(12)) > 0.05f && ik.Goals[0].Weight == 0, "weight 0 leaves the arm (the head still turns the spine)");

        owner.CollapsedBones.Add("Head");
        Run(9, 1);
        Vector3 ahead = Vector3.TransformNormal(Vector3.TransformNormal(-Vector3.UnitY, player.BoneTransforms[9]), world);
        Check(Vector3.Distance(ahead, Vector3.TransformNormal(-Vector3.UnitY, world)) < 1e-3f, "a collapsed limb is left alone");
        owner.CollapsedBones.Clear();

        // A frame allocates nothing once the goals are resolved.
        there = true;
        ik.Ground = static (from, distance) => (true, new Vector3(from.X, from.Y, 0.5f), Vector3.UnitZ);
        ik.Goals = new List<IkGoal> { new(), new() { Kind = IkGoalKind.Reach, Bone = "RightHand" }, new() { Kind = IkGoalKind.LookAt } };
        ik.SetTarget(1, hand);
        ik.SetTarget(2, sight);
        Run(3, 3);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++)
        {
            player.Evaluate(0);
            ik.Apply(player, owner, 1 / 60f);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated < 200, $"a frame allocates nothing ({allocated} bytes over 200 frames)");

        // 20 characters with Feet.
        ik.Goals = new List<IkGoal> { new() };
        Run(3, 3);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 2000; i++)
        {
            player.Evaluate(0);
            ik.Apply(player, owner, 1 / 60f);
        }
        double all = clock.Elapsed.TotalMilliseconds / 2000 * 20;
        clock.Restart();
        for (int i = 0; i < 2000; i++) player.Evaluate(0);
        double cost = all - clock.Elapsed.TotalMilliseconds / 2000 * 20;
        Console.WriteLine($"ik feet: {cost:0.000} ms for 20 characters (without the raycasts)");
    }
}
