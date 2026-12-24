# Rigging and animation: progress

Plan: [PLAN.md](PLAN.md). Notes, measurements and deviations are at the bottom.

## Part A
- [x] 0.1 Progress file
- [x] 0.2 Spike: in-memory skinned model walks
- [x] 1.1 Spec and parser
- [x] 1.2 Edge loops
- [x] 1.3 Weights
- [x] 1.4 Presets
- [x] 1.5 Operations
- [x] 1.6 Report
- [x] 2.1 Skinned models from a build
- [x] 2.2 Import and start
- [x] 2.3 Preview: pose, bones, weights
- [x] 2.4 Bridge
- [x] 3.1 Rig mode
- [x] 3.2 Edit bones / Test pose
- [x] 3.3 Weights UI
- [x] 3.4 After import
- [x] 4.1 Sample
- [x] 4.2 MCP
- [x] 4.3 Docs

## Part B
- [x] 5.1 Parser, baking, operation
- [x] 5.2 Animate in Rig mode
- [x] 5.3 Ready-made starts, pictures, docs

## Part C
- [x] 6.1 Solver
- [x] 6.2 Posing with IK in the editor
- [x] 6.3 IK in the game

## Part D
- [x] 7.1 Keep the skeleton an FBX brings
- [x] 7.2 The document
- [x] 7.3 Rigging the meshes
- [x] 7.4 In the editor
- [x] 7.5 Assistants, sample, docs

