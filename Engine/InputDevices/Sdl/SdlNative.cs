using System;
using System.Runtime.InteropServices;

namespace Engine.InputDevices.Sdl
{
    /// <summary>The part of SDL2's C API the controller source uses (MonoGame.Library.SDL). Game thread only.</summary>
    internal static class SdlNative
    {
        private const string Library = "SDL2";

        public const uint InitGameController = 0x00002000;
        public const uint JoystickAdded = 0x605, JoystickRemoved = 0x606, ControllerAdded = 0x653, ControllerRemoved = 0x654;
        public const int EventSize = 56;

        [DllImport(Library)] public static extern int SDL_SetHint([MarshalAs(UnmanagedType.LPUTF8Str)] string name,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
        [DllImport(Library)] public static extern int SDL_InitSubSystem(uint flags);
        [DllImport(Library)] public static extern void SDL_QuitSubSystem(uint flags);
        [DllImport(Library)] public static extern IntPtr SDL_GetError();
        [DllImport(Library)] public static extern unsafe int SDL_PollEvent(byte* sdlEvent);

        [DllImport(Library)] public static extern int SDL_NumJoysticks();
        [DllImport(Library)] public static extern int SDL_IsGameController(int deviceIndex);
        [DllImport(Library)] public static extern int SDL_JoystickGetDeviceInstanceID(int deviceIndex);
        [DllImport(Library)] public static extern IntPtr SDL_GameControllerOpen(int deviceIndex);
        [DllImport(Library)] public static extern void SDL_GameControllerClose(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_GameControllerGetAttached(IntPtr controller);
        [DllImport(Library)] public static extern IntPtr SDL_GameControllerGetJoystick(IntPtr controller);
        [DllImport(Library)] public static extern IntPtr SDL_GameControllerName(IntPtr controller);
        [DllImport(Library)] public static extern IntPtr SDL_GameControllerPath(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_GameControllerGetType(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_JoystickCurrentPowerLevel(IntPtr joystick);
        [DllImport(Library)] public static extern void SDL_GameControllerUpdate();
        [DllImport(Library)] public static extern byte SDL_GameControllerGetButton(IntPtr controller, int button);
        [DllImport(Library)] public static extern short SDL_GameControllerGetAxis(IntPtr controller, int axis);

        [DllImport(Library)] public static extern int SDL_GameControllerHasRumble(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_GameControllerHasRumbleTriggers(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_GameControllerHasLED(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_GameControllerHasSensor(IntPtr controller, int type);
        [DllImport(Library)] public static extern int SDL_GameControllerGetNumTouchpads(IntPtr controller);
        [DllImport(Library)] public static extern int SDL_GameControllerGetTouchpadFinger(IntPtr controller, int touchpad,
            int finger, out byte state, out float x, out float y, out float pressure);

        public static string Text(IntPtr utf8) => utf8 == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(utf8) ?? "";
    }
}
