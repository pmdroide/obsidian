# Tool Fixes: Implementation Plan

> **How to use this document.** Written for an implementing agent (Sonnet). It turns the 31 entries of [`TOOL_FEEDBACK.md`](../PunchDungeon/TOOL_FEEDBACK.md) into work. Do the phases in order; a task is done when its **Verify** passes. Tick it in [`PROGRESS.md`](PROGRESS.md). **[HUMAN]** = a person has to do or judge it. Line numbers are from 2026-12-25 (after commit 237a361, with the dungeon work uncommitted). If a fact here is wrong, note it in `PROGRESS.md`, make the smallest change that fixes it, and carry on.

## 1. Goal

Someone who makes the next game with this engine, by hand or as an agent, can **run a scene from the command line and be told whether it worked**: it ends by itself, prints what happened, and returns pass or fail. That is what the feedback says should exist first. The other fixes follow in order of time saved.

## 2. Every entry, checked against the code

The causes were read in the code on 2026-12-25; nothing was run. **Bold** marks where the cause differs from what the log says.

| # | Entry | State now | Task |
|---|---|---|---|
| 1 | Structures from a map | Fixed, with a check | none |
| 2, 15 | A headless run says nothing | Open. `EditorBridge.Log` only writes the log file | 1.2 |
| 3 | "do not share a wall" | Open. `MapCompiler.Walls.cs:131` | 3.2 |
| 4 | A player spawn moves the camera | Open. `MapScene.cs:330` | 3.3 |
| 5 | A map without the editor | Works. In `Engine_Wiring.md`, missing in `Map_Authoring.md` | 0.1 |
| 6 | No game camera view in the plan | Open | 3.6 |
| 7 | Unknown flags | Open. The flags only stand in a comment of `LookDevCapture.cs` | 1.1 |
| 8 | Map checks behind `--modelgen` | Open. An unknown flag runs the full suite without a word | 0.2 |
| 9, 11, 14, 16, 20, 27 | Worked well | Keep. The blank line in `Content.mgcb` (14) | 0.3 |
| 10 | `bones` refused without a rig | Open. `ModelSpecParser.cs:135` | 5.1 |
| 12 | No picture of a clip | **The renderer can already do it** (`clip:Swing@0.2` in `CapturePng`); `ModelCommand` only ever asks for `sheet`. **`Time` in a scene is ignored because it is `[JsonIgnore]`** (`AnimatorComponent.cs:71`) | 5.2 |
| 13 | Part numbers, bevel stops the model | Open. `ModelSpecParser.cs:408`. The part name is already in `SpecIssue.Id`, just not printed | 5.1 |
| 17 | Which way `BonePose` turns | Open. `ApplyTo`: `local = R * local`, so R is in the bone's own space | 5.3 |
| 18 | `Physics` hides the namespace; ray ignore | Open. `ScenePhysics.Raycast` already takes `ignore`; `ScriptBehaviour` always passes its own gameobject | 5.4 |
| 19 | `--frames` is not game time | Open. **`--bench` already runs on a fixed 1/60 step** (`Engine.cs:41`, `:234`); captures don't use it | 1.3 |
| 21 | The Map Editor could not be used | Open. Two causes: the driver takes pictures of the **screen**, and map tools need Anvil | 1.6, 3.1 |
| 22 | `maps_check` only in the editor | Half: `--map` in the test app. It has no assets, so sizes are not real | 3.1 |
| 23 | Scenery houses are errors | Open. `MapCheck.cs` | 3.4, 3.7 |
| 24 | Where a structure sits | Open. `at` is its min corner (`MapScene.Bounds` starts at zero) | 3.3 |
| 25 | Map materials cannot glow | Open. `ModelSpecParser.ReadMaterial` | 3.5 |
| 26 | Damage by trial and error | Open. **It is arithmetic**: see 4.2 | 4.2 |
| 28 | No video | Half: `--record` writes raw frames without sound | 2.1, 2.2 |
| 29 | No images in Vista | Half: `<pixel-image>` exists, only in `Engine_Wiring.md` | 5.5 |
| 30 | Squeezed capsule; closed gate | Open, worked around in the game. **Cause not proven**: see 4.1 | 4.1 |
| 31 | A finished run stays open | Open | 1.4 |

## 3. Rules

