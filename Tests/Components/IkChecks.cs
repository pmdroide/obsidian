using Engine.Animation;
using Engine.Recources.ModelGeneration;
using Microsoft.Xna.Framework;

/// <summary>CPU checks for inverse kinematics (Docs/Research/RigEditor/PLAN.md, phase 6).</summary>
internal static partial class IkChecks
{
    public static void Run()
    {
        TwoBone();
        Awkward();
        Chain();
        Look();
        Player();
        Posing();
        Component();
        Console.WriteLine("IK checks passed");
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("IK check failed: " + what);
    }

    private static Random _random = new(5);
    private static float Next(float from, float to) => from + (float)_random.NextDouble() * (to - from);
    private static Vector3 Around() => Vector3.Normalize(new Vector3(Next(-1, 1), Next(-1, 1), Next(-1, 1)) + new Vector3(1e-3f));

    // Applies the two changes the way AnimationPlayer.RotateBone does.
    private static (Vector3 mid, Vector3 end) Apply(Vector3 a, Vector3 b, Vector3 c, Quaternion root, Quaternion mid)
    {
        Vector3 newB = a + Vector3.Transform(b - a, root), moved = a + Vector3.Transform(c - a, root);
        return (newB, newB + Vector3.Transform(moved - newB, mid));
    }

    private static void TwoBone()
    {
        float worst = 0;
        for (int i = 0; i < 1000; i++)
        {
            Vector3 a = Around() * Next(0, 2), b = a + Around() * Next(0.1f, 0.6f), c = b + Around() * Next(0.1f, 0.6f);
            float upper = Vector3.Distance(a, b), lower = Vector3.Distance(b, c), reach = upper + lower;
            Vector3 target = a + Around() * Next(Math.Abs(upper - lower) + 0.01f, reach * 0.98f);
            Vector3? pole = i % 2 == 0 ? a + Around() : null;
            Check(IkSolver.TwoBone(a, b, c, target, pole, -Vector3.UnitY, out Quaternion q0, out Quaternion q1), "it solves");
            var (mid, end) = Apply(a, b, c, q0, q1);
            worst = Math.Max(worst, Vector3.Distance(end, target));
            Check(Math.Abs(Vector3.Distance(a, mid) - upper) < 1e-4f && Math.Abs(Vector3.Distance(mid, end) - lower) < 1e-4f,
                "bone lengths stay");
            if (pole is { } p)
            {
                Vector3 aim = Vector3.Normalize(target - a);
                Vector3 side = p - a - aim * Vector3.Dot(p - a, aim), knee = mid - a - aim * Vector3.Dot(mid - a, aim);
                if (side.Length() > 0.05f && knee.Length() > 0.01f) Check(Vector3.Dot(side, knee) > 0, "the pole side holds");
            }
        }
        Check(worst < 0.001f, $"1000 reachable targets within 1 mm (worst {worst * 1000} mm)");
    }

    private static void Awkward()
    {
        Vector3 hip = new(0, 0, 1), knee = new(0, 0, 0.5f), foot = Vector3.Zero;
        // A straight leg bends knee forwards (-Y), a straight arm elbow back (+Y).
        IkSolver.TwoBone(hip, knee, foot, new Vector3(0, 0, 0.3f), null, -Vector3.UnitY, out Quaternion q0, out Quaternion q1);
        var (mid, end) = Apply(hip, knee, foot, q0, q1);
        Check(mid.Y < -0.05f && Vector3.Distance(end, new Vector3(0, 0, 0.3f)) < 0.001f, $"a straight leg bends forwards ({mid})");
        IkSolver.TwoBone(hip, knee, foot, new Vector3(0, 0, 0.3f), null, Vector3.UnitY, out q0, out q1);
        Check(Apply(hip, knee, foot, q0, q1).mid.Y > 0.05f, "and the other default backwards");

        // Out of reach: stretched and pointing at it, and no jump around full length.
        float previous = 0;
        for (float distance = 0.95f; distance < 1.1f; distance += 0.001f)
        {
            Vector3 target = hip + Vector3.UnitX * distance;
            IkSolver.TwoBone(hip, knee, foot, target, null, -Vector3.UnitY, out q0, out q1);
            float far = Vector3.Distance(hip, Apply(hip, knee, foot, q0, q1).end);
            Check(previous == 0 || far - previous > -1e-4f && far - previous < 0.0015f, $"easing into the stretch ({previous} to {far})");
            previous = far;
        }
        Check(previous > 0.999f, "a far target stretches the limb");

        foreach (var (a, b, c, target) in new[]
                 {
                     (hip, knee, foot, hip), (hip, hip, foot, knee), (hip, knee, knee, foot),
                     (hip, knee, foot, new Vector3(float.NaN)),
                 })
        {
            IkSolver.TwoBone(a, b, c, target, a, Vector3.Zero, out q0, out q1);
            Check(float.IsFinite(q0.LengthSquared()) && float.IsFinite(q1.LengthSquared()), "nothing is NaN");
        }
        Check(float.IsFinite(IkSolver.FromTo(Vector3.UnitX, -Vector3.UnitX).LengthSquared()), "a half turn");
    }

