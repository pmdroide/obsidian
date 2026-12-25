using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Engine.Maps;
using Engine.Recources;
using Engine.Recources.SpecDocuments;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Logic
{
    /// <summary>
    /// Checks, draws and edits a <c>.omap</c> from the command line, without the editor, then quits:
    /// <code>Engine.exe --map Maps/x.omap [--edit ops.json [--dry-run]] [--plan out.png [--level 0] [--rect x0,y0,x1,y1] [--size 1024]] [--walk a b]</code>
    /// Without options it prints the compile errors, warnings and playability issues. It runs in the engine so that
    /// models and structures have their real sizes. Exit code 1 on an error.
    /// </summary>
    public static class MapCommand
    {
        private static string _file, _plan, _edit, _from, _to;
        private static bool _dryRun;
        private static float _level;
        private static Vector4? _rect;
        private static Vector2? _cameraFrame;
        private static int _size = 1024;

        public static bool Active => _file != null;

        /// <summary>Reads the options. Call before the current directory changes: paths are made absolute.</summary>
        public static void Parse(string[] args)
        {
            int at = Array.IndexOf(args, "--map");
            if (at < 0) return;
            _file = at + 1 < args.Length ? args[at + 1] : "";
            if (File.Exists(_file)) _file = Path.GetFullPath(_file);
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (args[i] == "--dry-run") _dryRun = true;
                if (next == null) continue;
                if (args[i] == "--plan") _plan = Path.GetFullPath(next);
                else if (args[i] == "--edit") _edit = Path.GetFullPath(next);
                else if (args[i] == "--size" && int.TryParse(next, out int size)) _size = Math.Clamp(size, 256, 4096);
                else if (args[i] == "--level") float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out _level);
                else if (args[i] == "--rect" && Numbers(next) is { Length: 4 } r) _rect = new Vector4(r[0], r[1], r[2], r[3]);
                else if (args[i] == "--camera-frame" && Numbers(next) is { Length: 2 } c) _cameraFrame = new Vector2(c[0], c[1]);
                else if (args[i] == "--walk" && i + 2 < args.Length) (_from, _to) = (next, args[i + 2]);
            }
        }

        private static float[] Numbers(string text)
        {
            var values = new List<float>();
            foreach (string part in (text ?? "").Split(','))
                if (float.TryParse(part, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)) values.Add(value);
                else return Array.Empty<float>();
            return values.ToArray();
        }

        internal static void Run(GraphicsDevice graphics, ContentManager content)
        {
            var assets = new Assets();
            assets.Load(content, graphics);
            try
            {
                if (!Run(assets)) Environment.ExitCode = 1;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"{_file}: {ex.Message}");
                Environment.ExitCode = 1;
            }
        }

        private static bool Run(Assets assets)
        {
            // "Maps/x.omap" is found in the source Content folder too.
            string path = File.Exists(_file) ? _file : Path.Combine(AssetImporter.LocateEngineContentRoot(), _file);
            if (!File.Exists(path))
            {
                Console.WriteLine($"{_file}: no such map");
                return false;
            }
            MapSources sources = MapScene.Sources(assets);
            string text = File.ReadAllText(path);
            if (_edit != null)
            {
                text = Edit(path, text, sources);
                if (text == null) return false;
            }

            MapBuildResult map = MapCompiler.Compile(text, sources);
            foreach (var error in map.Errors) Console.WriteLine($"error: {error}");
            foreach (var warning in map.Warnings) Console.WriteLine($"warning: {warning}");
            if (!map.Ok) return false;
            List<MapIssue> issues = MapCheck.Run(map);
            foreach (MapIssue issue in issues)
                Console.WriteLine(FormattableString.Invariant(
                    $"{issue.Severity}: {issue.Id} ({issue.Position.X:0.##}, {issue.Position.Y:0.##}, {issue.Position.Z:0.##}): {issue.Message}. {issue.Suggestion}"));
            Console.WriteLine($"{Path.GetFileName(path)}: {map.Objects.Count} objects, {map.Lights.Count} lights, " +
                              $"{map.Warnings.Count} warnings, {issues.Count} issues");
            bool ok = issues.All(i => i.Severity != "error");

            if (_plan != null)
            {
                Vector4 area = _rect ?? PlanPicture.Extent(map);
                Directory.CreateDirectory(Path.GetDirectoryName(_plan));
                File.WriteAllBytes(_plan, PlanPicture.Draw(map, _level, area, _size, Frame(path)));
                Console.WriteLine("plan: " + _plan);
            }
            if (_from != null) ok &= Walk(map, _from, _to);
            return ok;
        }

        // --camera-frame: the game camera is taken from --scene, else from the first scene that uses this map.
        private static Vector2[] Frame(string mapPath)
        {
            if (_cameraFrame is not { } at) return null;
            string content = AssetImporter.LocateEngineContentRoot();
            IEnumerable<string> scenes = LookDevCapture.ScenePath is { } named
                ? new[] { File.Exists(named) ? named : Path.Combine(content, named) }
                : Directory.GetFiles(Path.Combine(content, "Scenes"), "*" + SceneSerialization.Extension);
            foreach (string scene in scenes)
            {
                JsonNode root = JsonNode.Parse(File.ReadAllText(scene), null, SpecReader.Options);
                string used = (string)root?["Map"]?["Path"];
                if (LookDevCapture.ScenePath == null &&
                    (used == null || !string.Equals(Path.GetFileName(used), Path.GetFileName(mapPath), StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (root?["MainCamera"] is not { } camera) continue;
                Vector3 Read(string name) => new((float)camera[name][0], (float)camera[name][1], (float)camera[name][2]);
                Vector2[] corners = CameraFrame.Corners(Read("Position"), Read("Forward"), (float)camera["FieldOfView"], _level, at);
                Console.WriteLine(corners == null
                    ? $"camera frame: the camera of {Path.GetFileName(scene)} does not look down at this level"
                    : $"camera frame: the camera of {Path.GetFileName(scene)}");
                return corners;
            }
            Console.WriteLine("camera frame: no scene uses this map; name one with --scene");
            return null;
        }

        private static List<Vector3> Spots(MapBuildResult map, string text) =>
            Numbers(text) is { Length: 2 or 3 } p
                ? new List<Vector3> { new(p[0], p[1], p.Length == 3 ? p[2] : 0) }
                : MapPlaces.Spots(map, text);

        private static bool Walk(MapBuildResult map, string from, string to)
        {
            List<Vector3> starts = Spots(map, from), ends = Spots(map, to);
            if (starts == null || ends == null)
            {
                Console.WriteLine($"walk: '{(starts == null ? from : to)}' is neither a node that builds something nor x,y[,z]");
                return false;
            }
            var (reachable, distance) = MapPlaces.Walk(map, starts, ends);
            Console.WriteLine(reachable
                ? FormattableString.Invariant($"walk: {from} -> {to} is {distance:0.#} m")
                : $"walk: a player cannot get from {from} to {to}");
            return reachable;
        }

        // The operations of the editor's maps_edit. Returns the new text, or null when nothing may be saved.
        private static string Edit(string path, string text, MapSources sources)
        {
            JsonNode parsed = JsonNode.Parse(File.ReadAllText(_edit), null, SpecReader.Options);
            if ((parsed as JsonObject)?["ops"] is JsonArray wrapped) parsed = wrapped.DeepClone();
            if (parsed is not JsonArray ops)
            {
                Console.WriteLine("edit: the file must hold a list of operations (Docs/Agent/Map_Authoring.md)");
                return null;
            }
            using var document = new SpecDocument(new MapSpecAdapter(sources), text, path);
            SpecApplyResult result = document.Apply(document.Revision, ops, "command line", "edit", _dryRun);
            if (!result.Ok)
            {
                foreach (var error in result.Errors) Console.WriteLine($"edit error: {error}");
                Console.WriteLine("edit: nothing was saved");
                return null;
            }
            Console.WriteLine($"edit: {(_dryRun ? "would change" : "changed")} {string.Join(", ", result.ChangedIds)}");
            if (_dryRun) return result.Text;
            if (File.ReadAllText(path) != text)
            {
                Console.WriteLine("edit: the file changed while it was being edited; nothing was saved");
                return null;
            }
            document.Save();
            return document.Text;
        }
    }
}
