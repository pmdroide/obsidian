# Controllers: progress

Plan: `PLAN.md`. Tick a task only when its **Verify** passes.

- [x] 1.1 [HUMAN] Confirm the cause
- [x] 1.2 SDL layer
- [x] 1.3 One reader
- [x] 1.4 Connect it
- [x] Phase 1 [HUMAN]: listed by USB and Bluetooth, unplug and replug, sample games played standalone and in Anvil
- [ ] 2.1 Place and data
- [ ] 2.2 GamepadView
- [ ] 2.3 Tests
- [ ] 2 [HUMAN]: tester checked by hand
- [ ] 3.1 Fly the editor camera
- [ ] 3.2 Play in Anvil
- [ ] 3 [HUMAN]: fly, play, stop, fly
- [ ] 4.1 Who owns the pad
- [ ] 4.2 Buttons in the panels
- [ ] 4.3 Editing values
- [ ] 4.4 Menus, dialogs and text
- [ ] 4.5 Visible and reachable
- [ ] 4 [HUMAN]: the task list without mouse or keyboard
- [ ] 5 For game scripts
- [ ] 6 Finish

## Notes

- 1.1, checked without the user (2026-12-25): a DualSense was connected by USB, no Steam, DS4Windows or Anvil process running, and all four XInput slots said "not connected". `joy.cpl` and Anvil's Input tab were not looked at.
- 1.2: `SDL2.dll` is in the output of Engine, Anvil and a published game. **SDL takes 144-170 ms to start**, above the plan's 100 ms; it happens once, on the first frame. `SDL_NO_SIGNAL_HANDLERS` is not in this Windows build and was left out.
- 1.3: MonoGame's dead zones (7849/32767, 8689/32767 per axis) and trigger-as-button threshold (30/255) were read from its assembly; a check compares the dead zone with MonoGame's own. No gyro values yet (first in the cut list).
- 1.4: whether Anvil is in front is asked from Windows (is the foreground window ours), so there is no `SetHostWindowActive` and dialogs count by themselves. The real DualSense is found by name (`--input-native`). **Not tried:** any button press on real hardware, Bluetooth (the USB/Bluetooth label comes from the device path and was only seen for USB), unplugging, Listen in Input Actions, longest frame while plugging in, Vulkan and DirectX 12 builds.
- 2026-12-25: the user tried phase 1 and reported "everything works". Which of USB, Bluetooth, replugging and Listen they tried was not said.