## Notes
- 0.2: hips stay 0.846-0.917 m high, 0 m aside, knee 11-68 degrees over `Walking`; both RootTransforms are identity. Identity binds retarget correctly.
- 1.3: `RigWeights.Bind` on 20 000 vertices and 22 bones: 0.84 ms (Release; goal < 15 ms).
- 1.3: two thighs share no weight only while the hips bone points up. A hips tail pointing down between the legs makes crotch vertices nearest the hips, whose neighbours include both thighs. The humanoid preset points it up.
- 1.5: `SpecAdapter` also got `ExtraOps` (names for "did you mean"); the model's pivot and bounds reach `RigOperations` through a `Measure` delegate so Part D can supply its own.
- 2.2: a component cannot reach `Assets`, so rigged models are kept in a static weak registry by asset path (`GeneratedModelFactory.FindSkeleton`), filled by `Complete`.
- 4.1: `Content/ModelSpecs/figure.omodel` was written early for the phase 2 checks (no warnings).
- 2.3: the same pose drawn twice differs in about 40 of 2.3 million bytes (antialiasing), so checks compare frames with a tolerance. Pictures: `Tests/Components/bin/Debug/net10.0-windows/modelgen-output/figure_*.png`; the walk has no torn joints.
- Phase 3 built: `ModelEditorViewModel.Rig.cs`, `Views/ModelEditorView.Rig.cs`, `Controls/ModelViewport.Rig.cs`. Verified in Anvil (shots in `shots/`): presets, joint drag with symmetry and undo, add child, delete, part binding panel, weights, test-pose ring, Play walk, remove rig (asks first), Paint/Rig exclusivity, Place in Scene selects the rigged model.
- 3 deviation: `EnqueueAddBasicEntity` got an optional `select` flag for 3.4. A joint can also be dragged directly in the view plane, besides the three arrows.
- 3 not tried by hand: opening an imported FBX (Rig is disabled by `HasDocument`), an assistant edit while Rig mode is open. [HUMAN] sign-off still open.
- 4.1 verified: `RigTest` in Play (walk, Armature pose, ragdoll) from the debug build and from a self-contained publish; the whole check suite and `--build` pass. `--scene` needs `--shot` (and `--play`), otherwise the menu opens. MCP: rigging plus a helmet is two calls (`McpChecks`).
- Part A is done; the user approved Rig mode's look (2026-12-24) and asked for icon buttons with hover names and clearer bone indentation (done, `shots/icons-and-tree.png`).
- 5.1 verified by `RigChecks.Clips`: keys within 0.01 degrees, easing, hold, loop, turned rest pose, retargeting, every operation with undo.
- 5.2: a bone's turn is stored in degrees, converted by `ClipBaker.Degrees`. An unkeyed change is previewed as the `clip` op run dry (model rebuild per mouse move, like joint drags). Scrubbing snaps to keys and ends. Tried in Anvil: new clip, ring drag = one key and one undo step, retime, paste mirrored, onion skin, play, import. Not tried by hand: box select, the end handle, Auto key off, root drag.
- 5.2/5.3 verify: `Play("Wave")` crossfades from Walking and clips survive a restart (`RigImport`). An action with an empty ClipSource uses the Animator's source, so the Animator's source must be the model itself for its own clips; documented.
- 5 deviation: the ready-made clips are added with the `clip` op's `add` from `ClipPresets`, not a new action.
- Part B is done except the [HUMAN] sign-off of the timeline. Part C (phase 6) is next.
- 6.1 (`IkChecks`): 1 000 two-bone targets within 1 mm; a 6-bone chain misses by 0.00 mm mean. Deviation: ten CCD rounds from a dead-straight chain missed by up to 20 cm, so a straight chain is first curled into an arc of the right length.
- 6.2: the engine solves (`IkPose`, bridge `EnqueuePoseIk`); one request at a time, always from the pose at the start of the drag. A dragged hand or foot keeps the way it faces. One pose holds all pins; changing tool drops them. Checks: a hand arrives, a squat slides pinned feet 0.00 mm after the trip through keyed degrees. Tried in Anvil: pinned squat (one key), hand drag in Test pose. Not tried: the pole knob, a chain tip.
- 6.3: `IkComponent` as planned. Deviations: goals run Feet, Look At, Reach (not list order), else Look At's spine turn pulls a reaching hand off; the soft stop of the two-bone solver starts no nearer than the limb already is, else a standing leg bent by itself; goal bones may be named without `mixamorig:`. Checks (`IkChecks.Component`): save/load, clone, flat/raised/lowered/sloped/missing ground, reach, look, collapsed limb, no per-frame allocation; 20 characters with Feet 0.15 ms in Release without raycasts. Not checked separately: adding through the bridge and a limp ragdoll (tried the Add Component menu by hand). `RigTest` has stairs, a slope, walkers, reachers and lookers for the figure and the Y Bot (`shots/ik-scene.png`, `ik-stairs.png`).
- [HUMAN] open: watch the stairs in `RigTest`. Part C is otherwise done; Part D (phase 7) is next.
- After the user's look at the stairs (feet clipping): sole probed at ankle, toe and ahead; faster rise; ground height smoothed in the world; sunken clip soles lifted. Worst sinking in RigTest went from 25 cm to 1 cm. User approved the ramp and stairs.
- 7.1: Y Bot, Walking, Silly Dancing and Wolf build byte-identical after the processor change. `ImportedChecks`: a Mixamo FBX imports with skeleton and clip, retargets Walking, gets a ragdoll rig, survives a restart; an old-style import is brought back by Re-import with Skeleton with its instance. Not checked: a static FBX with an animated node (no fixture; the guard is `HasMesh`), a failed build's roll back, the menu item by hand. Own materials are kept only when the FBX carries textures.
- 7.2/7.3 deviations: a `.rig` is told apart by its top-level `model` field and builds to the same `ModelBuildResult` as a generated model, so the preview and import bridge calls take rig text; a file with its own skeleton gets new `SkinningData` on its own `Model`; bounds change only when scale or rotation do (in memory, no `.bbox`/`.sdft` rewrite).
- 7.4 deviations: Size and direction is always shown (lying down is not detected; over 10 m adds a note); weighing is not moved to a worker thread for large meshes. Tried by hand in Anvil with a static figure: open, humanoid preset, Save rig, Play walk, pick a mesh.
- 7.5: covered by `ImportedChecks` (rig, walk, restart, newer file under the same key, stale rig, MCP open and preview). A newer file replaces in place only when the model has a `.rig`. The published build passes, but the `.rig` inside it was not inspected; deleting the model removes its folder and so the `.rig`; unchanged materials are not asserted. [HUMAN] try one of your own models.
