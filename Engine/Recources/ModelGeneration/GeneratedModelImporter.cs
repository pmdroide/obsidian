using Engine.Editor;
using Microsoft.Xna.Framework;

namespace Engine.Recources.ModelGeneration
{
    public sealed record ModelImportReport(bool Ok, string ModelKey, bool Reimported, ModelBuildReport Report, string Error);

    /// <summary>
    /// Saves a spec as a normal model asset: GameObjects/Models/key/ holds the .omodel source and the generated
    /// OBJ/MTL, built by the ordinary importer. Game thread only.
    /// </summary>
    public static class GeneratedModelImporter
    {
        public static string SourceFolder(string contentRoot, string key) =>
            Path.Combine(contentRoot, "GameObjects", "Models", key);

        /// <summary>The .omodel text a model was generated from, or null for any other model.</summary>
        public static string ReadSpec(string contentRoot, string key)
        {
            if (string.IsNullOrEmpty(key) || key.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            string path = Path.Combine(SourceFolder(contentRoot, key), key + ModelSpec.Extension);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        /// <summary>
        /// The key a spec imports as: its own when free or already generated from a spec (a re-import), else suffixed.
        /// </summary>
        public static string ChooseKey(Assets assets, string contentRoot, string wanted, out bool reimport)
        {
            reimport = false;
            for (int n = 1; ; n++)
            {
                string key = n == 1 ? wanted : wanted + "_" + n;
                if (ReadSpec(contentRoot, key) != null)
                {
                    reimport = true;
                    return key;
                }
                if (assets.FindModel(key) == null && !Directory.Exists(SourceFolder(contentRoot, key))) return key;
            }
        }

        /// <param name="paintFolders">Where the files of brush layers may be, besides the model's own folder.</param>
        public static ModelImportReport Import(Assets assets, AssetImporter importer, string json, string contentRoot,
            IReadOnlyList<string> paintFolders = null)
        {
            // The builder reads geometry and clips from the folders of the spec, so they are registered first.
            string named = ModelSpecParser.Parse(json, out _).Key;
            var sideFolders = new List<string>(paintFolders ?? Array.Empty<string>())
            {
                Path.Combine(SourceFolder(contentRoot, named), named + PaintFiles.FolderExtension),
                Path.Combine(contentRoot, "ModelSpecs", named + PaintFiles.FolderExtension),
            };
            MeshFiles.Register(sideFolders);
            ModelBuildResult build = ModelBuilder.Build(json);
            ModelBuildReport report = build.Report();
            if (!build.Ok) return new ModelImportReport(false, null, false, report, "The spec has errors.");
            if (build.Meshes.Count == 0) return new ModelImportReport(false, null, false, report, "The model has no parts.");

            string key = ChooseKey(assets, contentRoot, build.Spec.Key, out bool reimport);
            string folder = SourceFolder(contentRoot, key);
            string temp = Path.Combine(Path.GetTempPath(), "obsidian-model-" + Guid.NewGuid().ToString("N"));
            try
            {
                string obj = ObjWriter.Write(build, temp, key);

                // Brush files are read and copied before a re-import deletes the old folder.
                string paintFolder = Path.Combine(folder, key + PaintFiles.FolderExtension);
                var folders = new List<string>(sideFolders)
                {
                    paintFolder, Path.Combine(contentRoot, "ModelSpecs", key + PaintFiles.FolderExtension),
                };
                var brushFiles = new Dictionary<string, byte[]>();
                foreach (string file in MeshFiles.Referenced.Matches(json).Select(m => m.Value).Distinct())
                    if (PaintFiles.Find(file, folders) is { } found) brushFiles[file] = File.ReadAllBytes(found);
                    else EditorBridge.Log($"ModelGen: file '{file}' of '{key}' is missing");

                if (build.Textures(folders) is { } images)
                {
                    bool pixel = build.Paint.Texture.Pixel;
                    Color[][] maps = { images.Base, images.Roughness, images.Metallic };
                    for (int i = 0; i < maps.Length; i++)
                    {
                        PaintImage map = ModelPainter.Enlarge(images.Width, images.Height, maps[i], pixel);
                        File.WriteAllBytes(Path.Combine(temp, key + GeneratedModelFactory.TextureSuffixes[i] + ".png"),
                            PaintFiles.Encode(map.Width, map.Height, map.Pixels));
                    }
                }

                // A re-import removes the entries and appends them again; when nothing came of it the file goes back.
                string manifest = Path.Combine(contentRoot, "Content.mgcb");
                string before = reimport && File.Exists(manifest) ? File.ReadAllText(manifest) : null;

                if (reimport)
                {
                    assets.UnregisterModel(key);
                    // The content manager caches by path and would hand back the old mesh.
                    assets.Content.UnloadAsset($"GameObjects/Models/{key}/{key}");
                    foreach (string texture in GeneratedModelFactory.TextureNames(key)) assets.Content.UnloadAsset(texture);
                    importer.DeleteModelContent(key);
                }

                Directory.CreateDirectory(folder);
                // The importer copies only the model and its textures, so the MTL and source go in first.
                File.Copy(Path.Combine(temp, key + ".mtl"), Path.Combine(folder, key + ".mtl"), overwrite: true);
                ObjWriter.WriteAtomic(Path.Combine(folder, key + ModelSpec.Extension), json);
                if (brushFiles.Count > 0) Directory.CreateDirectory(paintFolder);
                foreach (var (file, bytes) in brushFiles) File.WriteAllBytes(Path.Combine(paintFolder, file), bytes);

                string registered = importer.ImportFbx(obj, key, out _);
                if (before != null) RestoreOrder(manifest, before);
                ModelDefinition definition = assets.FindModel(registered);
                if (registered != key || definition == null || definition == assets.ErrorModel)
                    return new ModelImportReport(false, registered, reimport, report, "The content build failed; see the log.");

                CopySpecBesideBuild(assets, folder, key);
                GeneratedModelFactory.Complete(assets, definition, build, key);
                assets.MarkOwnMaterials(key);
                return new ModelImportReport(true, key, reimport, report with { Key = key }, null);
            }
            catch (Exception ex)
            {
                EditorBridge.Log("ModelGen import failed: " + ex);
                return new ModelImportReport(false, key, reimport, report, ex.Message);
            }
            finally
            {
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
                catch (IOException) { /* temp folder */ }
            }
        }

        private static void RestoreOrder(string manifest, string before)
        {
            ContentManifest.EditMutex.WaitOne();
            try
            {
                string now = File.ReadAllText(manifest);
                if (now != before && ContentManifest.SameEntries(before, now)) File.WriteAllText(manifest, before);
            }
            finally { ContentManifest.EditMutex.ReleaseMutex(); }
        }

        // Boot re-registration reads the built folder, so the materials' source has to be there too.
        private static void CopySpecBesideBuild(Assets assets, string sourceFolder, string key)
        {
            string built = Path.Combine(AppContext.BaseDirectory, assets.Content.RootDirectory, "GameObjects", "Models", key);
            Directory.CreateDirectory(built);
            File.Copy(Path.Combine(sourceFolder, key + ModelSpec.Extension), Path.Combine(built, key + ModelSpec.Extension), true);

            // The geometry and clips the spec names are read when the model loads.
            string from = Path.Combine(sourceFolder, key + PaintFiles.FolderExtension);
            if (!Directory.Exists(from)) return;
            string to = Path.Combine(built, key + PaintFiles.FolderExtension);
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
                if (Path.GetExtension(file) is MeshFiles.MeshExtension or MeshFiles.ClipExtension)
                    File.Copy(file, Path.Combine(to, Path.GetFileName(file)), true);
            MeshFiles.Register(to);
        }
    }
}