- **Nothing saved may change.** Existing `.omap`, `.omodel`, `.obsc` and scripts load and behave as before. New fields have defaults that mean "as today". Never rename saved names.
- **The game's own runs don't change.** Fixed steps, printing and exit codes apply only to command-line runs (`LookDevCapture.Active`, `ModelCommand.Active`), not to the standalone game or Anvil.
- **Don't undo the dungeon work.** The working tree has a lot of uncommitted work by the previous session. Never `git checkout`, `git stash` or `git clean` here. Commit only when the user asks.
- One engine instance at a time (`ISSUES.md`: two can crash on `.sdft` files). Close Anvil before `--import`. If the user has Anvil open, ask; don't close it.
- Checks: add one where a mistake could break the engine or saved files; the tasks say which. Not for texts and documents.
- PowerShell doesn't wait for a windowed program. Use Bash, or `Engine.exe ... | Out-Host`.
- **Keep the feedback going.** New friction goes at the end of `TOOL_FEEDBACK.md`, from number 32, before the summary. Mark finished entries with `- Fixed: <version>, <what to use>`; don't delete them.
- At the end of each phase, tell the user in at most five lines what they can do now that they couldn't before, with the command.

---

## Phase 0: Quick fixes

### 0.1 Documents
- `ISSUES.md` lists the open problems this plan fixes (walls, silent `--shot`, character physics, driver). Remove each with its task.
- `Docs/Agent/Map_Authoring.md`: how to use a map without the editor (`"Map": {"Path": "Maps/x.omap", "Hash": ""}` in the `.obsc`). `maps_get_schema` serves this file by its headings (`tools`, `examples`, `nodes`, `rules`, ...), so put it under an existing heading or check that the topic list follows.
- `TOOL_FEEDBACK.md`: two headings are called "Summary". Remove the empty one at the top and move the filled one there.

### 0.2 Test app flags (`Tests/Components/Program.cs`)
- `--maps` runs `MapChecks.Run()`, and with `--graphics` the graphics part of the map checks. `MaterialGraphicsChecks.Run(modelGenOnly: true)` calls that part today; give it its own switch.
- An unknown `--flag` prints the known ones and returns 1. Today it starts the full suite.
- Print the suite names at the end of a run: `Ran: maps, maps graphics`.

**Verify:** `--maps`, `--maps --graphics` and `--mapz`; the last one fails and names `--maps`.

### 0.3 Blank lines in `Content.mgcb`
Import the same model twice with `--model x --import` and compare the file. Find which writer adds the line (`AssetImporter.AppendMgcbEntries` writes one before each entry; `ContentManifest` is the other writer). An import that adds nothing must leave the file byte for byte the same.

**Verify:** the second import gives no difference. Don't clean up old blank lines: the file already has a large uncommitted change.

---

## Phase 1: A run that reports back

New file `Engine/Logic/CommandLine.cs` for help, printing and the result. `LookDevCapture` stays the owner of captures.

### 1.1 `--help`
- One table of modes and flags with a line each: `--scene`, `--shot`, `--record`, `--bench`, `--model`, `--map` (3.1), `--net-test` and all their options. `--help` prints it and exits before a window opens.
- A flag that isn't in the table prints `unknown option --fames (did you mean --frames?)` and exits with 1. `SpecReader.DidYouMean` exists.
- The engine is a `WinExe`. Printing works when the output is redirected, as `--model` shows. For an ordinary console call `AttachConsole(ATTACH_PARENT_PROCESS)`, only if the output is not redirected.

