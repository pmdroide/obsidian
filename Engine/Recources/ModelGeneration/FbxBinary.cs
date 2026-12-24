using System.IO.Compression;
using System.Text;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>One record of an FBX file: a name, typed properties and child records.</summary>
    internal sealed class FbxNode
    {
        public readonly string Name;
        public readonly List<object> Properties = new List<object>();
        public readonly List<FbxNode> Children = new List<FbxNode>();

        public FbxNode(string name, params object[] properties)
        {
            Name = name;
            Properties.AddRange(properties);
        }

        public FbxNode Add(string name, params object[] properties)
        {
            var child = new FbxNode(name, properties);
            Children.Add(child);
            return child;
        }

        /// <summary>A line of a "Properties70" block.</summary>
        public FbxNode Property(string name, string type, string label, string flags, params object[] values)
        {
            Add("P", new object[] { name, type, label, flags }.Concat(values).ToArray());
            return this;
        }
    }

    /// <summary>The binary FBX 7.4 encoding of a node tree.</summary>
    internal static class FbxBinary
    {
        private const uint Version = 7400;
        /// <summary>Ends a list of child records.</summary>
        private const int MarkerSize = 13;

        private static readonly byte[] FooterId = Convert.FromHexString("FABCAB09D0C8D466B176FB831CF7267E");
        private static readonly byte[] FooterMagic = Convert.FromHexString("F85A8C6ADEF5D97EECE90CE3758F290B");

        public static byte[] Encode(IEnumerable<FbxNode> roots)
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);
            writer.Write(Encoding.ASCII.GetBytes("Kaydara FBX Binary  \0"));
            writer.Write((byte)0x1A);
            writer.Write((byte)0);
            writer.Write(Version);
            foreach (FbxNode node in roots) Write(writer, node);
            writer.Write(new byte[MarkerSize]);
            writer.Write(FooterId);
            writer.Write(new byte[4]);
            writer.Write(new byte[16 - stream.Position % 16]);
            writer.Write(Version);
            writer.Write(new byte[120]);
            writer.Write(FooterMagic);
            writer.Flush();
            return stream.ToArray();
        }

        private static void Write(BinaryWriter writer, FbxNode node)
        {
            long at = writer.BaseStream.Position;
            byte[] name = Encoding.UTF8.GetBytes(node.Name);
            // The end offset and the property length are filled in afterwards.
            writer.Write(0u);
            writer.Write((uint)node.Properties.Count);
            writer.Write(0u);
            writer.Write((byte)name.Length);
            writer.Write(name);

            long start = writer.BaseStream.Position;
            foreach (object property in node.Properties) WriteProperty(writer, property);
            long length = writer.BaseStream.Position - start;
            foreach (FbxNode child in node.Children) Write(writer, child);

            // Stacks and layers need the marker even when empty, or Assimp silently drops the clips.
            if (node.Children.Count > 0 || node.Properties.Count == 0 || node.Name is "AnimationStack" or "AnimationLayer")
                writer.Write(new byte[MarkerSize]);

            long end = writer.BaseStream.Position;
            writer.BaseStream.Position = at;
            writer.Write((uint)end);
            writer.BaseStream.Position = at + 8;
            writer.Write((uint)length);
            writer.BaseStream.Position = end;
        }

        private static void WriteProperty(BinaryWriter writer, object property)
        {
            switch (property)
            {
                case bool v:
                    writer.Write((byte)'C');
                    writer.Write(v ? (byte)1 : (byte)0);
                    break;
                case int v:
                    writer.Write((byte)'I');
                    writer.Write(v);
                    break;
                case long v:
                    writer.Write((byte)'L');
                    writer.Write(v);
                    break;
                case double v:
                    writer.Write((byte)'D');
                    writer.Write(v);
                    break;
                case string v:
                    byte[] text = Encoding.UTF8.GetBytes(v);
                    writer.Write((byte)'S');
                    writer.Write(text.Length);
                    writer.Write(text);
                    break;
                case byte[] v:
                    writer.Write((byte)'R');
                    writer.Write(v.Length);
                    writer.Write(v);
                    break;
                case int[] v:
                    WriteArray(writer, 'i', v, 4);
                    break;
                case long[] v:
                    WriteArray(writer, 'l', v, 8);
                    break;
                case float[] v:
                    WriteArray(writer, 'f', v, 4);
                    break;
                case double[] v:
                    WriteArray(writer, 'd', v, 8);
                    break;
                default:
                    throw new ArgumentException("FBX cannot store a " + property.GetType().Name);
            }
        }

        // Arrays are stored zlib compressed.
        private static void WriteArray(BinaryWriter writer, char type, Array values, int size)
        {
            var raw = new byte[values.Length * size];
            Buffer.BlockCopy(values, 0, raw, 0, raw.Length);
            using var packed = new MemoryStream();
            using (var zlib = new ZLibStream(packed, CompressionLevel.Optimal, true)) zlib.Write(raw);
            writer.Write((byte)type);
            writer.Write(values.Length);
            writer.Write(1);
            writer.Write((int)packed.Length);
            writer.Write(packed.ToArray());
        }
    }
}
