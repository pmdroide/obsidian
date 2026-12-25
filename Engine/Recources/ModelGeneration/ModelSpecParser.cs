using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    /// <summary>Parses .omodel text, collecting all errors (with JSON paths) and warnings.</summary>
    public static partial class ModelSpecParser
    {
        public const int MaxBytes = 1024 * 1024;
        public const int MaxParts = 200;
        public const int MaxMeshVertices = 10000;

        public static readonly string[] Shapes =
            { "box", "plane", "cylinder", "cone", "sphere", "capsule", "torus", "lathe", "extrude", "sweep", "mesh", "imported" };

        public static readonly string[] Faces = { "top", "bottom", "left", "right", "front", "back", "center" };

        private static readonly string[] RootFields =
            { "version", "name", "key", "pivot", "smoothAngle", "params", "texture", "materials", "parts", "rig", "clips" };

        private static readonly string[] CommonFields =
        {
            "name", "shape", "position", "rotation", "scale", "material", "smoothAngle", "uvScale", "array",
            "radialArray", "mirror", "children", "on", "paint", "bones", "loops",
        };

        /// <summary>The parameters each shape reads; the editor builds its property fields from this too.</summary>
        public static readonly IReadOnlyDictionary<string, string[]> ShapeFields = new Dictionary<string, string[]>
        {
            ["box"] = new[] { "size", "bevel" },
            ["plane"] = new[] { "size" },
            ["cylinder"] = new[] { "radius", "radiusTop", "radiusBottom", "height", "segments", "caps" },
            ["cone"] = new[] { "radius", "height", "segments", "caps" },
            ["sphere"] = new[] { "radius", "segments", "rings" },
            ["capsule"] = new[] { "radius", "height", "segments", "rings" },
            ["torus"] = new[] { "radius", "tube", "segments", "sides" },
            ["lathe"] = new[] { "profile", "segments", "angle", "hardPoints" },
            ["extrude"] = new[] { "outline", "holes", "depth", "bevel" },
            ["sweep"] = new[] { "profile", "path", "closedPath", "twist" },
            ["mesh"] = new[] { "vertices", "faces", "uvs" },
            ["imported"] = new[] { "file", "skin" },
        };

        private static readonly Regex KeyPattern = new Regex("^[a-z0-9_]{1,48}$");
        private static readonly Regex ParamPattern = new Regex("^[A-Za-z_][A-Za-z0-9_]{0,31}$");

        /// <summary>Returns a spec even when there are errors; use it only when <c>reader.Errors</c> is empty.</summary>
        public static ModelSpec Parse(string json, out SpecReader reader)
        {
            reader = new SpecReader();
            var spec = new ModelSpec();
            if (string.IsNullOrWhiteSpace(json))
            {
                reader.Error("", "the spec is empty");
                return spec;
            }
            if (Encoding.UTF8.GetByteCount(json) > MaxBytes)
            {
                reader.Error("", "the spec is larger than 1 MB");
                return spec;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(json, SpecReader.Options);
                Read(document.RootElement, spec, reader);
            }
            catch (JsonException ex)
            {
                reader.Error("", "not valid JSON (line " + ((ex.LineNumber ?? 0) + 1) + "): " + ex.Message);
            }
            return spec;
        }

        public static string Slug(string name)
        {
            var slug = new StringBuilder();
            foreach (char c in (name ?? "").ToLowerInvariant())
            {
                if (c is >= 'a' and <= 'z' or >= '0' and <= '9') slug.Append(c);
                else if (slug.Length > 0 && slug[slug.Length - 1] != '_') slug.Append('_');
            }
            string result = slug.ToString().Trim('_');
            if (result.Length > 48) result = result.Substring(0, 48).TrimEnd('_');
            return result.Length == 0 ? "model" : result;
        }

        private static void Read(JsonElement root, ModelSpec spec, SpecReader reader)
        {
            if (!reader.Object(root, "")) return;
            reader.CheckFields(root, "", RootFields);

            int version = reader.Integer(root, "version", "", ModelSpec.CurrentVersion, 1, int.MaxValue);
            if (version > ModelSpec.CurrentVersion) reader.Error("version", "this engine reads version 1");

            spec.Name = reader.Text(root, "name", "", "model");
            string key = reader.Text(root, "key", "", null);
            if (key != null && !KeyPattern.IsMatch(key))
                reader.Error("key", "must be 1-48 characters of a-z, 0-9 and _");
            spec.Key = key != null && KeyPattern.IsMatch(key) ? key : Slug(spec.Name);

            string pivot = reader.Text(root, "pivot", "", "base");
            switch (pivot.ToLowerInvariant())
            {
                case "base": spec.Pivot = ModelPivot.Base; break;
                case "center": spec.Pivot = ModelPivot.Center; break;
                case "origin": spec.Pivot = ModelPivot.Origin; break;
                default: reader.Error("pivot", "must be base, center or origin"); break;
            }

            // Params first: everything after may use them.
            ReadParams(root, spec, reader);
            var boneNames = new HashSet<string>(StringComparer.Ordinal);
            spec.Rig = RigSpecParser.Read(reader, root, boneNames);
            spec.Clips = RigSpecParser.ReadClips(reader, root, boneNames);
            spec.SmoothAngle = reader.Number(root, "smoothAngle", "", 30, 0, 180);
            ReadTexture(root, spec, reader);
            ReadMaterials(root, spec, reader);

            if (!SpecReader.TryGet(root, "parts", out JsonElement parts)) return;
            var names = new HashSet<string>(StringComparer.Ordinal);
            int count = 0;
            ReadParts(parts, "parts", spec.Parts, spec, reader, names, ref count, 0);
            CheckPartBones(spec.Parts, spec.Rig != null, boneNames, reader);
        }

        private static void CheckPartBones(List<PartSpec> parts, bool rigged, HashSet<string> bones, SpecReader reader)
        {
            foreach (PartSpec part in parts)
            {
                reader.Id = part.Name;
                if (part.Bones != null && !rigged)
                {
                    reader.Warn(part.Path + ".bones", "the model has no rig yet, so this is ignored; add bones first");
                    part.Bones = null;
                }
                else if (part.Bones != null)
                    for (int i = 0; i < part.Bones.Count; i++)
                        if (!bones.Contains(part.Bones[i]))
                            reader.Error(part.Path + ".bones[" + i + "]", "no bone named '" + part.Bones[i] + "'" +
                                SpecReader.DidYouMean(part.Bones[i], bones));
                if (part.Skin != null && !rigged)
                {
                    reader.Warn(part.Path + ".skin", "the model has no rig yet, so this is ignored; add bones first");
                    part.Skin = null;
                }
                else if (part.Skin != null)
                    for (int i = 0; i < part.Skin.Count; i++)
                        if (part.Skin[i].Length > 0 && !bones.Contains(part.Skin[i]))
                            reader.Error(part.Path + ".skin[" + i + "]", "no bone named '" + part.Skin[i] + "'" +
                                SpecReader.DidYouMean(part.Skin[i], bones));
                CheckPartBones(part.Children, rigged, bones, reader);
            }
            reader.Id = null;
        }

        private static void ReadParams(JsonElement root, ModelSpec spec, SpecReader reader)
        {
            if (!SpecReader.TryGet(root, "params", out JsonElement parameters) || !reader.Object(parameters, "params")) return;

            var all = parameters.EnumerateObject().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            foreach (JsonProperty property in parameters.EnumerateObject())
            {
                string path = "params." + property.Name;
                if (!ParamPattern.IsMatch(property.Name) || property.Name == "min" || property.Name == "max")
                {
                    reader.Error(path, "a param name is letters, digits and _, and not min or max");
                    continue;
                }

                // A formula sees the params above it only, so there can be no cycles.
                if (property.Value.ValueKind == JsonValueKind.String)
                {
                    foreach (Match match in Regex.Matches(property.Value.GetString() ?? "", "[A-Za-z_][A-Za-z0-9_]*"))
                    {
                        if (!all.Contains(match.Value) || reader.Values.ContainsKey(match.Value)) continue;
                        reader.Error(path, "uses '" + match.Value + "', which is not defined above it (a cycle?)");
                        break;
                    }
                }

                if (!reader.TryNumber(property.Value, path, out double value)) value = 0;
                reader.Values[property.Name] = value;
                spec.Params.Add(new KeyValuePair<string, float>(property.Name, (float)value));
            }
        }

        private static void ReadMaterials(JsonElement root, ModelSpec spec, SpecReader reader)
        {
            if (!SpecReader.TryGet(root, "materials", out JsonElement materials) || !reader.Object(materials, "materials")) return;

            foreach (JsonProperty property in materials.EnumerateObject())
            {
                string path = "materials." + property.Name;
                if (!KeyPattern.IsMatch(property.Name))
                {
                    reader.Error(path, "a material name is 1-48 characters of a-z, 0-9 and _");
                    continue;
                }
                if (!reader.Object(property.Value, path)) continue;
                ModelMaterialSpec material = spec.Materials[property.Name] = ReadMaterial(property.Value, path, reader, "paint");
                ReadLayers(property.Value, path, material.Paint, spec, reader);
                if (material.Paint.Count > 0 && SpecReader.TryGet(property.Value, "color", out _))
                    WarnOffPalette(material.Color, path + ".color", spec, reader);
            }
        }

        public static ModelMaterialSpec ReadMaterial(JsonElement element, string path, SpecReader reader,
            params string[] extraFields)
        {
            reader.CheckFields(element, path, new[] { "color", "roughness", "metallic", "mat" }.Concat(extraFields).ToArray());
            var material = new ModelMaterialSpec();
            string color = reader.Text(element, "color", path, null);
            if (color != null && !TryColor(color, out material.Color))
                reader.Error(path + ".color", "must look like \"#8A5A32\"");
            material.Roughness = reader.Number(element, "roughness", path, 0.6f, 0, 1);
            material.Metallic = reader.Number(element, "metallic", path, 0, 0, 1);
            if (extraFields.Contains("emissive")) material.Emissive = reader.Number(element, "emissive", path, 0, 0, 8);
            material.Mat = reader.Text(element, "mat", path, null);
            if (material.Mat != null && !IsContentRelative(material.Mat))
            {
                reader.Error(path + ".mat", "must be a path inside Content, without '..'");
                material.Mat = null;
            }
            return material;
        }

        public static bool IsContentRelative(string path) =>
            !string.IsNullOrWhiteSpace(path) && !Path.IsPathRooted(path) && !path.Contains(':') &&
            !path.Replace('\\', '/').Split('/').Contains("..");

        public static bool TryColor(string text, out Color color)
        {
            color = new Color(128, 128, 128);
            if (text == null || text.Length != 7 || text[0] != '#') return false;
            if (!uint.TryParse(text.AsSpan(1), System.Globalization.NumberStyles.HexNumber, null, out uint rgb)) return false;
            color = new Color((int)(rgb >> 16) & 255, (int)(rgb >> 8) & 255, (int)rgb & 255);
            return true;
        }

        private static void ReadParts(JsonElement element, string path, List<PartSpec> into, ModelSpec spec,
            SpecReader reader, HashSet<string> names, ref int count, int depth)
        {
            if (element.ValueKind != JsonValueKind.Array)
            {
                reader.Error(path, "must be a list of parts");
                return;
            }
            if (depth > 16)
            {
                reader.Error(path, "groups are nested too deeply");
                return;
            }

            int i = 0;
            foreach (JsonElement item in element.EnumerateArray())
            {
                string partPath = path + "[" + i++ + "]";
                reader.Id = null;
                if (!reader.Object(item, partPath)) continue;
                if (++count > MaxParts)
                {
                    reader.Error(partPath, "more than " + MaxParts + " parts");
                    return;
                }

                var part = new PartSpec { Path = partPath };
                part.Name = reader.Text(item, "name", partPath, null);
                if (string.IsNullOrWhiteSpace(part.Name))
                {
                    reader.Error(partPath + ".name", "every part needs a name");
                    part.Name = "part_" + count;
                }
                else if (part.Name.Length > 64 || part.Name.Any(c => char.IsWhiteSpace(c) || c == '.'))
                    reader.Error(partPath + ".name", "a name has no spaces or dots and at most 64 characters");
                reader.Id = part.Name;
                if (!names.Add(part.Name))
                    reader.Error(partPath + ".name", "another part is already named '" + part.Name + "'");

                ReadPart(item, part, spec, reader);
                into.Add(part);

                if (SpecReader.TryGet(item, "children", out JsonElement children))
                {
                    ReadParts(children, partPath + ".children", part.Children, spec, reader, names, ref count, depth + 1);
                    reader.Id = part.Name;
                }
                else if (part.Shape == null)
                    reader.Error(partPath + ".shape", "a part needs a shape or children");
            }
            reader.Id = null;
        }

        private static void ReadPart(JsonElement item, PartSpec part, ModelSpec spec, SpecReader reader)
        {
            string path = part.Path;
            string shape = reader.Text(item, "shape", path, null)?.ToLowerInvariant();
            if (shape != null && !Shapes.Contains(shape))
            {
                reader.Error(path + ".shape", "unknown shape '" + shape + "'" + SpecReader.DidYouMean(shape, Shapes));
                shape = null;
            }
            part.Shape = shape;

            var known = shape == null ? CommonFields : CommonFields.Concat(ShapeFields[shape]).ToArray();
            reader.CheckFields(item, path, known);

            part.Position = reader.Vector(item, "position", path, Vector3.Zero);
            part.Rotation = reader.Vector(item, "rotation", path, Vector3.Zero);
            part.Scale = reader.Vector(item, "scale", path, Vector3.One);
            if (Math.Abs(part.Scale.X) < 1e-4f || Math.Abs(part.Scale.Y) < 1e-4f || Math.Abs(part.Scale.Z) < 1e-4f)
            {
                reader.Error(path + ".scale", "must not be zero");
                part.Scale = Vector3.One;
            }

            part.Material = reader.Text(item, "material", path, ModelSpec.DefaultMaterial);
            if (part.Material != ModelSpec.DefaultMaterial && !spec.Materials.ContainsKey(part.Material))
                reader.Error(path + ".material", "no material named '" + part.Material + "' in materials" +
                    SpecReader.DidYouMean(part.Material, spec.Materials.Keys));
            if (SpecReader.TryGet(item, "smoothAngle", out _))
                part.SmoothAngle = reader.Number(item, "smoothAngle", path, spec.SmoothAngle, 0, 180);
            part.UvScale = reader.Number(item, "uvScale", path, 1, 0.001f, 1000);
            part.Loops = reader.Integer(item, "loops", path, 0, 0, 32);
            ReadBoneList(item, part, reader);

            ReadOn(item, part, reader);
            ReadCopies(item, part, reader);
            if (shape != null) ReadShape(item, part, reader);
            ReadLayers(item, path, part.Paint, spec, reader);
            WarnMirrored(part, spec, reader);
        }

        private static void ReadBoneList(JsonElement item, PartSpec part, SpecReader reader)
        {
            if (!SpecReader.TryGet(item, "bones", out JsonElement bones)) return;
            if (bones.ValueKind != JsonValueKind.Array || bones.GetArrayLength() == 0 ||
                bones.EnumerateArray().Any(b => b.ValueKind != JsonValueKind.String))
            {
                reader.Error(part.Path + ".bones", "must be a list of bone names");
                return;
            }
            part.Bones = bones.EnumerateArray().Select(b => b.GetString()).ToList();
        }

        private static void ReadOn(JsonElement item, PartSpec part, SpecReader reader)
        {
            string on = reader.Text(item, "on", part.Path, null);
            if (on == null) return;
            int dot = on.LastIndexOf('.');
            string face = dot > 0 ? on.Substring(dot + 1).ToLowerInvariant() : null;
            if (face == null || !Faces.Contains(face))
            {
                reader.Error(part.Path + ".on", "must be \"<part>.<face>\" with a face of " + string.Join(", ", Faces));
                return;
            }
            part.On = on.Substring(0, dot);
            part.OnFace = face;
        }

        private static void ReadCopies(JsonElement item, PartSpec part, SpecReader reader)
        {
            string path = part.Path;
            if (SpecReader.TryGet(item, "array", out JsonElement array) && reader.Object(array, path + ".array"))
            {
                reader.CheckFields(array, path + ".array", new[] { "count", "offset", "rotation" });
                part.ArrayCount = reader.Integer(array, "count", path + ".array", 1, 1, MaxParts);
                part.ArrayOffset = reader.Vector(array, "offset", path + ".array", Vector3.Zero);
                part.ArrayRotation = reader.Vector(array, "rotation", path + ".array", Vector3.Zero);
            }

            if (SpecReader.TryGet(item, "radialArray", out JsonElement radial) && reader.Object(radial, path + ".radialArray"))
            {
                reader.CheckFields(radial, path + ".radialArray", new[] { "count", "axis", "angle" });
                part.RadialCount = reader.Integer(radial, "count", path + ".radialArray", 1, 1, MaxParts);
                string axis = reader.Text(radial, "axis", path + ".radialArray", "z");
                part.RadialAxis = AxisIndex(axis);
                if (part.RadialAxis < 0)
                {
                    reader.Error(path + ".radialArray.axis", "must be x, y or z");
                    part.RadialAxis = 2;
                }
                part.RadialAngle = reader.Number(radial, "angle", path + ".radialArray", 360, -360, 360);
            }

            if (SpecReader.TryGet(item, "mirror", out JsonElement mirror))
            {
                if (mirror.ValueKind != JsonValueKind.Array)
                    reader.Error(path + ".mirror", "must be a list such as [\"x\", \"y\"]");
                else
                {
                    foreach (JsonElement entry in mirror.EnumerateArray())
                    {
                        int axis = entry.ValueKind == JsonValueKind.String ? AxisIndex(entry.GetString()) : -1;
                        if (axis < 0) reader.Error(path + ".mirror", "only \"x\", \"y\" and \"z\"");
                        else if (!part.Mirror.Contains(axis)) part.Mirror.Add(axis);
                    }
                }
            }
        }

        private static int AxisIndex(string axis) => axis?.ToLowerInvariant() switch { "x" => 0, "y" => 1, "z" => 2, _ => -1 };

        private static void ReadShape(JsonElement item, PartSpec part, SpecReader reader)
        {
            string path = part.Path;
            switch (part.Shape)
            {
                case "box":
                    part.Size = ReadSize(item, path, reader, 3);
                    part.Bevel = reader.Number(item, "bevel", path, 0, 0, 1000);
                    if (part.Bevel > 0 && part.Bevel * 2 >= Math.Min(part.Size.X, Math.Min(part.Size.Y, part.Size.Z)))
                    {
                        part.Bevel = 0.49f * Math.Min(part.Size.X, Math.Min(part.Size.Y, part.Size.Z));
                        reader.Warn(path + ".bevel", "must be less than half of the smallest size; cut to " +
                            part.Bevel.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    break;
                case "plane":
                    part.Size = ReadSize(item, path, reader, 2);
                    break;
                case "cylinder":
                case "cone":
                    part.Radius = reader.Size(item, "radius", path, 0.5f);
                    part.RadiusBottom = part.Radius;
                    part.RadiusTop = part.Shape == "cone" ? 0 : part.Radius;
                    if (part.Shape == "cylinder")
                    {
                        // Unlike other sizes, one of the two ends may be 0 (a pointed cylinder).
                        part.RadiusTop = reader.Number(item, "radiusTop", path, part.RadiusTop, 0, 1000);
                        part.RadiusBottom = reader.Number(item, "radiusBottom", path, part.RadiusBottom, 0, 1000);
                        if (part.RadiusTop <= 0 && part.RadiusBottom <= 0)
                            reader.Error(path + ".radiusTop", "radiusTop and radiusBottom cannot both be 0");
                    }
                    part.Height = reader.Size(item, "height", path, 1);
                    part.Segments = reader.Integer(item, "segments", path, 24, 3, 128);
                    part.Caps = reader.Flag(item, "caps", path, true);
                    break;
                case "sphere":
                    part.Radius = reader.Size(item, "radius", path, 0.5f);
                    part.Segments = reader.Integer(item, "segments", path, 24, 3, 128);
                    part.Rings = reader.Integer(item, "rings", path, 16, 2, 128);
                    break;
                case "capsule":
                    part.Radius = reader.Size(item, "radius", path, 0.25f);
                    part.Height = reader.Size(item, "height", path, 1);
                    part.Segments = reader.Integer(item, "segments", path, 24, 3, 128);
                    part.Rings = reader.Integer(item, "rings", path, 16, 2, 128);
                    if (part.Height < part.Radius * 2 - 1e-5f)
                        reader.Error(path + ".height", "is the total height, so it must be at least twice the radius");
                    break;
                case "torus":
                    part.Radius = reader.Size(item, "radius", path, 0.5f);
                    part.Tube = reader.Size(item, "tube", path, 0.1f);
                    part.Segments = reader.Integer(item, "segments", path, 24, 3, 128);
                    part.Sides = reader.Integer(item, "sides", path, 12, 3, 128);
                    if (part.Tube >= part.Radius) reader.Error(path + ".tube", "must be smaller than the radius");
                    break;
                case "lathe":
                    ReadLathe(item, part, reader);
                    break;
                case "extrude":
                    ReadExtrude(item, part, reader);
                    break;
                case "sweep":
                    ReadSweep(item, part, reader);
                    break;
                case "mesh":
                    ReadMesh(item, part, reader);
                    break;
                case "imported":
                    ReadImported(item, part, reader);
                    break;
            }
        }

        private static Vector3 ReadSize(JsonElement item, string path, SpecReader reader, int count)
        {
            if (!SpecReader.TryGet(item, "size", out JsonElement value)) return new Vector3(1, 1, count == 3 ? 1 : 0);
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != count)
            {
                reader.Error(path + ".size", "must be a list of " + count + " numbers in metres");
                return Vector3.One;
            }
            var size = new float[] { 1, 1, 0 };
            int i = 0;
            foreach (JsonElement entry in value.EnumerateArray())
            {
                string field = path + ".size[" + i + "]";
                if (reader.TryNumber(entry, field, out double number))
                {
                    if (number <= 0 || number > 1000) reader.Error(field, "must be > 0 and at most 1000 m");
                    else size[i] = (float)number;
                }
                i++;
            }
            return new Vector3(size[0], size[1], size[2]);
        }

        private static void ReadLathe(JsonElement item, PartSpec part, SpecReader reader)
        {
            string path = part.Path;
            part.Segments = reader.Integer(item, "segments", path, 24, 3, 128);
            part.Angle = reader.Number(item, "angle", path, 360, 1, 360);
            if (SpecReader.TryGet(item, "profile", out JsonElement profile))
                part.Profile = reader.Points2(profile, path + ".profile", 2, 256);
            else reader.Error(path + ".profile", "a lathe needs a profile [[r, z], ...]");

            if (part.Profile != null)
                for (int i = 0; i < part.Profile.Count; i++)
                    if (part.Profile[i].X < 0) reader.Error(path + ".profile[" + i + "]", "the radius must not be negative");

            if (!SpecReader.TryGet(item, "hardPoints", out JsonElement hard)) return;
            if (hard.ValueKind != JsonValueKind.Array)
            {
                reader.Error(path + ".hardPoints", "must be a list of point numbers");
                return;
            }
            foreach (JsonElement entry in hard.EnumerateArray())
            {
                if (entry.ValueKind == JsonValueKind.Number && entry.TryGetInt32(out int index) && index >= 0 &&
                    index < (part.Profile?.Count ?? 0))
                    part.HardPoints.Add(index);
                else reader.Error(path + ".hardPoints", "holds numbers of profile points, starting at 0");
            }
        }

        private static void ReadExtrude(JsonElement item, PartSpec part, SpecReader reader)
        {
            string path = part.Path;
            part.Depth = reader.Size(item, "depth", path, 1);
            part.Bevel = reader.Number(item, "bevel", path, 0, 0, 1000);
            if (part.Bevel > 0 && part.Bevel * 2 >= part.Depth)
            {
                part.Bevel = 0.49f * part.Depth;
                reader.Warn(path + ".bevel", "must be less than half of the depth; cut to " +
                    part.Bevel.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
            }
            if (SpecReader.TryGet(item, "outline", out JsonElement outline))
                part.Outline = reader.Points2(outline, path + ".outline", 3, 1024);
            else reader.Error(path + ".outline", "an extrude needs an outline [[x, y], ...]");

            if (!SpecReader.TryGet(item, "holes", out JsonElement holes)) return;
            if (holes.ValueKind != JsonValueKind.Array || holes.GetArrayLength() > 32)
            {
                reader.Error(path + ".holes", "must be a list of at most 32 outlines");
                return;
            }
            int i = 0;
            foreach (JsonElement hole in holes.EnumerateArray())
                part.Holes.Add(reader.Points2(hole, path + ".holes[" + i++ + "]", 3, 256));
        }

        private static void ReadSweep(JsonElement item, PartSpec part, SpecReader reader)
        {
            string path = part.Path;
            if (SpecReader.TryGet(item, "profile", out JsonElement profile))
                part.Profile = reader.Points2(profile, path + ".profile", 3, 64);
            else reader.Error(path + ".profile", "a sweep needs a profile: a closed loop [[x, y], ...]");
            part.ClosedPath = reader.Flag(item, "closedPath", path, false);
            part.Twist = reader.Number(item, "twist", path, 0, -3600, 3600);
            if (SpecReader.TryGet(item, "path", out JsonElement sweepPath))
                part.SweepPath = reader.Points3(sweepPath, path + ".path", part.ClosedPath ? 3 : 2, 512);
            else reader.Error(path + ".path", "a sweep needs a path [[x, y, z], ...]");

            if (part.SweepPath == null) return;
            int count = part.SweepPath.Count;
            for (int i = 0; i < (part.ClosedPath ? count : count - 1); i++)
                if (Vector3.DistanceSquared(part.SweepPath[i], part.SweepPath[(i + 1) % count]) < 1e-8f)
                    reader.Error(path + ".path[" + (i + 1) % count + "]", "is the same point as the one before it");
        }

        // The geometry is in a side file; "skin" names the bones its weights refer to.
        private static void ReadImported(JsonElement item, PartSpec part, SpecReader reader)
        {
            part.File = reader.Text(item, "file", part.Path, null);
            if (part.File == null) reader.Error(part.Path + ".file", "an imported part needs its .omesh file");

            if (!SpecReader.TryGet(item, "skin", out JsonElement skin)) return;
            if (skin.ValueKind != JsonValueKind.Array || skin.GetArrayLength() == 0 ||
                skin.EnumerateArray().Any(b => b.ValueKind != JsonValueKind.String))
            {
                reader.Error(part.Path + ".skin", "must be a list of bone names");
                return;
            }
            part.Skin = skin.EnumerateArray().Select(b => b.GetString()).ToList();
        }

        private static void ReadMesh(JsonElement item, PartSpec part, SpecReader reader)
        {
            string path = part.Path;
            if (SpecReader.TryGet(item, "vertices", out JsonElement vertices))
                part.Vertices = reader.Points3(vertices, path + ".vertices", 3, MaxMeshVertices);
            else reader.Error(path + ".vertices", "a mesh needs vertices [[x, y, z], ...]");

            if (SpecReader.TryGet(item, "uvs", out JsonElement uvs))
            {
                part.Uvs = reader.Points2(uvs, path + ".uvs", 3, MaxMeshVertices);
                if (part.Vertices != null && part.Uvs.Count != part.Vertices.Count)
                    reader.Error(path + ".uvs", "needs one entry per vertex");
            }

            if (!SpecReader.TryGet(item, "faces", out JsonElement faces) || faces.ValueKind != JsonValueKind.Array)
            {
                reader.Error(path + ".faces", "a mesh needs faces [[i, j, k], ...]");
                return;
            }
            if (faces.GetArrayLength() > 40000)
            {
                reader.Error(path + ".faces", "more than 40000 faces");
                return;
            }

            part.Faces = new List<int[]>();
            int f = 0, vertexCount = part.Vertices?.Count ?? 0;
            foreach (JsonElement face in faces.EnumerateArray())
            {
                string facePath = path + ".faces[" + f++ + "]";
                if (face.ValueKind != JsonValueKind.Array || face.GetArrayLength() < 3 || face.GetArrayLength() > 64)
                {
                    reader.Error(facePath, "a face lists 3 to 64 vertex numbers");
                    continue;
                }
                var indices = new int[face.GetArrayLength()];
                int i = 0;
                bool ok = true;
                foreach (JsonElement index in face.EnumerateArray())
                {
                    if (index.ValueKind == JsonValueKind.Number && index.TryGetInt32(out int value) && value >= 0 && value < vertexCount)
                        indices[i++] = value;
                    else ok = false;
                }
                if (ok) part.Faces.Add(indices);
                else reader.Error(facePath, "vertex numbers run from 0 to " + (vertexCount - 1));
            }
        }
    }
}
