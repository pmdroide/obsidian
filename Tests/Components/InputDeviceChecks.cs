using Anvil.Models;
using Anvil.ViewModels;
using Engine.Editor;
using Engine.InputDevices;
using Engine.InputDevices.Sdl;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

internal static class InputDeviceChecks
{
    public static void Run()
    {
        var provider = new FakeProvider();
        var monitor = new InputDeviceMonitor(provider);
        var bridge = new EditorBridge();
        bridge.BindInputDevices(monitor);
        var panel = new InputDevicesViewModel();
        panel.AttachBridge(bridge);
        Check(panel.KeyboardStatus == "Waiting..." && !panel.HasControllers,
            "Input panel waits for the first device scan");

        monitor.Update(TimeSpan.Zero);
        panel.Refresh();
        Check(panel.KeyboardStatus == "Available" && panel.MouseStatus == "Available" &&
            panel.TouchStatus == "Not detected" && panel.PenStatus == "Not detected" &&
            panel.ControllerStatus == "Not connected" && !panel.HasControllers,
            "Input panel reflects desktop devices and no-controller state");
        monitor.Update(TimeSpan.FromMilliseconds(200));
        Check(provider.Scans == 1, "device discovery is throttled between frames");

        var connected = new List<ControllerDeviceSnapshot>
        {
            new(1, "Test gamepad", "GamePad", "Left stick / Triggers"),
            new(3, "Test wheel", "Wheel", "Vibration"),
        };
        provider.Next = new InputDeviceSnapshot(1, 1, true, true, connected);
        connected.Clear();
        monitor.Update(TimeSpan.FromMilliseconds(300));
        panel.Refresh();
        Check(panel.ControllerCount == 2 && panel.Controllers[0].PlayerLabel == "Player 2" &&
            panel.Controllers[1].PlayerLabel == "Player 4" && panel.TouchStatus == "Available" &&
            panel.PenStatus == "Available", "connected controllers list their actual player slots and extra input devices");
        var previous = bridge.InputDevices;
        var firstRow = panel.Controllers[0];
        provider.Next = new InputDeviceSnapshot(1, 1, true, true, previous.Controllers);
        monitor.Update(TimeSpan.FromMilliseconds(500));
        panel.Refresh();
        Check(ReferenceEquals(panel.Controllers[0], firstRow), "unchanged controller rows stay stable during refresh");

        provider.Next = new InputDeviceSnapshot(0, 1, false, false,
            new[] { new ControllerDeviceSnapshot(3, "Replacement wheel", "Wheel", "Triggers") });
        monitor.Update(TimeSpan.FromMilliseconds(500));
        panel.Refresh();
        Check(panel.ControllerCount == 1 && panel.Controllers[0].Name == "Replacement wheel" &&
            panel.Controllers[0].Slot == 3 && panel.KeyboardStatus == "Not detected",
            "unplugged controllers disappear and replacement devices update the list");
        Check(previous.Controllers.Count == 2 && previous.Controllers[0].Name == "Test gamepad",
            "published device snapshots remain independent of later scans and source collections");

        provider.Next = new InputDeviceSnapshot(null, 1, false, false,
            Array.Empty<ControllerDeviceSnapshot>(), false, "Controller detection unavailable.");
        monitor.Update(TimeSpan.FromMilliseconds(500));
        panel.Refresh();
        Check(!panel.HasControllers && panel.KeyboardStatus == "Detection unavailable" &&
            panel.MouseStatus == "Available" && panel.ControllerStatus == "Detection unavailable" &&
            panel.EmptyControllerMessage == "Controller detection is unavailable.",
            "detection failures are distinct from disconnected devices and preserve known statuses");
        provider.Next = new InputDeviceSnapshot(1, 1, false, false, Array.Empty<ControllerDeviceSnapshot>());
        monitor.Update(TimeSpan.FromMilliseconds(500));
        panel.Refresh();
        Check(panel.StatusMessage == "" && panel.ControllerStatus == "Not connected" && !panel.HasControllers,
            "a later successful scan clears errors and restores the empty-controller state");

        var main = new MainWindowViewModel();
        main.SetInspectorViewCommand.Execute("Input");
        Check(main.IsWorkspaceInputView && !main.IsWorkspaceSteamView && main.IsInspectorSelectionView,
            "Window Input opens the Input Devices workspace tab");
        Console.WriteLine("Input device discovery and editor checks passed.");
        RunGamePads();
    }