    private static void Chain()
    {
        Span<Vector3> joints = stackalloc Vector3[7];
        for (int i = 0; i < joints.Length; i++) joints[i] = new Vector3(i * 0.15f, 0, 0);
        Span<Quaternion> changes = stackalloc Quaternion[6];
        float worst = 0, total = 0;
        for (int n = 0; n < 200; n++)
        {
            Vector3 target = Around() * Next(0.3f, 0.8f);
            Check(IkSolver.Chain(joints, target, changes), "a chain solves");
            Vector3 at = joints[0], end = joints[0];
            Quaternion above = Quaternion.Identity;
            for (int i = 0; i < 6; i++)
            {
                above = Quaternion.Concatenate(above, changes[i]);
                Vector3 segment = Vector3.Transform(joints[i + 1] - joints[i], above);
                Check(Math.Abs(segment.Length() - 0.15f) < 1e-4f, "chain lengths stay");
                end += segment;
            }
            float miss = Vector3.Distance(end, target);
            worst = Math.Max(worst, miss);
            total += miss;
        }
        Console.WriteLine($"ik chain: 6 bones, 10 rounds, mean miss {total / 200 * 1000:0.00} mm, worst {worst * 1000:0.0} mm");
        Check(total / 200 < 0.005f && worst < 0.05f, "a chain gets to its target");
        Check(IkSolver.Chain(joints, new Vector3(0.4f, 0, 0), changes) && !changes[0].Equals(Quaternion.Identity),
            "a straight chain can fold towards a target on its own line");
        Check(!IkSolver.Chain(joints.Slice(0, 1), Vector3.One, changes), "one joint is not a chain");
    }

    private static void Look()
    {
        Quaternion turn = IkSolver.LookAt(Vector3.Zero, new Vector3(1, -1, 0), -Vector3.UnitY, 90);
        Check(Vector3.Distance(Vector3.Transform(-Vector3.UnitY, turn), Vector3.Normalize(new Vector3(1, -1, 0))) < 1e-4f, "look at");
        turn = IkSolver.LookAt(Vector3.Zero, Vector3.UnitX, -Vector3.UnitY, 30);
        float degrees = MathHelper.ToDegrees(MathF.Acos(Vector3.Dot(Vector3.Transform(-Vector3.UnitY, turn), -Vector3.UnitY)));
        Check(Math.Abs(degrees - 30) < 0.01f, $"the limit holds ({degrees})");
        Check(IkSolver.LookAt(Vector3.One, Vector3.One, Vector3.UnitY, 90) == Quaternion.Identity, "a target on the joint");
    }

