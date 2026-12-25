# Changelog

## Added: scene loading bar in Anvil (2026-12-25)

- Opening a scene in Anvil now shows a loading bar with the scene name and percentage along the bottom of the window.
- The scene loads over several frames instead of all in one, so the window keeps answering while it loads. Actions taken during the load (such as Play) run after it.
- Version: Obsidian 1.45.0, Editor 1.33.0.

- Claude

## Added: editing points on the model in the Model Editor (2026-12-25)

- **Points** (dots button in the toolbar, or **V**): the selected part's points show on the model. Drag one to move it, click a line to add one, **Delete** removes the chosen one. Works on lathe profiles, extrude outlines and holes, sweep paths and cross sections, and mesh vertices. One drag is one undo, formulas in unmoved numbers are kept, and the 2D panel stays in step.
- **Convert to mesh** (in the properties of a box, cylinder, sphere or other drawn shape): the part becomes a mesh with the same geometry, with a dot on every corner. Sizes and formulas are baked into the corners and paint layers are removed; one undo brings the shape back.
- Version: Obsidian 1.44.0, Editor 1.32.0.

- Claude

## Added: reference pictures in the Model Editor, UI button on script components (2026-12-25)

- **Reference picture** (picture button in the Model Editor's toolbar): a PNG or JPG stands behind the model to model against, one each for the front, side and top views, with height, position and opacity. It is remembered per model; the picture file is not copied, and it is left out of the pictures assistants capture.
- A Script component shows a button for each Vista document its script opens; it opens the UI Editor on it.
- Fixed: the Model Editor's picture now redraws when there is no model to show.
- Version: Obsidian 1.43.0, Editor 1.31.0.

- Claude

## Added: UI Editor, first two phases (2026-12-25)

Phases 1 and 2 of `Docs/Research/UIEditor/PLAN.md`.

- New **UI Editor** tab (Window > UI Editor, or double-click a `.xml`/`.css` under `Content/UI`): the engine draws the document, and you click, drag, resize, align and snap elements, edit position, size, anchor, text, id and classes, and rearrange the tree. New documents start from Empty, HUD or Menu.
- The XML and CSS stay yours: an edit changes only the characters it has to (comments, indentation and line endings stay), keeps your units and anchors, and says when a rule changes several elements. Undo, redo, save, and a question before closing with unsaved work.
- Vista: load from text, a preview size and time, picking, and `RuntimeSize`/`PaintOrder` on elements. `Vista/Editing/` holds the source scanner, document, edits, cascade reader and move-to-CSS logic.
- Assets: right-click > **Open in text editor** (double-clicking a UI file now opens the UI Editor).
- Checks: `dotnet run --project Tests/Components/Components.csproj -- --ui --graphics`.
- Not tried with a real mouse in Anvil yet. Not built yet: the rest of the plan (full style inspector, components and templates, motion, MCP tools).

## Changed: MCP button in the viewport toolbar (2026-12-25)

- MCP has its own toolbar button beside Environment and Pipeline.
- The Selection, Post FX and Lighting pills above the Inspector are gone (Post FX and Lighting are in the Window menu); a material's header has a button back to the selection.
- Version: Obsidian 1.42.0, Editor 1.30.0.

- Claude

## Fixed: PlayStation and other non-Xbox controllers are detected (2026-12-25)

Phase 1 of `Docs/Research/Controllers/PLAN.md`.

- Controllers are read with SDL2 instead of XInput, so a DualSense, DualShock 4, Switch Pro or generic pad works in games, in Play in Anvil, in Window > Input and in Input Actions' Listen. XInput remains the fallback when `SDL2.dll` can't load.
- One reader for all of them (`GamePadService`): a pad keeps its player slot, dead zones and triggers behave as before, saved bindings are unchanged.
- In Anvil, a controller no longer drives the game while another program is in front.
- New dependency: MonoGame.Library.SDL 2.32.10.2 (SDL2, zlib licence).
- Not tried yet: button presses on a real pad, Bluetooth, unplugging, the Vulkan and DirectX 12 builds. SDL takes about 0.15 s to start.
- Version: Obsidian 1.41.0, Editor 1.29.1.

- Claude

## Changed: the tool fixes - runs, video, maps, physics, models and UI (2026-12-25)

Carries out `Docs/Research/ToolFixes/PLAN.md`.

- Command line: `--help`, unknown options refused, errors printed, `RESULT PASS/FAIL/TIMEOUT` with exit 0/1/2, fixed 1/60 step with `--play`, `--seconds`, `--seed`, `--until-done` with `GameFlow.EndRun` (`Docs/markdown/Command_Line.md`). `--record out.mp4` records steady 30 fps video with the game's sound (needs ffmpeg).
- Maps: `Engine.exe --map` checks, draws, walk-tests and edits a `.omap`. New fields: structure `anchor`, spawn `camera`, room `scenery`, `roof: "gable"`, material `emissive`. Clearer "do not share a wall" messages. Map Editor: camera-frame toggle; placed structures are centred.
- Physics: `Character Controller` component (a dash over a low edge no longer launches the body; `IsGrounded`, `GroundNormal`), on the Punch Dungeon player in place of its speed cap. `DestructibleComponent.TryDamage` and `Health`.
- Models and animation: errors name the part; a large bevel and unrigged `bones`/`skin` are warnings; `--view` for previews; Animator `StartTime`; `BonePose.Aim`; script `Raycast` with `ignore`.
- UI: `<image src fit="contain|cover|fill">` in Vista.
- Tests and tools: `--maps`, unknown test flags refused; `driver.ps1 shot` without taking the focus; re-importing a model leaves `Content.mgcb` as it was.
- Nothing saved changed: old maps build the same objects, new fields default to the old behaviour.
- Version: Obsidian 1.40.0, Editor 1.29.0.

- Claude

## Changed: website layout, fonts and colours (2026-12-25)

- Welcome page: a large headline with linked words, then a Punch Dungeon recording that widens to the window's edges while scrolling (pause button; no autoplay with reduced motion). Below it the editor picture, the MCP setup and the guides in pastel blocks, a list of more guides, and a larger footer.
- Colours: pastel light theme (now the default) and a matching dark one, also in the docs reader.
- Fonts: Aster Serif for headings and Aster Sans for the rest, bundled with their licences; replaces Inter.
- Engine and editor versions are unchanged.

- Claude

## Added: plan for the tool fixes (2026-12-25)

- `Docs/Research/ToolFixes/PLAN.md`: turns the 31 entries of the Punch Dungeon `TOOL_FEEDBACK.md` into work, with the cause of each checked in the code. Nothing is built yet.
- `ISSUES.md`: removed the map `structure` problem, which is fixed; added the character physics and editor driver problems.
- Version: Obsidian 1.39.1.

- Claude

## Added: Punch Dungeon, a playable dungeon scene (2026-12-25)

- `Scenes/PunchDungeon.obsc`: a top-down city level (`BoneCity.omap`) with four fights, chests, 12 guns, 7 melee weapons, 15 attachments, rarity, a boss, a HUD and an inventory with pixel-art icons. See `Docs/markdown/Punch_Dungeon.md`.
- Engine: `--record` writes a scene's frames for videos. Vista: a `<pixel-image>` element draws pixel art.
- Fixed: a map's `structure` node gave the Destructible the file path instead of the structure's name.
- `PunchEnemyScript` gained armour, thrown-bone attacks and unstaggerable enemies; `PunchTest` is unchanged by default.
- Demo clips without sound: `Docs/Research/PunchDungeon/videos/`.
- Not done: nobody has played it by hand yet.
- Version: Obsidian 1.39.0.

- Claude

## Added: plan for a dungeon game scene (2026-12-25)

- `Docs/Research/PunchDungeon/PLAN.md`: a Minecraft Dungeons style level that joins the mechanics of `PunchTest` and `PunchDemolition` and adds chests, rarity, 12 guns, 6 melee weapons and 15 attachments. Not built yet. The level is a small city, to be built in the Map Editor; a blockout (`BoneCity.omap`) was compiled and looked at.
- `TOOL_FEEDBACK.md` beside it: the implementer writes down what would make the engine's tools easier. It starts with six entries.
- `ISSUES.md`: three map problems found on the way.
- Versions: Obsidian 1.38.4.

- Claude

## Changed: first fixes for DirectX 12 (2026-12-24)

Phase 5 of `Docs/Research/MonoGameUpgrade/PLAN.md`, not finished. DirectX 11 shaders are unchanged.

- DirectX 12 now builds and draws: samplers for `Load`-only textures, missing shader parameters, `SV_Position` outputs and the full-screen triangle are handled.
- Fixed missing particles on DirectX 12: MonoGame reads a vertex binding's offset as bytes.
- Fixed stripes in `UIShowcase`: pixel shaders are compiled with strict maths on DirectX 12 and Vulkan.
- Environment captures have no generated mipmaps on DirectX 12, which MonoGame builds wrongly for cube maps.
- Still broken: black geometry after a few hundred frames in some scenes and a crash in `WeatherTest`. Recorded in `ISSUES.md` and `PROGRESS.md`.
- Version: Obsidian 1.38.3.

- Claude

## Changed: first fixes for Vulkan (2026-12-24)

Phase 3 of `Docs/Research/MonoGameUpgrade/PLAN.md`, not finished. The game still runs on DirectX 11 only, and looks the same.

- Shaders built for Vulkan and DirectX 12 get explicit texture and sampler registers.
- Bool shader parameters, dropped `Load`-only textures, two-sampler textures and the full-screen triangle are handled on Vulkan.
- Every texture gets a sampler in its own slot when building for Vulkan or DirectX 12, which MonoGame 3.8.6.1 needs.
- The game runs on Vulkan but shows black and loses the GPU device. The MonoGame problems are listed in `Docs/Research/MonoGameUpgrade/MONOGAME_BUGS.md`.
- Added older crashes to `ISSUES.md`.
- Version: Obsidian 1.38.2.

- Claude

## Changed: ready for Vulkan and DirectX 12 (2026-12-24)

Phase 2 of `Docs/Research/MonoGameUpgrade/PLAN.md`. The game still runs on DirectX 11 only, and looks the same.

- Build property `ObsidianBackend` (`DX11`, `Vulkan`, `DX12`) chooses the MonoGame packages and content platform.
- Shaders use macros from `Common/Platform.fxh`; shader default values are written to `.defaults` files and set on load where MonoGame loses them. New render features start from the same macros.
- Window handle, window icon, GPU timers and loading from absolute folders no longer assume DirectX 11 and Windows Forms.
- Checks: parsed shader defaults equal what MonoGame loads on DirectX 11.
- Versions: Obsidian 1.38.1, Editor 1.28.1.

- Claude

## Changed: MonoGame 3.8.6.1 (2026-12-24)

Phase 1 of `Docs/Research/MonoGameUpgrade/PLAN.md`. Still DirectX 11.

- MonoGame 3.8.6.1 and AssimpNetter 6.0.5.
- FBX files are read by `ObsidianFbxImporter`, so Z-up files keep their rotation.
- Fixed: rigs whose mesh object is rotated, scaled or moved (common from Blender, and `Wolf`) came out with wrong bones under the new Assimp. Each bone is now placed from its own mesh (`SkinnedModelProcessor.BindToScene`).
- Fixed (older bug): importing or loading a static FBX with a single mesh crashed the content build, or hung it on the previous version.
- Fixed: the importer used the newest `mgcb` installed on the computer; it now uses the version this project pins.
- Visible differences: text in sprite fonts and Vista sits a few pixels further right, because glyphs now have their real left bearing; JPEG textures decode more accurately; mipmaps use another filter, so fine detail at a distance (leaf edges) differs slightly.
- Checks: the three stale graphics checks are fixed, so every group runs to the end. New checks for Blender rigs, static Z-up files and the `mgcb` version.
- Verified: all 22 project models within 0.1 mm of 3.8.4.1, frame times within 3 %, publishing, and resize, maximise, picking, gizmo and Play in Anvil.
- Versions: Obsidian 1.38.0, Editor 1.28.0.

- Claude

## Added: plan for MonoGame 3.8.6.1, Vulkan and DirectX 12 (2026-12-24)

- `Docs/Research/MonoGameUpgrade/PLAN.md`: update the version on DirectX 11 first, then Vulkan, then DirectX 12. Not built yet; the risky parts were tried in scratch copies (`prototype/`).
- Versions: Obsidian 1.37.2.

- Claude

## Changed: flat texture grid, icon toolbar (2026-12-24)

- Model Editor **Flat texture** draws the mesh over the picture while **Grid** is on: orange where the model is cut open, faint white between joined faces.
- Viewport toolbar: **Environment** and **Pipeline** are icons with a hover name, Pipeline has a flow-chart icon, and the **World** button is gone. The World panel opens from the tab bar's **+** menu.
- Versions: Obsidian 1.37.1, Editor 1.27.1.

- Claude

## Added: FBX export and import in the Model Editor (2026-12-24)

- **Export FBX**: meshes, UVs, materials, painted textures, skeleton, weights and clips.
- **Load** opens `.fbx` and `.obj` as an ordinary model (upright, metres): parts, skeleton with the file's weights, textures as a picture layer, clips. **Make editable** does the same for an imported asset.
- New `.omodel` features: `imported` shape, `image` paint layer, clips from `.oclip` files with **Edit keys**, height and turn controls for a loaded model.
- Fixed: newly imported FBX files keep file units and node transforms (`SkinnedModelProcessor` **Engine Space**); importing only copies the pictures the model uses and never writes into a generated model's folder.
- Checks in `Tests/Components/FbxChecks.cs` and `ImportedChecks.Graphics.cs`.
- Versions: Obsidian 1.37.0, Editor 1.27.0.

- Claude


## Added: plan for FBX export and import in the Model Editor (2026-12-24)

- `Docs/Research/FbxExchange/PLAN.md`: step-by-step plan, not built yet: export, import, and full editing of a loaded FBX (parts, paint, weights, clips). The FBX writer and the import conversion were prototyped and checked in Blender 5.2 and the content pipeline; the prototype is in `prototype/`.
- `ISSUES.md`: FBX import problems found on the way.
- Versions: Obsidian 1.36.2.

- Claude

## Added: guide and scripts for characters from pictures (2026-12-24)

- `Docs/Agent/Character_From_Reference.md`: from reference pictures to a rigged, painted enemy, step by step, with a starter character, checks and known traps.
- `Tools/Scripts/omodel_sculpt.py`: the sculpting and pixel painting of the skeleton as a library. `generate_skeleton_model.py` uses it and makes the same model.
- `Tools/Scripts/model_look.py`: enlarges reference pictures with a ruler, and photographs an imported model from all sides, standing or walking.
- `CLAUDE.md` points to the guide and to `Model_Authoring.md`.
- Versions: Obsidian 1.36.1.

- Claude

## Added: skeleton enemy, low frame rate animation (2026-12-24)

- New rigged model `skeleton`, recreated from `Docs/Research/ModelRecreation` in a T-pose with pixel-art textures. One mesh, 26 216 triangles, humanoid bones. Its shapes come from `Tools/Scripts/generate_skeleton_model.py`; it opens in the Model Editor like any other model.
- `PunchDemolition`: waves alternate between the Y Bot and the skeleton (prefab `PunchSkeleton`), and one roof enemy is a skeleton. Same rules as the Y Bot; it breaks into purple pieces and dust.
- `punch-game`: **Enemy Prefab** takes several names with commas between them; they take turns.
- Animator: **Frame Rate** holds each pose for a choppy, low frame rate look; 0 (default) is smooth. The skeletons use 8.
- Versions: Obsidian 1.36.0, Editor 1.26.0.

- Claude

## Added: Save and Load in the Model Editor (2026-12-24)

- **Save** (Ctrl+S) and **Load** buttons for `.omodel` files. Brush paint pictures move with a saved file. For an imported model, Save saves its rig.
- **New** replaces **Empty** in the model picker and starts with a 1 m cube.
- A `*` after the model's name and on the Model Editor tab shows unsaved work.
- Versions: Obsidian 1.35.0, Editor 1.25.0.

- Claude

## Added: rigging imported models (2026-12-24)

Part D of `Docs/Research/RigEditor/PLAN.md`; the weight brush (Phase 8) is not built.

- Imported `.fbx` files keep their skeleton and clips. **Re-import with Skeleton** in Assets brings back a model imported before this.
- **Open in Model Editor** on an imported model now opens Rig mode: size and direction, skeleton presets, bones per mesh, test pose, clips, IK and **Save rig**. The rig is a `{key}.rig` file beside the model; placed gameobjects get it right away and it survives restarts and a newer file.
- MCP: `models_open` with an imported `modelKey` opens its rig; `models_list` shows imported models.
- Versions: Obsidian 1.34.0, Editor 1.24.0.

- Claude

## Added: inverse kinematics (2026-12-24)

Part C of `Docs/Research/RigEditor/PLAN.md`; imported models (Part D) are not built.

- Model Editor **Test pose** and **Animate**: drag a hand, foot or chain tip and the limb follows; a knob aims the elbow or knee; **P** or the pin button holds a hand or foot while you move the hips.
- New **Inverse Kinematics** component (`ik`): Feet on the ground, Reach, Look At; scripts set targets and weights. See `Docs/markdown/Inverse_Kinematics.md`.
- `RigTest` has stairs, a slope and characters using each goal (new `ik-test` script).
- Feet no longer sink into steps: the toe and the way ahead are probed, feet rise faster, the smoothing no longer lags a climbing character, and a clip's sunken soles are lifted (measured in `RigTest`: from up to 25 cm to 1 cm).
- The key button in Animate is the timeline's green diamond.
- Versions: Obsidian 1.33.0, Editor 1.23.0.

- Claude

## Added: keyframe clips in the Model Editor, icon buttons (2026-12-24)

Part B of `Docs/Research/RigEditor/PLAN.md`; IK and imported models are not built.

- A rigged `.omodel` can have `clips`; the `clip` operation adds, edits and removes them and their keys. They are baked into the skeleton, so the Animator plays them by name. Renaming or removing a bone updates the clips.
- Model Editor **Rig > Animate**: timeline with auto key, retiming, box select, copy/paste/mirror, ease, onion skin, preview playback; ready-made Idle, Wave and Jump for the humanoid rig.
- MCP: `clip` in `models_edit`, views `clip:<name>` and `clip:<name>@<seconds>`, schema topic `animation`.
- The sample figure has Idle and Wave; `RigTest` has a fourth figure (arrows walk, Space waves).
- Model Editor buttons are icons with the name on hover; the bone list draws tree lines to show which bone is a child of which.
- Versions: Obsidian 1.32.0, Editor 1.22.0.
- Claude

## Added: rigging generated models (2026-12-24)

Part A of `Docs/Research/RigEditor/PLAN.md`; clips, IK and imported models are not built.

- A `.omodel` can have a `rig` (bones, computed weights) and parts can have `bones` and `loops`; operations `rig` (presets humanoid, quadruped, chain, single) and `bone`. A rigged model is skinned: Animator (the Mixamo character clips play on the humanoid), Armature posing and ragdoll work on it.
- Model Editor **Rig** mode: edit bones with symmetry, test poses, weight colours, part binding, Play walk. Template **Rigged figure**.
- MCP: `rig`/`bone` in `models_edit`, views `rig` and `bend`, schema topic `rigging`.
- Scene `RigTest`: the figure walking, posed and as a ragdoll. Placing a rigged model from the Model Editor selects it.
- Versions: Obsidian 1.31.0, Editor 1.21.0.
- Claude

## Planned: rigging in the Model Editor (2026-12-24)

- `Docs/Research/RigEditor/PLAN.md`: implementation plan for a Rig mode in four parts: rigging generated models, keyframe clips, IK (posing and an in-game component), and imported FBX/OBJ models. No code yet.
- Versions: Obsidian 1.30.3.
- Claude

## Docs: editors, painting and new diagrams (2026-12-23)

- Website: every engine guide is filed under a topic, with a new Physics & Destruction topic; Model Editor & Texture Painting and Map Editor are under Editor.
- README: features table. Model and Map Editor guides: textures section and cross-links. `Editor_Architecture.md`: content editors table, fixed diagram links.
- Both Excalidraw diagrams updated: current render order and systems; model, paint, map, material, MCP and updater wiring.
- Versions: Obsidian 1.30.2.
- Claude

## Docs: setup, updates and multiplayer across the docs (2026-12-23)

- Website: First Steps and Introduction cover the setup program, editor updates and multiplayer; Networking and Releasing are filed under their topics.
- `Repo_Map.md`: setup and updater files. `Releasing.md`: removed the old version number in the tag example.
- Versions: Obsidian 1.30.1.
- Claude

## Added: editor updater (2026-12-23)

- Anvil checks the latest GitHub release at startup and from **Help > Check for Updates**, and offers to update and restart.
- `obsidian-setup --update [--wait-pid id]`: moves the source and the editor to the latest release, keeping local changes.
- Anvil's version now comes from `README.md` at build time. Builds from source only report a new version.
- Setup checks cover the version comparison and the source update.
- Versions: Obsidian 1.30.0, Editor 1.20.0.
- Claude

## Docs: Steam multiplayer (2026-12-23)

- `Steam_Multiplayer.md`: test status, gamepad steps, packaging with the `.bat` files, manual and scripted tests, common problems. Fixed: the scripted test needs `--shot`.
- `Networking_Scripting.md`: background behaviour and what the sample shows now. Steam `README.md`: pointer to packaging.
- `RESULTS.md` and `ISSUES.md`: play by hand reported working.
- Versions: Obsidian 1.29.1.
- Claude

## Added: gamepad controls for MultiplayerTest (2026-12-23)

- Xbox / ROG Ally: left stick move (pulled back walks backwards), right stick camera, A jump, X dash, B push, Y dance, RT run; D-pad host, join, invite, leave; View connects Steam.
- The on-screen hints switch between keyboard and gamepad.
- Rebuilt `C:\Dev\ObsidianP2P` and added `manual.bat` (starts at the main menu, for testing by hand).
- Recorded that the Steam test ran on one network. Not tried on a real controller yet.
- Versions: Obsidian 1.29.0.
- Claude

## Tested: Steam P2P between two accounts (2026-12-23)

- The scripted two-player test passed over Steam: messages, RPCs, variables, animations, dash, push and leaving.
- Added `Docs/Research/SteamP2P/host.json` and `join.json`; updated `RESULTS.md` and `ISSUES.md`. No code changed.
- Versions: Obsidian 1.28.1.
- Claude

## Added: animated players and a scripted two-player test for Steam P2P (2026-12-23)

- The standalone game keeps updating in the background while in a lobby, and ignores keyboard, mouse and gamepad there.
- **MultiplayerTest**: players are animated characters in their colour (capsules when the model is missing): walk, run (Shift), walk back, dance (F), dash (Q), and a push (E) that the host checks. Lobby key is now `obsidian-players-v3`.
- `--net-test host|join [--net-seconds n] [--net-report file]`: runs the scene by itself and writes a JSON report.
- Checks: the probe over a sound and a lossy link, the state byte, dash and push rules.
- Not run over Steam yet; see `Docs/Research/SteamP2P/RESULTS.md`.
- Versions: Obsidian 1.28.0.
- Claude

## Added: Steam P2P test plan (2026-12-23)

- `Docs/Research/SteamP2P/PLAN.md`: how to test `NetworkSession` between two real Steam accounts with the MultiplayerTest scene. Plan only, no code changed.
- Claude

## Added: model tool from the command line; painted guns (2026-12-23)

- `Engine.exe --model <spec or name>... [--preview out.png] [--import] [--size n]`: build report, preview and import without the editor.
- The preview "sheet" leaves out the 1.75 m figure for models under 0.3 m wide and tall, so small props are no longer a few pixels.
- The pistol and shotgun are painted (brushed and worn metal, wood grain, grip checkering, slide and pump grooves).
- Removed the duplicate `Content/ModelSpecs/pistol.omodel` and `shotgun.omodel`; the sources are beside the imported models.
- Versions: Obsidian 1.27.0, Editor 1.19.1.
- Claude

## Added: pistol and shotgun, Anvil Docs link, resizable sidebar (2026-12-23)

- **PunchDemolition** has a pistol and a shotgun (`punch-gun` script): 1 fists, 2 pistol, 3 shotgun, click to fire. Shot force adds up per head, arm and leg until it comes off; twice a limb's toughness at once takes the whole limb. Walls break and props are thrown.
- Gun models `pistol` and `shotgun` (made with the model tool); sounds `pistol.wav`, `shotgun.wav`.
- Anvil: **Help > Anvil Docs** opens the documentation site. The right sidebar (Hierarchy and Inspector) is resizable.
- Versions: Obsidian 1.26.0, Editor 1.19.0.
- Claude

## Added: cutscene scene auto-load, minimizable bottom panels (2026-12-23)

- A cutscene records its scene (**Scene** box, `"Scene"` in the file). Opening one while no scene is loaded loads it; Save fills an empty box with the open scene.
- The preview at 0 s no longer draws the opening fade, so the first shot is visible.
- Anvil: Console and Assets have a minimize button (also **Window > Console / Assets**).
- Versions: Obsidian 1.25.0, Editor 1.18.0.
- Claude

## Improved: cutscene maker (2026-12-23)

- Timeline: separate Subtitle, Fade, Sound and Message lanes, so labels no longer cover each other.
- Camera key and event rows are one line each and the panel opens taller, so about three of each show instead of one.
- The playhead follows **Play with Scene**, and **From playhead** starts it part-way (`Cutscenes.Play(cutscene, startAt)`).
- Added undo/redo, **Duplicate**, previous/next marker buttons, **Aim at Selection** and keyboard shortcuts ([Cutscenes.md](Docs/markdown/Cutscenes.md)). **Set Selected from View** is now **Set from View**.
- Punch intro: the player now has a jump pose and bends its knees on landing, posed from bones (`PunchIntroScript.cs`).
- Versions: Obsidian 1.24.0, Editor 1.17.0.
- Claude

## Added: intro cutscene for the punch game (2026-12-23)

- `PunchTest` opens with `Content/Cutscenes/PunchIntro.cutscene` (8 s, skippable): a portal opens at the edge of the roof, the player jumps out of it, and the camera moves into the first-person view as the game starts.
- New script **Punch Intro** (`PunchIntroScript.cs`, on the Game Manager): builds the portal and a Y Bot stand-in from the cutscene's Message events. New sound `Audio/Punch/portal.wav`.
- The player (input, HUD, fists, capsule) and the waves wait while a cutscene plays. Restarting with R skips the intro.
- Fixed: Anvil's **Play with Scene** stopped Play after about a second when a script in the scene played the same cutscene. `Cutscenes.Play(name)` now keeps a copy of that file which started in the same frame.
- Version: Obsidian 1.23.0.
- Claude

## Added: setup program (2026-12-23)

- `Tools/Setup` (`obsidian-setup.exe`): downloads the source, installs Git and the .NET SDK if missing, installs or builds the Anvil editor, adds the FMOD DLLs and a desktop shortcut. `--check` reports what is missing, `--fmod-only` repairs an existing checkout.
- FMOD is not bundled or downloaded, because of its license: setup finds the copy you got from fmod.com, checks that it is 2.02.25 x64 and copies it.
- `Tools/Scripts/build-setup.ps1`, `Tests/Setup`; the release guide covers the new file.
- Fixed: the audio log named the wrong FMOD version (2.02.37 instead of 2.02.25). `setup_fmod.md` had the wrong folders.
- Version: Obsidian 1.22.0.
- Claude

## Changed: website and docs redesign (2026-12-22)

- `Docs/website`: the colours and font of the Anvil editor, a new home page with an editor screenshot, dark by default.
- Header: GitHub button with a live star count, Download button to the latest GitHub release.
- Docs: new **AI & MCP** topic with an install guide; the MCP server reference moved there (old `editor/mcp` links still work).
- Claude

## Added: release guide (2026-12-22)

- Added `Docs/markdown/Releasing.md`: how people and agents build, package, test and publish the Anvil editor and the MCP installer on GitHub. Linked from the README, `Engine_Wiring.md` and `Docs/Agent/Recipes.md`.
- Claude

## Fixed: speckle and stripes on reflective surfaces (2026-12-22)

- Screen-space reflections: 32 steps and 6 bisections instead of 3 and 3, 0.3 m thickness instead of 70, rays that follow the material's GGX lobe, a frame counter for the noise, and the hit read where it was last frame (with TAA).
- Resolve: weighted by normal and roughness, no blur on mirrors, wider step with TAA off.
- Anvil: **Thickness (m)** next to the SSR sample fields.
- LookDev: pixels changing between two frames fell from 3 888 to 416; SSR costs 0.58 ms at 1920x1080 on an RTX 3060 (was 0.12 ms), and the resolve about 0.17 ms more.
- Plan `Docs/Research/ReflectionNoise/PLAN.md`. A moving camera has not been tried.
- Version: Obsidian 1.21.1, Editor 1.16.1.
- Claude

## Planned: reflection noise fix (2026-12-22)

- Added `Docs/Research/ReflectionNoise/PLAN.md` with a tested prototype shader: the speckle and stripes on reflective surfaces come from screen-space reflections (3 march steps, depth constants of 50-70 m, poor random rays). No engine code changed.
- Claude

## Added: animated UI components and showcase (2026-12-22)

- Vista: transforms, `@keyframes`, rounded corners, box shadows, blur, glass, gradient text, custom properties, pointer and focus handling, and a component system (`Docs/markdown/UI_Components.md`).
- Components: animated text, six shader backgrounds, reveal/tilt/spotlight/magnetic and other behaviours, scroll view, marquee, dock, slider, page transition, focus ring.
- Example: `Scenes/UIShowcase.obsc`, a landing page for a made-up game, and `UI/ComponentGallery.xml`.
- Fixed: the standalone game crashed writing `cube.sdft` when started from another folder (`dotnet run` from the repo root).
- No automated checks were written or run (owner's request); looked at in captured pictures only.
- Version: Obsidian 1.21.0.
- Claude

## Faster: script update and standalone editor snapshots (2026-12-22)

- The script update no longer searches the entity list for every entity: 4 000 static cubes went from 22.6 to 7.2 ms a frame.
- The standalone game no longer builds editor snapshots every 6th frame, which removes a spike of up to 30 ms in large scenes.
- Measurements in `Docs/Research/Performance/RESULTS.md` (phase 4). Checks: `Tests/Components/PlayLoopChecks.cs`.
- Version: Obsidian 1.20.1.
- Claude

## Added: frame profiler, benchmark runs and stress tests (2026-12-22)

- Plan `Docs/Research/Performance/PLAN.md` phases 1-3. Numbers and a proposed fix order are in `Docs/Research/Performance/RESULTS.md`; nothing is optimised yet.
- Engine: a CPU and GPU frame profiler with scopes over update, physics, components and every render pass, listed on screen with `d_profiler`; `Engine.exe --bench` writes frame times, scopes and memory to JSON and CSV.
- `Tools/Bench/`: `bench.py` (run, compare, report, stress, sweep, soak), `scenes.py` (12 stress scenarios), `suites.json`.
- Removed the old `d_profile*` settings and the commented-out timers in the renderer.
- Fixed: `--set` of a setting that writes into a shader (such as `g_ssao_draw`) crashed the engine at start.
- Checks: `Tests/Components/FrameProfilerChecks.cs`. Docs: `Docs/markdown/Performance.md`.
- Version: Obsidian 1.20.0 (Editor unchanged).
- Claude

## Planned: animated UI components and showcase (2026-12-22)

- `Docs/Research/AnimatedUI/PLAN.md`: transforms, keyframes, rounded corners, blur and shaders for Vista, a component library (animated text, shader backgrounds, tilt, reveal, scrolling) and a landing-page style example scene. Nothing is built yet.
- No version change (plan only).
- Claude

## Planned: performance benchmark and stress tests (2026-12-22)

- `Docs/Research/Performance/PLAN.md`: a CPU and GPU frame profiler, `Engine.exe --bench`, a runner that compares builds and finds the engine's limits, then fixes ordered by what the numbers show. Nothing in the engine is built yet.
- `ISSUES.md`: three likely performance problems found by reading the code, not measured.
- No version change (plan only).
- Claude

## Added: texture painting for 3D models, Move/Rotate/Size buttons (2026-12-21)

- Plan `Docs/Research/ModelGen/PLAN.md` phases 11-13. Gaps are in `Docs/Research/ModelGen/PROGRESS.md`.
- `.omodel` gains `texture` and `paint` layers (fill, gradient, stripes, noise, edges, stroke, pixels, brush) in a `default` and a `pixel` style, and a `layer` edit operation.
- Engine: one texture atlas per model, a CPU painter, base colour, roughness and metallic textures in the preview and on import.
- Anvil: **Paint** mode in the Model Editor (layer list, ready-made layers, palettes, brush, eraser, fill, line, colour picker, mirror, flat texture view; the mouse pointer is a brush or an eraser with those tools) and **Move**, **Rotate**, **Size** buttons.
- MCP: `models_preview` views `texture` and `texture_grid`; `models_get_schema` topics `painting` and `pixel_art`. No new tools.
- Samples `chest_default` and `chest_pixel`; `Content/ModelSpecs/paint/` holds the ready-made layers and palettes.
- Version: Obsidian 1.19.0, Editor 1.16.0.
- Claude

## Planned: texture painting for 3D models (2026-12-21)

- `Docs/Research/ModelGen/PLAN.md` Part C (phases 11-13): paint layers on materials and parts, a `default` and a `pixel` style, painting by hand in the Model Editor, and the same for assistants through the existing `models_*` tools. Nothing in the engine or editor is built yet.
- Two example models with the same shapes, `Docs/Research/ModelGen/examples/chest_default.omodel` and `chest_pixel.omodel`, with pictures from a small prototype (`paint_prototype.py`).
- No version change (plan only).
- Claude

## Added: Map Editor and map MCP tools (2026-12-21)

- Plan `Docs/Research/ModelGen/PLAN.md` phases 5-9 (levels). Progress, measurements and gaps are in `Docs/Research/ModelGen/PROGRESS.md`.
- New `.omap` format (`Docs/Agent/Map_Authoring.md`): rooms, walls, doors, windows, floors, stairs, terrain, paths, water, props, scatter, structures, lights, zones, spawns and repeated groups. Six templates in `Content/Maps/Templates`.
- Engine: map compiler, playability check, scene sync that keeps gameobject IDs and hand-added components, scene files that link to their map, asset sizes and scene pictures over the bridge.
- Anvil: **Map Editor** tab with a plan beside the live 3D view, drawing tools, properties, outline with locks, issues with fixes, history and JSON; **Detach from Map** in the Hierarchy.
- MCP: 10 new tools (`maps_*`, `scene_open`, `scene_capture`, `assets_describe`), 31 in total; `documents_undo` covers maps.
- Fixed: the signed distance field pass threw every frame when a scene held a model made in memory (maps, generated models), so the viewport stopped updating.
- Docs: `Docs/markdown/Model_Editor.md`, `Docs/markdown/Map_Editor.md`.
- Version: Obsidian 1.18.0, Editor 1.15.0.
- Claude

## Added: Model Editor and model MCP tools (2026-12-21)

- Plan `Docs/Research/ModelGen/PLAN.md` phases 0-4 (3D models). The Map Editor (Part B) is not built yet; progress and gaps are in `Docs/Research/ModelGen/PROGRESS.md`.
- New `.omodel` format (`Docs/Agent/Model_Authoring.md`): boxes, cylinders, spheres, capsules, toruses, lathe, extrude, sweep and raw meshes, placed on each other, repeated, mirrored and grouped, with named parameters. Six samples in `Content/ModelSpecs`.
- Engine: shared spec documents (operations, undo, conflict detection, recovery), mesh builder, live preview renderer with captured view sheets, import through the content pipeline with the spec kept beside the model, bridge calls.
- Anvil: **Model Editor** tab (Window menu, or Assets right-click > Open in Model Editor / New Model...): shape palette, part tree, preview with move/rotate/size handles and snapping, property fields and parameter sliders, profile editor, JSON pane, history, Import as Asset and Place in Scene.
- MCP: 8 new tools (`models_*`, `documents_undo`), 21 in total; an assistant's changes show in the editor with a dot on the tab.
- Version: Obsidian 1.17.0, Editor 1.14.0.
- Claude

## Planned: Model Editor and Map Editor (2026-12-21)

- `Docs/Research/ModelGen/PLAN.md` extended; nothing is built yet. Part A (3D models) is now a mouse-driven Model Editor instead of a JSON viewer: shape palette, drag handles, sliders for named numbers, profile drawing, and placing parts on each other's faces.
- New Part B: a Map Editor for rooms, doors, stairs, terrain, paths, props, scatter, lights and zones in `.omap` files, with a top-down plan next to the 3D viewport and a check that a player can reach every room.
- Both share one document with small edit operations, undo and conflict detection, so a person and an assistant can work on the same model or map. New MCP tools are planned for both, plus `scene_open`, `scene_capture` and `assets_describe`.
- No version change (plan only).
- Claude

## Added: destruction effects, plan 8.5 (2026-12-21)

- New `DestructionEffects` (`DestructibleSystem.Effects`): shake events (`Shaken`, `Thumped`), sounds with a limit of 6 voices per half second, and dust clouds (at most 12, none within 2 m of a live one). All cosmetic; `Falloff` fades shake to 0 at the range.
- Collapse: every failure that gives way shakes the world (strength from mass, 2.5 s, 40 m), a rumble sound and a large dust cloud at the building's base (at most every 3 s), and a field-of-view kick for the player within 35 m.
- Warning: an overloaded place now creaks for 0.8-1.6 s (was 0.3-1.0 s) before it gives way, with a creak sound every 1.2 s, a light shake (25 m), dust and one or two falling chips.
- Landing: a big piece landing (above 3000 J) thumps with a pitch from its mass, shakes (15 m, 0.4 s), throws up a cloud and makes loose props within 6 m hop.
- Punching or breaking voxels plays a crumble (stone, brick, plaster) or a wood crack, at most 10 per second per structure.
- `DestructibleComponent.EffectsScale` (0-2, Anvil inspector "Effects Scale"): 0 turns this structure's shake, sounds and big clouds off; it never changes what falls.
- `PunchPlayerScript`: camera tremble and roll while the ground shakes, `QuakeScale` field (0 = off), FOV kick.
- 11 new sounds in `Engine/Content/Audio/Destruction/` from `Tools/Scripts/generate_punch_sounds.py`.
- Checks: shake falloff, three heavy punches in a row digging into a pillar, and (with `--graphics`) that a collapse shakes. The graphics run could not start on this machine (Shaders static initializer failed), so those two are not run yet.
- Not done: slow-motion beat (no time scale in the engine), hanging haze after a collapse, a play-through.
- Version: Obsidian 1.16.0, Editor 1.13.0.
- Claude

## Fixed: punches stopped digging into concrete pillars (2026-12-21)

- Punch power was too low: concrete needs 4, and a heavy punch of power 4 only broke voxels at the exact centre of the hit, then nothing once a small dent existed. Heavy punches are now power 6 and light punches power 3 (`StructureHeavyPower`, `StructureLightPower` in `PunchPlayerScript`), so a heavy punch digs concrete about 0.25 m wide and deep each time and a pillar goes in a few hits.
- New plan task 8.5 (ground shake, collapse warning, dust clouds, sounds, FOV kick) written in `Docs/Research/PunchGame/PLAN.md`; not built yet.
- Version: Obsidian 1.15.1, Editor 1.13.0. Not played yet, only built.
- Claude

## Added: PunchDemolition level and navigation around destroyed buildings (2026-12-21)

- New scene `Scenes/PunchDemolition.obsc` (in the scene list, `Tools/Scripts/generate_punch_demolition_scene.py`): the punch game at street level with a house, the pillar building with three enemies on its roof ("Roof Enemy 1..3", counted in wave 1), a water tower, crates and four spawn pads. At most 5 enemies at once. Knocking out a pillar brings the building down.
- `PunchGameScript`: `MaxAlive` and `CollapseScore` fields; a collapsing building scores 500 once ("BUILDING DOWN"); hand-placed "Roof Enemy" objects count for wave 1.
- `PunchPlayerScript`: `FallDamage` is a field (with `RoofHeight` 0 the roof-fall check is off); a player buried under rubble for 2 s is moved on top of it ("FREED").
- Navigation: `ScenePhysics.StaticChanges` counts structure colliders added/removed; `Navigation` rebuilds the grid once a building has been quiet for 1 s (60 frames) instead of on every punch; resting pieces at least 0.5 m big block their footprint in `NavGrid` (`ScenePhysics.NavBlockers`). The rebuild is a full rebuild, not the regional `RebuildRegion` of the plan.
- New check in `DestructionChecks` for the new scene. `PunchTest` is unchanged (its parapets/hut are not destructible yet).
- Not done: crushing by falling pieces, landing on rubble counting for the fall burst, bodies through walls, `NavGrid.RebuildRegion`, performance targets, a play-through. Not played in the game yet.
- Version: Obsidian 1.15.0, Editor 1.13.0.
- Claude

## Added: speed readout and third person toggle for the punch player (2026-12-21)

- The punch HUD (`PunchGame.xml/.css`) shows `SPEED x.x m/s` (horizontal speed) above the key help line.
- `PunchPlayerScript`: new `ThirdPerson` option (start in third person), `AllowViewToggle` (V switches first/third person while playing) and `ThirdPersonDistance`. The third person camera sits behind and slightly right of the player and stops short of walls. Punches, picking up props and the fists still come from the eye position.
- DemolitionTest keeps first person at start, with the toggle on. Not played in the game yet, only built.
- Version: Obsidian 1.14.2, Editor 1.13.0.
- Claude

## Added: bunny hop in the DemolitionTest scene (2026-12-21)

- `PunchPlayerScript` has a `BunnyHop` option (off by default): hold Jump to hop again on the landing frame with no ground friction, and strafe in the air (move keys plus turning the view) to build speed, Source style. Tuned with `AirStrafeCap` and `AirStrafeAcceleration`.
- `generate_demolition_scene.py` turns it on for the DemolitionTest player; the scene is regenerated.
- Not played in the game yet, only built.
- Version: Obsidian 1.14.1, Editor 1.13.0.
- Claude

## Added: destructible structures (2026-12-21)

- New **Destructible** component (`destructible`, `DestructibleComponent`): a building of small voxels (0.2 m) from a `.structure` file or a filled mesh. Punches and blasts remove voxels, cut-off parts fall as rigid pieces and break on landing, and a load check (crush, hang, span, balance) makes a building collapse when its supports are overloaded. Docs: `Docs/markdown/Destructible_Structures.md`.
  - `Engine/Destruction/`: `VoxelGrid`, `StructureFile`, `StructureAnalysis` (worker thread), `BoxMerger`, `GridVisual`, `FallingPiece`, `DestructibleStructure`, `DestructibleSystem` (`MainSceneLogic.Destructibles`), `ModelVoxelizer`, `StructureMaterials`.
  - Voxel blocks Concrete, Plaster, Metal, RoofTile (numbers 11-14); `VoxelMesher` works on any `IVoxelSource`; `VoxelMaterialSet` split out of `VoxelSystem`.
  - Physics: `PhysicsSystem` compound colliders, `ScenePhysics` owned compounds, piece masses, `DestructionContact` hook; shapes are now removed recursively.
  - `ScriptBehaviour.Explode(point, radius, power)`; the punch player punches structures (light radius 0.3 power 2, heavy 0.5 power 4).
  - Anvil inspector page for Destructible. Removed a duplicate Dismember inspector template in `MainWindow.axaml`.
  - Content: eight `.structure` files, `Scenes/DemolitionTest.obsc` (in the scene list, `Tools/Scripts/generate_demolition_scene.py`), script `demolition-test`.
  - New checks: `DestructionChecks` (`--destruction`, plus `--graphics` for the runtime: build, damage, collapse, Stop restore).
- Not done yet: crushing people with pieces, navigation changes, the PunchDemolition level, destruction sounds and camera shake (see `Docs/Research/PunchGame/PROGRESS.md`).
- Version: Obsidian 1.14.0, Editor 1.13.0.
- Claude

## Added: demolition phases in the punching game plan (2026-12-21)

- `Docs/Research/PunchGame/PLAN.md` Part B (phases 6-9), with its tasks in `PROGRESS.md`: Teardown-like destructible buildings.
  - Voxel structures with a new **Destructible** component: holes where you hit, cut-off parts fall as rigid pieces and break on landing.
  - A load check (crush, span, balance), so knocking out one pillar can bring down a building.
  - A `DemolitionTest` scene and a second level, `PunchDemolition`, where enemies fall with the building.
- Plan only; no code changed, so there is no version bump.
- Claude

## Added: first-person punching game "Loose Limbs" and the Dismemberment component (2026-12-21)

- **Dismemberment** component (`dismember`, `DismemberComponent`): bursts single ragdoll parts into Voronoi pieces with blood; falls bursts a limp character. Docs: `Docs/markdown/Dismemberment.md`.
  - `Ragdoll.RemovePart`, `IsPartAlive`, `Contact`/`Pending`/`BodyRemoved` hooks; `RagdollComponent.RemovePart`.
  - New `BodyPartMesh` (cuts a skinned mesh per part and caps it) and shared `DebrisPieces` (`FractureShatter` now uses it).
  - Inspector page in Anvil.
- First-person groundwork: per-camera `Camera.NearPlane` (saved in scenes), mouse capture (`GameInput.MouseCaptured`, `MouseLookDelta`), `ScenePhysics.RaycastBodyParts` + `RaycastHit.RagdollPart/BodyPart`, `NpcComponent.ModelYaw` (+ Anvil field), NPCs stop steering while limp.
- New game content: `Scenes/PunchTest.obsc` (in the scene list), `Prefabs/PunchEnemy.prefab`, scripts `punch-player`, `punch-enemy`, `punch-game`, HUD `UI/PunchGame.xml/.css`, `Audio/Punch/*.wav`, generators `Tools/Scripts/generate_punch_scene.py` and `generate_punch_sounds.py`.
- New component checks (`DismemberChecks`). Skipped from the plan: the custom fist model (fists are IsoSphere + Cube) and the haze light. The play-through and tuning are still open (see ISSUES.md).
- Versions: Obsidian 1.13.0, Editor 1.12.0.
- Claude

## Added: implementation plan for a first-person punching game with exploding limbs (2026-12-21)

- New `Docs/Research/PunchGame/PLAN.md`: a phased plan for an implementing agent (Sonnet) for the scene `PunchTest.obsc`.
  - Punched heads, arms and legs burst into pieces, torso punches launch the enemy as a ragdoll, and a high fall bursts every body part.
  - Engine work it needs first: a near plane per camera, mouse capture, raycasts that report the ragdoll part, NPC model facing, removable ragdoll parts, and a reusable **Dismemberment** component.
- Plan only; no code changed, so there is no version bump.
- Claude

## Added: implementation plan for AI model generation and the Model Viewer (2026-12-20)

- New `Docs/Research/ModelGen/PLAN.md`: a phased plan for an implementing agent (Sonnet).
  - AIs and people write `.omodel` JSON specs (primitives, lathe, extrude, sweep, raw mesh, materials). An engine-side builder (`Engine/Recources/ModelGeneration/`) turns them into meshes.
  - An offscreen preview renderer feeds a new Anvil **Model Viewer** workspace tab and returns preview images over MCP.
  - Import writes OBJ/MTL + the source spec to `GameObjects/Models/<key>/` through the existing `AssetImporter`.
  - New MCP tools: `models_get_spec_schema`, `models_validate_spec`, `models_preview`, `models_preview_existing`, `models_import`, `models_get_spec`, `models_list_generated`.
- Plan only; no code changed, so there is no version bump.
- Claude

## Added: Player and Implementer agents (2026-10-23)

- New `.claude/agents/player.md` (**Player**, Sonnet) plays scenes and the standalone game like a player or beta tester would, using the `run-obsidian` driver plus small scratchpad input helpers for held keys and mouse look.
  - It reports bugs (repro steps, expected vs actual, reproduction rate, screenshots, log lines) and how the game feels.
  - It records showcase footage: an `.mp4` through ffmpeg `gdigrab` when ffmpeg is installed, otherwise a numbered PNG sequence, in the git-ignored `shots/` folder.
  - It never edits code or content.
- New `.claude/agents/implementer.md` (**Implementer**, Sonnet) follows a written plan or fixes a simple, well-scoped issue.
  - It works within the CLAUDE.md rules (bridge/game thread, never-rename saved names, `Recources` spelling, content paths) and matches the surrounding code style.
  - It builds and runs the relevant checks, stops and reports if the plan turns out wrong, and leaves CHANGELOG, version, Engine_Wiring and ISSUES to whoever delegated the task.
- Claude

## Changed: Cutscenes editor docked in the main window, .cutscene files open it (2026-10-23)

- The Cutscenes editor is now a panel docked in Anvil's main window, between the viewport and the Console/Assets row, instead of a separate window.
  - The new `Views/CutsceneEditorView.axaml` replaces `CutscenesWindow.axaml`. It spans the full width.
  - A splitter above it resizes it, and the **x** next to its title closes it.
  - Window > **Cutscenes** opens and closes it. It comes back at the height it had, at least 270 px so the key and event lists stay usable, and always leaves the viewport about 200 px.
  - The root grid rows are now `36,*,splitter,panel,176`, sized from `MainWindowViewModel.IsCutscenePanelOpen` in `MainWindow.UpdateCutscenePanelRows`.
  - Hiding the panel ends the viewport preview, and showing it again previews the playhead. A Fade In at 0 s shows black there, which is correct.
- Double-clicking a `.cutscene` file in Assets opens the panel on that cutscene. New `AssetKind.Cutscene` with a clapperboard icon; `MainWindowViewModel.OpenCutsceneAsset`, `CutscenesViewModel.Open`.
- Docs: `Cutscenes.md`, `Engine_Wiring.md`, `Repo_Map.md`, `Recipes.md`, `ISSUES.md`. Editor 1.11.0.
- Claude

## Changed: cutscene timeline resizing, preview sounds, Play with Scene (2026-10-23)

- Timeline (`Controls/CutsceneTimeline.cs`): drag a subtitle or fade bar's right edge to change how long it lasts, or its left edge to move its start while the end stays put. The selected bar shows grips. A grey handle after the last second changes the cutscene's length. The cursor turns into a resize arrow over these edges.
- Sound: the Edit-mode preview now plays Sound events as the playhead passes them (`Cutscenes.Preview(..., playedFrom)`). Pausing or closing the window stops them (`Cutscenes.StopPreviewSounds`). A sound that can't play is logged. Sound events now pick from the files in `Content/Audio` instead of a free text field, because a mistyped name silently played nothing.
- New **Play with Scene** button, which replaces Play in Game. It enters Play mode like the toolbar button, so the scene's scripts, physics and Audio components run, then plays the edited cutscene on the game camera with its sounds and messages. With **Stop Play when done** ticked, Play stops when the cutscene ends.
- Docs: `Cutscenes.md`, `Engine_Wiring.md`, `ISSUES.md`. Obsidian 1.12.1; Editor 1.10.1.
- Claude

## Added: basic cutscene maker (2026-10-23)

- New **Window > Cutscenes...** in Anvil. It is a non-modal window (`Views/CutscenesWindow.axaml`, `ViewModels/CutscenesViewModel.cs`) with these parts:
  - A list of cutscenes with New, two-click Delete, Save and Revert.
  - Settings: Duration, Letterbox, Skippable and Restore Camera.
  - A timeline control (`Controls/CutsceneTimeline.cs`) with a seconds ruler, a Camera track (green diamonds for keys, yellow for cuts) and an Events track. Click to scrub; drag a key or event to retime it, snapping to 0.05 s (0.1 s with Shift).
  - Camera keys taken from the viewport camera (**+ Key from View**, **Set Selected from View**), each with time, FOV, Cut and Ease.
  - Events: Subtitle, Fade Out, Fade In, Sound and Message.
  - Preview in the viewport (Play/Pause, Camera follows timeline). It moves the editor camera and draws the overlay; closing the window puts the camera back. **Play in Game** runs the edited cutscene while in Play mode.
- Engine: new `Engine/Logic/Cutscene.cs`, the asset. Cutscenes are `.cutscene` JSON files in `Content/Cutscenes`, written in the scene file format. Event kinds are saved by name. The camera position follows a Catmull-Rom curve, cuts break the curve, and yaw turns the short way round. Engine.csproj ships the files in builds.
- Engine: new `Engine/Logic/Cutscenes.cs`, the player that scripts use:
  - API: `Play(name)`, `Skip`, `Stop`, `IsPlaying`, `Current`, `Time`, and the `Finished` and `EventFired` events.
  - In Play mode it drives the game camera after the scripts run, so it overrides camera scripts. Enter, Space, gamepad A or Start skips. The pause menu holds it, and a scene load ends it.
  - It draws the letterbox, fade and subtitle after `GameUI.Draw`.
  - `PlayModeController.Stop` resets it.
- New **Cutscene Trigger** script (`Content/Scripts/CutsceneTriggerScript.cs`) with Play On Start, Play On Trigger Enter, Required Tag and Once.
- Checks: new `Tests/Components/CutsceneChecks.cs` (`--cutscenes`, also in the full run). It covers camera evaluation, cuts, yaw wrapping, fades, subtitles, paths and the JSON round trip. The Tester agent drove the window in Anvil: creating a cutscene, keys, the subtitle/letterbox/fade preview, playback, saving and deleting all worked. After that run I made these fixes:
  - The editor camera is now restored when the window closes.
  - Fields are wider and the event text has its own row.
  - Subtitles are bigger and sit above the bottom bar.
  - New now says "Created" and saves the first key.
  - `Watermark` is replaced by `PlaceholderText`.

  These fixes are built and the checks pass, but they have not been looked at in Anvil yet. Play in Game, dragging on the timeline, and Sound/Message events have not been tested in Anvil yet.
- Docs: new `Docs/markdown/Cutscenes.md`; updated `Engine_Wiring.md`, `Repo_Map.md`, `Recipes.md` and `ISSUES.md`. Obsidian 1.12.0; Editor 1.10.0.
- Claude

## Added: FMOD scripting controls (2026-10-23)

- New `Engine/Recources/AudioManager.Mixing.cs` (AudioManager is now `partial`). **Per sound** (`ScriptSound`): `FadeTo/FadeIn/FadeOut` (sample-accurate FMOD fade points; FadeOut stops at the end; a new fade starts where the last one is), `Time` (seek) and `Length`, `Mute`, `Audibility`, 3D `Position` (pins it), `MinDistance/MaxDistance`, `Rolloff`, `SpatialBlend`, `Spread`. Audio component: `FadeIn(owner, s)`, `FadeOut(s)`, `Time`; `ScriptBehaviour.PlayAudio(fadeIn)`, `StopAudio(fadeOut)`.
- **Buses** (`Audio`): `SetPaused/IsPaused`, `SetPitch` (slow motion), `SetLowPass` (MULTIBAND_EQ low-pass at the bus tail), `FadeBus/GetBusFade`, `GetLevel` (RMS metering), `GetSpectrum` (FFT, log-spaced bands for visualisers). Put back by `ResetMixing()` when Play stops (with `DopplerScale`).
- **Music**: `PlayMusic(..., crossfade)` fades the old track out while the new one fades in; `PauseMusic/ResumeMusic` on `Audio` and `ScriptBehaviour`.
- **Helpers**: `PlayRandomSound` / `PlayRandomSoundAt` (random clip, never twice in a row, random pitch/volume), `Audio.Preload`, `Audio.DopplerScale`, `Audio.Stats` (channels, real channels, DSP CPU). `AudioManager.Initialize(silent: true)` mixes on FMOD's no-sound output.
- Fixed: the earlier `Tests/Components --audio` flag I added for the offline audio checks shadowed the existing live FMOD `--audio` block; it is now `--audio-checks`, and `--audio` runs the live block again, now also `AudioChecks.RunLive` (19 checks against real FMOD at master volume 0: seek, fades, crossfade, bus level / spectrum / low-pass / pitch / pause / fade, Doppler scale, reset). Full suite passes with `--audio`.
- Docs: `Script_Behaviours.md` (ScriptSound and `Audio` mixer tables + example), `Audio_Architecture.md`, `Audio_Spatial_and_Reverb.md`, `Engine_Wiring.md`, `Repo_Map.md`. Obsidian 1.11.0.
- Claude

## Added: sound materials for wall muffling (2026-10-23)

- The Physics component has a new **Sound Material** (Static bodies; Inspector > Physics > Sound, with a line saying what it does): Default, Wood, Plaster, Glass, Metal, Brick, Concrete, Stone, Fabric, Foliage, or Custom with its own Sound Block / Sound Dullness. Saved by name; older records are Default (the previous behaviour, `Audio.WallOcclusion`).
- Each material stops a share of the sound (Block: concrete 0.9, brick 0.8, metal 0.7, wood 0.45, glass 0.4, fabric 0.15...) and takes a share of the treble on top (Dullness: concrete 0.85, wood 0.6, glass 0.3, metal 0.25...), so concrete gives a dull thump, wood a muffled voice, glass and metal stay brighter. `AudioOcclusion.Trace` multiplies what gets through each wall along the 3 rays and averages the rays (`AcousticPath`); `AudioManager` sends block to `set3DOcclusion` and dullness to `setLowPassGain`, both eased. `AudioComponent.Emitter` now has `Dullness`.
- AudioTest: room walls got materials (Hut and Concert Hall Wood, Bathroom Plaster, Padded Booth Fabric, Sewer Tunnel Concrete); at the Walls station **M** cycles the free wall's material and recolours it; the HUD shows % quieter, % duller and the material.
- Checks: material ordering, concrete/wood/custom paths through BEPU walls, walls in a row, saving, the sample's concrete + wood path. Docs: `Audio_Spatial_and_Reverb.md` (material table), `Audio_Architecture.md`, `Engine_Wiring.md`, `Repo_Map.md`, `ISSUES.md`. Obsidian 1.10.0; Editor 1.9.0.
- Claude

## Added: wall muffling and Doppler for 3D sounds (2026-10-23)

- **Wall muffling**: new `Engine/Recources/AudioOcclusion.cs`. Each frame `AudioManager.UpdateListener` casts 3 rays (to the sound and 0.6 m either side, averaged, so doorways blend) from the camera to every playing 3D sound against the static colliders (`ScenePhysics.RaycastStatic`); each gameobject passed through is one wall (the sound's own gameobject never counts, max 3). Occlusion `1 - 0.4^walls` x the sound's Wall Muffling, eased ~0.15 s, goes to FMOD `set3DOcclusion` (reverb path half), which with `CHANNEL_LOWPASS` makes it quieter and duller. `Audio.WallOcclusion` (default 0.6 per wall). Works in Edit too.
- **Doppler**: listener and emitter velocities from smoothed position changes (`UpdateListener` now takes `dt`), passed to FMOD (340 m/s, metres). Jumps faster than 120 m/s are treated as teleports. All 3D channels are tracked now (fixed-position ones too).
- Audio component: new **Walls** (Wall Muffling 0..1, default 1) and **Doppler** (0..5, default 1) settings, inspector sliders, saved; `AudioComponent.Emitter` (position, velocity, walls, muffling). `ScriptSound.DopplerLevel` / `WallMuffling`; `Audio.ListenerVelocity`; `AudioManager.SetEmitter` / `TryGetEmitter`. Script `PlaySound3D` sounds ignore their own gameobject's colliders.
- AudioTest scene: room walls now have Static colliders; new **Walls** station (key 6: radio in a closed hut with a side door behind a free wall: 2 / 1 / 0 walls) and **Doppler** station (key 5: key 4 starts an engine sound racing past at 35 m/s, [ ] speed, HUD shows the expected pitch). New sound `Content/Audio/Test/engine_loop.wav`. Fixed a 2D position in the generator.
- Checks (`AudioChecks`): wall counting against BEPU statics (mesh walls count once, own gameobject, dynamic bodies, over the top, door-edge blend), occlusion curve, Doppler pitch readout, new component fields, the sample hut's 2 / 1 / 0 walls from the scene's own colliders. How it sounds still needs a listen.
- Docs: `Audio_Spatial_and_Reverb.md`, `Audio_Architecture.md`, `Engine_Wiring.md`, `Repo_Map.md`, `ISSUES.md`. Obsidian 1.9.0; Editor 1.8.0.
- Claude

## Added: Reverb Zones, stereo/distance settings on the Audio component, AudioTest scene (2026-10-23)

- Fixed: 3D sounds had left and right swapped. FMOD defaults to a left-handed world; `AudioManager.Initialize` now starts it with `FMOD.INITFLAGS._3D_RIGHTHANDED` (plus FmodForFoxes' default low-pass/distance-filter flags).
- New **Reverb Zone** component (`Engine/Components/ReverbZoneComponent.cs`, type id `reverb-zone`, Anvil inspector with preset list): an FMOD reverb preset (Room, Bathroom, Concert Hall, Cave, Sewer Pipe, Underwater, ... 23 in all) inside the gameobject's box, or everywhere with Infinite. Blend Distance fades it in outside the box, Weight, Priority (ties: smaller box wins, so nested rooms just work), Decay Scale and Wet Level (dB) tune it. The mesh is hidden like the other volumes. `AudioManager.UpdateListener(camera, entities)` evaluates the zones around the listener each frame (edit mode too) and sets FMOD reverb instance 0 when it changes; outside every zone the reverb is off. `ReverbZoneComponent.ActiveZones`, `Audio.Reverb`, `Audio.IsAvailable` for scripts.
- **Audio component**: new Pitch, Stereo Pan, Reverb (send), Rolloff (`AudioRolloff`: Inverse / Linear / LinearSquare / InverseTapered), Spatial (3D level) and Spread, in the inspector and saved. Defaults keep the old sound (Inverse rolloff, fully 3D). `PlaySound`/`PlaySound3D`/`PlayMusic` now start paused and take an optional `configure` callback so these settings apply before the first audible frame. Music never goes into the reverb. `ScriptSound` gets `Pan` and `ReverbSend`.
- New sample **`Scenes/AudioTest.obsc`** (added to the scene list) with the `audio-test` script (`Content/Scripts/AudioTestSceneScript.cs`) and HUD (`UI/AudioTest`): Stereo station (2D left/right check, 2D pan sweep, 3D emitter orbiting the listener), Distance station (beacon with posts at min/10 m/max, R cycles the rolloff, T shuttles it, HUD shows the expected volume), Reverb rooms (Bathroom, Concert Hall with a nested Padded Booth, Sewer Tunnel; F claps, C toggles the rooms' echo emitters). Keys 7/8/9 jump between stations. Generated by `Tools/Scripts/generate_audio_test_scene.py`; sounds `Content/Audio/Test/clap.wav`, `pulse_loop.wav`, `stereo_check.wav` by `Tools/Scripts/generate_audio_test_sounds.py`.
- Checks: new `Tests/Components/AudioChecks.cs` (`--audio`, also in the full run): zone blending, nesting, priority, infinite/disabled zones, inspector edits, saving, older Audio records, rolloff readout, the sample scene. Full component suite passes. The sound itself (pan direction, reverb) still needs a listen; FMOD 2.02.37 starts with the new flag (log: MATCH).
- Docs: new `Docs/markdown/Audio_Spatial_and_Reverb.md`; `Audio_Architecture.md`, `Engine_Wiring.md`, `Repo_Map.md`, `ISSUES.md`.
- Obsidian 1.8.0; Editor 1.7.0.
- Claude

## Added: crash handler for the engine and Anvil exes (2026-10-22)

- New `Engine/Logic/CrashHandler.cs`, installed at the top of `Engine/Program.cs` and `Editor/Anvil/Program.cs`. Catches unhandled exceptions on any thread, unobserved task exceptions and WinForms window-proc exceptions (no more WinForms continue/quit dialog). A fatal crash writes `%LOCALAPPDATA%/Obsidian/Crashes/<App>-crash-<time>.txt` (version, OS, runtime, memory, command line, exception, last 200 log lines) and a small minidump, keeps writing `crash.log` next to the exe, and shows a native error dialog that can open the crash folder. Keeps the newest 20 reports.
- Anvil: `MonoGameHost` now also writes a non-fatal report for each distinct exception swallowed from `RunOneFrame` or engine construction (max 10 per session), so editor-side errors aren't only in the log.
- `OBSIDIAN_NO_CRASH_DIALOG=1` or `--no-crash-dialog` turns the dialog off for automation. Checked with a throwaway exe that crashes on a worker thread (report + 2.5 MB dump written). Docs: `Engine_Wiring.md`, `ISSUES.md`.
- Obsidian 1.7.0; Editor 1.6.0.
- Claude

## Changed: Add Component plus button and dedicated Anvil log folders (2026-10-22)

- Replaced the Inspector's Add Component text button with the existing Lucide Plus icon in a compact button. Kept the component menu behavior, visibility, tooltip and accessible Add Component name.
- `EditorBridge.Log` now writes to `%LOCALAPPDATA%/Anvil/Logs/anvil-bridge.log`, with `%TEMP%/Anvil/Logs/anvil-bridge.log` as fallback. Both directories are created automatically; Console history and non-throwing file logging are preserved. Updated log location documentation and run-obsidian guidance.
- Obsidian 1.6.3; Editor 1.5.2.
- Codex

## Changed: generated normal maps get real brick/stone forms; new relief test scene (texgen pipeline version 6) (2026-10-22)

- Why generated normals looked flat: the `classic` estimator took height from luminance alone (brighter = higher), blurred 1.5 px. Against Poly Haven's real normals that correlated ~0 on bricks (light mortar between dark bricks came out *raised*) and turned photo colour noise into an even grain of bumps, with every edge capped at a 40 degree slope. Bricks and cobbles had no raised shape.
- `classic_pbr.py`: new `solid_phase` splits the surface into two colour phases (Lab 2-means) and treats the thinner, network-like one as the gap (mortar, joints, cracks) whatever its brightness. `structure_height` bevels the solid phase (blurred masks averaged, edges round off over ~16 px, wide faces stay flat). `height_and_structure` mixes it into the luminance height in proportion to a confidence (how cleanly the colours split, and whether one phase really is a network), so dirt/plaster/metal keep the old behaviour and flat inputs stay flat. Confident structure also strengthens the shape normal (`STRUCTURE_RELIEF`) and weakens the luminance grain (`STRUCTURE_GRAIN_CUT`). `MAX_SLOPE` 0.85 -> 1.3 so bevels can be steep. CHORD's derived height map uses it too.
- Measured on the Poly Haven references (slope correlation with the real normal map, x / y): Bricks 0.05 / 0.07 -> 0.45 / 0.44 (large-scale 0.13 -> 0.76), Cobblestone 0.44 / 0.51 -> 0.53 / 0.61, RockyDirt unchanged (~0.07, no gap network). Median/p90 slopes now close to the references.
- New `Scenes/NormalReliefTest.obsc` (light from the left) and `NormalReliefTest_Top.obsc` (from above), written by `Tools/TexGen/lab/generate_normal_relief_test.py`: a night-dark scene where each wall has its own grazing point light, so relief shows. Generated material (`MaterialLab.Target*` wall, cube, sphere) next to Poly Haven bricks as shipped and with the green channel inverted. The slabs show the texture upright.
- Normal map convention (PLAN task 0.2) settled with that scene: with light from above the DirectX bricks show lit tops and dark undersides, the inverted copy looks sunken. The engine reads DirectX / Y-, which texgen already writes.
- `PIPELINE_VERSION` / `MaterialGenerationId.PipelineVersion` = "6". Checks: new `test_joints_sink_whether_lighter_or_darker_than_the_bricks`, all `Tools/TexGen/tests` and component checks pass. Docs: `Generated_Materials.md`, `Engine_Wiring.md`, `ISSUES.md`, `PROGRESS.md`, `Repo_Map.md`. Obsidian 1.6.2.
- Claude

## Changed: generated materials get warm greys and less clean-cut contrast (texgen pipeline version 5) (2026-10-22)

- Why AI materials still didn't read as Source 2: measured against HLA crops and Poly Haven's delit photos, SDXL/CHORD paint greys (plaster, mortar) dead neutral or blue (Lab b* -0.5; HLA 6-12, photos 5-11) and put near-white plaster beside bright brick (large-scale log-luminance spread 0.45; lit HLA brick 0.24, photos 0.04-0.23). The style step only touched brightness and saturation.
- `styles/style.py`: new `warm_neutrals` (near-grey pixels warmed to the family's `neutral_warmth`, L* kept, already-warm albedos and black untouched) and `limit_macro_contrast` (soft cap at `macro_contrast`, fine detail kept), run for every backend before the brightness fit. `imageops.srgb_to_lab`/`lab_to_srgb`. `source2.json`: warmth brick/plaster 6, stone 5, ground 9, wood 10, concrete 2, tile 3; macro cap 0.25 (tile 0.45, wood 0.4); brick albedo band [70, 125] -> [65, 110] (Poly Haven Bricks 88, HLA 98).
- HLA brick CHORD run (seed 7): grey b* -0.5 -> 4.8, macro contrast 0.45 -> 0.23, luma 120 -> 105, no warnings; `classic` from the HLA crop unchanged. Captured in `Scenes/Source2MaterialTest.obsc` (`Tools/TexGen/cache/_shots/hla_brick_v5/`, import removed afterwards). Tried and reverted: keeping CHORD's roughness absolute (glossier brick, no extra variation).
- `PIPELINE_VERSION` / `MaterialGenerationId.PipelineVersion` = "5". Checks: `Tools/TexGen/tests/test_style.py` `Source2GradeTests`, `test_cli.py`; component checks pass. Docs: `D2_CALIBRATION.md`, `Generated_Materials.md`, `Engine_Wiring.md`, `ISSUES.md`. Obsidian 1.6.1.
- Claude

## Added: essential networking functions for scripts (2026-10-22)

- Added `Engine.Networking`: transport-independent `NetworkSession`, lazy `SteamNetworkTransport`, host/join/leave/invite, peer IDs/events/ping, named reliable or unreliable sequenced messages, explicit server/client RPC registration and authority checks, local network ticks, and host-written `NetworkVariable<T>` with late-join snapshots and dirty-state retries.
- Added bounded little-endian `NetworkWriter`/`NetworkReader`, built-in primitive/vector/quaternion variable codecs and custom codecs. Packets are capped at 1200 bytes and receive work at 256 packets/frame; malformed packets, stale sequenced messages and unauthorized variable/client-RPC senders are rejected.
- `ScriptBehaviour.CreateNetwork` polls before gameplay Update and releases its session during shutdown, including faulted scripts. Updated Multiplayer Test to use the scripting API and compatible-lobby key `obsidian-capsules-v2`. Steam receive now releases an entire native batch even when a callback throws and bounds receive work/payload allocation.
- Added deterministic in-memory integration checks (`Tests/Components --networking`) for serialization, authority, late joins, failed-send retries, sequencing/wraparound, receive/tick bounds and lifecycle cleanup. Usage and scope: `Docs/markdown/Networking_Scripting.md`; updated Steam/script/wiring docs and known networking limits. Obsidian 1.6.0; Editor unchanged.
- Codex

## Added: damaged material and edge texture for breakable glass (2026-10-22)

- Cracked glass no longer reuses the pane's material everywhere. Like Half-Life: Alyx's `m_hGlassMaterialDamaged` and `shatterglass_edge_uv_scale`, the panels and falling shards show a **damaged material**, and their broken edges an **edge material** with an edge texture along them (one repeat per 0.508 m = 0.05/in).
- Every shard is now a bevelled prism: a chipped bevel (Edge Width, 3 mm) runs along each crack on both faces, so the cracks read from the front. Sides on the pane's border keep the damaged material. New `GlassFracture.Inset` and `IsBorderEdge`.
- Built-in looks, painted once per device by `Engine/Physics/GlassTextures.cs` (no content files): the pane's material with fine crazing, faint scratches and frost; greenish, denser edge glass with hackle bands.
- `BreakableGlassComponent`: `DamagedMaterial`, `EdgeMaterial` (`.mat` asset paths, empty = built-in), `EdgeWidth`, `EdgeTextureSize`. Anvil Inspector > Breakable Glass > Broken Look (material dropdowns listing the project's material assets).
- Checks: `GlassChecks` (inset geometry, border edges, defaults, inspector edits, save round-trip). Checked visually with a crate dropped through a glass skylight in a temporary copy of CollisionTest. Docs: `Breakable_Glass.md`, `Engine_Wiring.md`, `Docs/Research/BreakableGlass/README.md`. Obsidian 1.5.3, Editor 1.5.1.
- Claude

## Changed: shorter CLAUDE.md and a cheaper run-obsidian skill (2026-10-22)

- **CLAUDE.md** 72.9 KB -> 5.2 KB: keeps the agent/test rules, project snapshot, quick commands, a short Core Files list, Project-Specific Rules and the end-of-session rules. The rest moved word for word into `Docs/Agent/`: `Repo_Map.md` (feature map), `Recipes.md` (change recipes), `Architecture.md` (runtime/renderer flow, asset pipeline), `Adding_Components.md`, `Blender.md`. Fixed the `Engine_Wiring.md` link (`Docs/markdown/Engine_Wiring.md`).
- **`run-obsidian` skill**: runs on Sonnet (`model: sonnet`), starts with a cheapest-path ladder (component checks -> headless `Engine.exe --shot` -> driving Anvil), asks for fewer screenshots/`find` calls and no subagents; removed the human-path section and two duplicate troubleshooting rows.
- Researcher/Tester agents point at `Docs/Agent/`; the Tester stops at the first check that answers the question. No code changed; README version unchanged (Obsidian 1.5.2).
- Claude

## Changed: generated materials follow the Source 2 look, fixed parallax, Source2MaterialTest scene (2026-10-21)

- **Texture generator, pipeline version 4** (`PIPELINE_VERSION` and `MaterialGenerationId.PipelineVersion` = "4"): per-family albedo brightness bands, clip and saturation caps in `styles/source2.json` (brick [70, 125] sRGB luma, concrete [85, 160], ...; the validator uses them too), highlights roll off instead of clipping (`compress_highlights`), masonry prompts ask for aged, muted surfaces and the negative prompt rejects stylised/oversaturated/clean ones. `classic`: an `--input-rgb` photo that doesn't tile is made tileable (`imageops.make_tileable`, `texgen.json` `source_made_tileable`) instead of being refused; contact shadows become shallow (`soften_shadows`) and normal slopes are capped (`limit_slope`). HLA brick test: CHORD albedo 148 -> 120 luma (HLA ~98), classic seam 10.1 -> 0.72, classic normal tilt p99 0.78 -> 0.54.
- **Fixed parallax**: `DrawTextureDisplacement` (`Gbuffer.fx`) computed the view direction from SV_POSITION (pixels) instead of the world position, smearing every material with a height map (generated materials, the Poly Haven references) in curved streaks across the screen.
- **New scene `Scenes/Source2MaterialTest.obsc`** (`Tools/TexGen/lab/generate_source2_material_test.py`): a 3 x 2 m wall of 1 m slabs lit softly and neutrally like the HLA screenshots, next to the Poly Haven bricks, 18 % grey/white cards and a chrome sphere. `Tools/TexGen/lab/compare_source2_look.py` compares a generated albedo with HLA screenshot crops (brick, plaster, wood, concrete, tile, checker) and writes a side-by-side image.
- `LookDevCapture --tiling <t>`: overrides the tiling of the `MaterialLab.Target*` gameobjects so each lab slab repeats the texture exactly once.
- Checks: `Tools/TexGen/tests/test_style.py` `Source2LookTests`, `test_cli.py` (photos are made tileable), `TexGenChecks.Pipeline.cs` (version 4 id). Docs: `Generated_Materials.md`, `Engine_Wiring.md`, `D2_CALIBRATION.md`, `PROGRESS.md`, `ISSUES.md`. Obsidian 1.5.2.
- Claude

## Tested: generated materials against a Half-Life: Alyx screenshot (2026-10-21)

- Cropped the brick wall of `Docs/Research/Source2Look/screenshots/Captura de ecrã 2026-10-17 202630.png` and ran it through `classic` (`--input-rgb`) and a matching prompt through `sdxl_chord`, then captured both in `Scenes/MaterialLab.obsc` next to Poly_Bricks (overview + cube close-up; shots in `Tools/TexGen/cache/_shots/hla_brick/`, imports removed afterwards).
- Result: `classic` keeps HLA's colour but over-carves the photo's contact shadows and doesn't tile; `sdxl_chord` tiles but is ~2.5x too bright and too vivid to read as Source 2. The style has no per-family albedo target; proposal in `Docs/Research/AiTextures/D2_CALIBRATION.md` > Source 2 look check (not applied). No code changed; README version unchanged (Obsidian 1.5.1).
- Claude

## Added: CHORD backend for the texture generator (2026-10-21)

Phase E2 of `Docs/Research/AiTextures/PLAN.md` (the CHORD license, research-only, was accepted by the user).

- **`sdxl_chord` backend** (`Tools/TexGen/texgen/backends/chord_pbr.py`): the SDXL image goes through CHORD (single-step diffusion, base colour / normal / roughness / metalness), wrapped 128 px around the border so the maps tile; height comes from the albedo; the `source2` style applies afterwards. Offline: the Stable Diffusion 2.1 configs come from `third_party/chord/sd21` and the weights from `third_party/chord/weights` (CHORD's default config key points at a repository that no longer exists). The checkpoint's transformers 4.x key names are translated for the installed 5.x.
- CHORD writes DirectX / Y- normals (checked against Poly Haven's maps). Against them its roughness follows the real one far better than the classic estimator (Cobblestone correlation 0.81 vs ~0) and its normals are softer.
- `texgen check --backend sdxl_chord` checks the packages (omegaconf, torchvision, imageio), the CHORD files and CUDA. Setup in `Docs/markdown/Generated_Materials.md`.
- The "unavailable backend" checks (`test_cli.py`, `TexGenChecks.Pipeline.cs`, `TexGenMcpChecks.cs`) now skip where the GPU backends are installed.
- Claude

## Added: Stable Diffusion backend for the texture generator and pipeline version 3 (2026-10-21)

Phase E1 of `Docs/Research/AiTextures/PLAN.md`, plus the metal calibration of phase D.

- **`sdxl_classic` backend** (`Tools/TexGen/texgen/backends/sdxl_rgb.py`): SDXL through diffusers from `Tools/TexGen/models/sdxl`, offline (`local_files_only`), float16, DPM++ 2M, 25 steps, seeded; every Conv2d of the UNet and VAE pads circularly so the image tiles. Its prompts are the `source2` family and common suffixes; progress is reported per step. `texgen check` reports it ready when the packages, the weights and CUDA exist. Verified on an RTX 3060 with SDXL base 1.0 (fp16): "red brick wall" tiles (seam score 0.37, no style warnings) and renders correctly in the MaterialLab; the loader uses `variant="fp16"` for fp16-only folders and `check` now requires `model_index.json`. Setup steps are in `Docs/markdown/Generated_Materials.md`. `sdxl_chord` stays unavailable until the CHORD license is decided (E2).
- **Pipeline version 3**: the classic estimator's height now follows the input's contrast (`HEIGHT_REFERENCE_STD`), so a nearly flat photo (polished steel) no longer turns into bumps (Metal063 normal tilt 0.54 -> 0.18; the reference is 0.006); the `metal` roughness floor drops from 0.2 to 0.08. Version 2 (earlier today) had lowered the normal strengths and the stone/ground roughness. `PIPELINE_VERSION` and `MaterialGenerationId.PipelineVersion` are "3", so older cache entries aren't reused.
- Checks: `Tools/TexGen/tests/test_sdxl.py`, a flat-input estimator test; the id vectors in `TexGenChecks.Pipeline.cs` pin version 1 where they were computed.
- Docs: `Generated_Materials.md`, `D2_CALIBRATION.md`, `PROGRESS.md`, `ISSUES.md`. README versions unchanged (Obsidian 1.5.1).
- Claude

## Added: MaterialLab scene and a calibration of the texture generator (2026-10-21)

Phase D of the AI texture generator (`Docs/Research/AiTextures/PLAN.md`).

- **`Content/Scenes/MaterialLab.obsc`** (generated by `Tools/TexGen/lab/generate_material_lab.py`): a floor of 16 one-metre slabs (so tiling seams show), a cube and a sphere, a neutral grey (0.5 linear) and a chrome reference sphere, a sun, a side point light and a reflection probe. Everything named `MaterialLab.Target*` takes the material under test.
- `LookDevCapture`: `--material <.mat>` applies a material to the targets; `--import-generated <texgen cache folder>` imports a generated set through `GeneratedMaterialImporter` first. `--reference-mats` of the lab script writes `Materials/Reference/Poly_{Bricks,Cobblestone,RockyDirt}.mat` (CC0 Poly Haven sets already in Content).
- **Fix: `IsoSphere` had no tangents** (`GenerateTangentFrames=False` in `Content.mgcb`), so any material with a normal map on a sphere crashed the renderer ("vertex declaration does not include all the elements required"). It is now built with tangent frames.
- `Tools/TexGen/lab/calibrate_references.py` + `Docs/Research/AiTextures/D2_CALIBRATION.md`: the `classic` backend against the references. Albedo is preserved and the DirectX / Y- normal convention matches the references; generated normals are 2-3x too strong and stone/dirt roughness too high. The adjustments were then applied to `source2.json` (normal strength about 1.0/0.9, lower stone/ground roughness) and the pipeline version is now 2 (`PIPELINE_VERSION` and `MaterialGenerationId.PipelineVersion`; the id test vectors pin version 1 explicitly), which also makes old cache entries unusable; mean normal tilt dropped from 0.50-0.76 to 0.29-0.52 against 0.16-0.37 in the references.
- README versions: Obsidian 1.5.1, Editor 1.5.0.
- Claude

## Added: Generate Material in Anvil and the materials_generate MCP tool (2026-10-21)

Phase C of the AI texture generator (`Docs/Research/AiTextures/PLAN.md`): generated materials can now be made from the editor and from an assistant.

- **Generate Material dialog** (`GenerateMaterialViewModel`, `Views/GenerateMaterialWindow`): Assets right-click > **Generate Material...** and GameObject > **Generate Material for Selection...** (the imported material is also applied to the selection).
  - Prompt, Avoid, Seed (+ Random), Size, Backend, Family, Force dielectric, and **Use photo...** (classic backend). Backends and families come from `texgen check` / `texgen styles`: only the ones that work here are listed, and the dialog says why a backend isn't.
  - Runs `TexGenRunner` off the UI thread with a progress bar (stage + %), Cancel, and the style warnings; thumbnails of the generated maps are read from the cache folder, not through the engine.
  - **Regenerate** rolls a new seed; **Import** goes through `EnqueueImportGeneratedMaterial` and the dialog stays open, so one prompt gives several independent `.mat` files. Each import refreshes Assets and opens the material in the Inspector.
- **`materials_generate`** MCP tool (13 tools now): returns a pending operation at once; `editor_get_operation` reports `completed` with `material.materialPath`, `cacheId`, `fromCache` and the warnings, or `failed` with texgen's reason. Retries with the same `requestId` rejoin the job, a different payload under the same id is a `REQUEST_ID_CONFLICT`, at most two jobs run at once, and writes must be enabled. `EditorOperationStatus` gained an optional `Material`.
- `TexGenRunner.QueryAsync`, `CheckBackendsAsync` and `ListStylesAsync` run the short texgen commands.
- Docs: new `Docs/markdown/Generated_Materials.md`; `Editor_MCP.md`; `Engine_Wiring.md`; CLAUDE.md repo map and recipe. README versions: Obsidian 1.5.0, Editor 1.5.0.
- Checks: `Tests/Components/TexGenMcpChecks.cs` (read-only refusal, argument validation, completion with the real generator, cache reuse, retries, conflicts, an unavailable backend, unknown operation); the MCP client check now expects 13 tools. The dialog was driven in Anvil: generate with the `fake` backend, thumbnails, Import (mgcb build, `.xnb` copied, `.mat` opened in the Inspector) and the material on a cube.
- Claude

## Added: AI texture generator, phase B: runner, importer and bridge (2026-10-21)

The engine side of generated materials (`Docs/Research/AiTextures/PLAN.md` B1-B4). Anvil's dialog and the MCP tool are phase C.

- New `Engine/Recources/TextureGeneration/`:
  - `MaterialGenerationId`: the material id (first 16 hex characters of SHA-256 of `v<pipeline>|backend|style|family|resolution|seed|dielectric|input hash|prompt|negative`), `PipelineVersion` (keep equal to `PIPELINE_VERSION` in `Tools/TexGen/texgen/__init__.py`) and the file-name `Slug`. Test vectors come from Python's `hashlib`.
  - `TexGenProtocol`: parses texgen's JSON lines (`Progress`, `Warning`, `Done`, `Error`; anything else is `Unknown`).
  - `TexGenSettings`: reads `Tools/TexGen/texgen.json` (python, cache folder, default backend, timeout); a missing or damaged file gives the defaults.
  - `TexGenRunner.GenerateAsync`: runs `python -m texgen generate` off the game thread, reports events, kills the process tree on cancel or timeout, and returns an existing valid `cache/<id>` without running Python. Errors carry texgen's code and exit code (`python_missing` when the venv is absent).
  - `GeneratedMaterialSet`: reads and validates a cache folder (five maps, Metallic optional, `texgen.json` schema 1).
  - `GeneratedMaterialImporter`: copies the maps to `Content/Materials/Generated/<slug>_<id>/`, registers them with `ContentManifest.RegisterGeneratedTextures`, runs mgcb, copies the `.xnb` next to the exe and writes `Materials/Generated/<slug>_<id>.mat` (five texture slots, Metallic map only when the set has metal, tiling and shader type from the suggestion). A failed build rolls the manifest and the folder back; importing the same id twice doesn't duplicate entries.
- `IEditorBridge.EnqueueImportGeneratedMaterial(cacheDir, onCompleted, assignToId)`: imports on the game thread and optionally links the material to a gameobject (`MaterialAsset.Assign`).
- Checks: `Tests/Components/TexGenChecks.Pipeline.cs` (ids, protocol, settings, importer with a fake mgcb in a temporary Content folder, the real runner with the venv - generation, cache hit, unavailable backend, missing photo, cancel, missing Python - and the bridge).
- Docs: `Engine_Wiring.md`, CLAUDE.md repo map, `PROGRESS.md`. README version 1.4.2.
- Claude

## Added: AI texture generator, phases 0 and A (2026-10-21)

Groundwork for generating Source 2-style PBR material sets from a prompt (plan: `Docs/Research/AiTextures/PLAN.md`, progress: `PROGRESS.md`). Nothing is wired into Anvil yet (phases B and C).

- **`Tools/TexGen`**: a local Python generator (`python -m texgen generate|check|styles`), numpy + Pillow only, no network. stdout is JSON lines (`progress`/`warning`/`done`/`error`), exit codes 0 ok, 1 internal, 2 arguments, 3 model/dependency missing, 4 seam check failed, 5 `--strict` style validation failed.
  - Pipeline: RGB source -> classic PBR estimate (delighting, height, two-scale normals with reoriented blending, roughness from local contrast) -> `source2` style -> post-processing -> validation -> atomic write (`OUT.tmp` then rename).
  - Output per material: `<slug>_BaseColor/Normal/Roughness/AO/Height.png` (+ `_Metallic.png` only when some pixel is metal), `texgen.json` (schema 1) and `_debug/` (`source_rgb.png`, `height16.png`, `validation.json`). Normals are DirectX / Y- by default (`--normal-convention`).
  - Backends: `fake` (periodic procedural noise, tileable by construction) and `classic` (`--input-rgb`); `sdxl_classic` / `sdxl_chord` are only reported by `check` (phase E).
  - `styles/source2.json`: 11 families (keyword auto-detection), roughness ranges, normal strength, tile scale, painted metal with a wear mask, saturation cap and luminance fitting. `validate.py` warns per broken rule (`albedo_too_dark`, `metal_albedo_dark`, `roughness_flat`, ...).
  - Seam check: the tile border's gradient against the 95th percentile of the other column/row gradients (the plan's mean-gradient ratio misfired on brick and tile joints).
- `ContentManifest.RegisterGeneratedTextures`: Content.mgcb entries for generated maps with `ColorKeyEnabled=False`, `PremultiplyAlpha=False`, mipmaps on. Anvil's own texture import is unchanged.
- Normal convention test (plan task 0.2): `Tools/TexGen/lab/generate_normal_convention_test.py` writes `Content/Scenes/NormalConventionTest.obsc` / `_B.obsc` (Bricks next to a green-inverted copy, `Bricks_Normal_FlipG.png` added to Content.mgcb). The captures were inconclusive (the sun barely shows), so DirectX stays the working default until a person confirms it.
- Checks: `Tests/Components/TexGenChecks.cs` (mgcb entries; `--graphics` builds a grayscale and an RGB PNG with the real mgcb: `.r` = 128 arrives, magenta stays opaque) and 48 Python `unittest`s (`Tools/TexGen/tests`).
- Docs: `Docs/Research/AiTextures/` (plan, progress, environment), `Engine_Wiring.md`, CLAUDE.md repo map. README version 1.4.1.
- `.gitignore`: `Tools/TexGen/{models,third_party,cache,.venv}/`, `texgen.json`, `__pycache__/`.
- Claude

## Added: Breakables: vases that smash, zombie heads that pop (2026-10-20)

- **Breakable component** (`breakable`). It breaks any closed model into real 3D pieces during Play: a vase knocked off a table, a pot that is shot, a zombie's head.
  - When Play starts, the model is cut into Pieces on a worker thread. The cuts are closed with caps in the Interior colour (clay, red flesh).
  - A hit above Impact Speed/Momentum (a Dynamic gameobject falling on the floor counts) or a script's `Break(...)` hides the gameobject, removes its collider and throws the pieces from the hit as physics bodies. They shrink away after Debris Lifetime (at most 200 in the scene).
  - Effects: Dust (puff and grit) or Blood (spray, mist, splats on the floor).
  - **Follow** a gameobject or one of its bones: the head rides on `mixamorig:Head`. When it breaks, **Collapse Bone** shrinks the character's own head away and **Ragdoll On Break** makes the body go limp.
  - Scripts: `Break()`, `Break(point, direction, force)`, `Break(hit, direction)`, `Restore()`, `IsBroken`, `PieceCount`, `IsReady`, `Broken` event.
- New engine files:
  - `Engine/Physics/MeshFracture.cs`: 3D Voronoi mesh fracture, plane clipping, caps with holes, both windings.
  - `Engine/Physics/FractureShatter.cs`: model readback, piece bodies and meshes, interior material, lifetime.
  - `Engine/Components/BreakableComponent.cs`.
  - `Engine/Animation/BoneCollapse.cs`: applied by the Animator, the Ragdoll and `BonePose` skinning.
  - `Engine/Particles/BreakBursts.cs`: `MainSceneLogic.BreakBursts`, drawn with the splash droplets.
- `ScenePhysics`: `CreateFracture`/`RemoveFracture`, contacts reach breakables from `UpdateTouches`, and a broken breakable has no collider. `BasicEntity`: `Fracture`, `CollapsedBones`, `PartMaterial`.
- New built-in models:
  - **Vase** (`Assets.Vase`, a 41 cm glazed vase with walls; `GameObjects/Vase/Source/generate_vase.cs`).
  - **Head** (`Assets.Head`, a 25 cm solid head, face towards -Y; `GameObjects/Head/Source/generate_head.cs`).
  - Both are in Content.mgcb and kept by Delete Project.
- Anvil: Breakable inspector (`BreakableComponentViewModel`, with a Follow drop slot), GameObject > Effects > **Breakable Vase** (also in the Hierarchy + menu).
- Sample `Content/Scenes/BreakableTest.obsc` (added to the scene list): a table and a high shelf of vases, big urns, and three Y Bot zombies with breakable heads. `CollisionTestPlayerScript` now shoots Breakables with Attack (up to 40 m) and has `Title`/`Intro` fields.
- Docs: `Docs/markdown/Breakables.md`, `Engine_Wiring.md` (BasicEntity fields, physics update, Breakables section, task row), CLAUDE.md repo map. README version 1.4.0. ISSUES: the Breakables limitations.
- Checks: new `Tests/Components/BreakableChecks.cs`:
  - closed pieces that add up to the mesh (box, hollow pot with ring caps, reversed winding), determinism;
  - bone collapse;
  - component, editor and save round trip;
  - Play: script break, pieces fall and vanish, Restore, a dropped vase breaks on the floor and a resting one doesn't, follow, Stop;
  - the sample scene.

  `GameObjectMenuChecks` counts the new menu entry. All 1614 component checks pass. `--graphics`: animation, bone and ragdoll skinning pass; the run stops at the known PauseChecks failure (ISSUES). Checked visually with `Engine.exe --scene ... --play --shot`: dropped vases burst into glazed shell shards, and a ball dropped on a walking zombie's head pops it in blood, collapses the head and ragdolls the body.

- Claude


## Changed: MainMenu scene shows the game (2026-10-20)

- `Content/Scenes/MainMenu.obsc` is now a showcase instead of the monolith ring: the player (Y Bot) dances to the new `GameObjects/Player/Silly Dancing.fbx` clip in a dark, closed, hazy room, backlit by a warm shadow-casting light that glows through a Fog Volume, with a front fill, a teal fill, a green neon tube, balloons, a beach ball, trash bags and a dim figure dancing slowly at the back. No sun.
- `MainMenuScript`: the camera sways slowly in front of the character (centre at its chest) instead of orbiting the ring; in the menus it aims left of it so it sits right of the menu column.
- `UI/MainMenu.css`: the title wordmark, rule, tagline and **Press any button** moved to the bottom left so they don't cover the character.
- Content pipeline: `Silly Dancing.fbx` added to `Content.mgcb` (SkinnedModelProcessor, Mixamo settings). `SkinnedModelProcessor` now builds **animation-only FBX files** (Mixamo "Without Skin"): with no skinned mesh the importer leaves the rig as plain nodes and the file used to build as a static model with no clips, so the topmost node the clips animate (`FbxAnimationReader.AnimatedNodes`) is turned into the skeleton (`PromoteAnimatedNodes`). Files with a skinned mesh build as before (Y Bot, Walking, Wolf: same bones and clips).
- Docs: `Scenes_and_Game_Flow.md` (MainMenu sample), `Skeletal_Animation.md` (animation-only files), `Engine_Wiring.md` (ContentPipeline row). README version 1.3.2.
- Checks: `GameFlowChecks` now checks the new scene (dancing player with the Silly Dancing source, shadowed backlight, fog volume, emissive neon, no sun); `AnimationChecks` counts 3 Player FBX entries. All 1579 component checks pass. Checked visually with `Engine.exe --scene Scenes/MainMenu.obsc --shot ... --play`.

- Claude


## Added: Bright sun for image skyboxes (2026-10-20)

- A 360° panorama skybox is an LDR image, so its sun was no brighter than a white cloud and never bloomed. Now, without the day/night cycle, the scene's brightest enabled directional light marks the sun: aim it from the panorama's sun and looking there blooms like looking at the real sun.
  - `DeferredEnvironmentMap.fx` `AddSkySun` (main view sky only, not captures): the image's near-white pixels in a cone around the light are boosted ×150 into HDR, plus a ×400 sun disc (dimmer where the image has cloud over it) and glare, tinted by the light's colour. Bloom and the tonemapper do the rest.
  - `EnvironmentSky.Apply` → `DeferredEnvironmentMapRenderModule.SetSkyboxSun` (direction, colour, strength, disc/cone sizes). Also applies to the default image sky.
  - New saved settings `EnvironmentSettings.SkyboxSunBrightness` (0–10, default 1, 0 = off) and `SkyboxSunSize` (0.25–4). Anvil: Environment > Skybox > **Sun glare** / **Sun size**.
- Docs: `Docs/markdown/Scene_Lighting_and_Fog.md`, `Engine_Wiring.md` (render steps 1 and 14). README version 1.3.1. ISSUES: no skybox sun in planar reflections/captures; thick fog hides it.
- Checks: all component checks pass; checked visually with `Engine.exe --scene Scenes/LookDev.obsc --shot` looking at the sun (with and without fog).

- Claude


## Added: Liquid in bottles, reverse engineered from Half-Life: Alyx (2026-10-19)

- **Liquid component** (`liquid`). A bottle, glass or jar shows liquid that stays level as it tilts, lies on its side or turns upside down, leans and lags when it moves, wobbles and ripples when shaken and settles over 20 s, with a meniscus, a water line, foam and bubbles. Runs in Edit (the gizmo sloshes it) and Play; held while paused. Visual only.
  - Like Alyx there is no fluid simulation: the liquid is a plane, and the container's own Forward Shaded glass shows it below the plane.
  - Scripts: `Fill`, `Agitate(speed)`, `Settle()`, `Agitation`, `FoamAmount`.
- New code:
  - `Engine/Physics/LiquidSlosh.cs`: Alyx's server code in Source units, with its convar defaults. A 10 Hz think turns the change of velocity + angular velocity into agitation and foam peaks (`pow(Δ, 0.6)`, additive power 10/1, max 5/200, linear decay over 20/30 s). The down direction is `normalize(gravity − velocity)`, eased 20 % per 0.1 s. The shader's per-instance part (a ~21 rad/s wobble of that direction, the surface height from the fill and the tilt) runs on the CPU.
  - `Engine/Physics/LiquidVolume.cs`: the fill tables (upright / on its side / upside down, 9 fills each). They're measured from the closed mesh's volume by plane clipping, where Alyx has artists type 3 heights per orientation.
  - `Engine/Components/LiquidComponent.cs` (+ `LiquidLook`), `TransformMatrix.Liquid`/`LiquidLook`, and `MainSceneLogic.Update` calls `LiquidComponent.UpdateAll`.
  - `Forward.fx` `UseLiquid` block: Alyx's ripple wave sum and meniscus, soft liquid edge, water line, foam band, rising bubbles. `MeshMaterialLibrary` draws liquid containers from the inside first (back faces show the liquid's top where the view ray crosses it). `ForwardRenderModule.SetLiquid`/`ApplyLiquidFaces`.
- Built-in **Bottle** model (`Content/GameObjects/Bottle/bottle.obj`, 0.30 m closed glass shell, made by `Source/generate_bottle.cs`; `Assets.Bottle` + `BottleGlassMaterial`). `Engine.csproj` no longer compiles `Content/GameObjects/**/Source/*.cs` (model generators). `ProjectReset` keeps the folder.
- Anvil: GameObject > Effects > **Liquid Bottle** (also in the Hierarchy "+" menu), Inspector template with colour pickers and a **Shake** button (`LiquidComponentViewModel`).
- Sample: `Content/Scenes/LiquidTest.obsc`, six bottles on a table: swung beer, tilted wine, knocked water, a potion poured empty and refilled, one on its side, one upside down. Moved by `Content/Scripts/LiquidTestScript.cs` (**Liquid Test**: Swing / Jolt / Pour).
- Research (`Docs/Research/BottleLiquid/README.md` + `evidence/`): `server.dll` strings and `prop_liquid_*` convar defaults; the disassembled think (`0x1809DC010`) and down-direction routine (`0x1809D94B0`, 8-bit encoding into the render colour's alpha); the liquid materials (`vr_simple_liquid`, `g_vLiquidLevel*MinMidMax`); and the DXBC of the `vr_simple_liquid` vertex and pixel shaders. Done with the project's `re_tool` (Ghidra can't finish `server.dll` in time).
- Docs: `Docs/markdown/Bottle_Liquid.md`, `Engine_Wiring.md` (frame update, components, forward draw, recipes) and the CLAUDE.md map. README version 1.3.0. ISSUES: the 1 m near plane clips close-up bottles; liquid limits.
- Checks: `Tests/Components/LiquidChecks.cs` (`-- --liquid` runs them alone) covers the volume tables (box and the real bottle.obj, which is closed with outward faces, 1.01 l), the agitation/foam/down rules, pause, Settle, lying on its side, empty, the component through the bridge and inspector, save/load of colours, cloning and the sample. `GameObjectMenuChecks` covers the new menu entry. All 1569 component checks pass. Checked visually with `Engine.exe --scene Scenes/LiquidTest.obsc --shot` in Edit and Play.

- Claude


## Added: Breakable glass, reverse engineered from Half-Life: Alyx (2026-10-19)

- **Breakable Glass component** (`breakable-glass`). A flat gameobject cracks, punches holes and drops shards like Half-Life: Alyx's `func_shatterglass`.
  - The first hit cracks the pane into Voronoi panels on Valve's jittered grid: 0.381 m cells, sites moved a quarter cell and jittered ±0.49 cells.
  - Each hit splits the panels it touches into radial pieces. The hole's pieces fly off as physics shards, and panels no longer joined to the frame fall.
  - Bodies above Impact Speed/Momentum break it and carry on through. Scripts call `Shatter(point, direction, GlassStress.Ballistic/Blunt/Explosive)`, `Restore()` and the `Shattered` event.
  - Shards use the gameobject's material (texture coordinates fitted to its front face). They live 15 s, with at most 150 in the scene.
- New code: `Engine/Physics/GlassFracture.cs` (2D fracture math), `GlassShatter.cs` (meshes, frame colliders, debris bodies) and `Engine/Components/BreakableGlassComponent.cs`.
  - `ScenePhysics`: `CreateGlass`/`RemoveGlass`, owned static colliders, contact hits and collider replacement once cracked.
  - `BasicEntity.Glass`/`DrawMaterial`.
  - `PhysicsSystem.TryCreateHull` now rejects sliver hulls whose centre is non-finite (they crashed BEPU's broad phase).
- Anvil: Inspector template and `BreakableGlassComponentViewModel`.
- Sample: a window station in `CollisionTest.obsc` (a framed 2.4 x 2 m pane and a small fine-cracking pane). `CollisionTestPlayerScript` shoots Breakable Glass with **Attack**.
- Research: the REA MCP server timed out, so `server.dll`/`client.dll` were analysed with the project's `re_tool`: strings, convar defaults, and the disassembly of the crack and hit-test functions. Findings are in `Docs/Research/BreakableGlass/README.md` (`hlvr.exe` itself is only the launcher).
- Docs: `Docs/markdown/Breakable_Glass.md`, `Engine_Wiring.md` (physics flow, entity state, component order) and the CLAUDE.md map. README version 1.2.0.
- Checks: `Tests/Components/GlassChecks.cs` covers the crack pattern, the fracture, the support check, the component/editor/save, and Play (a script shot, rays through the hole, debris lifetime, Restore, a slow crate that bounces and a fast crate that breaks through, Stop) plus the sample. All 1543 component checks pass. Checked visually with `Engine.exe --play --shot` (a crate dropped through a glass table).

- Claude

## Added: Ground mist in the weather and raindrops on surfaces (2026-10-19)

- **Ground mist.** Rain now raises a low mist that lies on the ground and thins out with height. A sandstorm drags orange dust along the ground, and snow raises a thin pale mist. Wind-blown banks of noise break it into patches that drift with the wind.
  - New `GroundFog` technique in `Weather.fx`. It marches each view ray (12 jittered steps) through the layer below 4.5 × the fog height, up to the G-buffer depth, and is lit like the haze. `WeatherRenderModule` draws it between the haze and the particles.
  - The mist rises over about 12 s and clears over about 30 s after the weather stops (`SurfaceWetness.GroundFog`/`GroundFogColor`), so it is also drawn after the weather is set to None.
  - The wind drift wraps every 2000 m, where the noise repeats exactly, so it never jumps.
- **Raindrops on surfaces.** In the rain, every material gets a wet sheen, two sizes of beads that land, sit and evaporate, and drips that run down walls leaving a glossy trail. Undersides stay dry.
  - New `ApplyRainDrops` in `Gbuffer.fx`. Drops are placed in world space and fade out below about 2 pixels so they don't shimmer.
  - Strength is `SurfaceWetness.Drops`: about 4 s to build up, about 25 s to dry. Wet Surface keeps its puddles instead. Emissive and hologram materials are left alone.
- Settings:
  - `WeatherProfile.GroundFog`/`GroundFogColor`/`SurfaceDrops` per weather type.
  - `EnvironmentSettings.GroundFog` (0.6), `GroundFogHeight` (1.2 m), `GroundFogBase` (Z 0) and `SurfaceDrops` (1), clamped on load.
  - `MaterialComponent.RainDrops`/`MaterialEffect.RainDrops` (on by default; saved, cloned and part of material assets).
- Anvil: Environment > Weather has new **Ground Fog**, **Fog Height**, **Fog Base Z** and **Rain Drops** controls. The Material component has a **Rain Drops** checkbox (hidden for Wet Surface).
- Docs: `Weather.md` (Ground mist and Raindrops sections, settings, drawing, limitations, code map), `Material_Component.md` (Rain drops), `Engine_Wiring.md` (G-buffer and weather rows), the CLAUDE.md weather entry. README version 1.1.0.
- Checks: `WetSurfaceChecks` covers the mist/drop targets per weather, easing and lingering, clamping, and saving Rain Drops. Component checks pass, and the `--graphics` weather and wet-surface checks pass.
  - The `--graphics` run then stops at an unrelated pause menu check (see ISSUES.md).
  - Checked visually with `Engine.exe --scene Scenes/WeatherTest.obsc --shot`. That found and fixed a horizontal seam at the horizon: the drift had been scaled by height.

- Claude

## Changed: Debug Console logging and MCP status logs (2026-10-19)

- Connected the existing `ScriptBehaviour.Log(message)` and `EditorBridge.Log(message)` functions to Anvil's Console, retaining timestamps and a bounded, thread-safe history. Debug builds also write to the debugger; file logging remains available in standalone and Release builds.
- Added automatic MCP startup, shutdown, failure and first authenticated client activity logs. Added **Log Status** in the MCP panel to report listener state, automation state, bridge attachment, access mode and endpoint without credentials.
- Kept Console/history sizes bounded, prevented cleared pending logs from returning, and stopped Console polling on window close.
- Added integration checks for script/Console logging, concurrent messages, bounded history, MCP lifecycle state and credential omission; documented logging in the script, MCP and engine wiring guides.
- Validation: the MCP integration suite passes (`Tests/Components --mcp`), including the new logging checks; the run compiled Engine, Vista and Anvil using cached packages and the cached MGCB executable.

- Codex

## Added: Planar reflections for glass, and a camera body to test them (2026-10-19)

- The LookDev glass pane reflected the global cubemap captured at the scene's centre. It showed spheres and a room edge that aren't in front of it, and never anything nearby or moving. That pane tests sun, shadows and fog on forward glass, so it is unchanged. A new **Mirror Glass Pane** reflects correctly.
- New **Planar Reflection** component (`planar-reflection`, `Engine/Components/PlanarReflectionComponent.cs`; Inspector: Resolution, Render Dist.). It goes on a flat Forward Shaded gameobject, whose face across its thinnest side is the mirror.
- `PlanarReflectionRenderModule` runs before Compose:
  - Picks the nearest 2 visible panes.
  - Draws the opaque scene mirrored about each one through `Forward.fx` (new `ReflectionPass`: lit like the forward pass and clipped to the camera's side of the pane) into a mip-mapped `HalfVector4` target.
  - Fills the empty pixels with the background sky (new `PlanarSky` technique).
- The glass uses that image as its specular reflection at its screen position, blurred by roughness, instead of the probes. Under the procedural day/night sky, empty pixels keep the probes.
- `MeshMaterialLibrary` has a new `RenderType.Reflection`. It culls per instance (`ReflectionCull`) and flips the winding. `TransformMatrix.PlanarReflection` carries the image to the forward pass. `Renderer.ForwardContext` builds the forward context for both passes. `DeferredEnvironmentMapRenderModule.BackgroundSkyCube/BackgroundSkyMap` expose the sky.
- Two bugs found while building it:
  - Leaving a depth-writing state after the extra pass stopped `ReconstructDepth` from writing depth, so every forward pixel was rejected. The module now saves and restores the device state.
  - A mirror image still bound as the forward effect's texture was wiped when drawn into. The texture is now unset around both passes.
- New **Camera Body** script (`camera-body`, `Content/Scripts/CameraBodyScript.cs`). In Play, a character gameobject stands under the camera, turned the way it looks, and plays Idle/Walk/Run by speed.
- LookDev: added Mirror Glass Wall, Mirror Glass Pane (Planar Reflection, no shadow) and an animated Player Body Y Bot (IDs 54-56; existing IDs and baked data unchanged), plus the Camera Body script on Main Camera. `generate_lookdev.py` writes the same objects. `lookdev_views.sh` captures `mirror` and `mirror_play`.
- Anvil: `PlanarReflectionComponentViewModel` and its Inspector template.
- Docs: `Source2_Look.md` (Planar reflections section, table, code map), `Engine_Wiring.md` (components, pass 14b, forward pass, render types, module list) and a CLAUDE.md recipe.
- Validation:
  - The solution builds.
  - All component checks pass. The LookDev check now expects 56 gameobjects plus the mirror, body and camera script.
  - The `--forward-graphics` checks pass, and the new forward-shader parameter check passes under `--graphics`. That run still stops at the pre-existing `PauseChecks` failure.
  - Before/after captures confirmed the mirror in Edit and Play, and the original glass and overview are unchanged.
- Not in mirror images: decals, SSAO, emissive glow, normal maps, fog, other glass and particles. Opaque deferred mirrors (non-glass) don't use it.

- Claude

## Changed: Repository script organization and folder guide (2026-10-19)

- Moved all five root-level scripts into `Tools/Scripts/` and adjusted repository-root resolution so project paths and default build outputs keep working.
- Fixed the bootstrap script's `necho`/`ndotnet` typos and made it restore/build `Engine.slnx` from the checkout root.
- Added a README repository tree, folder descriptions and a script reference; updated setup, cleanup, MCP and engine wiring instructions to use the new locations.

- Codex

## Added: Lightmaps, Source 2 look phase 4.2 (2026-10-19)

- Added **Lightmap Static** and **Lightmap Scale** per gameobject (Inspector, saved, cloned, sent through `IEditorBridge.EnqueueSetLightmap`).
- Added **Baked Shadows** on point/spot/directional lights (saved, default on).
- Added a Lighting > **Lightmaps** section: Use/Bake lightmaps, Denoise, Texels/m, Max Size, Rays/Texel, Shadow Rays, AO Distance, Sun Angle.
- Bake Lighting now bakes the probes and then the lightmaps (`LightingSystem.Bake`):
  - UV2: authored TEXCOORD1 when a model has it, otherwise a per-model chart unwrap at bake time (`LightmapUnwrap`: axis classes, connected charts, self-overlap split, vertex splitting).
  - Packing: each gameobject packs its charts into a block, and the blocks go into pages.
  - Per texel (`LightmapBaker`): a cosine-weighted gather (sky, albedo × (direct + probe irradiance) at hits, emissive area lights), baked AO, the dominant direction (directional lightmap), and a 4-channel shadow mask.
  - The mask covers lights with Baked Shadows: the sun takes channel 0, point/spot lights are graph-coloured so overlapping lights never share a channel.
  - Then invalid-texel fill, edge-aware denoise and gutter dilation.
- Saved as `<scene>.lightmaps` (`LightmapData`, deflate-compressed), referenced by `LightingRecord.LightmapDataFile`, shipped by builds and listed by `EditorAutomation`.
- Runtime:
  - A new lightmap pass after the decals (`LightmapRenderModule`, `Shaders/Deferred/Lightmap.fx`) redraws lightmapped gameobjects with their UVs as a second vertex stream, depth-matched against the G-buffer in the shader. It writes `_renderTargetLightmap` and `_renderTargetShadowMask`.
  - `DeferredEnvironmentMap.fx` uses the lightmap instead of the probes and SSAO/SDF AO on those pixels; baked AO goes into specular occlusion, and reflection normalisation uses the lightmap irradiance.
  - `DeferredPointLight.fx` (`ShadeLight`) and `DeferredDirectionalLight.fx` multiply each light by its mask channel, on top of its shadow map. A light that moved since the bake loses its channel.
- Added the `Lightmap` and `ShadowMask` debug views. `GameStats.LightmappedMeshes` counts what the pass drew. `DebugScreen` render mode labels now cover every mode (the 3 newest ones were missing).
- LookDev: the floor (Scale 0.5), the checker, the dark room, the crate, the emissive panel and the glass wall are Lightmap Static. The scene was rebaked and saved: `LookDev.lightmaps` (~1 MB, 168k texels, 5.6 s bake) plus refreshed `.probes`, and the save also wrote `LookDev.reflections`. `generate_lookdev.py` sets the same flags.
- Docs:
  - New `Docs/markdown/Lightmaps.md`.
  - Updated `Source2_Look.md`, the Source2Look research README (4.2 marked done, with the differences from the plan), `Engine_Wiring.md` (module list, pass 9b, light and environment steps, target ownership) and the CLAUDE.md repo map/recipe.
- Not done:
  - UV2 isn't generated in the content pipeline.
  - HLA's per-texel light indices (R6).
  - Shadow masks for dynamic objects.
  - Lightmaps on forward/glass surfaces.
  - Seam stitching and automatic invalidation of stale bakes.
- Validation:
  - The solution builds, and all component checks pass, including the new `LightmapChecks` (unwrap, baker on a hand-built scene, channels, sidecar round trip, flags in the scene file and through the bridge, the LookDev bake).
  - The `--graphics` lightmap shader check passes. That run still stops at the pre-existing `PauseChecks` "the document is filled in" failure.
  - LookDev was captured before and after the bake, plus the `Lightmap`, `ShadowMask` and `AmbientOcclusion` views.
  - The new Anvil controls compile, but I didn't look at them in the running editor.

- Claude

## Changed: Source 2 look defaults recovered from Half-Life: Alyx (research R1–R7, 2026-10-19)

- Completed the reverse-engineering follow-ups R1–R7 in `Docs/Research/Source2Look/README.md` ("Research follow-ups: findings").
- Sources: HLA's `.vpost` profiles, `gameinfo.gi`, the FGDs, and the DXBC of the `post_process`, `tonemap_query`, `gaussian_bloom_blur`, `vr_simple` and `vr_aoproxy_splat` shaders. Also the ConVar registrations and the tonemap, cascade and normalisation code in `scenesystem.dll` and `materialsystem2.dll`.
- Evidence is in `evidence/followups/`, with hashes. The read-only extraction tool (ValveResourceFormat + Iced + D3DDisassemble) is in `re_tool/`.
- REA's native providers weren't available, so these are not REA Evidence records.
- Added the `Source2` tonemap curve: Hable's 8-parameter form on 2.8 × the exposed colour, normalised by H(2^white stops), with new `Filmic*` post settings.
- Added `Source2` exposure metering: the histogram median exposed as `Key / 2^ln(L)`.
- Added the `Source2` bloom threshold: a linear ramp on 0.3/0.59/0.11 luma.
- All three are exposed in Anvil's Post Processing window and in volume overrides.
- New defaults:
  - Exposure 0 EV.
  - Auto exposure −2 to +3 EV, adaptation 1.2 / 0.3 per second, no centre weight.
  - Bloom start 1.976, width 2.3655.
  - Cubemap normalisation max 32 / roughness begin 0.1, using HLA's cap formula.
  - Cascade split lambda 0.85.
  - Saved scenes keep their own Post values. `LookDev.obsc` now uses the HLA values.
- Not applied: HLA's ~25 m sun shadow distance, the Screen bloom blend, the AO cone LUT and lightmap packing. All are documented for later.
- Validation: the solution builds and all component checks pass, including new HLA default/serialization checks. LookDev was captured before and after.
- The `--graphics` run fails at `PauseChecks` ("the document is filled in"). It fails the same way on unmodified `dev`.

- Claude

## Added: MCP harness installer CLI (2026-10-18)

- Added `anvil-mcp`, an independent .NET 10 Windows console installer with an interactive multi-harness menu and flags for Claude Code, Cursor, Codex and VS Code. Added a source launcher and standalone executable publishing script.
- Added user/project scopes, private saved-token or environment-reference authentication, custom profile/settings paths, dry-run previews, explicit conflict replacement, idempotent reruns, protected backups and atomic per-file updates.
- Preserved unrelated JSONC/TOML settings and comments, rejected malformed configurations/concurrent changes, registered the tool in the solution, and documented installation and recovery in MCP/engine wiring docs.
- Validation: installer builds without warnings; all 37 isolated installer checks pass; the published self-contained executable passes help/dry-run smoke checks; PowerShell syntax, Markdown and patch formatting checks pass. Live harness settings were not changed.

- Codex

## Added: Claude Code and Codex MCP setup instructions (2026-10-18)

- Added PowerShell setup for Claude Code and Codex CLI, project JSON/user TOML examples, desktop/IDE token handling, connection checks, editing prompts and troubleshooting to `Docs/markdown/Editor_MCP.md`.
- Documented private token references, token rotation and port changes, and linked the client instructions from engine wiring.
- Validation: checked CLI options against installed Claude Code 2.1.220/Codex CLI 0.160.0 and official Anthropic/OpenAI documentation; checked Markdown structure and patch whitespace. Documentation only; client settings were not changed.

- Codex

## Added: Anvil editor MCP server (2026-10-18)

- Added an application-owned Streamable HTTP MCP host using the official C# SDK 2.2.0, with twelve tools for scene inspection, object transforms/creation, components, selection, save, Play/Stop and operation recovery.
- Added typed game-thread command completion, a bounded queue, scene generation checks, cancellation, retry deduplication and explicit errors. Shared object creation with existing editor commands and kept MCP dependencies outside standalone games.
- Added Window > MCP with enable/port controls, immediate read-only policy, user-local token storage, token rotation and recent command outcomes. The host validates credentials, Host/Origin headers, scene paths and request/result limits.
- Replaced the implementation plan with setup and usage guidance, registered it under the website's Editor topic, and updated engine wiring documentation.
- Validation: Anvil/component builds, the full component integration suite, focused MCP checks with a real SDK HTTP client, and patch whitespace checks pass. Checks cover save/reload, stale IDs, failed saves, retries, queue limits, cancellation, timeout recovery, shutdown and HTTP access/result limits.

- Codex

## Added: Editor MCP implementation guide (2026-10-18)

- Added `Docs/markdown/Editor_MCP.md` with a proposed local HTTP host, existing bridge integration points, command completion requirements, initial tool contracts, connection controls and an implementation/validation checklist.
- Linked the guide from the engine wiring documentation and distinguished planned MCP features from existing editor behavior.
- Validation: reviewed against editor/bridge source and official MCP documentation; checked local Markdown links and patch whitespace. Documentation only; no runtime changes.

- Codex

## Changed: Compact component help buttons (2026-10-17)

- Moved 23 long component and subsection descriptions into 19 question-mark buttons beside their headings, including physics, animation, probes, volumes, cloth, NPCs, LOD, particles and material shader guidance.
- Added a reusable help button with wrapped tooltip text on hover or click, keyboard activation, Escape/focus dismissal and accessible help text. Help clicks are handled separately from Expander header toggling; dynamic status and error messages remain visible.
- Updated the reflection probe help to describe saved cubemaps and updated the engine wiring documentation.
- Validation: Anvil builds with existing warnings; the updated XAML parses with all 19 help buttons; `git diff --check` passes.

- Codex

## Added: Project layers, tags and roles manager (2026-10-17)

- Connected the Layers toolbar button to a reusable **Layers, Tags & Roles** workspace panel with Add, Rename and Remove for custom entries, validation messages and locked system defaults. Existing built-in layers/tags and the Default/Water roles cannot be renamed, removed or unlocked through project JSON.
- Added an atomically saved project catalog in `Content/System/Classifications.json`, included in standalone output/publish and cleared on project reset. Inspector dropdowns now use this catalog, and tag/layer assignments are saved with gameobjects.
- Added stable classification IDs to scenes, prefabs and copies. Renaming keeps assignments across saved assets; deleting a custom entry returns its assignments to the category default. Preserved the built-in role API and Water behavior alongside custom role names.
- Added integration checks for management commands, protected defaults, validation, assignments, save/load, rename/delete, restart, prefabs, copies and failed writes. Updated usage and engine wiring documentation.
- Validation: component project builds, the full component suite passes, and `git diff --check` passes.

- Codex

## Fixed: Local shadows and cookies on forward materials (2026-10-17)

- Glass and other Forward Shaded materials now receive point/spot shadows from the shared shadow atlas, including PCF filtering, cube-face edge traversal, missing-tile fallback and distance fade.
- Added a cached atlas for multiple spotlight cookies, with world-space projection following each light's cone and rotation. Cookies and shadows affect both diffuse lighting and specular highlights, including fully clear glass. Cookie cells are capped at 512 texels, shared by duplicate textures, and rebuilt before scene rendering to preserve composed colour and depth.
- Added rendered GPU checks for all six point shadow faces, spot shadows, fade, disabled/unavailable shadows, multiple cookies, cache reuse, projection, rotation and clear-glass highlights. Added `--forward-graphics` for focused validation and updated forward rendering documentation.
- Validation: the component project and forward shader build; all 23 focused forward GPU checks, the full component suite, and `git diff --check` pass.

- Codex

## Fixed: Persist reflection probe cubemaps with scenes (2026-10-17)

- Scene Save and Save As now write filtered HDR reflection cubemaps, including all six faces and every mip, to a sibling `.reflections` file keyed by component instance ID. Standalone output and publish include these files.
- Restored probes upload their saved cubemaps before capture selection. New, moved, changed or manually refreshed probes still capture one per frame; missing or corrupt sidecars fall back to capture. Quaternion rounding during scene loading does not invalidate rotated probes.
- Added checks for scene round-trips, Save As, stale/removed/runtime probes, disabled probes, missing/corrupt data, cancellation, and GPU upload/readback without recapture. Updated reflection usage and engine wiring documentation.
- Validation: component project builds, the full component suite and reflection GPU checks pass, and `git diff --check` passes. The broader graphics suite reaches an unrelated pause-menu settings assertion in `PauseChecks.RunGraphics`.

- Codex

## Changed: Full-height workspace tabs and consistent section buttons (2026-10-17)

- Removed the tab strip's inset and stretched tabs and the + button through the toolbar height. Tabs now have a 100 px minimum width and 12 px labels.
- Gave Environment and World the same icon-and-label layout as Pipeline, using CloudSun and Globe icons with matching spacing and sizing.
- Updated the toolbar wiring documentation.
- Validation: Anvil builds successfully with existing warnings; both new icons are present in the installed icon library; `git diff --check` passes.

- Codex

## Changed: Workspace toolbar layout and closable tabs (2026-10-17)

- Moved workspace tabs to the left and Environment, World and Pipeline beside the right-hand toolbar icons.
- Added an X close button with a tooltip and accessible name to every tab. Closing a selected tab activates a neighbor; closing an inactive tab keeps the current workspace. The + menu can reopen every panel, including Engine, while preserving panel state and the engine host.
- Updated workspace lifecycle checks and the wiring documentation.
- Validation: Anvil builds successfully with existing warnings; all component checks pass, including tab closing and reopening; `git diff --check` passes.

- Codex

## Added: Real workspace panel tabs and add-panel menu (2026-10-16)

- Removed the three example tabs. The editor starts with Engine; the adjacent + menu opens Environment, World, Pipeline, Post Processing, Lighting, Input Devices or Steam as real workspace tabs.
- Reopening a panel selects its existing tab and preserves its controls and editor state. Tabs scroll horizontally as more panels are opened, with + remaining accessible.
- Moved the existing settings views into the shared workspace area and routed their toolbar, Inspector-header and Window-menu shortcuts to the same tab-opening command. The right-hand Inspector continues showing object selection or a material asset.
- Added the workspace tab model and panel catalog; updated panel-routing checks and the wiring documentation.
- Validation: Anvil builds successfully with existing warnings. All component checks pass, including opening every panel, reusing existing tabs, preserving the Inspector and scene selection, and returning to Engine. `git diff --check` passes.

- Codex

## Changed: Engine included in the workspace tabs (2026-10-16)

- Added Engine as the default tab beside Tab 1, Tab 2 and Tab 3. All four pages now share the full center content area; removed the workspace/game split and divider.
- Kept the native engine host attached while hidden so switching tabs preserves the running engine and scene. Hidden engine tabs stop forwarding key presses, release held host keys, suppress mouse/scroll input and skip keyboard-focus restoration.
- Updated the workspace layout and input wiring documentation.
- Validation: Anvil builds successfully with existing warnings. `dotnet run --project Tests/Components/Components.csproj --no-restore` passes all component checks, including the new hidden-viewport input and selection checks; `git diff --check` passes.

- Codex

## Changed: Workspace tabs docked above the game viewport (2026-10-16)

- Replaced separate tab windows with an embedded workspace panel between the viewport toolbar and the game. Each tab selects its own empty page, with Tab 1 visible initially.
- Added a draggable horizontal divider to resize the workspace and game areas; the game remains visible below the tabs.
- Removed `WorkspaceWindow` and its window-opening handlers. Updated the layout wiring documentation.
- Validation: Anvil builds successfully with existing warnings; `git diff --check` passes.

- Codex

## Added: Empty windows for workspace tabs (2026-10-16)

- Each toolbar tab now opens a separate empty, resizable, non-modal window using the editor theme. Selecting an already-open tab activates its window and restores it if minimized; closing a window allows it to be reopened from its tab.
- Windows belong to the main editor and close with it. No windows open automatically at startup. Keyboard tab selection and Enter/Space activation are supported.
- Added the shared `WorkspaceWindow` view and documented its tab/window lifecycle in `Docs/markdown/Engine_Wiring.md`.
- Validation: Anvil builds successfully with existing warnings; `git diff --check` passes.

- Codex

## Added: Empty viewport toolbar tabs (2026-10-16)

- Added three selectable placeholder tabs (Tab 1, Tab 2 and Tab 3) in the toolbar space between Pipeline and the viewport tool icons. The first tab is selected by default; tabs have an accent underline, hover and keyboard-focus states, with no content attached yet.
- Documented `ViewportTabs` and its local styles in `Docs/markdown/Engine_Wiring.md`.
- Validation: `dotnet build Editor/Anvil/Anvil.csproj --no-restore -v quiet` passes with existing warnings; `git diff --check` passes.

- Codex

## Changed: White debug stats and component header removal (2026-10-15)

- Changed the detailed viewport debug stats from orange to white, retaining the black text shadow.
- Replaced all 17 Remove Component body buttons with a compact X at the far right of the component header. The X uses the existing attachment-specific removal command, includes a tooltip and accessible name, and works while collapsed.
- Updated `Docs/markdown/Engine_Wiring.md` with the stats color and shared header button wiring.
- Validation: Engine and Anvil builds pass with existing warnings. An offscreen preview verifies the X button's header placement, attachment-specific command binding and independence from expansion and enablement while collapsed.

- Codex

## Changed: Subtle accent checkbox backgrounds (2026-10-15)

- Added an 18% opacity editor-accent background to checked and mixed checkboxes, keeping the fine accent mark and dark inset base. The fill follows the existing accent brush.
- Updated the wiring documentation. Validation: Anvil compilation and an isolated offscreen control preview pass. Output copying was disabled because the running editor locks the normal build output.

- Codex

## Changed: Reference-style Inspector checkboxes (2026-10-15)

- Refined main-window checkboxes to match the second reference: 12 px dark squares, nearly square corners, a subtle border and a fine blue accent tick. Checked and mixed states retain the dark inset background.
- Updated the Inspector theme wiring documentation. Validation: Anvil build and offscreen control preview.

- Codex

## Changed: Compact Inspector component headers (2026-10-15)

- Moved all 17 component Enabled toggles into the header, beside a left disclosure arrow, component icon and name. Components can be enabled while collapsed; clicking the checkbox and expanding the component work independently.
- Added compact square checkboxes with the editor's blue accent throughout the main window, including checked, unchecked, indeterminate, hover, keyboard focus and disabled states. Script components now include a script icon.
- Shared templates live in `Editor/Anvil/Themes/InspectorControls.axaml`; documented their wiring in `Docs/markdown/Engine_Wiring.md`.
- Validation: the Anvil build passes with existing warnings. An offscreen Avalonia preview verifies rendering, two-way enablement while collapsed, independent title/disclosure toggles and arrow states.

- Codex

## Fixed: OBJ model sources ignored by Git (2026-10-15)

- Expanded `.gitignore`'s capsule-only exception to OBJ model sources under `Engine/Content`, including `Cloth/cloth.obj` and `Tree/tree.obj`, so they can be tracked without force-adding. Compiler object files elsewhere and generated build directories remain ignored.
- Updated `Docs/markdown/Engine_Wiring.md` with the content source ignore rule.

- Codex

## Added: Source 2 (Half-Life: Alyx) look, phases 0–7 of the plan (2026-10-15)

Implements `Docs/Research/Source2Look/README.md` except lightmaps (4.2), the HLA reference captures (0.1) and the REA follow-ups R1–R7. Usage is in the new `Docs/markdown/Source2_Look.md`; the plan's README now has a status table.

- **Look-dev (phase 0):** new `Content/Scenes/LookDev.obsc` + baked `LookDev.probes`, generated by `Docs/Research/Source2Look/lookdev/generate_lookdev.py`: plastic roughness row, gold/copper/chrome/iron, colour checker, a dark room with a doorway, flashlight cookie, tube light, reflection probe, detail probe volume and emissive panel, a glass pane, Y Bot and the Dragon with AO proxies. Standalone capture mode `Engine.exe --scene ... --shot out.png [--camera] [--frames] [--size] [--rendermode] [--play] [--bake [--save]] [--set g_x=v]` (`Engine/Logic/LookDevCapture.cs`) and `.claude/skills/run-obsidian/lookdev.sh` / `lookdev_views.sh`. Post settings are saved per scene (`EnvironmentSettings.Post`, `Engine/Logic/PostProcessSettings.cs`). New debug views `IndirectDiffuse`, `AmbientOcclusion`, `ShadowCascades` (`Shaders/Editor/DebugView.fx`).
- **Shading (phase 1):** one PBR block in `Common/helper.fx` used by every light shader: F0 tinted by albedo for metals, Lambert diffuse × (1 - F), GGX specular, specular occlusion. AO (SSAO, a new material **Ambient Occlusion** map in albedo alpha, AO proxies) now only darkens indirect light: the environment pass writes indirect diffuse into a new `_renderTargetIndirect`, and compose no longer multiplies the whole frame by SSAO. The Wet Surface flag moved to material type 7.
- **Post (phases 1, 5):** tonemap curves (Hejl, ACES, Hable, Reinhard, Linear), exact sRGB, saturation/contrast/colour filter/vignette; bright-pixel eye adaptation (64-bin GPU histogram, Bright Pixel %/Target, Min Average Luminance; Average metering kept); bloom start/knee/scale in exposed units (replaces `g_BloomThreshold`); retina burn; LUT cross-fading. **Post Process Volume** component (`post-volume`) with per-setting overrides, blend distance, weight, priority, Infinite and `.post` profiles (`Content/PostProfiles`, `PostProfile`, `PostProcessVolumes`).
- **Anti-aliasing (1.6):** G-buffer velocity target (4th MRT), TAA with velocity, Catmull-Rom history and a contrast-adaptive sharpen (`g_taa_sharpness`; also fixes the sharpen reading the previous history), -0.5 texture mip bias, FXAA when TAA is off (`g_fxaa`).
- **Shadows and lights (phase 2):** sun cascades (up to 4, stable texel-snapped, practical splits; Inspector Cascades / Shadow Dist. / Split Lambda; fog, forward and foliage use them). The screen-space sun shadow path that threw `NotImplementedException` is removed. Point/spot shadows share one `ShadowAtlas` (quadtree tiles per face, cached, time-sliced `g_shadowupdatesperframe`, size cull, distance fade). Spot light cookies (`CookiePath`, built-in `System/Cookies/flashlight.png`). Sphere/tube light sources (`SourceRadius`, `SourceLength`) with representative-point specular. New falloff: windowed inverse square around a core of max(radius/5, source radius); point lights look brighter up close than before.
- **Reflections (phase 3):** GGX-prefiltered cubemaps + split-sum BRDF LUT (`EnvironmentPrefilter`); **Reflection Probe** component (`reflection-probe`: box projection, blend distance, priority, resolution, Capture), normalised by baked light (`g_cubemapnormalization*`); the forward pass now gets the sun with cascades, ranked lights, probes, reflection probes and fog (premultiplied alpha).
- **Bake (4.1):** per-texel albedo (and Material components are no longer ignored by the bake), emissive surfaces as lights, **Probe Volume** component (`probe-volume`) for up to 3 detail volumes (`.probes` format v3), ground below the horizon instead of sky colour. Volumes are packed into one `Texture3D` (the environment shader had hit MonoGame's 16 texture slots).
- **AO proxies (6.1):** **AO Proxy** component (`ao-proxy`): ellipsoids/capsules or one capsule per bone, on indirect light only.
- **Culling (7):** screen-size culling for the view and shadows (`g_sizecullthreshold*`), optional hardware occlusion queries (`g_occlusionculling`, `GameStats.OccludedMeshes`).
- **Anvil:** Post Processing panel rebuilt (scene sections, debug views, AA/shadow/reflection settings); light Inspector rows for shadow resolution, static shadows, source radius, tube length, cookie, cascades; Inspector editors for the four new components. The Post Process Volume's rows ignore `NumericUpDown`'s decimal round-trip, which ticked five rows on a fresh volume during the UI test.
- **Scenes:** GodRayTest's sun uses Shadow Distance 420 m, lambda 0.85.
- **Tests:** new `Tests/Components/Source2LookChecks.cs` (post settings/volumes/profiles, shadow atlas, cascade splits, falloff, BRDF LUT, detail probe files, the four components through the bridge and Inspector, light settings save/load, the LookDev scene; `--graphics`: the new shaders' techniques and parameters). Updated `AutoExposureChecks` (Average metering pinned, bright-pixel checks added), `WetSurfaceChecks` (wet flag in the material type), `FoliageChecks` (cascade shadow map, `Shadowed` technique). All component checks pass; `--graphics` passes up to the known `PauseChecks` failure, and the checks after it pass when it is skipped.
- **Docs:** `Source2_Look.md` (new), `Engine_Wiring.md` (components, modules, pass table, G-buffer layout, ownership, sharp edges, where to start), `Scene_Lighting_and_Fog.md` (cascades replace the fixed sun shadow box; post saved per scene), `Material_Component.md` (wet flag, AO map), `CLAUDE.md`, the plan's status.
- Not done: lightmaps, HLA reference captures, R1–R7 (defaults chosen by eye on LookDev), saved reflection probe cubemaps, point/spot shadows and cookies on forward surfaces, a depth prepass.
- Note: `.gitignore`'s `*.[Oo]bj` also ignores `Content/GameObjects/Cloth/cloth.obj` and `Tree/tree.obj`, which `Content.mgcb` needs, so a fresh clone can't build the content until they are added with `git add -f`.

- Claude

## Added: Source 2 look plan from the Half-Life: Alyx binaries (2026-10-14)

- Added `Docs/Research/Source2Look/README.md`: what HLA's renderer does (from REA/Ghidra on `scenesystem.dll` and `engine2.dll`, plus string scans of `client.dll` and the shader VPK directories), Obsidian's verified gaps, and a phased plan to match the Source 2 look. Phases: reference/look-dev scene and per-scene post settings; tinted metal F0, indirect-only AO, bloom start value, bright-pixel exposure, sharp TAA; cascaded sun shadows, shadow atlas, cookies, light size; GGX-prefiltered normalised reflection probes and forward-pass parity; probe and lightmap baking; post-processing volumes; AO proxies; optional culling. Also lists the REA follow-ups needed for exact values.
- Added `evidence/` string lists (scenesystem, engine2, client render strings, core/hlvr shader names) and a `.gitignore` for future HLA reference captures.
- No engine code changed.

- Claude

## Changed: Volumetric fog rebuilt from the Alyx research draft (2026-10-14)

- Froxel slices are now logarithmic in view-space Z, the depth the G-buffer stores, so fog matches the geometry behind it across the whole screen (it used radial distance for slicing and view Z for lookup, which disagreed away from the centre).
- The injection stores the scattering source and extinction per metre; each slice is integrated exactly along its view ray and a 7-pass prefix scan replaces the per-froxel loop over every nearer slice. Prefixes keep optical depth instead of transmittance so thin slices survive half-float precision.
- `DeferredCompose.fx` (`SampleFroxelFog`) takes the prefix up to a pixel's slice and integrates only the part of the slice in front of it.
- Temporal history now filters the medium, reprojected into last frame's grid and clamped to this frame's neighbours, instead of blending the integrated fog at the same texel (which smeared when the camera moved and started from black). It is dropped on scene swaps, camera jumps over 10 m, FOV/projection changes, fog setting changes, probe re-bakes, fog toggles and shader hot reloads.
- Baked bounce light: with a probe volume, the fog scatters the probes' mean radiance (visibility-tested, nothing where no probe sees the point). New per-scene setting **Environment > Volumetric Fog > Indirect** (`EnvironmentSettings.FogIndirectScatter`, default 0.1, `GameSettings.g_FroxelIndirectScatter`).
- The 8 fog lights are now ranked (`FroxelRenderModule.RankPointLights`): enabled lights reaching into the view, brightest at the camera first, instead of the first 8 in the list.
- Environment cubemap captures no longer compose the main camera's fog atlas into their faces (it was sampled with the wrong frustum; at startup the old empty history even read as transmittance 0).
- `Froxel.fx` hot reloads are picked up by the froxel module. Removed the unused `ComposeFroxels`/`AccumulateFroxels` techniques. Fog memory: 4 half-float atlases (~56 MiB, was 3 / ~42 MiB).
- Tests: `FogChecks` covers the Indirect setting, light ranking, and on the GPU (`--graphics`) the transport against the exact solution of a uniform sunlit medium (centre and corners, before/after camera turns and an FOV change; worst error 0.35%) plus the history lifetime rules. `FogChecks.RunGraphics` runs first among the graphics checks, because `PauseChecks.RunGraphics` currently fails on its settings-row count (unrelated to this change).
- Docs: `Scene_Lighting_and_Fog.md` (how the fog is computed, Indirect, light ranking, transparents not fogged), `Engine_Wiring.md`, `CLAUDE.md`, research README status.

- Claude

## Added: Alyx volumetric lighting research and implementation draft (2026-10-14)

- Added `Docs/Research/AlyxVolumetric/README.md` with installed-artifact evidence, confidence limits, the existing Obsidian fog wiring, and a concrete integration proposal.
- Added reproducible read-only PE/string/FGD/VPK inspection and saved file hashes, offsets, shader-member integrity checks, REA observations and provider diagnostics.
- Added an original standalone SM4 shader draft for exact segment transport, atlas prefix accumulation, partial-slice sampling and previous-frustum coordinate mapping. It is outside the engine content pipeline.
- Validation: five shader entry points compile with Windows D3DCompiler; 3,945 analytic CPU comparisons pass. MonoGame effect packaging, GPU rendering and performance remain unverified.
- Updated `Docs/markdown/Engine_Wiring.md` to link the proposal and describe its integration boundary.

- Codex

## Changed: Neutral documentation website theme (2026-10-14)

- Replaced purple and blue palettes with gray, white, and black in both light and dark modes across the homepage and documentation reader, including navigation, links, buttons, cards, code blocks, and focus indicators.
- Consolidated shared color tokens in `Docs/website/src/styles/theme.css` and neutralized the crystal artwork, glow, logo filter, mobile backdrop, and browser theme color.
- Updated `Docs/markdown/Engine_Wiring.md` with the website theme wiring.
- Validation: `npm run build` and `npm run lint` pass in `Docs/website`.

- Codex

## Added: Armature and posable bones in the Hierarchy (2026-10-13)

**Why:** a skinned gameobject (Y Bot, the Wolf) showed as one row in the Hierarchy. Its skeleton was invisible to the editor and there was no way to pose a bone: in Edit mode the mesh always drew its bind pose.

- **Hierarchy:** every gameobject with a skinned model now has an **Armature** child, with the bone tree under it (Hips > Spine > ... in skeleton order). Bone rows show a bone icon and a marker when posed. They have no lock, visible or Delete; their context menu has **Reset Bone** / **Reset Pose**. The flat snapshot list is unchanged: bones travel on their gameobject's entry (`EditorObjectSnapshot.Bones`, new `BoneSnapshot`, `EditorObjectKind.Bone`), and `BridgeReconciler.ApplyBones` nests them, keeping the rows while the skeleton is the same.
- **Rotating bones:** selecting a bone row selects a `BoneObject` (`Engine/Entities/BoneObject.cs`), a `TransformableObject` proxy with a negative editor ID (`BoneObject.IdFor/TryDecode`, resolved by `EditorBridge.LookupById`). The rotation gizmo turns it about its joint, and its child bones and the skinned vertices follow. Inspector Rotation is the bone's turn away from its rest pose; Position is the joint in the world (read-only); Scale is hidden. The Armature turns the whole skeleton about the model origin. Rotating the gameobject carries its armature with it.
- **Pose:** `BasicEntity.BonePose` (`Engine/Animation/BonePose.cs`) keeps one rotation per posed bone, applied in the bone's own space by `AnimationPlayer` (new `Overrides`). `BonePose.UpdateAll` (every frame in `MainSceneLogic.Update`, Edit and Play) skins posed gameobjects that no Animator or limp Ragdoll is skinning, and gives an unposed one back its shared buffers. The Animator applies the pose on top of its clips (re-posing when it changes). Saved per gameobject as `BasicEntityRecord.BonePose` (bone name -> rotation, `""` = Armature; only when posed). It is a prefab instance key, copied on duplicate, and Stop restores the pose from before Play.
- **Viewport:** the selected skinned gameobject (or the selected bone's) draws its armature as lines; the selected bone's branch is orange.
- **Checks:** new `Tests/Components/BoneChecks.cs`. 8 checks without a GPU: IDs, pose math, the Armature, saving. 15 with `--graphics` on Y Bot: the Hierarchy tree, selecting a bone, gizmo rotation about the joint with the children following, Edit-mode skinning, the gameobject's rotation carrying the armature, Inspector rotation, save/load, duplicate, Play/Stop, Reset Bone/Pose, deleting the owner. Every check up to the known `PauseChecks` failure passes (1410). Not checked by hand in Anvil: the driver's screenshot showed other windows covering it.
- **Docs:** `Docs/markdown/Skeletal_Animation.md` (Posing bones in the editor), `Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Added: Material assets (2026-10-13)

**Why:** a surface (colour, shader settings, textures) lived only on one gameobject's Material component. Reusing it meant copying every value and texture slot by hand, and changing it meant editing every gameobject again.

- **Material asset files** (`Engine/Recources/MaterialAsset.cs`): `.mat` JSON in any Content folder (default `Content/Materials`) holding a Material component's whole surface: colour, roughness, metallic, emission, opacity, transparency, shadows, tiling, the shader type with its water/wet settings, and the Base Color/Normal/Roughness/Metallic/Mask/Displacement textures. `Create`, `Load("Brick")`/`Resolve`, `List`, `Write` (atomic), `UniquePath`, `Exists`. `Engine.csproj` ships `Content/**/*.mat`.
- **Linking:** `MaterialComponent.MaterialPath` links a component to an asset. It keeps a copy of the values, saved in the scene as a fallback. `MaterialAsset.SyncScene` (every frame, Edit and Play, in `MainSceneLogic.Update`) updates every linked gameobject when the file changes: at once after Anvil writes it, within 30 frames after an outside edit. An unchanged asset never overwrites runtime changes. `MaterialComponent.Link`, `MaterialAsset.Assign(entity, nameOrPath)` (adds a Material component when needed), and `OnAdded` takes the asset's values for components added already linked.
- **Capturing what a gameobject shows:** `MaterialAsset.Capture`/`CreateFrom` fill slots that follow the model with the model's own texture files (`TexturePathOf`: `Texture2D.Name` → Content source file, including model textures built as `<name>_0`). Maps the model doesn't have become None. `MaterialComponent` now loads `<path>_0` when a texture has no xnb of its own.
- **Anvil:**
  - Assets > right-click > **Create Material**; `.mat` files show with a palette icon.
  - Clicking a material opens it in the Inspector (new `MaterialAssetViewModel`). Edits save to the file and every gameobject using it updates.
  - Assign a material by dragging it onto a Hierarchy row, double-clicking it, Assets context menu > Assign to Selected GameObject, or the asset Inspector button.
  - The Material component has an **Asset** slot (pick from a menu or drop a `.mat`), plus **Edit Asset**, **Unlink** and **Save as Material Asset**. Edits to a linked component write the asset (virtual `ComponentViewModel.Push`, `MaterialAsset.SaveFrom`).
  - **GameObject > Create Material from Selection**.
  - The Material editor body is now the shared `MaterialSurfaceTemplate` resource in `MainWindow.axaml`.
  - The texture picker takes the Content folder from the window, so it also works in the asset Inspector.
- **Checks:** new `Tests/Components/MaterialAssetChecks.cs`, 28 checks: files, lookup, linking, following writes and outside edits, runtime changes kept, linked Inspector edits writing the asset, Unlink, scene round trip, missing files, capture, and Anvil's view models. There are also 3 GPU checks: content textures map back to their source files, captured textures load again. All 1273 component checks pass. The GPU material checks now run first in `MaterialGraphicsChecks`, before the known `PauseChecks` failure. Checked in Anvil: Create Material from Selection on a cube, the linked Material section, Edit Asset, a Metallic change in the asset Inspector reaching the file and the cube live, and Assets > Create Material.
- **Docs:** `Docs/markdown/Material_Component.md` (Material assets), `Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Added: Input actions (2026-10-13)

**Why:** scripts read raw keys and buttons (`GameInput.IsDown(Keys.W)`, `WasPressed(Buttons.A)`). Every script repeated its own keyboard and gamepad pairs, nothing could be rebound, and changing a control meant editing code.

- **Actions** (`Engine/Logic/InputActions.cs`, `InputActionList.cs`): the project has a list of named actions in `Content/System/InputActions.json` (shipped in builds; the defaults when it is missing). Each is a **Button**, **Axis** or **Vector2** with any number of bindings:
  - a single control, or a **composite** of keys: Up/Down/Left/Right for a Vector2 (W/A/S/D), Negative/Positive for an Axis (Q/E);
  - an optional **Modifier** that must be held (Right Mouse + Mouse Delta, Left Ctrl + S), plus **Scale**, **Per Second** (times the frame time, so sticks and mouse deltas add up alike) and **Invert X/Y**.
  - Each frame the strongest binding wins. Analog values press at 0.5 and release below 0.375. Actions read released while the debug console is open or when `Enabled` is false.
  - Default set (like Unity's): Move, Look (already in degrees), Jump, Sprint, Crouch, Interact, Attack, Previous, Next and Pause, each on keyboard/mouse and gamepad.
- **Controls** (`Engine/Logic/InputControls.cs`): paths for the whole keyboard (`Keyboard/<Keys>`), the mouse (buttons, `Mouse/Delta` with +Y up, `Mouse/Scroll`, `ScrollUp/Down`) and gamepads (buttons, triggers 0..1, sticks and D-pad as 2D values, stick axes and directions). Gamepad controls read every connected controller. `DetectPressed`/`DetectGamePad` find the control that went down, for rebinding.
- **Script API** (`Engine/Scripting/ScriptBehaviour.Input.cs`): `WasActionPressed("Jump")`, `IsActionDown`, `WasActionReleased`, `GetAxis`, `GetVector("Move")`, `BindingText("Interact")` (the key or button for the device in use, for prompts) and `GetAction`. The action has `HeldTime`, `ActiveDevice`, `WasPressedWithin` + `ConsumePress` (input buffering), `Rebind`, `SetBinding`/`SetBindingPart` and `ResetBindings`. The same shortcuts are static on `GameInput`. An unknown name logs once and never fires. For rebinding menus: `InputActions.ListenForControl()`, `SaveBindings()`/`LoadBindings()` (SaveData, changed actions only) and `ResetBindings()`.
- **`GameInput`**: updates the actions at the end of `Update`. New: `MouseDelta` (zero in Anvil while the cursor is over a panel), `RightStick`, `LeftTrigger`, `RightTrigger` and `KeysPressedThisFrame`. `LastDevice` now also switches to the gamepad on the right stick, and to the mouse only when it moves over the viewport.
- **Anvil:** **Window > Input Actions...** (also **Edit Input Actions...** in the Window > Input panel) opens the editor:
  - the action list (Add, Remove, Duplicate, Up/Down), the name and type, and the line to use in a script;
  - binding cards with device and control dropdowns and **Listen**: press a key, click or scroll on the overlay, or use a gamepad button, trigger or stick direction. Esc cancels.
  - Reset to Defaults. Save is disabled while a name is empty or used twice. Save writes the file, and the running engine reloads it on the next frame, also during Play.
  - Stop restores the project's actions (`InputActions.Load` in `PlayModeController.Stop`), so script rebinds last one Play session.
- **Key forwarding:** `MonoGameHost` now forwards the whole keyboard through the new `Anvil.Services.KeyMap`: digits, F1–F24, the numpad, punctuation, Insert/Delete/Home/End/Page Up/Page Down, Caps Lock and so on. Before, every key outside letters, modifiers, arrows and a few others was dropped, so it never reached scripts in Anvil's Play.
- **Delete Project** writes the default input actions (`ProjectReset.WriteDefaultSettings`).
- **Sample:** `CollisionTestPlayerScript` reads Move, Look, Sprint, Jump (with a 0.15 s input buffer), Interact and Attack. The CollisionTest scene now plays fully on a gamepad (the right stick looks, RT carries), and its HUD prompts show "E"/"X" and "Left Mouse"/"RT" for the device in use. F, Q and R stay raw keys.
- **Checks:** new `Tests/Components/InputActionChecks.cs` (55 checks). They cover the shipped file, the JSON format and normalization, control paths, buttons, triggers and their hysteresis, composites, sticks, mouse look with its modifier, axes, modifiers, invert, buffering, console/disabled blocking, unknown names, reloads keeping instances, rebinding with saved overrides, listening, and the Anvil window's view models and key map. `ProjectResetChecks` checks the default actions, and the CollisionTest player checks now move through the Move action. All 1245 component checks pass. Checked in Anvil: the window lists the defaults, switching actions keeps their bindings, Listen picks a key (K) and a mouse button (Left Mouse), and Cancel writes nothing.
- **Docs:** new `Docs/markdown/Input_Actions.md`; `Script_Behaviours.md`, `Scenes_and_Game_Flow.md`, `Collisions_and_Interaction.md`, `Input Architecture.md`, `Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Fixed: Space/Enter stopping Play in Anvil (2026-10-13)

**Why:** after you clicked Play, the Play button kept keyboard focus. Avalonia clicks a focused button on Space or Enter, so jumping or confirming a menu toggled Play off.

- `MonoGameHost` (`Editor/Anvil/Controls/MonoGameHost.cs`): during Play, the window-level key handlers still forward Space/Enter to the engine, then mark them handled on the tunnel pass (`IsGameKeyInPlay`) so the focused button never sees them. A focused `TextBox` or `MenuItem` still gets the keys. Edit mode is unchanged.
- **Docs:** `Docs/markdown/Engine_Wiring.md`.

- Claude

## Added: Non-humanoid ragdoll skeletons (2026-10-13)

**Why:** ragdolls only understood human bone names. A four-legged animal's legs bent like a person's (or not at all), tails and snakes got one generic cone per part, and the facing was guessed from Left/Right names alone.

- **Skeleton setting:** the Ragdoll component has a new **Skeleton** setting (`RagdollComponent.Skeleton`, enum `RagdollSkeletonType`, saved by name). The options are **Auto** (the default, so existing scenes behave as before), **Humanoid**, **Quadruped** and **Generic**. Anvil's Inspector shows it as a dropdown. Changing it rebuilds the ragdoll the next time it stands.
- **Rig** (`Engine/Physics/RagdollRig.cs`):
  - Rigs are cached per model and skeleton type (`RagdollRig.For(model, type)`, `Build(..., type)`), and `Type` holds the resolved type.
  - Joints are now assigned after the rest directions are known, and each part gets `Flex`: the direction its hinge bends it.
  - **Auto** picks Humanoid when human limb names sit on a body taller than 1.2× its length, Quadruped with exactly four legs, and Generic otherwise.
  - A **leg** is a downward chain that never branches and reaches the bottom quarter of the body, so drooping tails and arms don't count.
  - Without mirrored Left/Right names, the facing comes from the root towards a `head`/`skull` bone.
- **New joint kinds:** `ForeShoulder`, `ForeElbow`, `ForeWrist`, `HindHip`, `HindKnee`, `HindHock`, `Paw`, `Tail`, `Limb` and `Chain`, with limits in `RagdollJointLimits.For`.
  - **Quadruped:** front and hind legs get shoulder/hip cones, then elbow (bends forward), wrist (back), knee (back) and hock (forward) hinges. A front scapula is a `Clavicle` cone, and tails are chains.
  - **Generic:** cones only. A part on a branching parent is a `Limb`, every other part a `Chain` link.
  - `Ragdoll.AddJoint` builds each hinge from `Part.Flex` instead of checking for knees.
- **Sample:**
  - New built-in skinned model `Assets.Wolf` (`Content/GameObjects/Wolf/Wolf.fbx`): 1037 vertices, 21 bones with Rigify-style leg names and an `Idle` clip (tail wag, breathing, a look around). `Content/GameObjects/Wolf/Source/generate_wolf.py` builds it in headless Blender: skin-modifier body, Smart UV Project, automatic weights and FBX export.
  - Added to `Content.mgcb` with the `SkinnedModelProcessor` (RotationX 90, Scale 1) and kept by Project Settings > Delete Project.
  - `AnimationTest.obsc` gains **Wolf - Ragdoll (limp on Play)** (Skeleton Quadruped) and **Wolf - Ragdoll (click to knock over)** (Skeleton Auto, Impact 3). Both weigh 35 kg.
- **Checks:** `RagdollChecks` gains a box quadruped with human limb names, checks of the forced Humanoid/Generic types, a snake rig and a fall test. In the fall test the quadruped topples and rests with all 8 hinges in range, and the snake drapes over a bar. The checks also cover the Skeleton setting's editor round trip and save, and the sample Wolves. `--graphics` adds the real Wolf: Auto picks Quadruped with 20 parts; it stands 1.07 m tall and 1.78 m long, plays its idle, falls onto its side within its hinges and stands back up. All 1189 component checks pass. With `--graphics`, everything up to the known `PauseChecks` failure passes (1298 checks).
- **Checked in Anvil:** in AnimationTest the Inspector shows Skeleton Auto on the Wolf. In Play the Quadruped Wolf collapses onto its side, and **G** drops the Auto Wolf in one piece.
- **Docs:** `Docs/markdown/Ragdoll_Physics.md` (skeleton types, quadruped and generic joint tables, the Wolf), `Docs/markdown/Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Added: Prefabs (2026-10-12)

**Why:** there was no way to save a set-up gameobject (model, material, components and their settings) and place copies of it. Every copy had to be built by hand, and a change had to be repeated on each one.

- **Prefab files** (`Engine/Logic/Prefab.cs`): `.prefab` JSON in Content, `Content/Prefabs` by default. Each holds one gameobject record in the scene format, positioned at the origin, without component attachment IDs. `Prefab.Load` takes a name ("Crate") or a path ("Prefabs/Crate.prefab"; the extension and folder are optional). It finds a moved file by its name and caches the prefab until the file changes. `List`, `Resolve` and `UniquePath` are the other helpers. `Engine.csproj` copies `Content/**/*.prefab` into builds.
- **Instances** (`Engine/Logic/PrefabUtility.cs`): a gameobject with `BasicEntity.PrefabPath`. Name, position and rotation are always the instance's own. The model, scale, Enabled flag, role, Persistent flag, material and every component setting follow the prefab, unless the instance overrides them.
  - An override is a value that differs from the prefab, for example `Components/physics#0/Mass`, or a component the instance added or removed.
  - Scenes save each instance's prefab path and overrides (`BasicEntityRecord.Prefab`/`PrefabOverrides`). On every load the instance is rebuilt from the prefab file, with its overrides on top (`PrefabUtility.Sync`), so prefab edits reach every scene.
  - Script fields that point at the prefab's own gameobject point at each copy. Duplicating an instance gives another instance.
- **Operations:** `CreatePrefab` (unique file name, links the gameobject). `ApplyToPrefab` writes the file; other instances in the scene update and keep their own overrides, and changed ones are rebuilt in place under the same ID (`MainSceneLogic.ReplaceGameObject`). `RevertToPrefab`, `Unpack` and `MainSceneLogic.InstantiatePrefab`. Apply, Revert and Unpack work in Edit mode only.
- **Scripts:** `Instantiate(prefab, position, rotation)` with a `Prefab` or a name. Copies are never saved and are removed when the script stops, like `Spawn`. `LoadPrefab(name)` returns the prefab. A new `Prefab` Inspector field type (`ScriptFieldKind.Prefab`, saved as the prefab's path) has a picker in the Inspector that also accepts a prefab dragged from Assets.
- **Anvil:**
  - **Creating prefabs:** drag a gameobject from the Hierarchy into an Assets folder (empty space saves to `Prefabs`), or use Hierarchy right-click > Create Prefab, Inspector > Create Prefab, or GameObject > Create Prefab from Selection.
  - **Placing prefabs:** prefabs show in Assets with a blue package icon. Double-click one, drag it into the Hierarchy, or right-click it > Place in Scene.
  - **Instances:** they show blue in the Hierarchy. The Inspector's prefab bar shows the prefab's name, an override count (hover for the list) and **Apply** / **Revert** / **Unpack**, which are also in the Hierarchy's right-click menu.
  - Bridge: `IEditorBridge.EnqueueCreatePrefab/ApplyPrefab/RevertPrefab/UnpackPrefab/InstantiatePrefab`. Snapshot: `EditorObjectSnapshot.PrefabPath`, plus `PrefabOverrides`/`PrefabMissing` for the selected gameobject only.
- **Scene files:** gameobjects go through `SceneSerialization.CaptureEntity`/`RestoreEntity`, which prefabs share. Runtime-imported models now save and load by their registry key. They used to be skipped with "unregistered ModelDefinition", so this removes the old sharp edge #1 in Engine_Wiring.
- **Checks:** `Tests/Components/PrefabChecks.cs` (37 checks). They cover create, lookup, instantiating from the editor and scripts, overrides, Apply/Revert/Unpack, scene save/load picking up a changed prefab (model, scale, settings) while keeping overrides, missing prefabs, Prefab script fields, and Anvil's view models and drop targets. All 1173 component checks pass. Checked in Anvil: Inspector > Create Prefab, double-clicking the prefab in Assets to place two instances (blue in the Hierarchy), "1 override" after changing one's scale, and Apply updating the other instance.
- **Docs:** new `Docs/markdown/Prefabs.md`; `Docs/markdown/Script_Behaviours.md` (Prefab fields, `Instantiate`), `Docs/markdown/Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Added: Decal texture picker (2026-10-12)

**Why:** every new decal projected the same built-in scorch mark, and only `Assets` fields could be saved as decal textures.

- **Anvil Inspector:** a new **Decal** section for selected decals with **Texture** (click to browse Content, or drag a texture from Assets) and **Reset** (back to the built-in scorch mark). `SceneObjectViewModel.IsDecal`/`DecalTexture`/`AssignDecalTexture`/`ResetDecalTextureCommand`; the Material slots and the decal share `MainWindow.PickContentTextureAsync`.
- **Engine:** `Decal.TexturePath` (Content-relative source path) and `Decal.LoadTexture` (through the content manager, like Material textures; the texture must already be built). Copies keep the path and the Enabled flag.
- **Bridge:** `IEditorBridge.EnqueueSetDecalTexture(id, path)`; a texture that can't load leaves the decal unchanged, null/empty resets it. `EditorObjectSnapshot.DecalTexture` carries the path to the Inspector (`BridgeReconciler`).
- **Scene files:** `DecalRecord.TexturePath`. A picked texture saves its path (no `TextureKey`); built-in ones still save `TextureKey`. On load, a path that fails to load falls back to `DefaultDecal` and keeps the path, so a later save doesn't lose it.
- **Renderer:** the decal blend is now premultiplied alpha (`One, InverseSourceAlpha`), matching the content pipeline default used by imported textures; straight alpha darkened their edges. `default_decal.png` is built premultiplied too.
- **Checks:** `Tests/Components/GameObjectMenuChecks.cs` (unloadable path, copy, snapshot, save/load round trip, Reset). Checked in Anvil: the Decal section shows, and a scaled decal projects onto a cube.
- **Docs:** `CLAUDE.md`, `Docs/markdown/Engine_Wiring.md`.

- Claude

## Added: Decals in the GameObject menu (2026-10-12)

**Why:** the engine already drew, selected, saved and loaded deferred decals, but Anvil had no way to create one.

- **Anvil:** new **GameObject > Effects > Decal** and a **Decal** entry in the Hierarchy "+" menu (`MainWindowViewModel.AddDecal`). It adds a 2 x 2 x 2 m decal box at the spawn point (5 m in front of the camera) that projects down its local -Z onto whatever is inside it; move/scale/rotate it with the gizmo or the Inspector.
- **Bridge:** `IEditorBridge.EnqueueAddDecal(position, scale)` → `MainSceneLogic.EditorAddDecal`.
- **Default decal texture:** a scorch mark, `Content/System/Decals/default_decal.png` (straight alpha, mipmapped, in `Content.mgcb`), loaded as `Assets.DefaultDecal`. Decals save their texture by `Assets` field name, so this is also what makes a new decal survive a save. It lives under `System`, so Delete Project keeps it.
- **Renderer:** `DecalRenderModule.Draw` skips disabled decals (the Inspector's Enabled checkbox now hides one) and decals without a texture.
- **Checks:** `Tests/Components/GameObjectMenuChecks.cs` covers the menu command and the Hierarchy "+" entry.
- **Docs:** `Docs/markdown/Engine_Wiring.md` (adding objects from Anvil, decal texture keys), `CLAUDE.md`.

- Claude

## Added: Render features (custom shader passes) and the Render Pipeline panel (2026-10-12)

**Why:** every shader belonged to the engine. There was no way to add your own pass to the render pipeline without editing `Renderer.cs` and `Content.mgcb`, and no view of the pipeline's order.

- **Render features** (`Engine/Renderer/Features/`): user full-screen shaders, like URP Renderer Features.
  - Each one runs at an injection point between the built-in passes (`RenderFeatureEvent`, saved by name): **After Opaques** (after the deferred compose, before forward/water/particles/weather), **After Transparents** (before TAA and bloom), **After Bloom** (HDR, before tonemapping) and **After Post Processing** (final LDR image, under the editor gizmos and game UI).
  - Settings per feature: Name, Enabled, Show in Edit Mode, Blend (Replace / Alpha Blend / Additive / Multiply; blends keep the image's alpha), Intensity, Color, Params (float4), Technique (every pass is drawn).
  - Project-wide, saved in run order in `Content/System/RenderFeatures.json`. The shaders live in `Content/RenderFeatures/<Name>.fx`.
- **Live compiling** (`RenderFeatureCompiler`): the editor runs mgcb on one shader and copies the `.xnb` next to the `.fx`. It recompiles a second or two after each save (the files are checked every 30 frames) and keeps the last good version running when a compile fails. Errors show with file, line and column.
  - The shaders are not in `Content.mgcb`, so a shader with errors can't break the content build. `Engine.csproj` copies the `.xnb` files and the JSON into builds.
  - `AssetImporter.LocateMgcb`/`EscapeArg` are now `internal` for this.
- **`RenderFeatureRenderModule`** draws the features of each injection point. Each feature reads the previous result as `ScreenTexture` and writes one of two scratch targets per format, then the result is copied back.
  - After Bloom isn't drawn in place, because the image there can be the TAA history.
  - Inputs set when a shader declares them: `ScreenTexture`, `DepthMap`, `NormalMap`, `AlbedoMap`, `Resolution`, `InverseResolution`, `Time`, `DeltaTime`, `Intensity`, `Color`, `Params`, `CameraPosition`, `FarClip`, `View`, `Projection`, `ViewProjection`, `InverseViewProjection`.
  - A parameter of the wrong kind stops that feature with "Draw failed" instead of throwing every frame.
- **New shader template** (`RenderFeatureShaderTemplate`): documents every input and has `WorldPosition`/`DecodeNormal` helpers. Its example is a tint and vignette, so a new feature is visible right away.
- **Renderer:** `Renderer.Draw` calls `DrawRenderFeatures` at the four points.
  - `DrawPostProcessing` now builds the final image once per frame (`_finalImage`). The second `RenderMode` call only draws it again, so post processing and After Post Processing features no longer run twice.
- **Anvil:**
  - New **Pipeline** button in the viewport toolbar (next to Environment and World) and **Window > Render Pipeline**.
  - The Inspector's Render Pipeline view lists the whole pipeline in draw order: built-in passes (greyed out when switched off), injection points, and features with an Enabled checkbox and a compile status dot.
  - **+ New** adds a feature at the chosen injection point.
  - The selected feature's settings, Up/Down (moving across built-in passes changes the injection point), **Edit Shader** (VS Code or Notepad), **Recompile**, compiler errors, and **Delete Feature** (the shader goes to the Recycle Bin). Compile results are logged to the console.
  - Code: `RenderPipelineViewModel`, `RenderPipelineRowViewModel`, `MainWindow.axaml`, `MainWindowViewModel.IsInspectorRenderPipelineView`.
- **Bridge:** `GetRenderPipeline`, `RenderPipelineChanged`, `EnqueueRefreshRenderPipeline`, `EnqueueCreateRenderFeature`, `EnqueueMutateRenderFeature`, `EnqueueMoveRenderFeature`, `EnqueueRecompileRenderFeature`, `EnqueueDeleteRenderFeature`.
- **Scripts:** `RenderFeatures.Find("Name")` to change a feature during Play. Stop puts the saved values back (`RestoreSaved`, called by `PlayModeController.Stop`).
- **Delete Project:** removes `RenderFeatures.json` (`ProjectReset.DeletedSettings`) and the `RenderFeatures` folder, then reloads the features.
- **Checks:** new `Tests/Components/RenderFeatureChecks.cs`.
  - `Run` covers the pipeline listing and order, save/load, Up/Down across injection points, Stop restoring script changes, the bridge and the Anvil panel.
  - `RunGraphics` compiles the template with mgcb and draws it. It also covers Color/Intensity, Show in Edit Mode, all four blend modes against a known image, two chained features, a compile error (reported with its line, last good shader kept), hot reload after a save, a draw failure, and loading at startup.
  - All component checks pass, and every render feature graphics check passes (run before the other graphics checks). The full `--graphics` run still stops at `PauseChecks` ("the document is filled in…"), as before these changes.
- **Docs:** new `Docs/markdown/Render_Features.md`; `Engine_Wiring.md` (§1, §2, §3.4, §4.1, §5, §9.1, §9.4, §9.6, §11, §13, §14); `CLAUDE.md`.

- Claude

## Added: Animator actions (named clips played from scripts) with crossfades and playback control (2026-10-12)

**Why:** the Animator played one clip, fixed in the Inspector. Scripts couldn't switch to a walk while moving, play a one-shot, or stop and pause the animation.

- **`AnimatorComponent.Actions`** (new `AnimationAction`: Name, Source, Clip, Speed, Loop).
  - An empty Source uses the Animator's Source.
  - An action's Speed multiplies the Animator's Speed. Negative plays backwards, and 0 holds the first frame.
  - The new **Start Action** setting picks the action that plays when Play starts (empty means the existing clip, so old scenes behave as before).
  - The new **Fade** setting (default 0.2 s) is how long switches blend.
- **Script API on the Animator** (`ScriptBehaviour.Animator` is the new shortcut):
  - `Play(name, fade)`: does nothing while that action already plays, so it is safe every frame. `""` is the default clip. It returns `false` and logs once for an unknown name.
  - `CrossFade(name, seconds)`.
  - `PlayOnce(name, then)`: returns to the previous action, or `then`, when it ends.
  - `Stop()` (bind pose) and `Play()`; `Pause()` and `Resume()`; `Restart()`.
  - State: `CurrentAction`, `IsPlayingAction`, `HasAction`/`FindAction`, a seekable `Time`, `NormalizedTime`, `Duration`, `IsFinished`, `IsFading`, `IsPaused`, `IsStopped`.
  - The `ActionFinished` event.
  - Calls made before the Animator has started (a script listed above it) are kept.
- **Crossfades:** `AnimationPlayer.BlendFrom` blends two evaluated poses bone by bone (lerp/slerp). The outgoing clip keeps playing underneath with a smoothstep weight. Ragdolls follow the blended pose.
- **Other behaviour changes:**
  - Animator problems (missing clip, source or skeleton) are logged once per Play session instead of on every retry.
  - A paused clip is not re-skinned.
  - The Animator's Speed and Loop, and the current action's, are read live.
- **Anvil Inspector > Animator:** an Actions list (Name, Source, Clip, Speed, Loop, Remove), Add Action, Start Action and Fade (`AnimatorComponentViewModel`, new `AnimationActionViewModel`, `MainWindow.axaml`).
- **Sample:** `Y Bot - Actions (arrow keys)` in `Content/Scenes/AnimationTest.obsc`, with Idle/Walk/Run/Walk Back/Dash actions on the walk clip. It is driven by the new **Animator Actions** script (`Content/Scripts/AnimatorActionsScript.cs`, id `animator-actions`):
  - arrow keys walk and turn, Shift runs
  - Space dashes (`PlayOnce`)
  - P pauses, K stops or plays
- **Checks:** `AnimationChecks` gained inspector/save/clone checks for actions, selection order (Start Action, Play/Stop before the Animator starts, reset on Stop), `BlendFrom` math and the sample.
  - With `--graphics` they also cover real-asset playback: crossfade halfway pose, no-op replay, one-shot return plus `ActionFinished`, pause/resume, backwards start, and stop/play.
  - All component checks pass. The `--graphics` run passes every animation and ragdoll check, then stops at `PauseChecks` ("the document is filled in…"), which fails the same way without these changes.
- **Docs:** `Skeletal_Animation.md` (Actions section, sample), `Script_Behaviours.md` (Animation helpers), `Engine_Wiring.md` (§7.2 Animator, §14), `CLAUDE.md`.

- Claude

## Added: `build-editor.ps1`, a Release build of the Anvil editor (2026-10-12)

**Why:** there was no single command to produce a release `Anvil.exe`. `bootstrap.bat` is broken and only builds Debug.

- **`build-editor.ps1`** (repo root, same style as `clean.ps1`) runs these steps:
  - checks for `dotnet`
  - restores the local dotnet tools (`dotnet-mgcb`) and NuGet packages for `win-x64`
  - publishes `Editor/Anvil/Anvil.csproj` as a self-contained Release app into `Builds/Anvil` (git-ignored)
  - checks that `Anvil.exe` and `Content/` were produced
- **Options:** `-Clean` deletes the output folder first, `-Run` starts the editor afterwards, `-Output <folder>` picks another folder.
- **Output folder:** the script refuses folders under `Engine/` and warns for folders outside the repo. Anvil finds its source `Engine/Content` by walking up from its exe, so asset import, saving and File > Build only work from inside the checkout.
- **Steam:** the script copies `steam_appid.txt` next to the exe, so Steam starts in Play mode. Published games still leave it out.
- **Checked:** both runs succeeded (752.8 MB, 88 `.xnb` files, fmod/steam/libvlc present), and the release editor started.
- **Docs:** `Docs/markdown/Engine_Wiring.md` §1 documents the release build.

- Claude

## Added: Background scene loading with a loading screen, and the SceneLoadingTest sample (2026-10-12)

**Why:** `GameFlow.LoadScene` read the file, built every gameobject and swapped scenes in one frame. A big scene froze the game, and there was no way to show a loading screen or the real progress.

- **`GameFlow.LoadSceneAsync(index or name, carryPersistent = true, loadingScreen = true)`** returns a `SceneLoadOperation` (new, `Engine/Logic/SceneLoadOperation.cs`). The running scene keeps playing while the load runs:
  - **Reading:** a worker thread streams the `.obsc` and its `.probes` and parses the JSON.
  - **Building:** the game thread creates the gameobjects, lights and decals, `GameFlow.LoadBudgetMs` per frame (default 4 ms).
  - **Swap:** on a frame of its own, through the same steps as before (persistent gameobjects, Stop/Play).
  - **Finishing:** the new scene runs 3 frames before the load is Done.
  - `Progress` is the real work: bytes read (0-30%), objects built (30-90%), finishing frames (90-100%).
  - `AllowSceneActivation = false` holds a built scene at 90% ("press any key"). `Cancel()` works until the swap.
  - It reports `Status`, `Error`, `BytesRead/TotalBytes`, `ObjectsBuilt/ObjectCount`, `Frames`, `Seconds`, `ReadMs`, `BuildMs`, `ActivationMs`, `LongestFrameMs` and `WaitedSeconds`.
  - Coroutines can `yield return` a load (waits until it is built or ended).
- **More `GameFlow` members:** `CurrentLoad`, `IsLoading`, `LastLoad`, `SceneLoaded`, `CancelLoad()`, `LoadBudgetMs`, `LoadingScreenDocument`.
- **One loader for both kinds of load:** `LoadScene`/`ReloadScene`/`LoadNextScene` are now blocking `SceneLoadOperation`s (same one-frame behaviour), so they report their cost through `LastLoad` too. One load runs at a time: a new request cancels one that hasn't swapped yet. Stop and opening a scene in the editor cancel a load in progress.
- **Loading screen:** `Content/UI/LoadingScreen.xml` + `.css`, driven by `Engine/Logic/LoadingScreen.cs`.
  - It fades in over the running scene, and the swap waits until it is opaque. It stays up through the new scene's first frames, then fades out.
  - It shows the scene name, the stage, a progress bar with percentage, bytes or objects so far, and the elapsed time. A light slides along the bar in real time, so hitches show.
  - Held loads show `ReadyMessage`; failures show the error for 2.5 s.
  - Replace it with `GameFlow.LoadingScreenDocument`. Kept by Delete Project (`ProjectReset.KeptPaths`).
- **`GameUI`:** engine overlay layers (`OpenOverlay`, internal) draw above every script layer and survive `CloseAll`.
- **`SceneSerialization`:** loading is split into `ReadFile` (thread-safe, returns a `SceneFile`) and `SceneBuilder` (one object per `Step`). `LoadFromFile` runs both at once and gives the same scene as before.
- **`MainSceneLogic`:** `ApplyPendingSceneLoad` became `ActivateLoadedScene` (just the swap), called by `GameFlow.UpdateLoad` at the start of each update.
- **Sample:** `Content/Scenes/SceneLoadingTest.obsc` (hub with spinning cubes) and `SceneLoadingArena.obsc` (a city of 1,550 gameobjects with falling spheres, 636 KB), both at the end of the scene list.
  - Both run the new **Scene Loading Test** script (`Content/Scripts/SceneLoadingTestScript.cs`, HUD `Content/UI/SceneLoadingTest.xml`/`.css`) on their Main Camera.
  - Load the Arena, the Hub, Auto Exposure Test or Water Test in Loading screen, Background or Blocking mode. Options: hold at ready, build budget 1-16 ms, Esc cancels.
  - A frame-time graph that carries across the swap, and a table of the last loads' times, frames, worst frame and swap cost.
- **Tests:** `Tests/Components/GameFlowChecks.cs` has 21 new checks:
  - the build spread over frames, rising progress, the old scene active until the swap, IDs kept, the same result as `LoadFromFile`;
  - holding at ready, cancel while reading and once built, replacement by a newer or blocking load;
  - a blocking load's report, a broken file failing cleanly, Stop canceling.
  - The persistence and project reset checks were updated for the new loader and the kept loading screen.
- **Measured in the engine** (arena): the read takes 4-6 ms on the worker and the build 3 ms spread over frames. The swap takes 19-42 ms. The worst frame is the one after the swap: the new scene's HUD first layout (`GameUI.Update`, 70-90 ms) and BEPU creating the bodies (190 ms the first time). The loading screen covers it; Background mode shows it.
- Docs: `Docs/markdown/Scenes_and_Game_Flow.md` (new sections), `Docs/markdown/Engine_Wiring.md` (section 7.5 rewritten), `CLAUDE.md`.

- Claude

## Changed: Anvil uses a neutral dark theme (2026-10-12)

**Why:** The editor's dark theme was tinted blue-purple everywhere (backgrounds, borders, text) with a very saturated purple accent.

- `Editor/Anvil/App.axaml`: the `Anvil*Brush` resources are now hue-free greys. Same order of lightness as before: title bar `#151515`, window `#1B1B1B`, panels `#232323`, borders `#313131`/`#3B3B3B`. Text goes from `#E8E8E8` to `#4A4A4A`.
- The brand purple stays as the accent only, muted: Primary `#5A4FCF` (was `#4300D4`), selection `#433D7A` (was `#4101CA`).
- Unchanged: the play button, log/warn/error colours and the asset-type icon colours.

- Claude

## Fixed: Anvil title bar shows an extra fullscreen button and draws "Anvil" over the logo (2026-10-12)

**Why:** Avalonia 12 draws its own window decorations over the extended title bar. They add a fullscreen caption button (the arrows icon beside minimize) and paint the window title in the top-left corner, on top of Anvil's brand mark.

- `Editor/Anvil/Views/MainWindow.axaml`: new `Window.WindowDecorationsTheme`, based on the Fluent `WindowDrawnDecorations` theme, that hides `PART_FullScreenButton`, `PART_PopoverFullScreenButton` and the title `TextBlock` inside `PART_TitleTextPanel`. The panel itself can't be hidden by a style: its `IsVisible` is a template binding to `HasTitleBar`, which outranks style setters. The window keeps `Title="Anvil"` for the taskbar.
- The title bar's render-stats badges (DX11 / fps) moved closer to the caption buttons (right margin 160 → 136) now that one button is gone.
- `Docs/markdown/Engine_Wiring.md`: notes on Anvil's window chrome.

- Claude

## Added: A tree, and a foliage wind shader with fluttering, backlit leaves (2026-10-12)

**Why:** The engine had no vegetation. Nothing could sway in the scene wind, and masked materials (leaves) cast solid square shadows from the sun.

- **Tree model:** New built-in `Assets.Tree` (model key `Tree`) in `Engine/Content/GameObjects/Tree/`.
  - About 8 m tall, Z up, trunk base at the origin.
  - **Bark** part: trunk with root flare, 12 limbs, ~100 twigs.
  - **Leaves** part: ~1500 double-sided, cupped leaf cards. Each card's U is offset by a whole number that the shader reads as a per-card id.
  - Painted textures: tileable bark albedo/normal, and a leaf sprig albedo/mask/normal with its stem at the bottom of the card.
  - Everything comes from `Source/generate_tree.py` (Python + numpy + Pillow, fixed seed).
  - `Assets.LoadTree` binds the new `TreeBarkMaterial` and `TreeLeavesMaterial` to the two parts and widens the bounds for the sway.
  - The folder is in `ProjectReset.KeptPaths`, and the files are listed in `Content.mgcb`.
- **Wind shader:** New include `Content/Shaders/Common/FoliageWind.fx` (`ApplyFoliageWind`), used by the G-buffer (`Gbuffer.fx`), the shadow maps (`ShadowMap.fx`) and editor picking/outlines (`IdRender.fx`). Shadows and the selection outline follow the tree. Three layers, computed from the vertex position alone, so it works on any tree model:
  - **Trunk bend:** a lean plus gusts that roll downwind across the scene, growing with height². Each vertex keeps its distance to the trunk base, so the crown arcs over instead of stretching.
  - **Branch sway:** grows with distance from the trunk axis.
  - **Leaf flutter:** each card flaps along its normal and shimmers, fading to nothing at its stem. Both faces of a card move together.
- **New material type `Foliage` (8)**, Inspector > Material > Shader > Foliage:
  - Leaves are alpha-cut through the Mask.
  - They flutter with the wind component.
  - The sun shines through them: `IsFoliage`/`FoliageTransmission` in `DeferredDirectionalLight.fx`, shadow-tested on the leaf's back too.
- **Cut-out sun shadows:** New `DrawLinearDepthAlpha` technique, used by `ShadowMapRenderModule` for every masked material under a directional light. Before, only point lights alpha-tested; Sponza's plants benefit too.
- **Foliage Wind component** (`foliage-wind`, `Engine/Components/FoliageWindComponent.cs`):
  - Settings: Trunk Bend, Branch Sway, Leaf Flutter, Wind Scale, Min Wind, Speed, Height (0 = the model's height).
  - It follows Environment > Wind Speed/Direction in Edit and Play and holds while paused.
  - `UpdateAll` (called from `MainSceneLogic.Update`) advances each tree's wind clock (faster in stronger wind, slower for taller trees) and puts a `FoliageWind` on the new `TransformMatrix.Wind`. It flags the transform as moved every frame so the shadow maps redraw.
- **Renderer plumbing:**
  - New `Engine/Renderer/Helper/FoliageWind.cs` (`FoliageWind`, `FoliageWindParameters`, `IFoliageWindModule`).
  - `MeshMaterialLibrary.Draw` sets the wind per material and per instance.
  - The G-buffer and shadow modules gained `ViewProjection`/`View`.
  - `Shaders.cs` gained `IdRenderEffectParameterViewProjection` and `IdRenderEffectWind`.
- **Anvil:**
  - Foliage Wind inspector (`FoliageWindComponentViewModel` + template).
  - Foliage in the Shader list.
  - New **GameObject > Nature > Tree** (also in the Hierarchy "+" menu): the tree with Foliage Wind attached.
- **Sample:** New `Content/Scenes/FoliageTest.obsc`: six trees of different sizes and rotations on rocky dirt, a 5 m/s breeze, an afternoon sun, and one tree sheltered from the wind (Wind Scale 0.4). It is not in the scene list.
- **Docs:** New `Docs/markdown/Foliage_Wind.md`. Updated `Material_Component.md` (Foliage shader), `Engine_Wiring.md` (frame loop, components, material library, materials, shadows, picking, "where to start") and `CLAUDE.md` (repo map + recipe).
- **Checks:** New `Tests/Components/FoliageChecks.cs`, and the GameObject menu check now covers Tree.
  - Without a GPU: wind state, inspector edits, save round-trip, cloning, and the sample scene.
  - With `--graphics`: the shaders compile; the tree's two parts and materials; the cut-out crown; motion over time with a planted trunk base; a rest pose when every layer is 0; flutter on the leaves only; wind in the shadow map; mask cut-outs in the sun's shadow map.

  All component checks pass. `--graphics` still stops at the existing pause-menu check (`PauseChecks`, whose UI files had uncommitted edits before this session). With that one check skipped, every graphics check passes, including all the foliage ones. I also looked at FoliageTest in the standalone engine (temporary boot into the scene, scene list restored afterwards), but not in Anvil.

- Claude

## Changed: A more realistic explosion in the particle sample (2026-10-12)

**Why:** The ParticleTest explosion was about 30 Additive Smoke Sheet particles at Brightness 4. They added up to flat, speckled orange blobs, with no soot, no smoke growing out of the fire and nothing thrown out but sparks.

- **Engine, Fireball Sheet texture:** New built-in `ParticleTexture.FireballSheet`, a 4 x 4 flipbook painted in `ParticleTextures.Fireball`. Each frame is a lumpy cloud of rolling billows. The temperature is hottest in the middle of each billow and drops in the crevices, at the rim and with age. Over the frames it goes white-hot, then orange and soot red, then dark grey soot that tears into wisps. Fire colours come from `FireRamp`. It is meant for Alpha blending, so the soot hides what is behind it while Brightness makes the fire glow. Anvil lists it automatically in the Texture box.
- **Sample (`ParticleTest.obsc`), the explosion is now seven systems:**
  - **Explosion Fireball:** Fireball Sheet with Alpha blend, Distance sort and Brightness 3. About 20 large particles burst out in two waves, stop on Drag 4.5, and rise on an upward Force with some Noise. Color over Lifetime darkens to grey once the fire has burned (the soot frames). Its light is stronger (Intensity 60, Range 20) and fades as the colour darkens.
  - **Explosion Smoke:** darker, delayed 0.25 s, rising faster (Force 2), in two bursts. Its gameobject sits 15 cm lower so it sorts behind the fireball when seen from above.
  - **Explosion Dust** (was Explosion Shockwave, which drew an Additive ring): a Circle shape on the ground throws Lit dust puffs outwards with strong Drag.
  - **Explosion Debris:** fewer, finer sparks with a little Drag.
  - **New Explosion Chunks:** 7-10 burning Glow fragments that fall with gravity, bounce off colliders and leave a smoke Trail through the **new Explosion Chunk Smoke** system (Play On Awake off, World).
  - **Explosion Flash:** shorter and smaller.
- **Docs:** New "A realistic explosion" section in `Docs/markdown/Particle_Systems.md` (also covers the station table, the texture list and implementation notes). Updated `Engine_Wiring.md` (change table) and `CLAUDE.md` (particle notes plus a recipe).
- **Checks:** The sample-scene check now expects seven one-shot explosion systems. It also checks for the Alpha-blended Fireball Sheet fireball, the Lit smoke and dust, and the chunks' Trail into a waiting World-space system. The existing "every texture draws" GPU check covers the new texture.

  All component checks pass. `--graphics` still stops at the existing pause-menu check (`PauseChecks`). Run on their own, every particle GPU check passes, including "the FireballSheet texture draws". I looked at the new explosion in a temporary offscreen render of its systems at 0.08-3.5 s (since removed), not in Anvil.

- Claude

## Added: Particle systems that emit light, and a more realistic campfire (2026-10-12)

**Why:** Particle effects couldn't light the scene. The campfire needed a separate static point light that didn't flicker, follow the flames or go out with them. Its flames were a single white teardrop texture tinted orange.

- **Engine, Lights module:** New `ParticleLightsModule` (`ParticleSystemComponent.Lights`, saved in the scene) with two modes, `ParticleLightMode`:
  - **System:** one light at the glow-weighted centre of the particles, eased so it glides, plus an Offset. With Alpha Affects Intensity it follows the particles' glow relative to their recent peak, so it fades when a fire stops or an explosion cools. Optional Cast Shadows.
  - **Per Particle:** lights on a share of the particles (Ratio), at most Max Lights (16), the brightest carriers first. Alpha Affects Intensity and Size Affects Range apply per light.
  - Shared: Color or Use Particle Color, Intensity, Range (a scene Point Light's scale), and Flicker + Flicker Speed (two octaves of noise; a System light also sways a few centimetres).
- **Engine, light pool:** New `Engine/Particles/ParticleLights.cs` holds engine-owned `PointLight`s, refreshed at the end of each simulation step (`ParticleSimulation.Lights`) and cleared with the particles. They are never added to `Scene.PointLights`, so they are not saved, picked or listed. New `ParticleSystemComponent.CollectLights` and `LightCount`.
- **Renderer:** `Renderer.Draw` copies the scene's point lights into a per-frame list (`_frameLights`) and appends the particle lights. That list feeds shadow maps, deferred lights, froxel fog, the forward pass and particles. The editor ID pass and light icons keep the scene's own list. `ForwardRenderModule.SetupLighting` now reallocates its light arrays only when the clamped light count changes, instead of whenever the list length changes.
- **Lit particles take point lights:** `ParticleRenderModule.SetPointLights` picks the 4 point lights that shine most on each Lit system. `Particles.fx` adds them with the deferred point light falloff and a wrap/back-light term, so smoke over a fire glows orange.
- **Flame Sheet texture:** New built-in `ParticleTexture.FlameSheet`, a 4 x 4 flipbook painted in `ParticleTextures.Flame`. A flame tongue is born as a low bulb (blue at its root), licks upwards, tears into wisps, lifts off and burns away. It is coloured by temperature through `FireRamp` (soot red, orange, yellow, pale yellow-white).
- **Anvil:** New **Lights** expander in the Particle System inspector (`ParticleSystemComponentViewModel` + `MainWindow.axaml`). Offset and Cast Shadows show for System; Ratio, Max Lights and Size Affects Range show for Per Particle.
- **Sample (`ParticleTest.obsc`):**
  - The Campfire is now Flame Sheet tongues: fewer, larger particles leaning with the wind, with a flickering System light (Intensity 6, Range 10, Flicker 0.35).
  - New **Campfire Core** system: a hot Glow bed at the base of the flames.
  - Removed the static "Campfire Light" point light.
  - The Spark Fountain has Per Particle lights. The Explosion Fireball has a System light that fades as it cools.
- **Docs:** New "Lights" and "A realistic fire" sections in `Docs/markdown/Particle_Systems.md`. Updated `Engine_Wiring.md` (component notes, renderer phase 1b, particle pass, change table) and `CLAUDE.md`.
- **Checks:** New `ParticleChecks.CheckLights` covers:
  - System position, offset, intensity, fading with the particles and going out;
  - Use Particle Color, Flicker and Cast Shadows;
  - Per Particle carriers, Ratio 0 and turning the module off;
  - Stop(clear) and `CollectLights`, including skipping disabled systems.

  Saving, inspector and sample-scene checks cover the module and the new campfire. A new GPU check confirms that point lights shade Lit particles, and the FlameSheet texture draws.

  All component checks pass. `--graphics` stops at an existing pause-menu check (`PauseChecks`: it expects 9 settings rows, and the uncommitted audio-volume menu work changed that). With that one check skipped, every particle GPU check passes. The new campfire was looked at in an offscreen render of its particle systems, not in Anvil.

- Claude

## Added: Script timers, coroutines, tweens, easing and maths/random helpers (2026-10-12)

**Why:** Scripts had only `DeltaTime`. Every delay, cooldown, repeat or smooth movement was a hand-written float countdown in `Update`.

- **Engine, scripting:** `ScriptBehaviour` is now `partial`. The new `Engine/Scripting/ScriptBehaviour.Timing.cs` adds:
  - Timers: `After(seconds, action)`, `Every(seconds, action, times)` (catches up on missed runs after a long frame) and `StartTimer(seconds)` (a countdown or cooldown with no action). `CancelAllTimers()` cancels them all.
  - Tweens: `Tween` for `float`, `Vector3` and `Color`, a 0-1 progress overload, and `MoveTo`/`MoveBy`/`ScaleTo`/`RotateTo` (quaternion slerp).
  - Coroutines: `StartCoroutine(IEnumerator)`, `StopCoroutine` and `StopAllCoroutines`.
  - `Time` (game-time seconds since the script started) and `FrameCount`.
- **Timer handle:** Timers and tweens return a `ScriptTimer` (`Engine/Scripting/ScriptTimer.cs`):
  - `Pause/Resume/Cancel/Complete/Restart`, `OnComplete`, and `Loop(cycles, pingPong)`.
  - State: `Elapsed/Remaining/Progress/Completed/IsDone/IsCancelled`.
- **Coroutine yields:** `Engine/Scripting/ScriptCoroutine.cs` adds `ScriptCoroutine`. A coroutine can yield:
  - `null` or a number of seconds;
  - `WaitForSeconds`, `WaitForSecondsRealtime`, `WaitForFrames`, `WaitUntil` or `WaitWhile`;
  - a `ScriptTimer`, another coroutine, or a nested `IEnumerator`.
- **Easing:** `Engine/Scripting/Ease.cs` adds the `Ease` enum: Linear, SmoothStep, and In/Out/InOut variants of Quad, Cubic, Quart, Sine, Expo, Circ, Back, Elastic and Bounce. `Ease` also works as a serialized script field. `Easing.Evaluate` gives a curve's value.
- **Maths and random:** `Engine/Scripting/ScriptMath.cs` adds two static classes.
  - `ScriptMath`: `Damp`/`DampAngle` (the same result at any frame rate), `SmoothDamp`, `MoveTowards`, `InverseLerp`, `Remap`, `Repeat`, `PingPong`, `DeltaAngle`, `Approximately`.
  - `ScriptRandom`: `Seed`, `Value`, `Range` (the `int` max is exclusive), `Chance`, `Sign`, `OnUnitSphere`, `InsideUnitSphere`, `InsideUnitCircle`, `Color`, `Pick`, `Shuffle`.
- **Timing rules:** Timers, tweens and coroutines advance after the script's `Update` in game time and end when the script stops (`Shutdown`).
  - While `GameFlow.Paused`, game-time timers hold even in scripts that update while paused. Pass `realtime: true` to keep one counting.
  - A callback that throws stops the script, like a throwing `Update`.
- **Sample:** New `Content/Scripts/TimerExampleScript.cs`, registered as **Timer Example**. Attach it to any gameobject: it breathes (a ping-pong scale tween), counts down with `After`/`Every`, then hops (a coroutine yielding `MoveTo`).
- **Docs:** New "Timers, coroutines and tweens" section in `Docs/markdown/Script_Behaviours.md`. Updated `Engine_Wiring.md` (7.4 Scripts) and `CLAUDE.md`.
- **Checks:** New `Tests/Components/ScriptTimingChecks.cs` covers:
  - timer runs, catch-up, pause/cancel/restart and cooldowns;
  - tween values, easing endpoints, ping-pong and `Complete`;
  - every coroutine yield kind;
  - game time against realtime while paused, and that timers run after `Update`;
  - cleanup on stop, and that an exception in a callback faults the script;
  - the transform tweens, the Timer Example, and `ScriptMath`/`ScriptRandom`.

  All component checks pass. The Timer Example was not run in Anvil.

- Claude

## Added: Music and sound effects volumes, and audio settings in the game menus (2026-10-11)

**Why:** The engine had only a master volume. Everything played on FMOD's master group, so music and sound effects could not be set apart, and scripts had no way to play music.

- **Engine, buses:** New `AudioBus` enum (`Effects`, `Music`, `Master`; saved by name) in `Engine/Recources/AudioManager.cs`.
  - `AudioManager.Initialize` creates FMOD channel groups `Music` and `Effects` under the master group; `Dispose` releases them.
  - New `MusicVolume`, `EffectsVolume`, `GetVolume(bus)`, `SetVolume(bus, volume)` and `IsMusicPlaying`, also on the `Audio` facade. Volumes clamp to 0-1 (an invalid number sets 1).
  - `PlayMusic` plays on Music (and takes `contentRelativePath`). `PlaySound`/`PlaySound3D` take an optional `bus`, Effects by default.
  - `Audio.Instance` is now set before FMOD starts, so the volume settings keep their values even without FMOD. `Audio.MasterVolume` reads 1 (was 0) before audio exists.
- **Scripts:** `ScriptBehaviour.PlayMusic(clip, volume, loop)` and `StopMusic()`. `PlaySound`/`PlaySound3D`/`PlaySoundAt` take an optional `bus`.
- **Audio component:** New `Output` (Effects or Music), saved by name, with an Output dropdown in Anvil's Inspector. Changing it while playing restarts the clip on the new bus.
- **Menus:** `MenuSettings.Audio()` (Master volume, Music volume, Sound effects volume, 10% steps) plus `MusicVolume()`, `EffectsVolume()` and `Volume(name, description, bus)`.
  - The main menu and the pause menu Settings pages start with the three rows. The main menu's Settings description now mentions sound.
  - Both settings lists now show 8 rows at a time and scroll with the selection, with "‹ more" / "more ›" hints (`#settings-scroll-up/down` in `MainMenu`/`PauseMenu` `.xml`/`.css`). The pause menu list was already full.
- **Docs:** New `Docs/markdown/Audio_Volume.md` (buses, API, menu rows, saving the volume, adding a bus). Updated `Audio_Architecture.md`, `Script_Behaviours.md`, `Engine_Wiring.md` and `CLAUDE.md`.
- **Checks:** `Tests/Components/Program.cs` checks bus volumes and clamping, the menu rows and the Output save format. With `--audio` it checks on FMOD that Audio components play on the Effects group, `PlayMusic` on the Music group, and that changing Output moves a playing clip. All component checks pass with `--audio`. The menus were not run and checked on screen.

- Claude

## Added: Water splashes, raindrop rings on water and the WaterTest sample scene (2026-10-11)

**Why:** Objects dropped into water floated or sank without any visible impact, rain didn't touch water surfaces, and no scene was set up for testing water physics and the water shader.

- **Engine, water contacts:** `ScenePhysics.UpdateWaterContacts` runs after each physics step. It checks every Dynamic body (with or without Buoyancy) against the water volumes of that step.
  - A body is in when its collider's bottom drops below the wave height under its centre. It is out when the bottom rises more than `WaterExitMargin` (5 cm) above it, so floaters don't flicker in and out.
  - Each crossing is a new `WaterContact` (`Engine/Physics/WaterContact.cs`): point, velocity, speed, radius, mass.
  - Crossings go to the new events `ScenePhysics.WaterEntered`/`WaterExited`, then to the new script hooks `ScriptBehaviour.OnWaterEnter`/`OnWaterExit`.
  - Also new: `ScenePhysics.IsInWater` and `RaycastWater` (ordinary raycasts ignore water).
- **Engine, splashes:** New `Engine/Particles/WaterSplashes.cs`, owned by `MainSceneLogic.WaterSplashes`. It is connected to the water events, updated each frame (frozen while paused) and cleared on scene swap and Stop.
  - Entries at 1.2 m/s or faster throw a crown of droplets, a central jet for hard hits and a spray puff, scaled by speed and body size. The droplets come from a pool of 12 engine-owned particle systems that have no gameobject. They die when they land back on the water.
  - Slower entries, exits and every splash leave a ring.
  - Script API: `ScriptBehaviour.Splash(point, speed, radius)`, `WaterSplashes` (`AddRipple`, `Enabled`, `Splashed` event, counts).
- **Rendering:**
  - `ParticleRenderModule.Draw` takes `extraSystems` (the splash droplets).
  - `WaterRenderModule` passes up to 16 rings (`SplashCount/SplashPositions/SplashShapes`) and `RainRipples` (the weather's puddle-ripple strength) to `Water.fx`.
  - `Water.fx` has two new functions. `SplashRings` draws expanding wave packets with bubbly foam where bodies went in; this foam shows even when the material's Foam is 0. `RainRings` draws raindrop rings that fade with distance and pixel size.
- **Sample:** New `Content/Scenes/WaterTest.obsc`, added to the end of the scene list.
  - A rainy deck with a pool (gentle waves, underwater lights, raft, buoys, a barrel, a sunken crate) and a wave tank (0.9 m swell, boat, crates, ball).
  - A diving tower and lamp posts.
  - New `Content/Scripts/WaterTestScript.cs` ("Water Test", registered) with HUD `Content/UI/WaterTest.xml/.css`. Click drops a beach ball, crate, plank or boulder (1-4) from an adjustable height. It also has volleys, splash-only, pool wave presets, rain toggle and intensity, automatic drops, time of day and clear. Waves and dropped objects are restored on Stop.
- **Checks:** New `Tests/Components/WaterSplashChecks.cs`:
  - entry speed, point and radius; hooks fire once; non-buoyant and outside bodies;
  - no flicker while floating; exits; water raycasts;
  - splash droplets rise and die at the surface; ring ageing, pause and limits; slow entries; slot reuse; invalid input; Clear; Disabled;
  - the sample scene's setup, plus an 8 s physics run: every floater stays on its water, the sunken crate stays on the floor, and nothing splashes at Play start.
  - `MaterialGraphicsChecks` (`--graphics`) checks on the GPU that splash rings and rain rings change the rendered water.
  - All component checks pass, with and without `--graphics`. The scene was also run in the standalone engine and checked from screenshots (splashes, rings, floaters, HUD).
- **Docs:** New `Docs/markdown/Water.md`. Updated `Script_Behaviours.md` (Water Test, Water helpers), `Engine_Wiring.md` (frame order, water contacts, pass 17, ownership, where to start), `Weather.md`, `Material_Component.md`, `Particle_Systems.md` and `CLAUDE.md`.

- Claude

## Added: SaveData, save and load files from scripts (2026-10-11)

**Why:** Games had no way to keep progress, settings or high scores between runs. The sample menus even note that their settings "are not saved".

- **Engine:** New static `SaveData` (`Engine/Logic/SaveData.cs`, namespace `Engine.Logic`), callable from scripts, components and engine code.
  - **Objects:** `Save<T>`, `SaveAsync<T>`, `Load<T>(name, fallback)` and `TryLoad<T>`. Saved as indented JSON: public fields and properties, enums by name, and `Vector2/3/4`, `Quaternion`, `Color`, `Point` and `Matrix` as number arrays. Loading accepts any case, comments, trailing commas and a byte order mark. `SaveData.JsonOptions` exposes these settings.
  - **Text and bytes:** `SaveText/LoadText` and `SaveBytes/LoadBytes`.
  - **Managing saves:** `Exists`, `Delete` (with the backup), `List(subfolder)` (names you can load directly), `GetLastWriteTime`, `GetPath` and `Flush`.
  - **Folder:** `%LOCALAPPDATA%/<game name>/Saves`, where the game name is the Game Settings window name. Play inside Anvil and the built game share it. `SaveData.Folder` overrides it.
  - **Names:** relative paths. A name without an extension gets `.json`. Names that are rooted, use `..`, contain invalid characters or end in `.bak`/`.tmp` throw `ArgumentException`.
  - **Safety:** every write goes to `<file>.tmp`, is flushed, then replaces the file, keeping the previous one as `<file>.bak`. A damaged save loads from its backup. Writes to one file stay in order, including async ones. Reads wait for pending writes. Disk and format errors are logged and returned as false or the fallback, never thrown.
  - `Engine.UnloadContent` calls `SaveData.Flush()`, so async saves finish before exit.
- **Checks:** New `Tests/Components/SaveDataChecks.cs` covers:
  - the default folder and round trips of every supported type;
  - subfolders and hand-edited JSON;
  - backups and fallbacks;
  - text and bytes;
  - `List`, `GetLastWriteTime` and `Delete`;
  - refused names;
  - async ordering, snapshots and `Flush`.
  All component checks pass. The examples in the new doc were compiled against the engine.
- **Docs:** New `Docs/markdown/Save_Data.md`. Also updated `Script_Behaviours.md` (Game flow table), `Engine_Wiring.md` (static state, where to start) and `CLAUDE.md`.

- Claude

## Added: Editor ground grid, toggled from Anvil's viewport toolbar (2026-10-11)

**Why:** The viewport had no reference for where the ground is (Z = 0), so it was hard to judge heights and place objects on the floor.

- **Engine:**
  - New `GridRenderModule` + `Content/Shaders/Editor/Grid.fx` (added to `Content.mgcb`): an infinite grid on the ground plane, drawn as one full-screen pass over the final image, after `DrawIds` and before outlines and gizmos.
  - Each pixel's view ray is cut with the plane. Lines are anti-aliased with screen-space derivatives. Three levels (1, 10 and 100 cells) fade in and out with how many pixels a cell covers, so the grid stays readable from any height. The grid fades with distance and at grazing angles.
  - The X axis is drawn red and the Y axis green.
  - Geometry in front of the plane hides the grid (linear G-buffer depth). A floor lying on the plane keeps the grid visible.
  - Only drawn in edit mode: never in Play or in the standalone game.
  - New settings in `GameSettings`: `e_showgrid` (default on), `e_gridheight` (ground Z, 0), `e_gridcellsize` (1 m) and `e_gridfadedistance` (250 m).
- **Anvil:** New **Grid** button (grid icon) in the viewport toolbar, before Stats. `MainWindowViewModel.IsGridVisible` / `ToggleGridCommand` set `e_showgrid` on the game thread. The toggle isn't saved: every session starts with the grid on.
- **Checks:** New `Tests/Components/GridChecks.cs`:
  - Run: the toggle reaches the engine through the bridge.
  - `--graphics`: the grid draws below the horizon, leaves the sky clear, is hidden behind nearer depth, draws coloured axes, and draws nothing when off or in Play. Set `OBSIDIAN_GRID_PNG` to save the frame.
  - All component checks pass, with and without `--graphics`. The look was checked on that offscreen frame, not in the Anvil viewport.
- **Docs:** `Engine_Wiring.md` (module order, Draw step 22, where to start) and `CLAUDE.md`.

- Claude

## Added: Indoor god rays (Fog Volumes, per-scene fog), fixed shafts facing the sun and objects vanishing in view (2026-10-11)

**Why:** GodRayTest's shafts looked right from the side but not when facing the light, nothing like a dark attic with beams through a hole in the roof, and stretched objects (the roof slats) disappeared while still on screen. Four causes, found by rendering GodRayTest in a hidden engine instance:
1. Culling sized every bounding sphere by `Scale.X` only, so a 3 × 60 slat got a sphere 20× too small. It was culled from the view as soon as its centre left the screen, and from the sun's shadow map too, which also removed the gaps between shafts.
2. Facing the sun, a shaft sits in front of the sky (the gap it shines through), and `DeferredCompose.fx` multiplied all fog on sky pixels by Sky Fog Strength (0.1).
3. Fog density is 0 within 30 m of the camera and ramps to full only at 400 m, so shafts inside a room had no fog to light. Fog dense enough for indoor shafts whites out the open air, and the fog settings were global and never saved.
4. Eye adaptation lifted a dark room to near-white (+3 EV).

- **Engine:**
  - `MeshLibrary.UpdatePositionAndCheckRender` (view and shadow-map culling) sizes the sphere by the largest axis scale of the world matrix.
  - Sky pixels keep the froxel fog in front of them up to **Sky Shaft Distance** (default 200 m) at full strength; only the haze beyond it is scaled by Sky Fog Strength.
  - Volumetric fog is per scene: `EnvironmentSettings` gains `FogDensity`, `FogAbsorption`, `FogSunScatter`, `FogLightScatter`, `FogAnisotropy`, `FogStartDistance`, `FogFullDistance`, `FogNearDensity` (new: fraction of the density kept before Start), `FogSkyStrength`, `FogSkyShaftDistance` and `MaxAutoExposure`. Defaults equal the old global values, so older scenes look the same. `Renderer.ApplySceneFog` copies them into `GameSettings.g_Froxel*` every frame (new `g_FroxelNearDensity`, `g_FroxelSkyShaftDistance`), and `AutoExposureFilter.SceneMaxExposure` caps eye adaptation (it can only lower the global Max EV).
  - New **Fog Volume** component (`FogVolumeComponent`, type id `fog-volume`): Density and Edge Fade inside a box (the gameobject's transform, like a Cube), without the distance ramp. Its mesh is hidden while enabled. `FroxelRenderModule.SetFogVolumes` sends up to 8 boxes to `Froxel.fx` (`FogVolumeDensity`); `DensityAt` matches the shader.
- **Anvil:**
  - Inspector > Environment gains a **Volumetric Fog** section with the fields above and **Reset fog**.
  - Post Processing > Volumetric Fog keeps only Enable Fog and History.
  - Add Component > **Fog Volume** (Density, Edge Fade).
- **Sample:** `GodRayTest.obsc` gains a closed attic at (-105, 0): an east window, a slatted roof skylight, rafters, a couch and a crate, and an **Attic Dust** Fog Volume. The day/night cycle is off (the saved sun at (-0.6, 0.1, -0.8) is used), and Max Auto Exposure is 0 EV. The hall outdoors keeps the default fog.
- **Checks:** new `Tests/Components/FogChecks.cs` covers scene fog (inspector, renderer copy, save/load, old scenes, normalizing, reset), Fog Volume (Add Component, inspector, box and edge fade, collection, mesh hiding, save, clone, removal) and culling a stretched mesh. `SampleSceneChecks.RunGodRays` is updated for the attic. All component checks pass, with and without `--graphics`. The look was checked on offscreen frames of the real engine (attic from below the skylight and towards the window, hall from the side), not in the Anvil viewport.
- **Docs:** `Scene_Lighting_and_Fog.md` (Volumetric fog, Fog Volume, GodRayTest, current issues), `Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Added: Volumetric particle systems and Counter-Strike 2 style voxel smoke (2026-10-11)

**Why:** Smoke made of billboards looks flat up close, can't be walked into and can't be shot through. A Volumetric option draws a particle system as a lit volume, and a Voxels source recreates the CS2 smoke grenade: it floods the space around it, stays out of walls, and bullets and HE grenades open holes in it.

- **Engine:**
  - New **Volumetric** module on the Particle System (`ParticleVolumetricModule`, saved as `Volumetric`). Settings: Enabled, Source (`ParticleVolumeSource.Particles` / `Voxels`), Draw Particles, Density, Noise Erosion/Scale/Speed, Steps, Refill Time. Particles source: Resolution. Voxels source: Voxel Size, Volume, Max Radius, Expand Time, Fade Time, Flatten.
  - New `Engine/Particles/ParticleVolume.cs` (GPU-free) holds the density grid and is updated at the end of each simulation step.
    - Particles source: each particle adds a soft ball of density to a grid fitted around the particles.
    - Voxels source: a flood fill from the emitter over 26 neighbours. A step only happens when `ScenePhysics.RaycastStatic` finds no Static collider between two voxel centres. Fill order is ellipsoidal distance, or path length around walls, plus a slow noise for billows. Each voxel casts one ray to the sun, so smoke under a roof gets only sky light.
    - The smoke blooms over Expand Time, holds while the system emits (Duration), then dissipates from the outside in over Fade Time.
    - Holes are capsules (at most 16) that shrink as they refill.
  - `ParticleSystemComponent` gains `CarveTunnel`, `CarveHole`, `Opacity`, `Volume`, `HasVolume`, and the scene-wide statics `CarveTunnels`, `CarveHoles`, `VolumeOpacity`.
  - `ParticleStepContext` gains `RaycastStatic` and `SunDirection`.
  - A voxel smoke keeps its system playing (`IsAlive`) until it has faded.
  - `Play()` now restarts emission on a finished cycle whose particles are still fading out. Before, it did nothing.
  - `ParticleRenderModule` uploads each volume into a `Texture3D` (only when it changes) and draws it with the new `Volume` technique in `Shaders/Forward/Particles.fx`. Volumes are interleaved far to near with the billboard systems.
    - The `Volume` technique is a scissored full-screen raymarch up to the scene depth, jittered per pixel and frame (TAA smooths it).
    - It uses a tiling 32³ detail noise (Worley + value noise, domain-warped) and analytic carves.
    - Lighting: the sky, plus the sun marched through the volume with a multiple-scattering term and a Henyey-Greenstein phase. Output is premultiplied.
  - `NpcComponent.CanSee`: smoke hiding more than `SmokeBlocksSight` (90%) of the view blocks sight. Hearing still works.
  - `PhysicsSystem.RayCast` returns no hit on a disposed system instead of throwing.
- **Anvil:** a **Volumetric** expander in the Particle System inspector. The voxel settings show only for the Voxels source, and Resolution only for the Particles source.
- **Sample:** `Content/Scenes/SmokeTest.obsc`, added to the scene list. It has smokes in the open, in a corridor and in a roofed room, a thrown smoke, a Particles-source smoke stack and an HE flash. It comes with `Content/Scripts/SmokeTestScript.cs` (`smoke-test`; G throw, Click shoot, H HE blast, R restart, V volumetric on/off) and `UI/SmokeTest.xml/.css` (crosshair and HUD).
- **Checks:** in `Tests/Components/ParticleChecks.cs`.
  - Headless: particles splatting, voxel bloom count, walls/floor/corridor/roof, sunlight, tunnels and holes refilling, dissipation lifecycle, component and scene-wide API, save/load, inspector, sample scene.
  - `--graphics`: the Volume technique, depth occlusion, lit, and the Particles source.
  - All component checks pass, with and without `--graphics`. The look was checked on offscreen renders through the real shader. The full SmokeTest scene was not run in Anvil.
- **Docs:** `Docs/markdown/Particle_Systems.md` (Volumetric section, script API, how it works, limits), `Engine_Wiring.md`, `CLAUDE.md`.

- Claude

## Added: Edit > Project Settings with Delete Project (2026-10-11)

**Why:** There was no way to start over from an empty project in Anvil. Edit > Preferences was an empty placeholder, so it became Project Settings, with a red Delete Project button.

- **Anvil:**
  - **Edit > Project Settings...** (replaces the unused Preferences...). The new `ProjectSettingsWindow` + `ProjectSettingsViewModel` show the project name, Content folder and scene count.
  - A red **Danger Zone** in that window has **Delete Project...**. It lists every item that would be removed, needs the project name typed to confirm, and is disabled during Play.
  - Deleted source files go to the Recycle Bin. `MainWindowViewModel.MoveToRecycleBin` is now shared with Delete in the Assets panel.
- **New `Engine/Recources/ProjectReset.cs`:**
  - `Plan` (read-only) lists what a reset removes. `Run` removes each item with its Content.mgcb entries and its built copies (mgcb output, the executable's `Content`, `Engine/bin/*/*/Content`).
  - `Run` writes default settings: GameInfo, no intro videos, Steam off, no icon or build folder, and a scene list with only `Scenes/Main.obsc`.
  - `KeptPaths` keeps what the engine loads at boot: shaders, fonts, `System`, the built-in models in `GameObjects` and the scripts. Scripts are compiled into Engine.dll, so deleting them would break the build.
- **Engine:**
  - `IEditorBridge.EnqueueResetProject` swaps in an empty "Main" scene, unregisters every imported model, runs the reset, adds the default sun and saves `Scenes/Main.obsc`.
  - `MainSceneLogic.AddDefaultSun()` is split out of the boot scene setup.
  - `ContentManifest.Unregister(relPath, manifestPath)` is a new overload.
- **Checks:**
  - `Tests/Components/ProjectResetChecks.cs`: the plan on the real Content (read-only), a full reset of a fake project in a temp folder (files, manifest, built copies, the guard on a user `Content` folder, default settings), and the dialog's confirmation and Play lock.
  - Delete Project was never run on the real project.
- **Docs:** `CLAUDE.md` (recipe), `Engine_Wiring.md` section 11.

- Claude

## Changed: Anvil World panel for the voxel world (2026-10-11)

**Why:** World generation is a separate job from the sky, fog and weather settings, so it gets its own place next to Environment.

- **Anvil:** a **World** button in the viewport toolbar, next to **Environment**. It opens a new **World** inspector panel (`MainWindowViewModel.IsInspectorWorldView`, `InspectorView == "World"`).
- The **Voxel World** section moved out of the Environment panel into the World panel. It still binds to `EnvironmentViewModel` and saves in `EnvironmentSettings`, so scenes and scripts are unchanged.
- **Docs:** `Voxel_World.md`, `CLAUDE.md`, the doc comments that pointed to "Environment > Voxel World", and the inspector panels in `Engine_Wiring.md` (section 11).

- Claude

## Added: Unity-style particle systems (Particle System component) and the ParticleTest sample (2026-10-11)

**Why:** The engine had no general particle effects (only the weather's rain/sand/snow). A gameobject can now carry a Particle System modelled on Unity's: modules for emission, shape, motion, colour/size over lifetime, collisions, flipbooks and sub-emitters, editable in Anvil's inspector, previewed while editing and drivable from scripts.

- **New `Engine/Particles/`:**
  - `ParticleModules`: the module settings (Main, Emission + Bursts, Shape, Velocity/Limit Velocity/Force over Lifetime, External Forces, Noise, Color/Size/Rotation over Lifetime, Collision, Texture Sheet Animation, Sub Emitters, Renderer), `ParticleRange` (constant or random between two), `ParticleCurve`, `ParticleGradient`, and compact `[x,y,z]`/`[r,g,b,a]` JSON converters. Enums are saved by name.
  - `ParticleSimulation`: the CPU simulation of one system (GPU-free). Looping cycles with rate over time, rate over distance and bursts; particles born mid-frame are pre-aged; Local space follows the gameobject; Plane and World (physics raycast) collisions with a `Collided` event; Birth/Trail/Collision/Death sub-emitters; Play/Stop/Pause/Clear/Emit/EmitAt/Prewarm.
  - `ParticleTextures`: built-in textures painted at startup (Soft Circle, Glow, Spark, Smoke, a 4 x 4 Smoke Sheet flipbook, Flame, Star, Ring, Square) with mipmaps; Custom loads a content texture and falls back to Soft Circle.
- **New `Engine/Components/ParticleSystemComponent.cs`** (type id `particles`, Add Component > Particle System): the script API (`Play`, `Stop`, `Pause`, `Restart`, `Emit`, `EmitAt`, `Simulate`, `ParticleCollided`, `ParticleCount`, `IsAlive`...), Play lifecycle, and an edit-mode preview of Play On Awake systems. **Hide Mesh** hides the gameobject's marker mesh during Play.
- **Rendering:** new `ParticleRenderModule` + `Content/Shaders/Forward/Particles.fx` (in `Content.mgcb`), drawn after water and before the weather: one instance buffer per frame, instanced quads (Billboard, Stretched, Horizontal, Vertical), Alpha or Additive, per-system sort modes, HDR brightness for bloom, optional sun + sky lighting, soft particles and occlusion from the linear G-buffer depth.
- **Engine:**
  - `TransformMatrix.Hidden` (skipped by `MeshMaterialLibrary.Draw`, shadows and picking included).
  - `MainSceneLogic.Update` runs `ParticleSystemComponent.UpdatePreviews` outside Play.
  - `IEditorBridge.EnqueueAddBasicEntity` takes an optional name, scale and component ids (generic, used by the new menu entry).
- **Anvil:** a Particle System inspector (`ParticleSystemComponentViewModel` + template in `MainWindow.axaml`) with one expander per module, colour pickers, and rows for bursts, gradient/curve keys and sub-emitters; **GameObject > Effects > Particle System** and the Hierarchy **+** menu add a small marker sphere with a Particle System.
- **Sample:** `Content/Scenes/ParticleTest.obsc` (appended to the scene list): campfire (flames, lit flipbook smoke in the scene wind, embers), a spark fountain bouncing off the ground and a deflector, fireworks built from Trail/Death sub-emitters, a magic vortex with ground rings and a comet trailing by distance, and a five-system explosion. `Content/Scripts/ParticleTestScript.cs` (Space explosion, Click sparks, F fireworks, P pause, R restart) with the HUD `Content/UI/ParticleTest.xml/.css`.
- **Docs:** `Docs/markdown/Particle_Systems.md`; `Engine_Wiring.md` (frame order, component order, render modules and pass table).
- **Checks:** `Tests/Components/ParticleChecks.cs` (simulation, every module, sub-emitters, saving, bridge + inspector, Play lifecycle and preview, sample scene) and a `--graphics` check that every texture and render mode draws through the real shader and particles behind geometry are hidden. `GameObjectMenuChecks` covers the new menu entry.

- Claude

## Added: Voxel world (Environment > Voxel World) and the VoxelTest sample (2026-10-11)

**Why:** The engine had no way to make block terrain. A scene can now generate a voxel world from a few Environment settings. It is drawn by the deferred renderer, solid for physics, and editable from scripts. A sample scene shows digging and building in first person.

- **New `Engine/Voxels/`:**
  - `VoxelBlock`: 11 blocks stored as bytes (Air, Grass, Dirt, Stone, Sand, Snow, Wood, Leaves, Planks, Brick, Lamp), the surfaces each face shows, and `VoxelTerrain` (Flat, Hills, Mountains, Islands, saved by name).
  - `VoxelWorld`: the block grid in 32³ chunks, centred on X/Y = 0 with its floor at a set Z.
    - `GetBlock`, `SetBlock`, `FillBox`, `FillSphere`.
    - A grid `Raycast` that returns the hit block, the adjacent empty cell, the face normal and the point.
    - `TryGetSurface`.
    - Dirty-chunk tracking: edits on a chunk border mark the neighbour too.
    - The bottom layer can't be edited.
  - `VoxelGenerator` and `VoxelNoise`: deterministic seeded terrain.
    - A height field per terrain type, then grass over dirt over stone.
    - Sand at the waterline, bare stone on cliffs, snow above 70% height on mountains.
    - Spaghetti caves and trees. The column passes run in parallel.
  - `VoxelMesher`: greedy meshing per surface, plus a coarser collision mesh that merges across surfaces.
    - The world's underside isn't meshed, and faces between chunks are hidden in both.
    - Triangles wind clockwise seen from outside, which both the culling and BEPU's one-sided triangles expect. A GPU check proves it.
  - `VoxelTextures`: each surface is painted in code (16 x 16 pixel art scaled to 64², with mipmaps) together with a normal map.
    - `VoxelSurfaceStyle` sets roughness, emboss strength and rain response.
    - Every surface except the Lamp uses the Wet Surface type, so rain soaks the terrain. The Lamp is Emissive.
  - `VoxelSystem` (`MainSceneLogic.Voxels`): keeps the active scene's world in step with its settings, before each physics step.
    - It builds on a worker thread while editing, and synchronously during Play.
    - Each chunk's surfaces register as `ModelMeshPart`s in the `MeshMaterialLibrary`, so the G-buffer, shadows, reflections and picking draw them. Chunks have ID 0.
    - Each chunk gets a static BEPU mesh.
    - Script edits remesh only the touched chunks.
    - The sea is a unit quad drawn by the water pass.
    - The world is reset on a scene swap and regenerated on Stop when Play changed it.
- **Engine:**
  - `EnvironmentSettings` gets `Voxels`, `VoxelTerrain`, `VoxelSeed`, `VoxelWorldSize`, `VoxelWorldHeight`, `VoxelBlockSize`, `VoxelBaseHeight`, `VoxelCaves`, `VoxelTrees`, `VoxelSeaLevel` and `VoxelCollision`. They are clamped in `Normalize`, saved in the scene's Environment, and old scenes load with the world off.
  - New `MeshMaterialLibrary.Unregister(part, transform)` for geometry that isn't a gameobject.
  - `MainSceneLogic`: `Voxels` and `VoxelWorld`, the voxel sync at the top of `UpdatePhysics`, `Reset` in `OnSceneChanged`, and `OnPlayStopped` on Stop.
  - New `ScriptBehaviour.Voxels`. During Play it builds a missing world on demand, so scripts can use it in `Start`.
- **Anvil:** a **Voxel World** section in the Environment panel:
  - "Generate a voxel world", then Terrain, Seed with **New seed**, Size, Height, Block size, Floor Z, Trees, Sea level, Caves and Collision.
  - A size summary in blocks and metres, and a short help text.
- **Sample:** `Content/Scenes/VoxelTest.obsc` is appended to the scene list.
  - A 128 x 128 x 64 world of hills (seed 1337) with caves, trees and lakes, under the day/night sky.
  - The Player capsule runs the new **Voxel Test** script (`Content/Scripts/VoxelTestScript.cs`) with its HUD (`Content/UI/VoxelTest.xml/.css`): a first-person builder with a 10-block hotbar.
  - Left mouse digs. A right click or F builds. B blasts a crater, G throws a physics ball, V flies, N makes a new world, T advances the time and R reloads.
  - Four glowing bars frame the face under the crosshair.
- **Docs:** new `Docs/markdown/Voxel_World.md`. `Engine_Wiring.md`, `Script_Behaviours.md` and `CLAUDE.md` are updated.
- **Checks:** new `Tests/Components/VoxelChecks.cs`:
  - settings, clamping and save/load
  - deterministic generation for each terrain
  - grid edits and raycasts
  - meshing: face counts, merging, chunk borders, winding, UVs
  - painted textures
  - chunk colliders in BEPU, including one-sidedness and a dropped box coming to rest on the blocks
  - async and sync builds, Stop, switching off and scene swaps
  - the Inspector
  - the VoxelTest sample played with real physics: land, dig, build, walk, blast, throw, new seed, Stop
  - with `--graphics`: the library registration and a culling check on the GPU.
  All checks pass, with and without `--graphics`.
- Measured: the sample world builds in about 100 ms (about 55 000 triangles, about 110 draw parts). A 96-high Mountains world takes about 300 ms.
- Known limits (see the doc):
  - Edits aren't saved, and there is no editor sculpting.
  - Lamps don't light their surroundings.
  - Only opaque cubes.
  - The sea has no buoyancy.
  - NPC navigation grids ignore voxels.
- Found while building it, not changed: `DeferredEnvironmentMap.fx` builds the view vector differently for non-Wet-Surface pixels, which washes out rough Basic materials. It is listed under sharp edges in `Engine_Wiring.md`.

- Claude

## Added: LOD (level of detail) component and the LodTest sample (2026-10-10)

**Why:** Every gameobject always drew its full model, however far away it was. The LOD component lets a gameobject draw simpler models in the distance, or nothing at all past a cull distance.

- **New `LodComponent`** (`Engine/Components/LodComponent.cs`, type id `lod`, Inspector > Add Component > **LOD**).
  - `Levels`: each level is a model key and the camera distance it starts at. `CullDistance` draws nothing from there on (0 = never).
  - Switching back to a finer level needs the camera 5% closer, so a camera resting on a boundary doesn't flicker.
  - Works in the editor viewport and in Play. Shadows, picking and every render pass use the current level. Physics, SDFs and bounds keep the gameobject's own model.
  - Scripts read `CurrentLevel` (0 = own model, 1..n = a level, -1 = culled).
- **Mesh library.** `MeshLibrary` stores a LOD level per registered instance (`LodLevels`), and `MeshMaterialLibrary.Draw` skips instances that aren't at their gameobject's current level (`TransformMatrix.LodLevel`). `BasicEntity.RegisterInLibrary` registers the LOD models as levels 1..n, and `DeleteFromRegistry` removes them all again. `Renderer.Draw` picks the levels once per frame, before the shadow maps (`MeshMaterialLibrary.SelectLevelsOfDetail`).
- **Anvil inspector.** `LodComponentViewModel`: one row per level (model picker, distance, Remove), Add Level, and Cull Distance.
- **Sample:** `Content/Scenes/LodTest.obsc`. A row of spheres turns into cubes at 20 m and is culled at 50 m. It is not in the scene list; open it from the Assets panel.
- **Docs:** new `Docs/markdown/Level_of_Detail.md`; `Gameobject_Components.md` and `CLAUDE.md` updated.
- **Checks:** new `Tests/Components/LodChecks.cs`. It covers level selection and hysteresis, culling, add/edit/remove through the bridge and inspector, save/load, cloning and the sample scene. With `--graphics` it also checks the mesh library registration with real models.
- Note: the built-in `StanfordDragon` and `StanfordDragonLowpoly` aren't a usable LOD pair. Their sizes differ by about 18%, and `dragon_lowpoly` is actually the denser mesh (about 15k triangles against about 500).

- Claude

## Added: Engine wiring document (2026-10-10)

**Why:** No single document explained how the engine is wired at a low level. The topic docs each cover one feature. This one shows who creates what, in which order, on which thread, and how one frame flows through the systems.

- **New `Docs/markdown/Engine_Wiring.md`.** It covers:
  - Assemblies and how each kind of file reaches the game: mgcb, scripts compiled into `Engine.dll`, loose files.
  - The thread model, standalone and in Anvil.
  - The exact boot order, including why `Globals.content` must be set before `Shaders`.
  - The per-frame Update/Physics/Draw timeline and its one-frame lags.
  - The static globals.
  - The scene model, how scenes swap, and the ID/color encoding.
  - The transform dirty-flag lifecycle.
  - Components, scripts and Play mode, including scene loads during Play.
  - BEPU sync and contact dispatch.
  - The renderer: the `MeshMaterialLibrary` structure, a pass-by-pass render target table, the G-buffer layout, picking, shaders and settings.
  - Assets and scene files, the editor bridge, input, GameUI and audio.
  - A "where to start" table.
- It also lists sharp edges found while mapping the code. No code was changed. The list includes:
  - Scene files can't save runtime-imported models (`SceneSerialization` resolves keys from the public fields of `Assets` only).
  - `Input.WasKeyPressed` ignores Anvil-forwarded keys.
  - The Delete-key path in `EditorLogic` skips component `OnStop` and the physics detach.
  - The debug-entity picking loop indexes `dirLights`.

- Claude

## Added: NPC pathfinding and behaviour (NPC component), and the NpcTest sample (2026-10-10)

**Why:** The engine had no way to make computer-controlled characters walk around a level or react to the player. This adds pathfinding, sight, and a few basic actions for when an NPC sees the player, plus a scene to try them in.

- **Engine: navigation grid** (`Engine/AI/NavGrid.cs`, `Engine/AI/Navigation.cs`).
  - `NavGrid` is a height field of 0.25 m cells, built by casting one ray down per cell through the **static** colliders. Dynamic bodies (crates, characters) are ignored.
  - A cell is walkable when its surface is at most 40° steep and nothing within the agent's clearance is a wall, a ledge or a hole. The clearance is the agent radius plus half a cell. Walking between cells allows steps up to 0.45 m, plus the slope over the distance, so ramps work.
  - Connected areas are labelled as regions. `FindPath` runs A* (8 neighbours, no corner cutting), then shortens the result to straight walkable segments. A goal it can't reach gives a path to the closest reachable point, with `complete` false.
  - Also: `TryRandomPoint`, `TryFleePoint`, `LineWalkable`, `NearestWalkable`, `TryGetHeight` and `IsReachable`.
  - `NavGridSettings` sets the agent radius, step, slope and cell size. 0 or `new NavGridSettings()` means the defaults.
  - `Navigation.For` shares one grid per physics scene and agent size. It rebuilds the grid when static colliders change, at most every 30 frames. `Navigation.Invalidate()` forces a rebuild.
- **Engine: physics.** New `ScenePhysics.RaycastStatic`, which uses a new `staticOnly` option of `PhysicsSystem.RayCast`. New `ScenePhysics.Frame`.
- **Engine: new NPC component** (`Engine/Components/NpcComponent.cs`, type id `npc`, Add Component > **NPC**).
  - Idle behaviour (`NpcIdleBehaviour`): Stand, Wander (Wander Radius) or Patrol (Patrol Points, a comma-separated list of gameobject names), with a Wait Time at each point.
  - Sight: a Target name (`Player`), Sight Range, Field of View around +Y, Hearing Range (any direction), and two line-of-sight rays from Eye Height, every 0.1 s.
  - On sight it is Alerted (it stops and faces the target for Reaction Time), then reacts (`NpcReaction`):
    - **Chase**: runs after the target and attacks within Attack Range, every Attack Cooldown seconds. An attack is an impulse of Attack Force on the target's body.
    - **Follow**: keeps Follow Distance.
    - **Flee**: runs Flee Distance away, again and again.
    - **Watch**: turns to face the target.
  - After losing sight for Memory Time, Chase and Follow search the last known position for Search Time. Then every NPC goes back to its idle behaviour, and Stand walks home.
  - It moves a Dynamic body by velocity, with an acceleration limit. Without one, it moves the gameobject along the grid's ground. It turns about Z from its start rotation.
  - It heads for the next path corner as soon as it can walk there straight. When stuck, it plans again, and after three tries it drops the path.
  - Show Debug draws the path, the view cone and the sight line.
  - Script API: `MoveTo`, `Investigate`, `Alert`, `Calm`, `CanSee`, `TargetObject`, and runtime state (`State`, `CanSeeTarget`, `LastKnownTargetPosition`, `Path`, `PathComplete`, ...). Events: `StateChanged`, `TargetSpotted`, `TargetLost`, `Attacked`.
- **Scripting:** new `ScriptBehaviour` hooks `OnTargetSpotted`, `OnTargetLost`, `OnNpcStateChanged` and `OnNpcAttack`, which run on the NPC's own scripts. New helper `FindPath(from, to, path, agentRadius)`.
- **Anvil:** new `NpcComponentViewModel` and an NPC Inspector template, grouped into Movement, Idle, Perception and Reaction. Settings that don't apply (Wander Radius, Patrol Points, Attack/Follow/Flee settings) hide.
- **Sample:** new `Content/Scenes/NpcTest.obsc`, added at the end of the scene list. It is a 40 x 40 m walled yard with interior walls, a see-through hedge, pillars, crates, and a lookout with a ramp.
  - **Guard** patrols four posts and chases.
  - **Villager** wanders and follows.
  - **Critter** wanders and flees.
  - **Sentry** stands on the lookout and watches.
  - New scripts:
    - **NPC Test Player** (`NpcTestPlayerScript.cs`): third-person movement, F to shout and alert nearby NPCs, T to toggle debug lines, and a hit counter that knocks the player out after 3 hits.
    - **NPC Reporter** (`NpcReporterScript.cs`): tints the NPC by state, posts to the feed, and has an Alarm Target, which the sentry uses to send the guard.
    - `NpcTestFeed`.
  - HUD: `Content/UI/NpcTest.xml` and `.css`.
- **Tests:** new `Tests/Components/NpcChecks.cs`, with 65 checks:
  - the grid: walls, clearance, steps, a ramp, dynamic bodies, unreachable goals, random and flee points, caching and rebuilds;
  - sight;
  - Play: patrol, chase and attack, losing the target, searching and resuming the patrol, a path around a wall, follow, flee, watch, and a body-less `MoveTo`;
  - the Inspector, saving and cloning;
  - a scripted Play run of the sample (patrol, follow, shout, sentry alarm, guard knock-out, Stop).
  - Default run: 624 checks pass. Not yet looked at in the running engine or editor.
- **Docs:** new `Docs/markdown/NPC_Navigation.md`; also updated `Gameobject_Components.md`, `Script_Behaviours.md` and `CLAUDE.md`.
- **Known limits:**
  - One walking level: the topmost static surface, so no paths under bridges or tables.
  - Dynamic obstacles are avoided only by physics and replanning.
  - NPCs don't avoid each other.
  - Static NPC bodies are not supported, because a moving static rebuilds the grid.

- Claude

## Added: Cloth component with collisions, and a cloth station in CollisionTest (2026-10-10)

**Why:** Nothing in the engine could bend or drape. The collision sample needed cloth that collides with the scene: a curtain to walk through and a sheet that drapes over furniture.

- **Engine: new Cloth component** (`Engine/Components/ClothComponent.cs`, type id `cloth`, Add Component > **Cloth**).
  - In Play it simulates the gameobject's mesh as cloth. Settings: Pin (`ClothPinMode`: None, TopEdge, TopCorners, Border, saved by name), Mass, Stiffness, Bend, Damping, Friction, Thickness, Wind (multiplies the scene's wind) and Collisions.
  - Pin and Mass edits apply during Play, and a new Scale rebuilds the cloth.
  - Scripts can use `AddImpulse`, `ResetCloth` and `Touching`. Stop restores the mesh.
- **Engine: simulation** (`Engine/Physics/Cloth.cs`).
  - `ClothTopology` welds vertices that share a position, such as the two sides of a double-sided mesh, into one particle. Every triangle edge becomes a stretch constraint, and the far corners of neighbouring triangles a bend constraint.
  - `Cloth` runs XPBD in 10 substeps per frame: gravity, quadratic air drag with gusting wind, compliance-based constraints, then collisions.
  - Contacts are inelastic, with Coulomb-like friction.
  - Edges resist compression only as weakly as bending, so cloth buckles instead of springing back. This fixed a sheet dropped on its edge bouncing until it tangled.
- **Engine: collisions.**
  - `ScenePhysics.CollectClothColliders` / `PhysicsSystem.CollectClothColliders` read BEPU's broad phase around the cloth. Hulls and boxes (dynamic bodies, ragdoll parts) become world-space planes; static meshes become two-sided triangles (`ClothCollider.cs`). Triggers and the cloth's own gameobject are skipped.
  - The coupling is one-way: bodies push the cloth, and the cloth doesn't push back.
  - New `ScenePhysics.Gravity`.
- **Engine: rendering.**
  - `ClothMeshInstance` gives the model's vertex buffers dynamic copies. Each frame it writes the particles back with recomputed normals and tangent frames, matched to the facing and handedness the pipeline stored.
  - New `TransformMatrix.Cloth`. `MeshMaterialLibrary` draws that copy in every pass, the same way as `Skin`.
- **Content:**
  - New `GameObjects/Cloth/cloth.obj`: a generated, double-sided 2 x 2 m plane in X/Z with 24 x 24 quads. It is in `Content.mgcb` and loaded as `Assets.Cloth` (bounding sphere doubled, so a swinging cloth isn't culled). `.gitignore`'s `*.[Oo]bj` rule hides it, so commit it with `git add -f`, as `capsule.obj` was.
  - New **Cloth Reporter** script (`Content/Scripts/ClothReporterScript.cs`), which posts to the CollisionTest feed when something starts touching a cloth.
- **Sample:** east side of `Content/Scenes/CollisionTest.obsc`.
  - A red **Curtain** pinned at its top edge in a doorway (Curtain Post West/East, Curtain Rail). The player walks through it, it slides over them and falls back behind them.
  - A 15 kg **Cloth Crate** to carry and throw at the curtain.
  - A loose **Drape Sheet** that falls onto the **Drape Table** on Play.
- **Anvil:** new `ClothComponentViewModel` and a Cloth Inspector template (Pin list, numeric fields, Collisions, help text).
- **Tests:**
  - New `Tests/Components/ClothChecks.cs` covers:
    - welding, constraints and pins;
    - hanging without stretching, a sheet dropped on its edge, draping over a table, and a body walking through a curtain;
    - wind, impulses and the collider query;
    - the component, Inspector, saving and cloning;
    - a scripted Play run of the sample in which the player walks through the curtain.
  - With `--graphics` it also checks the real model's welding and written frames, two-sided drawing, and drawing the simulated vertices.
  - `CollisionChecks` now expects 44 gameobjects and 9 scripted ones in the sample.
  - Default run: 559 checks pass. `--graphics` run: 678 checks pass.
  - Not yet looked at in the running editor.
- **Docs:** new `Docs/markdown/Cloth.md`; `Gameobject_Components.md`, `Collisions_and_Interaction.md` (station table), `CLAUDE.md`.
- **Known limits:** no self-collision or tearing. A body can't stand on cloth (one-way coupling). Raycasts don't hit cloth. Colliders come from the previous physics step.

- Claude

## Added: wet surface shader with puddles and rain response (2026-10-10)

**Why:** Ground looked the same in every weather. Rain should leave bricks, cobblestones and dirt soaked, with puddles that mirror the sky, like a road after a shower.

- **Engine:** new material type **WetSurface** (`MaterialEffect.MaterialTypes.WetSurface` = 7). New `MaterialComponent` fields `Wetness`, `PuddleAmount`, `PuddleSize` and `WeatherWetness`, saved and copied with the component.
  - `ApplyWetSurface` in `Content/Shaders/GBufferSetup/Gbuffer.fx` runs for every G-buffer technique, so it works with any base color/normal/roughness maps.
    - It darkens and glosses the surface; cavities soak first.
    - It pools flat, nearly mirror-smooth puddles on faces that look up. Puddles follow a world-space noise field and the texture's cavities (the Displacement map is used as height, without parallax).
    - In rain it animates raindrop ripples in the puddles.
  - Wet pixels are written as material type 0, so lighting treats them like Basic.
  - New UV tiling (`TilingU/V`) on every material, applied in both G-buffer vertex shaders.
  - `GBufferRenderModule` passes the new `World`, `View`, tiling and wet parameters.
  - Rain drives the wetness: `WeatherProfile.SurfaceWetness`/`PuddleRipples` (rain 1, snow 0.3 damp only), `WeatherProfile.TargetWetness/TargetRipples`, and a new `SurfaceWetness` tracker in `Engine/Logic/Weather.cs`.
    - The renderer updates the tracker each frame: wet in about 8 s, dry in about 40 s, held while paused.
    - A newly shown scene starts at its weather's wetness.
- **Environment reflections:** wet pixels set the previously unused albedo alpha. `DeferredEnvironmentMap.fx` then gives them, and only them:
  - a view-dependent Schlick fresnel (puddles mirror at grazing angles and show the wet ground from above);
  - the camera-relative view ray;
  - reflections kept at least ~11° above the horizon, where the probe sees sky rather than its unlit ground.
  - The existing fresnel for other materials is unchanged: it is effectively always 1, and its incident vector subtracts the camera position twice. Those are pre-existing issues, left alone so other scenes do not change.
- **Anvil:**
  - Shader list has **WetSurface**, plus an **Apply Wet Floor Example** button and a wet panel (Wetness, Puddle Amount, Puddle Size, Wet in Rain).
  - Textures has a **Tiling** U/V row.
  - Code: `MaterialInfo` in `SceneObjectViewModel.cs` and the Material template in `MainWindow.axaml`.
- **Content:** CC0 Poly Haven ground sets in `Content/GameObjects/Textures/Ground/` (Bricks = brick_floor, Cobblestone = cobblestone_floor_08, RockyDirt = rocky_trail; BaseColor/Normal/Roughness/Height at 1k, with `LICENSE.txt`), added to `Content.mgcb`.
- **Sample:** `Content/Scenes/WeatherTest.obsc`
  - The Ground is wet rocky dirt (tiling 100) and the Street wet herringbone bricks.
  - A new **Plaza** gameobject is wet cobblestone, front-left of the start camera.
  - All three follow the rain and dry when the weather script switches to clear skies.
- **Tests:**
  - New `Tests/Components/WetSurfaceChecks.cs` covers:
    - the weather wetness and its easing;
    - Inspector edits, the example button, cloning and save/load (including older scenes);
    - the sample scene and the shipped textures;
    - with `--graphics`, a real G-buffer render: the wet flag, darkening, glossier surface, puddles and Puddle Amount, ripples, Wet in Rain off, no parallax, Basic unaffected, and tiling.
  - `WeatherChecks` expects 59 gameobjects in the sample.
  - Default run: 516 checks pass. `--graphics` run: 630 checks pass.
  - Checked visually in the engine on WeatherTest: rain, a sun-facing open field, the street, the plaza, and drying after the rain.
- **Docs:** `Docs/markdown/Material_Component.md` (Tiling and a Wet surfaces section), `Docs/markdown/Weather.md` (sample, limitations, code map), `CLAUDE.md`.
- **Known limits:** puddles close to the camera can look dark. That happens when the scene's environment probe sees dark surroundings in that direction (cube captures have no ambient light) and screen-space reflections miss. Puddles do not raise the surface or affect physics.

- Claude

## Added: Build and Build and Run in Anvil (2026-10-10)

**Why:** You could only get a standalone game by running `dotnet publish` by hand.

- **Anvil:** File menu has **Build...** (Ctrl+Shift+B: pick an output folder, then build), **Build and Run** (Ctrl+B: build to the last folder, `Builds/<window name>` the first time, then start the game) and **Cancel Build** (shown while building). Progress, errors and a warning count go to the Console (source `Anvil:Build`). Building with unsaved scene changes logs a warning, because the build uses the saved files. Commands live in `MainWindowViewModel` (`BuildCommand`, `BuildAndRunCommand`, `CancelBuildCommand`, `IsBuilding`).
- **New `Editor/Anvil/Services/GameBuilder.cs`:** runs `dotnet publish Engine/Engine.csproj -c Release -r win-x64 --self-contained true`, leaving out LibVLC's x86 natives and the framework's translated resources (about 360 MB instead of 540 MB). Then it renames `Engine.exe` after Game Settings > window name. The app host still finds `Engine.dll`. It refuses output folders inside `Engine/`, because the content globs would ship the build in the next build. The output folder is remembered in `Content/System/BuildSettings.json`, relative to the checkout when inside it.
- **Repo:** `.gitignore` ignores `Builds/`.
- **Tests:** new `Tests/Components/BuildChecks.cs` covers executable naming, the remembered folder and the refused folder. `--build` also publishes the real game and checks the exe, the shipped scenes/settings/content and the trimmed natives. All default checks and the `--build` run pass (497 checks). A trimmed build renamed to `My Game.exe` started and ran.
- **Docs:** `CLAUDE.md`.

- Claude

## Added: editable Physics collider size with a Default Size button (2026-10-10)

**Why:** A Physics collider always matched its model exactly, with no way to make it bigger or smaller.

- **Engine:** `PhysicsComponent` has `ColliderSizeX/Y/Z`: the collider's box in model units, before Scale. Saved with the component. 0 or invalid means the model's bounds, and `OnChanged`/`OnAdded` write the bounds in, so new and older components show real numbers. Also new: `ResetColliderSize()`, `ColliderSizeFor(owner)` and `ColliderStretchFor(owner)`. `ScenePhysics` stretches the mesh or hull about the model's bounds centre to fit the size. It rebuilds the body when the size changes (`BasicEntity.AttachedColliderStretch`), and buoyancy uses the stretched bounds. The renderer draws the selected gameobject's collider box in green (`LineHelperManager.AddBox`).
- **Anvil:** the Physics inspector has a **Size** row (X/Y/Z) and a **Default Size** button (`PhysicsComponentViewModel.ColliderSizeX/Y/Z`, `ResetColliderSizeCommand`).
- **Tests:** `CollisionChecks.CheckColliderSize` covers the default size, taller dynamic and static colliders, saving, Default Size, and invalid values. All 489 default checks pass.
- **Docs:** `Docs/markdown/Collisions_and_Interaction.md`.

- Claude

## Added: ragdoll physics for skinned gameobjects (2026-10-10)

**Why:** Skinned characters could animate but had no physical body: nothing could knock them over, and they couldn't collapse.

- **Engine:**
  - New `Engine/Physics/RagdollRig.cs`: splits a skinned model into ragdoll parts from its bind pose, cached per model. Each vertex belongs to its most-weighted bone. Bones with enough vertices spanning at least 7% of the model become parts; smaller bones (fingers, toes, a short neck) join the part above them. Each part's collider is the convex hull of its vertices. Mass is shared by hull volume, with no part under a tenth of the heaviest. Joint kinds come from bone names (`JointFor`: Mixamo/Unreal/Unity/Blender names; elbows and knees are hinges). The character's left/forward comes from mirrored Left/Right bone pairs. Y Bot/X Bot get 18 parts.
  - New `Engine/Physics/Ragdoll.cs`: the BEPU bodies and joints of one ragdoll. While animated, the parts are kinematic and are driven by velocity to the animated pose each step (teleports over 1 m jump). `Activate()` makes them dynamic and adds a ball socket, swing/twist limits or a hinge with a range, and a friction motor per joint (`RagdollJointLimits`). After each step a limp ragdoll's bones and skin matrices follow the bodies, and the gameobject follows the hips.
  - New `Engine/Components/RagdollComponent.cs` (**Ragdoll**, registered after Animator): Mass, Active on Start, Impact (go limp when a moving body hits a part at least this fast; the part takes that body's momentum) and Joint Friction. Script API: `Activate()`, `Deactivate()` (stands up on the ground below the hips), `AddImpulse(impulse, point)`, `IsActive`. It owns its own `SkinnedMeshInstance` while limp.
  - `ScenePhysics`: `CreateRagdoll`/`RemoveRagdoll`; drives ragdolls before and after each step. Ragdoll parts map to their gameobject for contacts (scripts get the usual collision events) and raycasts. A limp ragdoll's gameobject has its own Physics collider removed until it recovers. A sleeping ragdoll counts as resting. `DetachAll` keeps the ragdolls of carried persistent gameobjects.
  - `PhysicsSystem`/`ContactRecorder`: collision groups keyed by body handle (`SetCollisionGroup`). Bodies of one gameobject don't collide, except ragdoll parts that aren't joined, siblings or grandparent/grandchild. `RayCast` can ignore a whole group, so `Raycast(..., ignore: gameObject)` skips its ragdoll too. New `CreateConvexShape`.
  - `AnimatorComponent` stops posing while its gameobject's ragdoll is limp, and takes the skin back afterwards.
  - `SkinnedMeshInstance.CollectDominantBones`; `BasicEntity.Ragdoll`/`CollisionGroup` (runtime only).
- **Anvil:** Inspector template for Ragdoll (Mass, Impact, Friction, Active on Start) and `RagdollComponentViewModel`.
- **Sample:** `Content/Scenes/AnimationTest.obsc` gets a ragdoll row: a Y Bot that goes limp on Play, an X Bot a falling 6 kg ball knocks over, and a slow walker to throw balls at. The ground got a Static Physics component. New **Ragdoll Test** script (`Content/Scripts/RagdollTestScript.cs`) on the camera: left click throws a ball, G drops every ragdoll, R stands them back up.
- **Tests:** new `Tests/Components/RagdollChecks.cs`. Registration/inspector/save/clone, joint names, rig building on a hand-built skeleton, kinematic follow, raycasts, collision groups, impact, fall and recovery, knee/hip limits in free fall, and the sample scene. With `--graphics`: the real Y Bot rig, a full fall and recovery with the Animator and skin, and the sample's ball knocking over the real walking X Bot. `AnimationChecks` now expects 12 gameobjects in the sample. Default and `--graphics` runs pass (578 checks).
- **Docs:** new `Docs/markdown/Ragdoll_Physics.md` (listed in `Docs/website/src/docs.ts` under Animation), `Docs/markdown/Skeletal_Animation.md`, `Docs/markdown/Gameobject_Components.md`, `CLAUDE.md`.

- Claude

## Removed: Vista debug overlay; Anvil Stats toggle for the engine debug stats (2026-10-09)

**Why:** The FPS/frame/res/memory panel was drawn twice: once by the Vista overlay (`debug.xml`/`.css`) and once by the engine's own `DebugScreen`. Only the engine's stats are kept, and Anvil can now hide them.

- **Removed** `Engine/Content/UI/debug.xml` and `debug.css`, and the Vista overlay in `Engine/Logic/ScreenManager.cs` (`_vistaUI`, `UpdateVistaUI`, its draw pass). `LoadVistaUI` is now `LoadUIFonts`: it only registers the fonts the `GameUI` layers use.
- **Removed** `GameSettings.ui_vista_enabled`. The debug stats are controlled by `GameSettings.u_showdisplayinfo` (0 off, 1 FPS only, 3 full; default 3).
- **Anvil:** the viewport toolbar's **Stats** button (previously unwired) now shows/hides the engine debug stats (`MainWindowViewModel.IsStatsVisible`/`ToggleStatsCommand`, applied on the game thread through the bridge). It's highlighted while the stats are on and is applied when the bridge attaches. On by default, not saved between sessions.
- **Sample menus:** "Performance overlay" in `Engine/Content/Scripts/MenuSettings.cs` toggles `u_showdisplayinfo` (0/3).
- **Tests:** `Tests/Components/PauseChecks.cs` checks the setting through `u_showdisplayinfo`. Default and `--graphics` runs pass.
- **Docs:** `Docs/markdown/VistaUI_Architecture.md`, `Docs/markdown/Scenes_and_Game_Flow.md`, `CLAUDE.md`.

- Claude

## Added: ordered, skippable intro videos (2026-10-09)

**Why:** The standalone game could only play one hard-coded `Content/intro.mp4`, with no way to skip it.

- **Engine:**
  - New `Engine/Recources/IntroVideoList.cs`: the intro videos in play order, saved as `Content/System/IntroVideos.json` (Content-relative paths, e.g. `Video/intro.mp4`). Without the file it defaults to `Video/intro.mp4`; an empty list plays no intro.
  - `Engine/Logic/VideoIntroLogic.cs` plays the list back to back with one LibVLC player. **Enter** skips the current video (pressed this frame, window focused; an Enter held at startup doesn't count). Missing files are logged and left out. The frame buffer is cleared between videos so the previous last frame doesn't flash.
  - `ScreenManager` passes `isActive` to `VideoIntroLogic.Update`.
  - `Engine/Engine.csproj`: every `.mp4/.mkv/.mov/.avi/.wmv/.webm` under `Content` is copied to the output (and publish) at its own path (`Content/Video/...`, no longer flattened to `Content/intro.mp4`), plus `System/IntroVideos.json`.
  - Added `Engine/Content/System/IntroVideos.json` with `Video/intro.mp4`.
- **Anvil:** Game Settings has an **Intro Videos** list above Scenes (Add Videos..., Remove, Move Up, Move Down), saved with the dialog. The dialog now scrolls with a max height, and Cancel/Save stay visible below the scroll area. The save log line includes the intro video count.
- **Tests:** `Tests/Components/GameFlowChecks.cs` checks the shipped list and the Game Settings add/move/remove behaviour.
- **Docs:** `Docs/markdown/Scenes_and_Game_Flow.md` (new "Intro videos" section), `Docs/markdown/Importing Structure.md`, `CLAUDE.md`.

- Claude

## Changed: cinematic intro to neutral ash formation (2026-10-09)

- Added `Art/ObsidianIntro/ash_v2/` as a separate review revision, preserving the original silver/red version.
- Replaced active brushed silver materials with grayscale granular consolidation shaders and neutralized all five animated studio lights.
- Added an editable Geometry Nodes effect with 34,000 grains converging onto the emblem and lettering surfaces, preserving the emblem's contour and five openings. Disabled the earlier sparse mote layer in this revision.
- Added seven representative stills, an updated H.264 Eevee preview, editable blend, and documentation. Retained the reference's 141-frame / 30 fps timing; final 1080p rendering still awaits preview approval.

- Codex

## Added: Obsidian Engine cinematic intro review scene (2026-10-09)

- Added `Art/ObsidianIntro/Obsidian_Engine_Intro.blend`, built through Blender MCP, with the supplied logo traced as editable extruded curves preserving all five openings, editable `OBSIDIAN ENGINE` text, brushed silver materials, animated crimson/silver lighting, camera movement, and fragment reveal.
- Matched the supplied reference's 141-frame / 30 fps duration and centered reveal/hold/fade structure; preserved the original Blender default scene.
- Added six review stills, a contact sheet, and a low-resolution Eevee H.264 preview, plus local source assets and scene documentation.
- Prepared 1920×1080 final settings; final animation rendering remains pending user approval of the preview.

- Codex

## Added: gameobject references in script serialized fields

**Why:** Scripts could only find other gameobjects by name in code (`FindGameObject`). Now a `BasicEntity` field can be set in the Inspector, like a Unity `GameObject` field.

- **Engine** (`Engine/Scripting/ScriptFields.cs`):
  - New `ScriptFieldKind.GameObject` for public or `[SerializeField]` `BasicEntity` fields.
  - Saved as the target's scene ID, or `null` for none. Decoded values and the default are that ID (0 = none).
  - `SetField` accepts a gameobject, its ID or `null`.
  - New `ScriptFields.ToFieldValue` turns the ID into the live gameobject when values are applied (before `Start` and on edits during Play) and in `GetField<BasicEntity>`. A deleted target gives `null`.
- **Scene lookup:** new `MainSceneLogic.FindGameObjectById`. When a persistent gameobject's copy is left out of an arriving scene, `PersistentGameObjects` records that copy's ID (`ReplacementFor`), so the scene's references to the copy get the carried gameobject.
- **Duplicating:** `BasicEntity.Clone` points the copy's self-references at the copy (`ScriptBehaviourComponent.RemapGameObjectReferences`).
- **Anvil:** new `ScriptGameObjectFieldViewModel` + `GameObjectOption` and an Inspector ComboBox template.
  - The picker lists **None** and the scene's gameobjects from the latest snapshot. Duplicate names show "Name (#id)".
  - An ID with no gameobject shows as "Missing (#id)".
  - The options list is only rebuilt when it changes, so the selection doesn't flicker.
- **Docs:** "Gameobject references" in `Script_Behaviours.md`, and `CLAUDE.md`.
- **Checks:** `Tests/Components/ScriptFieldChecks.cs` covers discovery, encoding, Get/SetField, applying before Start and during Play, duplication, save/load, deleted targets, the Inspector picker (pick, None, Missing) and the persistent-copy redirect.

- Claude

## Added: game pause and a Pause Menu script that follows the persistent player

**Why:** To have a pause menu that works in every scene, built on persistent gameobjects. The engine had no pause, and a scene load always carried persistent gameobjects, even back to the main menu.

- **Pausing** (`GameFlow.Paused`):
  - While paused, `PlayModeController.UpdateScripts` skips every gameobject and Main Camera component, `MainSceneLogic.UpdatePhysics` doesn't step (bodies keep pose and velocity), and weather particles stop (`Renderer` passes 0 seconds to `WeatherRenderModule.Update`).
  - Scripts that override the new `ScriptBehaviour.UpdateWhilePaused` (exposed as `ScriptBehaviourComponent.UpdatesWhilePaused`) keep updating. Game UI layers keep running.
  - A scene load or Stop unpauses.
- **Leaving persistent gameobjects behind:** `GameFlow.LoadScene(index or name, carryPersistent: false)`. They stop and unload with the departing scene. Inside Anvil, the edited scene's ones go straight back to it, as Stop would (`MainSceneLogic.LeavePersistentBehind`).
- **Pause Menu script** (`Content/Scripts/PauseMenuScript.cs`, registered as "Pause Menu"; document `Content/UI/PauseMenu.xml` + `.css`):
  - Esc (`PauseKey` field) or gamepad Start pauses.
  - **Pages:**
    - Pause page: Resume, Restart scene, Settings, Main menu and Quit game. Restart, Main menu and Quit ask for confirmation.
    - Settings page: master volume and rendering options.
  - **Scene changes:** Restart reloads the scene, and the player and the menu carry on. Main menu loads scene list entry 0 with `carryPersistent: false`. Both fade to black first.
  - **Layer:** the menu opens its Vista layer when you pause, above the player's HUD, and closes it on resume. The game resumes once the menu has faded out, so the key that resumed doesn't also reach gameplay.
  - **Look:** a cool "time stopped" palette over the dimmed scene. A **This session** card shows time played, time in the scene, scene loads, pauses and the route. These live in the one persistent instance and keep counting across scenes (`ShowSession` field).
  - **Input:** keyboard, mouse and gamepad, with hints that follow the last device. Quit is disabled inside Anvil.
  - Added to the Player in `PersistenceTest.obsc` and `PersistenceTest2.obsc`. The HUD's key line mentions Esc.
- **Shared menu settings** (new `Content/Scripts/MenuSettings.cs`): `MenuSetting` and `MenuSettings.Graphics()` / `MasterVolume()` / `Toggle()`. `MainMenuScript` now uses them, so both menus share one Anvil restore list, and the value from before Play is what Stop puts back. The main menu's Bloom, Volumetric fog and Reflections descriptions are now generic.
- **Docs:** `Persistent_GameObjects.md` (the pause menu example, "Leaving them behind"), `Scenes_and_Game_Flow.md` (Pausing, `carryPersistent`), `Script_Behaviours.md` and `CLAUDE.md`.
- **Checks:** new `Tests/Components/PauseChecks.cs` covers:
  - Esc freezes a falling player in mid-air and blocks its R reload.
  - Resume waits for the fade, then the game carries on.
  - Restart keeps the same menu instance and its session numbers.
  - Main menu leaves the player behind, and the player is back in the edited scene.
  - Standalone `carryPersistent: false`, and Stop unpausing.
  - With `--graphics`: the layer on top, the filled document, the Settings page, and closing.
  - `PersistenceChecks.Wire`, `ApplyPending` and `Behaviour` are now `internal` to share them.
- **Known limits:** sounds already playing keep playing while paused, and the water shader's waves keep moving.

- Claude

## Added: persistent gameobjects and the PersistenceTest sample scenes

**Why:** To keep a gameobject, such as the player, across scene loads. Until now a scene load during Play stopped every script and unloaded every gameobject, so a player lost its state when changing levels.

- **Making a gameobject persistent:**
  - **Inspector > Persistent** (new `BasicEntity.Persistent`). Saved as `"Persistent": true`, written only when set, so existing scenes don't change.
  - **Scripts:** `ScriptBehaviour.DontDestroyOnLoad()` / `DontDestroyOnLoad(entity)` (new `BasicEntity.RuntimePersistent`). Lasts for the Play session, is never saved and is cleared on Stop.
  - `IsPersistent` (on the entity and on the script) is true for either. Clones keep the flag.
- **Scene loads during Play** (new `Engine/Logic/PersistentGameObjects.cs`, driven by `MainSceneLogic.ApplyPendingSceneLoad`):
  - Persistent gameobjects leave the departing scene before its scripts stop, then join the new scene after its own gameobjects.
  - **What keeps running:**
    - Components and scripts are not restarted (new internal `PlayModeController.Play(continuing)`).
    - Physics bodies are kept (`ScenePhysics.DetachAll(keep)`). Their contacts with the old scene end on the next step, with the usual Exit events.
    - HUD layers their scripts opened stay open. `GameUI` now records which gameobject's script opened each layer, via the new internal `ScriptBehaviour.Running`.
  - **Copies are left out:** if the new scene has its own copy of a carried gameobject, that copy is dropped. A copy is the same gameobject from its file (matched by scene entry and saved ID), or a Persistent one with the same name. Returning to a level, or `ReloadScene()`, never duplicates the player.
  - A carried gameobject whose ID the new scene already uses gets a new one.
  - New hook `ScriptBehaviour.OnSceneLoaded()` runs on the carried gameobjects' scripts after the new scene's scripts start, for example to move to a spawn point.
- **Anvil:**
  - A **Persistent** checkbox under Role in the Inspector (`EditorObjectSnapshot.IsPersistent`, `IEditorBridge.EnqueueSetPersistent`, reconciler, `SceneObjectViewModel.Persistent`).
  - **Stop** puts carried gameobjects back in the edited scene, at their place in the Hierarchy, with their ID and Play-start transform. Ones picked up in other scenes, or spawned at runtime, are dropped.
- **PersistenceTest sample** (`Content/Scenes/PersistenceTest.obsc` and `PersistenceTest2.obsc`, added to the end of the scene list):
  - A courtyard and a canyon at sunset, linked by glowing portals: static triggers running the new **Scene Portal** script.
  - **Player:** a Persistent third-person capsule running **Persistent Player** (`Content/Scripts/PersistentPlayerScript.cs`).
    - Controls: WASD, Shift, Space, right mouse or arrows to orbit, wheel to zoom, R to reload.
    - Its HUD (`Content/UI/PersistenceTest.xml` + `.css`) counts play time, distance, scene loads and the route across scenes.
  - **Companion Orb** (`CompanionOrbScript.cs`) is not Persistent: when you walk up to it, it calls `DontDestroyOnLoad()` and follows you.
  - The canyon has its own Player, so it can be played on its own; it is left out when the courtyard's player arrives.
  - Shared event feed: `PersistenceTestFeed.cs`.
- **Docs:**
  - New `Docs/markdown/Persistent_GameObjects.md`, also listed on the docs website (`Docs/website/src/docs.ts`).
  - Updates to `Scenes_and_Game_Flow.md`, `Script_Behaviours.md` and `CLAUDE.md` (repo map and recipe).
- **Checks:** new `Tests/Components/PersistenceChecks.cs` covers:
  - the saved flag and Inspector plumbing;
  - a headless Play run of the sample: through the portal and back, with the same script instance and body, IDs renumbered, no duplicates, spawned and `DontDestroyOnLoad` objects carried, and Stop restoring the edited scene;
  - the standalone game;
  - with `--graphics`: the persistent HUD layer staying open.
- **Test fixes:**
  - `WeatherChecks` now checks that WeatherTest is *in* the scene list, rather than last.
  - `CollisionChecks.World` is `internal` so its box colliders can be reused.
- **Known limits:**
  - Only gameobjects can be persistent: lights, decals and the Main Camera stay with their scene.
  - Opening a scene from Anvil's Assets panel during Play still replaces everything.

- Claude

## Added: weather (rain, sandstorm, snow) and the WeatherTest sample scene

**Why:** To test weather. Scenes had a sky, clouds and a day/night cycle, but no precipitation or atmospheric haze.

- **Environment settings** (`Engine/Logic/EnvironmentSettings.cs`), saved in the scene's `Environment` record:
  - `Weather` (None, Rain, Sandstorm, Snow; saved by name).
  - `WeatherIntensity` (0-1, default 0.7) and `WeatherHaze` (0-1, default 0.6).
  - `WindSpeed` (0-40 m/s, default 4) and `WindDirection` (degrees the wind blows towards, default 45).
  - Out-of-range values are clamped on load; older scenes load with no weather.
- **Weather profiles** (new `Engine/Logic/Weather.cs`): `WeatherType`, plus a `WeatherProfile` per type. A profile sets the particle count, box size, fall speed, streak or flake shape, sway, colours, haze, cloud cover and sun dimming. Tune a weather there.
- **Rendering** (new `Engine/Renderer/RenderModules/WeatherRenderModule.cs` and `Engine/Content/Shaders/Forward/Weather.fx`, added to `Content.mgcb`). Drawn after water and before TAA, in Edit and Play:
  - **Haze:** a full-screen pass that thickens with depth (the sky gets the most), lit by the captured sky and the sun.
  - **Particles:** one static buffer of up to 24 000 quads, animated in the vertex shader.
    - They sit on a world-space lattice that wraps around the camera, so they don't move with it.
    - Fall and wind are accumulated on the CPU for 4 speed groups, so changing the wind never makes them jump.
    - Rain and sand are velocity-aligned streaks; snow is round flakes.
    - Sub-pixel particles widen to one pixel and fade instead of flickering.
    - Particles fade at the box faces, near the eye and where they meet geometry.
- **Day/night cycle** (`Engine/Renderer/EnvironmentSky.cs`): weather thickens the clouds and dims the sun; a sandstorm also reddens it.
- **Play/Stop** (`Engine/Logic/PlayMode.cs`): Play snapshots the scene's environment and Stop restores it, as for transforms. Weather a script changed is never saved by accident.
- **Scripts:** new `ScriptBehaviour.SceneEnvironment` (the active scene's `EnvironmentSettings`).
- **Anvil:** a **Weather** group at the bottom of the Environment panel: type, Intensity, Haze, Wind (m/s) and Wind towards. The panel reloads when Play stops.
- **WeatherTest sample** (`Content/Scenes/WeatherTest.obsc`, last in the scene list):
  - A village street with houses, a tower, dunes, a pond, trees, reference spheres, street lamps, and visibility markers at 10/25/50/100/150 m.
  - It starts in rain at 15:00 under a slow day/night cycle.
  - The Main Camera runs Freecam and the new **Weather Test** script (`Content/Scripts/WeatherTestScript.cs`, HUD `Content/UI/WeatherTest.xml` + `.css`). Keys:
    - 1-4 cross-fade clear/rain/sandstorm/snow;
    - Up/Down set intensity, Left/Right turn the wind, Z/X set wind speed;
    - H steps the haze, T moves the time of day, C auto-cycles.
  - Inspector fields: **Auto Cycle** and **Seconds Per Weather**.
- **Docs:** new `Docs/markdown/Weather.md`, plus links from `Scene_Lighting_and_Fog.md` and `Script_Behaviours.md`, and `CLAUDE.md` (repo map and recipe).
- **Checks:** new `Tests/Components/WeatherChecks.cs` covers:
  - settings clamping, profiles and wind direction, and save/load by name;
  - older scenes, and Inspector edits through the bridge;
  - the sample scene, and its script in Play (keys, cross-fades, restore on Stop);
  - with `--graphics`: each weather drawn on the GPU (haze thicker over the sky, particles-only with Haze 0, offsets wrap).
- **Known limits:** no roof occlusion, no wet or snowy surfaces or splashes, point lights don't light the particles, and no weather sound.

- Claude

## Added: Unity-style serialized fields for Script Behaviours

**Why:** Scripts had no per-object settings. Tuning a value meant editing constants in C# and rebuilding, and two gameobjects could not share a script with different values.

- **Serialized fields:** public instance fields and private/protected `[SerializeField]` fields are saved per Script Behaviour attachment and shown in the Inspector. Supported types: `bool`, `int`, `float`, `double`, `string`, enums, `Vector2`, `Vector3`, `Color`.
  - `[NonSerialized]`, `readonly`, `static`, `const` fields and properties are skipped.
  - Base class fields between the script and `ScriptBehaviour` count, and are listed first.
- **Attributes** (new `Engine/Scripting/ScriptFieldAttributes.cs`): `[SerializeField]`, `[HideInInspector]`, `[Range(min, max)]`, `[Tooltip]`, `[FormerlySerializedAs]`.
- **Engine:**
  - New `Engine/Scripting/ScriptFields.cs` finds the fields, nicifies labels (`_moveSpeed` → "Move Speed"), reads C# defaults from one lazily built instance, and encodes values as readable JSON (enums by name, vectors as arrays, colours as `#RRGGBBAA`).
  - `ScriptDefinition` now records the script's type (`ScriptType`, `Fields`).
  - `ScriptBehaviourComponent` has a `Fields` record (saved in `.obsc` files, copied on clone) plus `SetField`, `SetFieldJson`, `GetField<T>`, `ResetField` and `ClearFields`.
  - Values are applied before `Start`. Edits during Play reach the running script before its next `Update`, field by field, so values the script changed itself are kept.
  - Values that no longer fit their field are skipped with a log line. Renamed fields load through `[FormerlySerializedAs]`.
- **Anvil Inspector:** the Script Behaviour panel lists the fields under the script picker, each with its own editor:
  - checkbox, number box, slider for `[Range]`, text box, enum dropdown, X/Y(/Z) boxes, and colour picker;
  - the label shows the `[Tooltip]` on hover, and a reset button appears on changed fields;
  - picking another script shows its fields at once and clears the old values.
  - New `Editor/Anvil/Models/ScriptFieldViewModels.cs`.
- **Samples:** `SpinExampleScript` has **Degrees Per Second** (`[Range(-360, 360)]`, default 45). `LaunchPadScript` has **Up Speed** / **Forward Speed** (defaults 9 / 4, unchanged).
- **Docs:** new "Serialized fields" section in `Docs/markdown/Script_Behaviours.md`; `CLAUDE.md` recipe.
- **Checks:** new `Tests/Components/ScriptFieldChecks.cs` covers:
  - which fields serialize, labels and attributes;
  - encoding, and rejecting bad values;
  - applying before Start, live edits and Reset during Play;
  - stale values and renamed fields;
  - clone and save/load;
  - Inspector display and edits, reset, and switching scripts.
  - `ScriptBehaviourChecks`' counting fixture marks its runtime counters `[NonSerialized]`.

- Claude

## Added: spot lights

**Why:** The engine only had directional and point lights.

- **`SpotLight`** (`Engine/Entities/SpotLight.cs`) is a `PointLight` limited to a cone: **Spot Angle** (full angle, 1-179°) and **Inner** angle (fully lit core, fades out to Spot Angle). Its rotation sets the cone axis; with no rotation it points straight down (-Z). It lives in the scene's `PointLights` list, so selection, delete/copy, Play/Stop and the light volume work as for point lights.
- **Rendering:** a shared cone falloff (`SpotConeFactor`, mirrored by `SpotLight.ConeFactor` on the CPU) is applied in:
  - `DeferredPointLight.fx`: unshadowed, shadowed and SDF-shadowed lighting, and both volumetric glows.
  - `Forward.fx` (transparent materials) and `Froxel.fx` (volumetric fog), through new per-light cone arrays.
  - The probe volume bake (`LightingBakeInput` / `ProbeVolumeBaker`).
  - Point lights pass an outer cosine of -2, so they are unchanged.
- **Shadows:** spot lights reuse the cube shadow map but render only the faces their cone reaches (`ShadowMapRenderModule.LightSeesFace`).
- **Anvil:** **GameObject > Light > Spot Light** and the Hierarchy **+** menu add a spot light. The Inspector shows Type Spot, Radius, and **Spot Angle** / **Inner** sliders. A selected spot light draws its cone in the viewport. The bridge has `EnqueueAddSpotLight`, `EditorObjectKind.SpotLight`, and spot fields on `LightSnapshot`.
- **Scene files:** a new optional `SpotLights` list (rotation quaternion, `SpotAngle`, `InnerSpotAngle` plus the point light fields). Older scenes load unchanged.
- **Docs:** `Docs/markdown/Scene_Lighting_and_Fog.md` and `CLAUDE.md`.
- **Checks:** new `Tests/Components/SpotLightChecks.cs` (cone math, cube face culling, clone, bake, bridge add/snapshot, Inspector edits, Play/Stop, save/load; with `--graphics`, the compiled shaders expose the cone uniforms). `GameObjectMenuChecks` now expects the Spot Light menu entries.

- Claude

## Added: collision and trigger events, raycast interaction, and the CollisionTest sample scene

**Why:** To test collisions properly. Scripts could raycast and push bodies, but nothing told them when gameobjects touched, there were no triggers, a dynamic character tipped over, and there was no way to use objects.

- **Collision and trigger events** for Script Behaviours: `OnCollisionEnter/Stay/Exit(Collision)` and `OnTriggerEnter/Stay/Exit(BasicEntity other)`. They run right after the physics step, on both gameobjects of a pair.
  - `Collision` has the other `GameObject`, `Point`, `Normal` (pointing at the receiver), `Depth` and `ImpactSpeed`.
  - `PhysicsSystem` records each pair's deepest contact through BEPU's narrow-phase callbacks (new `Engine/Physics/PhysicsContact.cs`). Speculative contacts that close within the step count, so a fast impact reports its real speed.
  - `ScenePhysics` turns the contacts into Enter/Stay/Exit, keyed by gameobject pair. A body that falls asleep keeps its contacts. A removed or disabled body raises Exit. Leaving Play forgets contacts silently.
  - Delivered through the new `ScriptBehaviourComponent.Notify`; a throwing hook stops its script.
- **Physics component:**
  - **Is Trigger** overlaps without colliding. Raycasts skip triggers unless `includeTriggers: true`. A Static trigger is built as the model's convex hull (new `PhysicsSystem.AddStaticConvex`), so a body fully inside still counts.
  - **Freeze Rotation** (Dynamic) gives the body infinite inertia, for upright characters.
  - Both appear in Anvil's Inspector and are saved in scenes.
- **Interactable component** (Inspector > Add Component > Interactable, `Engine/Components/InteractableComponent.cs`): Prompt and Range. `ScriptBehaviour.FindInteractable(ray, ...)` finds the interactable the ray points at (blocked by colliders, not by triggers). `Interact(hit)` / `Interact(gameobject)` run the target's new `OnInteract(Interaction)` hook and raise `InteractableComponent.Interacted`. Anvil editor: `InteractableComponentViewModel` plus an Inspector template.
- **New script helpers:**
  - Rays: `MainCamera`, `CameraRay`, `MouseRay`, `ScreenPointToRay(pixel)`, and `Raycast(Ray, ...)`.
  - Contacts and lookup: `IsTouching(other)`, `FindGameObject(name)`.
  - Physics on other gameobjects: `GetVelocity`, `SetVelocity`, `SetAngularVelocity`, `AddImpulse` and `AddImpulseAtPosition`.
- **CollisionTest sample** (`Content/Scenes/CollisionTest.obsc`, last in the scene list; HUD `Content/UI/CollisionTest.xml` + `.css`):
  - A first-person player capsule (Dynamic, 80 kg, Freeze Rotation) moves with a limited acceleration, so the solver does the pushing.
  - Controls: WASD, Shift, Space, hold right mouse / arrows to look, E to use, hold left mouse to carry, F to throw, Q to shove at the hit point, R to reset.
  - Stations:
    - Crates of 10 / 60 / 180 / 2000 kg.
    - A Goal Zone trigger that counts what's inside.
    - A Launch Pad trigger.
    - A lever that slides a Static gate into the floor.
    - A colour-cycling Prize Cube.
    - Dominoes falling onto an Impact Plate that reports impact speeds.
    - A Ball Dispenser dropping balls on a block tower.
  - New scripts in `Content/Scripts`: Collision Test Player, Trigger Zone, Impact Reporter, Launch Pad, Ball Dispenser, Gate Lever, Color Cycle, plus the `CollisionTestFeed` helper (HUD event feed, colour and highlight helpers). Every runtime material or prompt change is restored on Stop.
- **Docs:** new `Docs/markdown/Collisions_and_Interaction.md` (also on the docs website under Gameplay & Input). Updated `Script_Behaviours.md`, `Gameobject_Components.md` and `CLAUDE.md`.
- **Checks:** new `Tests/Components/CollisionChecks.cs`. It covers:
  - Events, impact data and normals on both sides; sleeping contacts; removal; leaving Play.
  - Trigger pass-through and see-through rays; a sleeping body inside a trigger.
  - Freeze Rotation; Interactable range, blocking and disable.
  - Inspector edits, clone and save/load.
  - A scripted Play run of the sample: the launch pad throws the player, the 60 kg crate is pushed, the anchor holds, the lever opens the gate, the dispenser drops a ball, and Stop restores everything.

  All component checks pass. The standalone engine was also launched into the scene: the HUD, contact tracking, impact reports and interactions worked on the real models.
- **Not possible yet:** a see-through trigger volume. `IsTransparent` on a Basic material hides the object, and the ForwardShaded type draws a fixed grey, so the zones are thin glowing (Emissive) pads instead. `EmissiveStrength` only shows on the Emissive material type.

- Claude

## Added: Steam peer-to-peer multiplayer sample with capsule players

**Why:** To test basic peer-to-peer multiplayer through Steam. The engine could connect to Steam, but it had no lobbies or networking yet.

- **MultiplayerTest sample** (`Content/Scenes/MultiplayerTest.obsc`, last in the scene list): a walled 20 m arena. The Main Camera runs the new **Multiplayer Test** script.
  - Each player is a coloured capsule with a dark visor showing its facing. The colour comes from the Steam ID, so every peer sees the same colours.
  - H hosts a public lobby (up to 4 players). J finds a lobby and joins it. I opens the Steam invite dialog, L leaves, and C connects to Steam (the same as Anvil > Window > Steam > Connect).
  - WASD or the left stick moves the player relative to the camera, Space jumps, and holding the right mouse button orbits the follow camera. Without Steam the local capsule still works.
  - Each peer sends its own capsule's position and yaw to every other peer about 20 times a second (unreliable, 21 bytes, out-of-order packets dropped). Remote capsules ease towards the newest state.
  - Vista HUD (`Content/UI/MultiplayerTest.xml` + `.css`) in the top-right, clear of the performance overlay: Steam account, lobby state, status line, and the player list with colour, ping and host.
  - Testing needs two Steam accounts, each in its own Steam client (normally two PCs) with the same App ID (default 480).
- **`Engine/Steam/SteamP2PSession.cs`** (reusable): lobby host/find/join/leave/invite through `SteamMatchmaking`, and peer join/leave events from the lobby member list. Send, broadcast and receive go through `SteamNetworkingMessages` (Valve relay, no open ports). Sessions are accepted only from lobby members. Also reports the connection state and ping per peer, and follows Steam invites and Join Game from the friends list. Searches only match lobbies with the same game key, because App 480 is shared by every developer.
- **`SteamService.Current`** gives scripts the engine's Steam session, and **`SteamService.ConfiguredAppId`** returns the saved App ID.
- **Capsule primitive:** `Content/GameObjects/Default/capsule.obj`, model key `Capsule` (`Assets.Capsule`). It is Z-up, with radius 0.5 and height 2, centred on its origin (the same size as Unity's capsule). It was generated with smooth normals and UVs, and is built with `FbxImporter`. `OpenAssetImporter` produced a material the runtime couldn't read, which crashed the engine at boot. `.gitignore` now allows this file, because its `*.obj` rule is meant for compiler output.
- **Runtime spawning for scripts:** `ScriptBehaviour.Spawn(modelKey, position, name)`, `Destroy(entity)` and `DestroyAllSpawned()`.
  - Spawned gameobjects get `BasicEntity.IsRuntimeSpawned` and are removed when the script stops (like script sounds).
  - Scene saves skip them.
  - Backed by `MainSceneLogic.SpawnRuntimeEntity` and the new `Assets.FindModel(key)`.
- **Docs:** new `Docs/markdown/Steam_Multiplayer.md` (also on the docs website under Gameplay & Input). Updated `Script_Behaviours.md` (sample, spawn helpers), `Engine/thirdparty/steam/README.md`, and `CLAUDE.md`.
- **Checks:** `Tests/Components/MultiplayerChecks.cs` checks the scene, script registration, scene list and HUD files. Offline, it checks that Play spawns the capsule and visor, W moves the capsule relative to the camera, the camera follows, saving during Play leaves spawned objects out, Stop removes them, and model-key lookup works. All component checks pass. The standalone engine was also launched into the scene to check rendering (capsule, shadow, visor, HUD). The two-PC Steam lobby was not tested, because it needs a second Steam account.

- Claude

## Updated: current engine docs and a separate welcome page

- Connected the documentation website directly to all 13 current guides in `Docs/markdown`, grouped into their respective topics. New unmapped Markdown files appear under Reference until assigned a topic.
- Replaced the old example introduction, first steps, and issue reporting pages with Obsidian documentation, and removed placeholder topics from the published navigation.
- Added a separate responsive welcome page with documentation and GitHub links, a crystal illustration, topic shortcuts, and light/dark themes.
- Added shareable hash routes, full-content documentation search, heading navigation, previous/next guides, GitHub source links, and a mobile navigation drawer with keyboard support.
- Resolved links between Markdown guides and converted local code/diagram links into GitHub links. Fixed the logo path for deployments under `/obsidian/`.
- Split the documentation renderer into a separate bundle and updated the website README with source locations, routes, and the Markdown deployment trigger.
- Verified the production build, lint, and GitHub Pages base path. Browser checks passed for all 13 engine guides at desktop, tablet, and phone widths, including routing, search, links, heading navigation, theme persistence, the mobile drawer, and missing-page recovery.

- Codex

## Added: documentation website build and GitHub Pages instructions

- Added `Docs/website/README.md` instructions for dependency installation, local builds and previews, and GitHub Pages deployment using a GitHub Actions workflow.
- Documented the repository base path, the required sidebar logo path change, deployment updates, and adjustments for forks or custom domains.

- Codex

## Added: skeletal animation and the AnimationTest sample scene

**Why:** To test animations with the Mixamo FBX files in `Content/GameObjects/Player`, and to test textures on an animated mesh in the same scene. The engine had no skeletal animation before this.

- **AnimationTest sample** (`Content/Scenes/AnimationTest.obsc`, last in the scene list): open it in Anvil and press Play. The camera has Freecam.
  - X Bot playing its own walk clip, In Place.
  - Y Bot playing the X Bot walk (retargeted by bone name).
  - A textured Y Bot (UV checker albedo + normal map), walking.
  - X Bot with root motion.
  - Y Bot at 0.25 speed.
  - A Y Bot bind-pose reference with no Animator.
  - A cube with the same checker maps.
  - The FBX files have no textures of their own. The checker maps (`GameObjects/Textures/UVChecker_BaseColor.png`, `UVChecker_Normal.png`) were generated for this.
- **`ContentPipeline/`** (new net8.0 project, also in `Engine.slnx`): a MonoGame pipeline extension with `SkinnedModelProcessor`.
  - Stores the skeleton and clips in `Model.Tag`. A file without a skeleton builds exactly like `ModelProcessor`.
  - `Engine.csproj` builds it before the content build, and `Content.mgcb` references it.
  - Re-reads FBX clips with Assimp, with pivots merged. MonoGame 3.8.4's `FbxImporter` applied each bone's PreRotation to the animation keys twice, which flipped Mixamo legs about 180°.
- **`Engine/Animation/`**:
  - `SkinningData` (+ content reader).
  - `AnimationPlayer`: keyframe lerp/slerp, retargeting by bone name using model-space rotation deltas, root height scaling, In Place.
  - `SkinnedMeshInstance`: parallel CPU skinning into per-entity dynamic vertex buffers.
- **Rendering**: `MeshMaterialLibrary.Draw` swaps in an instance's posed vertex buffer (`TransformMatrix.Skin`). The G-buffer, shadow, forward, ID and outline passes all show the pose, with no new shaders.
  - Animated entities flag `HasChanged` each frame, so culling and shadow maps update.
  - Cost: about 2 ms per frame per 35k-vertex character.
- **Animator component** (`AnimatorComponent`, Inspector > Add Component > Animator): Source (content path of another skinned model), Clip, Speed, Loop, In Place.
  - Plays in Play mode. Edit mode and Stop show the bind pose.
- **Assets**: `PlayerYBot` and `PlayerWalking` (`GameObjects/Player`, built Z-up in metres), loaded with their FBX material colours and widened culling bounds.
- Docs: new `Docs/markdown/Skeletal_Animation.md`. `CLAUDE.md`, `Gameobject_Components.md` and `Importing Structure.md` are updated.
- Tests: new `AnimationChecks` in `Tests/Components`.
  - Covers the component and editor, player math, retargeting, the sample scene, and the real assets (the pre-rotation regression, feet on the ground, render output, loop and one-shot timing).
  - All checks pass, including `--graphics`.
- Checked in the standalone game: a screenshot of the scene in Play (all characters animating, shadows following, checker on the skinned mesh). The look is hazy and washed out because of the engine-wide froxel fog and auto exposure. Not yet checked in Anvil's Play mode or Inspector.

- Claude

## Added: MainMenu sample scene, scene list and game UI

**Why:** To test that Vista UI works and can look good in a real game flow, and to give the game a build order of scenes with a fixed startup scene.

- **Scene list** (`Engine/Recources/SceneList.cs`, `Content/System/SceneList.json`): the game's scenes in build order. Index 0 is the startup scene.
  - The standalone game loads entry 0 after the intro video and starts Play (`MainSceneLogic.StartFirstScene`). With an empty list it starts in an empty scene, as before.
  - Edited in **Anvil > Game Settings > Scenes** (Add Scenes..., Remove, Move Up, Move Down). It refuses files outside `Engine/Content`.
  - Shipped list: `MainMenu`, `GodRayTest`, `AutoExposureTest`.
  - The build now copies `Content/Scenes/**` (`.obsc`, `.probes`), all of `Content/UI/**` and `SceneList.json` next to the exe.
- **`GameFlow`** (`Engine/Logic/GameFlow.cs`): script API to load a scene by index or name (queued to the start of the next frame, keeps Play running), `LoadNextScene`, `ReloadScene`, `Quit`, `EscapeQuits`, `PlayStopped`.
  - Inside Anvil, Stop returns to the scene being edited, with its transforms rewound. Opening a scene from the Assets panel during Play still replaces it for good.
- **`GameInput`** (`Engine/Logic/GameInput.cs`): keyboard (native and Anvil-forwarded), mouse and XInput gamepads merged, with pressed edges.
  - `MenuUp/Down/Left/Right` repeat while held; also `MenuConfirm`, `MenuBack`, `AnyInputPressed` and `LastDevice`.
  - Anvil now also forwards the arrows, Enter, Backspace and Tab.
- **`GameUI`** (`Engine/Logic/GameUI.cs`): Vista layers opened by scripts, drawn over the scene and under the debug overlay, scaled from a 1080-high canvas.
  - Layers are closed when Play stops or the scene changes.
  - Saving the XML/CSS in a dev checkout reloads the layer while the game runs.
- **Vista**:
  - Cached styles: only restyled elements are recomputed. A computed style costs about 0.15 ms, and Vista previously computed every element twice per frame.
  - Box geometry is read from the declared CSS, because AngleSharp resolves percentages against its render device rather than the parent box.
  - New CSS: `right`/`bottom` anchoring, left+right stretching, margins, `display: none`, `visibility`, `opacity`, `pointer-events`, linear and radial gradients, borders, `text-align`, `vertical-align` (centres capitals), `letter-spacing`, `line-height`, `text-transform`, `white-space`, word wrap, `text-shadow`, and transitions on opacity, colours, position and size.
  - Premultiplied colours (translucent colours were too bright before).
  - `ReferenceHeight` scaling, `ElementAt` hit testing, `SetClass`, `Invalidate`/`Refresh`, `RuntimeOpacity`/`RuntimeOffset`, a synchronous `Load` with a `Loaded` event, and a shared font registry.
  - Characters a font lacks draw as `?` instead of throwing.
  - AngleSharp.Css throws on every `radial-gradient`, so stylesheets are rewritten on load to a marked linear gradient that reads back as radial.
  - A style that still fails to compute hides its element instead of crashing.
- **UI fonts**: `Fonts/UI/Display`, `Heading`, `Caption` (Bahnschrift) and `Body` (Segoe UI, with arrows), registered as `display`, `heading`, `caption`, `body`.
- **MainMenu sample** (`Content/Scenes/MainMenu.obsc`, `Content/UI/MainMenu.xml/.css`, `Content/Scripts/MainMenuScript.cs`, script "Main Menu" on the Main Camera):
  - The scene is a ring of black obsidian monoliths around an emissive ember core at golden hour, with the camera drifting slowly.
  - Flow: fade from black, **Press any button**, then the main menu (Play, Scenes, Settings, Credits, Quit), with a confirmation dialog for Quit.
  - Play loads the next scene in the list. The Scenes screen lists and loads the whole list.
  - Settings toggle overlay, VSync, FPS cap, TAA, SSAO, bloom, fog, reflections and UI scale live. In Anvil they are restored when Play stops.
  - Keyboard, mouse (hover, click, wheel, right click) and gamepad all work. The footer prompts follow the last device used.
- **Fixed: emissive materials rendered black.** `GBufferRenderModule` wrote the emissive strength into the metallic slot, then overwrote it with `material.Metallic` (0).
- In Play, the dev hotkeys Space (editor mode), L, X and M are off, so they don't collide with game controls. F1 still cycles render modes.
- Escape closes the standalone game only while `GameFlow.EscapeQuits` is true. The menu turns it off and uses Escape for Back.
- Docs: new `Docs/markdown/Scenes_and_Game_Flow.md`. `VistaUI_Architecture.md` is rewritten as a reference for the supported CSS and API. `Script_Behaviours.md` and `CLAUDE.md` are updated.
- Tests: new `GameFlowChecks` and `VistaChecks` in `Tests/Components`.
  - `GameFlowChecks`: the scene list, the MainMenu scene, the Game Settings list editor, scene switching including the return to the edited scene, and menu input.
  - `VistaChecks`: layout, hit testing, transitions, gradients and styles.
  - All checks pass, including `--graphics`.
- Checked in the standalone game: screenshots of every screen at 1280×720; Play loads GodRayTest. Not yet checked in Anvil's Play mode, where only the automated checks cover it.

- Claude

## Fixed: noisy, hazy image

**Why:** The engine looked grainy and washed out. In `GodRayTest`, every surface had salt-and-pepper speckle, the god rays were blotchy, and bloom and chromatic aberration softened the frame. Four causes:
- **Authored roughness was ignored.** `GBufferRenderModule` wrote `GameSettings.m_defaultroughness` (0.5) instead of the material's roughness for every material without a roughness map. So the 0.9–0.95 rough hall got glossy reflections.
- **SSR replaced the reflection instead of blending.** On a ray hit, `DeferredEnvironmentMap.fx` swapped the specular term for the raw scene colour, ignoring SSR's alpha and the `(1 - roughness) × fresnel` weight the cubemap uses. Each jittered ray hit or missed per pixel, giving speckle.
- **Fog shafts aliased.** Each froxel tested the shadow map once, but distant slices are about 10 m deep against 12 m slat spacing. Also, `noise.png` is greyscale, so the froxel X/Y jitter only moved along the diagonal, which left diagonal streaks.
- **Post-processing defaults.** Bloom at threshold 0 with mip strengths of 1 smeared the whole frame. Chromatic aberration at 0.035 left red fringes on edges.

- `GBufferRenderModule.SetMaterialSettings`: uses `material.Roughness`. `m_defaultroughness` now only applies in the default-material debug view.
- `ScreenSpaceReflections.fx`: alpha is coverage only (edge and facing fade). Ray spread uses roughness² instead of roughness.
- `DeferredEnvironmentMap.fx`: `GetSSR` is a depth-aware 5×5 resolve (colour weighted by coverage, firefly weight `1 / (1 + luma / FireflyThreshold)`). The result blends into the cubemap reflection by coverage, with the same roughness/fresnel weight.
- `Froxel.fx`: `GetBlueNoiseJitter` returns three decorrelated values. `ComputeShadowAlongSlice` averages 6 stratified shadow tests through each froxel's depth.
- `GameSettings`: bloom strengths 0.25 / 0.5 / 0.5 / 0.5 / 0.5 (were 0.5 / 1 / 1 / 1 / 1). Chromatic aberration 0 (was 0.035). The vignette no longer turns off when chromatic aberration is 0 (`PostProcessing.fx` skips the fringe sample instead).
- Measured offscreen in `GodRayTest` at 1280×720, six views, still camera:
  - frame-to-frame shimmer went from 0.83 to 0.17 (mean luma change per pixel, out of 255);
  - without TAA, raw grain went from 3.7 to 0.07;
  - RMS contrast went from 64 to 71 (inside the hall) and from 45 to 52 (side view).
- `Docs/markdown/Scene_Lighting_and_Fog.md`: new **Image clarity** section, a fog shadow-sampling note, and updated **Current issues**.
- Effect on other scenes: materials without a roughness map now render with their own roughness, so ones that relied on the 0.5 override will look different.
- `Tests/Components` passes, including `--graphics`. Not yet checked in the Anvil viewport.

- Claude

## Added: day/night cycle tuning guide

- New section **Tuning a scene for the day/night cycle** in `Docs/markdown/Scene_Lighting_and_Fog.md`. It covers:
  - the sun and moon path and timings;
  - how the scene's brightest directional light acts as a template for the cycle light;
  - a table of recommended settings, saying where each is edited (Inspector, Environment panel, Post Processing, or the `.obsc` file);
  - a list of hours to check, with what to look for at each.
- Corrected the **Direct lights** section: Anvil only shows colour, intensity and Cast Shadows for directional lights. The shadow settings are edited in the scene file.

- Claude

## Fixed: lighting flickers when the sun or moon is overhead

**Why:** In `GodRayTest`, sunlight flickered while the sun or moon passed overhead:
- At noon the frame's average brightness jumped by about 13/255 every frame, against about 0.5 at 09:00.
- The cause was shadow acne on surfaces facing the light, such as the ground and roof tops.
  - The shadow map's write bias, `(1 - |normal.z|) * SizeBias`, is almost zero for those surfaces.
  - The soft PCF lookup (filtering 1 and 2) reads texels up to 2–3 away with no bias of its own.
  - So a surface tilted slightly from the light shadowed itself in a noisy pattern, and TAA's per-frame jitter made it shimmer.

- `DeferredDirectionalLight.fx`: `CalcShadowTermSoftPCF` subtracts a slope-scaled receiver bias (`GetSlopeBias`). It is half a shadow texel plus the kernel reach times tan(angle to the light), capped at tan = 4. The texel size comes from a new `ShadowSize` parameter, set in `DirectionalLight.ApplyShader` through `Shaders.deferredDirectionalLightParameter_ShadowSize`.
- After the fix, the per-frame brightness change at noon is 0.09/255, and at midnight 0.1–0.3/255 (it was 3.3).
- Shadow edges stay attached.
- God rays are unchanged: the froxel fog uses its own shadow test in `Froxel.fx`, and the shadow map itself is untouched.

- Claude

## Added: god ray test scene

**Why:** To check that sun and moon shafts (froxel fog) show up across the whole day/night cycle.

- New `Engine/Content/Scenes/GodRayTest.obsc`. It has:
  - a 120 m hall with a slatted roof and east and west louvres, a dark backdrop wall and a reference sphere;
  - a camera 110–230 m away with Freecam, past the fog's 30 m start distance;
  - the day/night cycle on, from 07:00, lasting 4 minutes;
  - a `Sun` template light with intensity 100 and a 260 m shadow box covering the hall.
- Checked by rendering it offscreen at ten hours with default fog, fog on and off. Shafts show at every hour:
  - clear from 08:00 to 15:00;
  - faint at sunrise and sunset;
  - about a third as strong under the moon from 21:00 to 03:00;
  - weakest at 19:00, with the moon low.
- `Tests/Components/SampleSceneChecks.cs` (`RunGodRays`) checks that the scene loads, that the hall fits inside the shadow box, and that the camera is past the fog start.
- `Docs/markdown/Scene_Lighting_and_Fog.md` documents the scene and the results.

- Claude

## Added: scene lighting and fog documentation

- New `Docs/markdown/Scene_Lighting_and_Fog.md`. It covers:
  - what lights a pixel: direct lights, the environment cubemap, baked probes, screen-space effects, froxel fog and exposure;
  - the Environment, Lighting and Post Processing panels, with their defaults;
  - how probes are sampled: normal offset, visibility test and reflection darkening;
  - a checklist for lighting interiors;
  - the `AutoExposureTest` sample scene;
  - a code map.
- Its **Current issues** section lists what is still wrong or missing:
  - indoor god rays are faint because fog is global and starts 30 m from the camera; Fog Volume versus per-scene fog is undecided;
  - Post Processing settings are not saved;
  - fog sparkles at high density, and beams are soft;
  - unbaked interiors are lit by the outdoor cubemap;
  - there is one environment sample per scene, and it can't be edited in Anvil;
  - the bake ignores the day/night cycle and has to be redone by hand;
  - probe lighting is low-frequency, and old `.probes` files have no visibility data;
  - the fog phase change affects existing scenes.

- Claude

## Fixed: probe light leaking through walls, and backwards fog scattering

**Why:** The house interior looked odd: corners and wall edges glowed, there was a bright smear under the ceiling, and walls were blotchy. All of it was baked probe light leaking through geometry thinner than the 0.57 m probe spacing:
- the 0.2 m ceiling let in light from the open attic,
- the 0.3 m walls let in light from the sunlit yard.

Normal-offset sampling only helped along a surface's own axis, not in corners. Separately, there were no sun shafts through the window, for two reasons:
- The sun didn't shine through it.
- The froxel fog's phase function was backwards: looking towards the sun gave the back-scatter minimum (about 18× too dim), and looking away gave the peak.

- **Probe visibility** (a simplified DDGI visibility test):
  - `ProbeVolumeBaker` records each probe's mean free distance along ±X/±Y/±Z from the rays it already traces. Each is cos⁴-weighted and capped at 4 cells.
  - `ProbeVolumeData` has new `DistPos`/`DistNeg` fields. The `.probes` format is now version 2; version-1 files still load and behave as before (unlimited distances).
  - `DeferredEnvironmentMap.fx` `SampleProbeVolume` now blends the 8 surrounding probes by hand. Each probe is weighted by `ProbeVisibility`: a harmonic blend of the axis distances, falling off with (free/d)⁴ once the shaded point lies beyond a wall. It is also weighted by DDGI's smooth backface term. If every neighbour is blocked, it falls back to plain trilinear.
  - `ProbeVolumeData.EvaluateIrradiance` does the same on the CPU, including the half-cell normal offset, so later bake bounces don't leak either. `SampleSH` stays plain trilinear (used for the open-air capture point).
  - `LightingSystem` uploads the distances as `ProbeDistPos`/`ProbeDistNeg`, and `DeferredEnvironmentMapRenderModule` binds them.
  - Measured on the rebaked scene: the south-west corner leak dropped from 0.40 to 0.050, and the top of the east wall from 0.74 to 0.069. Mid-wall is 0.045.
- **Froxel fog phase** (`Froxel.fx`): the Henyey-Greenstein angle now uses the light's travel direction against the direction to the camera, for both the sun and point lights. Looking towards the sun now gets the forward-scatter peak. **This changes every scene's fog:** the glow is now around the sun instead of opposite it.
- `Scenes/AutoExposureTest.obsc`: the sun now comes from the south-east, (-0.6, 0.6, -0.55), so it shines through the east window as well as the doorway. Probes were rebaked with distances and 1024 rays per probe (was 256; the blotches were sampling noise from the small openings), which takes about 15 s.
- **Still open:** with the default fog (density 0.03, which only starts 30 m from the camera), shafts indoors are faint. Fog density is a global Post Processing setting, so fog dense enough for clear indoor beams would also haze the outdoors. That needs a local or per-scene fog, which is not decided yet. At high density the froxel fog also shows sparkle noise on walls (an existing issue).
- `Tests/Components/SampleSceneChecks.cs`: added checks that the bake stores distances, that the corner and ceiling-seam leaks stay under 25% of plain trilinear, that `Visibility` blocks straight and diagonal views through a wall, that distances survive save/load, and that open-air lookups still match plain SH.
- Validation: all component and `--graphics` checks pass (233). Rendered and measured in a hidden engine instance from the reported viewpoint and three others. Not yet looked at in Anvil.

- Claude

## Fixed: house interior in the auto exposure scene was lit like the outdoors

**Why:** Auto exposure was working, but the room was only about 1 stop darker than the sunny outside, so it barely changed. Measured in the running engine:
- Turning off environment mapping made the interior about 7 stops darker. The outdoor reflection cubemap (captured at y = -12) was being applied inside the closed room with nothing blocking it.
- Most of that light was the cubemap's **specular** term: a flat, view-dependent reflection of the bright outdoors on every wall. That caused the milky haze.
- The scene also had no baked probes, so the diffuse ambient was unoccluded too.

- `DeferredEnvironmentMap.fx`: inside a baked probe volume, cubemap reflections are now scaled by *probe irradiance here ÷ probe irradiance at the cubemap's capture point* (luminance, clamped to 1, faded out with the volume's border weight). A closed room no longer reflects the sunny outdoors. SSR is not scaled, because it shows real on-screen geometry.
- `DeferredEnvironmentMap.fx`: probes are sampled half a cell out along the surface normal. A wall's inner face now reads the probes in the room it faces instead of blending in the sunlit ones on the other side, which reduces light leaking through walls.
- `DeferredEnvironmentMapRenderModule.SetProbeVolume(...)` takes the capture position and uploads the probe SH there (`CaptureSHR/G/B`). `Renderer` passes `EnvironmentSample.Position`.
- `ProbeVolumeData.SampleSH(...)`: new method that returns the trilinear SH coefficients at a point. `EvaluateIrradiance` now uses it.
- `Scenes/AutoExposureTest.obsc`: now has a `Lighting` section and a baked `AutoExposureTest.probes` (33×42×14 probes at 0.57 m spacing, about 3 s to bake). The grid is placed so that no probe row falls inside the 0.3 m walls. To rebake, use Inspector > Lighting > Bake. Manual bounds are saved in the scene.
- Result in the running engine (scene HDR log-average luminance and adapted EV, with defaults Min -3 / Max +3):

  | View | Before | After |
  | --- | --- | --- |
  | Outside | -1.8 log2, EV -1.8 | -1.6 log2, EV -2.0 |
  | Inside, facing the back wall | -2.8 log2, EV -0.65 | -4.3 log2, EV +1.2 |
  | Inside, facing the doorway | -2.6 log2, EV -0.9 | -4.8 log2, EV +1.7, doorway blows out |

- Scenes without a probe bake are unchanged. Interiors in other scenes need a bake to get this occlusion.
- `Tests/Components/SampleSceneChecks.cs`: added checks that the scene ships probes covering the house and the capture point, that `SampleSH` matches `EvaluateIrradiance`, and that the room's probes see under 25% of the capture point's light towards the back and west walls.
- Validation: all component and `--graphics` checks pass (229). The scene was rendered and measured in a hidden engine instance. It has not been looked at in Anvil itself.

- Claude

## Added: Freecam script and Script Behaviours on the Main Camera

- New `Engine/Content/Scripts/FreecamScript.cs`, registered as **Freecam** (`freecam`). In Play mode: hold right mouse to look, W/A/S/D to move, E/Q for up/down, Shift for 4× speed, and scroll while holding right mouse to change speed. Movement eases in and out, pitch stops short of vertical, and it starts from the camera's saved view.
- The Main Camera can now hold Script Behaviours. Select **Main Camera** in the Hierarchy, then **Add Component > Script Behaviour**; on the camera it defaults to Freecam. Only Script Behaviours are offered, because other components need a gameobject.
  - `Camera`: `Components`, `AddComponent`/`RemoveComponent`/`GetComponent(s)`, `SupportsComponent` and `HasActiveScript`.
  - `ScriptBehaviourComponent.HostCamera`: camera-hosted scripts get a `null` owner.
  - `ScriptBehaviour.Camera`: on a camera, the transform helpers (`Position`, `Rotation`, `Forward`, `LookAt`, ...) move and turn the camera. `Raycast` and sounds work; physics-body and Audio-component helpers do nothing there.
  - `EditorBridge`: id -1 (`MainCameraId`) routes component add/edit/remove to the main camera, and the camera's snapshot carries its components.
  - `SceneSerialization`: `MainCamera.Components` is saved and loaded. Older scenes load with none.
  - `PlayModeController` starts, updates and stops camera scripts. **Stop now restores the main camera's position and direction.** Before, anything that moved the game camera in Play also changed the saved camera.
  - `Input`: the built-in Play camera controls are skipped while an enabled script is on the camera, so the two don't fight.
  - Anvil: the Main Camera shows **Add Component** (Script Behaviour only) and no Role.
- `Scenes/AutoExposureTest.obsc`: Freecam is attached to the camera, so Play flies in and out of the house.
- Docs: "Scripts on the Main Camera" section in `Docs/markdown/Script_Behaviours.md` (Freecam controls, helpers on a camera), plus a note in `CLAUDE.md`.
- Added `Tests/Components/FreecamChecks.cs`:
  - Add via the Inspector, defaulting to Freecam, and refusal of non-script components.
  - Flying forward, Shift speed, rising with E, easing to a stop, mouse look without roll, and the pitch limit.
  - Enable/disable from the Inspector, and Stop restoring the camera.
  - Save/load and removal.
- Validation: the solution builds, and all component checks pass. Not yet flown in the running editor.

- Claude

## Added: auto exposure sample scene

- New `Engine/Content/Scenes/AutoExposureTest.obsc` for testing eye adaptation by walking between bright sunlight and a dark interior. It is built from the built-in `Cube` and `IsoSphere` meshes:
  - A 120 m grass ground, and a plaster house with an 8 x 6 m room and 3.5 m walls.
  - A doorway in the south wall (1.5 x 2.4 m) and a window in the east wall, so you can look out from inside and in from outside.
  - A ceiling slab sealing the room, with a pitched red roof on top.
  - A table, ball and crate inside, and a white post outside.
  - A bright shadow-casting sun (intensity 100), and a dim warm interior lamp (intensity 3, radius 7).
  - The day/night cycle is off at 13:00. The game camera stands 14 m south, facing the doorway.
- Anvil: double-clicking a `.obsc` file in the Assets panel now opens that scene (`MainWindowViewModel.OpenSceneAsset`). Before, it did nothing.
- Added `Tests/Components/SampleSceneChecks.cs`. It checks that the scene loads every object, the sun is bright and the lamp dim, the room is closed apart from the door and window, and double-clicking a scene asset queues it to load.
- Validation: all component checks pass. Not yet opened in Anvil, so the look and the amount of exposure change are untested.

- Claude

## Fixed: GameObject menu in the Anvil title bar did nothing

**Why:** The **GameObject** menu items had no commands. `MainWindowViewModel` already had `AddEntity`, `AddDirectionalLight` and `AddPointLight` commands, but nothing used them.

- `MainWindow.axaml`: **GameObject > 3D Object > Cube / Sphere** and **GameObject > Light > Directional Light / Point Light** now create the object at the camera focus through the editor bridge. Sphere uses the built-in `IsoSphere` mesh.
- Removed **Create Empty** and **Capsule**. Every gameobject needs a mesh, so the engine has no empty gameobject, and there is no capsule mesh in Content.
- `MainWindowViewModel`: the Hierarchy **+** menu now runs the same commands and lists the same four objects. It used to offer only Point Light. New directional lights use intensity 100, which matches the starter scene's sun; the old value of 1 was too dim to see.
- Added `Tests/Components/GameObjectMenuChecks.cs`: the menu commands queue on the game thread and create a cube, a sphere and both light types, and the **+** menu matches.
- Validation: Anvil builds, and all component checks pass. Not yet clicked through in the running editor.

- Claude

## Added: built-in transform, physics and audio helpers for Script Behaviours

- `ScriptBehaviour` (`Engine/Scripting/ScriptBehaviour.cs`) now has helpers for the gameobject it runs on:
  - **Transform:** `Position`, `Rotation`, `Scale`, `Right`/`Forward`/`Up` (local +X/+Y/+Z), `Translate`, `Rotate` (degrees, world or local axis), `SetRotation`, `LookAt`, `TransformPoint`, `TransformDirection`.
  - **Physics:** `Physics`, `HasRigidbody`, `Velocity`, `AngularVelocity`, `AddForce`, `AddForceAtPosition`, `AddImpulse`, `AddTorque`, `AddAngularImpulse`, `Raycast` (ignores the caster and returns a `RaycastHit` with gameobject, point, normal and distance). Without a Dynamic body these do nothing and getters return zero.
  - **Audio:** `PlayAudio`/`StopAudio`/`IsAudioPlaying` for the gameobject's Audio component. `PlaySound` (2D), `PlaySound3D` (follows the object) and `PlaySoundAt` (fixed point) return a new `ScriptSound` handle (`Volume`, `Pitch`, `Loop`, `Paused`, `Stop`). `StopAllSounds` stops them. Sounds a script starts stop automatically when the script stops.
  - `GetComponent<T>()` and `Log(message)`.
- `PhysicsSystem`: added `ApplyAngularImpulse`, `SetBodyVelocity` and a closest-hit `RayCast`.
- `ScenePhysics`: maps BEPU handles back to gameobjects for raycasts. Added per-entity `TryGetVelocity`/`SetVelocity`/`ApplyImpulse`/`ApplyAngularImpulse`, a static `Current` and the `RaycastHit` struct. `BasicEntity.PhysicsScene` records which `ScenePhysics` owns its body.
- `ScriptBehaviourComponent` stops a script through `ScriptBehaviour.Shutdown()`, which runs `Stop()` and then releases the script's sounds.
- `Docs/markdown/Script_Behaviours.md`: new "Built-in helpers" section with reference tables, units, and hover and engine-sound example scripts. Both examples compile against the engine.
- `Tests/Components/ScriptBehaviourChecks.cs`: 16 new checks covering transform math, physics on a real BEPU body (velocity, impulse, force × DeltaTime, torque, off-centre force, raycast hit and miss), and audio/physics helpers being safe to call without a body or audio device.
- Validation: the engine builds, and all component checks pass. Not tried in a running Play session, and audio playback was not tested with FMOD installed.

- Claude

## Fixed: clipped Inspector header tabs

**Why:** The Inspector's **Selection / Post FX / Lighting** buttons used a `toolbarChip` class that had no style. They rendered as full-size default buttons (32px minimum height) in the 20px header row, so they were cut off top and bottom and ran past the right edge of the 260px column. The active tab was not highlighted.

- `MainWindow.axaml`: the tabs now use the existing compact `pill` style, which highlights the active view. They share the header width equally (`UniformGrid`) beside the gear icon.
- The "Inspector" label is removed from this header because the column cannot fit it beside three readable tabs. The gear icon keeps an "Inspector" tooltip.
- Validation: Anvil compiles (built to a scratch folder, because the running Anvil locked its output). Not yet checked by eye in Anvil.

- Claude

## Added: eye adaptation / auto exposure

- New post-processing effect: the image's exposure now follows how bright the scene is, so the view brightens slowly after moving into a dark area and darkens quickly when stepping into light.
- `Shaders/PostProcessing/AutoExposure.fx` + `AutoExposureFilter` (`RenderModules/PostProcessingFilters`): each frame the HDR image is metered at 256x256 as a center-weighted average of log2 luminance. That average is reduced to 1x1 (256 -> 64 -> 16 -> 4 -> 1), and a 1x1 EV value moves toward the target that maps it to the key value. The value stays on the GPU (no readback stall). NaN/Inf pixels are ignored, and the first frame (or re-enabling) snaps instead of fading.
- `PostProcessing.fx` multiplies its exposure by `exp2` of the adapted EV. The manual **Exposure** and the day/night exposure offset still apply on top as compensation, so nights still read as night.
- `Renderer.Draw` meters once per frame after bloom (`UpdateAutoExposure`). `RenderMode` runs twice per frame, so metering there would adapt twice.
- New `GameSettings`: `g_AutoExposure` (on by default), `g_AutoExposureKey` (0.18), `g_AutoExposureMin`/`Max` (-3/+3 EV), `g_AutoExposureSpeedDarkToLight` (3/s), `g_AutoExposureSpeedLightToDark` (1/s), `g_AutoExposureCenterWeight` (0.5).
- Anvil: new **Eye Adaptation** section in the Post Processing inspector with all of the above.
- Added `Tests/Components/AutoExposureChecks.cs` (`--graphics`). It checks the first-frame snap, gradual adaptation both ways at the right speeds, settling, the EV clamp, and that NaN/Inf pixels are ignored.
- Note: the bloom threshold is still applied before exposure, so it does not follow the adapted exposure.
- Validation: solution build passes, and all component checks pass including `--graphics`. The standalone engine ran for 25 s without errors. Not yet checked by eye in the running engine or Anvil.

- Claude

## Fixed: Add Component adding to the wrong gameobject

**Why:** The Inspector's **Add Component** button reused one `MenuFlyout`. Its menu items kept running the first gameobject's add commands after the selection changed. The engine, bridge and reconciler addressed the right object; the wrong id came from the stale menu items.

- `MainWindow.axaml`: the Add Component button no longer has a `Button.Flyout`. It uses `Click="AddComponentButton_Click"`.
- `MainWindow.axaml.cs`: new `AddComponentButton_Click` builds a new `MenuFlyout` on every click from the `AddableComponents` of the gameobject shown in the Inspector, and shows it at the button.
- Two earlier tries in this session did not fix it: rebinding the flyout's items when it opened (the menu then stayed closed, because a `MenuFlyout` with no items never opens), and when the selection changed (the old items still ran).
- Validation: Anvil compiles (built to a scratch folder, because the running Anvil locked its output). All component checks pass. Not yet checked by eye in Anvil.

- Claude

## Added: deforming water, buoyancy, and gameobject roles

- **Water deforms:** four Gerstner swell waves now move the mesh in `Water.fx`. The surface rises and falls, and crests sharpen as points move sideways. `WaterRenderModule` subdivides each water mesh part once (up to about 131k triangles) and `MeshMaterialLibrary` draws that copy, so a flattened Cube or plane has vertices to move. Swell waves shorter than three grid cells fade out on very large meshes. Eight shorter ripple waves still shape the normal only.
- Squeezed and high crests gather foam, and sunlight through thin crests tints them turquoise. Foam, depth colour and shore effects follow the moving surface.
- New material setting **Wave Height** (crest-to-trough swell in metres, default 0.5, max 10). It saves with the Material component, is shown in the inspector, and is set by the water example. Existing water picks up the default swell. **Wave Strength** is now labelled **Ripple Strength**.
- **Roles:** every gameobject has a `Role` (`Default` or `Water`), chosen in the Inspector under the name. It saves by name in scenes, and older scenes load as Default. Copies keep it, and it travels through the editor snapshot. New `IEditorBridge.EnqueueSetRole` marks the scene dirty. **Apply Water Example** also sets the Water role.
- A Water-role object is a water volume: its XY footprint, from the top of its bounds downward. It builds no physics collider. With a Water material, its surface follows the same waves the shader draws (`WaterWaves.cs` mirrors the shader's swell).
- **Buoyancy:** the Physics component has a **Buoyancy** option for Dynamic bodies, with **Float** (push when submerged relative to weight, default 2 = floats half-submerged) and **Drag** (default 3). `ScenePhysics` samples each buoyant body's bounds as a 3x3x3 grid before each Play step. It pushes up the submerged cells at their own positions and slows them, so bodies right themselves and ride the swell. Physics now receives the game clock so it matches the shader.
- Added `Tests/Components/WaterChecks.cs`. It covers wave height lookup, settling half-submerged, sinking, riding the swell, and role and buoyancy editing, cloning and save/load, including older scenes. GPU checks now confirm water meshes are subdivided and that the swell moves the geometry.
- Updated `Material_Component.md`, `Gameobject_Components.md` and the CLAUDE.md recipes.
- Validation: solution build passes. All 182 component checks pass, including `--graphics`. Not yet checked by eye in the running engine or Anvil.

- Claude

## Fixed: ghosting trails behind meshes when the camera moves

**Why:** The TAA pass blended 93.75% of the reprojected previous frame into every pixel and never rejected history that no longer matched. Background that an object edge had just uncovered kept the object's old colour for about 16 frames, which left an afterimage.

- `TemporalAntiAliasing.fx` now clips the history colour to the current frame's 3x3 neighbourhood (variance clipping in YCoCg, bounded by the min/max box) before blending. Stale history is pulled back into the colour range that is visible now.
- Reprojection uses the closest depth in the 3x3 neighbourhood, so silhouette pixels move with the foreground object instead of the background.
- Neighbourhood loads are clamped to the screen edge. Removed the commented-out legacy overlap/depth-rejection experiments.
- Validation: the engine build compiles the shader. Not yet checked in the running engine.

- Claude

## Updated: script assets and multiple scripts per gameobject

- Moved the compiled example source to `Engine/Content/Scripts/SpinExampleScript.cs`. It now appears in Anvil's Assets > Scripts folder and uses the existing `.cs` double-click editor launcher (VS Code, with Notepad fallback). Script sources are copied into build and publish Content folders.
- Gameobjects can now attach multiple Script Behaviour components, including multiple independent instances of the same script. Each attachment has its own script selection, Enabled checkbox, and removal command; Add Component remains available for adding more scripts.
- Added generic repeatable component registration and persisted attachment IDs. Inspector reconciliation and bridge mutations target each attachment by ID, so removing a middle script or receiving a stale editor event cannot edit a neighbouring script. Cloning gives every copied attachment a fresh ID. Other component types retain their single-attachment limit; scenes without attachment IDs still load.
- Updated script authoring and component documentation. Added integration checks for asset visibility and editor routing, copied script source, multiple script instances on one gameobject, independent edits/disable/removal, error isolation, focused inspector stability, cloning, scene persistence and older records.
- Validation: engine and editor builds and the full component integration suite pass. Existing build warnings remain.

- Codex

## Added: attachable C# Script Behaviour component

- Added **Inspector > Add Component > Script Behaviour** with an Enabled checkbox, script picker, and removal. Script IDs and Enabled settings save in scenes and clone independently through the existing component registry and editor bridge.
- Added `ScriptBehaviour` with `GameObject`, frame delta in seconds (`DeltaTime`), and `Start()`, `Update()`, and optional `Stop()` hooks. `ScriptRegistry` maps stable scene IDs to compiled C# behaviours; each object and Play session receives a fresh instance. Scripts added or re-enabled during Play start before updating. Script changes, disabling, removal and stopping release the old instance. Missing script IDs and hook exceptions are logged and prevent repeated failing updates.
- Added `SpinExampleScript`: `Start` captures the initial rotation; `Update` rotates around Z at 45 degrees per second using delta time. Stop restores the editor transform through the existing Play snapshot.
- Play-mode component iteration now tolerates scripts removing components during hooks.
- Added script authoring and attachment documentation in `Docs/markdown/Script_Behaviours.md`, linked from the gameobject component guide.
- Verified the solution build and full component integration suite, including the editor build, script picker edits, clone independence, scene save/load, Play lifecycle, runtime attachment, example rotation, error isolation, and self-removal. Existing build warnings remain.

- Codex

## Fixed: Audio components were silent in the editor

**Why:** `BasicEntity.IsEnabled` defaulted to `false` and nothing ever set it to `true`. The renderer ignores the flag, so objects looked normal. But `AudioComponent.Play`, Play-mode component start/update and ray picking all skip disabled entities, so the inspector's Play button and Play on Start did nothing. FMOD itself was fine (the log shows 2.02.37, matched). A second problem: 3D audio used a 1-unit minimum distance, so even playing sounds were −14 dB at the 5 units where new objects spawn and −26 dB at 20 units (measured with FMOD's channel audibility).

- `BasicEntity.IsEnabled` now defaults to `true`.
- Scene format is now version 2. Version-1 scenes load their entities as enabled, because the saved `false` was the stuck default. Version-1 files still load; version-2 files keep deliberately disabled objects.
- Audio component: new **Min Dist** (default 10, full volume inside it) and **Max Dist** (default 1000) settings, shown in the inspector when 3D Spatial is on. They apply live to a playing sound and save with the scene.
- Added checks for new entities starting enabled, version-1 migration versus deliberate disable, falloff distance edits/persistence, and (with `--audio`) real FMOD playback at full volume from a freshly spawned object 5 units from the listener. The solution build and the full suite pass, with `--audio` and `--graphics`.

- Claude

## Added: Physics component; fixed components landing on the wrong gameobject

**Why components went to the wrong object:** loading a scene gave each entity its saved ID, but the viewport's ID/picking pass kept the temporary ID the entity got on construction (`WorldTransform.Id`). After loading a saved scene, clicking one object could select a different one, so **Add Component** and inspector edits went to that other object.

- Fixed: `BasicEntity.Id` now updates `WorldTransform.Id`, so picking, outlines and selection use the saved ID. Scene load also gives a new ID to entities with a missing or duplicate saved ID, and to the environment probe, so two objects never share one.
- Fixed: the Material and Light color pickers bound to "whatever is selected now". With a picker open, selecting another object sent color edits to it. Pickers now stay attached to the component that opened them (`OwnedFlyout_Opening`).
- Fixed: the Material shader ComboBox could send an invalid `-1` type while its template switched, which reset the material to Basic.
- Fixed: when a saved ID is reused by a different kind of object after a scene swap, the inspector now creates new editors for it instead of reusing the old object's.
- **Physics is now a component** (`Engine/Components/PhysicsComponent.cs`): Inspector > Add Component > Physics, with Enabled, Body (Static/Dynamic, default Dynamic) and Mass. The old fixed Physics section, `PhysicsInfo` and `PhysicsSnapshot` were removed. `BasicEntity.PhysicsType`/`Mass` are now read-only values taken from the component, and a disabled component means no body. Scenes save physics in `Components`; older scenes with an entity-level `Physics` record load it as the component.
- Component system cleanup: `BasicEntity.GetComponent<T>()`, `AddComponent` (rejects duplicates) and `RemoveComponent`; `GameComponent.OnAdded`/`OnRemoved` hooks; registry definitions can take a per-gameobject factory (Material uses `MaterialComponent.FromOwner`). The Material special cases in `EditorBridge` are gone. The registry also rejects duplicate IDs and looks up types directly. Add Component order: Material, Physics, Audio.
- Documented how to add a component in `CLAUDE.md` ("Adding a Gameobject Component").
- Added checks for physics (add once, inspector edits, mass clamp, disable, clone, save/load, legacy record migration, remove), persisted IDs matching picking IDs, duplicate ID reassignment, components staying on their own gameobject, and editor reset on ID reuse. The solution build and the full component suite pass, including `--graphics`.

- Claude

## Added: day/night sky settings; reworked water that darkens at night

Why night still looked lit: offscreen captures of the real engine showed night values in the HDR buffer were already dark (night water was about 0.04 in blue). The tonemapper then lifted them a lot (to 118/255), because the Hejl filmic curve already returns display-ready values and the shader applies gamma 2.2 again. Water also added a fixed ambient term, and it sampled the reflection cubemap upside down: the capture stores Z flipped and the deferred shader corrects for that, but the water shader did not. So the water reflected the ground under the probe instead of the sky.

**Sky settings** (Environment inspector, day/night mode; saved with the scene, older scenes get the defaults):
- **Sky** colors: day sky, day horizon, sunset, night sky, night horizon. They drive the procedural sky in [DeferredEnvironmentMap.fx](Engine/Content/Shaders/Deferred/DeferredEnvironmentMap.fx).
- **Sun, moon and stars:** sun brightness and size, moon brightness and size, and star brightness. Sun and moon brightness also scale the cycle's sun and moon light.
- **Exposure:** day (default −1 EV) and night (default −2.5 EV) offsets, blended by daylight and added to the Post FX exposure (`EnvironmentSky.ExposureOffset`, applied each frame in `Renderer.Draw`). Nights now look dark and noon is less washed out. The offset is zero when the cycle is off.
- **Reset sky look** restores colors, sun/moon/stars and exposure, and keeps the time and cloud settings.
- The reflection capture now stores the procedural sky at the brightness the main view shows it (half of what it was), so reflections are never brighter than the sky. Static skybox scenes are unchanged.

**Water** ([Water.fx](Engine/Content/Shaders/Forward/Water.fx), [WaterRenderModule.cs](Engine/Renderer/RenderModules/WaterRenderModule.cs)):
- Lighting now comes only from the cycle's light and the captured sky. The fixed ambient term is gone, so water follows the time of day. Cubemap lookups are flipped to match the capture, and reflections stay above the horizon.
- Eight directional waves that move at real deep-water speeds. Short waves fade out with distance to avoid shimmer.
- Depth-aware: the renderer passes the G-buffer depth, so shallow water lets the scene show through and turns turquoise (red light is absorbed first), while deep water takes the surface color. Edges where geometry meets the surface are softened.
- Shore foam and wave-crest foam, lit like a white surface, so it dims at night. A sun/moon highlight, and a backlit glow on wave crests.
- New material parameters: **Clarity** (visible depth in metres, default 4) and **Foam** (0–1, default 0.5), in `MaterialComponent`/`MaterialEffect` and in the water section of the Material inspector. The water example sets both.
- Added checks for sky settings (inspector, save/load, defaults, normalization, reset), day and night exposure, moon brightness, sky color, night water versus day water, shallow versus deep water, shore foam, and the Clarity/Foam round trip. The solution build and the full component suite pass, including `--graphics`. Noon, dawn, dusk and midnight were also checked in renders of the real engine with water, a ground slab and objects crossing the surface.

- Claude

## Added: procedural clouds for the day/night sky

- New shader include [clouds.fx](Engine/Content/Shaders/Common/clouds.fx), used by the day/night sky in [DeferredEnvironmentMap.fx](Engine/Content/Shaders/Deferred/DeferredEnvironmentMap.fx). It draws one cloud layer from distorted value noise projected onto a flat plane above the camera. Clouds fade out toward the horizon and are drawn last, so they cover the sun, moon and stars.
- Lighting follows the cycle. Clouds are white at noon, warm at sunrise and sunset, and dark blue-grey at night with faint moonlight. They darken where more cloud lies toward the light, have darker cores, and get a bright edge when you look toward the sun or moon. Full overcast keeps visible structure instead of a flat grey sheet.
- Added **Cloud coverage** (0 clear to 1 overcast, default 0.45) and **Cloud speed** (0–10, default 1) to `EnvironmentSettings`. They save with the scene, older scenes load with the defaults, and they appear as sliders in the Environment inspector's day/night section. Heavy cover also dims the cycle's sun and moon light, down to 50% at full overcast.
- Cloud drift builds up in `EnvironmentSky` and wraps at the noise's 256-cell repeat period, so it never loses precision or jumps. The drift is passed to the shader through `DeferredEnvironmentMapRenderModule.SetClouds`.
- Only changing the cycle toggle, starting hour or duration restarts the cycle. Before, any environment edit (including the new cloud sliders) reset the time of day.
- Added checks for cloud settings in the inspector, save/load, older-scene defaults and invalid values. Rendering checks cover clouds drifting without restarting the cycle, overcast covering the noon sky, overcast halving sunlight, and night clouds staying dark and cool. Noon, sunrise, dusk, midnight and four coverage levels were also checked visually in offscreen renders.

- Claude

## Fixed: day/night cycle nights stayed lit and warm

Nights stayed bright because the scene's own sun (intensity 100, white, shadowed) was still rendered next to the cycle's sun. The cycle's sun only reached intensity 3, so the fixed scene sun did nearly all of the lighting at every hour. The baked probe ambient also kept the daytime bounce light at night.

- While the cycle is on, its light replaces the scene's directional lights for rendering ([EnvironmentSky.cs](Engine/Renderer/EnvironmentSky.cs)). The saved lights are not changed and still show as editor gizmos. The cycle light takes its peak intensity and shadow settings from the brightest enabled scene directional light. With no scene light, it falls back to intensity 100 with the default shadow settings.
- Added a moon opposite the sun (`EnvironmentSettings.MoonDirection`). Below the horizon the same shadowed light becomes cool blue moonlight at 8% of the sun's peak intensity. The sun fades to zero at the horizon, so the switch from sun to moon is not visible.
- Baked probe ambient is scaled from 100% at day down to 8% at night (`EnvironmentSky.AmbientScale`, applied in `Renderer.DrawEnvironmentMap`).
- The procedural sky now draws a faint moon disc and glow ([DeferredEnvironmentMap.fx](Engine/Content/Shaders/Deferred/DeferredEnvironmentMap.fx)).
- Fixed directional lights without shadows not updating their view-space direction while the camera was still. A moving sun now changes the lighting even when the camera does not move ([LightAccumulationModule.cs](Engine/Renderer/RenderModules/DeferredLighting/LightAccumulationModule.cs)).
- Added checks for the moon direction, scene-sun replacement, moonlight intensity/colour/shadows, night ambient and noon intensity. The solution build and the component suite pass, including `--graphics`.

- Claude

## Added: Input device overview and connected controller list

- Added **Window > Input**, opening an Inspector section with current keyboard, mouse, controller, touch, and pen availability. Connected controllers show their player slot, name/type, and supported sticks, triggers, D-pad, and vibration.
- Discover keyboard/mouse devices through Windows Raw Input, touch/pen readiness through Windows digitizer capabilities, and Xbox-compatible controllers through MonoGame's WindowsDX GamePad API. Poll twice per second on the game thread, including unfocused frames, and publish immutable snapshots through the editor bridge.
- Update controller rows as devices connect, disconnect, or change; retain unchanged rows and show explicit waiting, empty, and detection-error states.
- Verified the editor build and full component integration suite, including simulated controller connection/disconnection, snapshot independence, stable rows, detection errors/recovery, and a native Windows scan. The live scan found keyboard/mouse devices and no connected controller.

- Codex

## Updated: configurable Steam App ID and persistent enable preference

- Added an editable App ID and Apply button to **Window > Steam**, plus an Enable Steam toggle. Steam now defaults to off, with Spacewar (480) as the initial test ID.
- Save the App ID and enable preference to `Engine/Content/System/SteamSettings.json`. Reopening restores both settings and connects only when enabled; closing the editor keeps the saved preference. Connect/Disconnect also persist the enabled/disabled choice.
- Applying an ID while enabled releases the current session and reconnects using the new ID, including updating the output development app ID file. Validate IDs, preserve unsaved input during status refreshes, and report save failures without changing the saved configuration.
- Added checks for first launch without native initialization, custom IDs reaching initialization, enabled/disabled reopen behavior, queued controls, reconnects after ID changes, failed connections, invalid settings, and save errors.
- Verified the editor build and complete component integration suite, including a live Spacewar connection; the project's saved default remains disabled.

- Codex

## Added: Steam connection panel using Spacewar (480)

- Added **Window > Steam** to the Anvil editor. The Inspector section shows the Steam account, Steam ID, online/offline connection status, errors, and Connect/Disconnect controls.
- Added an engine-owned Steam service that connects before renderer initialization, pumps callbacks every update even while unfocused, and shuts down with the engine. Editor connection requests run through the game-thread bridge and status uses immutable snapshots.
- Included the pinned Steamworks.NET 2025.164.1 Windows x64 wrapper, native Steam API, license, and development app ID under `Engine/thirdparty/steam`. Shared reference imports register the wrapper in each executable's dependency manifest; builds copy the native DLL and app ID, while publishing excludes the development app ID file.
- Documented the extension points for Steam achievements, matchmaking lobbies, and peer networking. This change establishes the connection; achievements and lobby gameplay remain future work.
- Verified the editor build, existing component integration checks, Steam lifecycle/queued UI checks, and a live native Steam connection with app ID 480.

- Codex

## Added: Environment skybox and day/night controls

- Replaced the viewport's inactive View label with an Environment button that opens an Inspector section. Choose a custom PNG/JPEG panorama, reset the default sky, or select a day/night cycle with a starting hour and duration.
- Added a procedural sky with sunrise, sunset, stars, and a moving sun light in Edit and Play. Reflection captures refresh twice per second during the cycle; existing scene lights remain editable.
- Saved environment settings with scenes, retained default skies for older scenes, and copied imported panoramas into Content so they survive rebuilds. Runtime textures are replaced and disposed on the game thread.
- Verified editor/shader builds, scene persistence and legacy defaults, queued controls, panorama rendering, day/night output, reset, and texture disposal with integration and DirectX checks.

## Added: texture slots and a separate Shader section in Material

- Added a Textures section with Base Color, Normal, Roughness, Metallic, Mask, and Displacement slots. Choose Content images with the file picker or drag textures from Assets; Clear removes a map and Reset restores inheritance. Assignments persist in scenes and duplicate independently.
- Moved shader selection, the water preset, and wave settings into a separate Shader section.
- Applied maps to owned material instances through the game-thread component bridge, using shared content-managed textures. Assigned roughness/metallic maps now affect the G-buffer independently; clearing maps also resets their renderer flags.
- Fixed mask technique selection without a roughness map and metallic texture binding without a normal map. Added persistence, drag/drop, cloning, texture-loading, removal, and G-buffer checks; documented texture workflow and shader choices.

## Fixed: one addable Material inspector using the original controls

- Converted the original `MaterialInfo` inspector into the registered Material component editor, reusing its color picker, roughness/metallic/emission/opacity sliders, transparency checkbox, and existing material-type selector. Water and its wave controls are part of this same component.
- Removed the separate `MaterialComponentViewModel` and automatic base-material inspector. Selecting a mesh no longer shows two material sections; **Add Component > Material** adds the single section and copies the object's current material settings.
- Preserved the original material types in component serialization and rendering, and retained compatibility with earlier water component records. Removing the component removes its inspector and restores the source surface.
- Updated component documentation and integration checks for the reused editor, existing material settings/types, and older water records.

## Added: Material component with a water shader example

- Added `MaterialComponent` and its Anvil inspector editor. **Add Component > Material** offers Standard/Water shader selection, color, roughness, metallic, emission, shadow settings, and water opacity/wave controls. **Apply Water Example** supplies a teal preset. Component settings save in scenes and clone independently.
- Added `Shaders/Forward/Water.fx` to the content pipeline and `WaterRenderModule` to the renderer. Water uses animated procedural normals, Fresnel, environment cubemap reflections, and directional highlights. It renders with alpha blending and depth testing, without depth writes, before TAA/bloom, and animates in Edit and Play modes.
- Added per-object material instances that retain imported maps. Standard materials tint albedo textures and override roughness/metallic through the G-buffer. Disabling/removing the component restores the source materials; edits, deletions, scene swaps, and unload dispose owned instances without disposing shared assets.
- Fixed material-library sort pointers when adding/removing batches, needed when inspector edits replace material instances.
- Added material persistence/inspector/clone checks and optional hidden-window WindowsDX graphics checks for water pixels, animation, reflections, depth occlusion, zero opacity, Standard tint/roughness, and material disposal. Documented usage and example limitations in `Docs/markdown/Material_Component.md`.

## Added: Physics section in the Anvil inspector (static / dynamic bodies)

Selecting a model in Anvil now shows a **Physics** section in the Inspector with a **Body** dropdown:

- **None**: no collider (the default).
- **Static**: an immovable triangle-mesh collider built from the model. Other bodies collide with it.
- **Dynamic**: a rigid body that falls with gravity and collides with other bodies. Its collider is the convex hull of the model. A **Mass** field appears for this option.

Physics only runs in Play mode. While editing, every collider follows its object, so moving, rotating or scaling with the gizmo or the inspector also moves the collider. In Play mode, dynamic bodies fall and collide. If a script or the gizmo moves a dynamic body during Play, the body is teleported there and keeps its velocity. Stop puts every object back where it was before Play and clears all velocities.

Added:

- [Engine/Physics/ScenePhysics.cs](Engine/Physics/ScenePhysics.cs): runs once per frame on the game thread and keeps BEPU bodies matching each entity's physics component. It creates, rebuilds and removes bodies when the type, scale or mass changes. It removes the bodies of deleted entities and of entities left behind by a scene swap. While editing it moves bodies to match their entities; in Play mode it steps the simulation and writes dynamic poses back into `Position`/`RotationMatrix`. The timestep is clamped to 1/20 s so a frame hitch can't push bodies through colliders. Model geometry is cached per `Model`.
- [Engine/Physics/PhysicsSystem.cs](Engine/Physics/PhysicsSystem.cs): the `PhysicsBodyType` enum (`None`/`Static`/`Dynamic`), plus `AddDynamicConvex` and `GetBodyPose`/`SetBodyPose`/`SetStaticPose`. `AddDynamicConvex` builds a convex hull and falls back to a bounding box when the model is flat or has more than 20k unique vertices. The body is centred on its centre of mass, and the offset from the entity origin is returned.
- `PhysicsSnapshot` in [IEditorBridge.cs](Engine/Editor/IEditorBridge.cs), filled for each `BasicEntity` in `EditorBridge.BuildSnapshot()`.
- `PhysicsInfo` in [SceneObjectViewModel.cs](Editor/Anvil/Models/SceneObjectViewModel.cs), reconciled in [BridgeReconciler.cs](Editor/Anvil/Services/BridgeReconciler.cs) and shown in the new Physics expander in [MainWindow.axaml](Editor/Anvil/Views/MainWindow.axaml). Edits go through `EnqueueMutate`.
- `.obsc` scenes save an optional `Physics` block (`Type`, `Mass`) per entity, and skip it for `None`. Older files still load, and the scene version is still 1.

Changed:

- [Engine/Entities/BasicEntity.cs](Engine/Entities/BasicEntity.cs): new public `PhysicsType`/`Mass` fields and internal runtime body state. `ApplyTransformation` now has a single code path. `Clone` (Ctrl+C / Insert) copies the physics component.
- [Engine/Logic/MainSceneLogic.cs](Engine/Logic/MainSceneLogic.cs): the new `UpdatePhysics(dt)`, called by `Engine.Update` through `ScreenManager.UpdatePhysics`, replaces the direct `PhysicsSystem.Step`. The simulation still only steps when `!e_enableeditor && p_physics`. On a scene swap, `DetachAll` replaces the manual static-collider removal. `EditorDelete` detaches the entity's body. `AddStaticPhysics` now only sets `PhysicsType = Static`.
- [Engine/Recources/GameSettings.cs](Engine/Recources/GameSettings.cs): `p_physics` now defaults to `true`. With `false` nothing could ever be simulated. Scenes with no physics components behave the same as before.

Removed:

- `BasicEntity.RegisterPhysics`, `BasicEntity.CheckPhysics` and the per-frame `CheckPhysics` loop in `MeshMaterialLibrary.FlagMovedObjects`. `ScenePhysics` replaces them.

Notes:

- BEPU mesh colliders are one-sided. A headless drop test confirmed that triangles with XNA's normal clockwise front faces collide, but reverse-wound triangles let bodies fall through. A model with flipped winding won't work as a Static collider.

## Added: `clean.ps1` build-output cleanup script

[clean.ps1](clean.ps1) at the repo root deletes the `bin/` and `obj/` folders of every project: Engine, Engine/Content, Editor/Anvil and Vista. It only deletes `bin/` and `obj/` folders that sit next to a `.csproj` or `.mgcb` file, so stale `.xnb` outputs can't keep removed assets loading. `-WhatIf` lists what would be deleted without deleting anything.

## Fixed: standalone engine crashed on boot due to stale asset paths

The standalone engine crashed on startup without any message. [Assets.cs](Engine/Recources/Assets.cs) still loaded assets that the content reorg had moved or removed (`GameObjects/Plane`, `GameObjects/test/cube`, `GameObjects/Tiger/Tiger`, `GameObjects/Editor/*`, `GameObjects/test/squarebricks-*`). These loads only worked because old `.xnb` files were still in `bin`. When a model had no `.bbox`, `ModelDefinition` tried to save one relative to the working directory, which was the source `Engine/Content` folder. This created a stray `Plane.bbox` there, then threw `DirectoryNotFoundException` for `GameObjects/test/cube.bbox`.

Changed:

- [Engine/Recources/Assets.cs](Engine/Recources/Assets.cs): the editor arrows and icons now load from `System/Editor/*`, and `Cube` loads from `GameObjects/Default/cube`.
- [Engine/Renderer/RenderModules/TexFilter.cs](Engine/Renderer/RenderModules/TexFilter.cs): `texStrip` now loads from `System/Editor/texStrip`.
- [Engine/Recources/ModelDefinition.cs](Engine/Recources/ModelDefinition.cs): if saving a `.bbox` cache fails, the error is logged and the engine keeps booting.
- [Engine/Program.cs](Engine/Program.cs): unhandled exceptions are written to `crash.log` next to the executable, then rethrown.

Removed:

- The unused `Assets.Plane`, `Assets.Tiger` and `Assets.RockMaterial`, whose source assets no longer exist.
- The stray `Engine/Content/GameObjects/Plane.bbox` generated by the crash.

## Added: baked lighting (irradiance probe volume) with a Lighting tab in Anvil

A first version of baked global illumination. The Inspector has a new **Lighting** tab (also under Window > Lighting). From it you can bake a 3D grid of light probes for the scene on the CPU. Inside the grid, the deferred renderer then uses the probes for diffuse ambient light instead of the environment cubemap. Probes need no lightmap UVs, so they work with every existing model.

How it works:

- **Bake.** `LightingBakeInput.Gather` takes a world-space copy of all meshes on the game thread: triangles, outward normals, and an approximate albedo per material, plus the enabled directional and point lights. `ProbeVolumeBaker` then works on that copy on a background thread. It builds a `TriangleBvh` (SAH), and each probe casts *Rays / Probe* rays:
  - a ray that escapes picks up the sky;
  - a ray that hits a back face counts towards marking the probe as inside geometry;
  - a ray that hits a front face picks up albedo � (direct light at the hit point + the previous pass's probes).
  
  Each pass adds one bounce (the DDGI approach). The result is stored per probe and colour channel as L1 spherical harmonics, already in the deferred shaders' light units (�0.1, linear colour). Probes inside geometry are replaced by the average of their valid neighbours.
- **Runtime.** `LightingSystem` uploads the probes as three `HalfVector4` `Texture3D`s. `DeferredEnvironmentMap.fx` rebuilds each pixel's world position from depth, samples the volume with trilinear filtering, and blends from the cubemap's diffuse to the probe irradiance near the volume's edges. Specular reflections still come from the cubemap/SSR.
- **Persistence.** Lighting settings are saved inside the `.obsc` scene file (an optional `Lighting` block, so older v1 files still load). The bake is saved as a binary `<scene>.probes` file next to it.

Added:

- [Engine/Renderer/Lighting/LightingSettings.cs](Engine/Renderer/Lighting/LightingSettings.cs): per-scene settings.
  - Runtime: enable, intensity, show probes.
  - Volume: fit to scene + padding or manual bounds, probe spacing, max probes per axis.
  - Quality: rays per probe, bounces, validity threshold.
  - Sky colour and intensity.
- [Engine/Renderer/Lighting/ProbeVolumeData.cs](Engine/Renderer/Lighting/ProbeVolumeData.cs): the baked grid, trilinear `EvaluateIrradiance`, and the `.probes` read/write code (versioned header).
- [Engine/Renderer/Lighting/LightingBakeInput.cs](Engine/Renderer/Lighting/LightingBakeInput.cs): scene gather. Reads positions and normals from the vertex buffers using the vertex declaration, and averages the albedo texture from a small mip level.
- [Engine/Renderer/Lighting/TriangleBvh.cs](Engine/Renderer/Lighting/TriangleBvh.cs): binned-SAH BVH with closest-hit and any-hit queries.
- [Engine/Renderer/Lighting/ProbeVolumeBaker.cs](Engine/Renderer/Lighting/ProbeVolumeBaker.cs): the multi-bounce CPU baker. Uses `Parallel.For`, can be cancelled, reports progress, and uses deterministic per-probe ray rotations.
- [Engine/Renderer/Lighting/LightingSystem.cs](Engine/Renderer/Lighting/LightingSystem.cs), [LightingBakeStatus.cs](Engine/Renderer/Lighting/LightingBakeStatus.cs): starts, cancels and finishes bakes, uploads to the GPU, publishes status, and draws the probe debug view (probes coloured by irradiance, magenta for invalid ones, plus the volume bounds).
- [Editor/Anvil/Models/LightingViewModel.cs](Editor/Anvil/Models/LightingViewModel.cs): the Lighting tab's view model. Reloads when the scene changes, sends edits to the game thread, and logs bake results to the Anvil console.

Changed:

- [Engine/Content/Shaders/Deferred/DeferredEnvironmentMap.fx](Engine/Content/Shaders/Deferred/DeferredEnvironmentMap.fx), [DeferredEnvironmentMapRenderModule.cs](Engine/Renderer/RenderModules/DeferredEnvironmentMapRenderModule.cs): probe volume parameters, `SampleProbeVolume`, and a new `SetProbeVolume(...)`.
- [Engine/Renderer/Renderer.cs](Engine/Renderer/Renderer.cs): `Draw` takes optional `lighting` / `lightingSettings` arguments, binds the probe volume before the environment pass, and draws the probe debug view when *Show probes* is on (editor mode only).
- [Engine/Logic/Scene.cs](Engine/Logic/Scene.cs): new `Lighting` (settings) and `BakedProbes` fields. [MainSceneLogic.cs](Engine/Logic/MainSceneLogic.cs) owns a `LightingSystem`. [ScreenManager.cs](Engine/Logic/ScreenManager.cs) updates and disposes it and passes it to the renderer.
- [Engine/Logic/SceneSerialization.cs](Engine/Logic/SceneSerialization.cs): `LightingRecord` (settings + probe file name). Saves and loads the `.probes` file next to the scene; a missing or unreadable file is logged and ignored.
- [Engine/Editor/IEditorBridge.cs](Engine/Editor/IEditorBridge.cs), [EditorBridge.cs](Engine/Editor/EditorBridge.cs): `GetLightingSettings`, `EnqueueMutateLighting`, `EnqueueBakeLighting`, `CancelLightingBake`, `EnqueueClearBakedLighting`, `GetBakedLightingSummary`, `LightingStatus`, `LightingStatusChanged`.
- [Engine/Renderer/Helper/HelperGeometry/OctahedronHelperManager.cs](Engine/Renderer/Helper/HelperGeometry/OctahedronHelperManager.cs), [HelperGeometryManager.cs](Engine/Renderer/Helper/HelperGeometry/HelperGeometryManager.cs): octahedron helpers accept an optional radius. Existing callers still use 0.005.
- [Editor/Anvil/Views/MainWindow.axaml](Editor/Anvil/Views/MainWindow.axaml), [MainWindowViewModel.cs](Editor/Anvil/ViewModels/MainWindowViewModel.cs): a third Inspector chip, **Lighting**, and Window > Lighting. The panel has Bake (Bake/Cancel/Clear, progress bar, last-bake summary), Probe Volume, Volume (manual min/max when *Fit to scene* is off), Quality and Sky sections.

Known limits / next steps:

- Albedo is one average per material (no per-texel UV lookup) and emissive surfaces don't emit light.
- Rays that escape the scene pick up a flat sky colour, not the sky cubemap.
- Thin walls can leak light: there is no per-probe depth/visibility test like DDGI's Chebyshev test.
- Probe irradiance is only applied while `g_environmentmapping` is on, because it shares the environment pass.
- Mesh `IsEnabled` is ignored when gathering geometry, matching the renderer (editor-spawned entities leave it false). Lights still respect it.
- Probes don't move with objects; rebake after editing the scene.

## Added: window size, resizing, fullscreen, VSync and FPS cap in Game Settings; System folder hidden

The Game Settings dialog now also controls how the standalone game window is sized and paced. These settings are only applied when the engine runs standalone. The viewport embedded in Anvil is unaffected.

Added:

- [Engine/Recources/GameInfo.cs](Engine/Recources/GameInfo.cs): new `WindowWidth`/`WindowHeight` (default 1280x720), `AllowResizing` (default on), `Fullscreen`, `VSync` and `FpsCap` (0 = unlimited) fields, plus `ApplyToGameSettings()`, which pushes them into `GameSettings.g_screenwidth/height`, `g_vsync` and `g_fixedfps`.
- [Editor/Anvil/Views/GameSettingsWindow.axaml](Editor/Anvil/Views/GameSettingsWindow.axaml), [Editor/Anvil/ViewModels/GameSettingsViewModel.cs](Editor/Anvil/ViewModels/GameSettingsViewModel.cs): **Window** section (Width, Height, "Allow the player to resize the window", "Fullscreen (borderless, desktop resolution)") and **Frame Rate** section (VSync, FPS Cap). Width/Height and resizing are greyed out while Fullscreen is on.

Changed:

- [Engine/Engine.cs](Engine/Engine.cs): `Initialize()` now calls a new `ApplyGameInfo()` only when `IsHostedByEditor` is false. It applies the title and icon, sets `Window.AllowUserResizing`, switches to borderless fullscreen at the desktop resolution when requested, and resizes the back buffer before the render targets are created.
- [Engine/Engine.cs](Engine/Engine.cs): `SetFPSLimit()` now calls `ApplyChanges()` in the fixed-FPS branch. Before, VSync stayed on, so an FPS cap was silently limited to the monitor refresh rate.
- `GameInfo.json` moved from `Engine/Content/` to `Engine/Content/System/GameInfo.json` ([Engine.csproj](Engine/Engine.csproj) copy rule updated).
- [Editor/Anvil/ViewModels/MainWindowViewModel.cs](Editor/Anvil/ViewModels/MainWindowViewModel.cs): the top-level `System` folder is always hidden in the Assets panel. It holds engine-managed files: editor gizmo meshes/icons, `GameInfo.json` and `GameIcon.ico`.

## Added: Game Settings (window name + icon)

A new **Game Settings** entry in Anvil's title-bar menu opens a dialog where you set the standalone game's window name and upload a custom icon image.

Added:

- [Engine/Recources/GameInfo.cs](Engine/Recources/GameInfo.cs): reads and writes `Engine/Content/System/GameInfo.json` (`WindowTitle`, `IconPath`). Dev runs read the source `Engine/Content` copy directly, and shipped builds read the copy next to the executable. `ApplyToWindow` sets the MonoGame window title and sets the icon through the WinForms `Form.Icon`.
- [Editor/Anvil/Views/GameSettingsWindow.axaml](Editor/Anvil/Views/GameSettingsWindow.axaml) / [.axaml.cs](Editor/Anvil/Views/GameSettingsWindow.axaml.cs), [Editor/Anvil/ViewModels/GameSettingsViewModel.cs](Editor/Anvil/ViewModels/GameSettingsViewModel.cs): a modal dialog with a Window Name field, an icon preview, **Upload Image...** (png/jpg/bmp/ico/gif/webp) and **Reset**. Nothing is written until you press Save.
- [Editor/Anvil/Services/IconWriter.cs](Editor/Anvil/Services/IconWriter.cs): converts the chosen image into a multi-size `.ico` (256/64/48/32/16, PNG-compressed entries). Non-square images are fitted into a transparent square, not stretched. The icon is written to `Engine/Content/System/GameIcon.ico`.

Changed:

- [Engine/Engine.cs](Engine/Engine.cs): `Initialize()` loads `GameInfo` and applies it, replacing the hard-coded `"Engine"` title.
- [Engine/Engine.csproj](Engine/Engine.csproj): `Content/GameInfo.json` and `Content/System/GameIcon.ico` are copied to the output. When `GameIcon.ico` exists it also becomes the executable's `ApplicationIcon` on the next build.
- [Editor/Anvil/Views/MainWindow.axaml](Editor/Anvil/Views/MainWindow.axaml), [Editor/Anvil/ViewModels/MainWindowViewModel.cs](Editor/Anvil/ViewModels/MainWindowViewModel.cs): new top-level `Game Settings` menu item (`OpenGameSettingsCommand`). The title bar's project name now shows the game's window name. Saving logs to the Anvil console.

## Fix: volumetric fog hid the scene; fog settings in the inspector

With the default sun (intensity 100) the froxel fog covered the whole editor viewport, and objects only showed through at extreme light intensities such as 10000. The deferred light shaders scale their output by `0.1`, but the fog used the light's full `colour � intensity`, so lit fog was far brighter than the lit surfaces behind it.

Changed:

- [Engine/Content/Shaders/Deferred/Froxel.fx](Engine/Content/Shaders/Deferred/Froxel.fx): light scattered into the fog by directional and point lights is now scaled by the same `0.1` (`LIGHT_OUTPUT_SCALE`) as surface lighting. Fog keeps its density, but no longer outshines the objects inside it.
- [Engine/Recources/GameSettings.cs](Engine/Recources/GameSettings.cs): new `g_FroxelAnisotropy` (Henyey-Greenstein `G`, default 0.45, clamped to �0.95). It used to be fixed in the shader.
- [Engine/Renderer/RenderModules/DeferredLighting/FroxelRenderModule.cs](Engine/Renderer/RenderModules/DeferredLighting/FroxelRenderModule.cs): passes `g_FroxelAnisotropy` to the shader's `G` parameter each frame.

Added:

- A **Volumetric Fog** section in the Anvil inspector's Post FX tab ([MainWindow.axaml](Editor/Anvil/Views/MainWindow.axaml), [PostProcessingViewModel.cs](Editor/Anvil/Models/PostProcessingViewModel.cs)). It has an Enable Fog toggle, which sets both `g_FroxelsEnabled` and `g_FroxelFogEnabled` so turning fog off also skips the froxel passes. It also has Density, Absorption, Sun Scatter, Point Scatter, Anisotropy, Start/Full Distance, Sky Fog and History. The fields are greyed out while fog is off. Changes are applied on the game thread, like the other Post FX settings.

## Fix: ERROR mesh spawned white

When the ERROR mesh was dropped into the scene it showed up plain white. It didn't use its own textures, and it didn't fall back to `error.png` either. The cause: `EnqueueAddBasicEntity` gave it a `null` material so it would use its embedded FBX materials, but `ERRORText.fbx` doesn't reference any textures. Its `ERRORText_typeBlinn_*.jpg` maps were also missing from the content build.

Changed:

- [Engine/Content/Content.mgcb](Engine/Content/Content.mgcb): added the `ERRORText_typeBlinn_` BaseColor, Normal, Roughness and Metallic textures.
- [Engine/Recources/Assets.cs](Engine/Recources/Assets.cs): new `ErrorModelMaterial`, built from those four maps. If any of them fails to load, it falls back to `ErrorMaterial` (`error.png`). Removed the `BindEmbeddedTextures(ErrorModel.Model)` call, since the FBX has nothing to bind. `ErrorModelMaterial` is disposed in `Dispose()`.
- [Engine/Editor/EditorBridge.cs](Engine/Editor/EditorBridge.cs): `EnqueueAddBasicEntity` gives the ERROR mesh a clone of `ErrorModelMaterial` (or `ErrorMaterial`) instead of `null`. This also applies to imports that failed and were registered with the error mesh.
- [Engine/Recources/MaterialEffect.cs](Engine/Recources/MaterialEffect.cs): `Clone()` only called the `Effect` copy constructor, so every clone lost its texture maps, colour, roughness, metallic and type, and rendered as the default gray. This was the main reason the ERROR mesh (and imported models using `error.png` or textures bound by convention) still showed white. `Clone()` now copies all the material state.

## Content: `Art` → `GameObjects`; Anvil Assets panel mirrors `Engine/Content`

The `Engine/Content/Art` folder was renamed to `Engine/Content/GameObjects`. Every path that pointed at it now uses the new name, and the Anvil Assets panel shows the real Content folder instead of fixed virtual folders.

Changed:

- [Engine/Content/Content.mgcb](Engine/Content/Content.mgcb): all `Art/...` build entries now point to `GameObjects/...`.
- [Engine/Recources/Assets.cs](Engine/Recources/Assets.cs), [Engine/Recources/AssetImporter.cs](Engine/Recources/AssetImporter.cs), [Engine/Renderer/RenderModules/TexFilter.cs](Engine/Renderer/RenderModules/TexFilter.cs): content load paths changed from `Art/...` to `GameObjects/...`. Runtime-imported models now go to `GameObjects/Models/{key}/` and standalone textures to `GameObjects/Textures/`. `AssetImporter.LocateEngineContentRoot()` is now `internal` so the bridge can use it.
- [Engine/Recources/ModelDefinition.cs](Engine/Recources/ModelDefinition.cs): new `AssetPath` field that stores the content path the model was loaded from.
- [Engine/Editor/IEditorBridge.cs](Engine/Editor/IEditorBridge.cs), [Engine/Editor/EditorBridge.cs](Engine/Editor/EditorBridge.cs): added `ContentSourceRoot` (absolute path of `Engine/Content`) and `GetModelAssetPath(key)`. Both are safe to call from the UI thread. The key→path map is rebuilt on the game thread and swapped in whole.
- [Editor/Anvil/ViewModels/MainWindowViewModel.cs](Editor/Anvil/ViewModels/MainWindowViewModel.cs): the Assets tree is now built from the files and folders in `Engine/Content`. The top-level `bin`, `obj` and `Graphical User Interface` folders are hidden. A mesh file that a registered model was loaded from (for example `GameObjects/Test/cube.fbx` → `Cube`) can still be double-clicked or dragged into the Hierarchy. Anything under `GameObjects/Models/{key}/` still accepts texture drops and Delete for that imported model. A debounced `FileSystemWatcher` rebuilds the tree when Content changes on disk (changes under `bin`/`obj` are ignored), and expanded folders stay expanded after a rebuild.
- [Editor/Anvil/Models/AssetNode.cs](Editor/Anvil/Models/AssetNode.cs): added `RelativePath`, `ModelKey` and `OwnerModelKey`, plus the asset kinds `Shader`, `Font`, `Video` and `File`.
- [Editor/Anvil/Views/MainWindow.axaml](Editor/Anvil/Views/MainWindow.axaml), [MainWindow.axaml.cs](Editor/Anvil/Views/MainWindow.axaml.cs): icons for the new kinds. Tree items now bind `IsExpanded` two-way. Drag and double-click now read `AssetNode.ModelKey` instead of parsing `"model:"` ids.
- [Docs/markdown/Importing Structure.md](Docs/markdown/Importing%20Structure.md): paths updated to `GameObjects`.

Removed:

- The virtual Meshes / Textures / Scripts / Audio / Materials folders in the Assets panel (`BuildAssets`, `RefreshMeshAssetsFolder`).

Added:

- Double-clicking a text asset in the Assets panel opens it in an external editor. This covers `.fx`, `.fxh`, `.hlsl`, `.xml`, `.css`, `.cs`, `.spritefont`, `.mgcb`, `.json`, `.txt` and `.md`. The new [Editor/Anvil/Services/ExternalTextEditor.cs](Editor/Anvil/Services/ExternalTextEditor.cs) looks for VS Code's `Code.exe` in the per-user and machine install folders and next to the `code` shim on PATH. If it can't find VS Code, it opens the file in Notepad. If neither can start, an error goes to the Anvil console. The file opened is the source copy in `Engine/Content`, so shader hot reload picks up your edits. `MainWindowViewModel` gained `OpenInTextEditor`, `IsTextAsset` and a small `AddConsoleEntry` helper.
- The Assets search box now filters the tree. It matches file and folder names, ignoring case. A folder whose name matches is shown with everything inside it. A folder that only contains matches is shown expanded, with just those matches, and your own expanded/collapsed folders are left as they were. Clearing the box brings back the full tree.
- The Assets panel accepts any file or folder dragged in from Explorer (`MainWindowViewModel.CopyFilesIntoContent`). Dropped items are copied into the folder you drop onto. If you drop onto a file, they go into that file's folder; if you drop onto empty space, they go into the Content root. Folders are copied with everything inside them. If a name is already taken, the copy gets a `_2`, `_3`, … suffix. Copying runs off the UI thread and the file watcher refreshes the tree. Copy errors go to the Anvil console. `.fbx`/`.obj` files still go through the model importer, and images dropped on an imported model's folder still bind to that model. Plain copies are **not** added to `Content.mgcb`.

- New [Engine/Recources/ContentManifest.cs](Engine/Recources/ContentManifest.cs) keeps `Content.mgcb` in step with the Content folder:
  - `Register` adds build entries for pipeline assets: models (`.fbx` → FbxImporter; `.obj`/`.dae`/`.gltf`/`.glb` → OpenAssetImporter; `.x` → XImporter), textures (`.png`/`.jpg`/`.jpeg`/`.tga`/`.bmp`/`.dds`), effects (`.fx`) and sprite fonts (`.spritefont`). It uses the same settings as the existing entries and skips paths that are already listed. Files the engine reads directly are not registered: FMOD audio, video, Vista XML/CSS, `.bbox`/`.sdft` and `.fxh`.
  - `Unregister` removes a file's entry, or every entry under a folder.
  - `Rename` repoints entries to the new path and keeps their importer and processor settings.
  - Every edit holds the same named mutex as `AssetImporter`, whose `MgcbEditMutex` now points at it, and keeps the file's line endings. Registering and then unregistering leaves the file byte-identical (tested on a copy of the manifest).
- Anvil registers dropped files automatically. Pipeline assets copied into Content, including everything inside dropped folders, get a `Content.mgcb` entry, and the Anvil console lists what was added.
- Anvil removes manifest entries automatically. When the file watcher sees a Content file or folder deleted, from Explorer or from the editor, its entries are removed. When one is renamed or moved, its entries follow it. Paths are checked again after the debounce, so editors that save by delete-then-rename, and git checkouts, don't strip entries for files that come straight back.
- Assets panel **Delete** (context menu or the Delete key) now works on any file or folder. It moves the item to the Recycle Bin and removes its manifest entries, after a confirmation that warns if the engine loads the file as a model. Deleting an imported model's mesh or its `GameObjects/Models/{key}` folder still removes the whole model through the engine. Files inside that folder are now deleted on their own instead of taking the whole model with them (`MainWindowViewModel.ModelKeyToDeleteFor` / `DeleteAssetFromDisk`).

Hidden in the Assets panel:

- `Content.mgcb`, `Content.mgcb.org` (Content root) and every `*.mgcontent` build-state file. The file watcher ignores `*.mgcontent` changes as well.

## Engine: fix startup crash / white Anvil viewport from missing built-in models

Fixed the standalone engine silently exiting on launch and the Anvil viewport staying white. Both came from the same `ContentLoadException` in `Assets.Load`: the engine hard-loaded built-in models whose source files are not in the repo, so `Initialize` threw. Standalone, that killed the process. In Anvil, `MonoGameHost` caught the exception inside `RunOneFrame()`, logged it to `anvil-bridge.log`, and retried every frame, so nothing was ever drawn.

Root cause: `daft_helmets.obj`, `skull.obj` and `Sponza/Sponza.obj` were never committed, because `.gitignore`'s `*.[Oo]bj` rule (meant for compiled object files) also matches Wavefront `.obj` models. A fresh clone therefore can't build them. The Sponza folder, `Art/Human` and their `Content.mgcb` entries had also been removed from the working copy. None of these models were placed in the startup scene.

Removed:

- [Engine/Recources/Assets.cs](Engine/Recources/Assets.cs) — the `HelmetModel`/`SkullModel` fields, loads and `ProcessHelmets()`; the `SponzaModel` field, its ~35 Sponza texture loads, `_sponzaTextures`, the `sponza_*` texture fields (and their `Dispose` calls) and `ProcessSponza()`; the `HumanModel` field and load. As a result, `SponzaModel` and `HumanModel` no longer appear as built-in model keys in the editor.

## Editor: fix dead engine keyboard input after maximize / fullscreen

Fixed keyboard input to the embedded engine going dead after the Anvil window was maximized/fullscreened/restored — the mouse (camera orbit/pan/zoom) kept working, but WASD and other forwarded keys did nothing until the user clicked an Avalonia control (e.g. a hierarchy item), which "returned" input. This surfaced alongside the resize fix: once the viewport actually fills the window on fullscreen, the camera is usable and the dead keys became noticeable.

Root cause: while hosted in Anvil the engine HWND never holds Win32 keyboard focus, so MonoGame's native keyboard state is empty and the **only** keyboard path is Avalonia → `MonoGameHost.OnTopLevelKeyDown` → `EditorBridge.SetHostKeyState` → `Input.IsKeyDown`. Avalonia raises `KeyDown`/`KeyUp` only when some element holds focus, but a maximize/fullscreen/restore transition clears the window's focused element while leaving the window active — so forwarding went silent. The mouse was unaffected because it flows through a separate, focus-independent Win32 viewport-gate path. Clicking a hierarchy item re-established a focused element, restoring forwarding.

Key detail: the focus must be restored to a **plain managed control**, not to the `MonoGameHost` itself — focusing a `NativeControlHost` hands OS focus to the embedded engine child window, where MonoGame's keyboard reads empty (hosted) *and* Avalonia stops raising KeyDown, so forwarding would stay dead. A managed control keeps OS focus with Avalonia, which is the only state in which TopLevel KeyDown forwarding works (and is exactly what clicking a hierarchy item does).

Changed:

- [Editor/Anvil/Views/MainWindow.axaml](Editor/Anvil/Views/MainWindow.axaml) — added an invisible, focusable `Border` (`ViewportKeyboardSink`, `IsHitTestVisible=False`) in the viewport grid to serve as the managed focus target.
- [Editor/Anvil/Controls/MonoGameHost.cs](Editor/Anvil/Controls/MonoGameHost.cs) — added focus restoration. `OnAttachedToVisualTree` subscribes to the parent window's `PropertyChanged`/`Activated`; on a `WindowState` change (and on activation) it re-asserts focus across the resize-settle window (`RestoreEditorKeyboardFocus` runs each settle tick), since Avalonia clears the focused element slightly after raising the change. `RestoreEditorKeyboardFocus` focuses the managed sink only when nothing meaningful is focused (focus is `null`, or is the host itself meaning OS focus leaked to the engine child) — so it never steals focus from an inspector field mid-edit. The window subscriptions are removed in `OnDetachedFromVisualTree`.
- [Engine/Editor/EditorBridge.cs](Engine/Editor/EditorBridge.cs) — added `ClearHostKeys()`, which the host calls on a window-state transition to release any forwarded key whose `KeyUp` was swallowed by the transition (otherwise it stays latched "down" and drifts the editor camera).

## Editor: fix empty ColorPicker flyout in the inspector

Fixed the material **Color** picker in the inspector opening as a small empty flyout panel with no spectrum/sliders to pick a color.

Root cause: Avalonia's `ColorPicker`/`ColorView` ship their control templates in a **separate** theme dictionary that `<FluentTheme />` does not merge. [App.axaml](Editor/Anvil/App.axaml) declared only `<FluentTheme />`, so the `ColorPicker` had no applied template and rendered as an empty container.

Changed:

- [Editor/Anvil/App.axaml](Editor/Anvil/App.axaml) — added `<StyleInclude Source="avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml" />` to `Application.Styles`, after `<FluentTheme />` so the base `Theme*` brushes the ColorPicker theme references via `DynamicResource` are already defined. The picker (bound to `SelectedObject.Material.Color`) now renders its full spectrum/sliders/palette.

## Editor: fix engine viewport not resizing on maximize / fullscreen

Fixed the embedded engine viewport staying at its previous (smaller) size — leaving white borders — when the Anvil window was maximized, restored, or taken fullscreen. Incremental drag-resizes worked, but a single discrete size jump did not.

Root cause: Avalonia's `NativeControlHost` applies the container HWND's new geometry **after** [`MonoGameHost.ArrangeOverride`](Editor/Anvil/Controls/MonoGameHost.cs) returns. `ResizeEngineToContainer()` reads the container's client rect synchronously inside that arrange pass, so on a discrete jump (maximize/restore/fullscreen) it saw the stale pre-jump size and sized the engine HWND to that. A live drag emits a continuous stream of layout passes that masks the one-pass lag; a single maximize has no follow-up pass to correct it, so the viewport stayed shrunk until the next manual resize. This is the runtime analogue of the boot-time deferred-resize the existing boot watchdog already handles.

Changed:

- [Editor/Anvil/Controls/MonoGameHost.cs](Editor/Anvil/Controls/MonoGameHost.cs) — generalized the boot-watchdog pattern to runtime. `ArrangeOverride` now calls a new `NudgeResizeSettle()` after its synchronous `ResizeEngineToContainer()`, starting/refreshing a short-lived `DispatcherTimer` (`_resizeSettleTimer`, ~30 ms × 8 ticks ≈ 240 ms) that re-asserts the container size for a brief settle window — catching the container's final size once Avalonia (and Win32) have applied it. `ResizeEngineToContainer()` already no-ops once the engine matches the container, so the timer settles to cheap no-ops and self-stops; its tick budget resets on every layout change so a live drag keeps it alive and it converges ~240 ms after the last change. The timer is stopped in `DestroyNativeControlCore` alongside the boot watchdog.

## Docs: input architecture guide

Added [Docs/Input Architecture.md](Docs/Input%20Architecture.md) — documents how keyboard/mouse input flows through the engine in both the standalone `Engine.exe` and the Anvil-hosted editor, and gives step-by-step recipes for adding new input.

Added:

- [Docs/Input Architecture.md](Docs/Input%20Architecture.md) — covers the single polling seam ([`Engine.Logic.Input`](Engine/Logic/Input.cs)) and its per-frame `Input.Update` call site; the two runtime contexts (standalone window focus vs. Anvil HWND reparenting); keyboard forwarding (Avalonia `KeyDown`/`KeyUp` → `MonoGameHost.MapAvaloniaKey` → `EditorBridge.SetHostKeyState` → `Input.IsKeyDown`); the critical nuance that only `IsKeyDown` merges host-forwarded keys while `WasKeyPressed`/`GetKeyPressed` are native-state-only (so one-shot shortcuts don't fire inside Anvil); the Win32 mouse viewport-ownership gate; camera-input special-casing; a consumer map of where input is read; and six "how to add a new input" recipes plus a rules/gotchas and quick-reference section.

This is a documentation-only change — no engine, editor, or build behavior was modified.

## Migrate physics from BEPUphysics v1 to BEPUphysics v2 (BepuPhysics)

Replaced the engine's long-dormant, vendored **BEPUphysics v1** DLLs (object-oriented `Space`/`Entity`/`StaticMesh`, 2020-era) with the modern **BEPUphysics v2** NuGet package (handle-based `Simulation` + `BufferPool` + callback structs + `System.Numerics` math). v1 was never actually exercised (physics off by default, no body or collider ever created), so this is a clean plumbing swap rather than a behavior change — physics remains **off by default** (`GameSettings.p_physics == false`). All BEPU v2 specifics are confined behind one new owner class so the rest of the engine never touches a raw physics type. Verified end-to-end by dropping a dynamic box onto a static triangle-mesh ground: it fell along −Z under gravity (z 25.0 → 7.0) and came to rest, with no exceptions.

Added:

- [Engine/Physics/PhysicsSystem.cs](Engine/Physics/PhysicsSystem.cs) — the single seam to BEPUphysics v2. Owns the `Simulation`, the `BufferPool` and the two required callback structs (`PoseIntegratorCallbacks` — applies Z-up gravity `(0,0,-9.81)` per substep, the v2 replacement for v1's `ForceUpdater.Gravity`; `NarrowPhaseCallbacks` — minimal contact material). Exposes everything in engine (XNA) math types: `Step`, `CreateMeshShape`/`CreateBoxShape`, `AddStatic`/`AddStaticMesh`, `AddDynamicBox`, `GetBodyMatrix` (per-frame pose read-back), `SetBodyPosition`, `RemoveStatic`/`RemoveDynamic` (return mesh buffers to the pool), and `Dispose`. `Step` skips non-positive timesteps — v2 throws on `dt <= 0` where v1's `Space.Update` tolerated MonoGame's first 0 ms frame.

Changed:

- [Engine/Engine.csproj](Engine/Engine.csproj) — removed the two `<Reference HintPath>` entries to the vendored `Content\BEPUphysics.dll`/`BEPUutilities.dll`; added `<PackageReference Include="BepuPhysics" Version="2.4.0" />` (pulls `BepuUtilities` transitively), matching the repo's NuGet-for-everything convention.
- [Engine/Engine.cs](Engine/Engine.cs) — `Space _physicsSpace` → `PhysicsSystem _physics`; ctor builds `new PhysicsSystem(new Vector3(0,0,-9.81f))`; the per-frame `space.Update(dt)` → `_physics.Step(dt)`; added `_physics.Dispose()` to `UnloadContent`.
- [Engine/Logic/ScreenManager.cs](Engine/Logic/ScreenManager.cs) and [Engine/Logic/MainSceneLogic.cs](Engine/Logic/MainSceneLogic.cs) — threaded `PhysicsSystem` through `Initialize` in place of `Space`. `AddStaticPhysics` now builds a v2 triangle-mesh collider + `StaticHandle` via `_physics.AddStaticMesh(...)`; `OnSceneChanged` detaches via `_physics.RemoveStatic(...)`. Dropped the unused v1 `Entity PhysicsEntity` parameter from the `AddEntity` overloads.
- [Engine/Entities/BasicEntity.cs](Engine/Entities/BasicEntity.cs) — physics fields changed from v1 objects (`Entity`/`StaticMesh`) to v2 handle structs (`BodyHandle?`/`StaticHandle?`) plus a `PhysicsSystem` reference. `RegisterPhysics`, `CheckPhysics` and `ApplyTransformation` now read the body pose via `_physics.GetBodyMatrix(...)` and write editor drags via `_physics.SetBodyPosition(...)`; the dead static-`AffineTransform` sync branch was removed.
- [Engine/Recources/Helper/MathConverter.cs](Engine/Recources/Helper/MathConverter.cs) — replaced the whole XNA↔`BEPUutilities` converter set with a small XNA↔`System.Numerics` one (`ToNumerics`/`ToXna` for `Vector3` and `Quaternion`), since v2 speaks `System.Numerics` directly.
- [Engine/Recources/Helper/ModelDataExtractor.cs](Engine/Recources/Helper/ModelDataExtractor.cs) — removed the `BEPUutilities.Vector3[]` overload; the XNA overload feeds `PhysicsSystem.CreateMeshShape` unchanged.

Removed:

- The vendored `Engine/Content/BEPUphysics.dll` / `BEPUutilities.dll` references, `Extensions.CopyFromBepuMatrix` (replaced by `PhysicsSystem.GetBodyMatrix`), and a stale unused `using BEPUphysics.Paths;` in [Engine/Renderer/Helper/HelperGeometry/LineHelper.cs](Engine/Renderer/Helper/HelperGeometry/LineHelper.cs).

Notes:

- BEPU v2 is up-axis-agnostic; the engine's Z-up convention is preserved by applying gravity down −Z in the pose-integrator callback. Threading is single-threaded for now (`Timestep` is given a null `IThreadDispatcher`); a real dispatcher can be slotted into `PhysicsSystem` later without touching callers. The `AddDynamicBox`/`CreateBoxShape` helpers are left in place as ready-to-use primitives for future gameplay physics.

## Editor: skip the intro video when hosted by Anvil

Made the Anvil editor an exception for the standalone intro video. When the engine runs embedded in the editor it now boots straight into the live scene instead of playing (and waiting on) the LibVLC intro, while standalone `Engine.exe` still plays the intro as before.

Changed:

- [Engine/Logic/ScreenManager.cs](Engine/Logic/ScreenManager.cs) — gated the intro on `_bridge.IsHostedByEditor`. `Load` skips `VideoIntroLogic.Load` (no LibVLC instance, no mp4 decode, no 1080p frame buffer) and `Initialize` skips `VideoIntroLogic.Initialize` and starts `_currentState` at `MainGame` instead of `VideoIntro`. `VideoIntroLogic` is null-safe throughout, so leaving it unloaded keeps its Update/Draw/Unload paths as no-ops.

Notes:

- The host flag is valid at both `Load` and `Initialize` time: `MonoGameHost` calls `SetHostedByEditor(true)` before the first `RunOneFrame()` that triggers MonoGame's `Initialize`. Standalone never sets it, so the intro path is unaffected.

## Build: copy FMOD DLLs from thirdparty/ and intro.mp4 into bin

Updated the Engine build to copy the FMOD native libraries from their new `thirdparty/fmod/` home and to deploy the intro video as a loose file, so a fresh checkout runs with audio and the intro without manual file copying.

Changed:

- [Engine/Engine.csproj](Engine/Engine.csproj) — repointed the `fmod.dll`/`fmodL.dll` copy items from the project root to `thirdparty\fmod\`, adding a `<Link>` so they still flatten to the output root (next to the executable, where FMOD loads them) instead of nesting under a `thirdparty/` subfolder in bin. Added a new item that copies `Content\Video\intro.mp4` to the output as `Content\intro.mp4` (flattened via `<Link>`), matching the loose-file path `VideoIntroLogic` reads at runtime.

Notes:

- Verified with `dotnet build`: `fmod.dll`/`fmodL.dll` land at the bin root and `intro.mp4` lands at `bin/.../Content/intro.mp4`, with no stray `thirdparty/` folder copied into the output.

## Docs website: dark/light theme toggle + PNG logo

Replaced the docs site's non-functional account button with a working dark/light theme switcher, reworked the two stale color palettes into proper Dark and Light themes, and swapped the placeholder "s&" logo box for the project's crystal logo as a PNG.

Added:

- [Docs/website/public/logo.png](Docs/website/public/logo.png) — the Obsidian crystal logo, generated from [Docs/Icon.png](Docs/Icon.png) with its opaque black background made transparent (alpha derived from luminance, RGB forced white) so the mark floats on the header and can be recolored per theme. Also used as the favicon (the previous `/favicon.svg` reference was broken).

Changed:

- [Docs/website/src/styles/theme.css](Docs/website/src/styles/theme.css) — replaced the old "ocean"/"emerald" palettes with semantic **Dark** (`:root` default + `[data-theme='dark']`) and **Light** (`[data-theme='light']`) themes. Added a `.brand-logo` rule that flips the white crystal to dark ink in light mode so it stays legible.
- [Docs/website/src/devdocs.tsx](Docs/website/src/devdocs.tsx) — added `theme` state (initialized from the `data-theme` set pre-paint), a `useEffect` that reflects it onto `<html>` and persists to `localStorage`, and a toggle handler. The account button is now a Sun/Moon theme switcher; the logo `<div>` is now an `<img src="/logo.png" class="brand-logo">`.
- [Docs/website/index.html](Docs/website/index.html) — added a pre-paint inline script that picks the theme (saved choice → OS `prefers-color-scheme` → dark fallback) to avoid a flash on load, and pointed the favicon at `/logo.png`.

Notes:

- Default theme follows the OS preference and falls back to dark; the user's choice is remembered across visits. Verified with `tsc -b` (typecheck clean) and `vite build` (logo copied into `dist/`, favicon reference updated).

## Add FMOD audio engine (FmodForFoxes)

Introduced game audio to the engine, which previously had none (only the LibVLC intro video carried sound). Built on FMOD via the FmodForFoxes wrapper for best-in-class 3D spatial audio. Supports 2D one-shot/looping SFX, 3D positional audio (listener follows the active camera, emitters follow world/entity positions with attenuation + Doppler-ready velocity), a master volume, and streamed music. Wired into the engine following the existing subsystem (Load/Initialize/Update/Dispose) convention, with a static `Audio` facade mirroring the `Globals` pattern.

Added:

- [Engine/Recources/AudioManager.cs](Engine/Recources/AudioManager.cs) — `AudioManager` subsystem (FMOD init/update/dispose, 2D `PlaySound`, 3D `PlaySound3D` with fixed or live-tracked positions, streamed `PlayMusic`, `MasterVolume`, `StopAll`) plus the static `Audio` facade. Initializes inside a try/catch so a missing native DLL degrades to a silent no-op instead of crashing the engine. Caches 2D and 3D sounds separately to avoid mode bleed; reaps finished channels each frame. Includes a one-line `ToFmod` coordinate hook (engine is Z-up; flip if 3D panning is mirrored).
- [Engine/Scripting/AudioTestScript.cs](Engine/Scripting/AudioTestScript.cs) — `IScript` that turns its owning entity into a looping 3D emitter in Play mode (3D verification).
- [Engine/Content/Audio/](Engine/Content/Audio/) — generated sample assets: `blip.wav` (mono one-shot), `loop3d.wav` (mono seamless loop), `music.wav` (streamed track).
- [Docs/Audio_Architecture.md](Docs/markdown/Audio_Architecture.md) — architecture doc: the FMOD/FmodForFoxes dependency stack, component map, engine lifecycle wiring, public API, load/playback paths (incl. the `TryPlay` workaround), 3D listener/emitter model and coordinate mapping, the exact native-DLL version requirement, graceful degradation, and how to extend the system.

Changed:

- [Engine/Engine.csproj](Engine/Engine.csproj) — added `FmodForFoxes` + `FmodForFoxes.Desktop` 3.2.0 package references; copy `fmod.dll`/`fmodL.dll` (supplied locally) and `Content/Audio/**` to the output directory.
- [Engine/Logic/ScreenManager.cs](Engine/Logic/ScreenManager.cs) — instantiate `AudioManager` in `Load`, init in `Initialize`, pump `SystemUpdate()` first every frame (intro included) and `UpdateListener(Camera)` after scene update, dispose in `Unload`.
- [Engine/Logic/MainSceneLogic.cs](Engine/Logic/MainSceneLogic.cs) — temporary test hooks: **X** plays a 2D blip, **M** toggles streamed music (remove/gate after verification).

Notes:

- FMOD's native libraries are not redistributed by the NuGet package. To hear audio, download the FMOD Engine (Windows) from fmod.com and place `fmod.dll` + `fmodL.dll` (x64) in `Engine/`; the build copies them next to the executable. Verified the engine boots, runs, and degrades gracefully when they are absent (logs "Audio: FMOD init failed" and continues). The FmodForFoxes managed assembly (net8.0) loads cleanly under net10.0-windows.
- **The native DLL must be exactly FMOD 2.02.37** (`0x00020225` — FmodForFoxes 3.2.0's bundled bindings; FMOD's `init` rejects any other patch with a header mismatch). Init logs the required version and a MATCH/MISMATCH verdict against the loaded DLL. Playback goes through a raw-FMOD helper (`TryPlay`) that wraps the result with the safe single-arg `Channel` ctor, deliberately avoiding FmodForFoxes' 2-arg `Channel(Sound, FMOD.Channel)` ctor — that ctor reads its computed `Sound` property during construction and throws a `NullReferenceException` whenever `playSound` returns a bad channel (e.g. a 2.03.x DLL mismatch). On a bad result we now log the FMOD error code instead of crashing. The detected native version is logged at init for diagnosis.

## Add "Exporting Shaders to Unity URP" guide

Documented how to port a shader out of this MonoGame/HLSL engine into Unity's Universal Render Pipeline, using the froxel volumetric fog as the worked (hardest) example.

Added:

- [Docs/Exporting Shaders to Unity URP.md](Docs/Exporting%20Shaders%20to%20Unity%20URP.md) — guide covering: the three froxel stages to port (inject → accumulate → compose), two porting strategies (compute + `RWTexture3D` recommended, or a faithful 2D-atlas blit port), a MonoGame-FX→URP-HLSL translation reference (sampler macros, matrix `mul` order, depth linearization, coordinate/clip-space flips, URP light/shadow APIs), a uniform→Unity mapping table seeded with current `GameSettings` defaults, a `ScriptableRendererFeature` hook-up note (RenderGraph vs. legacy), a port-blocking gotchas checklist, a validation sequence, and a section generalizing the playbook to other shaders. Sourced from `Froxel.fx`, `DeferredCompose.fx`, `FroxelRenderModule.cs`, and `GameSettings.cs`.

No code changes.

## Add Anvil editor architecture docs

Documented how the Anvil editor is structured and how it interacts with the engine, in a form meant to be extended as the editor grows.

Added:

- [Docs/Editor_Architecture.excalidraw](Docs/excalidraw/Editor_Architecture.excalidraw) — diagram of the editor architecture: the Avalonia UI thread, the MonoGame STA game thread, and the `EditorBridge` seam between them, with the mutation path (UI → engine, queued) and snapshot path (engine → UI, reconciled) drawn as labelled arrows. Colour-coded by thread/role with a legend.
- [Docs/Editor_Architecture.md](Docs/markdown/Editor_Architecture.md) — companion write-up: component map (Anvil + engine sides), the exact `IEditorBridge` contract (snapshot structs, mutation methods, events), startup/HWND embedding, data-flow diagrams, the threading model, and an "How to Extend This" section keyed to the bridge seams. Cross-links the existing engine and Vista UI docs.

No code changes.

## Fix game input leaking outside the engine viewport in Anvil

Addresses [Docs/TODO.md](Docs/TODO.md): holding right-click **outside** the viewport (over the
Inspector / Hierarchy / Console panels) and dragging still moved the engine camera. Reported as
having "reached a roadblock" on a previous attempt.

**Root cause.** The engine reads the *global* Win32 mouse state via `Mouse.GetState()`. When hosted
in Anvil, that global state still reports clicks made over Avalonia panels, so an RMB-drag anywhere
in the editor orbited the camera. An existing gate in `Input.Update` synthesizes an
all-buttons-released `MouseState` while the pointer is outside the viewport — but it was keyed off a
host-forwarded flag (`IsHostPointerOverViewport`) that nothing ever set.

**Why the host can't drive it.** A first fix wired `MonoGameHost` to forward pointer-enter/leave to
the bridge, but it broke input *inside* the viewport: the reparented engine HWND consumes Avalonia's
pointer events over the viewport, so Avalonia sees the pointer leave a panel but never sees it
re-enter the viewport — the flag latched off and the engine ignored all mouse input there.

**Fix.** The gate is now self-contained in the engine and needs no host cooperation.
`Mouse.GetState()` already reports the cursor relative to the engine window's **own** client area, so
a cursor over a surrounding panel lands outside `[0,w) x [0,h)`. `Input.Update` tests that on the
game thread each frame and synthesizes the idle state when hosted and outside. A small latch
(`_dragOwnedByViewport`) remembers when a drag's initial press landed inside the viewport, so an
RMB/MMB/LMB drag that starts in the viewport keeps working even if the cursor strays over a panel
(the window holds mouse capture) — while an RMB press that *starts* over a panel is still ignored.
Standalone `Engine.exe` is unaffected (no host → `IsHostedByEditor` false → gate skipped).

Changes:

- **`Engine/Logic/Input.cs`**: `Input.Update` reads the raw mouse state, computes
  `insideViewport` from the cursor vs. `GameSettings.g_screenwidth/height`, and gates with a
  `_dragOwnedByViewport` / `_anyButtonDownLast` latch so in-viewport drags survive straying out.
  The gate no longer depends on `IsHostPointerOverViewport`.
- `MonoGameHost.cs` is unchanged from before this fix; the `IEditorBridge.IsHostPointerOverViewport` /
  `SetHostPointerOverViewport` API remains but is no longer used by the input gate.

## Fix Anvil viewport rendering at 640×480 on startup until the first manual resize

Follow-up to the bloom-device fix below. With the device no longer dying, the embedded viewport
worked — but on startup it rendered at MonoGame's stale **640×480** default backbuffer
(white/overexposed borders around the scene; the in-engine overlay read `Res: 640 x 480`) and only
snapped to the real container size after the user dragged/resized the window once.

**Root cause.** When hosted in Anvil, `MonoGameHost` reparents the engine HWND under its container
and resizes it to the container's client rect via `SetWindowPos`/`MoveWindow`, pre-syncing
`PreferredBackBuffer` *without* `ApplyChanges` (the device reset must happen on the game thread).
The reconcile that actually rebuilds the swap chain + render targets
(`Engine.ApplyPendingResize` → `ApplyChanges` + `ScreenManager.UpdateResolution`) is driven by
`Engine.ClientChangedWindowSize`, i.e. a `WM_SIZE` the engine observes. But on boot the container
sizing happens before the engine begins ticking its own resize bookkeeping, so no reconcile is
primed and the engine keeps rendering at the 640×480 default the device fell back to. The first
*user* resize finally raises a `WM_SIZE` the engine sees, which reconciles everything — hence
"resize and it goes back to normal".

**Fix.** `Engine.ApplyPendingResize` now self-primes for the first ~30 Update ticks: if the actual
`Window.ClientBounds` differ from the resolution we're rendering at (`GameSettings.g_screenwidth/
height`), it sets `_pendingResize` so the existing reconcile path runs on the game thread and the
viewport fits the container on startup — no manual resize needed. It's idempotent (once reconciled,
`ClientBounds == GameSettings` so it stops firing) and a no-op for the standalone engine, whose
boot window already matches `GameSettings`.

Changes:

- **`Engine/Engine.cs`**: added `_bootReconcileTicks` (starts at 30); `ApplyPendingResize` decrements
  it each tick and flags a resize while the live client bounds don't match the rendered resolution.

## Fix all-white engine viewport — `BloomFilter.Dispose()` was killing the shared GraphicsDevice

Addresses [Docs/TODO.md](Docs/TODO.md): after the previous resize work, resizing no longer crashed
but the embedded engine viewport rendered all white, and `anvil-bridge.log` filled with
`NullReferenceException`s — `SharpDX.Direct3D11.Texture2D..ctor` inside
`BloomFilter.UpdateResolution`, then `Monitor.Enter(null)` inside
`GraphicsDevice.PlatformApplyRenderTargets` on the following frame.

**Root cause.** `BloomFilter.Dispose()` ended with `_graphicsDevice?.Dispose()` and
`_bloomEffect?.Dispose()`. That `_graphicsDevice` is **the engine's one shared `GraphicsDevice`**
(handed in at `BloomFilter.Initialize`, owned by the MonoGame `Game`), and `_bloomEffect` is a
`ContentManager`-owned `Effect`. Critically, `Dispose()` is **not** a shutdown-only path: it is
called from `BloomFilter.UpdateResolution()` on *every resolution change* to recycle the mip render
targets. The renderer reconciles bloom's resolution lazily — the first time `BloomFilter.Draw` sees
`width/height != _width/_height` (which happens as soon as the Anvil container settles to a size
other than the 1280×720 boot default), it calls `UpdateResolution` → `Dispose()` → **disposes the
live device**. The very next `RenderTarget2D` it tries to create (Mip0) NREs (first log entry); the
following frame's `GBufferRenderModule.Draw` → `SetRenderTargets` hits `Monitor.Enter(null)` on the
dead device (second log entry). The device never recovers, so the viewport stays white. This is the
only `Dispose()` in the engine that frees the shared device *and* runs during normal runtime
(`Renderer`/`DebugScreen`/`LightAccumulationModule` also free the device in their `Dispose()`, but
those are shutdown-only and unaffected).

**Fix.** `BloomFilter.Dispose()` now releases **only** the six bloom mip render targets it actually
owns — it no longer touches the shared `GraphicsDevice` or the content-managed `_bloomEffect`.
Resolution changes (startup container-fit and live resize) now recycle just the bloom targets and
the device survives, so the deferred pipeline keeps drawing.

Changes:

- **`Engine/Renderer/RenderModules/PostProcessingFilters/BloomFilter.cs`**: `Dispose()` drops the
  `_graphicsDevice?.Dispose()` and `_bloomEffect?.Dispose()` calls (with a comment explaining why
  this method must only free the mip targets, since it runs on every resolution change).
- **`Editor/Anvil/Controls/MonoGameHost.cs`**: the `CreateWindowEx` P/Invoke's `lpWindowName`
  parameter is now `string?`, clearing the runtime `CS8625` warning at line 232 (the `"STATIC"`
  container is created with a `null` window name).

Verified `dotnet build Engine.slnx` (0 errors) and `dotnet build Editor/Anvil/Anvil.csproj`
(0 warnings, 0 errors).

## Fix Anvil viewport resize — no black areas, no resize/startup crash, engine fills only its cell

Addresses [Docs/TODO.md](Docs/TODO.md). Two coupled problems:

1. **Black bars + skewed image/axes, resolution stuck at 1280×720.** The render resolution stayed
   at the boot default the whole session (the in-engine overlay literally read `Res: 1280 x 720`
   regardless of window size). The final present, `Renderer.DrawMapToScreenToFullScreen`, blits into
   `Rectangle(0, 0, g_screenwidth, g_screenheight)` and the projection aspect ratio also uses those
   values, so a stale resolution leaves the rest of the (larger) backbuffer black and the 3D content
   skewed. `Renderer.UpdateResolution()` (the only thing that refreshes `GameSettings` + rebuilds
   render targets) was reached via `Engine.ClientChangedWindowSize`, whose guard
   (`GraphicsDevice.Viewport != PreferredBackBuffer`) was self-defeating: the host had already made
   both sides equal, so it never ran.

2. **`NullReferenceException` in `GraphicsDevice.CreateSizeDependentResources` on startup and on
   resize.** MonoGame's `WinFormsGameWindow.OnResize` (subscribed to `Form.Resize`) calls
   `UpdateBackBufferSize` → `GraphicsDeviceManager.ApplyChanges()` → `GraphicsDevice.Reset()` **only
   when the form's client size differs from `PreferredBackBuffer`**. Resetting the device from inside
   that `WndProc`/`OnResize` callstack NREs on the **reparented child window** used by the Anvil
   viewport. The startup cases were fixed by pre-syncing `PreferredBackBuffer`, but the resize case
   persisted: Avalonia's `NativeControlHost` resizes the engine HWND *itself* on every layout pass via
   a **cross-thread `SetWindowPos`** that blocks inside `base.ArrangeOverride` until the game thread's
   `WndProc` runs — so no pre-sync done afterward could win that race.

The fix combines two rules:

- **An intermediate container HWND decouples Avalonia's resize from the engine.** A plain `STATIC`
  child window is created under the host HWND and handed back to Avalonia as the native control;
  the engine HWND is reparented *under* it. Avalonia now resizes the container (no graphics device →
  harmless), and the engine HWND is resized **only by us**, using the container's exact client-rect
  pixels for both `PreferredBackBuffer` and `MoveWindow` — so MonoGame's `OnResize` always early-returns
  (identical integers, no DPI rounding guesswork) and never resets the device from a `WndProc`.
- **The real swap-chain + render-target rebuild happens on the game thread, outside any `WndProc`.**

Changes:

- **`Engine/Engine.cs`**: `ClientChangedWindowSize` no longer touches the device — it only sets a
  `_pendingResize` flag (it runs inside the resize `WndProc`). New `ApplyPendingResize()` runs at the
  top of `Update` (game thread, outside `WndProc`, before the `_isActive` gate): it debounces until the
  client size settles, then updates `GameSettings`, sets `PreferredBackBuffer`, calls `ApplyChanges()`,
  sets `GraphicsDevice.Viewport = new Viewport(0, 0, w, h)`, and calls `_screenManager.UpdateResolution()`.
  This is the single, safe place the swap chain is reset. (Also fixes the stuck-resolution/black-bar
  bug in standalone, which now rebuilds render targets on user-drag too.)
- **`Editor/Anvil/Controls/MonoGameHost.cs`**: creates the `STATIC` container in
  `CreateNativeControlCore` and returns it; `ReparentGameWindow(parent)` parents the engine under the
  container. `ResizeEngineToContainer` (called from `ArrangeOverride`) reads the container's client
  rect and calls `SyncPreferredBackBuffer(w, h)` (sets `PreferredBackBuffer` **without** `ApplyChanges`
  — no UI-thread device reset) immediately before `MoveWindow`-ing the engine to the same size. The
  old `DispatcherTimer` resize-debounce path was removed (debounce now lives in the engine).
  `DestroyNativeControlCore` destroys the container. As a final safety net, the game-thread message
  pump now wraps `DispatchMessage` in try/catch so any stray resize can never hard-crash the app.

## Migrate solution to XML `.slnx` format

Replaced the legacy MSBuild `Engine.sln` with the XML-based `Engine.slnx` (supported natively by
the .NET 10 SDK, here 10.0.203). The new solution is functionally equivalent: it carries the same
`Any CPU`/`x86` platforms, builds the `Engine` (pinned to `x86`) and `Vista` projects, and keeps
`Anvil` excluded from the solution build (`<Build Project="false" />`) — matching the old `.sln`,
which had no build-config entries for Anvil. Verified `dotnet build Engine.slnx` and the
argument-less `dotnet build` both succeed (0 errors) after the swap.

- **`Engine.slnx`** (new): XML solution replacing `Engine.sln`.
- **`Engine.sln`** (removed): legacy solution file.
- **`.vscode/tasks.json`**: `publish` and `watch` tasks now point at `Engine.slnx`.
- **`bootstrap.bat`**, **`CLAUDE.md`**: build commands updated to reference `Engine.slnx`.
  (The historical `Engine.sln` mention in this changelog is left as-is.)

## Fix "+" add-button crash on Point Light + data-driven add-object catalog

Addresses [Docs/TODO.md](Docs/TODO.md): clicking the editor's **"+"** button (→ Point Light)
hard-crashed the engine and added nothing. The add path itself was already wired and fully
exception-protected (`EditorBridge.EnqueueAddPointLight` → `MainSceneLogic.AddPointLight` logs
`AddPointLight ok`), so the add *succeeded* — the crash was in the **render** path, which is not
wrapped in try/catch. The empty editor scene starts with zero point lights, so
`PointLightRenderModule.Draw` first executes its body the frame *after* a light is added. Its very
first line, `deferredPointLightParameter_Time.SetValue(...)` (gated only on
`GameSettings.g_VolumetricLights`, which defaults true), dereferenced a **null** `EffectParameter`:
the `Time` uniform is commented out of `DeferredPointLight.fx`, and MonoGame returns `null` (it does
not throw) for a missing parameter — so the `.SetValue` NRE'd in the unguarded render loop and took
down the process. No message surfaced because the froxel module logs via `Debug.WriteLine`
(compiled out of Release) and there is no global unhandled-exception handler.

- **`Engine/Renderer/RenderModules/DeferredLighting/PointLightRenderModule.cs`**: defense in depth
  so a point light can never hard-crash the engine again. Added one-time-log helpers (`WarnOnce`/
  `LogOnce`) that write to `anvil-bridge.log` via the existing `EditorBridge.Log` sink. Guarded the
  actual crash line — the `Time` parameter is only `SetValue`d when non-null (else logged once) —
  and the `SphereMeshPart` proxy mesh. Routed all six technique `Passes[0].Apply()` calls through a
  null-tolerant `ApplyTechnique` (`ApplyShader` now returns a bool so the matching
  `DrawIndexedPrimitives` is skipped when a technique is missing). Wrapped the per-light draw loop in
  try/catch → `LogOnce` so the first exception's full stack trace is always captured without
  per-frame spam.
- **`Engine/Renderer/RenderModules/DeferredLighting/FroxelRenderModule.cs`**: defensive null-check
  on the one direct `Parameters["FroxelInjectionTexture"].SetValue(...)` access (now `?.`), matching
  the `?.`-guarded sibling parameters in the same module.
- **`Editor/Anvil/Models/AddableObjectType.cs`** (new): a small catalog entry
  `{ string DisplayName; IRelayCommand AddCommand; }` whose command runs an
  `Action<IEditorBridge>` against the live bridge. The data-driven catalog makes adding a future
  object type a single line — no XAML.
- **`Editor/Anvil/ViewModels/MainWindowViewModel.cs`**: added an `AddableObjects`
  `ObservableCollection<AddableObjectType>`, populated in `AttachBridge` with the single **Point
  Light** entry (per the TODO's "Pointlights only for now"), with commented-out Directional Light /
  Cube one-liners as the documented extension point. The existing `EnqueueAddDirectionalLight` /
  `EnqueueAddBasicEntity` bridge methods are kept (still used by Assets-panel drag-to-scene and as
  the re-enable hooks).
- **`Editor/Anvil/Views/MainWindow.axaml`**: the "+" `MenuFlyout` is now data-bound to
  `AddableObjects` (via the `#RootWindow` DataContext reach-back), with an `ItemContainerTheme`
  binding each generated `MenuItem`'s `Header`/`Command` to the `AddableObjectType`. The menu shows
  exactly one item, "Point Light", today.

## Texture binding pipeline + delete for meshes & entities

Addresses [Docs/TODO.md](Docs/TODO.md): models spawned from the editor rendered
untextured ("white"), `error.png` never appeared on texture-less models, the error
mesh showed no textures, and there was no way to delete a scene entity or an imported
model. Root cause: `EditorBridge.EnqueueAddBasicEntity` always overrode every model
with one flat `MaterialEffect`, which `MeshMaterialLibrary` only bypasses (using the
model's embedded per-mesh-part materials) when the passed material is `null`. There
was also no texture naming-convention binding at all.

- **`Engine/Recources/Assets.cs`**: added a per-model dynamic-material registry
  (`DynamicMaterials`, `RegisterMaterial`, `TryGetDynamicMaterial`, event
  `MaterialRegistered`) paralleling the dynamic-model registry. `UnregisterModel`
  removes an imported model + its material. `MakeMaterial` exposes the existing
  `CreateMaterial` path to the importer. New `BindEmbeddedTextures(Model)` (tolerant
  generalisation of `ProcessModel`) converts an FBX's embedded `BasicEffect` textures
  to engine materials; called on `ErrorModel` at load so the error mesh shows its own
  textures. `ReimportExistingModels` now also calls `TryBindStoredTextures` so textures
  dropped in a previous session are re-bound on launch (durable across restarts).
- **`Engine/Recources/AssetImporter.cs`**: convention-based texture binding. New
  `ClassifyTexture` maps a filename suffix (case-insensitive, after the last `_`) to a
  slot — `_BaseColor`/`_Albedo`/`_Diffuse`→albedo, `_Normal`, `_Roughness`,
  `_Metallic`, `_Mask`/`_Opacity`, `_Height`/`_Displacement`. `BindTextures` copies
  dropped images into `Art/Models/{key}/Textures/`, builds them via mgcb, and binds a
  material (no albedo ⇒ keeps the error material). `ComposeMaterial` builds from
  already-built textures; `ImportFbx` creates the `Textures/` folder and binds any
  convention-named siblings. `DeleteModelContent` removes a model's `Content.mgcb`
  blocks (model + textures) and its source/built/executable folders.
  `ListModelTextures` (static) lets the editor list a model's textures.
- **`Engine/Editor/EditorBridge.cs` / `IEditorBridge.cs`**: `EnqueueAddBasicEntity`
  material selection is now: ERROR mesh → `null` (own textures); convention-bound import
  → its material; import w/o textures → `ErrorMaterial` (visible `error.png`); built-in
  → `null` (embedded per-mesh-part materials, so Sponza/Helmets keep textures). New ops
  `EnqueueImportTextures` (binds + updates already-placed instances in place via
  `ApplyMaterialToExistingInstances`/`CopyMaterialSlots`) and `EnqueueDeleteModelAsset`
  (unregister + delete from disk). New reads `GetModelTextureFiles`, `IsDeletableModel`.
  Subscribes to `Assets.MaterialRegistered` → `ModelRegistryChanged` for UI refresh.
- **`Editor/Anvil/ViewModels/MainWindowViewModel.cs`**: the Assets "Textures" folder
  now holds one subfolder per imported model (id `tex:{key}`), listing dropped texture
  files. New `ImportTexturesFromDisk`, `DeleteModelAsset`, `DeletableModelKeyFor`, and a
  `DeleteSceneObject` command (the existing `DeleteSelected` command is now wired to UI).
- **`Editor/Anvil/Views/MainWindow.axaml(.cs)`**: `AssetsPanel_Drop` routes image files
  to the imported model whose Textures-folder/mesh node they were dropped on (`.fbx`/
  `.obj` still import as models). Context-menu **Delete** on Hierarchy items
  (`DeleteSceneObjectCommand`) and Assets items (with a confirmation dialog, since it
  deletes files from disk); **Delete** key bound on both trees.

## Mesh → scene gestures + corrected error model

Follow-up to the robust-import work: dragging a mesh from the Meshes folder into
the scene didn't spawn anything, and the error model was replaced with a working
FBX.

- **`Editor/Anvil/Views/MainWindow.axaml.cs` / `MainWindow.axaml`**: the
  `AssetsTree_PointerPressed` drag-start handler was attached via a XAML attribute,
  which ignores handled events — but `TreeViewItem` marks `PointerPressed` as handled
  for selection, so the handler never ran and no drag began. It's now registered in
  code-behind on `AssetsTreeView` with `handledEventsToo: true` (bubble) so it fires
  regardless. Added an `AssetsTree_DoubleTapped` handler (also `handledEventsToo`) as a
  reliable drag-free way to add a mesh to the scene: double-click it. Shared model-key
  resolution extracted into `ModelKeyFromVisual`. Removed the redundant XAML
  `PointerPressed`/`PointerMoved` attributes.
- **`Engine/Content/Content.mgcb`**: added `Art/Error/ERRORText.fbx` (the corrected
  error mesh, supplied with its sibling textures). The earlier broken `Art/error.fbx`
  is gone; `Art/error.png` remains the default error albedo for imported models.
- **`Engine/Recources/Assets.cs`**: `ErrorModel` now loads `Art/Error/ERRORText`
  (still falling back to the `Cube` primitive if it can't load).

## Robust FBX import — no-crash, texture-optional, error fallbacks

Addresses the issues in [Docs/TODO.md](Docs/TODO.md): imports failed and crashed
when an FBX's textures lived in a subfolder, the broken `Content.mgcb` entry was
left behind (breaking the next startup build), and imported models did not survive
a restart. The import pipeline now never throws, never corrupts `Content.mgcb`,
always yields a draggable model (real or placeholder), and rehydrates prior imports
on launch.

- **`Engine/Content/Content.mgcb`**: added a build entry for `Art/error.png`
  (the fallback / "this asset is broken" texture). `Art/error.fbx` was intentionally
  **not** added — the supplied file has a material with an empty texture slot that
  crashes MonoGame's FBX importer at import time; re-export it without empty texture
  slots to use a custom error mesh.
- **`Engine/Recources/Assets.cs`**: added `ErrorModel` / `ErrorTexture` /
  `ErrorMaterial`, loaded in `Load()` (wrapped so a missing error asset never blocks
  boot). `ErrorModel` falls back to the `Cube` primitive since `error.fbx` is not
  buildable; `ErrorMaterial` uses `error.png` as its albedo. New
  `ReimportExistingModels()` scans the built `Content/Art/Models/{key}/{key}.xnb`
  outputs at startup and re-registers each via `RegisterModel`, so models imported in
  a previous session reappear in the Meshes folder and saved scenes can resolve them.
- **`Engine/Recources/AssetImporter.cs`**: the sibling-texture scan is now
  **recursive and preserves relative paths** (`SearchOption.AllDirectories` +
  `Path.GetRelativePath`), so textures stored in subfolders resolve where the
  ModelProcessor expects them. `AppendMgcbEntries` returns the appended text;
  `RunMgcbBuild` is wrapped so a build failure **rolls back** the just-added
  `Content.mgcb` block (new `RemoveMgcbBlock`), deletes the copied sources, and
  registers the error model under the requested key instead of throwing. The final
  `ContentManager.Load` is likewise guarded — `ImportFbx` always returns a registered
  key (real model or error placeholder).
- **`Engine/Editor/EditorBridge.cs`**: `EnqueueAddBasicEntity` now spawns
  runtime-imported models with `ErrorMaterial` (so they render with the `error.png`
  default texture instead of the base red material), keeps `BaseMaterial` for
  built-ins, and substitutes `ErrorModel` if a model's geometry never loaded.
- **`Editor/Anvil/ViewModels/MainWindowViewModel.cs`**: `OnBridgeSnapshot` now also
  repopulates the Meshes folder when it is empty but the bridge reports models —
  closing the race where built-in models existed (and were registered) but were not
  visible/draggable because the folder was built before the bridge reported them.

## Runtime asset import pipeline (drop FBX → drag into scene)

Addresses [Docs/TODO.md](Docs/TODO.md): replace hard-coded scene creation with an
editor-driven flow where the user drops a `.fbx` (plus sibling textures) on the
Anvil Assets panel and drags from there into the Hierarchy to spawn a `BasicEntity`.

- **`Engine/Recources/Assets.cs`**: added dynamic registry alongside the existing
  hard-coded public-field model list. `RegisterModel(key, ModelDefinition)`
  with auto-dedup (`_2`, `_3`, …) and a `ModelRegistered` event. `Load()` now
  caches `Content`/`GraphicsDevice` so `AssetImporter` can reuse them.
- **`Engine/Recources/AssetImporter.cs`** (new): runtime importer that copies the
  source file into `Engine/Content/Art/Models/{key}/`, scans sibling images
  (.png/.jpg/.tga/.dds/.bmp), appends matching `Content.mgcb` entries under a
  cross-process mutex, invokes `mgcb` (via `dotnet mgcb`, falling back to
  `MGCB_PATH` env var or the legacy MSBuild install) to compile, copies the
  resulting `.xnb` next to the executable, then loads through the live
  `ContentManager` and calls `Assets.RegisterModel`. Mirrors the
  `ShaderManager.ShaderChanged` hot-reload pattern but without its hard-coded
  mgcb path.
- **`Engine/Editor/IEditorBridge.cs` / `EditorBridge.cs`**: new
  `EnqueueImportModel(string sourcePath, Action<string> onCompleted)` op and
  `ModelRegistryChanged` event. `BuildModelKeys` now unions
  `Assets.DynamicModels` with the reflection-scanned hard-coded fields, so
  imported models flow through the existing `EnqueueAddBasicEntity` path.
- **`Engine/Logic/MainSceneLogic.cs`**: `SetUpEditorScene` →
  `SetUpEmptyEditorScene`. Removed hard-coded Sponza spawn, 11×11 plane grid,
  Stanford dragon, physics sphere + 10-sphere roughness sweep, decal, and two
  foreground point lights. Boot scene is now just the editor + main cameras,
  environment sample, SDF generator, and one sun-like directional light.
  Removed the unused `testEntity` field.
- **`Editor/Anvil/Views/MainWindow.axaml`**: Assets panel `Border` now
  `AllowDrop`s file drags. Assets `TreeView` (`AssetsTreeView`) exposes
  `PointerPressed`/`PointerMoved` for drag-start. Hierarchy `TreeView`
  (`HierarchyTreeView`) accepts drops carrying the custom `obsidian/modelKey`
  data format.
- **`Editor/Anvil/Views/MainWindow.axaml.cs`**: handlers `AssetsPanel_DragOver`/
  `AssetsPanel_Drop` (accept Windows-Explorer file drops, route .fbx/.obj into
  `ImportFbxFromDisk`), `AssetsTree_PointerPressed`/`AssetsTree_PointerMoved`
  (threshold-gated drag start of mesh nodes, carries the model key),
  `Hierarchy_DragOver`/`Hierarchy_Drop` (accept model keys, call
  `AddEntityFromAsset`).
- **`Editor/Anvil/ViewModels/MainWindowViewModel.cs`**: subscribed to
  `bridge.ModelRegistryChanged`; `BuildAssets()` reduced to empty folder stubs
  + live `Meshes` folder repopulated from `AvailableModelKeys` whenever the
  registry changes. New methods: `ImportFbxFromDisk(path)`,
  `AddEntityFromAsset(modelKey)`, `RefreshMeshAssetsFolder()`,
  `OnBridgeModelRegistryChanged()`.

## Editor overhaul (dev branch)

Implements the TODO in `Docs/TODO.md`. Phased plan in
`C:/Users/mano3/.claude/plans/docs-todo-md-read-the-todo-wobbly-fern.md`.

### Phase 0 — Foundations

- **EditorBridge logging**: secondary log path at `%LOCALAPPDATA%/Anvil/anvil-bridge.log`
  when the Desktop write fails; static-ctor bootstrap line so crashes before `Bind()`
  still leave a breadcrumb; `MonoGameHost` now logs engine construction + a fatal
  catch for `GameThreadProc` so an early crash is no longer silent.
- **`EditorObjectKind.Decal`** added; `EditorBridge.BuildSnapshot` and
  `LookupById` now include decals so they show up in the hierarchy.
- **`Engine/Renderer/Helper/Picking.cs`**: `ScreenPointToWorldRay`,
  `RayIntersectsAabb`, `PickEntity(ray, entities)`, `ComputeWorldBoundingBox`.

### Phase 1 — Scene + SceneManager refactor & inspector focus fix

- **`Engine/Logic/Scene.cs`** owns the lists previously hard-wired into
  `MainSceneLogic`: `BasicEntities`, `Decals`, `PointLights`, `DirectionalLights`,
  `EnvironmentSample`, `MainCamera`, plus `Name`, `FilePath`, `IsDirty`.
- **`Engine/Logic/SceneManager.cs`** owns the active `Scene`, exposes
  `SceneChanged` event, `NewScene`, `LoadScene`, `SaveScene`.
- **`MainSceneLogic`** keeps runtime drivers (physics, mesh library, SDF, editor
  camera, debug entities) and forwards `BasicEntities`/`Decals`/`PointLights`/
  `DirectionalLights`/`EnvironmentSample`/`Camera` to the active scene so existing
  callers (ScreenManager, Renderer, EditorLogic) compile unchanged. `OnSceneChanged`
  detaches old physics bodies, clears `MeshMaterialLibrary`, and re-registers the
  new scene's content.
- **`MeshMaterialLibrary.Clear()`** added.
- **Inspector focus fix**: `BridgeReconciler.IsInspectorFocused` + `SelectedEngineId`
  combined with window-wide focus tracking in `MainWindow.axaml.cs`. When the user
  is editing a control inside the inspector ScrollViewer (`InspectorScroll`), the
  reconciler skips numeric/material/light writes to the selected object — focus is
  no longer stolen mid-edit. Also stopped nulling `vm.Material` / `vm.Light` /
  `vm.Camera` while the inspector is focused (was collapsing open expanders/flyouts).

### Phase 2 — `.obsc` scene file format

- **`Engine/Logic/SceneSerialization.cs`** — System.Text.Json-based, schema-versioned
  (`Version: 1`). Custom `Vector3`/`Quaternion`/`Color` converters keep files compact
  (`[x,y,z]`). Models/textures referenced by their `Assets` field-name (the same
  string the bridge uses for the model picker). Material values inlined per-entity
  on top of a cloned `BaseMaterial`. Rotation stored as quaternion to avoid matrix
  drift on round-trip. `IdGenerator.Reseed(maxId)` after load.
- **Bridge ops**: `EnqueueNewScene`, `EnqueueLoadScene`, `EnqueueSaveScene`,
  `CurrentScenePath`, `CurrentSceneName`, `IsSceneDirty`, `event SceneChanged`.
- **Anvil File menu** wired to `NewSceneCommand` / `OpenSceneCommand` /
  `SaveSceneCommand` / `SaveSceneAsCommand`. Uses Avalonia `StorageProvider` for
  file pickers; remembers the last scene folder.

### Phase 3 — Editor camera

- **`Engine/Entities/EditorCamera.cs`** — `Camera` subclass with scalar `Yaw`/`Pitch`,
  pitch clamped to ±88.8° to prevent flip, `ApplyYawPitch()` rebuilds forward.
- **`Input.UpdateEditorCamera`** drives the new editor camera with DCC-style
  controls: RMB drag = look (yaw + pitch), MMB drag = pan along right/up,
  scroll wheel = zoom along forward, WASD/QE = fly *only while RMB held* (so it
  doesn't fight the Avalonia UI).
- `MainSceneLogic.Camera` now picks between `EditorCamera` (edit mode) and
  `ActiveScene.MainCamera` (play mode). Game camera serialized to `.obsc`,
  editor camera is not.

### Phase 4 — Tool buttons → gizmo wiring

- `IEditorBridge.RequestGizmoMode(GizmoModes?)` with null meaning the Select tool
  (gizmo hidden, picking only). `EditorLogic.IsGizmoSuppressed` flag honored by
  the LMB click branch.
- `MainWindowViewModel.OnActiveToolChanged` forwards Move/Rotate/Scale → engine
  gizmo mode; Select sets the suppressed flag. T/R/Z hotkeys still work.

### Phase 5 — Raycast object selection fallback

- `EditorLogic.Update` now falls back to `Picking.PickEntity(ray, entities)` when
  the render-target ID buffer reports no hit. Lets selection keep working in
  render modes that skip the ID pass.

### Phase 6 — Play/Stop loop hook

- **`Engine/Logic/PlayMode.cs`** — `GameMode { Edit, Play }` + `PlayModeController`.
  `Play()` snapshots transforms (entities/decals/lights), drops
  `GameSettings.e_enableeditor`, and fires `OnStart` on every attached script.
  `Stop()` restores transforms and the editor flag.
- Bridge: `Mode`, `RequestPlay`, `RequestStop`, `event ModeChanged`. Anvil's
  existing Play/Stop button (`TogglePlay` command) now drives these; engine-side
  mode changes flow back to keep `IsPlaying` in sync.

### Phase 7 — `IScript` sketch

- **`Engine/Scripting/IScript.cs`** — `IScript { OnStart(ctx); OnUpdate(ctx, gt); }`
  + `IScriptContext { Owner, Scene }`. Scripts attached via
  `BasicEntity.Scripts` (`List<IScript>`). Not serialized in `.obsc` v1.
- `PlayModeController.UpdateScripts(gameTime)` ticks scripts every frame while
  in Play mode; called from `MainSceneLogic.Update`. Exceptions logged, not fatal.

### Phase 8 — TODO bugfix pass

Addresses the `Docs/TODO.md` issue list. HelperSuite removal is intentionally
deferred until Vista/Anvil cover the in-engine GUI surface.

- **`IEditorBridge.IsHostedByEditor`** — set by `MonoGameHost` before the first
  frame ticks. Anvil now hides the legacy HelperSuite GUI (Update + Draw) so the
  in-engine panel doesn't double up with Anvil's inspector. Standalone
  `Engine.exe` is unchanged — the side panels still appear and Space still toggles.
- **`GameStats.e_EnableSelection` defaults on under Anvil** — this flag gates the
  ID-buffer / outline / gizmo render passes. In standalone it defaulted to `false`
  and the legacy HelperSuite GUI's "Editor Mode" toggle flipped it. With that GUI
  hidden under Anvil, viewport clicks resolved to no entity and felt dead.
  `ScreenManager.Initialize` now forces it on when `IsHostedByEditor` is true;
  standalone keeps the default-off behaviour.
- **Add GameObject crash** — `EditorBridge.RequestSelect` no longer clobbers the
  current selection with null when `LookupById` misses. A transient miss (entity
  just added, not yet in snapshot; or just deleted) was causing the Inspector to
  open then close immediately. Combined with the GUILogic gating above, the
  legacy in-engine inspector no longer touches freshly added entities.
- **NewScene break** — `MainSceneLogic.OnSceneChanged` now populates a default
  `MainCamera` + `EnvironmentSample` on empty scenes (a fresh `Scene{}` has both
  null and the renderer's environment probe NREs). Also calls `PlayMode.Stop()`
  on scene swap so Play-mode state from the old scene can't bleed into the new
  one. Matches the implicit reset that LoadScene already gets through deserialized
  fields.
- **Save/load drops textures** — `SceneSerialization.ResolveMaterial` now returns
  `null` for entities saved without a custom material so `BasicEntity` keeps the
  model-embedded materials (Sponza textures stay intact). For entities with a
  custom material, `MaterialRecord` now persists `AlbedoKey`/`NormalKey`/
  `RoughnessKey`/`MetallicKey`/`MaskKey` looked up via `Assets`' field names, and
  the load path restores those textures.
- **RMB + WASD camera** — `IEditorBridge.SetHostKeyState` / `IsHostKeyDown` plus
  a thread-safe `HashSet<int>` on `EditorBridge`. `MonoGameHost` subscribes to
  `KeyDown`/`KeyUp` at the `TopLevel` (so the engine sees WASD even when focus
  is on the toolbar) and forwards mapped Avalonia keys. `Input.IsKeyDown(Keys)`
  merges native + forwarded state; `EditorCameraEvents` uses it for WASD/QE.
- **Select tool** — `EditorLogic.EditorSendData.GizmoSuppressed` propagated to
  `EditorRender.DrawGizmo` and `IdAndOutlineRenderer.DrawGizmos`. Both now skip
  the arrow draw when Anvil's Select tool is active, so the visible gizmo
  doesn't intercept clicks and the ID buffer never returns gizmo IDs 1-3.
- **Inspector focus** — `MainWindow.OnAnyLostFocus` no longer leaves
  `IsInspectorFocused` stale when focus exits the inspector. It defers to the
  next dispatcher tick and reads `FocusManager.GetFocusedElement`, clearing the
  flag once focus has settled outside the inspector ScrollViewer.

### Phase 9 — HelperSuite removal + post-processing migration

- **HelperSuite project deleted.** `HelperSuite/` removed from disk;
  `ProjectReference` dropped from `Engine.csproj`; project + per-config
  entries dropped from `Engine.sln`. `Engine/Logic/GUILogic.cs` deleted
  (entirely depended on HelperSuite controls). All `using HelperSuite.*`
  removed from `Engine.cs`, `ScreenManager.cs`, `EditorLogic.cs`,
  `ShaderManager.cs`. `GUIControl.Initialize` call removed from
  `Engine.Initialize`; the `!GUIControl.UIWasUsed` gate in `EditorLogic.Update`
  is gone. `ScreenManager` no longer holds `_guiLogic` or `_guiRenderer` —
  Load/Initialize/Update/Draw/Dispose simplified accordingly.
- **`IEditorBridge.EnqueueGameThreadAction(Action)`** — generic queue for
  arbitrary engine-thread work. The post-processing VM uses it so shader
  parameter setters in `GameSettings`/`Shaders` are pushed from the UI
  thread but actually executed between frames on the game thread.
- **`PostProcessingViewModel`** (Anvil) — mirrors the toggles that used to
  live in HelperSuite's right-side panel: TAA/Tonemap/WhitePoint/Exposure/
  S-Curve/Chromatic Aberration/Color Grading, SSR (enable + stochastic +
  temporal noise + firefly + thresholds + sample counts), SSAO (enable +
  blur + samples + radius + strength), Bloom (enable + threshold + 5 MIP
  radius/strength pairs), Viewport (highlight meshes + SDF distance/volume).
  One-shot read from `GameSettings` on attach; setters marshal writes
  through `EnqueueGameThreadAction`.
- **Inspector view switch.** Added `InspectorView` to
  `MainWindowViewModel` (`"Selection"` / `"PostProcessing"`) +
  `SetInspectorViewCommand`. `IsInspectorSelectionView` /
  `IsInspectorPostProcessingView` gate the two ScrollViewers in the
  inspector pane. Header chips ("Selection" / "Post FX") flip between them.
- **`Window > Post Processing` menu entry** replaces the redundant
  `Window > Assets` item (Assets was already a top-level menu). Clicking it
  invokes `SetInspectorViewCommand` with `"PostProcessing"`.
- **Docs**: `CLAUDE.md` solution-projects list pruned. `Docs/TODO.md`
  cleared — the previous items all landed in Phase 8 / Phase 9.
