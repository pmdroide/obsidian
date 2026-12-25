using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using Engine.Editor;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Recources
{
    /// <summary>
    /// Runtime FBX/texture importer. Mirrors the pattern from
    /// <see cref="ShaderManager"/>: append the new asset to Content.mgcb, invoke
    /// mgcb in a subprocess to build it into a .xnb, copy that .xnb next to the
    /// running executable, then load it through the live ContentManager and
    /// register it in <see cref="Assets"/> so the editor can spawn entities from it.
    ///
    /// Must be invoked on the engine/game thread — the final
    /// <c>ContentManager.Load&lt;Model&gt;</c> calls into the GraphicsDevice and
    /// uploads vertex/index buffers.
    /// </summary>
    public sealed class AssetImporter
    {
        private static readonly string[] TextureExtensions =
            { ".png", ".jpg", ".jpeg", ".tga", ".dds", ".bmp" };

        // Cross-process guard around the Content.mgcb read-modify-write.
        private static Mutex MgcbEditMutex => ContentManifest.EditMutex;

        private readonly ContentManager _content;
        private readonly GraphicsDevice _graphics;
        private readonly Assets _assets;

        private readonly string _contentSourceRoot;      // In-repo Engine/Content/
        private readonly string _contentBuiltRoot;       // Engine/Content/bin/<platform>/
        private readonly string _contentExecutableRoot;  // {AppContext.BaseDirectory}/Content/
        private readonly string _mgcbExe;
        private readonly string _mgcbArgPrefix;

        /// <summary>The processor a new FBX is built with; checks use the old one to make an old import.</summary>
        internal string FbxProcessor = "SkinnedModelProcessor";

        public AssetImporter(ContentManager content, GraphicsDevice graphics, Assets assets)
        {
            _content = content ?? throw new ArgumentNullException(nameof(content));
            _graphics = graphics ?? throw new ArgumentNullException(nameof(graphics));
            _assets = assets ?? throw new ArgumentNullException(nameof(assets));

            // Locate the repo's Engine/Content directory by ancestor search. We can't use
            // a simple "4 parents up" heuristic because Anvil runs from
            // Editor/Anvil/bin/... (would land at Editor/), while Engine.exe runs from
            // Engine/bin/... (lands at Engine/). Both processes need the same source
            // root — the in-repo Engine/Content/.
            _contentSourceRoot = NormalizeDir(LocateEngineContentRoot());
            _contentBuiltRoot = NormalizeDir(Path.Combine(_contentSourceRoot, "bin", GraphicsBackendInfo.ContentPlatform));
            _contentExecutableRoot = NormalizeDir(Path.Combine(AppContext.BaseDirectory, "Content"));

            (_mgcbExe, _mgcbArgPrefix) = LocateMgcb();

            EditorBridge.Log($"AssetImporter: src='{_contentSourceRoot}', built='{_contentBuiltRoot}', exe='{_contentExecutableRoot}', mgcb='{_mgcbExe} {_mgcbArgPrefix}'");
        }

        internal static string LocateEngineContentRoot()
        {
            // Walk ancestors of the executable's base dir until we find one that contains
            // Engine/Content/Content.mgcb. That's the repo root; the Engine/Content
            // subdirectory is what mgcb operates on.
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "Engine", "Content", "Content.mgcb");
                if (File.Exists(candidate))
                    return Path.Combine(dir.FullName, "Engine", "Content");
                dir = dir.Parent;
            }
            // Fallback: parent-of-parent-of... of CWD, same heuristic as ShaderManager.
            // Better than throwing; the mgcb call will surface a clear error if it's wrong.
            string cwd = Directory.GetCurrentDirectory();
            string upFour = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(cwd)))) ?? cwd;
            return Path.Combine(upFour, "Content");
        }

        /// <summary>
        /// Import a model file (.fbx/.obj) and all sibling textures alongside it.
        /// Returns the registered model key (which may differ from <paramref name="requestedKey"/>
        /// when collision-deduped). The optional out list contains the content-relative
        /// paths of every texture copied.
        /// </summary>
        public string ImportFbx(string sourceModelPath, string requestedKey, out List<string> importedTextures)
        {
            importedTextures = new List<string>();

            if (string.IsNullOrEmpty(sourceModelPath) || !File.Exists(sourceModelPath))
                throw new FileNotFoundException("Source model file not found.", sourceModelPath);

            string key = SanitiseKey(string.IsNullOrEmpty(requestedKey)
                ? Path.GetFileNameWithoutExtension(sourceModelPath)
                : requestedKey);

            string ext = (Path.GetExtension(sourceModelPath) ?? ".fbx").ToLowerInvariant();
            // Treat anything other than .obj as an FBX-style model (same importer).
            string modelRelDir = $"GameObjects/Models/{key}";
            string modelRelPath = $"{modelRelDir}/{key}{ext}";
            string modelDestAbs = Path.Combine(_contentSourceRoot, modelRelPath.Replace('/', Path.DirectorySeparatorChar));

            Directory.CreateDirectory(Path.GetDirectoryName(modelDestAbs)!);

            // A newer file for an earlier import replaces it; the old one comes back if the build fails.
            byte[] previous = File.Exists(modelDestAbs) ? File.ReadAllBytes(modelDestAbs) : null;
            File.Copy(sourceModelPath, modelDestAbs, overwrite: true);
            EditorBridge.Log($"AssetImporter: copied model -> '{modelDestAbs}'");

            // Pictures keep their path beside the model, so an embedded ref like "Gas Tank Textures/foo.png"
            // resolves exactly where MonoGame's ModelProcessor looks.
            string sourceDir = Path.GetDirectoryName(Path.GetFullPath(sourceModelPath))!;
            var textureRelPaths = new List<string>();
            foreach (string filePath in PicturesFor(sourceModelPath))
            {
                string texRel = $"{modelRelDir}/{Path.GetRelativePath(sourceDir, filePath).Replace('\\', '/')}";
                string texDest = Path.Combine(_contentSourceRoot, texRel.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(texDest)!);
                File.Copy(filePath, texDest, overwrite: true);
                textureRelPaths.Add(texRel);
                importedTextures.Add(texRel);
            }

            // Append .mgcb entries (under the cross-process mutex). Keep the appended text
            // so we can roll it back if the build fails.
            string mgcbPath = Path.Combine(_contentSourceRoot, "Content.mgcb");
            string appendedBlock;
            MgcbEditMutex.WaitOne();
            try
            {
                appendedBlock = AppendMgcbEntries(mgcbPath, modelRelPath, FbxProcessor, textureRelPaths, ext);
            }
            finally
            {
                MgcbEditMutex.ReleaseMutex();
            }

            // Build with mgcb. Whole-file incremental build — only the new entries get processed.
            // A failure here usually means a texture the FBX references is genuinely missing.
            // Rather than crash, roll back the .mgcb entries (so the next startup build is
            // clean), discard the copied sources, and fall back to the error model.
            try
            {
                RunMgcbBuild();
            }
            catch (Exception ex)
            {
                EditorBridge.Log($"AssetImporter: build failed for '{key}': {ex.Message}");
                MgcbEditMutex.WaitOne();
                try { RemoveMgcbBlock(mgcbPath, appendedBlock); }
                finally { MgcbEditMutex.ReleaseMutex(); }
                if (previous == null)
                {
                    TryDeleteDir(Path.Combine(_contentSourceRoot, modelRelDir.Replace('/', Path.DirectorySeparatorChar)));
                    return RegisterErrorFallback(key);
                }
                // The earlier import stays: its built files are untouched.
                EditorBridge.Log($"AssetImporter: '{key}' is left as it was.");
                File.WriteAllBytes(modelDestAbs, previous);
            }

            // Copy resulting .xnb files into the executable's content directory.
            CopyXnbForAsset(modelRelPath);
            foreach (string tex in textureRelPaths) CopyXnbForAsset(tex);

            // Now load via the live ContentManager. extensionless path. If the model XNB is
            // somehow unusable, fall back to the error model instead of throwing.
            string assetPath = $"{modelRelDir}/{key}";
            try
            {
                ModelDefinition md = new ModelDefinition(_content, assetPath, _graphics, UseSDF: false);
                bool textured = _assets.PrepareSkinned(md);
                string registeredKey = _assets.RegisterModel(key, md);
                if (textured) _assets.MarkOwnMaterials(registeredKey);
                ApplyKeptRig(registeredKey);
                EditorBridge.Log($"AssetImporter: registered model key='{registeredKey}'");

                // Give the user a folder to drop convention-named textures into later.
                try
                {
                    Directory.CreateDirectory(Path.Combine(_contentSourceRoot,
                        $"GameObjects/Models/{registeredKey}/Textures".Replace('/', Path.DirectorySeparatorChar)));
                }
                catch (Exception ex) { EditorBridge.Log($"AssetImporter: could not create Textures dir for '{registeredKey}': {ex.Message}"); }

                // If sibling textures already follow the naming convention, bind them now.
                // Otherwise the model spawns with the error material until the user drops
                // correctly-named textures onto its Textures folder.
                if (importedTextures.Count > 0)
                    ComposeMaterial(registeredKey, importedTextures);

                return registeredKey;
            }
            catch (Exception ex)
            {
                EditorBridge.Log($"AssetImporter: load failed for '{key}', falling back to error model: {ex.Message}");
                return RegisterErrorFallback(key);
            }
        }

        /// <summary>
        /// The pictures that come with a model file: the ones it names (an OBJ names them in its .mtl) and the ones
        /// whose name starts with the file's. When there is none, those named by the material convention in its folder
        /// and the folders directly in it. Never every picture around: a file may sit in Downloads.
        /// </summary>
        internal static List<string> PicturesFor(string modelPath)
        {
            string full = Path.GetFullPath(modelPath);
            string folder = Path.GetDirectoryName(full)!, stem = Path.GetFileNameWithoutExtension(full);
            var text = new StringBuilder(Encoding.UTF8.GetString(File.ReadAllBytes(full)));
            if (Path.GetExtension(full).Equals(".obj", StringComparison.OrdinalIgnoreCase))
                foreach (string line in File.ReadLines(full))
                {
                    if (!line.StartsWith("mtllib ", StringComparison.Ordinal)) continue;
                    string material = Path.Combine(folder, line.Substring(7).Trim());
                    if (File.Exists(material)) text.Append('\n').Append(File.ReadAllText(material));
                }
            string names = text.ToString();

            bool IsPicture(string path) => Array.IndexOf(TextureExtensions, Path.GetExtension(path).ToLowerInvariant()) >= 0;
            var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 3 };
            var all = Directory.EnumerateFiles(folder, "*", options).Where(IsPicture).ToList();
            var found = all.Where(p => names.Contains(Path.GetFileName(p), StringComparison.OrdinalIgnoreCase) ||
                                       Path.GetFileName(p).StartsWith(stem, StringComparison.OrdinalIgnoreCase)).ToList();
            if (found.Count > 0) return found;
            return all.Where(p => ClassifyTexture(Path.GetFileNameWithoutExtension(p)) != MaterialUsage.None &&
                                  Path.GetRelativePath(folder, p).Split('\\', '/').Length <= 2).ToList();
        }

        /// <summary>
        /// Rebuilds an FBX imported earlier with the processor that keeps its skeleton, and registers it anew under
        /// the same key. A failed build leaves the model as it was. Game thread only.
        /// </summary>
        public bool ReimportWithSkeleton(string key, out string error)
        {
            string relPath = $"GameObjects/Models/{key}/{key}.fbx";
            string mgcbPath = Path.Combine(_contentSourceRoot, "Content.mgcb");
            string before;
            MgcbEditMutex.WaitOne();
            try
            {
                before = File.Exists(mgcbPath) ? File.ReadAllText(mgcbPath) : "";
                int begin = before.IndexOf("#begin " + relPath, StringComparison.Ordinal);
                int end = begin < 0 ? -1 : before.IndexOf("/build:" + relPath, begin, StringComparison.Ordinal);
                if (end < 0)
                {
                    error = $"'{key}' is not an imported FBX.";
                    return false;
                }
                string block = before.Substring(begin, end - begin);
                if (!block.Contains("/processor:ModelProcessor"))
                {
                    error = $"'{key}' already keeps its skeleton.";
                    return false;
                }
                File.WriteAllText(mgcbPath, before.Remove(begin, end - begin)
                    .Insert(begin, block.Replace("/processor:ModelProcessor", "/processor:SkinnedModelProcessor")));
            }
            finally { MgcbEditMutex.ReleaseMutex(); }

            try { RunMgcbBuild(); }
            catch (Exception ex)
            {
                MgcbEditMutex.WaitOne();
                try { File.WriteAllText(mgcbPath, before); }
                finally { MgcbEditMutex.ReleaseMutex(); }
                error = ex.Message;
                return false;
            }

            string assetPath = $"GameObjects/Models/{key}/{key}";
            _assets.UnregisterModel(key);
            // The content manager caches by path and would hand back the old model.
            _content.UnloadAsset(assetPath);
            CopyXnbForAsset(relPath);
            var definition = new ModelDefinition(_content, assetPath, _graphics, UseSDF: false);
            bool textured = _assets.PrepareSkinned(definition);
            _assets.RegisterModel(key, definition);
            if (textured) _assets.MarkOwnMaterials(key);
            _assets.TryBindStoredTextures(_content, key);
            ApplyKeptRig(key);
            error = null;
            return true;
        }

        // A .rig made for an earlier import of this key stays with it.
        private void ApplyKeptRig(string key)
        {
            string relPath = $"GameObjects/Models/{key}/{key}{ModelGeneration.RigFile.Extension}";
            string source = Path.Combine(_contentSourceRoot, relPath), built = Path.Combine(_contentExecutableRoot, relPath);
            if (File.Exists(source))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(built)!);
                File.Copy(source, built, overwrite: true);
            }
            _assets.ApplyRig(key);
        }

        // Registers the error model under the requested key so the user still gets a
        // draggable placeholder. Returns the actual registered key (or null if no error
        // model is available).
        private string RegisterErrorFallback(string key)
        {
            if (_assets.ErrorModel == null)
            {
                EditorBridge.Log("AssetImporter: no error model available for fallback.");
                return null;
            }
            return _assets.RegisterModel(key, _assets.ErrorModel);
        }

        private static void TryDeleteDir(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
            catch (Exception ex) { EditorBridge.Log($"AssetImporter: cleanup of '{dir}' failed: {ex.Message}"); }
        }

        /// <summary>
        /// Import a standalone texture. Same flow as <see cref="ImportFbx"/> minus the
        /// sibling scan. Returns the loaded Texture2D (not currently surfaced through the
        /// editor UI; kept for future material-import flow).
        /// </summary>
        public Texture2D ImportTexture(string sourcePath, string requestedKey)
        {
            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("Source texture file not found.", sourcePath);

            string key = SanitiseKey(string.IsNullOrEmpty(requestedKey)
                ? Path.GetFileNameWithoutExtension(sourcePath)
                : requestedKey);
            string ext = Path.GetExtension(sourcePath).ToLowerInvariant();
            string relPath = $"GameObjects/Textures/{key}{ext}";
            string destAbs = Path.Combine(_contentSourceRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(destAbs)!);
            File.Copy(sourcePath, destAbs, overwrite: true);

            string mgcbPath = Path.Combine(_contentSourceRoot, "Content.mgcb");
            MgcbEditMutex.WaitOne();
            try { AppendMgcbEntries(mgcbPath, modelRelPath: null, fbxProcessor: null, textureRelPaths: new List<string> { relPath }, modelExt: null); }
            finally { MgcbEditMutex.ReleaseMutex(); }

            RunMgcbBuild();
            CopyXnbForAsset(relPath);

            string assetPath = $"GameObjects/Textures/{key}";
            return _content.Load<Texture2D>(assetPath);
        }

        // -------- Helpers --------

        private static string NormalizeDir(string path) =>
            path.Replace('\\', '/').TrimEnd('/');

        internal static string SanitiseKey(string raw)
        {
            var sb = new StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
                else if (c == ' ' || c == '-' || c == '.') sb.Append('_');
            }
            string result = sb.ToString().Trim('_');
            return result.Length == 0 ? "model" : result;
        }

        internal static (string exe, string argPrefix) LocateMgcb()
        {
            // 1. Explicit env override.
            string env = Environment.GetEnvironmentVariable("MGCB_PATH");
            if (!string.IsNullOrEmpty(env) && File.Exists(env))
                return (env, "");

            // 2. mgcb.dll in the NuGet cache. The MonoGame.Content.Builder.Task package
            //    pulls in dotnet-mgcb, but only as an MSBuild-time task — not as a
            //    globally available `dotnet mgcb` command unless a dotnet-tools manifest
            //    is restored. Running mgcb.dll directly via `dotnet exec` sidesteps the
            //    manifest entirely. Search both %NUGET_PACKAGES% and the default
            //    %USERPROFILE%\.nuget\packages location.
            string mgcbDll = FindMgcbDll();
            if (mgcbDll != null)
                return ("dotnet", "exec " + EscapeArg(mgcbDll) + " ");

            // 3. Legacy MonoGame v3.0 MSBuild install (matches the ShaderManager path).
            const string legacy = "C:/program Files (x86)/MSBuild/MonoGame/v3.0/Tools/mgcb.exe";
            if (File.Exists(legacy))
                return (legacy, "");

            // 4. Last resort: hope a `dotnet mgcb` global/manifest tool exists.
            return ("dotnet", "mgcb ");
        }

        /// <summary>
        /// mgcb.dll from the NuGet cache: exactly the version this project pins in Engine/dotnet-tools.json, so
        /// another MonoGame version installed on the computer does not change how this project builds content.
        /// Without the pin (or without that version) the highest installed one.
        /// </summary>
        private static string FindMgcbDll()
        {
            // NuGet looks here first when set; otherwise it falls back to ~/.nuget/packages.
            string nugetRoot = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrEmpty(nugetRoot))
            {
                string userHome = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                nugetRoot = Path.Combine(userHome, ".nuget", "packages");
            }

            string toolManifest = Path.Combine(LocateEngineContentRoot(), "..", "dotnet-tools.json");
            return PickMgcbDll(Path.Combine(nugetRoot, "dotnet-mgcb"), PinnedMgcbVersion(toolManifest));
        }

        internal static string PinnedMgcbVersion(string toolManifestPath)
        {
            try
            {
                using var json = JsonDocument.Parse(File.ReadAllText(toolManifestPath));
                return json.RootElement.GetProperty("tools").GetProperty("dotnet-mgcb").GetProperty("version").GetString();
            }
            catch (Exception ex) when (ex is IOException or JsonException or KeyNotFoundException or InvalidOperationException
                                       or UnauthorizedAccessException)
            {
                return null;
            }
        }

        internal static string PickMgcbDll(string mgcbPackageDir, string pinnedVersion)
        {
            if (!Directory.Exists(mgcbPackageDir)) return null;

            // tools/<tfm>/any/mgcb.dll: tfm is net8.0 today; enumerated to be tolerant of future bumps.
            static string DllIn(string versionDir)
            {
                string tools = Path.Combine(versionDir, "tools");
                return !Directory.Exists(tools) ? null : Directory.EnumerateDirectories(tools)
                    .Select(tfm => Path.Combine(tfm, "any", "mgcb.dll")).FirstOrDefault(File.Exists);
            }

            if (!string.IsNullOrEmpty(pinnedVersion) && DllIn(Path.Combine(mgcbPackageDir, pinnedVersion)) is string pinned)
                return pinned;

            // As versions, not text: "3.8.10" is newer than "3.8.4". A preview suffix is left out.
            return Directory.EnumerateDirectories(mgcbPackageDir)
                .OrderByDescending(dir => Version.TryParse(Path.GetFileName(dir).Split('-')[0], out var v) ? v : new Version(0, 0))
                .Select(DllIn).FirstOrDefault(dll => dll != null);
        }

        // The build entry of one model file; the same for an import and for reading a file into the Model Editor.
        private static string ModelEntry(string relPath, string processor, bool engineSpace, int rotationX)
        {
            var sb = new StringBuilder();
            sb.AppendLine();
            sb.AppendLine($"#begin {relPath}");
            // Ours keeps a Z-up FBX's root rotation (see ContentPipeline/ObsidianFbxImporter.cs).
            sb.AppendLine("/importer:" + (relPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)
                ? "ObsidianFbxImporter" : "FbxImporter"));
            // An FBX keeps the skeleton and clips it brings; without one it builds like ModelProcessor.
            sb.AppendLine("/processor:" + processor);
            sb.AppendLine("/processorParam:ColorKeyColor=0,0,0,0");
            sb.AppendLine("/processorParam:ColorKeyEnabled=True");
            sb.AppendLine("/processorParam:DefaultEffect=BasicEffect");
            sb.AppendLine("/processorParam:GenerateMipmaps=True");
            sb.AppendLine("/processorParam:GenerateTangentFrames=True");
            sb.AppendLine("/processorParam:PremultiplyTextureAlpha=True");
            sb.AppendLine("/processorParam:PremultiplyVertexColors=True");
            sb.AppendLine("/processorParam:ResizeTexturesToPowerOfTwo=False");
            sb.AppendLine($"/processorParam:RotationX={rotationX}");
            sb.AppendLine("/processorParam:RotationY=0");
            sb.AppendLine("/processorParam:RotationZ=0");
            sb.AppendLine("/processorParam:Scale=1");
            sb.AppendLine("/processorParam:SwapWindingOrder=False");
            sb.AppendLine("/processorParam:TextureFormat=Compressed");
            if (engineSpace) sb.AppendLine("/processorParam:EngineSpace=True");
            sb.AppendLine($"/build:{relPath}");
            return sb.ToString();
        }

        /// <summary>
        /// Builds a model file that is not to become part of the project: it, its pictures and a manifest of its own go
        /// into <paramref name="folder"/>. Returns where the built <c>model.xnb</c> and its textures are. Any thread.
        /// </summary>
        internal string BuildLoose(string sourcePath, string folder)
        {
            string source = Path.GetFullPath(sourcePath), sourceDir = Path.GetDirectoryName(source)!;
            string extension = Path.GetExtension(source).ToLowerInvariant();
            Directory.CreateDirectory(folder);
            File.Copy(source, Path.Combine(folder, "model" + extension), overwrite: true);

            var beside = PicturesFor(source);
            if (extension == ".obj")
                beside.AddRange(File.ReadLines(source).Where(l => l.StartsWith("mtllib ", StringComparison.Ordinal))
                    .Select(l => Path.GetFullPath(Path.Combine(sourceDir, l.Substring(7).Trim()))).Where(File.Exists));
            foreach (string file in beside)
            {
                string relative = Path.GetRelativePath(sourceDir, file);
                // A material file may point outside the model's folder; that stays where it is.
                if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative)) continue;
                string to = Path.Combine(folder, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(to)!);
                File.Copy(file, to, overwrite: true);
            }

            var manifest = new StringBuilder();
            manifest.AppendLine("/outputDir:bin");
            manifest.AppendLine("/intermediateDir:obj");
            manifest.AppendLine("/platform:" + GraphicsBackendInfo.ContentPlatform);
            manifest.AppendLine("/config:");
            manifest.AppendLine("/profile:HiDef");
            manifest.AppendLine("/compress:False");
            foreach (string line in File.ReadLines(Path.Combine(_contentSourceRoot, "Content.mgcb")))
                if (line.StartsWith("/reference:", StringComparison.Ordinal))
                    manifest.AppendLine("/reference:" + Path.GetFullPath(Path.Combine(_contentSourceRoot, line.Substring(11).Trim())));
            // An FBX says how big it is and which way is up. An OBJ does not: taken as metres with Y up.
            manifest.Append(extension == ".obj"
                ? ModelEntry("model" + extension, "ModelProcessor", engineSpace: false, rotationX: 90)
                : ModelEntry("model" + extension, FbxProcessor, engineSpace: true, rotationX: 0));
            File.WriteAllText(Path.Combine(folder, "load.mgcb"), manifest.ToString());
            RunMgcb("load.mgcb", folder);
            return Path.Combine(folder, "bin");
        }

        private void RunMgcbBuild() => RunMgcb("Content.mgcb", _contentSourceRoot);

        private void RunMgcb(string manifest, string workingDirectory)
        {
            string args = _mgcbArgPrefix + "/@:" + EscapeArg(manifest)
                          + " /workingDir:" + EscapeArg(workingDirectory);

            var psi = new ProcessStartInfo
            {
                FileName = _mgcbExe,
                Arguments = args,
                CreateNoWindow = true,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };

            EditorBridge.Log($"AssetImporter: invoking mgcb -> '{psi.FileName} {psi.Arguments}'");
            using var p = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start mgcb.");
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit();

            if (!string.IsNullOrEmpty(stdout)) EditorBridge.Log("mgcb stdout: " + stdout);
            if (!string.IsNullOrEmpty(stderr)) EditorBridge.Log("mgcb stderr: " + stderr);
            if (p.ExitCode != 0)
                throw new InvalidOperationException($"mgcb exited with code {p.ExitCode}. See log.");
        }

        internal static string EscapeArg(string a) =>
            a.Contains(' ') ? "\"" + a + "\"" : a;

        private void CopyXnbForAsset(string contentRelPath)
        {
            // strip extension, append .xnb
            string noExt = StripExtension(contentRelPath);
            string xnbRel = noExt + ".xnb";
            string fromAbs = Path.Combine(_contentBuiltRoot, xnbRel.Replace('/', Path.DirectorySeparatorChar));
            string toAbs = Path.Combine(_contentExecutableRoot, xnbRel.Replace('/', Path.DirectorySeparatorChar));

            if (!File.Exists(fromAbs))
            {
                EditorBridge.Log($"AssetImporter: built XNB missing at '{fromAbs}' (skipping copy)");
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(toAbs)!);
            File.Copy(fromAbs, toAbs, overwrite: true);
            EditorBridge.Log($"AssetImporter: copied XNB -> '{toAbs}'");
        }

        private static string StripExtension(string p)
        {
            int dot = p.LastIndexOf('.');
            int slash = Math.Max(p.LastIndexOf('/'), p.LastIndexOf('\\'));
            return dot > slash ? p.Substring(0, dot) : p;
        }

        /// <summary>
        /// Appends mgcb build entries for the model and its textures (skipping any already
        /// present). Returns the exact text appended, so the caller can roll it back if the
        /// subsequent build fails — leaving a broken entry behind would break the next
        /// content build at startup.
        /// </summary>
        private static string AppendMgcbEntries(string mgcbPath, string modelRelPath, string fbxProcessor,
                                              List<string> textureRelPaths, string modelExt)
        {
            string existing = File.Exists(mgcbPath) ? File.ReadAllText(mgcbPath) : "";
            var sb = new StringBuilder();

            if (!string.IsNullOrEmpty(modelRelPath) && !existing.Contains($"#begin {modelRelPath}"))
            {
                sb.Append(ModelEntry(modelRelPath, modelExt == ".fbx" ? fbxProcessor : "ModelProcessor",
                    // Only new entries: a model that is already placed must not change size by itself.
                    engineSpace: modelExt == ".fbx" && fbxProcessor == "SkinnedModelProcessor", rotationX: 0));
            }

            if (textureRelPaths != null)
            {
                foreach (string texRel in textureRelPaths)
                {
                    if (existing.Contains($"#begin {texRel}")) continue;
                    sb.AppendLine();
                    sb.AppendLine($"#begin {texRel}");
                    sb.AppendLine("/importer:TextureImporter");
                    sb.AppendLine("/processor:TextureProcessor");
                    sb.AppendLine("/processorParam:ColorKeyColor=255,0,255,255");
                    sb.AppendLine("/processorParam:ColorKeyEnabled=True");
                    sb.AppendLine("/processorParam:GenerateMipmaps=True");
                    sb.AppendLine("/processorParam:PremultiplyAlpha=True");
                    sb.AppendLine("/processorParam:ResizeToPowerOfTwo=False");
                    sb.AppendLine("/processorParam:MakeSquare=False");
                    sb.AppendLine("/processorParam:TextureFormat=Color");
                    sb.AppendLine($"/build:{texRel}");
                }
            }

            if (sb.Length > 0)
            {
                File.AppendAllText(mgcbPath, sb.ToString());
            }
            return sb.ToString();
        }

        /// <summary>
        /// Removes a previously-appended block (returned by <see cref="AppendMgcbEntries"/>)
        /// from Content.mgcb. Used to roll back after a failed build so the next startup
        /// content build does not choke on an entry that references missing assets.
        /// </summary>
        private static void RemoveMgcbBlock(string mgcbPath, string appendedBlock)
        {
            if (string.IsNullOrEmpty(appendedBlock) || !File.Exists(mgcbPath)) return;
            string existing = File.ReadAllText(mgcbPath);
            int idx = existing.LastIndexOf(appendedBlock, StringComparison.Ordinal);
            if (idx < 0) return;
            File.WriteAllText(mgcbPath, existing.Remove(idx, appendedBlock.Length));
        }

        // -------- Convention-based texture binding --------

        /// <summary>The material slot a texture file maps to, decided by its name suffix.</summary>
        public enum MaterialUsage { None, Albedo, Normal, Roughness, Metallic, Mask, Displacement }

        /// <summary>
        /// Classify a texture by the suffix after the last underscore in its file stem
        /// (case-insensitive). e.g. "Crate_BaseColor" → Albedo, "Crate_Normal" → Normal.
        /// </summary>
        public static MaterialUsage ClassifyTexture(string fileStem)
        {
            if (string.IsNullOrEmpty(fileStem)) return MaterialUsage.None;
            int us = fileStem.LastIndexOf('_');
            string suffix = (us >= 0 ? fileStem.Substring(us + 1) : fileStem).ToLowerInvariant();
            switch (suffix)
            {
                case "basecolor":
                case "albedo":
                case "diffuse":
                    return MaterialUsage.Albedo;
                case "normal":
                    return MaterialUsage.Normal;
                case "roughness":
                    return MaterialUsage.Roughness;
                case "metallic":
                    return MaterialUsage.Metallic;
                case "mask":
                case "opacity":
                    return MaterialUsage.Mask;
                case "height":
                case "displacement":
                    return MaterialUsage.Displacement;
                default:
                    return MaterialUsage.None;
            }
        }

        /// <summary>
        /// Loads already-built content textures (paths relative to the Content root, with
        /// extension), classifies them by name, and — if an albedo is present — builds a
        /// single <see cref="MaterialEffect"/> and registers it for <paramref name="modelKey"/>.
        /// Returns the material, or null when no albedo matched (caller keeps the error
        /// material so the model is still visibly textured).
        /// </summary>
        private MaterialEffect ComposeMaterial(string modelKey, IReadOnlyList<string> contentRelTexturePaths)
        {
            Texture2D albedo = null, normal = null, rough = null, metallic = null, mask = null, disp = null;
            foreach (string rel in contentRelTexturePaths)
            {
                MaterialUsage usage = ClassifyTexture(Path.GetFileNameWithoutExtension(rel));
                if (usage == MaterialUsage.None) continue;

                Texture2D tex;
                try { tex = _content.Load<Texture2D>(StripExtension(rel)); }
                catch (Exception ex) { EditorBridge.Log($"AssetImporter: load texture '{rel}' failed: {ex.Message}"); continue; }

                switch (usage)
                {
                    case MaterialUsage.Albedo: albedo = tex; break;
                    case MaterialUsage.Normal: normal = tex; break;
                    case MaterialUsage.Roughness: rough = tex; break;
                    case MaterialUsage.Metallic: metallic = tex; break;
                    case MaterialUsage.Mask: mask = tex; break;
                    case MaterialUsage.Displacement: disp = tex; break;
                }
            }

            if (albedo == null)
            {
                EditorBridge.Log($"AssetImporter: no albedo (_BaseColor) texture for '{modelKey}'; keeping error material.");
                return null;
            }

            MaterialEffect material = _assets.MakeMaterial(Color.White, roughness: 1f, metallic: 0f,
                albedoMap: albedo, normalMap: normal, roughnessMap: rough, metallicMap: metallic,
                mask: mask, displacementMap: disp);
            _assets.RegisterMaterial(modelKey, material);
            EditorBridge.Log($"AssetImporter: bound material for '{modelKey}' " +
                $"(albedo{(normal != null ? "+n" : "")}{(rough != null ? "+r" : "")}{(metallic != null ? "+m" : "")}{(mask != null ? "+mask" : "")}{(disp != null ? "+disp" : "")})");
            return material;
        }

        /// <summary>
        /// Copy dropped texture files into the model's <c>GameObjects/Models/{key}/Textures/</c>
        /// folder, build them via mgcb, and bind a convention-based material to the model.
        /// Returns true when an albedo-bearing material was bound; false otherwise (caller
        /// keeps the error material). Used by the "drop textures onto a model" editor flow.
        /// </summary>
        public bool BindTextures(string modelKey, IReadOnlyList<string> sourcePaths, out MaterialEffect material)
        {
            material = null;
            if (string.IsNullOrEmpty(modelKey) || sourcePaths == null || sourcePaths.Count == 0) return false;

            string texRelDir = $"GameObjects/Models/{modelKey}/Textures";
            string texDestDir = Path.Combine(_contentSourceRoot, texRelDir.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(texDestDir);

            var copiedRel = new List<string>();
            foreach (string src in sourcePaths)
            {
                if (string.IsNullOrEmpty(src) || !File.Exists(src)) continue;
                string ext = Path.GetExtension(src).ToLowerInvariant();
                if (Array.IndexOf(TextureExtensions, ext) < 0) continue;

                string fileName = Path.GetFileName(src);
                string texRel = $"{texRelDir}/{fileName}";
                string dest = Path.Combine(_contentSourceRoot, texRel.Replace('/', Path.DirectorySeparatorChar));
                try { File.Copy(src, dest, overwrite: true); }
                catch (Exception ex) { EditorBridge.Log($"AssetImporter: copy texture '{src}' failed: {ex.Message}"); continue; }
                copiedRel.Add(texRel);
            }
            if (copiedRel.Count == 0) return false;

            string mgcbPath = Path.Combine(_contentSourceRoot, "Content.mgcb");
            string appendedBlock;
            MgcbEditMutex.WaitOne();
            try { appendedBlock = AppendMgcbEntries(mgcbPath, modelRelPath: null, fbxProcessor: null, textureRelPaths: copiedRel, modelExt: null); }
            finally { MgcbEditMutex.ReleaseMutex(); }

            try { RunMgcbBuild(); }
            catch (Exception ex)
            {
                EditorBridge.Log($"AssetImporter: texture build failed for '{modelKey}': {ex.Message}");
                MgcbEditMutex.WaitOne();
                try { RemoveMgcbBlock(mgcbPath, appendedBlock); }
                finally { MgcbEditMutex.ReleaseMutex(); }
                return false;
            }

            foreach (string rel in copiedRel) CopyXnbForAsset(rel);

            material = ComposeMaterial(modelKey, copiedRel);
            return material != null;
        }

        /// <summary>
        /// Permanently remove a runtime-imported model's content: its Content.mgcb build
        /// entries (model + Textures/* under GameObjects/Models/{key}) and the copied source/built/
        /// executable folders. Used by the Assets-panel "Delete" with disk removal.
        /// </summary>
        public void DeleteModelContent(string modelKey)
        {
            if (string.IsNullOrEmpty(modelKey)) return;
            string modelRelDir = $"GameObjects/Models/{modelKey}";
            char sep = Path.DirectorySeparatorChar;

            string mgcbPath = Path.Combine(_contentSourceRoot, "Content.mgcb");
            MgcbEditMutex.WaitOne();
            try { RemoveMgcbEntriesUnder(mgcbPath, modelRelDir); }
            finally { MgcbEditMutex.ReleaseMutex(); }

            TryDeleteDir(Path.Combine(_contentSourceRoot, modelRelDir.Replace('/', sep)));
            TryDeleteDir(Path.Combine(_contentBuiltRoot, modelRelDir.Replace('/', sep)));
            TryDeleteDir(Path.Combine(_contentExecutableRoot, modelRelDir.Replace('/', sep)));
            EditorBridge.Log($"AssetImporter: deleted content for model '{modelKey}'");
        }

        /// <summary>
        /// Removes every <c>#begin {relDirPrefix}/...</c> block from Content.mgcb (the model
        /// file and all its textures). A block runs from its <c>#begin</c> line to the line
        /// before the next <c>#begin</c>.
        /// </summary>
        private static void RemoveMgcbEntriesUnder(string mgcbPath, string relDirPrefix)
        {
            if (!File.Exists(mgcbPath)) return;
            string prefix = "#begin " + relDirPrefix + "/";
            string text = File.ReadAllText(mgcbPath);
            string newline = text.Contains("\r\n") ? "\r\n" : "\n";
            var kept = new List<string>();
            bool skipping = false;
            foreach (string line in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (line.StartsWith("#begin ", StringComparison.Ordinal))
                    skipping = line.StartsWith(prefix, StringComparison.Ordinal);
                if (!skipping) kept.Add(line);
            }
            // Joining keeps the file's own end: a final newline is not doubled.
            string result = string.Join(newline, kept);
            if (result != text) File.WriteAllText(mgcbPath, result);
        }

        /// <summary>
        /// Lists the texture file names currently sitting in a model's
        /// <c>GameObjects/Models/{key}/Textures/</c> source folder. Static + lightweight so the
        /// editor UI can populate the Textures tree without constructing an importer or
        /// touching the GPU. Returns an empty list when the folder doesn't exist.
        /// </summary>
        public static IReadOnlyList<string> ListModelTextures(string modelKey)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(modelKey)) return result;
            try
            {
                string dir = Path.Combine(LocateEngineContentRoot(), "GameObjects", "Models", modelKey, "Textures");
                if (!Directory.Exists(dir)) return result;
                foreach (string f in Directory.EnumerateFiles(dir))
                {
                    string e = Path.GetExtension(f).ToLowerInvariant();
                    if (Array.IndexOf(TextureExtensions, e) >= 0)
                        result.Add(Path.GetFileName(f));
                }
            }
            catch (Exception ex) { EditorBridge.Log($"AssetImporter.ListModelTextures('{modelKey}') failed: {ex.Message}"); }
            return result;
        }
    }
}