    // The one controller reader, with pads that only exist here.
    private static void RunGamePads()
    {
        var source = new FakePads();
        using var service = new GamePadService(source);
        source.Add(1, "a");
        source.Add(2, "b");
        service.Poll();
        var first = service.Snapshot;
        Check(first.Count == 2 && first[0].Slot == 0 && first[1].Slot == 1 && first[1].Device.Key == "b",
            "pads take the lowest free slots");
        service.Poll();
        Check(ReferenceEquals(first, service.Snapshot), "nothing changed, so no new snapshot is published");

        source.Remove(1);
        service.Poll();
        Check(service.Snapshot.Count == 1 && service.Snapshot[0].Slot == 1 && !service.State(0).IsConnected &&
            service.State(1).IsConnected, "a pad keeps its slot when player 1 leaves");
        source.Add(3, "c");
        service.Poll();
        source.Remove(3);
        source.Add(4, "a");
        service.Poll();
        Check(service.Snapshot[0].Slot == 0 && service.Snapshot[0].Device.Key == "a", "a returning pad gets its old slot");
        source.Add(5, "d");
        source.Add(6, "e");
        source.Add(7, "f");
        service.Poll();
        Check(service.Snapshot.Count == 5 && service.Snapshot[4].Slot == -1, "a fifth pad has no player slot");
        source.Remove(5);
        service.Poll();
        Check(service.Snapshot.All(p => p.Slot >= 0), "a waiting pad takes a slot that is freed");

        source.Set(2, new GamePadSample(PadButtons.A | PadButtons.DPadUp, new Vector2(1, -1), new Vector2(0.2f, 0.5f), 1f, 29f / 255f));
        service.Poll();
        source.Set(2, default);
        service.Poll();
        source.Set(2, new GamePadSample(PadButtons.A | PadButtons.DPadUp, new Vector2(1, -1), new Vector2(0.2f, 0.5f), 1f, 29f / 255f));
        service.Poll();
        var tapped = service.Snapshot.First(p => p.Device.Id == 2);
        Check(tapped.PressCount(PadButtons.A) == 2 && tapped.PressCount(PadButtons.B) == 0, "presses are counted");
        GamePadState state = service.State(tapped.Slot);
        Check(state.IsButtonDown(Buttons.A) && state.DPad.Up == ButtonState.Pressed && state.IsButtonDown(Buttons.DPadUp) &&
            state.IsButtonDown(Buttons.LeftTrigger) && !state.IsButtonDown(Buttons.RightTrigger) && state.Triggers.Left == 1f,
            "buttons and triggers reach MonoGame's state, a trigger also as a button from 30/255");
        Check(state.ThumbSticks.Left == new Vector2(1, -1) && state.ThumbSticks.Right.X == 0f &&
            state.ThumbSticks.Right.Y > 0f, "full stick range and dead zone");

        // The same numbers as MonoGame's own dead zone.
        var monoGame = typeof(GamePadThumbSticks).GetConstructors(System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic).Single(c => c.GetParameters().Length == 4);
        for (float v = -1f; v <= 1f; v += 0.0125f)
        {
            var raw = new Vector2(v, -v);
            var theirs = (GamePadThumbSticks)monoGame.Invoke(new object[] { raw, raw,
                GamePadDeadZone.IndependentAxes, GamePadDeadZone.IndependentAxes });
            GamePadState ours = GamePadService.ToState(new GamePadSample(PadButtons.None, raw, raw, 0, 0));
            Check(Vector2.Distance(ours.ThumbSticks.Left, theirs.Left) < 1e-5f &&
                Vector2.Distance(ours.ThumbSticks.Right, theirs.Right) < 1e-5f, "dead zone equals MonoGame's at " + v);
        }
        Check(SdlGamePadSource.Axis(short.MinValue) == -1f && SdlGamePadSource.Axis(short.MaxValue) == 1f &&
            SdlGamePadSource.Stick(0, short.MinValue).Y == 1f, "SDL axes: full range, and up is positive");
        // Through the game's own input: a D-pad press counts as a button, and nothing is held in the background.
        var previous = (Engine.Logic.GameInput.GamePads, Engine.Logic.GameInput.HostActive);
        Engine.Logic.GameInput.GamePads = service;
        bool front = true;
        Engine.Logic.GameInput.HostActive = () => front;
        source.Set(2, default);
        service.Poll();
        Engine.Logic.GameInput.Update(0.016f);
        source.Set(2, new GamePadSample(PadButtons.DPadLeft, Vector2.Zero, Vector2.Zero, 0, 0));
        service.Poll();
        Engine.Logic.GameInput.Update(0.016f);
        Check(Engine.Logic.GameInput.AnyGamePadButtonPressed && Engine.Logic.GameInput.WasPressed(Buttons.DPadLeft),
            "a D-pad press is a pressed button");
        front = false;
        Engine.Logic.GameInput.Update(0.016f);
        Check(!Engine.Logic.GameInput.IsDown(Buttons.DPadLeft) && Engine.Logic.GameInput.Pads[tapped.Slot].IsConnected,
            "with Anvil in the background pads stay connected and read as untouched");
        (Engine.Logic.GameInput.GamePads, Engine.Logic.GameInput.HostActive) = previous;
        Engine.Logic.GameInput.Update(0.016f);

        using var fallback = new GamePadService(new FakePads(), "SDL2.dll could not be loaded");
        Check(fallback.Error.Length > 0 && fallback.Snapshot.Count == 0, "the reason SDL is not in use is kept");
        Console.WriteLine("Controller reader checks passed.");
    }

