# Controllers in Anvil: plan for Sonnet

Detect any common controller, make it work in games (standalone and Play in Anvil), use it to fly the editor camera and to work Anvil's menus and panels, and turn the Input tab into a visual gamepad tester.

Written 2026-12-25 by reading only; nothing was built or run, and no controller was plugged in. Line numbers may have moved: other work was uncommitted at the time.

## 0. Before starting

1. The ToolFixes work was changing `Engine.cs`, `EditorBridge.cs`, `IEditorBridge.cs` and `MainWindow.axaml`, which this plan changes too. Start when `git status` is clean or the user says so.
2. Copy this file to `Docs/Research/Controllers/PLAN.md` and make `PROGRESS.md` beside it, one checkbox per task, with a Notes section. Tick a task only when its **Verify** passes. Write down what was not tested.
3. Read `Docs/markdown/Input Architecture.md` and `Docs/markdown/Input_Actions.md`.
4. One engine or Anvil instance at a time. Commit only when asked.
5. Tasks marked **[HUMAN]** need the user holding the controller. Do not tick them from automated results.

## 1. Why it does not work today

**Main cause (strong evidence, confirm in 1.1): only XInput pads are visible.** On the default DX11 build, MonoGame reads controllers through `SharpDX.XInput`. XInput knows Xbox-compatible pads only. Windows on this PC has records of a **DualSense** (`VID_054C&PID_0CE6`) over USB and Bluetooth. That pad is a plain HID device, so `GamePad.GetState` never reports it. The panel says as much: "Controller detection supports Xbox-compatible controllers."

**The rest of the gap**

| Finding | Where |
|---|---|
| The panel is a list of text: name, type, features. It never shows a button or stick | `MainWindow.axaml:990-1062`, `ControllerDeviceSnapshot` |
| Devices are scanned twice a second, too slow for a tester | `InputDeviceMonitor.Update` |
| Three separate places read the hardware: the monitor, the game, the Listen window | `WindowsInputDeviceProvider`, `GameInput.PollGamePads`, `InputActionsWindow.ReadPad` |
| The editor camera reads only mouse and keyboard | `Input.EditorCameraEvents` |
| No vibration anywhere (`SetVibration` is never called) | whole engine |
| Prompts always say "A", "B", "LB", also for a PlayStation pad | `InputControls` names; literals in `MainMenuScript`, `PauseMenuScript`, `MultiplayerTestScript` |
| In Anvil the pad would keep driving Play while another program is in front (`Input.Unfocused` is never true there) | `Input.cs`, `GameInput.PollGamePads` |
| The Vulkan and DX12 builds use another MonoGame input layer, never tested with a pad | `Docs/Research/MonoGameUpgrade/PLAN.md:46` |

**What is good and stays:** `GameInput.Pads` / `LastPads`, `InputControls`, `InputActions` and every script work on MonoGame's `GamePadState`. No script calls `GamePad` directly. So **replace where the state comes from, and everything above it keeps working.** `OverrideGamePad` already lets checks fake a pad.

## 2. Decisions

