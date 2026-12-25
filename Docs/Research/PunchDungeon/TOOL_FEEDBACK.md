# What would have made this easier

Written while building the Bone City ([PLAN.md](PLAN.md), section 3). Add an entry when something costs time, not afterwards.

## Summary: the ten that would have saved the most

1. Headless map and editor tools (21, 22).
2. A scripted-play harness: run until the script says done, then report (31, 27, 19).
3. A character controller (30).
4. `--record` with sound (28).
5. Images in Vista (29).
6. Destructible damage that says why nothing broke (26).
7. Documented or centred structure placement (24).
8. Named bone axes for `BonePose` (17).
9. `--frames` in game time (19).
10. Scenery rooms in maps (23).

**The one thing that should exist first:** a headless scripted-play run that ends by itself and prints pass or fail.

## Entries

Copy this:

```
### N. Short title
- Phase / tool:
- Wanted:
- What happened: (attempts, error text, silent failure?)
- Workaround:
- Easier if: (one concrete change to a tool, option, message or document)
- Cost: small / medium / large        Kind: bug / missing / confusing / slow / undocumented / worked well
```

### 1. Structures can't be placed from a map
- Phase / tool: planning / `.omap` `structure` node
- Wanted: a destructible wall and tower in the level
- What happened: with the documented path the log says "not found in Content/Structures"; with the bare name a plain cube appears and nothing is logged
- Workaround: none; fixed in task 0.2
- Easier if: both places accept the same name, and the placeholder logs a warning
- Cost: medium        Kind: bug
- Fixed: before this plan (the structure in a map is built).

### 2. A failed scene looks like a successful run
- Phase / tool: planning / `Engine.exe --scene --shot`
- Wanted: to know whether the map compiled
- What happened: a map error printed nothing and still wrote a picture, without the level. The reason was only in `%LOCALAPPDATA%\Anvil\Logs`
- Workaround: read the log after every run
- Easier if: `--shot` printed the run's warnings and returned exit code 1 when the scene or map failed
- Cost: medium        Kind: missing
- Fixed: 1.40.0, command-line runs print errors, `RESULT PASS/FAIL/TIMEOUT` and exit 0/1/2

### 3. "do not share a wall", but they do
- Phase / tool: planning / `.omap` opening `between` two rooms
- Wanted: an opening between two rooms that touch
- What happened: the message says to make the rects meet along an edge. They did; one room's `walls` list left that side out
- Workaround: add the side to `walls`, or use `floor` and `wall` nodes
- Easier if: the message named the missing side
- Cost: small        Kind: confusing
- Fixed: 1.40.0, `--maps` and the compiler message now name the side left out, the short edge or the gap

### 4. The camera moved by itself
- Phase / tool: planning / `.omap` `spawn`
- Wanted: a marker for where the player starts
- What happened: a spawn of kind `player` moved the scene's main camera to eye height there. `Map_Authoring.md` only mentions the walking check
- Workaround: no player spawn in this map
- Easier if: the document said so, and there was a way to turn it off
- Cost: small        Kind: undocumented
- Fixed: 1.40.0, a player spawn takes `"camera": false`

### 5. A map from text, no editor needed
- Phase / tool: planning / `.omap` + `"Map"` link in the scene
- Wanted: a level without opening Anvil
- What happened: 77 objects from one JSON file, right the first time once the errors were gone
- Easier if: `Map_Authoring.md` described this route; it was found by reading `SceneSerialization.cs`
- Cost: small        Kind: worked well
- Fixed: 1.40.0, `Engine.exe --map <file> --edit/--plan/--walk`

### 6. The first city was an empty field
- Phase / tool: planning / `.omap` + `--shot`
- Wanted: streets that feel like a city from the game camera
- What happened: the plan view looked right, but the game camera sees only 20 m across, so no house was in the picture. Everything had to move inwards
- Workaround: a shot from the game camera after each change
- Easier if: the Map Editor's plan could show the game camera's view as a frame that follows the mouse
- Cost: medium        Kind: missing
- Fixed: 1.40.0, `--map <file> --plan p.png --camera-frame x,y`, and the camera button of the Map Editor

