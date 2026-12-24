using System.Text.Json;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    public static partial class ModelSpecParser
    {
        private static void ReadTexture(JsonElement root, ModelSpec spec, SpecReader reader)
        {
            if (!SpecReader.TryGet(root, "texture", out JsonElement texture) || !reader.Object(texture, "texture")) return;
            reader.CheckFields(texture, "texture", new[] { "style", "density", "seed", "dither", "palette" });
            var result = new TextureSpec();

            string style = reader.Text(texture, "style", "texture", "default").ToLowerInvariant();
            if (style == "pixel") result.Pixel = true;
            else if (style != "default")
                reader.Error("texture.style", "must be default or pixel" + SpecReader.DidYouMean(style, new[] { "default", "pixel" }));

            result.Density = result.Pixel
                ? reader.Integer(texture, "density", "texture", TextureSpec.PixelDensity, 8, 64)
                : reader.Integer(texture, "density", "texture", TextureSpec.DefaultDensity, 64, 1024);
            result.Seed = reader.Integer(texture, "seed", "texture", 0, 0, int.MaxValue);
            result.Dither = reader.Number(texture, "dither", "texture", 0, 0, 1);

            if (SpecReader.TryGet(texture, "palette", out JsonElement palette))
            {
                if (palette.ValueKind != JsonValueKind.Array || palette.GetArrayLength() > TextureSpec.MaxPaletteColors)
                    reader.Error("texture.palette", "must be a list of at most " + TextureSpec.MaxPaletteColors + " colours");
                else
                {
                    int i = 0;
                    foreach (JsonElement entry in palette.EnumerateArray())
                    {
                        string path = "texture.palette[" + i++ + "]";
                        if (entry.ValueKind == JsonValueKind.String && TryColor(entry.GetString(), out Color color))
                            result.Palette.Add(color);
                        else reader.Error(path, "must look like \"#8A5A32\"");
                    }
                }
            }
            spec.Texture = result;
        }

        private static void ReadLayers(JsonElement owner, string path, List<PaintLayer> into, ModelSpec spec, SpecReader reader)
        {
            if (!SpecReader.TryGet(owner, "paint", out JsonElement layers)) return;
            string list = SpecReader.Join(path, "paint");
            if (layers.ValueKind != JsonValueKind.Array)
            {
                reader.Error(list, "must be a list of layers");
                return;
            }
            if (layers.GetArrayLength() > TextureSpec.MaxLayers)
            {
                reader.Error(list, "more than " + TextureSpec.MaxLayers + " layers");
                return;
            }

            var ids = new HashSet<string>(StringComparer.Ordinal);
            int i = 0;
            foreach (JsonElement item in layers.EnumerateArray())
            {
                string at = list + "[" + i++ + "]";
                if (!reader.Object(item, at)) continue;
                PaintLayer layer = ReadLayer(item, at, spec, reader);
                if (layer == null) continue;
                if (!ids.Add(layer.Id)) reader.Error(at + ".id", "another layer in this list is already named '" + layer.Id + "'");
                into.Add(layer);
            }
        }

        private static PaintLayer ReadLayer(JsonElement item, string path, ModelSpec spec, SpecReader reader)
        {
            var layer = new PaintLayer { Id = reader.Text(item, "id", path, null) };
            if (string.IsNullOrWhiteSpace(layer.Id))
            {
                reader.Error(path + ".id", "every layer needs an id");
                return null;
            }

            string kind = reader.Text(item, "kind", path, null)?.ToLowerInvariant();
            int index = System.Array.IndexOf(PaintLayer.Kinds, kind);
            if (index < 0)
            {
                reader.Error(path + ".kind", "must be one of " + string.Join(", ", PaintLayer.Kinds) +
                    SpecReader.DidYouMean(kind, PaintLayer.Kinds));
                return null;
            }
            layer.Kind = (PaintKind)index;
            reader.CheckFields(item, path, PaintLayer.CommonFields.Concat(PaintLayer.KindFields[layer.Kind]).ToArray());

            string face = reader.Text(item, "face", path, "all").ToLowerInvariant();
            if (!PaintLayer.Faces.Contains(face))
                reader.Error(path + ".face", "must be one of " + string.Join(", ", PaintLayer.Faces) +
                    SpecReader.DidYouMean(face, PaintLayer.Faces));
            else layer.Face = face;

            if (SpecReader.TryGet(item, "rect", out JsonElement rect))
            {
                if (rect.ValueKind != JsonValueKind.Array || rect.GetArrayLength() != 4)
                    reader.Error(path + ".rect", "must be [x0, y0, x1, y1]");
                else
                {
                    var values = new float[4];
                    int i = 0;
                    foreach (JsonElement entry in rect.EnumerateArray())
                    {
                        if (reader.TryNumber(entry, path + ".rect[" + i + "]", out double number)) values[i] = (float)number;
                        i++;
                    }
                    layer.Rect = new Vector4(values[0], values[1], values[2], values[3]);
                    layer.HasRect = true;
                    if (layer.Rect.Z <= layer.Rect.X || layer.Rect.W <= layer.Rect.Y)
                        reader.Error(path + ".rect", "x1 and y1 must be above x0 and y0");
                }
            }

            layer.Opacity = reader.Number(item, "opacity", path, 1, 0, 1);
            layer.Hidden = reader.Flag(item, "hidden", path, false);
            if (SpecReader.TryGet(item, "roughness", out _)) layer.Roughness = reader.Number(item, "roughness", path, 0.6f, 0, 1);
            if (SpecReader.TryGet(item, "metallic", out _)) layer.Metallic = reader.Number(item, "metallic", path, 0, 0, 1);

            switch (layer.Kind)
            {
                case PaintKind.Fill:
                    layer.Color = ReadColor(item, "color", path, spec, reader);
                    break;
                case PaintKind.Gradient:
                {
                    layer.From = ReadColor(item, "from", path, spec, reader, true);
                    layer.To = ReadColor(item, "to", path, spec, reader, true);
                    string direction = reader.Text(item, "direction", path, "up").ToLowerInvariant();
                    if (direction == "right") layer.Right = true;
                    else if (direction != "up") reader.Error(path + ".direction", "must be up or right");
                    break;
                }
                case PaintKind.Stripes:
                {
                    layer.Width = reader.Number(item, "width", path, 0.1f, 0.001f, 1000);
                    string along = reader.Text(item, "along", path, "x").ToLowerInvariant();
                    if (along == "y") layer.AlongY = true;
                    else if (along != "x") reader.Error(path + ".along", "must be x or y");
                    layer.Gap = reader.Number(item, "gap", path, 0, 0, 1000);
                    if (layer.Gap > 0) layer.GapColor = ReadColor(item, "gapColor", path, spec, reader);
                    if (!SpecReader.TryGet(item, "colors", out JsonElement colors) || colors.ValueKind != JsonValueKind.Array ||
                        colors.GetArrayLength() is 0 or > 16)
                        reader.Error(path + ".colors", "needs a list of 1 to 16 colours");
                    else
                    {
                        int i = 0;
                        foreach (JsonElement entry in colors.EnumerateArray())
                            layer.Colors.Add(ParseColor(entry, path + ".colors[" + i++ + "]", spec, reader, false));
                    }
                    break;
                }
                case PaintKind.Noise:
                    layer.Color = ReadColor(item, "color", path, spec, reader);
                    layer.Scale = reader.Number(item, "scale", path, 0.1f, 0.0005f, 1000);
                    if (SpecReader.TryGet(item, "stretch", out JsonElement stretch) &&
                        reader.TryVector2(stretch, path + ".stretch", out Vector2 by))
                    {
                        if (by.X <= 0 || by.Y <= 0) reader.Error(path + ".stretch", "must be above 0");
                        else layer.Stretch = by;
                    }
                    if (SpecReader.TryGet(item, "threshold", out _))
                        layer.Threshold = reader.Number(item, "threshold", path, 0.5f, 0, 1);
                    break;
                case PaintKind.Edges:
                    layer.Color = ReadColor(item, "color", path, spec, reader);
                    layer.Width = reader.Number(item, "width", path, 0.01f, 0.0005f, 1000);
                    layer.Breakup = reader.Number(item, "breakup", path, 0, 0, 1);
                    break;
                case PaintKind.Stroke:
                    layer.Color = ReadColor(item, "color", path, spec, reader);
                    layer.Size = reader.Number(item, "size", path, 0.05f, 0.001f, 1000);
                    layer.Hardness = reader.Number(item, "hardness", path, 0.8f, 0, 1);
                    if (SpecReader.TryGet(item, "points", out JsonElement points))
                        layer.Points = reader.Points2(points, path + ".points", 1, 500);
                    else reader.Error(path + ".points", "a stroke needs points [[x, y], ...]");
                    break;
                case PaintKind.Pixels:
                    ReadPixels(item, path, layer, spec, reader);
                    break;
                case PaintKind.Brush:
                    ReadBrush(item, path, layer, reader);
                    break;
                case PaintKind.Image:
                    ReadImage(item, path, layer, reader);
                    break;
            }
            return layer;
        }

        private static void ReadPixels(JsonElement item, string path, PaintLayer layer, ModelSpec spec, SpecReader reader)
        {
            if (SpecReader.TryGet(item, "at", out JsonElement at) && reader.TryVector2(at, path + ".at", out Vector2 point))
                layer.At = point;

            if (SpecReader.TryGet(item, "colors", out JsonElement colors) && reader.Object(colors, path + ".colors"))
                foreach (JsonProperty property in colors.EnumerateObject())
                {
                    string where = path + ".colors." + property.Name;
                    if (property.Name.Length != 1 || property.Name is "." or " ")
                        reader.Error(where, "a key is one character, not '.' or space (those are see-through)");
                    else layer.Ink[property.Name[0]] = ParseColor(property.Value, where, spec, reader, false);
                }

            if (!SpecReader.TryGet(item, "rows", out JsonElement rows) || rows.ValueKind != JsonValueKind.Array ||
                rows.GetArrayLength() is 0 or > TextureSpec.MaxPixelRows)
            {
                reader.Error(path + ".rows", "needs a list of 1 to " + TextureSpec.MaxPixelRows + " texts");
                return;
            }
            int j = 0;
            foreach (JsonElement entry in rows.EnumerateArray())
            {
                string where = path + ".rows[" + j++ + "]";
                if (entry.ValueKind != JsonValueKind.String)
                {
                    reader.Error(where, "must be a text");
                    continue;
                }
                string row = entry.GetString() ?? "";
                if (row.Length is 0 or > TextureSpec.MaxPixelRows)
                    reader.Error(where, "must be 1 to " + TextureSpec.MaxPixelRows + " characters");
                else if (layer.Rows.Count > 0 && row.Length != layer.Rows[0].Length)
                    reader.Error(where, "has " + row.Length + " characters, the first row has " + layer.Rows[0].Length);
                foreach (char c in row.Where(c => c is not ('.' or ' ') && !layer.Ink.ContainsKey(c)).Distinct())
                    reader.Error(where, "'" + c + "' is not in colors (use . for see-through)");
                layer.Rows.Add(row);
            }
        }

        private static void ReadBrush(JsonElement item, string path, PaintLayer layer, SpecReader reader)
        {
            if (!SpecReader.TryGet(item, "files", out JsonElement files) || !reader.Object(files, path + ".files")) return;
            foreach (JsonProperty property in files.EnumerateObject())
            {
                string where = path + ".files." + property.Name;
                if (property.Name == "all" || !PaintLayer.Faces.Contains(property.Name))
                    reader.Error(where, "the key is a face: front, back, left, right, top, bottom or side");
                else if (property.Value.ValueKind != JsonValueKind.String || !IsPaintFile(property.Value.GetString()))
                    reader.Error(where, "must be a plain .png file name");
                else layer.Files[property.Name] = property.Value.GetString();
            }
        }

        // A picture laid on the part through its own UVs: the base colour, and optionally grey roughness and metallic.
        private static void ReadImage(JsonElement item, string path, PaintLayer layer, SpecReader reader)
        {
            if (!SpecReader.TryGet(item, "files", out JsonElement files) || !reader.Object(files, path + ".files")) return;
            foreach (JsonProperty property in files.EnumerateObject())
            {
                string where = path + ".files." + property.Name;
                if (property.Name is not ("base" or "roughness" or "metallic"))
                    reader.Error(where, "the key is base, roughness or metallic");
                else if (property.Value.ValueKind != JsonValueKind.String || !IsPaintFile(property.Value.GetString()))
                    reader.Error(where, "must be a plain .png file name");
                else layer.Files[property.Name] = property.Value.GetString();
            }
        }

        private static bool IsPaintFile(string name) =>
            !string.IsNullOrWhiteSpace(name) && name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) &&
            name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        private static Color ReadColor(JsonElement owner, string name, string path, ModelSpec spec, SpecReader reader,
            bool alpha = false)
        {
            if (SpecReader.TryGet(owner, name, out JsonElement value))
                return ParseColor(value, path + "." + name, spec, reader, alpha);
            reader.Error(path + "." + name, "this layer needs a colour");
            return Color.Gray;
        }

        private static Color ParseColor(JsonElement value, string path, ModelSpec spec, SpecReader reader, bool alpha)
        {
            string text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            byte opacity = 255;
            if (alpha && text is { Length: 9 } &&
                byte.TryParse(text.AsSpan(7), System.Globalization.NumberStyles.HexNumber, null, out byte a))
            {
                opacity = a;
                text = text.Substring(0, 7);
            }
            if (!TryColor(text, out Color color))
            {
                reader.Error(path, "must look like \"#8A5A32\"" + (alpha ? " or \"#8A5A3280\"" : ""));
                return Color.Gray;
            }
            if (opacity > 0) WarnOffPalette(color, path, spec, reader);
            color.A = opacity;
            return color;
        }

        private static void WarnOffPalette(Color color, string path, ModelSpec spec, SpecReader reader)
        {
            if (spec.Texture is not { Pixel: true } texture || texture.Palette.Count == 0 || texture.Palette.Contains(color)) return;
            Color nearest = texture.Palette.OrderBy(c => (c.R - color.R) * (c.R - color.R) +
                (c.G - color.G) * (c.G - color.G) + (c.B - color.B) * (c.B - color.B)).First();
            reader.Warn(path, "not in the palette, it will be drawn as " + Hex(nearest));
        }

        private static string Hex(Color color) => "#" + color.R.ToString("X2") + color.G.ToString("X2") + color.B.ToString("X2");

        private static void WarnMirrored(PartSpec part, ModelSpec spec, SpecReader reader)
        {
            if (part.Mirror.Count == 0) return;
            IEnumerable<PaintLayer> layers = part.Paint;
            if (spec.Materials.TryGetValue(part.Material, out ModelMaterialSpec material)) layers = layers.Concat(material.Paint);
            if (layers.Any(l => l.Kind is PaintKind.Pixels or PaintKind.Brush))
                reader.Warn(part.Path + ".mirror", "the mirrored copy shows its pixel art or brush strokes mirrored");
        }
    }
}
