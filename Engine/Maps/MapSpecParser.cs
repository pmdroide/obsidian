using System.Text.Json;
using System.Text.RegularExpressions;
using Engine.Recources.ModelGeneration;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>Reads a .omap and reports every problem with its JSON path.</summary>
    public static class MapSpecParser
    {
        private const int MaxBytes = 2 * 1024 * 1024;
        private const int MaxNodes = 2000;
        private const float Range = 500;

        private static readonly Regex IdPattern = new Regex("^[a-z0-9_]{1,48}$", RegexOptions.CultureInvariant);
        private static readonly string[] Sides = { "north", "east", "south", "west" };

        private static readonly string[] Common = { "id", "type", "name", "level", "locked", "tags", "components" };

        public static readonly IReadOnlyDictionary<string, string[]> TypeFields = new Dictionary<string, string[]>
        {
            ["room"] = new[] { "rect", "outline", "height", "wall", "floor", "ceiling", "walls", "thickness", "scenery", "roof", "roofheight" },
            ["wall"] = new[] { "points", "height", "thickness", "closed", "material" },
            ["door"] = new[] { "in", "wall", "between", "on", "segment", "at", "offset", "width", "height", "sill", "asset" },
            ["window"] = new[] { "in", "wall", "between", "on", "segment", "at", "offset", "width", "height", "sill", "asset" },
            ["opening"] = new[] { "in", "wall", "between", "on", "segment", "at", "offset", "width", "height", "sill", "asset" },
            ["floor"] = new[] { "rect", "outline", "thickness", "material" },
            ["stairs"] = new[] { "from", "to", "rise", "width", "step", "material" },
            ["ramp"] = new[] { "from", "to", "rise", "width", "material" },
            ["block"] = new[] { "size", "at", "rotate", "material" },
            ["terrain"] = new[] { "rect", "cell", "features", "material", "slopematerial", "slopeangle", "sculpt" },
            ["path"] = new[] { "points", "width", "smooth", "flattenterrain", "material" },
            ["water"] = new[] { "rect", "surface", "depth", "material" },
            ["place"] = new[] { "asset", "at", "in", "against", "rotate", "scale", "drop", "array", "size", "material" },
            ["structure"] = new[] { "structure", "at", "rotate", "anchor" },
            ["scatter"] = new[] { "assets", "rect", "outline", "count", "density", "mindistance", "scale", "aligntoslope", "avoid" },
            ["light"] = new[] { "kind", "color", "intensity", "radius", "angle", "target", "shadows", "at", "in", "height" },
            ["zone"] = new[] { "rect", "height", "script" },
            ["spawn"] = new[] { "at", "facing", "kind", "camera" },
            ["group"] = new[] { "at", "rotate", "children", "use" },
        };

        public static MapSpec Parse(string json, out SpecReader reader)
        {
            reader = new SpecReader();
            var spec = new MapSpec();
            if (json == null || json.Length > MaxBytes)
            {
                reader.Error("", "a map is at most 2 MB; split it or use fewer points");
                return spec;
            }

            try
            {
                using var document = JsonDocument.Parse(json, SpecReader.Options);
                Read(document.RootElement, spec, reader);
            }
            catch (JsonException ex)
            {
                reader.Error("", "not valid JSON: line " + (ex.LineNumber + 1) + ", column " + (ex.BytePositionInLine + 1));
            }
            return spec;
        }

        private static void Read(JsonElement root, MapSpec spec, SpecReader reader)
        {
            if (!reader.Object(root, "")) return;
            reader.CheckFields(root, "", new[] { "version", "name", "seed", "levels", "materials", "defaults", "nodes" });
            reader.Integer(root, "version", "", MapSpec.CurrentVersion, 1, MapSpec.CurrentVersion);
            spec.Name = reader.Text(root, "name", "", "map");
            spec.Seed = reader.Integer(root, "seed", "", 1, int.MinValue, int.MaxValue);

            if (SpecReader.TryGet(root, "levels", out JsonElement levels) && reader.Object(levels, "levels"))
                foreach (JsonProperty level in levels.EnumerateObject())
                    if (reader.TryNumber(level.Value, "levels." + level.Name, out double z))
                        spec.Levels[level.Name] = (float)Math.Clamp(z, -Range, Range);

            if (SpecReader.TryGet(root, "materials", out JsonElement materials) && reader.Object(materials, "materials"))
                foreach (JsonProperty property in materials.EnumerateObject())
                {
                    string path = "materials." + property.Name;
                    if (!IdPattern.IsMatch(property.Name)) reader.Error(path, "a material name is 1-48 characters of a-z, 0-9 and _");
                    else if (reader.Object(property.Value, path))
                        spec.Materials[property.Name] = ModelSpecParser.ReadMaterial(property.Value, path, reader, "emissive");
                }

            if (SpecReader.TryGet(root, "defaults", out JsonElement defaults) && reader.Object(defaults, "defaults"))
            {
                reader.CheckFields(defaults, "defaults", new[] { "wallHeight", "wallThickness", "wall", "floor", "ceiling" });
                spec.WallHeight = reader.Size(defaults, "wallHeight", "defaults", 3);
                spec.WallThickness = reader.Size(defaults, "wallThickness", "defaults", 0.2f);
                spec.WallMaterial = MaterialName(defaults, "wall", "defaults", spec, reader);
                spec.FloorMaterial = MaterialName(defaults, "floor", "defaults", spec, reader);
                spec.CeilingMaterial = MaterialName(defaults, "ceiling", "defaults", spec, reader);
            }

            if (!SpecReader.TryGet(root, "nodes", out JsonElement nodes)) return;
            var ids = new Dictionary<string, MapNode>(StringComparer.Ordinal);
            int count = 0;
            ReadNodes(nodes, "nodes", spec.Nodes, spec, reader, ids, ref count, 0);
            CheckReferences(spec.Nodes, ids, reader);
        }

        private static string MaterialName(JsonElement obj, string field, string path, MapSpec spec, SpecReader reader)
        {
            string name = reader.Text(obj, field, path, null);
            if (name != null && !spec.Materials.ContainsKey(name))
                reader.Error(SpecReader.Join(path, field), "material '" + name + "' is not in materials" +
                    SpecReader.DidYouMean(name, spec.Materials.Keys));
            return name;
        }

        private static void ReadNodes(JsonElement list, string path, List<MapNode> into, MapSpec spec, SpecReader reader,
            Dictionary<string, MapNode> ids, ref int count, int depth)
        {
            if (list.ValueKind != JsonValueKind.Array)
            {
                reader.Error(path, "must be a list of nodes");
                return;
            }
            if (depth > 8)
            {
                reader.Error(path, "groups are nested too deeply");
                return;
            }

            int index = 0;
            foreach (JsonElement element in list.EnumerateArray())
            {
                string at = path + "[" + index++ + "]";
                if (++count > MaxNodes)
                {
                    reader.Error(path, "a map has at most " + MaxNodes + " nodes; merge props with array or scatter");
                    return;
                }
                if (!reader.Object(element, at)) continue;

                reader.Id = null;
                var node = new MapNode { Path = at, Order = count };
                node.Id = reader.Text(element, "id", at, null);
                if (node.Id == null || !IdPattern.IsMatch(node.Id))
                {
                    reader.Error(at + ".id", "every node needs an id of 1-48 characters of a-z, 0-9 and _");
                    continue;
                }
                reader.Id = node.Id;
                if (!ids.TryAdd(node.Id, node))
                {
                    reader.Error(at + ".id", "the id '" + node.Id + "' is used twice");
                    continue;
                }

                node.Type = reader.Text(element, "type", at, null);
                if (node.Type == null || !TypeFields.TryGetValue(node.Type, out string[] fields))
                {
                    reader.Error(at + ".type", "unknown node type '" + node.Type + "'" + SpecReader.DidYouMean(node.Type, TypeFields.Keys));
                    continue;
                }
                reader.CheckFields(element, at, Common.Concat(fields).ToArray());
                ReadCommon(element, node, spec, reader);
                ReadFields(element, node, spec, reader);
                into.Add(node);

                if (node.Type == "group" && SpecReader.TryGet(element, "children", out JsonElement children))
                    ReadNodes(children, at + ".children", node.Children, spec, reader, ids, ref count, depth + 1);
                reader.Id = null;
            }
        }

        private static void ReadCommon(JsonElement element, MapNode node, MapSpec spec, SpecReader reader)
        {
            string path = node.Path;
            node.Name = reader.Text(element, "name", path, null);
            node.Locked = reader.Flag(element, "locked", path, false);
            if (SpecReader.TryGet(element, "level", out JsonElement level))
            {
                if (level.ValueKind == JsonValueKind.String && !level.GetString().StartsWith("="))
                {
                    if (spec.Levels.TryGetValue(level.GetString(), out float z)) node.Level = z;
                    else reader.Error(path + ".level", "no level is called '" + level.GetString() + "'" +
                        SpecReader.DidYouMean(level.GetString(), spec.Levels.Keys));
                }
                else if (reader.TryNumber(level, path + ".level", out double number))
                    node.Level = (float)Math.Clamp(number, -Range, Range);
            }
            if (SpecReader.TryGet(element, "tags", out JsonElement tags) && tags.ValueKind == JsonValueKind.Array)
                foreach (JsonElement tag in tags.EnumerateArray())
                    if (tag.ValueKind == JsonValueKind.String) node.Tags.Add(tag.GetString());

            if (!SpecReader.TryGet(element, "components", out JsonElement components)) return;
            if (components.ValueKind != JsonValueKind.Array)
            {
                reader.Error(path + ".components", "must be a list");
                return;
            }
            int i = 0;
            foreach (JsonElement component in components.EnumerateArray())
            {
                string at = path + ".components[" + i++ + "]";
                string type = reader.Text(component, "type", at, null);
                if (type == null || Components.ComponentRegistry.All.All(d => d.Id != type))
                    reader.Error(at + ".type", "unknown component '" + type + "'" +
                        SpecReader.DidYouMean(type, Components.ComponentRegistry.All.Select(d => d.Id)));
                else node.Components.Add(component.Clone());
            }
        }

        private static void ReadFields(JsonElement e, MapNode node, MapSpec spec, SpecReader reader)
        {
            string path = node.Path;
            string type = node.Type;

            node.Rect = Rect(e, "rect", path, reader);
            if (SpecReader.TryGet(e, "outline", out JsonElement outline))
                node.Outline = Outline(outline, path + ".outline", reader);
            if (SpecReader.TryGet(e, "points", out JsonElement points))
                node.Points = reader.Points2(points, path + ".points", 2, 500);
            if (SpecReader.TryGet(e, "height", out _)) node.Height = reader.Size(e, "height", path, 1);
            if (SpecReader.TryGet(e, "thickness", out _)) node.Thickness = reader.Size(e, "thickness", path, 0.2f);
            node.Closed = reader.Flag(e, "closed", path, false);
            if (SpecReader.TryGet(e, "material", out _)) node.Material = MaterialName(e, "material", path, spec, reader);

            switch (type)
            {
                case "room":
                    if (node.Rect == null && node.Outline == null) reader.Error(path + ".rect", "a room needs rect [x0, y0, x1, y1] or outline");
                    node.Wall = MaterialName(e, "wall", path, spec, reader);
                    node.Floor = MaterialName(e, "floor", path, spec, reader);
                    if (SpecReader.TryGet(e, "ceiling", out JsonElement ceiling))
                    {
                        if (ceiling.ValueKind == JsonValueKind.False) node.HasCeiling = false;
                        else if (ceiling.ValueKind != JsonValueKind.True) node.Ceiling = MaterialName(e, "ceiling", path, spec, reader);
                    }
                    if (SpecReader.TryGet(e, "walls", out JsonElement walls))
                    {
                        node.Walls = new List<string>();
                        if (walls.ValueKind != JsonValueKind.Array) reader.Error(path + ".walls", "must be a list of sides");
                        else
                            foreach (JsonElement side in walls.EnumerateArray())
                            {
                                string name = side.ValueKind == JsonValueKind.Number ? side.GetRawText() : side.ToString();
                                if (!Sides.Contains(name) && !int.TryParse(name, out _))
                                    reader.Error(path + ".walls", "sides are north, east, south, west or an index");
                                node.Walls.Add(name);
                            }
                    }
                    node.Scenery = reader.Flag(e, "scenery", path, false);
                    node.Roof = reader.Text(e, "roof", path, null);
                    if (node.Roof != null && node.Roof != "gable") reader.Error(path + ".roof", "is gable");
                    else if (node.Roof != null && node.Rect == null) reader.Error(path + ".roof", "a gable roof needs a room with a rect, not an outline");
                    node.RoofHeight = reader.Number(e, "roofHeight", path, 1.5f, 0.2f, 20);
                    break;

                case "wall":
                    if (node.Points == null) reader.Error(path + ".points", "a wall needs points [[x, y], ...]");
                    break;

                case "path":
                    if (node.Points == null) reader.Error(path + ".points", "a path needs points [[x, y], ...]");
                    node.Width = SpecReader.TryGet(e, "width", out _) ? reader.Size(e, "width", path, 2) : 2;
                    node.Smooth = reader.Flag(e, "smooth", path, false);
                    node.FlattenTerrain = reader.Flag(e, "flattenTerrain", path, false);
                    break;

                case "door":
                case "window":
                case "opening":
                    ReadOpening(e, node, reader);
                    break;

                case "floor":
                    if (node.Rect == null && node.Outline == null) reader.Error(path + ".rect", "a floor needs rect or outline");
                    break;

                case "stairs":
                case "ramp":
                    ReadStairs(e, node, spec, reader);
                    break;

                case "block":
                    node.Size = SpecReader.TryGet(e, "size", out _) ? Positive(e, "size", path, reader) : Vector3.One;
                    ReadAt(e, node, reader, true);
                    node.Rotate = reader.Number(e, "rotate", path, 0);
                    break;

                case "terrain":
                    if (node.Rect == null) reader.Error(path + ".rect", "terrain needs rect [x0, y0, x1, y1]");
                    node.Cell = reader.Number(e, "cell", path, 1, 0.5f, 4);
                    node.SlopeMaterial = MaterialName(e, "slopeMaterial", path, spec, reader);
                    node.SlopeAngle = reader.Number(e, "slopeAngle", path, 40, 0, 90);
                    node.Sculpt = reader.Text(e, "sculpt", path, null);
                    if (node.Sculpt != null && !ModelSpecParser.IsContentRelative(node.Sculpt))
                        reader.Error(path + ".sculpt", "must be a path inside Content, without '..'");
                    ReadFeatures(e, node, reader);
                    break;

                case "water":
                    if (node.Rect == null) reader.Error(path + ".rect", "water needs rect [x0, y0, x1, y1]");
                    node.Surface = reader.Number(e, "surface", path, 0, -Range, Range);
                    node.Depth = SpecReader.TryGet(e, "depth", out _) ? reader.Size(e, "depth", path, 1) : 1;
                    break;

                case "place":
                    node.Asset = Asset(e, "asset", path, reader);
                    if (node.Asset == null) reader.Error(path + ".asset", "name what to place: \"model:<key>\", \"prefab:<path>\" or \"cube\"");
                    node.In = reader.Text(e, "in", path, null);
                    node.Against = reader.Text(e, "against", path, null);
                    if (node.Against != null && !Sides.Contains(node.Against)) reader.Error(path + ".against", "is north, east, south or west");
                    if (node.Against != null && node.In == null) reader.Error(path + ".against", "needs 'in' with a room id");
                    ReadAt(e, node, reader, node.In == null);
                    node.Rotate = reader.Number(e, "rotate", path, 0);
                    node.Drop = reader.Flag(e, "drop", path, true);
                    if (SpecReader.TryGet(e, "size", out _)) node.Size = Positive(e, "size", path, reader);
                    if (SpecReader.TryGet(e, "scale", out JsonElement scale))
                    {
                        if (scale.ValueKind == JsonValueKind.Array) node.Scale = Positive(e, "scale", path, reader);
                        else node.Scale = new Vector3(reader.Number(e, "scale", path, 1, 0.01f, 100));
                    }
                    if (SpecReader.TryGet(e, "array", out JsonElement array) && reader.Object(array, path + ".array"))
                    {
                        reader.CheckFields(array, path + ".array", new[] { "count", "offset" });
                        node.ArrayCount = reader.Integer(array, "count", path + ".array", 1, 1, 200);
                        node.ArrayOffset = reader.Vector(array, "offset", path + ".array", new Vector3(1, 0, 0));
                    }
                    break;

                case "structure":
                    node.Structure = reader.Text(e, "structure", path, null);
                    if (node.Structure == null || !ModelSpecParser.IsContentRelative(node.Structure))
                        reader.Error(path + ".structure", "name a .structure file inside Content");
                    ReadAt(e, node, reader, true);
                    node.Rotate = reader.Number(e, "rotate", path, 0);
                    node.Anchor = reader.Text(e, "anchor", path, "corner");
                    if (node.Anchor is not ("corner" or "centre")) reader.Error(path + ".anchor", "is corner or centre");
                    break;

                case "scatter":
                    ReadScatter(e, node, reader);
                    break;

                case "light":
                    node.Kind = reader.Text(e, "kind", path, "point");
                    if (node.Kind is not ("point" or "spot" or "sun")) reader.Error(path + ".kind", "is point, spot or sun");
                    node.In = reader.Text(e, "in", path, null);
                    string color = reader.Text(e, "color", path, null);
                    if (color != null && !ModelSpecParser.TryColor(color, out node.Color))
                        reader.Error(path + ".color", "must look like \"#FFD9A0\"");
                    node.Intensity = reader.Number(e, "intensity", path, node.Kind == "sun" ? 90 : 5, 0, 1000);
                    node.Radius = SpecReader.TryGet(e, "radius", out _) ? reader.Size(e, "radius", path, 8) : 8;
                    node.Angle = reader.Number(e, "angle", path, 45, 1, 89);
                    if (SpecReader.TryGet(e, "target", out JsonElement target) && reader.TryVector3(target, path + ".target", out Vector3 look))
                        node.Target = look;
                    node.Shadows = reader.Flag(e, "shadows", path, node.Kind == "sun");
                    ReadAt(e, node, reader, node.In == null && node.Kind != "sun");
                    break;

                case "zone":
                    if (node.Rect == null) reader.Error(path + ".rect", "a zone needs rect [x0, y0, x1, y1]");
                    node.Script = reader.Text(e, "script", path, null);
                    break;

                case "spawn":
                    ReadAt(e, node, reader, true);
                    node.Kind = reader.Text(e, "kind", path, "player");
                    node.Facing = reader.Text(e, "facing", path, "north");
                    if (!Sides.Contains(node.Facing)) reader.Error(path + ".facing", "is north, east, south or west");
                    node.Camera = reader.Flag(e, "camera", path, true);
                    break;

                case "group":
                    ReadAt(e, node, reader, false);
                    node.Rotate = reader.Number(e, "rotate", path, 0);
                    node.Use = reader.Text(e, "use", path, null);
                    break;
            }
        }

        private static void ReadOpening(JsonElement e, MapNode node, SpecReader reader)
        {
            string path = node.Path;
            node.In = reader.Text(e, "in", path, null);
            node.On = reader.Text(e, "on", path, null);
            node.Segment = reader.Integer(e, "segment", path, 0, 0, 500);
            if (SpecReader.TryGet(e, "wall", out JsonElement wall))
            {
                if (wall.ValueKind == JsonValueKind.Number) node.SideIndex = reader.Integer(e, "wall", path, 0, 0, 500);
                else
                {
                    node.Side = wall.ToString();
                    if (!Sides.Contains(node.Side)) reader.Error(path + ".wall", "is north, east, south, west or an index for outlines");
                }
            }
            if (SpecReader.TryGet(e, "between", out JsonElement between))
            {
                if (between.ValueKind != JsonValueKind.Array || between.GetArrayLength() != 2)
                    reader.Error(path + ".between", "must be two room ids");
                else node.Between = between.EnumerateArray().Select(v => v.ToString()).ToArray();
            }
            int targets = (node.In != null ? 1 : 0) + (node.Between != null ? 1 : 0) + (node.On != null ? 1 : 0);
            if (targets != 1) reader.Error(path + ".in", "say which wall: 'in' + 'wall', 'between' two rooms, or 'on' a wall node");
            if (node.In != null && node.Side == null && node.SideIndex == null) reader.Error(path + ".wall", "which wall of the room?");

            node.At = reader.Number(e, "at", path, 0.5f, 0, 1);
            if (SpecReader.TryGet(e, "offset", out _)) node.Offset = reader.Number(e, "offset", path, 0, 0, 1000);
            node.Width = SpecReader.TryGet(e, "width", out _) ? reader.Size(e, "width", path, 1)
                : node.Type == "door" ? 0.9f : node.Type == "window" ? 1.2f : 1.5f;
            node.Height ??= node.Type == "window" ? 1.2f : 2.1f;
            node.Sill = reader.Number(e, "sill", path, node.Type == "window" ? 0.9f : 0, 0, 100);
            node.Asset = Asset(e, "asset", path, reader);
        }

        private static void ReadStairs(JsonElement e, MapNode node, MapSpec spec, SpecReader reader)
        {
            string path = node.Path;
            float low = node.Level, high = node.Level + spec.WallHeight + 0.2f;
            bool hasRise = SpecReader.TryGet(e, "rise", out JsonElement rise);
            if (hasRise)
            {
                if (rise.ValueKind != JsonValueKind.Array || rise.GetArrayLength() != 2)
                    reader.Error(path + ".rise", "must be two levels, e.g. [\"ground\", \"upper\"]");
                else
                {
                    var values = rise.EnumerateArray().ToArray();
                    low = Level(values[0], path + ".rise[0]", spec, reader);
                    high = Level(values[1], path + ".rise[1]", spec, reader);
                }
            }
            Vector3 End(string field, float z)
            {
                if (!SpecReader.TryGet(e, field, out JsonElement value))
                {
                    reader.Error(path + "." + field, "needs [x, y, z], or [x, y] with rise");
                    return new Vector3(0, 0, z);
                }
                if (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 2)
                    return reader.TryVector2(value, path + "." + field, out Vector2 flat) ? new Vector3(flat, z) : new Vector3(0, 0, z);
                return reader.TryVector3(value, path + "." + field, out Vector3 full) ? full : new Vector3(0, 0, z);
            }
            node.From = End("from", low);
            node.To = End("to", high);
            node.Width = SpecReader.TryGet(e, "width", out _) ? reader.Size(e, "width", path, 1.2f) : 1.2f;
            node.Step = reader.Number(e, "step", path, 0.18f, 0.05f, 0.45f);
            if (node.To.Z <= node.From.Z) reader.Error(path + ".to", "must be higher than from (from is the lower end)");
            if (Vector2.Distance(new Vector2(node.From.X, node.From.Y), new Vector2(node.To.X, node.To.Y)) < 0.3f)
                reader.Error(path + ".to", "needs a horizontal run: move it away from 'from'");
        }

        private static float Level(JsonElement value, string path, MapSpec spec, SpecReader reader)
        {
            if (value.ValueKind == JsonValueKind.String && spec.Levels.TryGetValue(value.GetString(), out float z)) return z;
            if (value.ValueKind == JsonValueKind.Number) return (float)Math.Clamp(value.GetDouble(), -Range, Range);
            reader.Error(path, "is not a level" + SpecReader.DidYouMean(value.ToString(), spec.Levels.Keys));
            return 0;
        }

        private static void ReadFeatures(JsonElement e, MapNode node, SpecReader reader)
        {
            if (!SpecReader.TryGet(e, "features", out JsonElement features)) return;
            string path = node.Path + ".features";
            if (features.ValueKind != JsonValueKind.Array || features.GetArrayLength() > 200)
            {
                reader.Error(path, "must be a list of at most 200 features");
                return;
            }
            int i = 0;
            foreach (JsonElement item in features.EnumerateArray())
            {
                string at = path + "[" + i++ + "]";
                if (!reader.Object(item, at)) continue;
                reader.CheckFields(item, at, new[] { "kind", "at", "radius", "height", "rect", "falloff", "scale", "points" });
                var feature = new TerrainFeature { Kind = reader.Text(item, "kind", at, "") };
                if (feature.Kind is not ("hill" or "ridge" or "valley" or "flatten" or "noise"))
                    reader.Error(at + ".kind", "is hill, ridge, valley, flatten or noise");
                if (SpecReader.TryGet(item, "at", out JsonElement centre)) reader.TryVector2(centre, at + ".at", out feature.At);
                if (SpecReader.TryGet(item, "points", out JsonElement line))
                    feature.Points.AddRange(reader.Points2(line, at + ".points", 2, 200));
                feature.Radius = SpecReader.TryGet(item, "radius", out _) ? reader.Size(item, "radius", at, 5) : 5;
                feature.Height = reader.Number(item, "height", at, feature.Kind == "flatten" ? 0 : 1, -Range, Range);
                feature.Falloff = reader.Number(item, "falloff", at, 2, 0, Range);
                feature.Scale = reader.Number(item, "scale", at, 10, 0.5f, Range);
                feature.Rect = Rect(item, "rect", at, reader) ?? Vector4.Zero;
                node.Features.Add(feature);
            }
        }

        private static void ReadScatter(JsonElement e, MapNode node, SpecReader reader)
        {
            string path = node.Path;
            if (node.Rect == null && node.Outline == null) reader.Error(path + ".rect", "scatter needs rect or outline");
            if (SpecReader.TryGet(e, "assets", out JsonElement assets) && assets.ValueKind == JsonValueKind.Array)
            {
                int i = 0;
                foreach (JsonElement item in assets.EnumerateArray())
                {
                    string at = path + ".assets[" + i++ + "]";
                    if (item.ValueKind == JsonValueKind.String) node.Assets.Add(new ScatterAsset { Asset = item.GetString() });
                    else if (reader.Object(item, at))
                        node.Assets.Add(new ScatterAsset
                        {
                            Asset = Asset(item, "asset", at, reader) ?? "cube",
                            Weight = reader.Number(item, "weight", at, 1, 0, 1000),
                        });
                }
            }
            if (node.Assets.Count == 0) reader.Error(path + ".assets", "list what to scatter, e.g. [\"model:rock\"]");
            if (SpecReader.TryGet(e, "count", out _)) node.Count = reader.Integer(e, "count", path, 10, 0, 1500);
            node.Density = reader.Number(e, "density", path, 0, 0, 10);
            if (node.Count == null && node.Density <= 0) reader.Error(path + ".count", "give count, or density per square metre");
            node.MinDistance = reader.Number(e, "minDistance", path, 1, 0, 100);
            node.AlignToSlope = reader.Flag(e, "alignToSlope", path, false);
            if (SpecReader.TryGet(e, "scale", out JsonElement scale))
            {
                if (scale.ValueKind == JsonValueKind.Array && reader.TryVector2(scale, path + ".scale", out Vector2 range))
                    node.ScaleRange = new Vector2(Math.Clamp(Math.Min(range.X, range.Y), 0.01f, 100), Math.Clamp(Math.Max(range.X, range.Y), 0.01f, 100));
                else if (scale.ValueKind != JsonValueKind.Array)
                    node.ScaleRange = new Vector2(reader.Number(e, "scale", path, 1, 0.01f, 100));
            }
            if (SpecReader.TryGet(e, "avoid", out JsonElement avoid) && avoid.ValueKind == JsonValueKind.Array)
                node.Avoid.AddRange(avoid.EnumerateArray().Select(v => v.ToString()));
        }

        // "at" is [x, y] or [x, y, z].
        private static void ReadAt(JsonElement e, MapNode node, SpecReader reader, bool required)
        {
            string path = node.Path + ".at";
            if (!SpecReader.TryGet(e, "at", out JsonElement at))
            {
                if (required) reader.Error(path, "needs a position [x, y]");
                return;
            }
            if (at.ValueKind == JsonValueKind.Array && at.GetArrayLength() == 3)
            {
                if (reader.TryVector3(at, path, out Vector3 full))
                {
                    node.Position = new Vector2(full.X, full.Y);
                    node.Z = full.Z;
                }
            }
            else if (at.ValueKind == JsonValueKind.Array && reader.TryVector2(at, path, out Vector2 flat)) node.Position = flat;
            else if (reader.TryNumber(at, path, out double along)) node.At = (float)Math.Clamp(along, 0, 1);

            if (node.Type == "light" && SpecReader.TryGet(e, "height", out _)) node.Height = reader.Number(e, "height", node.Path, 2.5f, -Range, Range);
        }

        private static Vector3 Positive(JsonElement e, string field, string path, SpecReader reader)
        {
            Vector3 value = reader.Vector(e, field, path, Vector3.One);
            if (value.X <= 0 || value.Y <= 0 || value.Z <= 0 || value.X > 1000 || value.Y > 1000 || value.Z > 1000)
            {
                reader.Error(path + "." + field, "every number must be > 0 and at most 1000");
                return Vector3.One;
            }
            return value;
        }

        private static string Asset(JsonElement e, string field, string path, SpecReader reader)
        {
            string asset = reader.Text(e, field, path, null);
            if (asset == null || asset == "cube") return asset;
            int colon = asset.IndexOf(':');
            if (colon > 0 && asset.Substring(0, colon) is "model" or "prefab" && ModelSpecParser.IsContentRelative(asset.Substring(colon + 1)))
                return asset;
            reader.Error(path + "." + field, "an asset is \"model:<key>\", \"prefab:<path inside Content>\" or \"cube\"");
            return "cube";
        }

        private static Vector4? Rect(JsonElement e, string field, string path, SpecReader reader)
        {
            if (!SpecReader.TryGet(e, field, out JsonElement value)) return null;
            string at = path + "." + field;
            if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 4)
            {
                reader.Error(at, "must be [x0, y0, x1, y1]");
                return null;
            }
            var n = new float[4];
            int i = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (!reader.TryNumber(item, at + "[" + i + "]", out double number)) return null;
                if (Math.Abs(number) > Range) { reader.Error(at + "[" + i + "]", "a map reaches at most 500 m from the origin"); return null; }
                n[i++] = (float)number;
            }
            var rect = new Vector4(Math.Min(n[0], n[2]), Math.Min(n[1], n[3]), Math.Max(n[0], n[2]), Math.Max(n[1], n[3]));
            if (rect.Z - rect.X < 0.1f || rect.W - rect.Y < 0.1f) { reader.Error(at, "is smaller than 0.1 m"); return null; }
            return rect;
        }

        private static List<Vector2> Outline(JsonElement value, string path, SpecReader reader)
        {
            var points = reader.Points2(value, path, 3, 200);
            if (points.Count < 3) return null;
            if (Triangulator.SelfIntersects(points))
            {
                reader.Error(path, "the outline crosses itself");
                return null;
            }
            if (Triangulator.SignedArea(points) < 0) points.Reverse();
            return points;
        }

        private static void CheckReferences(List<MapNode> nodes, Dictionary<string, MapNode> ids, SpecReader reader)
        {
            void Need(MapNode node, string field, string id, string type)
            {
                reader.Id = node.Id;
                if (!ids.TryGetValue(id, out MapNode target))
                    reader.Error(node.Path + "." + field, "no node is called '" + id + "'" + SpecReader.DidYouMean(id,
                        ids.Values.Where(n => type == null || n.Type == type).Select(n => n.Id)));
                else if (type != null && target.Type != type)
                    reader.Error(node.Path + "." + field, "'" + id + "' is a " + target.Type + ", not a " + type);
                reader.Id = null;
            }

            foreach (MapNode node in ids.Values.OrderBy(n => n.Order))
            {
                if (node.In != null) Need(node, "in", node.In, "room");
                if (node.Between != null)
                    foreach (string room in node.Between) Need(node, "between", room, "room");
                if (node.On != null) Need(node, "on", node.On, "wall");
                if (node.Use != null) Need(node, "use", node.Use, "group");
                foreach (string avoided in node.Avoid) Need(node, "avoid", avoided, null);
            }
        }
    }
}
