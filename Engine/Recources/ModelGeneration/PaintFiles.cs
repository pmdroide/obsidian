using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>
    /// Paint pictures on disk: a small PNG codec (CPU only, so it works on any thread) and the files of brush layers.
    /// A brush file is named by the hash of its content and never overwritten, so undo is just the old spec.
    /// </summary>
    public static class PaintFiles
    {
        public const string FolderExtension = ".paint";

        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        /// <summary>The paint folder that belongs to a spec file.</summary>
        public static string FolderOf(string specPath) => Path.ChangeExtension(specPath, FolderExtension);

        /// <summary>Saves an image into a folder under its content hash and returns the file name.</summary>
        public static string Save(string folder, PaintImage image)
        {
            byte[] png = Encode(image.Width, image.Height, image.Pixels);
            string name = Convert.ToHexString(SHA256.HashData(png), 0, 10).ToLowerInvariant() + ".png";
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name);
            if (File.Exists(path)) return name;
            string temp = path + ".tmp";
            File.WriteAllBytes(temp, png);
            File.Move(temp, path, overwrite: true);
            return name;
        }

        /// <summary>The first of the folders that has the file, or null.</summary>
        public static string Find(string name, IEnumerable<string> folders) =>
            folders.Where(f => !string.IsNullOrEmpty(f)).Select(f => Path.Combine(f, name)).FirstOrDefault(File.Exists);

        private static readonly Dictionary<string, PaintImage> Loaded = new Dictionary<string, PaintImage>();

        /// <summary>A loader for <see cref="ModelPainter.Bake"/>; content never changes under a name, so it is cached.</summary>
        public static Func<string, PaintImage> Loader(IReadOnlyList<string> folders) => name =>
        {
            lock (Loaded)
            {
                if (Loaded.TryGetValue(name, out PaintImage image)) return image;
                string path = Find(name, folders);
                if (path == null) return null;
                image = Decode(File.ReadAllBytes(path));
                if (image == null) return null;
                if (Loaded.Count > 200) Loaded.Clear();
                return Loaded[name] = image;
            }
        };

        public static byte[] Encode(int width, int height, Color[] pixels)
        {
            using var png = new MemoryStream();
            png.Write(Signature);
            var header = new byte[13];
            BinaryPrimitives.WriteInt32BigEndian(header, width);
            BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
            header[8] = 8;
            header[9] = 6;
            Chunk(png, "IHDR", header);

            using (var data = new MemoryStream())
            {
                using (var zlib = new ZLibStream(data, CompressionLevel.Fastest, true))
                {
                    var row = new byte[width * 4 + 1];
                    var previous = new byte[width * 4];
                    for (int y = 0; y < height; y++)
                    {
                        // The "up" filter: flat paint mostly repeats from row to row.
                        row[0] = 2;
                        for (int x = 0; x < width; x++)
                        {
                            Color c = pixels[y * width + x];
                            int i = x * 4;
                            row[i + 1] = (byte)(c.R - previous[i]);
                            row[i + 2] = (byte)(c.G - previous[i + 1]);
                            row[i + 3] = (byte)(c.B - previous[i + 2]);
                            row[i + 4] = (byte)(c.A - previous[i + 3]);
                            (previous[i], previous[i + 1], previous[i + 2], previous[i + 3]) = (c.R, c.G, c.B, c.A);
                        }
                        zlib.Write(row);
                    }
                }
                Chunk(png, "IDAT", data.ToArray());
            }
            Chunk(png, "IEND", Array.Empty<byte>());
            return png.ToArray();
        }

        /// <summary>Reads 8-bit RGB or RGBA PNGs without interlacing; null for anything else or a broken file.</summary>
        public static PaintImage Decode(byte[] png)
        {
            if (png == null || png.Length < 8 || !png.AsSpan(0, 8).SequenceEqual(Signature)) return null;
            try
            {
                int width = 0, height = 0, channels = 0;
                using var data = new MemoryStream();
                for (int at = 8; at + 12 <= png.Length;)
                {
                    int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
                    string type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
                    ReadOnlySpan<byte> body = png.AsSpan(at + 8, length);
                    if (type == "IHDR")
                    {
                        width = BinaryPrimitives.ReadInt32BigEndian(body);
                        height = BinaryPrimitives.ReadInt32BigEndian(body.Slice(4));
                        channels = body[9] == 6 ? 4 : body[9] == 2 ? 3 : 0;
                        if (body[8] != 8 || body[12] != 0 || channels == 0) return null;
                        if (width is < 1 or > 4096 || height is < 1 or > 4096) return null;
                    }
                    else if (type == "IDAT") data.Write(body);
                    else if (type == "IEND") break;
                    at += length + 12;
                }
                if (channels == 0) return null;

                data.Position = 0;
                using var zlib = new ZLibStream(data, CompressionMode.Decompress);
                int stride = width * channels;
                byte[] row = new byte[stride], previous = new byte[stride];
                var pixels = new Color[width * height];
                for (int y = 0; y < height; y++)
                {
                    int filter = zlib.ReadByte();
                    zlib.ReadExactly(row);
                    for (int i = 0; i < stride; i++)
                    {
                        int left = i >= channels ? row[i - channels] : 0, up = previous[i];
                        int corner = i >= channels ? previous[i - channels] : 0;
                        row[i] += (byte)(filter switch
                        {
                            1 => left,
                            2 => up,
                            3 => (left + up) / 2,
                            4 => Paeth(left, up, corner),
                            _ => 0,
                        });
                    }
                    for (int x = 0; x < width; x++)
                    {
                        int i = x * channels;
                        pixels[y * width + x] = new Color(row[i], row[i + 1], row[i + 2], channels == 4 ? row[i + 3] : (byte)255);
                    }
                    (row, previous) = (previous, row);
                }
                return new PaintImage(width, height, pixels);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or IndexOutOfRangeException)
            {
                return null;
            }
        }

        private static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        private static void Chunk(Stream stream, string type, byte[] body)
        {
            var bytes = new byte[body.Length + 12];
            BinaryPrimitives.WriteInt32BigEndian(bytes, body.Length);
            System.Text.Encoding.ASCII.GetBytes(type, bytes.AsSpan(4, 4));
            body.CopyTo(bytes, 8);
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8 + body.Length), Crc(bytes.AsSpan(4, body.Length + 4)));
            stream.Write(bytes);
        }

        internal static uint Crc(ReadOnlySpan<byte> bytes)
        {
            uint crc = 0xFFFFFFFF;
            foreach (byte b in bytes)
            {
                crc ^= b;
                for (int bit = 0; bit < 8; bit++) crc = (crc >> 1) ^ (0xEDB88320u & (uint)-(int)(crc & 1));
            }
            return ~crc;
        }
    }
}
