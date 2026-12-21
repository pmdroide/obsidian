using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;
using Engine.Recources;
using Engine.Voxels;
using Microsoft.Xna.Framework;

namespace Engine.Destruction
{
    /// <summary>One build step of a <c>.structure</c> file. Positions are metres from the structure's lowest corner.</summary>
    public sealed class StructureOp
    {
        public string Kind;
        public Vector3 Min, Max, Offset;
        public VoxelBlock Material = VoxelBlock.Concrete;
        public float Thickness = 0.2f;
        public char Axis = 'x';
        public int Count = 1;
        public List<StructureOp> Children;
        /// <summary>JSON path of the step, for error messages.</summary>
        public string Path;
    }

    /// <summary>A parsed structure file: voxel size, size in metres and the ordered build steps.</summary>
    public sealed class StructureDefinition
    {
        public float VoxelSize = 0.2f;
        public Vector3 Size;
        public List<StructureOp> Ops = new List<StructureOp>();

        public int CellsX => Cells(Size.X);
        public int CellsY => Cells(Size.Y);
        public int CellsZ => Cells(Size.Z);
        private int Cells(float metres) => Math.Max(1, (int)MathF.Ceiling(metres / VoxelSize - 1e-3f));
    }

    /// <summary>
    /// Reads <c>.structure</c> JSON (<c>Content/Structures/</c>) and builds a <see cref="VoxelGrid"/> from it. Steps run
    /// in order, in metres: <c>box</c>, <c>walls</c> (the four sides of a box, no floor or roof), <c>clear</c> (air),
    /// <c>gable</c> (a pitched roof with its two end walls) and <c>repeat</c>. Every problem is reported with its JSON
    /// path, for example <c>$.ops[2].min</c>.
    /// </summary>
    public static class StructureFile
    {
        public const string Folder = "Structures";
        public const string Extension = ".structure";

        private static readonly string[] Kinds = { "box", "walls", "clear", "gable", "repeat" };

