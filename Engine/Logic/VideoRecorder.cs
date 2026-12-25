using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Engine.Editor;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Logic
{
    /// <summary>
    /// --record: 30 pictures a second of game time. An .mp4 is encoded by ffmpeg (OBSIDIAN_FFMPEG or PATH) with the
    /// game's sound, which FMOD writes to a .wav in step with the frames; any other path gets raw RGBA.
    /// With --realtime the pictures follow the clock and there is no sound.
    /// </summary>
    internal sealed class VideoRecorder
    {
        private const int Fps = 30;
        private readonly string _path;
        private readonly double _from, _seconds;
        private readonly Stopwatch _clock = new();
        private Stream _frames;
        private Process _encoder;
        private Color[] _pixels;
        private string _picturePath;
        private int _width, _height, _written;
        private double _soundFrom;

        /// <summary>Where FMOD writes the sound of this run; null when the run has none to record.</summary>
        public string SoundPath { get; }

        public VideoRecorder(string path, double from, double seconds, bool realtime)
        {
            _path = path;
            _from = from;
            _seconds = seconds;
            if (!realtime && path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) SoundPath = path + ".wav";
        }

        private static string FindEncoder()
        {
            string given = Environment.GetEnvironmentVariable("OBSIDIAN_FFMPEG");
            if (!string.IsNullOrEmpty(given)) return File.Exists(given) ? given : null;
            foreach (string folder in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                if (folder.Length == 0) continue;
                string exe = Path.Combine(folder.Trim('"'), "ffmpeg.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }

        /// <param name="frame">Drawn frames so far, 60 a second of game time.</param>
        /// <param name="stop">The run is ending: close the file with what there is.</param>
        /// <returns>True once the video is written.</returns>
        public bool Add(GraphicsDevice graphics, int frame, bool realtime, bool stop)
        {
            double time;
            if (realtime)
            {
                _clock.Start();
                time = _clock.Elapsed.TotalSeconds - _from;
            }
            else time = frame / 60.0 - _from;

            // Real time writes a slow frame more than once; fixed steps write every second frame.
            int due = (int)(Math.Min(time, _seconds) * Fps + 1e-6);
            if (due > _written)
            {
                if (_frames == null) Open(graphics);
                graphics.GetBackBufferData(_pixels);
                for (int i = 0; i < _pixels.Length; i++) _pixels[i].A = 255;
                for (; _written < due; _written++) _frames.Write(MemoryMarshal.AsBytes(_pixels.AsSpan()));
            }
            if (!stop && time < _seconds - 1e-6) return false;
            Close();
            return true;
        }

        private void Open(GraphicsDevice graphics)
        {
            _width = graphics.PresentationParameters.BackBufferWidth;
            _height = graphics.PresentationParameters.BackBufferHeight;
            _pixels = new Color[_width * _height];
            // The sound mixed before the first picture is cut off again.
            _soundFrom = Math.Max(0, Audio.Instance?.RecordedSeconds - 1.0 / 60 ?? 0);
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            bool mp4 = _path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase);
            string encoder = mp4 ? FindEncoder() : null;
            if (encoder == null)
            {
                _picturePath = mp4 ? Path.ChangeExtension(_path, ".raw") : _path;
                _frames = File.Create(_picturePath);
                return;
            }
            _picturePath = _path + ".video.mp4";
            _encoder = Run(encoder, pipe: true, "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgba",
                "-s", $"{_width}x{_height}", "-r", Fps.ToString(), "-i", "-", "-vf", "crop=trunc(iw/2)*2:trunc(ih/2)*2",
                "-c:v", "libx264", "-pix_fmt", "yuv420p", "-movflags", "+faststart", _picturePath);
            _frames = _encoder.StandardInput.BaseStream;
        }

        private static Process Run(string exe, bool pipe, params string[] arguments)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardInput = pipe, CreateNoWindow = true };
            foreach (string argument in arguments) start.ArgumentList.Add(argument);
            return Process.Start(start);
        }

        private void Close()
        {
            _frames?.Dispose();
            if (_written == 0)
            {
                Fail("nothing was recorded: the run ended before --record-from");
                return;
            }
            string seconds = (_written / (double)Fps).ToString("0.###", CultureInfo.InvariantCulture);
            string from = _soundFrom.ToString("0.###", CultureInfo.InvariantCulture);
            // FMOD finishes the .wav when it shuts down.
            if (SoundPath != null) Audio.Instance?.StopRecording();
            bool sound = SoundPath != null && File.Exists(SoundPath);

            if (_encoder == null)
            {
                EditorBridge.Log($"Record: wrote {_written} raw frames to {_picturePath}");
                if (!_path.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) return;
                EditorBridge.Log("Record: ffmpeg was not found (set OBSIDIAN_FFMPEG or add it to PATH). Make the video with:");
                EditorBridge.Log($"ffmpeg -f rawvideo -pix_fmt rgba -s {_width}x{_height} -r {Fps} -i \"{_picturePath}\" " +
                                 (sound ? $"-ss {from} -i \"{SoundPath}\" -c:a aac " : "") +
                                 $"-c:v libx264 -pix_fmt yuv420p -t {seconds} \"{_path}\"");
                return;
            }

            _encoder.WaitForExit();
            if (_encoder.ExitCode != 0)
            {
                Fail($"ffmpeg ended with code {_encoder.ExitCode}");
                return;
            }
            if (!sound)
            {
                File.Move(_picturePath, _path, overwrite: true);
            }
            else
            {
                using Process join = Run(_encoder.StartInfo.FileName, pipe: false, "-y", "-loglevel", "error",
                    "-i", _picturePath, "-ss", from, "-i", SoundPath, "-c:v", "copy", "-c:a", "aac", "-t", seconds,
                    "-movflags", "+faststart", _path);
                join.WaitForExit();
                if (join.ExitCode != 0)
                {
                    Fail($"ffmpeg could not add the sound (code {join.ExitCode}); the picture is in {_picturePath}");
                    return;
                }
                File.Delete(_picturePath);
                File.Delete(SoundPath);
            }
            EditorBridge.Log($"Record: wrote {_path} ({seconds} s{(sound ? " with sound" : "")})");
        }

        private static void Fail(string message)
        {
            CommandLine.Error("record: " + message);
            EditorBridge.Log("Record: " + message);
        }
    }
}
