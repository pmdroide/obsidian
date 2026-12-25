using System;
using System.Collections.Generic;
using Engine.InputDevices.Sdl;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Engine.InputDevices
{
    public enum GamePadKind { Xbox, PlayStation, Switch, Generic }

    [Flags]
    public enum GamePadFeatures { None = 0, Vibration = 1, TriggerVibration = 2, Light = 4, Touchpad = 8, Motion = 16 }

    /// <summary>Buttons by position; the bit number is SDL's button number.</summary>
    [Flags]
    public enum PadButtons : uint
    {
        None = 0,
        A = 1u << 0, B = 1u << 1, X = 1u << 2, Y = 1u << 3,
        Back = 1u << 4, Guide = 1u << 5, Start = 1u << 6,
        LeftStick = 1u << 7, RightStick = 1u << 8, LeftShoulder = 1u << 9, RightShoulder = 1u << 10,
        DPadUp = 1u << 11, DPadDown = 1u << 12, DPadLeft = 1u << 13, DPadRight = 1u << 14,
        Mute = 1u << 15, Paddle1 = 1u << 16, Paddle2 = 1u << 17, Paddle3 = 1u << 18, Paddle4 = 1u << 19,
        Touchpad = 1u << 20,
    }

    /// <summary>What a controller is. <paramref name="Key"/> recognises it when it is plugged in again.</summary>
    public sealed record GamePadDevice(long Id, string Key, string Name, GamePadKind Kind, string Connection,
        string Battery, GamePadFeatures Features);

    /// <summary>Raw sticks (Y up, no dead zone), triggers 0..1, buttons and touch points (0..1 from the top left).</summary>
    public readonly record struct GamePadSample(PadButtons Buttons, Vector2 LeftStick, Vector2 RightStick,
        float LeftTrigger, float RightTrigger, Vector2? Touch1 = null, Vector2? Touch2 = null);

    internal readonly record struct GamePadReading(GamePadDevice Device, GamePadSample Sample);

    internal interface IGamePadSource : IDisposable
    {
        string Name { get; }
        /// <summary>Adds every connected pad, once per frame on the game thread.</summary>
        void Poll(List<GamePadReading> readings);
    }

    /// <summary>One controller at one moment. Immutable, so the editor can read it from the UI thread.</summary>
    public sealed class PadSnapshot
    {
        private readonly int[] _presses;
        /// <summary>Player slot 0..3, or -1 for a fifth pad.</summary>
        public int Slot { get; }
        public GamePadDevice Device { get; }
        public GamePadSample Sample { get; }

        internal PadSnapshot(int slot, GamePadDevice device, GamePadSample sample, int[] presses)
        {
            Slot = slot;
            Device = device;
            Sample = sample;
            _presses = presses;
        }

        /// <summary>How often this button (one bit) has gone down since the pad connected.</summary>
        public int PressCount(PadButtons button) => _presses[System.Numerics.BitOperations.Log2((uint)button)];
    }

    /// <summary>
    /// The one reader of controllers. <see cref="Poll"/> runs once per frame on the game thread; the game
    /// (<see cref="Logic.GameInput"/>), the Input panel and Anvil's Listen window all read <see cref="Snapshot"/>.
    /// </summary>
    public sealed class GamePadService : IDisposable
    {
        public const int Slots = 4;
        // MonoGame's default dead zone (IndependentAxes) and trigger threshold, so games feel as they did with XInput.
        private const float LeftDeadZone = 7849f / 32767f, RightDeadZone = 8689f / 32767f, TriggerButton = 30f / 255f;

        internal static readonly (PadButtons Pad, Buttons Xna)[] ButtonMap =
        {
            (PadButtons.A, Buttons.A), (PadButtons.B, Buttons.B), (PadButtons.X, Buttons.X), (PadButtons.Y, Buttons.Y),
            (PadButtons.Back, Buttons.Back), (PadButtons.Guide, Buttons.BigButton), (PadButtons.Start, Buttons.Start),
            (PadButtons.LeftStick, Buttons.LeftStick), (PadButtons.RightStick, Buttons.RightStick),
            (PadButtons.LeftShoulder, Buttons.LeftShoulder), (PadButtons.RightShoulder, Buttons.RightShoulder),
            (PadButtons.DPadUp, Buttons.DPadUp), (PadButtons.DPadDown, Buttons.DPadDown),
            (PadButtons.DPadLeft, Buttons.DPadLeft), (PadButtons.DPadRight, Buttons.DPadRight),
        };

        private sealed class Pad
        {
            public GamePadDevice Device;
            public GamePadSample Sample;
            public readonly int[] Presses = new int[32];
            public int Slot = -1;
            public bool Seen;
            public PadSnapshot Published;
        }

        private readonly IGamePadSource _source;
        private readonly List<GamePadReading> _readings = new();
        private readonly List<Pad> _pads = new();
        private readonly Dictionary<string, int> _lastSlot = new();
        private volatile PadSnapshot[] _snapshot = Array.Empty<PadSnapshot>();

        /// <summary>"SDL" or "XInput".</summary>
        public string SourceName => _source.Name;
        /// <summary>Why SDL is not in use, or empty.</summary>
        public string Error { get; } = "";
        /// <summary>Every connected pad, slot order first. A new array only when something changed.</summary>
        public IReadOnlyList<PadSnapshot> Snapshot => _snapshot;

        /// <summary>SDL, or XInput when SDL can't be loaded.</summary>
        public static GamePadService Create()
        {
            SdlGamePadSource sdl = SdlGamePadSource.TryCreate(out string error);
            return sdl != null ? new GamePadService(sdl) : new GamePadService(new XInputGamePadSource(), error);
        }

        internal GamePadService(IGamePadSource source, string error = "")
        {
            _source = source;
            Error = error ?? "";
        }

        internal IGamePadSource Source => _source;

        public void Poll()
        {
            _readings.Clear();
            _source.Poll(_readings);
            bool changed = false;
            foreach (Pad pad in _pads) pad.Seen = false;
            foreach (GamePadReading reading in _readings)
            {
                Pad pad = Find(reading.Device.Id);
                if (pad == null)
                {
                    pad = new Pad { Device = reading.Device };
                    _pads.Add(pad);
                }
                pad.Seen = true;
                uint pressed = (uint)(reading.Sample.Buttons & ~pad.Sample.Buttons);
                for (int bit = 0; pressed != 0; bit++, pressed >>= 1)
                    if ((pressed & 1) != 0) pad.Presses[bit]++;
                if (pad.Published != null && pad.Sample == reading.Sample && pad.Device == reading.Device) continue;
                pad.Device = reading.Device;
                pad.Sample = reading.Sample;
                pad.Published = null;
                changed = true;
            }
            for (int i = _pads.Count - 1; i >= 0; i--)
            {
                if (_pads[i].Seen) continue;
                _pads.RemoveAt(i);
                changed = true;
            }
            changed |= AssignSlots();
            if (!changed) return;

            var snapshot = new PadSnapshot[_pads.Count];
            for (int i = 0; i < snapshot.Length; i++)
            {
                Pad pad = _pads[i];
                snapshot[i] = pad.Published ??= new PadSnapshot(pad.Slot, pad.Device, pad.Sample, (int[])pad.Presses.Clone());
            }
            Array.Sort(snapshot, (a, b) => Order(a.Slot).CompareTo(Order(b.Slot)));
            _snapshot = snapshot;

            static int Order(int slot) => slot < 0 ? Slots : slot;
        }

        private Pad Find(long id)
        {
            foreach (Pad pad in _pads)
                if (pad.Device.Id == id) return pad;
            return null;
        }

        // A pad keeps its slot; one that returns gets its old slot if that is free, any other the lowest free one.
        private bool AssignSlots()
        {
            bool changed = false;
            foreach (Pad pad in _pads)
            {
                if (pad.Slot >= 0) continue;
                int slot = -1;
                if (_lastSlot.TryGetValue(pad.Device.Key, out int old) && Free(old)) slot = old;
                for (int i = 0; slot < 0 && i < Slots; i++)
                    if (Free(i)) slot = i;
                if (slot < 0) continue;
                pad.Slot = slot;
                pad.Published = null;
                _lastSlot[pad.Device.Key] = slot;
                changed = true;
            }
            return changed;

            bool Free(int slot)
            {
                foreach (Pad pad in _pads)
                    if (pad.Slot == slot) return false;
                return true;
            }
        }

        /// <summary>The state of the pad in <paramref name="slot"/> (disconnected when there is none).</summary>
        public GamePadState State(int slot)
        {
            foreach (PadSnapshot pad in _snapshot)
                if (pad.Slot == slot) return ToState(pad.Sample);
            return GamePadState.Default;
        }

        /// <summary>A sample as MonoGame would have reported it through XInput.</summary>
        public static GamePadState ToState(in GamePadSample sample)
        {
            Buttons buttons = 0;
            foreach (var (pad, xna) in ButtonMap)
                if ((sample.Buttons & pad) != 0) buttons |= xna;
            if (sample.LeftTrigger >= TriggerButton) buttons |= Buttons.LeftTrigger;
            if (sample.RightTrigger >= TriggerButton) buttons |= Buttons.RightTrigger;
            return new GamePadState(DeadZone(sample.LeftStick, LeftDeadZone), DeadZone(sample.RightStick, RightDeadZone),
                sample.LeftTrigger, sample.RightTrigger, buttons);
        }

        private static Vector2 DeadZone(Vector2 stick, float zone) => new(DeadZone(stick.X, zone), DeadZone(stick.Y, zone));

        private static float DeadZone(float value, float zone)
        {
            if (value > zone) value -= zone;
            else if (value < -zone) value += zone;
            else return 0f;
            return MathHelper.Clamp(value / (1f - zone), -1f, 1f);
        }

        public void Dispose() => _source.Dispose();
    }
}
