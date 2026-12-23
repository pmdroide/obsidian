using Microsoft.Xna.Framework;

namespace Engine.Renderer.Helper
{
    /// <summary>A 5x7 font drawn straight into pixels, for the labels on preview pictures.</summary>
    internal static class BitmapText
    {
        // Seven rows per glyph, five bits per row (bit 4 = left).
        private static readonly Dictionary<char, byte[]> Glyphs = new Dictionary<char, byte[]>
        {
            ['A'] = new byte[] { 14, 17, 17, 31, 17, 17, 17 }, ['B'] = new byte[] { 30, 17, 17, 30, 17, 17, 30 },
            ['C'] = new byte[] { 14, 17, 16, 16, 16, 17, 14 }, ['D'] = new byte[] { 30, 17, 17, 17, 17, 17, 30 },
            ['E'] = new byte[] { 31, 16, 16, 30, 16, 16, 31 }, ['F'] = new byte[] { 31, 16, 16, 30, 16, 16, 16 },
            ['G'] = new byte[] { 14, 17, 16, 23, 17, 17, 15 }, ['H'] = new byte[] { 17, 17, 17, 31, 17, 17, 17 },
            ['I'] = new byte[] { 14, 4, 4, 4, 4, 4, 14 }, ['J'] = new byte[] { 7, 2, 2, 2, 2, 18, 12 },
            ['K'] = new byte[] { 17, 18, 20, 24, 20, 18, 17 }, ['L'] = new byte[] { 16, 16, 16, 16, 16, 16, 31 },
            ['M'] = new byte[] { 17, 27, 21, 21, 17, 17, 17 }, ['N'] = new byte[] { 17, 25, 21, 19, 17, 17, 17 },
            ['O'] = new byte[] { 14, 17, 17, 17, 17, 17, 14 }, ['P'] = new byte[] { 30, 17, 17, 30, 16, 16, 16 },
            ['Q'] = new byte[] { 14, 17, 17, 17, 21, 18, 13 }, ['R'] = new byte[] { 30, 17, 17, 30, 20, 18, 17 },
            ['S'] = new byte[] { 15, 16, 16, 14, 1, 1, 30 }, ['T'] = new byte[] { 31, 4, 4, 4, 4, 4, 4 },
            ['U'] = new byte[] { 17, 17, 17, 17, 17, 17, 14 }, ['V'] = new byte[] { 17, 17, 17, 17, 17, 10, 4 },
            ['W'] = new byte[] { 17, 17, 17, 21, 21, 21, 10 }, ['X'] = new byte[] { 17, 17, 10, 4, 10, 17, 17 },
            ['Y'] = new byte[] { 17, 17, 10, 4, 4, 4, 4 }, ['Z'] = new byte[] { 31, 1, 2, 4, 8, 16, 31 },
            ['0'] = new byte[] { 14, 17, 19, 21, 25, 17, 14 }, ['1'] = new byte[] { 4, 12, 4, 4, 4, 4, 14 },
            ['2'] = new byte[] { 14, 17, 1, 2, 4, 8, 31 }, ['3'] = new byte[] { 31, 2, 4, 2, 1, 17, 14 },
            ['4'] = new byte[] { 2, 6, 10, 18, 31, 2, 2 }, ['5'] = new byte[] { 31, 16, 30, 1, 1, 17, 14 },
            ['6'] = new byte[] { 6, 8, 16, 30, 17, 17, 14 }, ['7'] = new byte[] { 31, 1, 2, 4, 8, 8, 8 },
            ['8'] = new byte[] { 14, 17, 17, 14, 17, 17, 14 }, ['9'] = new byte[] { 14, 17, 17, 15, 1, 2, 12 },
            ['.'] = new byte[] { 0, 0, 0, 0, 0, 12, 12 }, [','] = new byte[] { 0, 0, 0, 0, 12, 4, 8 },
            ['-'] = new byte[] { 0, 0, 0, 31, 0, 0, 0 }, ['_'] = new byte[] { 0, 0, 0, 0, 0, 0, 31 },
            [':'] = new byte[] { 0, 12, 12, 0, 12, 12, 0 }, ['/'] = new byte[] { 1, 1, 2, 4, 8, 16, 16 },
            ['('] = new byte[] { 2, 4, 8, 8, 8, 4, 2 }, [')'] = new byte[] { 8, 4, 2, 2, 2, 4, 8 },
            ['?'] = new byte[] { 14, 17, 1, 2, 4, 0, 4 },
        };

        public static int Width(string text, int scale) => (text.Length * 6 - 1) * scale;

        /// <summary>Draws text with a dark backing, so it reads on any picture.</summary>
        public static void Draw(Color[] pixels, int width, int height, int x, int y, string text, Color color, int scale = 2)
        {
            x = Math.Clamp(x, 2, Math.Max(2, width - Width(text, scale) - 2));
            y = Math.Clamp(y, 2, Math.Max(2, height - 7 * scale - 2));
            Fill(pixels, width, height, x - 2, y - 2, Width(text, scale) + 4, 7 * scale + 4, new Color(20, 22, 28));
            foreach (char c in text)
            {
                if (c != ' ')
                {
                    if (!Glyphs.TryGetValue(char.ToUpperInvariant(c), out byte[] rows)) rows = Glyphs['?'];
                    for (int row = 0; row < 7; row++)
                        for (int column = 0; column < 5; column++)
                            if ((rows[row] & (16 >> column)) != 0)
                                Fill(pixels, width, height, x + column * scale, y + row * scale, scale, scale, color);
                }
                x += 6 * scale;
            }
        }

        public static void Fill(Color[] pixels, int width, int height, int x, int y, int w, int h, Color color)
        {
            for (int row = Math.Max(0, y); row < Math.Min(height, y + h); row++)
                for (int column = Math.Max(0, x); column < Math.Min(width, x + w); column++)
                    pixels[row * width + column] = color;
        }
    }
}
