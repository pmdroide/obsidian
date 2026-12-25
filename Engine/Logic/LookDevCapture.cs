using System;
using System.Globalization;
using System.IO;
using Engine.Components;
using Engine.Editor;
using Engine.Entities;
using Engine.Recources;
using Engine.Scripting;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Engine.Logic
{
    /// <summary>
    /// Look-dev capture of the standalone engine (Source 2 look, phase 0): renders a scene in Edit mode and saves the
    /// frame as a PNG, without the intro, the editor overlays or the debug stats, then quits. For comparing the look
    /// against reference captures and before/after a renderer change:
    /// <code>Engine.exe --scene Scenes/LookDev.obsc --shot lookdev.png [--camera px,py,pz,tx,ty,tz] [--frames 90]
    ///     [--size 1280x720] [--rendermode IndirectDiffuse] [--play] [--bake [--save]]
    ///     [--material Materials/X.mat | --import-generated Tools/TexGen/cache/ID] [--tiling 1]</code>
    /// --bake bakes the scene's probe volume first (Inspector > Lighting > Bake) and --save writes the scene with it.
    /// --set g_name=value (repeatable) sets a GameSettings field or property, e.g. --set g_occlusionculling=true.
    /// --record out.mp4 [--record-from s] [--record-seconds n] records 30 pictures a second (<see cref="VideoRecorder"/>).
    /// Paths are relative to the Content folder (scene) or the working directory (shot).
    /// </summary>
    public static class LookDevCapture
    {
        public static bool Active { get; private set; }
        /// <summary>A --bench run: the frame profiler is on and the capture ends with the benchmark's JSON.</summary>
        public static bool Benchmarking => Active && Bench != null;
        /// <summary>Game time advances 1/60 s a frame, as fast as the computer allows. Networked runs follow the clock.</summary>
        public static bool FixedStep => Active && (Benchmarking ||
            Play && !CommandLine.Realtime && !Networking.NetworkTestOptions.Active);
        /// <summary>The benchmark options of this run; null without --bench.</summary>
        public static BenchmarkOptions Bench { get; private set; }
        public static string ScenePath { get; private set; }
        public static string ShotPath { get; private set; }
        private static string _recordPath;
        private static double _recordFrom, _recordSeconds = 8;
        private static VideoRecorder _recorder;
        /// <summary>Where the sound of a recording run is written; null otherwise.</summary>
        internal static string SoundPath => _recorder?.SoundPath;
        public static int Frames { get; private set; } = 90;
        public static bool Play { get; private set; }
        public static Vector3? CameraPosition { get; private set; }
        public static Vector3? CameraTarget { get; private set; }
        public static Point? Size { get; private set; }
        public static Renderer.Renderer.RenderModes? RenderMode { get; private set; }
        public static bool Bake { get; private set; }
        public static bool Save { get; private set; }
        /// <summary>--material: a material asset (.mat) every gameobject named "MaterialLab.Target*" gets before the capture.</summary>
        public static string MaterialPath { get; private set; }
        /// <summary>--import-generated: a texgen cache folder imported as a material asset first (builds with mgcb), then used like --material.</summary>
        public static string ImportGeneratedPath { get; private set; }
        /// <summary>--tiling: UV tiling the "MaterialLab.Target*" gameobjects get instead of the material's own (a generated
        /// material carries its real-world scale, e.g. 0.667 for brick), so each 1 m lab slab repeats the texture exactly once
        /// and a seam between slabs means the texture doesn't tile.</summary>
        public static float? Tiling { get; private set; }
        public const string MaterialTargetPrefix = "MaterialLab.Target";
        private static MainSceneLogic _sceneLogic;
        private static readonly System.Collections.Generic.List<(string Name, string Value)> Overrides = new();
        // The parsed overrides, ready to set again without allocating.
        private static readonly System.Collections.Generic.List<Action> Applied = new();
        private static bool _bakeStarted;

        private static int _frame;
        private static BenchmarkRun _benchmark;
        /// <summary>The scene's file, for loading it again.</summary>
        internal static string FullScenePath { get; private set; }

        static LookDevCapture() => Parse(Environment.GetCommandLineArgs());

        /// <summary>Reads the capture options; <see cref="Active"/> when a scene and a shot or benchmark path are given.</summary>
        public static void Parse(string[] args)
        {
            var bench = new BenchmarkOptions();
            CommandLine.Parse(args);
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i])
                {
                    case "--scene": ScenePath = next; i++; break;
                    case "--shot": ShotPath = Full(next); i++; break;
                    case "--frames": if (int.TryParse(next, out int frames)) Frames = Math.Max(1, frames); i++; break;
                    case "--play": Play = true; break;
                    case "--record": _recordPath = Full(next); i++; break;
                    case "--record-from": double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out _recordFrom); i++; break;
                    case "--record-seconds": double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out _recordSeconds); i++; break;
                    case "--bench": bench.OutPath = Full(next); i++; break;
                    case "--bench-warmup": if (int.TryParse(next, out int warmup)) bench.Warmup = Math.Max(1, warmup); i++; break;
                    case "--bench-frames": if (int.TryParse(next, out int measured)) bench.Frames = Math.Max(1, measured); i++; break;
                    case "--bench-label": bench.Label = next ?? ""; i++; break;
                    case "--bench-seconds": if (double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds)) bench.Seconds = seconds; i++; break;
                    case "--bench-reloads": if (int.TryParse(next, out int reloads)) bench.Reloads = reloads; i++; break;
                    case "--bake": Bake = true; break;
                    case "--save": Save = true; break;
                    case "--material": MaterialPath = next; i++; break;
                    case "--import-generated": ImportGeneratedPath = Full(next); i++; break;
                    case "--tiling":
                        if (float.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out float tiling) && tiling > 0)
                            Tiling = tiling;
                        i++;
                        break;
                    case "--set":
                        int eq = next?.IndexOf('=') ?? -1;
                        if (eq > 0) Overrides.Add((next.Substring(0, eq), next.Substring(eq + 1)));
                        i++;
                        break;
                    case "--camera":
                        float[] v = ParseFloats(next);
                        if (v.Length == 6)
                        {
                            CameraPosition = new Vector3(v[0], v[1], v[2]);
                            CameraTarget = new Vector3(v[3], v[4], v[5]);
                        }
                        i++;
                        break;
                    case "--size":
                        string[] wh = (next ?? "").Split('x');
                        if (wh.Length == 2 && int.TryParse(wh[0], out int w) && int.TryParse(wh[1], out int h))
                            Size = new Point(Math.Max(64, w), Math.Max(64, h));
                        i++;
                        break;
                    case "--rendermode":
                        if (Enum.TryParse(next, true, out Renderer.Renderer.RenderModes mode)) RenderMode = mode;
                        i++;
                        break;
                }
            }
            Bench = string.IsNullOrEmpty(bench.OutPath) ? null : bench;
            if (CommandLine.Seconds is double run) Frames = (int)Math.Min(int.MaxValue, Math.Ceiling(run * 60));
            _recorder = _recordPath == null ? null
                : new VideoRecorder(_recordPath, _recordFrom, _recordSeconds, CommandLine.Realtime || !Play);
            Active = !string.IsNullOrEmpty(ScenePath) &&
                     (!string.IsNullOrEmpty(ShotPath) || _recordPath != null || Bench != null || CommandLine.UntilDone);
        }

        private static string Full(string path) => string.IsNullOrEmpty(path) ? path : System.IO.Path.GetFullPath(path);

        private static float[] ParseFloats(string text)
        {
            if (string.IsNullOrEmpty(text)) return Array.Empty<float>();
            string[] parts = text.Split(',');
            var values = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i]))
                    return Array.Empty<float>();
            return values;
        }

        /// <summary>Settings before the renderer creates its targets: window size, no editor overlays or stats.</summary>
        public static void ApplySettings()
        {
            if (!Active) return;
            if (Size is Point size)
            {
                GameSettings.g_screenwidth = size.X;
                GameSettings.g_screenheight = size.Y;
            }
            GameSettings.e_enableeditor = false;
            GameSettings.e_showgrid = false;
            GameSettings.u_showdisplayinfo = 0;
            if (FixedStep) ScriptRandom.Seed(CommandLine.Seed);
            if (RenderMode is Renderer.Renderer.RenderModes renderMode) GameSettings.g_rendermode = renderMode;
            Applied.Clear();
            foreach (var (name, value) in Overrides) ApplyOverride(name, value);
            if (FixedStep)
            {
                //A VSync or frame cap from GameInfo.json would be measured instead of the frame
                GameSettings.g_vsync = false;
                GameSettings.g_fixedfps = 0;
                //Nor do gamepads reach the game (Input.Update skips the keyboard and mouse)
                for (int pad = 0; pad < GameInput.Pads.Length; pad++) GameInput.OverrideGamePad(pad, default(GamePadState));
            }
        }

        /// <summary>Sets the --set values again: the scene's post processing overwrites some of them every frame.</summary>
        public static void ReapplyOverrides()
        {
            for (int i = 0; i < Applied.Count; i++) Applied[i]();
        }

        private static void ApplyOverride(string name, string text)
        {
            var flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.IgnoreCase;
            System.Reflection.FieldInfo field = typeof(GameSettings).GetField(name, flags);
            System.Reflection.PropertyInfo property = field == null ? typeof(GameSettings).GetProperty(name, flags) : null;
            Type type = field?.FieldType ?? property?.PropertyType;
            if (type == null) { EditorBridge.Log("LookDevCapture: no GameSettings." + name); return; }
            try
            {
                object value = type.IsEnum ? Enum.Parse(type, text, true) : Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
                Action set = field != null ? () => field.SetValue(null, value) : () => property.SetValue(null, value);
                set();
                Applied.Add(set);
            }
            catch (Exception e) { EditorBridge.Log($"LookDevCapture: --set {name}={text}: {e.Message}"); }
        }

        /// <summary>Loads the scene (Edit mode unless --play) and places the camera.</summary>
        public static bool Start(MainSceneLogic sceneLogic)
        {
            CommandLine.StartReporting();
            string path = ScenePath;
            if (!Path.IsPathRooted(path))
                path = Path.Combine(AppContext.BaseDirectory, "Content", path);
            if (sceneLogic.SceneManager.LoadScene(path) == null)
            {
                CommandLine.Error("can't load " + path);
                EditorBridge.Log("LookDevCapture: can't load " + path);
                return false;
            }
            _sceneLogic = sceneLogic;
            FullScenePath = path;
            if (Benchmarking) _benchmark = new BenchmarkRun(Bench, sceneLogic);
            ApplyMaterial(sceneLogic);
            if (Bake) _bakeStarted = sceneLogic.Lighting.StartBake(sceneLogic.ActiveScene);
            if (Play) sceneLogic.PlayMode.Play();
            PlaceCamera(sceneLogic);
            return true;
        }

        // MaterialLab (Docs/Research/AiTextures/PLAN.md D1): the material under test goes on the "MaterialLab.Target*" gameobjects.
        private static void ApplyMaterial(MainSceneLogic sceneLogic)
        {
            string material = MaterialPath;
            if (!string.IsNullOrEmpty(ImportGeneratedPath))
            {
                try { material = new GeneratedMaterialImporter().Import(Path.GetFullPath(ImportGeneratedPath)); }
                catch (Exception e) { EditorBridge.Log("LookDevCapture: --import-generated: " + e.Message); return; }
            }
            if (string.IsNullOrEmpty(material)) return;
            int count = 0;
            foreach (BasicEntity entity in sceneLogic.BasicEntities.ToArray())
                if (entity.Name != null && entity.Name.StartsWith(MaterialTargetPrefix, StringComparison.Ordinal) &&
                    MaterialAsset.Assign(entity, material))
                {
                    count++;
                    // A local override of the linked copy: the link only re-copies when the .mat file changes.
                    var component = entity.GetComponent<MaterialComponent>();
                    if (Tiling is float tiling && component != null)
                    {
                        component.TilingU = component.TilingV = tiling;
                        component.OnChanged(entity);
                    }
                }
            EditorBridge.Log($"LookDevCapture: material {material} on {count} gameobjects" + (Tiling is float t ? $", tiling {t}" : ""));
        }

        public static void PlaceCamera(MainSceneLogic sceneLogic)
        {
            Camera camera = sceneLogic.Camera;
            if (camera == null) return;
            //Without --camera: where the scene's main camera stands
            Camera main = sceneLogic.ActiveScene?.MainCamera;
            Vector3? position = CameraPosition ?? main?.Position;
            Vector3? target = CameraTarget ?? (main != null ? main.Position + main.Forward : (Vector3?)null);
            if (position == null || target == null || ReferenceEquals(camera, main) && CameraPosition == null) return;
            camera.Position = position.Value;
            camera.Lookat = target.Value;
            camera.HasChanged = true;
        }

        /// <summary>Call after each drawn frame (before Present). Saves the back buffer once enough frames settled.</summary>
        /// <returns>True when the shot was written and the engine should quit.</returns>
        public static bool AfterDraw(GraphicsDevice graphics, Renderer.Renderer renderer = null)
        {
            if (!Active) return false;
            CommandLine.GameSeconds = ++_drawn / 60.0;
            if (_recorder != null)
            {
                bool timeUp = CommandLine.UntilDone && CommandLine.GameSeconds >= CommandLine.Timeout;
                if (timeUp) CommandLine.TimedOut();
                return Ended(_recorder.Add(graphics, _drawn, !FixedStep, CommandLine.EndRequested || timeUp));
            }
            //A bake finishes first (frames don't count until the probes are in)
            if (_bakeStarted && _sceneLogic != null)
            {
                if (_sceneLogic.Lighting.IsBaking || _sceneLogic.ActiveScene?.BakedProbes == null &&
                    _sceneLogic.Lighting.Status.State == Renderer.Lighting.LightingBakeState.Baking) return false;
                _bakeStarted = false;
                EditorBridge.Log("LookDevCapture: bake " + _sceneLogic.Lighting.Status.Message);
                if (Save && _sceneLogic.ActiveScene?.FilePath is string path)
                {
                    //Into the source Content folder, not the build output copy the engine loaded
                    string rel = Path.GetRelativePath(Path.Combine(AppContext.BaseDirectory, "Content"), path);
                    string source = Recources.GameInfo.SourceContentRoot;
                    if (!rel.StartsWith("..") && !string.IsNullOrEmpty(source)) path = Path.Combine(source, rel);
                    EditorBridge.Log("LookDevCapture: saved " + path + ": " + _sceneLogic.SceneManager.SaveScene(path));
                }
            }
            if (_benchmark != null)
            {
                //The picture, if asked for, is taken after the last measured frame
                if (!_benchmark.Update() && !CommandLine.EndRequested) return false;
                if (string.IsNullOrEmpty(ShotPath)) return Ended(true);
            }
            else if (CommandLine.UntilDone)
            {
                if (!CommandLine.EndRequested)
                {
                    if (CommandLine.GameSeconds < CommandLine.Timeout) return false;
                    CommandLine.TimedOut();
                }
                if (string.IsNullOrEmpty(ShotPath)) return Ended(true);
            }
            else if (++_frame < Frames && !CommandLine.EndRequested) return false;
            else if (string.IsNullOrEmpty(ShotPath)) return Ended(true);
            if (renderer != null)
                EditorBridge.Log($"LookDevCapture: auto exposure {renderer.ReadAutoExposureEV():0.00} EV, " +
                    $"compensation {GameSettings.Exposure:0.00} EV, metering {GameSettings.g_ExposureMetering}");

            int width = graphics.PresentationParameters.BackBufferWidth;
            int height = graphics.PresentationParameters.BackBufferHeight;
            var pixels = new Color[width * height];
            graphics.GetBackBufferData(pixels);
            for (int i = 0; i < pixels.Length; i++) pixels[i].A = 255;
            using (var texture = new Texture2D(graphics, width, height))
            {
                texture.SetData(pixels);
                string dir = Path.GetDirectoryName(Path.GetFullPath(ShotPath));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using var stream = File.Create(ShotPath);
                texture.SaveAsPng(stream, width, height);
            }
            EditorBridge.Log("LookDevCapture: wrote " + Path.GetFullPath(ShotPath));
            return Ended(true);
        }

        private static int _drawn;

        private static bool Ended(bool ended)
        {
            if (ended) CommandLine.Completed();
            return ended;
        }
    }
}