    private static void Player()
    {
        var skeleton = new SkinningData
        {
            BoneNames = new[] { "a", "b", "c", "other" },
            ParentIndices = new[] { -1, 0, 1, 0 },
            BindPose = new[] { Matrix.CreateTranslation(0, 0, 1), Matrix.CreateTranslation(0, 0, 1), Matrix.CreateTranslation(0, 0, 1),
                Matrix.CreateTranslation(1, 0, 0) },
            InverseBindPose = new[] { Matrix.CreateTranslation(0, 0, -1), Matrix.CreateTranslation(0, 0, -2),
                Matrix.CreateTranslation(0, 0, -3), Matrix.CreateTranslation(-1, 0, -1) },
        };
        var player = new AnimationPlayer(skeleton);
        player.Evaluate(0);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathHelper.PiOver2);
        Matrix byHand = player.BoneTransforms[2] * Matrix.CreateTranslation(0, 0, -2) * Matrix.CreateFromQuaternion(turn) *
                        Matrix.CreateTranslation(0, 0, 2);
        player.RotateBone(1, turn);
        Check(Vector3.Distance(player.BoneTransforms[2].Translation, byHand.Translation) < 1e-5f &&
              Vector3.Distance(player.BoneTransforms[2].Translation, new Vector3(1, 0, 2)) < 1e-5f, "a child swings round the joint");
        Check(player.BoneTransforms[0].Translation == new Vector3(0, 0, 1) && player.BoneTransforms[3].Translation == new Vector3(1, 0, 1),
            "the parent and the other branch stay");
        Check(Vector3.Distance(Vector3.Transform(new Vector3(0, 0, 3), player.SkinTransforms[2]), new Vector3(1, 0, 2)) < 1e-5f,
            "and the skin follows");
        player.MoveRoot(new Vector3(0, 0, -0.5f));
        Check(Vector3.Distance(player.BoneTransforms[2].Translation, new Vector3(1, 0, 1.5f)) < 1e-5f, "the whole pose moves");
    }

    // Phase 6.2: what Test pose and Animate ask for, on the sample figure.
    private static void Posing()
    {
        ModelBuildResult build = ModelBuilder.Build(File.ReadAllText(ModelGenChecks.SamplePath("figure")));
        SkinningData skeleton = GeneratedModelFactory.Skeleton(build.Bones);
        var rest = new Dictionary<string, Quaternion>();
        int hand = skeleton.FindBone("mixamorig:LeftHand"), foot = skeleton.FindBone("mixamorig:LeftFoot");
        Check(IkPose.LimbOf(skeleton.BoneNames, skeleton.ParentIndices, hand) is { TwoBone: true } &&
              IkPose.LimbOf(skeleton.BoneNames, skeleton.ParentIndices, skeleton.FindBone("mixamorig:Spine")) == null, "which bones IK takes");

        // What the editor keeps is degrees: go through them, as a key does.
        Matrix[] Posed(Dictionary<string, Quaternion> turns, Vector3 root)
        {
            var pose = new BonePose();
            pose.Load(turns.ToDictionary(t => t.Key, t => ClipBaker.Turn(ClipBaker.Degrees(t.Value))));
            var player = new AnimationPlayer(skeleton) { Overrides = pose };
            player.Evaluate(0);
            player.MoveRoot(root);
            return player.BoneTransforms;
        }

        Matrix[] before = Posed(rest, Vector3.Zero);
        Vector3 target = before[hand].Translation + new Vector3(-0.15f, -0.2f, -0.2f);
        var turns = IkPose.Solve(skeleton, new IkPoseRequest(rest, Vector3.Zero) { Bone = "mixamorig:LeftHand", Target = target });
        float miss = Vector3.Distance(Posed(turns, Vector3.Zero)[hand].Translation, target);
        Check(turns.Count == 3 && miss < 0.002f, $"a dragged hand arrives ({miss * 1000} mm)");

        var down = new Vector3(0, -0.03f, -0.25f);
        turns = IkPose.Solve(skeleton, new IkPoseRequest(rest, down)
            { Pins = new[] { "mixamorig:LeftFoot", "mixamorig:RightFoot" }, PinTurns = rest });
        Matrix[] squat = Posed(turns, down);
        float slid = Vector3.Distance(squat[foot].Translation, before[foot].Translation);
        int knee = skeleton.FindBone("mixamorig:LeftLeg");
        Check(turns.Count == 6 && slid < 0.002f && squat[knee].Translation.Y < before[knee].Translation.Y - 0.05f,
            $"a squat keeps pinned feet ({slid * 1000} mm) and bends the knees forwards");
        Check(Vector3.Distance(squat[foot].Forward, before[foot].Forward) < 0.01f, "and they stay flat");
        Console.WriteLine($"ik posing: hand missed by {miss * 1000:0.00} mm, pinned foot slid {slid * 1000:0.00} mm in a squat");
    }
}