### 7. `--shot` has `--camera` and `--size`, but nothing says so
- Phase / tool: 0.2 / `Engine.exe --scene --shot`
- Wanted: to look at buildings from several places
- What happened: wrote a scratch-scene generator for it, then found `--camera ex,ey,ez,tx,ty,tz` while reading `model_look.py`
- Workaround: none needed once found
- Easier if: `Engine.exe --help` listed the command-line modes and their flags
- Cost: small        Kind: undocumented
- Fixed: 1.40.0, `Engine.exe --help`

### 8. Graphics-only map checks hide behind `--modelgen --graphics`
- Phase / tool: 0.2 / `Tests/Components`
- Wanted: to run the new map check
- What happened: `--graphics` alone runs no map scene checks and still ends green; the flag that runs them is named after the model generator
- Workaround: read `Program.cs`
- Easier if: a `--maps` flag, or the list of suites printed at the end of a run
- Cost: small        Kind: confusing
- Fixed: 1.40.0, `--maps` (with `--graphics`), and the test app lists what ran

### 9. Model Editor: pasting a whole spec into the JSON panel works
- Phase / tool: 1.2 / Model Editor (driven by UI, no MCP)
- Wanted: one gun made in the editor
- What happened: New model, open `{ }`, paste, Import as Asset. Right first time, live preview and triangle count. The script way gives consistency over 31 models and one source for the sockets; the editor gives instant feedback. For one-off hero pieces the editor wins, for families the script
- Easier if: nothing
- Cost: small        Kind: worked well

### 10. `bones` on a part is refused until the model has a rig
- Phase / tool: 1.3 / Model Editor rig preset
- Wanted: to paste a model with its bone restrictions, then apply the humanoid preset
- What happened: the paste was rejected ("parts[0].bones: the model has no rig; add bones first"). The preset has to come first, so the restrictions were stripped, pasted, and added back by script
- Easier if: unknown bone names on an unrigged model were a warning, checked once a rig exists
- Cost: medium        Kind: confusing
- Fixed: 1.40.0, a warning until the model has a rig

### 11. The humanoid preset fitted all 22 bones first time
- Phase / tool: 1.3 / Model Editor rig preset
- What happened: one click, every joint in the right place on a blocky figure
- Cost: small        Kind: worked well

### 12. No way to look at a clip at a chosen time without the editor or MCP
- Phase / tool: 1.3 / `--model --preview`, animator `Time`
- Wanted: pictures of Swing at 0.1 s and 0.2 s
- What happened: the CLI preview has no clip view, and `Time` written in a scene's animator is not applied on Play, so three shots showed frame 0 and looked like broken clips. Faked with a different `Speed` per copy and a fixed frame count
- Easier if: `--model x --preview --clip Swing@0.2` (the `models_preview` views, from the command line)
- Cost: medium        Kind: missing
- Fixed: 1.40.0, `--model x --preview p.png --view clip:Wave@0.2`

### 13. `--model` errors name part numbers, and a bevel error stops the whole model
- Phase / tool: 1.2 / `--model`
- What happened: "parts[1].bevel: must be less than half of the smallest size" for thin boxes; three models came out with 0 triangles and the exit code was the only summary
- Easier if: the message named the part, and an over-large bevel were clamped with a warning
- Cost: small        Kind: confusing
- Fixed: 1.40.0, messages name the part; a large bevel is cut with a warning

### 14. `--import` of many models at once is fast
- Phase / tool: 1.2 / `--model ... --import`
- What happened: 32 models in under a minute, one manifest write. Each run does add one blank line to `Content.mgcb`
- Cost: small        Kind: worked well

