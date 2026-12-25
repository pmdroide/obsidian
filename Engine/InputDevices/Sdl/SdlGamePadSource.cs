using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Xna.Framework;
using static Engine.InputDevices.Sdl.SdlNative;

namespace Engine.InputDevices.Sdl
{
    /// <summary>Every controller SDL knows: Xbox, PlayStation, Switch Pro and many generic pads. Game thread only.</summary>
    internal sealed class SdlGamePadSource : IGamePadSource
    {
        private sealed class Open
        {
            public IntPtr Handle;
            public GamePadDevice Info;
            public bool Seen;
        }

        private readonly Dictionary<int, Open> _open = new();
        private readonly List<int> _gone = new();
        private bool _rescan = true, _disposed;
        private int _framesToRefresh;

        public string Name => "SDL";
        /// <summary>How long SDL took to start, in milliseconds.</summary>
        public double StartMilliseconds { get; private set; }

        private SdlGamePadSource() { }

        /// <summary>The source, or null with the reason when SDL can't be loaded or started. Never throws.</summary>
        public static SdlGamePadSource TryCreate(out string error)
        {
            error = null;
            var clock = Stopwatch.StartNew();
            try
            {
                // There is no SDL window, so SDL would otherwise always think it is in the background.
                SDL_SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
                SDL_SetHint("SDL_JOYSTICK_THREAD", "1");
                // Vibration and light over Bluetooth.
                SDL_SetHint("SDL_JOYSTICK_HIDAPI_PS5_RUMBLE", "1");
                SDL_SetHint("SDL_JOYSTICK_HIDAPI_PS4_RUMBLE", "1");
                // Buttons by position: "A" is always the bottom button.
                SDL_SetHint("SDL_GAMECONTROLLER_USE_BUTTON_LABELS", "0");
                if (SDL_InitSubSystem(InitGameController) != 0)
                {
                    error = "SDL could not start: " + Text(SDL_GetError());
                    return null;
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException ||
                ex is BadImageFormatException)
            {
                error = "SDL2.dll could not be loaded: " + ex.Message;
                return null;
            }
            return new SdlGamePadSource { StartMilliseconds = clock.Elapsed.TotalMilliseconds };
        }

        public unsafe void Poll(List<GamePadReading> readings)
        {
            if (_disposed) return;
            byte* sdlEvent = stackalloc byte[EventSize];
            while (SDL_PollEvent(sdlEvent) != 0)
            {
                uint type = *(uint*)sdlEvent;
                if (type == JoystickAdded || type == JoystickRemoved || type == ControllerAdded || type == ControllerRemoved)
                    _rescan = true;
            }
            SDL_GameControllerUpdate();
            if (_rescan) Rescan();
            // Battery and cable change without an event.
            bool refresh = --_framesToRefresh <= 0;
            if (refresh) _framesToRefresh = 120;

            foreach (Open pad in _open.Values)
            {
                if (SDL_GameControllerGetAttached(pad.Handle) == 0) { _rescan = true; continue; }
                if (refresh) pad.Info = pad.Info with { Battery = Battery(pad.Handle) };
                readings.Add(new GamePadReading(pad.Info, Read(pad)));
            }
        }

        private void Rescan()
        {
            _rescan = false;
            foreach (Open pad in _open.Values) pad.Seen = false;
            int count = SDL_NumJoysticks();
            for (int i = 0; i < count; i++)
            {
                if (SDL_IsGameController(i) == 0) continue;
                int id = SDL_JoystickGetDeviceInstanceID(i);
                if (_open.TryGetValue(id, out Open known) && SDL_GameControllerGetAttached(known.Handle) != 0)
                {
                    known.Seen = true;
                    continue;
                }
                IntPtr handle = SDL_GameControllerOpen(i);
                if (handle != IntPtr.Zero) _open[id] = new Open { Handle = handle, Info = Describe(handle, id), Seen = true };
            }
            _gone.Clear();
            foreach (var pair in _open)
                if (!pair.Value.Seen) _gone.Add(pair.Key);
            foreach (int id in _gone)
            {
                SDL_GameControllerClose(_open[id].Handle);
                _open.Remove(id);
            }
        }

        private static GamePadDevice Describe(IntPtr handle, int id)
        {
            string name = Text(SDL_GameControllerName(handle)), path = Text(SDL_GameControllerPath(handle));
            GamePadKind kind = SDL_GameControllerGetType(handle) switch
            {
                1 or 2 => GamePadKind.Xbox,
                3 or 4 or 7 => GamePadKind.PlayStation,
                5 or 11 or 12 or 13 => GamePadKind.Switch,
                _ => GamePadKind.Generic,
            };
            GamePadFeatures features = GamePadFeatures.None;
            if (SDL_GameControllerHasRumble(handle) != 0) features |= GamePadFeatures.Vibration;
            if (SDL_GameControllerHasRumbleTriggers(handle) != 0) features |= GamePadFeatures.TriggerVibration;
            if (SDL_GameControllerHasLED(handle) != 0) features |= GamePadFeatures.Light;
            if (SDL_GameControllerGetNumTouchpads(handle) > 0) features |= GamePadFeatures.Touchpad;
            if (SDL_GameControllerHasSensor(handle, 2) != 0) features |= GamePadFeatures.Motion;
            return new GamePadDevice(id, path.Length > 0 ? path : name, name.Length > 0 ? name : "Controller", kind,
                Connection(path), Battery(handle), features);
        }

        // Windows names a Bluetooth HID device by the Bluetooth service's id, and a USB one by its vendor id.
        internal static string Connection(string path) =>
            path.Contains("00001124-0000-1000-8000-00805f9b34fb", StringComparison.OrdinalIgnoreCase) ? "Bluetooth" :
            path.Contains("usb", StringComparison.OrdinalIgnoreCase) || path.Contains("vid_", StringComparison.OrdinalIgnoreCase)
                ? "USB" : "";

        private static string Battery(IntPtr handle) =>
            SDL_JoystickCurrentPowerLevel(SDL_GameControllerGetJoystick(handle)) switch
            {
                0 => "empty",
                1 => "low",
                2 => "medium",
                3 => "full",
                4 => "wired",
                _ => "",
            };

        /// <summary>An SDL stick or trigger axis as -1..1.</summary>
        internal static float Axis(short value) => Math.Max(-1f, value / (float)short.MaxValue);

        /// <summary>SDL's stick Y points down; MonoGame's points up.</summary>
        internal static Vector2 Stick(short x, short y) => new(Axis(x), -Axis(y));

        private static GamePadSample Read(Open pad)
        {
            IntPtr c = pad.Handle;
            PadButtons buttons = PadButtons.None;
            // SDL's button numbers are PadButtons' bit numbers.
            for (int i = 0; i <= 20; i++)
                if (SDL_GameControllerGetButton(c, i) != 0) buttons |= (PadButtons)(1u << i);
            Vector2? first = null, second = null;
            if ((pad.Info.Features & GamePadFeatures.Touchpad) != 0)
            {
                if (SDL_GameControllerGetTouchpadFinger(c, 0, 0, out byte down, out float x, out float y, out _) == 0 && down != 0)
                    first = new Vector2(x, y);
                if (SDL_GameControllerGetTouchpadFinger(c, 0, 1, out down, out x, out y, out _) == 0 && down != 0)
                    second = new Vector2(x, y);
            }
            return new GamePadSample(buttons,
                Stick(SDL_GameControllerGetAxis(c, 0), SDL_GameControllerGetAxis(c, 1)),
                Stick(SDL_GameControllerGetAxis(c, 2), SDL_GameControllerGetAxis(c, 3)),
                Math.Max(0f, Axis(SDL_GameControllerGetAxis(c, 4))),
                Math.Max(0f, Axis(SDL_GameControllerGetAxis(c, 5))), first, second);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (Open pad in _open.Values) SDL_GameControllerClose(pad.Handle);
            _open.Clear();
            SDL_QuitSubSystem(InitGameController);
        }
    }
}