1. **Read controllers with SDL2**, for all pads and all three graphics builds. It supports Xbox, DualShock 4, DualSense, Switch Pro and many generic pads, with names, battery, vibration, light, touchpad and motion.
   - Native file: package `MonoGame.Library.SDL` 2.32.10.2 (already in this PC's package cache). C# side: about 25 own `DllImport` declarations in one file. No wrapper library.
   - Use the GameController API only. Never initialise SDL video and never create a window.
   - Why not SDL3: nothing here needs it, and it adds a new binding package.
   - Why not our own DualSense reader: one pad model per parser, plus Bluetooth checksums.
2. **XInput stays as the fallback** when `SDL2.dll` cannot load. The panel says which one is in use.
3. **One reader.** One class polls once per frame on the game thread and publishes an immutable snapshot. The game, tester and Listen window all use it.
4. **`GamePadState` stays the engine's type.** The new source converts to it.
5. **"Working in the editor" means three things:** games respond in Play, the pad flies the editor camera, and it works Anvil's menus, panels and dialogs (phase 4). The user asked for all three. Not included: dragging gizmos, painting and drawing on the Map and Model Editor canvases, and Windows' own file dialogs.
6. **The tester shows raw values** next to what the game receives, so drift and dead zone are visible.
7. Saved names (`GamePad/A`, `GamePad/LeftStick`) never change. Only what is shown on screen depends on the pad.
8. Buttons are icons with a hover name (`ToolTip.Tip`, `AutomationProperties.Name`), as the user prefers.

## Phase 1: Detection

### 1.1 [HUMAN] Confirm the cause
Ask the user to connect the controller by USB. Check that Windows' own tester (`joy.cpl`) reacts and that Anvil's Input tab says "No controllers connected". Note the result, and whether Steam, DS4Windows or similar is running. If the pad is *not* a PlayStation one, or Anvil does list it, stop and tell the user before continuing.

### 1.2 SDL layer: `Engine/InputDevices/Sdl/SdlNative.cs`
- Package reference in `Engine.csproj` without a backend condition.
- Set before `SDL_InitSubSystem(SDL_INIT_GAMECONTROLLER)`:
  - `SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS=1`: we have no SDL window, so SDL always thinks it is in the background.
  - `SDL_JOYSTICK_THREAD=1`: Windows device messages are handled on SDL's own thread. It must be set before initialising.
  - `SDL_JOYSTICK_HIDAPI_PS5_RUMBLE=1` and `SDL_JOYSTICK_HIDAPI_PS4_RUMBLE=1`: needed for vibration, light and motion over Bluetooth.
  - `SDL_NO_SIGNAL_HANDLERS=1`.
  - `SDL_GAMECONTROLLER_USE_BUTTON_LABELS=0`: buttons by position, so "A" is always the bottom button.
  Check each name and default against the SDL2 wiki; do not trust this list blindly.
- A missing DLL or failed init returns "unavailable" with a reason. It never throws into the game loop.

**Verify:** `SDL2.dll` is present in the output of Engine and Anvil, and in a build made by `GameBuilder.cs`. Engine start is not noticeably slower (measure the init; report if above 100 ms).

### 1.3 One reader: `Engine/InputDevices/GamePadService.cs`
- `IGamePadSource` with `SdlGamePadSource`, `XInputGamePadSource` and a fake for checks.
- Called once per frame from `Engine.Update` next to `_inputDevices.Update`, before the `active` check, so detection also runs in the background.
- `PadSnapshot` (immutable): slot, device id, name, kind (Xbox, PlayStation, Switch, Generic), connection, battery, what it has (vibration, trigger vibration, light, touchpad, motion), raw sticks and triggers, buttons including Guide, touchpad click, paddles and mute, touch points, gyro, and a press counter per button, so the tester does not miss a tap between two screen updates.
- **Slots:** a pad gets the lowest free slot of the four and keeps it. A pad that returns gets its old slot when it is still free. A fifth pad is listed as "no free player slot".
- Hot-plug: rescan on SDL's added and removed events. Close handles when a pad is removed and at shutdown.
- A game that is not using a pad must not pay for it: reuse buffers and publish a new snapshot only when something changed.

**Conversion to `GamePadState`** (easy to get wrong):
- SDL's stick Y points down; MonoGame's points up. -32768 must become exactly -1.
- Apply the same dead zone MonoGame applies today (its default, independent axes), so existing games feel the same. Read the values from MonoGame's source; do not guess.
- Also set `Buttons.LeftTrigger` and `Buttons.RightTrigger` past MonoGame's threshold: `GameInput.WasPressed(Buttons.RightTrigger)` depends on them.
- Check that D-pad presses count in `AnyGamePadButtonPressed`: `GameInput.Update` first compares `.Buttons`, which may not include the D-pad. Fix it if so.

### 1.4 Connect it
- `GameInput.PollGamePads` reads the service. Keep `PadOverrides`, the empty-slot rules and the `Unfocused` behaviour.
- `WindowsInputDeviceProvider` keeps keyboard, mouse, touch and pen; its controller list comes from the service.
- `InputActionsWindow.ReadPad` uses the snapshot through the bridge. It runs on the UI thread and must not call SDL.
- `LookDevCapture` benchmark runs still see no controller.
- **Anvil in the background:** add `SetHostWindowActive(bool)` to the bridge, set by `MainWindow` activation (dialogs owned by Anvil count as active). When false, pads read as untouched for the game; the tester keeps showing raw input.

**Verify:** extend `InputDeviceChecks` and `InputActionChecks` with the fake source: stick direction and full range, dead zone equal to MonoGame's, trigger buttons, slots staying put when pad 1 leaves, reconnecting, five pads, fallback when SDL is missing. All existing input checks still pass. `grep` finds no `GamePad.GetState` outside the XInput source.

**[HUMAN] Verify:** the controller is listed with its real name by USB and by Bluetooth, disappears within a second when unplugged, and returns. `CollisionTest`, the pause menu and `PunchDungeon` can be played with it, standalone and with Play in Anvil.

**Stop and report.** This is the fix for "it does not work"; the rest builds on it.

## Phase 2: The visual tester

### 2.1 Place and data
- Keep the Input tab (Window > Input). Move its content from `MainWindow.axaml` into `Views/InputView.axaml(.cs)`: input actions button, tester, then the short keyboard/mouse/touch/pen list.
- Bridge: `IReadOnlyList<PadSnapshot> GamePads` (thread-safe read), `EnqueueGamePadRumble`, `EnqueueGamePadLight`. Update every implementation of `IEditorBridge`, including test fakes.
- The view reads snapshots with a timer at about 60 per second, only while visible, the way `ModelViewport.cs` does.

### 2.2 `Controls/GamepadView.cs`
Drawn with vector shapes, sized to the panel, using Anvil's theme colours. No pictures and no brand logos.

```
+--------------------------------------------------------------+
| [1 DualSense] [2 Xbox]        USB   battery 80%      SDL     |
|                                                              |
|      [L2 ####----]                       [R2 --------]       |
|      [L1]           +--------------+               [R1]      |
|         ^           |   touchpad   |             /\          |
|       <   >         |     o        |           []  ()        |
|         v           +--------------+             ><          |
|            ( L )                       ( R )                 |
|                                                              |
|  Left stick  x  0.02  y -0.01     Right stick x 0.00 y 0.71  |
|  Game gets   x  0.00  y  0.00                 x 0.00 y 0.68  |
+--------------------------------------------------------------+
| Vibration: left [----]  right [----]  test   | Tested 9/17   |
+--------------------------------------------------------------+
```

- Two layouts: Xbox (left stick on top) and PlayStation (sticks side by side, touchpad). Switch uses the Xbox layout with its own labels. Generic uses Xbox.
- Pressed buttons fill; triggers fill by amount; stick caps move, with the dead zone drawn as a ring and a short trail.
- PlayStation labels: Cross, Circle, Square, Triangle, L1, R1, L2, R2, L3, R3, Create, Options. Xbox: A, B, X, Y, LB, RB and so on.
- State must not depend on colour alone: a pressed button also gets a thicker outline.
- No controller: show the drawing dimmed, with "Connect a controller by USB or Bluetooth", and the SDL error if there is one.

### 2.3 Tests
- **Tested:** each control gets a tick once used; reset button. Clicking a control's name highlights it.
- **Drift:** hands off for 3 seconds; shows the average offset and whether the current dead zone hides it.
- **Range:** roll each stick around its edge; shows how far it reaches in every direction.
- **Vibration:** left and right strength, and trigger vibration when supported. It always stops by itself after 1 second, and on leaving the tab, closing Anvil or unplugging.
- **Light, touchpad, motion:** shown only when the pad has them.
- **Actions:** a list of the project's input actions that light up when the pad triggers them. This answers "why doesn't my game react?".
- **Send to game** switch, on by default. Off: the tester sees the pad but the game and camera do not. It turns back on when the tab is left.

**Verify:** view model checks with fake pads (choosing a pad, unplugging the chosen one, ticks from press counters, vibration stopping). Pictures of the tab with a fake PlayStation and a fake Xbox pad at several panel widths; look at them. With the tab hidden, no timer runs.

**[HUMAN] Verify:** every button, stick and trigger lights the right part; vibration is felt on the correct side; it still works over Bluetooth.

**Stop and report** with pictures.

## Phase 3: The controller in the editor

### 3.1 Fly the editor camera (Edit mode only)

| Control | Does |
|---|---|
| Left stick | Move forward, back, sideways |
| Right stick | Look |
| Right / left trigger | Up / down |
| Right / left bumper, held | Faster / slower |

- Add it to `Input.EditorCameraEvents` as a separate method, **before** the early return that needs the mouse over the viewport. Its conditions: Anvil is the active program, the viewport is shown, the scene is not in Play, no text box has focus, no dialog is open, "Send to game" is on.
- Scale by elapsed time and use the same yaw/pitch code (`ApplyYawPitch`) as the mouse. Square the stick value for fine control.
- Create/Back changes between the camera and the panels (4.1). Until phase 4 exists, the camera always has the pad in Edit mode.
- Settings in the Input tab, saved with the user's editor settings and not in the project: on/off (default on), move speed, look speed, invert Y.
- It must not mark the scene as changed.

**Verify:** a check with a fake pad: the camera moves the same distance at 30 and 144 updates per second, and does not move in Play, in the background or while typing.

### 3.2 Play in Anvil
- Starting Play with a button held must not fire that action. Stopping Play stops vibration and clears held buttons.
- The pad works without the mouse over the viewport.

**[HUMAN] Verify:** fly around a scene, press Play, play, stop, and fly again, using the mouse only for Play and Stop (phase 4 removes that).

## Phase 4: Menus and panels

The pad moves a visible focus ring around Anvil instead of moving a mouse pointer. Avalonia 12 already has the parts: `XYFocus` (moves focus by direction), `KeyDeviceType.Gamepad`, and `FocusManager.TryMoveFocus`. Anvil uses none of them yet. Avalonia does not read a pad itself; we feed it.

### 4.1 Who owns the pad
One class, `Services/GamepadNavigator.cs`, decides, and only one owner gets input at a time:

| Owner | When | Switch |
|---|---|---|
| Game | Play is running | Hold **Create/Back** for 1 second: stops Play |
| Camera | Edit mode, viewport shown | Press **Create/Back**: go to panels |
| Panels | Edit mode, or a menu or dialog is open | Press **Create/Back**, or Circle/B at the top level: go to the camera |
| Tester | "Send to game" is off | Leave with the mouse, keyboard, or Create/Back held for 1 second |

- Always show the owner and the main buttons in the **status bar**, with the names of the connected pad. Not over the viewport: the engine's native window covers anything Avalonia draws there.
- On a change of owner, ignore every button until it is released, so one press never acts twice.
- The hold must not reach the game as a short press either: in Play, send Create/Back on release when it was short. Document this small delay.
- Moving the mouse or typing hides the pad focus ring; the next pad press shows it again.

### 4.2 Buttons in the panels

| Button (PlayStation / Xbox) | Does |
|---|---|
| D-pad, left stick | Move focus; repeats while held (use the timings of `GameInput`'s menus) |
| Cross / A | Press, open, or start editing a field |
| Circle / B | Cancel the edit, close the menu, or go one level out |
| Square / X | Context menu of the focused row |
| Triangle / Y | Search box of the panel, when it has one |
| L1, R1 / LB, RB | Previous or next panel: top menu, toolbar, workspace tabs, workspace, hierarchy, inspector, console, assets |
| L2, R2 / LT, RT | Previous or next tab in this panel |
| Right stick | Scroll the panel |
| Options / Start | Play |

- Remember the last focus in every panel and return to it. If that control is gone, take the nearest one still there. Focus must never be lost silently.
- Skip hidden, disabled and collapsed parts and closed panels.
- Set `XYFocus.NavigationModes` to `Gamepad` only, on the window and its dialogs. Not `Keyboard` or `Enabled`: the arrow keys must keep working as they do now.
- **Synthetic key events:** `MonoGameHost.OnTopLevelKeyDown/Up` forwards every key in the window to the engine. Pad-made events would arrive there as real keys and move the game or camera. Ignore events with `KeyDeviceType.Gamepad` there. Check the other tunnel handlers too (`CutsceneEditorView`, `InputActionsWindow`, `ModelEditorView`).
- Prefer calling the focus and control APIs directly; raise key events only where a control offers nothing else (`Menu`, open `ComboBox`).

**Verify:** headless or view-level checks with a fake pad for owner changes, panel order, remembered focus and the ignored first press. An arrow key on the real keyboard behaves as before. Pad events never change `IsHostKeyDown`.

### 4.3 Editing values
Moving and editing are separate, or the stick would change a value every time it passed a field. Cross/A starts editing and the field shows it clearly; Cross/A again keeps the value; Circle/B restores the old one.

| Control (count in Anvil's views) | While editing |
|---|---|
| Number field (364) | Left/right one step, faster when held; L1 fine, R1 coarse |
| Checkbox, toggle, button | No editing: Cross/A acts at once |
| Expander (120) | Cross/A opens and closes; right goes in, left comes out |
| Dropdown (62), list | Up/down, then Cross/A |
| Slider (44) | Left/right |
| Text box (38) | The real keyboard, or 4.4 |
| Colour picker (22) | Opens; its sliders and fields work like the others |
| Tree (10) | Up/down; right opens, left closes or goes to the parent |
| Splitter | Skipped |

- One edit is one undo step, and the change shows live in the viewport as it does with the mouse.
- **Inspector refresh:** `BridgeReconciler.IsInspectorFocused` stops new engine values while anything in the inspector has focus. Pad focus rests there for a long time. For pad focus, set it only while a value is being edited.
- Collection rows are recreated on refresh; keep focus on the same property, not the same control object.

**Verify:** change a position, a colour, a material dropdown and a checkbox with a fake pad; undo each in one step; cancel restores the exact value. Leave focus in the inspector and move the object from elsewhere: the numbers follow.

### 4.4 Menus, dialogs and text
- Top menu, submenus, context menus and flyouts: opening moves focus in, closing returns it to where it was. Popups are their own windows, so the navigator must follow the active one.
- Every Anvil dialog (project settings, game settings, input actions, generate material) can be opened, used and closed. Circle/B is Cancel, never Save. Unsaved-changes questions start on the safe answer.
- In Input Actions, while a slot listens, the pad belongs to Listen: Cross/A must bind and not press a button. Wait for release first, because Cross/A started the listening. Creating a pad binding with a pad is the most likely use, so test it.
- A simple on-screen keyboard for text boxes: letters, digits, `. _ - /`, space, delete, done.
- Windows file dialogs cannot be controlled this way. Say "Use the mouse or keyboard for this window" in the status bar.
- Deleting still asks, or can be undone, exactly as today.

### 4.5 Make it visible and reachable
- One clear focus ring style for all controls, only for pad focus, at least 2 px, visible on every Anvil background. Today only a few controls have a `:focus-visible` style.
- Canvases (map plan, model picture, timelines): focus can enter and leave; the buttons beside them work. Show "Use the mouse here" for drawing.
- Go through **every** panel and tab and list what the pad cannot reach or gets stuck in. Fix with `XYFocus` hints on that control, not with special cases in the navigator.

**Verify:** a check that walks each panel with a fake pad: every visible, enabled control is reached and none traps the focus. Pictures of the ring in each panel.

**[HUMAN] Verify, without mouse or keyboard:** open a scene from Assets, choose an object in the hierarchy, change its position and colour, add a component, undo and redo, save, open and cancel Game Settings, bind Jump to another button, play, and stop.

**Stop and report.**

## Phase 5: For game scripts

1. `GameInput.SetRumble(left, right, seconds, player = 0)` and `StopRumble()`. Always limited in time. Cleared on pause, focus loss, Play stop, scene change and exit. Add a player setting for strength (0 turns it off).
2. `GameInput.PadStyle` (style of the pad used last), and `BindingText` / `DisplayName` that follow it. Replace the literal "A"/"B"/"D-Pad" hints in `MainMenuScript`, `PauseMenuScript` and `MultiplayerTestScript`. Check that every font used has the characters; use words ("Cross") rather than symbols.
3. `GameInput.PadConnected` / `PadDisconnected` events; the pause menu opens when the pad in use disconnects during play.
4. Use vibration in one sample: `PunchDungeon` heavy hits and the boss.

**Verify:** checks for the time limit and the cleanup cases; the existing action checks still pass; saved bindings are unchanged.

## Phase 6: Finish

- **Other builds:** compile Vulkan and DX12 and check that `SDL2.dll` and MonoGame's own runtime live together. If a controller appears twice there, read only ours.
- **Regression run:** solution build, all component checks including `--graphics`, a published game started from its folder. Run steps at the same time only when they do not both need the engine.
- **Optional, ask first:** automated tests with a real virtual pad. The ViGEm driver (1.22.0) is already installed here and can imitate an Xbox 360 or a DualShock 4 pad. It needs the `Nefarius.ViGEm.Client` package in the Tests project only, and must skip when the driver is missing. It would test the non-Xbox path without anyone holding a pad, but does not replace the DualSense test.
- **Documents:** `Input Architecture.md` (new controller section), `Input_Actions.md`, a new `Controllers.md` (tester, camera and panel buttons), `Engine_Wiring.md`, `Repo_Map.md`, `Recipes.md`, `Script_Behaviours.md`, `ISSUES.md`, `CHANGELOG.md` (signed "- Claude"), and versions in `README.md` (MAJOR.MINOR.PATCH). Add SDL's zlib licence where third-party licences are listed.

## Risks

| Risk | What to do |
|---|---|
| One pad shows up twice (DS4Windows or Steam also make a virtual Xbox pad) | Harmless for single player, since any pad drives it. Show both; let the user turn one off in the tester. Do not guess which is real |
| Vibration over Bluetooth switches the DualSense to its full mode, which other running programs may read differently until it reconnects | Document it; test by USB and Bluetooth separately |
| SDL called from two threads | Only the game thread calls it. The UI reads snapshots and queues requests |
| Dead zone or direction changes how existing games feel | The conversion checks in 1.3 compare with MonoGame's own result |
| `SDL2.dll` missing from published games | Check in 1.2; the XInput fallback keeps Xbox pads working |
| A press meant for a panel also reaches the game or camera | One owner at a time, wait for release on every change, and the synthetic key rule in 4.2 |
| The pad gets stuck in a panel with hundreds of fields | L1/R1 always leaves it; the walk check in 4.5 |
| Device scanning causes a hitch when plugging in | Measure the longest frame while connecting; report if above 30 ms |

## If it gets too big, cut in this order

Motion and light display, range test, trigger vibration, on-screen keyboard (4.4), pausing on disconnect (phase 5, item 3), Switch labels, pad use inside the Model and Map Editor tabs. Do not cut: 1.1 to 1.4, the live drawing, "Send to game", vibration stopping by itself, one owner at a time (4.1), separate moving and editing (4.3), the focus ring.

## Done when

- The user's controller is found by USB and Bluetooth, by name, without a restart.
- Every press is visible in the tester, on a drawing that matches the pad.
- It plays the sample games standalone and in Anvil, and flies the editor camera.
- The task list at the end of phase 4 can be done with the pad alone.
- Xbox pads and saved bindings work as before.
- Checks pass, the [HUMAN] items were done by the user, and the documents are updated.