### 15. A headless run says nothing on stdout
- Phase / tool: 2.4 / `--shot --play`
- Wanted: to read what the bot script logged and whether a script threw
- What happened: exit code 0 and silence, also while a script had thrown on frame 1. Everything is in `anvil-bridge.log`, which grows across runs and starts with ~50 'imported model' lines. Needed an awk filter to get the last run
- Easier if: `--shot` echoed script logs and exceptions to stdout (or `--log <file>`), and exited non-zero when a script threw
- Cost: medium        Kind: missing
- Fixed: 1.40.0, `--shot` runs echo the log and exit 1 on an error; `--log <file>`

### 16. Script exceptions are reported well once you find the log
- Phase / tool: 2.4 / scripting
- What happened: name of the script, stack, file and line; the rest of the game kept running
- Cost: small        Kind: worked well

### 17. Which way does a `BonePose` rotation turn?
- Phase / tool: 2.2 / `BonePose`
- Wanted: arms pointing forward on top of the walk clip
- What happened: the angles from `PunchIntroScript` (rotation about X) did nothing visible on `dg_hero`: its bones are world-aligned at rest, so X only twists the arm. Rotating about Z was right
- Easier if: a doc line ("the rotation is in the bone's own rest space, applied before the clip"), or a helper that aims a bone at a world direction
- Cost: medium        Kind: undocumented
- Fixed: 1.40.0, documented; `BonePose.Aim` points a bone along a direction

### 18. `ScriptBehaviour.Physics` hides the `Engine.Physics` namespace
- Phase / tool: 2.4 / scripting
- What happened: `Physics.ScenePhysics.Current` in a script fails with "PhysicsComponent does not contain ScenePhysics"; needs `global::`. Also there is no way for a script to raycast ignoring another gameobject than its own
- Easier if: a `Raycast` overload with an ignore argument
- Cost: small        Kind: confusing
- Fixed: 1.40.0, `Raycast(..., ignore)` and a line in Script_Behaviours.md

### 19. `--frames` is not game time
- Phase / tool: 3 / `--shot --play --frames`
- Wanted: run a bot test for 120 s of game time
- What happened: the headless run uses the real frame time, renders at ~240 fps, so 7000 frames were 30 s and the test stopped mid-list with exit 0. Also means results differ between machines
- Easier if: `--play` used a fixed 1/60 step, or `--seconds N` / "run until a script calls Quit" existed
- Cost: medium        Kind: confusing
- Fixed: 1.40.0, fixed 1/60 step, `--seconds`, `--until-done`

### 20. Testing gameplay with a script that drives the player works well
- Phase / tool: 3 / scripting + `--scene` with an absolute path
- What happened: a generated scratch scene outside Content, a bot script and one command give repeatable kill counts for 19 weapons
- Cost: small        Kind: worked well

### 21. The Map Editor could not be used while the person was at the PC
- Phase / tool: 4.1 / Map Editor, `run-obsidian` driver
- Wanted: to build the city with the editor's tools
- What happened: the driver clicks the real desktop and screenshots it; the first shot caught the user's browser, not Anvil. The `maps_*` MCP tools need the person to enable them first. The map was written by hand instead, so the editor tool got **no test**
- Easier if: a way to drive the editor or the map tools headless (`Engine.exe --mcp` without a window, or the driver refusing to shoot when its window is not in front)
- Cost: large        Kind: missing
- Fixed: 1.40.0, `--map` needs no window; `driver.ps1 shot` no longer takes the focus and clicks are refused unless the window is in front. Driving the editor UI itself still needs the screen

### 22. `maps_check` only exists inside the editor
- Phase / tool: 4.1 / maps
- What happened: added `--map <file>` to the component test app (9 lines). It found 12 unreachable rooms at once, with clear messages
- Easier if: `Engine.exe --map-check <file>` and `--map-plan <png>`
- Cost: medium        Kind: missing
- Fixed: 1.40.0, `Engine.exe --map <file>`

### 23. Scenery houses are "unreachable rooms"
- Phase / tool: 4.1 / map rooms
- What happened: closed houses meant only to be looked at are errors; they had to become plain blocks with the roof model on top
- Easier if: `"scenery": true` on a room, or a `house` node with a pitched roof
- Cost: small        Kind: missing
- Fixed: 1.40.0, `"scenery": true` on a room

