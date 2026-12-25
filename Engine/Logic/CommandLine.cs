using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Engine.Recources.SpecDocuments;

namespace Engine.Logic
{
    /// <summary>
    /// What <c>Engine.exe</c> understands on the command line, and how a capture run (--shot, --record, --bench,
    /// --until-done) reports: log lines on stdout, then one <c>RESULT</c> line and an exit code
    /// (Docs/markdown/Command_Line.md). Nothing here changes the game or Anvil.
    /// </summary>
    public static class CommandLine
    {
        private readonly record struct Flag(string Name, string Value, string Text);

        private static readonly (string Title, Flag[] Flags)[] Modes =
        {
            ("Run a scene and report (needs --shot, --record, --bench or --until-done)", new Flag[]
            {
                new("--scene", "<file>", "scene to load, relative to the Content folder or absolute"),
                new("--play", "", "start Play; runs on a fixed 1/60 s step, as fast as the computer allows"),
                new("--shot", "<png>", "save a picture at the end"),
                new("--seconds", "<n>", "game seconds before the end (60 frames each)"),
                new("--frames", "<n>", "frames before the end (default 90)"),
                new("--until-done", "", "ignore the frame count; wait for a script to call GameFlow.EndRun"),
                new("--timeout", "<s>", "with --until-done: game seconds before giving up (default 300)"),
                new("--seed", "<n>", "seed of ScriptRandom (default 1)"),
                new("--realtime", "", "game time follows the clock instead of fixed steps"),
                new("--allow-errors", "", "exit 0 although errors were counted"),
                new("--quiet", "", "do not print the log"),
                new("--log", "<file>", "also write the printed lines to a file"),
                new("--camera", "ex,ey,ez,tx,ty,tz", "eye and target of the camera"),
                new("--size", "<WxH>", "window size (--model: picture size in pixels)"),
                new("--rendermode", "<mode>", "show one render buffer"),
                new("--set", "name=value", "set a GameSettings value (repeatable)"),
                new("--bake", "", "bake the probe volume first"),
                new("--save", "", "with --bake: save the scene"),
                new("--material", "<mat>", "material for the MaterialLab.Target* gameobjects"),
                new("--import-generated", "<folder>", "import a texgen result and use it like --material"),
                new("--tiling", "<n>", "UV tiling of the MaterialLab.Target* gameobjects"),
            }),
            ("Record a video", new Flag[]
            {
                new("--record", "<file>", "record the frames (.raw, or .mp4 with ffmpeg)"),
                new("--record-from", "<s>", "start after this many seconds"),
                new("--record-seconds", "<s>", "length (default 8)"),
            }),
            ("Benchmark (Docs/markdown/Performance.md)", new Flag[]
            {
                new("--bench", "<json>", "measure frame times and write them"),
                new("--bench-warmup", "<frames>", "frames before measuring"),
                new("--bench-frames", "<n>", "frames to measure"),
                new("--bench-seconds", "<s>", "or seconds to measure"),
                new("--bench-label", "<text>", "name stored in the result"),
                new("--bench-reloads", "<n>", "reload the scene this often"),
            }),
            ("Build .omodel files", new Flag[]
            {
                new("--model", "<name...>", "specs to build"),
                new("--preview", "<png>", "save a picture of each"),
                new("--view", "<name>", "what --preview shows (repeatable): sheet, front, rig, bend, texture, clip:Swing@0.2"),
                new("--import", "", "import as assets (close Anvil first)"),
            }),
            ("Check, draw and edit a map (Docs/Agent/Map_Authoring.md)", new Flag[]
            {
                new("--map", "<file>", "print compile errors and playability issues"),
                new("--plan", "<png>", "draw the labelled top view (--size: its longer side)"),
                new("--level", "<z>", "level to draw (0)"),
                new("--rect", "x0,y0,x1,y1", "part to draw"),
                new("--camera-frame", "x,y", "outline what the game camera sees there"),
                new("--walk", "<a> <b>", "can a player walk from node or point a to b"),
                new("--edit", "<ops.json>", "apply maps_edit operations and save"),
                new("--dry-run", "", "with --edit: do not save"),
            }),
            ("Two-player network test (Docs/markdown/Steam_Multiplayer.md)", new Flag[]
            {
                new("--net-test", "host|join", "run the scripted test"),
                new("--net-seconds", "<s>", "length"),
                new("--net-report", "<json>", "result file"),
            }),
            ("Other", new Flag[]
            {
                new("--no-crash-dialog", "", "do not show the crash window"),
                new("--help", "", "print this"),
            }),
        };

        public static IEnumerable<string> KnownFlags => Modes.SelectMany(m => m.Flags).Select(f => f.Name);

        public static string Help()
        {
            var text = new StringBuilder("Engine.exe [options]\n");
            foreach (var (title, flags) in Modes)
            {
                text.Append('\n').Append(title).Append('\n');
                foreach (Flag flag in flags)
                    text.Append("  ").Append((flag.Name + " " + flag.Value).TrimEnd().PadRight(32)).Append(flag.Text).Append('\n');
            }
            return text.ToString();
        }