        public static bool TryParse(string json, out StructureDefinition definition, out List<string> errors)
        {
            errors = new List<string>();
            definition = new StructureDefinition();
            JsonDocument document;
            try { document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }); }
            catch (JsonException ex)
            {
                errors.Add($"$: not valid JSON ({ex.Message})");
                return false;
            }
            using (document)
            {
                JsonElement root = document.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                {
                    errors.Add("$: expected an object");
                    return false;
                }
                if (root.TryGetProperty("version", out JsonElement version) && !(version.ValueKind == JsonValueKind.Number && version.GetInt32() == 1))
                    errors.Add("$.version: only version 1 is supported");
                if (root.TryGetProperty("voxelSize", out JsonElement vs))
                {
                    if (vs.ValueKind == JsonValueKind.Number && vs.GetSingle() >= VoxelGrid.MinVoxelSize && vs.GetSingle() <= VoxelGrid.MaxVoxelSize)
                        definition.VoxelSize = vs.GetSingle();
                    else errors.Add($"$.voxelSize: expected a number from {VoxelGrid.MinVoxelSize} to {VoxelGrid.MaxVoxelSize} metres");
                }
                if (root.TryGetProperty("size", out JsonElement size) && ReadVector(size, "$.size", errors, out Vector3 extent))
                {
                    if (extent.X <= 0 || extent.Y <= 0 || extent.Z <= 0) errors.Add("$.size: every side must be above 0");
                    else definition.Size = extent;
                }
                else if (!root.TryGetProperty("size", out _)) errors.Add("$.size: missing (the structure's size in metres, [x, y, z])");

                if (root.TryGetProperty("ops", out JsonElement ops))
                    ReadOps(ops, "$.ops", definition.Ops, errors, 0);
                else errors.Add("$.ops: missing");

                if (errors.Count == 0)
                {
                    long cells = (long)definition.CellsX * definition.CellsY * definition.CellsZ;
                    if (cells > VoxelGrid.MaxCells)
                        errors.Add($"$.size: {definition.CellsX} x {definition.CellsY} x {definition.CellsZ} = {cells} cells; at most {VoxelGrid.MaxCells} are allowed (raise voxelSize or shrink the structure)");
                }
            }
            return errors.Count == 0;
        }

        public static bool TryLoad(string path, out StructureDefinition definition, out List<string> errors)
        {
            definition = null;
            errors = new List<string>();
            if (!File.Exists(path))
            {
                errors.Add($"{path}: file not found");
                return false;
            }
            bool ok = TryParse(File.ReadAllText(path), out definition, out errors);
            if (!ok) errors = errors.ConvertAll(e => Path.GetFileName(path) + " " + e);
            return ok;
        }

        private static void ReadOps(JsonElement array, string path, List<StructureOp> into, List<string> errors, int depth)
        {
            if (array.ValueKind != JsonValueKind.Array)
            {
                errors.Add($"{path}: expected an array of steps");
                return;
            }
            if (depth > 4)
            {
                errors.Add($"{path}: repeat steps are nested too deeply (at most 4 levels)");
                return;
            }
            int i = 0;
            foreach (JsonElement item in array.EnumerateArray())
            {
                string at = $"{path}[{i++}]";
                if (item.ValueKind != JsonValueKind.Object)
                {
                    errors.Add($"{at}: expected an object");
                    continue;
                }
                var op = new StructureOp { Path = at };
                if (!item.TryGetProperty("op", out JsonElement kind) || kind.ValueKind != JsonValueKind.String)
                {
                    errors.Add($"{at}.op: missing (one of {string.Join(", ", Kinds)})");
                    continue;
                }
                op.Kind = kind.GetString().ToLowerInvariant();
                if (Array.IndexOf(Kinds, op.Kind) < 0)
                {
                    errors.Add($"{at}.op: unknown step '{op.Kind}' (one of {string.Join(", ", Kinds)})");
                    continue;
                }

                if (op.Kind == "repeat")
                {
                    ReadVectorProperty(item, "offset", at, errors, true, ref op.Offset);
                    if (!item.TryGetProperty("count", out JsonElement count) || count.ValueKind != JsonValueKind.Number || count.GetInt32() < 1 || count.GetInt32() > 256)
                        errors.Add($"{at}.count: expected a whole number from 1 to 256");
                    else op.Count = count.GetInt32();
                    op.Children = new List<StructureOp>();
                    if (item.TryGetProperty("ops", out JsonElement inner)) ReadOps(inner, at + ".ops", op.Children, errors, depth + 1);
                    else errors.Add($"{at}.ops: missing");
                }
                else
                {
                    ReadVectorProperty(item, "min", at, errors, false, ref op.Min);
                    ReadVectorProperty(item, "max", at, errors, false, ref op.Max);
                    if (op.Max.X < op.Min.X || op.Max.Y < op.Min.Y || op.Max.Z < op.Min.Z)
                        errors.Add($"{at}.max: every value must be at least the matching value of min");
                    if (op.Kind != "clear")
                    {
                        if (!item.TryGetProperty("material", out JsonElement material) || material.ValueKind != JsonValueKind.String)
                            errors.Add($"{at}.material: missing (for example \"Brick\")");
                        else if (!Enum.TryParse(material.GetString(), true, out VoxelBlock block) || block == VoxelBlock.Air || (byte)block >= VoxelBlocks.Count)
                            errors.Add($"{at}.material: unknown material '{material.GetString()}'");
                        else op.Material = block;
                    }
                    else op.Material = VoxelBlock.Air;
                    if (op.Kind == "walls" || op.Kind == "gable")
                    {
                        if (item.TryGetProperty("thickness", out JsonElement thickness))
                        {
                            if (thickness.ValueKind == JsonValueKind.Number && thickness.GetSingle() > 0) op.Thickness = thickness.GetSingle();
                            else errors.Add($"{at}.thickness: expected a number above 0 (metres)");
                        }
                    }
                    if (op.Kind == "gable" && item.TryGetProperty("axis", out JsonElement axis))
                    {
                        string a = axis.ValueKind == JsonValueKind.String ? axis.GetString().ToLowerInvariant() : "";
                        if (a == "x" || a == "y") op.Axis = a[0];
                        else errors.Add($"{at}.axis: expected \"x\" or \"y\" (the way the ridge runs)");
                    }
                }
                into.Add(op);
            }
        }

        private static void ReadVectorProperty(JsonElement item, string name, string at, List<string> errors, bool optional, ref Vector3 value)
        {
            if (!item.TryGetProperty(name, out JsonElement element))
            {
                if (!optional) errors.Add($"{at}.{name}: missing ([x, y, z] in metres)");
                return;
            }
            if (ReadVector(element, $"{at}.{name}", errors, out Vector3 v)) value = v;
        }

        private static bool ReadVector(JsonElement element, string path, List<string> errors, out Vector3 value)
        {
            value = default;
            if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 3)
            {
                errors.Add($"{path}: expected three numbers [x, y, z]");
                return false;
            }
            var v = new float[3];
            int i = 0;
            foreach (JsonElement n in element.EnumerateArray())
            {
                if (n.ValueKind != JsonValueKind.Number || !float.IsFinite(n.GetSingle()))
                {
                    errors.Add($"{path}[{i}]: expected a number");
                    return false;
                }
                v[i++] = n.GetSingle();
            }
            value = new Vector3(v[0], v[1], v[2]);
            return true;
        }

        ////////////////////////////////////////////////////////////////////////////////
        //  BUILD
        ////////////////////////////////////////////////////////////////////////////////

        /// <summary>Runs the steps and returns the grid.</summary>
        public static VoxelGrid Build(StructureDefinition definition)
        {
            var grid = new VoxelGrid(definition.CellsX, definition.CellsY, definition.CellsZ, definition.VoxelSize);
            Apply(grid, definition.Ops, Vector3.Zero);
            // The constructor clamps; the definition has already been checked.
            grid.TakeDirtyChunks(new List<int>());
            grid.MarkAllDirty();
            return grid;
        }

        private static void Apply(VoxelGrid grid, List<StructureOp> ops, Vector3 shift)
        {
            foreach (StructureOp op in ops)
            {
                if (op.Kind == "repeat")
                {
                    for (int i = 0; i < op.Count; i++) Apply(grid, op.Children, shift + op.Offset * i);
                    continue;
                }
                Vector3 min = op.Min + shift, max = op.Max + shift;
                float vs = grid.VoxelSize;
                switch (op.Kind)
                {
                    case "box":
                    case "clear":
                        FillMetres(grid, min, max, op.Material);
                        break;
                    case "walls":
                    {
                        float t = Math.Max(op.Thickness, vs);
                        FillMetres(grid, min, new Vector3(max.X, min.Y + t, max.Z), op.Material);
                        FillMetres(grid, new Vector3(min.X, max.Y - t, min.Z), max, op.Material);
                        FillMetres(grid, min, new Vector3(min.X + t, max.Y, max.Z), op.Material);
                        FillMetres(grid, new Vector3(max.X - t, min.Y, min.Z), max, op.Material);
                        break;
                    }
                    case "gable":
                        Gable(grid, min, max, op.Thickness, op.Axis, op.Material);
                        break;
                }
            }
        }

        private static void FillMetres(VoxelGrid grid, Vector3 min, Vector3 max, VoxelBlock block)
        {
            float vs = grid.VoxelSize;
            int x0 = Round(min.X / vs), y0 = Round(min.Y / vs), z0 = Round(min.Z / vs);
            int x1 = Round(max.X / vs) - 1, y1 = Round(max.Y / vs) - 1, z1 = Round(max.Z / vs) - 1;
            grid.Fill(x0, y0, z0, x1, y1, z1, block);
        }

        // Rounds away float noise from metres divided by the voxel size (0.6 / 0.2 is 2.9999998).
        private static int Round(float cells) => (int)MathF.Round(cells, MidpointRounding.AwayFromZero);

        // A pitched roof of a given thickness over the box, plus the two triangular end walls. The ridge runs along
        // 'axis' through the middle of the box at its top.
        private static void Gable(VoxelGrid grid, Vector3 min, Vector3 max, float thickness, char axis, VoxelBlock block)
        {
            float vs = grid.VoxelSize;
            bool ridgeX = axis == 'x';
            float halfSpan = (ridgeX ? max.Y - min.Y : max.X - min.X) / 2;
            float rise = max.Z - min.Z;
            if (halfSpan <= 0 || rise <= 0) return;
            float slope = rise / halfSpan;
            float vertical = thickness * MathF.Sqrt(1 + slope * slope);
            float centre = ridgeX ? (min.Y + max.Y) / 2 : (min.X + max.X) / 2;
            int x0 = Round(min.X / vs), x1 = Round(max.X / vs) - 1, y0 = Round(min.Y / vs), y1 = Round(max.Y / vs) - 1;
            int z0 = Round(min.Z / vs), z1 = Round(max.Z / vs) - 1;
            for (int z = z0; z <= z1; z++)
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                Vector3 c = grid.CellCenter(x, y, z);
                float across = MathF.Abs((ridgeX ? c.Y : c.X) - centre);
                float surface = min.Z + rise * (1 - across / halfSpan);
                // A cell belongs to the shell when its centre is within one thickness below the sloping surface (plus half a voxel,
                // so a flat ridge still gets its row).
                float top = surface + vs * 0.5f;
                bool inRoof = c.Z <= top && c.Z > top - vertical;
                float along = ridgeX ? c.X : c.Y;
                float alongMin = ridgeX ? min.X : min.Y, alongMax = ridgeX ? max.X : max.Y;
                bool inEnd = c.Z <= top && (along < alongMin + thickness || along > alongMax - thickness);
                if (inRoof || inEnd) grid.Set(x, y, z, block);
            }
        }

        /// <summary>The structure file's path in a content folder, or null when none matches.</summary>
        public static string Find(string contentRoot, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return null;
            string file = name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? name : name + Extension;
            string path = Path.Combine(contentRoot, Folder, file);
            return File.Exists(path) ? path : null;
        }

        /// <summary>Finds a structure file by name in the project's Content folder or the game's own.</summary>
        public static string FindInContent(string name)
        {
            foreach (string root in new[] { GameInfo.SourceContentRoot, Path.Combine(AppContext.BaseDirectory, "Content") })
            {
                if (string.IsNullOrEmpty(root)) continue;
                string path = Find(root, name);
                if (path != null) return path;
            }
            return null;
        }

        /// <summary>Names (without extension) of the structure files in a content folder.</summary>
        public static List<string> List(string contentRoot)
        {
            var names = new List<string>();
            string folder = Path.Combine(contentRoot, Folder);
            if (Directory.Exists(folder))
                foreach (string file in Directory.GetFiles(folder, "*" + Extension))
                    names.Add(Path.GetFileNameWithoutExtension(file));
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return names;
        }

    }
}
