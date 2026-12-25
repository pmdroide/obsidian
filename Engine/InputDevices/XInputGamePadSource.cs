using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Input;

namespace Engine.InputDevices
{
    /// <summary>The fallback when SDL can't load: MonoGame's own pads (Xbox-compatible only on DirectX 11).</summary>
    internal sealed class XInputGamePadSource : IGamePadSource
    {
        // XInput is slow for empty slots, so those are re-checked only this often.
        private const int EmptySlotFrames = 60;

        private readonly bool[] _connected = new bool[GamePad.MaximumGamePadCount];
        private int _framesToScan;

        public string Name => "XInput";

        public void Poll(List<GamePadReading> readings)
        {
            bool scan = --_framesToScan <= 0;
            if (scan) _framesToScan = EmptySlotFrames;
            for (int i = 0; i < _connected.Length; i++)
            {
                if (!_connected[i] && !scan) continue;
                GamePadState state;
                try { state = GamePad.GetState(i, GamePadDeadZone.None); }
                catch { state = GamePadState.Default; }
                _connected[i] = state.IsConnected;
                if (!state.IsConnected) continue;
                var info = new GamePadDevice(i, "xinput" + i, "Xbox controller", GamePadKind.Xbox, "", "",
                    GamePadFeatures.Vibration);
                readings.Add(new GamePadReading(info, new GamePadSample(Buttons(state), state.ThumbSticks.Left,
                    state.ThumbSticks.Right, state.Triggers.Left, state.Triggers.Right)));
            }
        }

        private static PadButtons Buttons(in GamePadState state)
        {
            PadButtons buttons = PadButtons.None;
            foreach (var (pad, xna) in GamePadService.ButtonMap)
                if (state.IsButtonDown(xna)) buttons |= pad;
            return buttons;
        }

        public void Dispose() { }
    }
}
