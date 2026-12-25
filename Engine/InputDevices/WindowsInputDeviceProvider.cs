using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Engine.InputDevices
{
    internal sealed class WindowsInputDeviceProvider : IInputDeviceProvider
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RawInputDevice
        {
            public IntPtr Handle;
            public uint Type;
        }

        private readonly Func<GamePadService> _gamePads;
        public WindowsInputDeviceProvider(Func<GamePadService> gamePads) => _gamePads = gamePads;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetRawInputDeviceList([Out] RawInputDevice[] devices,
            ref uint count, uint size);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int index);

        public InputDeviceSnapshot Capture()
        {
            int? keyboards = null, mice = null;
            bool? touch = null, pen = null;
            var errors = new List<string>();
            var controllers = new List<ControllerDeviceSnapshot>();

            try
            {
                int digitizer = GetSystemMetrics(94); // SM_DIGITIZER: installed devices and readiness.
                bool ready = (digitizer & 0x80) != 0;
                touch = ready && (digitizer & 0x03) != 0;
                pen = ready && (digitizer & 0x0C) != 0;
                (keyboards, mice) = CountDesktopDevices();
            }
            catch (Exception ex) when (ex is Win32Exception || ex is DllNotFoundException ||
                ex is EntryPointNotFoundException)
            {
                errors.Add("Keyboard/mouse detection unavailable: " + ex.Message);
            }

            GamePadService gamePads = _gamePads();
            if (gamePads != null)
            {
                foreach (PadSnapshot pad in gamePads.Snapshot)
                {
                    GamePadDevice device = pad.Device;
                    var features = new List<string>();
                    if ((device.Features & GamePadFeatures.Vibration) != 0) features.Add("Vibration");
                    if ((device.Features & GamePadFeatures.TriggerVibration) != 0) features.Add("Trigger vibration");
                    if ((device.Features & GamePadFeatures.Light) != 0) features.Add("Light");
                    if ((device.Features & GamePadFeatures.Touchpad) != 0) features.Add("Touchpad");
                    if ((device.Features & GamePadFeatures.Motion) != 0) features.Add("Motion");
                    if (device.Battery.Length > 0 && device.Battery != "wired") features.Add("Battery " + device.Battery);
                    string type = device.Connection.Length > 0 ? $"{device.Kind}, {device.Connection}" : device.Kind.ToString();
                    controllers.Add(new ControllerDeviceSnapshot(pad.Slot, device.Name, type,
                        features.Count == 0 ? "Sticks / Triggers / Buttons" : string.Join(" / ", features), device.Id));
                }
                if (gamePads.Error.Length > 0)
                    errors.Add("Only Xbox-compatible controllers are seen (XInput). " + gamePads.Error);
            }
            return new InputDeviceSnapshot(keyboards, mice, touch, pen, controllers,
                true, string.Join(Environment.NewLine, errors));
        }

        private static (int Keyboards, int Mice) CountDesktopDevices()
        {
            uint size = (uint)Marshal.SizeOf<RawInputDevice>();
            // Retry if a device arrives between the size query and the list query.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint count = 0;
                if (GetRawInputDeviceList(null, ref count, size) == uint.MaxValue)
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (count == 0) return (0, 0);
                var devices = new RawInputDevice[count];
                uint result = GetRawInputDeviceList(devices, ref count, size);
                if (result == uint.MaxValue)
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 122) continue; // ERROR_INSUFFICIENT_BUFFER during hot-plug.
                    throw new Win32Exception(error);
                }
                int keyboards = 0, mice = 0;
                for (int i = 0; i < result; i++)
                {
                    if (devices[i].Type == 0) mice++;
                    else if (devices[i].Type == 1) keyboards++;
                }
                return (keyboards, mice);
            }
            throw new Win32Exception(122);
        }
    }
}
