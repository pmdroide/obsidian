using System.Text.Json.Nodes;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>Ready-made skeletons, fitted to a model's bounds in spec space.</summary>
    public static class RigPresets
    {
        public static readonly string[] Names = { "humanoid", "quadruped", "chain", "single" };

        private readonly record struct Bone(string Name, string Parent, Vector3 At, Vector3? Tail = null);

        // Fractions of the height; the right side is mirrored. x of the hand's tail (0.48) stands for the arm's reach.
        private const float ArmStart = 0.10f, ArmEnd = 0.48f;

        private static readonly Bone[] HumanoidMiddle =
        {
            new("Hips", null, new(0, 0, 0.53f)),
            new("Spine", "Hips", new(0, 0, 0.59f)),
            new("Spine1", "Spine", new(0, 0, 0.65f)),
            new("Spine2", "Spine1", new(0, 0, 0.72f)),
            new("Neck", "Spine2", new(0, 0, 0.82f)),
            new("Head", "Neck", new(0, 0, 0.87f), new Vector3(0, 0, 1)),
        };

        private static readonly Bone[] HumanoidLeft =
        {
            new("LeftShoulder", "Spine2", new(0.035f, 0, 0.80f)),
            new("LeftArm", "LeftShoulder", new(ArmStart, 0, 0.80f)),
            new("LeftForeArm", "LeftArm", new(0.25f, 0, 0.80f)),
            new("LeftHand", "LeftForeArm", new(0.40f, 0, 0.80f), new Vector3(ArmEnd, 0, 0.80f)),
            new("LeftUpLeg", "Hips", new(0.055f, 0, 0.52f)),
            new("LeftLeg", "LeftUpLeg", new(0.055f, 0, 0.285f)),
            new("LeftFoot", "LeftLeg", new(0.055f, 0, 0.05f)),
            new("LeftToeBase", "LeftFoot", new(0.055f, -0.07f, 0.015f), new Vector3(0.055f, -0.12f, 0.015f)),
        };

        // Fractions of width (x) and length (y, from the middle, head towards -Y); z of the height.
        private static readonly Bone[] QuadrupedMiddle =
        {
            new("Hips", null, new(0, 0.25f, 0.65f)),
            new("Spine", "Hips", new(0, 0.05f, 0.66f)),
            new("Chest", "Spine", new(0, -0.18f, 0.67f)),
            new("Neck", "Chest", new(0, -0.28f, 0.75f)),
            new("Head", "Neck", new(0, -0.36f, 0.86f), new Vector3(0, -0.5f, 0.84f)),
            new("Tail1", "Hips", new(0, 0.34f, 0.66f)),
            new("Tail2", "Tail1", new(0, 0.42f, 0.60f), new Vector3(0, 0.5f, 0.52f)),
        };

        private static readonly Bone[] QuadrupedLeft =
        {
            new("FrontLeftUpLeg", "Chest", new(0.28f, -0.20f, 0.55f)),
            new("FrontLeftLeg", "FrontLeftUpLeg", new(0.28f, -0.19f, 0.30f)),
            new("FrontLeftFoot", "FrontLeftLeg", new(0.28f, -0.21f, 0.08f), new Vector3(0.28f, -0.27f, 0.02f)),
            new("HindLeftUpLeg", "Hips", new(0.28f, 0.24f, 0.55f)),
            new("HindLeftLeg", "HindLeftUpLeg", new(0.28f, 0.29f, 0.30f)),
            new("HindLeftFoot", "HindLeftLeg", new(0.28f, 0.26f, 0.08f), new Vector3(0.28f, 0.20f, 0.02f)),
        };

        /// <summary>The "bones" list of a preset, or null for an unknown name.</summary>
        /// <param name="bounds">The model's bounds in spec space.</param>
        /// <param name="pivot">What the pivot adds to positions, so the root can be kept off the origin.</param>
        public static JsonArray Make(string preset, BoundingBox bounds, Vector3 pivot)
        {
            Vector3 size = bounds.Max - bounds.Min, centre = (bounds.Min + bounds.Max) / 2;
            List<Bone> bones;
            switch (preset)
            {
                case "humanoid": bones = Humanoid(bounds, size, centre); break;
                case "quadruped": bones = Quadruped(bounds, size, centre); break;
                case "chain": bones = Chain(bounds, size, centre); break;
                case "single":
                    bones = new List<Bone> { new("root", null, centre, centre + new Vector3(0, 0, Math.Max(size.Z / 2, 0.05f))) };
                    break;
                default: return null;
            }

            // Root motion is scaled by the root's distance from the origin, so it must not sit on it.
            if ((bones[0].At + pivot).Length() < 0.005f)
                bones[0] = bones[0] with { At = bones[0].At + new Vector3(0, 0, 0.01f) };

            var list = new JsonArray();
            foreach (Bone bone in bones)
            {
                var item = new JsonObject { ["name"] = bone.Name };
                if (bone.Parent != null) item["parent"] = bone.Parent;
                item["position"] = Point(bone.At);
                if (bone.Tail is { } tail) item["tail"] = Point(tail);
                list.Add(item);
            }
            return list;
        }

        private static JsonArray Point(Vector3 v) => new JsonArray(Round(v.X), Round(v.Y), Round(v.Z));

        private static double Round(float v)
        {
            double r = Math.Round((double)v, 4);
            return r == 0 ? 0 : r;
        }

        private static List<Bone> Sides(Bone[] middle, Bone[] left, Func<Vector3, Vector3> place, Func<string, string> name)
        {
            var result = new List<Bone>();
            Bone Placed(Bone bone, bool right)
            {
                string own = right ? RigNames.Swap(bone.Name) : bone.Name;
                string parent = bone.Parent == null ? null : right ? RigNames.Swap(bone.Parent) ?? bone.Parent : bone.Parent;
                Vector3 At(Vector3 fraction)
                {
                    Vector3 p = place(fraction);
                    // Mirrored about the model's middle, so that the two sides match exactly.
                    if (right) p.X = 2 * place(new Vector3(0, fraction.Y, fraction.Z)).X - p.X;
                    return p;
                }
                return new Bone(name(own), parent == null ? null : name(parent), At(bone.At),
                    bone.Tail is { } tail ? At(tail) : null);
            }
            result.AddRange(middle.Select(b => Placed(b, false)));
            result.AddRange(left.Select(b => Placed(b, false)));
            result.AddRange(left.Select(b => Placed(b, true)));
            return result;
        }

        private static List<Bone> Humanoid(BoundingBox bounds, Vector3 size, Vector3 centre)
        {
            float height = Math.Max(size.Z, 0.01f);
            float start = ArmStart * height, reach = size.X / 2;
            // From the upper arm outwards, stretched so the hand ends at the side of the model.
            float stretch = Math.Max(0.1f, (reach - start) / ((ArmEnd - ArmStart) * height));
            Vector3 Place(Vector3 f)
            {
                float x = f.X * height;
                if (f.X > ArmStart && f.Z > 0.7f) x = start + (f.X - ArmStart) * height * stretch;
                return new Vector3(centre.X + x, centre.Y + f.Y * height, bounds.Min.Z + f.Z * height);
            }
            return Sides(HumanoidMiddle, HumanoidLeft, Place, n => "mixamorig:" + n);
        }

        private static List<Bone> Quadruped(BoundingBox bounds, Vector3 size, Vector3 centre) =>
            Sides(QuadrupedMiddle, QuadrupedLeft,
                f => new Vector3(centre.X + f.X * size.X, centre.Y + f.Y * size.Y, bounds.Min.Z + f.Z * size.Z), n => n);

        private static List<Bone> Chain(BoundingBox bounds, Vector3 size, Vector3 centre)
        {
            int axis = size.Z >= size.X && size.Z >= size.Y ? 2 : size.X >= size.Y ? 0 : 1;
            Vector3 Along(float t)
            {
                Vector3 p = centre;
                if (axis == 0) p.X = bounds.Min.X + size.X * t;
                else if (axis == 1) p.Y = bounds.Min.Y + size.Y * t;
                else p.Z = bounds.Min.Z + size.Z * t;
                return p;
            }
            var bones = new List<Bone>();
            for (int i = 0; i < 4; i++)
                bones.Add(new Bone("bone_" + (i + 1), i == 0 ? null : "bone_" + i, Along(0.05f + i * 0.24f),
                    i == 3 ? Along(0.98f) : null));
            return bones;
        }
    }
}
