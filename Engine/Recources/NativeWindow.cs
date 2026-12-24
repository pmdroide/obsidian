using System;
using Microsoft.Xna.Framework;
#if VULKAN || DX12
using System.Runtime.InteropServices;
using System.Text;
#endif

namespace Engine.Recources
{
    /// <summary>The Win32 window behind a MonoGame <see cref="GameWindow"/>.</summary>
    public static class NativeWindow
    {
        /// <summary>
        /// The game window's HWND, or zero before there is one. Ask each time, on the game thread: on
        /// Vulkan and DirectX 12 the window is replaced when the graphics device is made.
        /// </summary>
        public static IntPtr Hwnd(GameWindow window)
        {
#if VULKAN || DX12
            // There GameWindow.Handle is SDL's pointer, not an HWND, so look for SDL's window class.
            IntPtr found = IntPtr.Zero;
            var name = new StringBuilder(64);
            EnumThreadWindows(GetCurrentThreadId(), (hwnd, _) =>
            {
                if (GetClassName(hwnd, name, name.Capacity) > 0 && name.ToString() == "SDL_app") found = hwnd;
                return found == IntPtr.Zero;
            }, IntPtr.Zero);
            return found;
#else
            return window?.Handle ?? IntPtr.Zero;
#endif
        }

#if VULKAN || DX12
        private delegate bool WindowVisitor(IntPtr hwnd, IntPtr param);

        [DllImport("user32.dll")]
        private static extern bool EnumThreadWindows(uint thread, WindowVisitor visitor, IntPtr param);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int max);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
#endif
    }
}
