using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>The geometry of an "imported" part (.omesh).</summary>
    public sealed class MeshData
    {
        public Vector3[] Points = Array.Empty<Vector3>();
        /// <summary>Three point numbers per triangle, counter-clockwise from outside.</summary>
        public int[] Triangles = Array.Empty<int>();
        /// <summary>Per triangle corner.</summary>
        public Vector3[] Normals = Array.Empty<Vector3>();
        public Vector2[] Uvs = Array.Empty<Vector2>();
        /// <summary>The bones the file's weights refer to, by slot; empty without weights.</summary>
        public string[] Bones = Array.Empty<string>();
        /// <summary>Four slots and weights per point; null without weights.</summary>
        public byte[] Slots;
        public Vector4[] Weights;
    }

    /// <summary>One bone's rotations of a clip file.</summary>
    public sealed class ClipDataTrack
    {
        public float[] Times;
        /// <summary>In the bone's own space, on top of its rest pose.</summary>
        public Quaternion[] Rotations;
    }

    /// <summary>A long clip (.oclip).</summary>
    public sealed class ClipData
    {
        public float Duration = 1;
        /// <summary>The names the tracks had in the file, in track order.</summary>
        public string[] Bones = Array.Empty<string>();
        public ClipDataTrack[] Tracks = Array.Empty<ClipDataTrack>();
        /// <summary>How far the root bone is moved from its rest position.</summary>
        public float[] RootTimes = Array.Empty<float>();
        public Vector3[] RootMoves = Array.Empty<Vector3>();
    }

    /// <summary>
    /// The binary side files of an .omodel, beside its brush pictures. Named by the hash of their content and never
    /// overwritten, so undo is just the old text and a name can never find the wrong file. Thread-safe.
    /// </summary>
    public static class MeshFiles
    {
        public const string MeshExtension = ".omesh";
        public const string ClipExtension = ".oclip";
        private const int Version = 1;
        private const int MaxPoints = 1_000_000, MaxBones = 512, MaxKeys = 100_000;

        /// <summary>Every side file name an .omodel's text mentions.</summary>
        public static readonly Regex Referenced = new Regex("[0-9a-f]{20}\\.(png|omesh|oclip)", RegexOptions.Compiled);

        private static readonly object Sync = new object();
        private static readonly List<string> Folders = new List<string>();
        private static readonly Dictionary<string, object> Loaded = new Dictionary<string, object>();

        /// <summary>Makes the files in a folder findable by name. The folder need not exist yet.</summary>
        public static void Register(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return;
            lock (Sync)
                if (!Folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) Folders.Add(folder);
        }

        public static void Register(IEnumerable<string> folders)
        {
            foreach (string folder in folders) Register(folder);
        }

        /// <summary>Where a file is, or null.</summary>
        public static string Find(string name)
        {
            lock (Sync) return PaintFiles.Find(name, Folders);
        }

        private static bool IsName(string name, string extension) =>
            !string.IsNullOrEmpty(name) && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        public static string Save(string folder, MeshData mesh) => Save(folder, Encode(mesh), MeshExtension);

        public static string Save(string folder, ClipData clip) => Save(folder, Encode(clip), ClipExtension);

        private static string Save(string folder, byte[] bytes, string extension)
        {
            string name = Convert.ToHexString(SHA256.HashData(bytes), 0, 10).ToLowerInvariant() + extension;
            Directory.CreateDirectory(folder);
            Register(folder);
            string path = Path.Combine(folder, name);
            if (File.Exists(path)) return name;
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
            return name;
        }

        /// <summary>Null with a message when the file is missing or broken.</summary>
        public static MeshData LoadMesh(string name, out string error) =>
            Load(name, MeshExtension, DecodeMesh, out error);

        public static ClipData LoadClip(string name, out string error) =>
            Load(name, ClipExtension, DecodeClip, out error);

        private static T Load<T>(string name, string extension, Func<BinaryReader, T> decode, out string error)
            where T : class
        {
            error = null;
            if (!IsName(name, extension))
            {
                error = "must be a plain " + extension + " file name";
                return null;
            }
            lock (Sync)
                if (Loaded.TryGetValue(name, out object known) && known is T done) return done;
            string path = Find(name);
            if (path == null)
            {
                error = "the file '" + name + "' is missing";
                return null;
            }
            try
            {
                using var reader = new BinaryReader(new MemoryStream(File.ReadAllBytes(path)));
                T value = decode(reader);
                lock (Sync)
                {
                    if (Loaded.Count > 200) Loaded.Clear();
                    Loaded[name] = value;
                }
                return value;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
                                           or ArgumentException or FormatException)
            {
                error = "the file '" + name + "' is broken: " + ex.Message;
                return null;
            }
        }

        public static byte[] Encode(MeshData mesh)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8);
            writer.Write("OMSH"u8);
            writer.Write(Version);
            writer.Write(mesh.Points.Length);
            writer.Write(mesh.Triangles.Length / 3);
            writer.Write(mesh.Slots != null);
            foreach (Vector3 p in mesh.Points) Write(writer, p);
            foreach (int i in mesh.Triangles) writer.Write(i);
            foreach (Vector3 n in mesh.Normals) Write(writer, n);
            foreach (Vector2 uv in mesh.Uvs)
            {
                writer.Write(uv.X);
                writer.Write(uv.Y);
            }
            if (mesh.Slots != null)
            {
                writer.Write(mesh.Bones.Length);
                foreach (string bone in mesh.Bones) writer.Write(bone);
                writer.Write(mesh.Slots);
                foreach (Vector4 w in mesh.Weights)
                {
                    writer.Write(w.X);
                    writer.Write(w.Y);
                    writer.Write(w.Z);
                    writer.Write(w.W);
                }
            }
            writer.Flush();
            return stream.ToArray();
        }

        private static void Write(BinaryWriter writer, Vector3 v)
        {
            writer.Write(v.X);
            writer.Write(v.Y);
            writer.Write(v.Z);
        }

        private static MeshData DecodeMesh(BinaryReader reader)
        {
            Header(reader, "OMSH"u8);
            int points = Count(reader, MaxPoints, 12);
            int triangles = Count(reader, ModelBuilder.MaxTriangles, 12 + 3 * 20);
            bool weighted = reader.ReadBoolean();
            var mesh = new MeshData
            {
                Points = new Vector3[points], Triangles = new int[triangles * 3],
                Normals = new Vector3[triangles * 3], Uvs = new Vector2[triangles * 3],
            };
            for (int i = 0; i < points; i++) mesh.Points[i] = Vector(reader);
            for (int i = 0; i < mesh.Triangles.Length; i++)
            {
                mesh.Triangles[i] = reader.ReadInt32();
                if (mesh.Triangles[i] < 0 || mesh.Triangles[i] >= points)
                    throw new InvalidDataException("a triangle names a point that is not there");
            }
            for (int i = 0; i < mesh.Normals.Length; i++) mesh.Normals[i] = Vector(reader);
            for (int i = 0; i < mesh.Uvs.Length; i++) mesh.Uvs[i] = new Vector2(Number(reader), Number(reader));
            if (!weighted) return mesh;

            int bones = Count(reader, MaxBones, 1);
            mesh.Bones = new string[bones];
            for (int i = 0; i < bones; i++) mesh.Bones[i] = reader.ReadString();
            mesh.Slots = reader.ReadBytes(points * 4);
            if (mesh.Slots.Length != points * 4 || mesh.Slots.Any(s => s >= Math.Max(bones, 1)))
                throw new InvalidDataException("the weights name a bone that is not there");
            mesh.Weights = new Vector4[points];
            for (int i = 0; i < points; i++)
                mesh.Weights[i] = new Vector4(Number(reader), Number(reader), Number(reader), Number(reader));
            return mesh;
        }

        public static byte[] Encode(ClipData clip)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream, Encoding.UTF8);
            writer.Write("OCLP"u8);
            writer.Write(Version);
            writer.Write(clip.Duration);
            writer.Write(clip.Tracks.Length);
            for (int t = 0; t < clip.Tracks.Length; t++)
            {
                ClipDataTrack track = clip.Tracks[t];
                writer.Write(clip.Bones[t]);
                writer.Write(track.Times.Length);
                foreach (float time in track.Times) writer.Write(time);
                foreach (Quaternion q in track.Rotations)
                {
                    writer.Write(q.X);
                    writer.Write(q.Y);
                    writer.Write(q.Z);
                    writer.Write(q.W);
                }
            }
            writer.Write(clip.RootTimes.Length);
            foreach (float time in clip.RootTimes) writer.Write(time);
            foreach (Vector3 move in clip.RootMoves) Write(writer, move);
            writer.Flush();
            return stream.ToArray();
        }

        private static ClipData DecodeClip(BinaryReader reader)
        {
            Header(reader, "OCLP"u8);
            var clip = new ClipData { Duration = Number(reader) };
            if (!(clip.Duration > 0)) throw new InvalidDataException("a clip has to last");
            int tracks = Count(reader, MaxBones, 1);
            clip.Bones = new string[tracks];
            clip.Tracks = new ClipDataTrack[tracks];
            for (int t = 0; t < tracks; t++)
            {
                clip.Bones[t] = reader.ReadString();
                int keys = Count(reader, MaxKeys, 20);
                if (keys == 0) throw new InvalidDataException("a track without keys");
                var track = clip.Tracks[t] = new ClipDataTrack { Times = new float[keys], Rotations = new Quaternion[keys] };
                for (int i = 0; i < keys; i++) track.Times[i] = Number(reader);
                for (int i = 0; i < keys; i++)
                    track.Rotations[i] = new Quaternion(Number(reader), Number(reader), Number(reader), Number(reader));
            }
            int moves = Count(reader, MaxKeys, 16);
            clip.RootTimes = new float[moves];
            clip.RootMoves = new Vector3[moves];
            for (int i = 0; i < moves; i++) clip.RootTimes[i] = Number(reader);
            for (int i = 0; i < moves; i++) clip.RootMoves[i] = Vector(reader);
            return clip;
        }

        private static void Header(BinaryReader reader, ReadOnlySpan<byte> magic)
        {
            if (!reader.ReadBytes(4).AsSpan().SequenceEqual(magic)) throw new InvalidDataException("not this kind of file");
            if (reader.ReadInt32() != Version) throw new InvalidDataException("another version of the format");
        }

        // A count, checked against what is left of the file before anything is allocated for it.
        private static int Count(BinaryReader reader, int most, int bytesEach)
        {
            int count = reader.ReadInt32();
            long left = reader.BaseStream.Length - reader.BaseStream.Position;
            if (count < 0 || count > most || (long)count * bytesEach > left)
                throw new InvalidDataException("a size past the end of the file");
            return count;
        }

        private static float Number(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            return float.IsFinite(value) ? value : throw new InvalidDataException("a number that is not finite");
        }

        private static Vector3 Vector(BinaryReader reader) => new Vector3(Number(reader), Number(reader), Number(reader));
    }
}
