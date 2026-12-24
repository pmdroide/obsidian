using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>The "rig" block of a model: bones in spec space (metres, Z up, before the pivot offset).</summary>
    public sealed class RigSpec
    {
        public const int MaxBones = 128;
        public const float DefaultFalloff = 4;

        /// <summary>Higher makes tighter joints (1..12).</summary>
        public float Falloff = DefaultFalloff;
        /// <summary>Parents come before their children.</summary>
        public readonly List<BoneSpec> Bones = new List<BoneSpec>();
    }

    public sealed class BoneSpec
    {
        public string Name;
        /// <summary>Index in <see cref="RigSpec.Bones"/>, or -1 for the root.</summary>
        public int Parent = -1;
        public Vector3 Position;
        /// <summary>Where the bone ends, for drawing and weights; filled in when the spec leaves it out.</summary>
        public Vector3 Tail;
    }

    /// <summary>The way from a key to the next one.</summary>
    public enum ClipEase { Smooth, Linear, Hold }

    /// <summary>One clip of the "clips" block, which stands beside "rig".</summary>
    public sealed class ClipSpec
    {
        public const int MaxClips = 32, MaxKeys = 300;
        public const float MaxDuration = 60;

        public string Name;
        public float Duration = 1;
        /// <summary>At the end every bone is back at its first key.</summary>
        public bool Loop;
        /// <summary>In time order.</summary>
        public readonly List<ClipKey> Keys = new List<ClipKey>();
        /// <summary>A .oclip that holds the motion instead of keys, or null.</summary>
        public string File;
        /// <summary>The bone each track of the file moves ("" = none); null = the names the file has.</summary>
        public List<string> FileBones;
    }

    public sealed class ClipKey
    {
        public float Time;
        public ClipEase Ease;
        /// <summary>Bone name to degrees in the bone's own space, on top of its rest pose.</summary>
        public readonly Dictionary<string, Vector3> Pose = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        /// <summary>Moves the root bone, in metres; null = this key does not say.</summary>
        public Vector3? Root;
    }

    /// <summary>A bone of a built model, in the same space as its vertices.</summary>
    public sealed record RigBone(string Name, int Parent, Vector3 Head, Vector3 Tail);

    /// <summary>Which side a bone name is on. Everything that mirrors uses this.</summary>
    public static class RigNames
    {
        /// <summary>The name of the same bone on the other side, or null when the name has no side.</summary>
        public static string Swap(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var (left, right) in new[] { ("Left", "Right"), ("left", "right") })
            {
                int l = name.IndexOf(left, StringComparison.Ordinal);
                int r = name.IndexOf(right, StringComparison.Ordinal);
                if (l >= 0 && (r < 0 || l < r)) return name.Substring(0, l) + right + name.Substring(l + left.Length);
                if (r >= 0) return name.Substring(0, r) + left + name.Substring(r + right.Length);
            }
            if (name.Length > 2 && name[name.Length - 2] == '_')
            {
                char side = name[name.Length - 1];
                char other = side switch { 'L' => 'R', 'R' => 'L', 'l' => 'r', 'r' => 'l', _ => '\0' };
                if (other != '\0') return name.Substring(0, name.Length - 1) + other;
            }
            return null;
        }
    }
}
