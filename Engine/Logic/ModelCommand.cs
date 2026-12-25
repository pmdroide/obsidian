using System;
using System.IO;
using Engine.Recources;
using Engine.Recources.Helper;
using Engine.Recources.ModelGeneration;
using Engine.Renderer.Helper;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Logic
{
    /// <summary>
    /// Builds <c>.omodel</c> specs from the command line, without the editor, then quits:
    /// <code>Engine.exe --model pistol [shotgun ...] [--preview out.png] [--import] [--size 1024]</code>
    /// Each model is a path to a spec, or the name of one in Content/GameObjects/Models or Content/ModelSpecs.
    /// The build report is printed; --preview saves the editor's "sheet" view (several models: out_name.png) and
    /// --import writes the asset into the source Content like the Model Editor's Import as Asset. Don't import
    /// while Anvil is open: both write Content.mgcb. The exit code is 1 when anything failed.
    /// </summary>
    public static class ModelCommand
    {
        private static readonly System.Collections.Generic.List<string> Models = new();
        private static string _preview;
        private static bool _import;
        private static int _size = 1024;
        private static readonly System.Collections.Generic.List<string> Views = new();

        public static bool Active => Models.Count > 0;

        /// <summary>Reads the options. Call before the current directory changes: paths are made absolute.</summary>
        public static void Parse(string[] args)
        {
            int at = Array.IndexOf(args, "--model");
            if (at < 0) return;
            for (int i = at + 1; i < args.Length && !args[i].StartsWith("--"); i++)
                Models.Add(File.Exists(args[i]) ? Path.GetFullPath(args[i]) : args[i]);
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                if (args[i] == "--import") _import = true;
                else if (args[i] == "--preview" && next != null) _preview = Path.GetFullPath(next);
                else if (args[i] == "--size" && int.TryParse(next, out int size)) _size = size;
                else if (args[i] == "--view" && next != null) Views.Add(next);
            }
        }

        internal static void Run(GraphicsDevice graphics, ContentManager content)
        {
            var assets = new Assets();
            assets.Load(content, graphics);
            var importer = new AssetImporter(content, graphics, assets);
            string root = AssetImporter.LocateEngineContentRoot();
            foreach (string model in Models)
            {
                try
                {
                    if (!RunOne(graphics, assets, importer, root, model)) Environment.ExitCode = 1;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"{model}: {ex.Message}");
                    Environment.ExitCode = 1;
                }
            }
        }

        private static string Metres(float[] size) =>
            string.Join(" x ", Array.ConvertAll(size, v => v.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)));

        private static string Find(string root, string model)
        {
            if (File.Exists(model)) return model;
            string imported = Path.Combine(root, "GameObjects", "Models", model, model + ModelSpec.Extension);
            return File.Exists(imported) ? imported : Path.Combine(root, "ModelSpecs", model + ModelSpec.Extension);
        }

        private static bool RunOne(GraphicsDevice graphics, Assets assets, AssetImporter importer, string root, string model)
        {
            string file = Find(root, model);
            if (!File.Exists(file))
            {
                Console.WriteLine($"{model}: no such spec");
                return false;
            }
            MeshFiles.Register(Path.Combine(Path.GetDirectoryName(file), Path.GetFileNameWithoutExtension(file) + PaintFiles.FolderExtension));
            string json = File.ReadAllText(file);
            ModelBuildResult build = ModelBuilder.Build(json);
            ModelBuildReport report = build.Report();
            Console.WriteLine($"{model}: {report.Triangles} triangles, {report.OpenEdges} open edges, size {Metres(report.Bounds.Size)} m");
            foreach (var error in report.Errors) Console.WriteLine($"  error: {error}");
            foreach (string warning in report.Warnings) Console.WriteLine($"  warning: {warning}");
            if (!build.Ok) return false;

            // Brush layers keep their files beside the spec.
            string key = Path.GetFileNameWithoutExtension(file);
            string[] paintFolders = { Path.Combine(Path.GetDirectoryName(file), key + PaintFiles.FolderExtension) };
            if (_preview != null)
            {
                using var renderer = new ModelPreviewRenderer(graphics) { Visible = true };
                renderer.SetModel(GeneratedModelFactory.CreateModel(graphics, assets, build), build, true);
                string png = Models.Count == 1 ? _preview
                    : Path.Combine(Path.GetDirectoryName(_preview), $"{Path.GetFileNameWithoutExtension(_preview)}_{key}.png");
                // One picture per --view; with several, each is named after its view.
                foreach (string view in Views.Count > 0 ? Views.ToArray() : new[] { "sheet" })
                {
                    byte[] picture = renderer.CapturePng(view, _size);
                    if (picture == null)
                    {
                        Console.WriteLine($"  error: no view '{view}'; this model has {string.Join(", ", renderer.ViewNames())}" +
                                          " (clip:Name@0.2 for one moment)");
                        return false;
                    }
                    string path = Views.Count < 2 ? png : Path.Combine(Path.GetDirectoryName(png),
                        $"{Path.GetFileNameWithoutExtension(png)}_{view.Replace(':', '_').Replace('@', '_')}.png");
                    File.WriteAllBytes(path, picture);
                    Console.WriteLine($"  preview: {path}");
                }
            }
            if (!_import) return true;
            ModelImportReport imported = GeneratedModelImporter.Import(assets, importer, json, root, paintFolders);
            Console.WriteLine(imported.Ok
                ? $"  {(imported.Reimported ? "re-imported" : "imported")} as '{imported.ModelKey}'"
                : $"  import failed: {imported.Error}");
            return imported.Ok;
        }
    }
}