### 1.2 Print what happened
In a command-line run:
- Echo log lines to stdout **from the moment the scene starts loading**, so the ~70 "re-registered imported model" lines stay out. `--quiet` turns it off; `--log <file>` writes this run's lines to a file.
- Count **errors**: a script that threw (`ScriptBehaviourComponent.Fail`), a map that failed to compile (search for the text `changed since the scene was saved` to find where a scene's map is loaded), a missing model or prefab, a structure that can't be built (`DestructibleComponent.Error`).
- Finish with one line and an exit code:

| Exit | Meaning | Last line |
|---|---|---|
| 0 | Passed, or a plain shot without errors | `RESULT PASS cleared 4 rooms (98.2 s)` |
| 1 | A script said fail, or there were errors | `RESULT FAIL 2 errors, first: Script 'dungeon-room' Update failed: ...` |
| 2 | Time ran out | `RESULT TIMEOUT after 300 s` |

`--allow-errors` keeps 0 when only errors were counted. Pictures are still written on failure: they help to find the cause.

### 1.3 Game time instead of frames
- `--play` runs use the fixed 1/60 step `--bench` already has: generalise `_benchTime` and its three uses in `Engine.cs`. Turn vertical sync and the frame limit off as `--bench` does, so a run goes as fast as the computer allows.
- `--seconds N` = N seconds of game time (60 frames each). `--frames` keeps working.
- `--realtime` gives the old behaviour. `--net-test` and `--record` with `--realtime` need it; network runs switch to it by themselves, because two computers have to agree on time.
- `--seed N` seeds `ScriptRandom` (default 1 in these runs).
- Say in the documents that runs are **repeatable in time step, not identical**: structure analysis runs on worker threads.

### 1.4 A script ends the run
`GameFlow.EndRun(bool passed, string message)`: in a command-line run it takes the shot or finishes the recording, prints the result line and quits with the exit code. Elsewhere it only logs. `GameFlow.Quit()` during such a run also writes the shot.
- `--until-done [--timeout 300]`: ignore the frame count and wait for `EndRun`. The timeout is in game seconds. Add a limit in real time too (four times that), for a scene that hangs.
- `DungeonBotScript.Finish` calls it. `QuitWhenDone` stays as a field, since scenes save it.

### 1.5 Document it
`Docs/markdown/Command_Line.md`: all modes, exit codes, and a complete example of a bot script with the command that runs it. Link it from `Repo_Map.md`, `Recipes.md`, `Punch_Dungeon.md` and the `run-obsidian` skill. Search the documents for `--frames` with `--play` and correct what changed (`Steam_Multiplayer.md:173`, `Character_From_Reference.md:184`, `Tools/Scripts/model_look.py:107`).

### 1.6 The editor driver (`.claude/skills/run-obsidian/driver.ps1`)
- `shot` copies the screen (`CopyFromScreen`), so it can catch another program's window, which happened and is a privacy problem. Use `PrintWindow` with `PW_RENDERFULLCONTENT` (2). If the embedded engine view comes out black, fall back to the screen, but **only when Anvil is the foreground window**; otherwise stop with an error.
- Clicks and keys: check `GetForegroundWindow` right before each and refuse when it isn't ours.

**Verify (phase):**
1. A scratch scene whose script throws on frame 1: the error is on stdout, exit 1.
2. A scratch scene with a broken map: the compiler's message is on stdout, exit 1.
3. The dungeon bot with `--until-done`: `RESULT PASS`, exit 0, and a shot. Twice, with the same seed: the same order of rooms.
4. `--timeout 5`: exit 2.
5. `--bench` on one scene gives numbers like before.
6. `driver.ps1 shot` with another window in front shows Anvil or refuses.

Check 3 is a slow one. Run it in the background while you write 1.5, and put the scenes of 1, 2 and 4 in one script that runs them one after another.

---

## Phase 2: Video with sound

### 2.1 Steady video
`--record` samples real time today, so slow frames repeat. With the fixed step, write every second frame: 30 a second of game time whatever the speed of the computer. `--record-from` and `--record-seconds` count game time. `--realtime` keeps the old way.

### 2.2 `.mp4` and sound
- `--record out.mp4` pipes the frames into ffmpeg. Look for it in `OBSIDIAN_FFMPEG`, then on `PATH`. It is **not installed on this computer** and must not be downloaded without asking the user. Without it, write the raw file and print the exact ffmpeg command.
- Sound: FMOD's `WAVWRITER_NRT` output writes a `.wav` and mixes only when updated, which fits a fixed step. `AudioManager` already chooses an output before init (`setOutput`, `:138`). One update mixes one buffer (often 1024 samples), so per game frame update until `time * sample rate` samples are mixed. Then join `.wav` and video.
- **Time limit: half a day.** If sound drifts by more than 0.1 s over 30 s, leave video without sound in, write down what you found, and go on.

**Verify:** 20 s of the market fight; the length is right to 0.1 s, and a gunshot is heard on the frame of its muzzle flash. **[HUMAN]** listens once. If ffmpeg is missing, ask the user first.

---

## Phase 3: Maps

### 3.1 Map tools without the editor
`Engine.exe --map <file>`, in the way of `ModelCommand` (new `Engine/Logic/MapCommand.cs`). It runs in the engine so that `MapScene.Sources(assets)` gives the real sizes of models and structures.

| Option | Does | Uses |
|---|---|---|
| (none) | Compile errors, warnings and playability issues; exit 1 on an error | `MapCompiler`, `MapCheck.Run` |
| `--plan out.png [--level 0] [--rect x0,y0,x1,y1] [--size 1024]` | The labelled plan | `PlanPicture.Draw` |
| `--walk a b` | Can a player walk from node a to node b, and how far | `MapCheck.Walk` |
| `--edit ops.json [--dry-run]` | Applies the operations of `maps_edit` and saves | `SpecDocument.Apply` with `MapSpecAdapter` |

- `--edit` saves only when the result compiles, and never when the file has changed since it was read.
- The helpers that find a node's place live in Anvil's `MapTools.cs` (`Places`, `Points`). Move them to `Engine/Maps` and let both use them, instead of copying them.
- Then remove `--map` from the test app.
- **Not** a headless MCP server: MCP in Anvil is switched on by a person on purpose, and this must not be a way around it. The command line gives an agent the same map functions.

### 3.2 The wall message (`MapCompiler.Walls.cs:131`)
Three cases, three messages. The rects touch but a `walls` list leaves the side out: `'hall' has no east wall there: its "walls" list leaves it out. Add "east", or drop the opening: there is nothing to cut.` They touch by 0.3 m or less: say so. They don't touch: today's text plus the gap in metres.

**Check** in `MapChecks.cs`: one map for each.

### 3.3 Structures and spawns
- `structure` gets `"anchor": "corner" | "centre"`. Default `corner`, so old maps stay as they are. With `centre`, `at` is the middle of the footprint and `rotate` turns around it. New structures from the Map Editor get `centre`.
- `spawn` gets `"camera": false`, which leaves the scene's camera alone. Default true for kind `player`, as today.
- Write both in `Map_Authoring.md`, with what `corner` means when turned.

**Check:** a structure at `centre`, turned 0 and 90 degrees, has its bounds around `at`; `corner` gives the numbers it gives today.

### 3.4 Scenery rooms
`"scenery": true` on a `room`: nobody has to reach it. `MapCheck` skips "cannot get into this room", "no door" and "no light" for it.

### 3.5 Glowing map materials
Map materials get `"emissive"` (0 to 8, default 0). `ReadMaterial` takes extra field names, so only the map parser has to pass it. Set it in `GeneratedModelFactory.CreateMaterial`; with a `mat`, the `.mat` file wins. Add it to `MapScene.Describe`, or a changed value won't show, because the model's key is made from that text. Read how `MaterialEffect` uses `EmissiveStrength` first: the line that sets the Emissive type is commented out (`MaterialEffect.cs:185`).

**Verify:** two blocks side by side at night, 0 and 3; one glows.

### 3.6 The Map Editor
- The inspector shows the new fields: anchor, camera, scenery, emissive.
- **Game camera frame** (entry 6): a toggle icon button with a hover name that draws what the scene's main camera would see of the ground, as an outline that follows the mouse over the plan. Take height, tilt and field of view from the scene's `MainCamera`, and cross its four corner rays with the level's height. Also as `--plan ... --camera-frame x,y`.

### 3.7 Pitched roofs (first thing to drop)
`"roof": "gable"` and `"roofHeight"` on a `room` with a `rect`: two slopes along the long side and two end triangles, over the ceiling, 0.3 m overhang. Rooms with an `outline` give an error that says so. One mesh, closed (no open edges), static physics.

**Verify (phase):** `--maps` passes, with a check that every template and `BoneCity.omap` build the same objects as before the phase (save the list of keys, positions and bounds first). `--map BoneCity.omap --plan` shows the whole city.
**[HUMAN]** The Map Editor itself is **still untested by the dungeon job**. Ask the user to switch on MCP in Anvil (Window > MCP: Enable, Read-only off, Apply). Then build one small house with `maps_*` tools: rooms, doors, window, roof, structure, check, save, reload. Log the friction from number 32. If they would rather not, record it as not done.

---

## Phase 4: Physics

### 4.1 Character controller
**Find the cause first.** The game hides two problems: `DungeonPlayerScript.CheckLaunched` (`:305`) and the invisible "Gate Block" slabs (`generate_punch_dungeon_scene.py:153`). What is known:
- The physics step is one step of up to 1/20 s. A dash is 18 m/s: 0.3 m a step at 60 fps, 0.9 m at 20 fps.
- `dg_gate` is a static **triangle mesh**. As far as known, BEPU's triangles are one-sided, so a capsule that gets past the front is not pushed back. The gate is also moved by setting its position, which can put it on top of the player.
- Separating overlapping bodies is limited to 2 m/s (`MaximumRecoveryVelocity`), so the upward speed probably comes from a fast body wedging under the capsule, not from the overlap.

Reproduce in `CollisionChecks.cs`, without graphics, before changing anything:
1. A capsule at 18 m/s against a closed mesh wall 0.05 m thick, at 1/60 and at 1/20.
2. A capsule between a wall and a 200 kg body at 8 m/s: record the greatest rise.
3. A static mesh moved onto a capsule.

Write the numbers in `PROGRESS.md`. If a case doesn't fail, don't fix it.

**Then** a component `Character Controller` (`character-controller`) next to a Dynamic capsule with Freeze Rotation:

| Field | Default | Does |
|---|---|---|
| `MaxContactRise` | 1 m/s | Upward speed that came from contacts in this step is cut to this. Speed set before the step (jump, launch pad, explosion) stays |
| `SweepFast` | true | When a step would move the body by more than half its radius, sweep the capsule first and shorten the step's velocity to the first solid hit |
| `GroundProbe` | 0.15 m | Length of the ground test |
| `IsGrounded`, `GroundNormal` | read-only | For scripts, instead of five rays in each player script |

The work belongs in `ScenePhysics.Update`, around `_physics.Step`: remember velocities before, correct after. Walking up slopes must still work: the rise that follows from the slope under the feet is allowed. No steps, crouching or moving platforms now. Follow `Docs/Agent/Adding_Components.md` for registry, inspector and view model.

Put it on the dungeon player and boss, and remove `CheckLaunched` and the gate slabs **only if the bot still passes without them**. Leave the players of `PunchTest` and the other scenes alone.

**Verify:** the three cases pass; also a slope of 30 degrees, a launch pad and a jump. The dungeon bot passes with three seeds.

### 4.2 Destruction that explains itself
Why the rifle did nothing (entry 26): in `DamageGrid` the power falls with distance, `power * (1 - d²/r²)`, times noise of 0.85 to 1.15. With 0.2 m voxels a hit on a face is at least 0.1 m from the nearest voxel's centre. Radius 0.15 and power 5 leave at most 5 x 0.56 x 1.15 = 3.2; concrete needs 4. It can never break. With radius 0.3 the same shot gives about 4.4.

- `DestructibleComponent.TryDamage(point, radius, power, direction)` returns a small struct: `Removed`, `Result` (`Broke`, `TooWeak`, `Missed`, `Unbreakable`, `NotReady`), `Block`, `PowerNeeded` (the least that would have broken one voxel at this place and radius). `Damage` calls it and still returns the count.
- In a command-line run, log `TooWeak` once per structure: `wall: power 5, radius 0.15 is too weak for Concrete here; it needs 8.4`.
- `Health`: voxels left divided by voxels at the start, 0 to 1. `Integrity` stays, and its comment says it is a load, not health.
- `Destructible_Structures.md`: toughness per block (table in `StructureMaterials.cs`), power needed for radius 0.15, 0.3, 0.6 and 1 at 0.2 m voxels **calculated by a check, not by hand**, and the advice to use a radius of at least 1.5 voxels. Also that a swing which casts a ray goes through its own hole; use `DamageAll` around the point of contact.

**Check** in `DestructionChecks.cs`: the rifle case gives `TooWeak`, and a second hit with the reported power breaks a voxel.

---

## Phase 5: Models, animation, scripts, UI

### 5.1 Friendlier model errors
- Print the part's name: `part 'barrel' (parts[1].bevel): ...`. The name is in `SpecIssue.Id`. Change how it is printed (`ToString`), not the fields; the Model Editor uses `Path` to find the field.
- A bevel that is too large becomes a **warning** and is cut to 0.49 of the smallest side.
- `bones` and `skin` on a model without a rig become a warning, and are ignored until there is one. Unknown names on a rigged model stay an error. The Model Editor keeps the fields when the humanoid preset is applied.

**Check:** a model with both problems builds, with two warnings that name the part.

### 5.2 Look at a clip
- `--model x --preview out.png --view clip:Swing@0.2` (repeatable; also `rig`, `bend`, `texture`, `front`, ...). `CapturePng` returns null for an unknown view or clip: print the names that exist and exit with 1. Without `@`, a clip gives six moments in one picture.
- Animator: a saved field `StartTime` (seconds, default 0) used when the start action begins. `Select` and `Rewind` both set the time to 0, so handle both. Show it in the inspector.

### 5.3 Aim a bone
- `BonePose.Aim(owner, bone, Vector3 worldDirection, float weight = 1)`: turns a bone so that the line to its child points in a world direction. The current model matrix of the bone is `R_old * U`; take `R_old` out, bring the direction into `U`'s space, and set the shortest turn from the child's direction to it. For a bone without a child, use its parent's line. The matrices are from the last evaluated frame, so there is one frame of delay; say so.
- First read `IkComponent` (Reach, LookAt). If Reach already does this for an arm, document that instead and only add what is missing.
- `Skeletal_Animation.md` and `Script_Behaviours.md`: a `BonePose` turn is in the bone's **own** space, before the clip. On a rig whose bones are aligned to the world at rest, an arm runs along X, so turning around X only twists it.

**Check** in `BoneChecks.cs`: after `Aim`, the child lies in the given direction within 1 degree, on `figure` and on an imported rig, with the gameobject turned.

### 5.4 Rays
- `Raycast(origin, direction, distance, out hit, BasicEntity ignore, bool includeTriggers = false)`, and the same for `RaycastBodyParts`.
- `Script_Behaviours.md`: `Physics` in a script is this gameobject's component. For the scene use `ScenePhysics.Current` with `using Engine.Physics;`.

### 5.5 Images in Vista
- Document `<pixel-image>` in `UI_Components.md`.
- `<image src="..." fit="contain|cover|fill">` for ordinary pictures: smooth filtering, the same loading and cache as `PixelImage`. Keep `PixelImage` as it is. Check that AngleSharp keeps an element called `image`; HTML parsers turn it into `img`. If so, register `img` and mind that it has no closing tag.

**Verify (phase):** the component checks for models, rigs, bones and Vista pass. One picture each: a clip at 0.2 s, an aimed arm, both image elements.

---

## Phase 6: Prove it and finish

### 6.1 The same job again
Build something small from nothing, using only the new tools: a scratch scene outside `Content` with a hand-written map (two rooms, a scenery house with a glowing window, a centred structure), a player with the Character Controller, and a 60-line bot script that walks through a door, breaks the structure and calls `EndRun`. Scripts are compiled in, so remove this one again afterwards.

Count the attempts and compare with the entries. **Nothing about it may need the log file or engine source.** What still does is a new entry.

### 6.2 Everything still works
- The full component checks, without and with `--graphics`.
- Shots of `PunchTest`, `PunchDemolition`, `LookDev` and `UIShowcase` against `Docs/Research/PunchDungeon/baseline/` or the version before. The fixed step moves moving things a little; judge by eye.
- The dungeon bot, three seeds.
- **[HUMAN]** The user plays the dungeon once with real input. That is still open from the last job.

### 6.3 Documents
`CHANGELOG.md`, `Engine_Wiring.md`, `Repo_Map.md`, `Recipes.md`, `README.md` version (Obsidian minor, Editor minor for 3.6 and the inspectors), `ISSUES.md`, and the `Fixed:` lines in `TOOL_FEEDBACK.md`.

---

## Done when

- [ ] A scene run from the command line ends by itself, prints pass or fail, and returns the right exit code
- [ ] A map can be checked, drawn and edited without Anvil
- [ ] Each of the 31 entries is fixed, worked well, or has a written reason why not
- [ ] Old maps, models and scenes load and look the same
- [ ] The small scene of 6.1 was made without the log file and without reading engine source
- [ ] The Map Editor was used through its tools, or the user chose not to

## If time runs short, drop in this order

3.7 pitched roofs; sound in 2.2; `<image>` in 5.5; the camera frame in 3.6; 5.3 `Aim` (keep the documentation). **Never drop** phase 1, 3.1 or the reproduction in 4.1.