        /// <summary>The message for the first option that does not exist; null when all do.</summary>
        public static string UnknownFlag(string[] args)
        {
            var known = KnownFlags.ToList();
            string unknown = args.FirstOrDefault(a => a.StartsWith("--", StringComparison.Ordinal) && !known.Contains(a));
            return unknown == null ? null
                : $"unknown option {unknown}{SpecReader.DidYouMean(unknown, known).Replace("'", "")} (--help lists them)";
        }

        // ---------- options of a run ----------

        public static bool Quiet { get; private set; }
        public static bool AllowErrors { get; private set; }
        public static bool UntilDone { get; private set; }
        public static bool Realtime { get; private set; }
        public static double? Seconds { get; private set; }
        public static double Timeout { get; private set; } = 300;
        public static int Seed { get; private set; } = 1;
        private static string _logPath;

        internal static void Parse(string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string next = i + 1 < args.Length ? args[i + 1] : null;
                switch (args[i])
                {
                    case "--quiet": Quiet = true; break;
                    case "--allow-errors": AllowErrors = true; break;
                    case "--until-done": UntilDone = true; break;
                    case "--realtime": Realtime = true; break;
                    case "--seconds": if (Number(next, out double s) && s > 0) Seconds = s; break;
                    case "--timeout": if (Number(next, out double t) && t > 0) Timeout = t; break;
                    case "--seed": if (int.TryParse(next, out int seed)) Seed = seed; break;
                    case "--log": if (next != null) _logPath = Path.GetFullPath(next); break;
                }
            }
        }

        private static bool Number(string text, out double value) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        // ---------- reporting ----------

        private static readonly object Gate = new();
        private static StreamWriter _log;
        private static int _errors;
        private static string _firstError;
        private static (bool Passed, string Message)? _end;
        private static bool _timedOut, _completed;
        private static Timer _watchdog;

        /// <summary>True from the moment a command-line run starts loading its scene.</summary>
        public static bool Reporting { get; private set; }
        /// <summary>A script (or GameFlow.Quit) asked for the run to end.</summary>
        internal static bool EndRequested => _end != null;
        /// <summary>Game seconds the run has gone on.</summary>
        internal static double GameSeconds { get; set; }

        /// <summary>Gives a console call somewhere to print: a WinExe has no console of its own.</summary>
        internal static void AttachConsole()
        {
            IntPtr handle = GetStdHandle(-11);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1)) AttachConsole(-1);
        }

        internal static void StartReporting()
        {
            Reporting = true;
            if (_logPath != null)
            {
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(_logPath));
                    _log = new StreamWriter(_logPath, append: false) { AutoFlush = true };
                }
                catch (Exception ex) { Console.WriteLine($"cannot write {_logPath}: {ex.Message}"); }
            }
            if (!UntilDone) return;
            // A scene that hangs never counts its game seconds: end the process from outside the game loop.
            var limit = TimeSpan.FromSeconds(Timeout * 4);
            _watchdog = new Timer(_ =>
            {
                Print($"RESULT TIMEOUT after {limit.TotalSeconds:0} s of real time");
                Environment.Exit(2);
            }, null, limit, System.Threading.Timeout.InfiniteTimeSpan);
        }

        /// <summary>A log line of the engine, printed during a run.</summary>
        internal static void Echo(string line)
        {
            if (!Reporting) return;
            lock (Gate)
            {
                _log?.WriteLine(line);
                if (!Quiet) Console.WriteLine(line);
            }
        }

        /// <summary>Something that makes the run fail: a script that threw, a map or asset that could not be loaded.</summary>
        internal static void Error(string message)
        {
            if (!Reporting) return;
            lock (Gate)
            {
                _errors++;
                _firstError ??= (message ?? "").Split('\n')[0].TrimEnd('\r');
            }
        }

        internal static void RequestEnd(bool passed, string message) => _end ??= (passed, message);

        internal static void TimedOut() => _timedOut = true;

        /// <summary>The capture ran to its end (the picture or video is written).</summary>
        internal static void Completed() => _completed = true;

        /// <summary>Prints the result line and sets the process's exit code.</summary>
        internal static void Finish()
        {
            _watchdog?.Dispose();
            string time = GameSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            int code;
            string line;
            if (_timedOut)
                (code, line) = (2, $"RESULT TIMEOUT after {Timeout.ToString("0.#", CultureInfo.InvariantCulture)} s" +
                                   (_errors > 0 ? $", {_errors} errors, first: {_firstError}" : ""));
            else if (_end is { Passed: false } failed)
                (code, line) = (1, $"RESULT FAIL {failed.Message}");
            else if (_errors > 0 && !AllowErrors)
                (code, line) = (1, $"RESULT FAIL {_errors} error{(_errors == 1 ? "" : "s")}, first: {_firstError}");
            else if (!_completed && _end == null)
                (code, line) = (1, "RESULT FAIL the run was closed before it finished");
            else
                (code, line) = (0, $"RESULT PASS {_end?.Message}".TrimEnd() + $" ({time} s)" +
                                   (_errors > 0 ? $", {_errors} errors allowed" : ""));
            Print(line);
            _log?.Dispose();
            _log = null;
            Reporting = false;
            Environment.ExitCode = code;
        }

        private static void Print(string line)
        {
            lock (Gate)
            {
                _log?.WriteLine(line);
                Console.WriteLine(line);
                Console.Out.Flush();
            }
        }

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetStdHandle(int handle);

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int processId);
    }
}