### 24. Where a `structure` node sits is not written down
- Phase / tool: 4.1, 4.3 / structure nodes
- What happened: `at` is the structure's min corner (and turns with `rotate`); everything else in a map is placed by its centre. The tower stood 5 m off and the bank wall covered half its opening; found by a top view
- Easier if: the doc said so, or structures were placed by their centre like props
- Cost: medium        Kind: undocumented
- Fixed: 1.40.0, `"anchor": "centre"` on a structure node; the default is documented in Map_Authoring.md

### 25. Map materials cannot glow
- Phase / tool: 4.1 / map materials
- What happened: lit windows needed a `material` component on each cube; map materials take only color, roughness, metallic, mat
- Cost: small        Kind: missing
- Fixed: 1.40.0, `"emissive"` on a map material

### 26. How much damage breaks a structure is trial and error
- Phase / tool: 4.3 / `DestructibleComponent.Damage`
- What happened: rifle fire at power 5, radius 0.15 removed nothing from concrete and said nothing; `Damage` returns 0 both for "too weak" and "missed". A swing that rays through its own hole stops widening it (used `DamageAll` in a volume). `Integrity` is load/strength, not health left
- Easier if: the Destructible docs gave block toughness next to a worked power/radius table
- Cost: medium        Kind: undocumented
- Fixed: 1.40.0, `TryDamage` says `TooWeak` and the power needed; power table in Destructible_Structures.md

### 27. A bot plus `--shot` tests a whole level
- Phase / tool: 4 / scripting, `--play`
- What happened: the first full run went from the first street to the boss chest with no errors, 105 s of play per command
- Cost: small        Kind: worked well

### 28. The engine cannot record video
- Phase / tool: 5, demo clips
- What happened: added `--record` (raw frames) and used an ffmpeg from a Python package; no sound
- Easier if: `--record out.mp4` with audio
- Cost: medium        Kind: missing
- Fixed: 1.40.0, `--record out.mp4` with sound (needs ffmpeg)

### 29. Vista could not show an image
- Phase / tool: 5.2 / Vista
- Wanted: weapon icons in the inventory
- What happened: no `<img>` or `background-image` for files; added `<pixel-image>`
- Cost: medium        Kind: missing
- Fixed: 1.40.0, `<image>` in Vista; `<pixel-image>` is documented

### 30. Physics pushes a squeezed capsule into the sky, and thin meshes let it through
- Phase / tool: 5.3 / physics
- What happened: the boss's charge threw the player out of the city; a closed gate did not hold a pushed player
- Easier if: a character controller that does not take upward speed from contacts, and continuous collision for scripts' moves
- Cost: large        Kind: bug
- Partly fixed: 1.40.0, the Character Controller component stops the launch over a low edge. Passing through a thin mesh could not be reproduced, so nothing was changed for it

### 31. A run that has finished keeps its window open
- Phase / tool: 5 / `--shot`
- What happened: the person watching saw a dead player and thought it had hung; scripts had to call `GameFlow.Quit`
- Easier if: a script call that ends a capture run and writes the shot then
- Cost: small        Kind: missing
- Fixed: 1.40.0, `GameFlow.EndRun(passed, message)` with `--until-done`

### 32. A scene cannot be written by hand from the documents
- Phase / tool: making the small end-to-end scene (Tool fixes 6.1)
- Wanted: a player, a figure and a map in a new scene, without Anvil
- What happened: maps, models and runs have documented text forms, the scene file and its component records have none. The scene was written with the helper functions of `generate_punch_dungeon_scene.py`
- Workaround: import those helpers, or copy an existing `.obsc` and edit it
- Easier if: the minimum `.obsc` and the component record format were documented, or `--map x.omap --new-scene y.obsc` made one
- Cost: medium        Kind: missing
- Not fixed: found at the end of this work; a scene format document or a `--new-scene` option is a job of its own