    private sealed class FakePads : IGamePadSource
    {
        private readonly List<GamePadReading> _pads = new();
        public string Name => "Fake";
        public void Add(int id, string key) => _pads.Add(new GamePadReading(new GamePadDevice(id, key, "Pad " + key,
            GamePadKind.PlayStation, "USB", "", GamePadFeatures.Vibration), default));
        public void Remove(int id) => _pads.RemoveAll(p => p.Device.Id == id);
        public void Set(int id, GamePadSample sample)
        {
            int i = _pads.FindIndex(p => p.Device.Id == id);
            _pads[i] = _pads[i] with { Sample = sample };
        }
        public void Poll(List<GamePadReading> readings) => readings.AddRange(_pads);
        public void Dispose() { }
    }

    public static void RunNative()
    {
        using var service = GamePadService.Create();
        // SDL finds devices on its own thread: give it a moment.
        for (int i = 0; i < 100; i++) { service.Poll(); System.Threading.Thread.Sleep(10); }
        Console.WriteLine($"Controllers read with {service.SourceName}" +
            (service.Source is SdlGamePadSource sdl ? $", started in {sdl.StartMilliseconds:0} ms" : ": " + service.Error));
        foreach (var pad in service.Snapshot)
            Console.WriteLine($"  player {pad.Slot + 1}: {pad.Device.Name} ({pad.Device.Kind}, {pad.Device.Connection}, " +
                $"{pad.Device.Battery}; {pad.Device.Features})");
        var monitor = new InputDeviceMonitor(() => service);
        monitor.Update(TimeSpan.Zero);
        var snapshot = monitor.Snapshot;
        Check(snapshot.KeyboardCount.HasValue && snapshot.MouseCount.HasValue && snapshot.ControllerScanSucceeded,
            "native Windows keyboard, mouse and controller discovery succeeds: " + snapshot.Message);
        Console.WriteLine($"Native input scan: keyboards={snapshot.KeyboardCount}, mice={snapshot.MouseCount}, " +
            $"controllers={snapshot.Controllers.Count}, touch={snapshot.TouchAvailable}, pen={snapshot.PenAvailable}.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Input device check failed: " + message);
    }

    private sealed class FakeProvider : IInputDeviceProvider
    {
        public int Scans;
        public InputDeviceSnapshot Next = new(1, 1, false, false, Array.Empty<ControllerDeviceSnapshot>());
        public InputDeviceSnapshot Capture() { Scans++; return Next; }
    }
}
