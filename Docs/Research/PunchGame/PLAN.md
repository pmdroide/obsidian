# Rooftop Punching Game ("Loose Limbs"): Implementation Plan

> **How to use this document.** Written for an implementing agent (Sonnet). Do the tasks **in order**, and only move on when the task's **Verify** passes. Tick tasks off in `Docs/Research/PunchGame/PROGRESS.md` (create it first). **[HUMAN]** = a person has to judge it. If a fact below turns out to be wrong, write down what you found, make the smallest change to the plan that fixes it, and carry on. Line numbers are from 2026-12-21 and may drift.

> **Two parts.** Part A (phases 1–5) is the punching game. [Part B (phases 6–9)](#part-b-demolition-added-2026-12-21) adds destructible buildings that collapse when their supports are knocked out.

## 1. The game

A small first-person brawl on a rooftop, in one scene: `Content/Scenes/PunchTest.obsc`.

- **Punch a head, arm or leg:** that body part explodes into flying pieces with blood, wherever the punch landed. A popped upper arm takes the forearm and hand with it.
- **Punch the torso:** nothing pops. The enemy is knocked back, and a heavy punch sends it flying as a ragdoll. This is how you knock enemies off the roof.
- **High fall:** an enemy that lands hard after a big drop **explodes completely, every body part**, in a fast chain starting at the part that hit the ground.
- **Ragdolls** are on for every enemy: losing the head or a leg, a heavy torso punch, or losing its footing makes it go limp.
- Three waves of enemies chase and hit the player. Clear them to win. Restart on death.

### Rules in one table

| Event | Result |
|---|---|
| Punch hits head | Head pops. Enemy goes limp and is defeated |
| Punch hits upper arm / forearm / hand | That part and everything below it pops. The enemy keeps fighting. With both arms gone it can no longer attack, so it flees |
| Punch hits thigh / shin / foot | That part and everything below it pops. Enemy goes limp and is defeated |
| Light punch hits torso (hips, spine, neck base, clavicles) | Staggered back about 2.5 m/s. The third torso hit within 4 s makes it limp |
| Heavy punch hits torso | Limp at once, launched at about 9 m/s along the punch and 2.5 m/s up |
| Punch hits an enemy that is already limp | Same part rules, so bodies on the floor can still be popped. The torso gets an impulse |
| Limp enemy lands at 11 m/s or more (a drop of about 6 m) | Every remaining part explodes. Defeated, bonus score |
| Limp enemy lands slower than that | Ordinary ragdoll landing |
| Loses the ground under it for more than 0.35 s | Goes limp, so walking or being shoved off an edge also counts as a fall |

A limp enemy never gets back up. That keeps the rules easy to read and avoids the engine's missing get-up blend.

### Controls

Move (WASD / left stick), Look (mouse / right stick), Sprint, Jump and Pause use the existing input actions. **Attack** tap = light punch, alternating hands. **Attack** held for at least 0.35 s, then released = heavy punch. **R** restarts.

## 2. What exists, and what is missing (verified in the code)

**Reuse as is:**

- `RagdollComponent` / `Ragdoll` / `RagdollRig`: Y Bot (`PlayerYBot`) splits into 18 parts. While animated the parts are kinematic bodies that follow the clip and can be hit by rays. `Activate()` and `AddImpulse(impulse, point)` do the rest.
- `MeshFracture` (pure maths: `SurfaceSites`, `Fracture`, `Clip`) and `FractureShatter` (piece bodies, meshes, lifetime, global `MaxPieces` = 200).
- `BoneCollapse` + `BasicEntity.CollapsedBones` / `CollapsedBonesVersion`: shrinks a bone **and all bones under it** to the joint. The Animator and the Ragdoll already apply it.
- `BreakBursts.Burst(BreakEffect.Blood, ...)`: spray, mist and floor splats.
- `NpcComponent`: chase, attack range and cooldown, `OnNpcAttack`, navigation that stays away from ledges.
- `CollisionTestPlayerScript`: the movement code to copy. `PauseMenuScript`, `GameUI` + Vista HUD, `Instantiate(prefab, ...)`, script timers and tweens.

**Missing. These are the engine tasks:**

| Gap | Where | Task |
|---|---|---|
| Near plane is hard-coded to 1 m, so enemies in punching range and the player's fists would be clipped | `Renderer.cs:1158`, `ScriptBehaviour.cs:398`, listed in `ISSUES.md` | 1.1 |
| No mouse capture. `GameInput.MouseDelta` is a plain cursor delta, so looking stops at the screen edge, and mouse Look needs the right button held | `GameInput.cs:174`, `InputActions.json` | 1.2 |
| `RaycastHit` doesn't say which body part was hit, and a character's own convex collider blocks the ray before it reaches the parts | `ScenePhysics.Raycast` | 1.3 |
| NPCs move towards +Y, but the Y Bot faces -Y, so it would chase backwards | `NpcComponent.cs:211, 857, 868` | 1.4 |
| A ragdoll can't lose a part. The popped limb's invisible body would stay | `Ragdoll.cs` | 2.1 |
| Only a whole gameobject can fracture. `BreakableTest` fakes heads with a separate Head prop riding on the bone | `FractureShatter.cs` | 2.2–2.4 |

**Design decision: one new component, not 18 props per enemy.** The BreakableTest trick would need a hidden prop fitted by hand over every limb of every enemy. Instead, a new **Dismemberment** component cuts the character's own mesh by ragdoll part. It then works on any skinned model with a Ragdoll, the Wolf included.

---

## Phase 1: First-person groundwork

### 1.1 Near plane per camera
- Add `Camera.NearPlane` (float, **default 1**, clamped to 0.05..10) and copy it wherever the camera is cloned or copied. Save it in `SceneSerialization.CameraRecord` (default 1, so old scenes load unchanged; load at ~line 346, save at ~line 645).
- Use it in `Renderer.UpdateViewProjection` (line 1158) and `ScriptBehaviour.ScreenPointToRay` (line 398). **Leave** the cube capture projection (line 888) and the shadow projections alone.
- **Leave** `FroxelRenderModule.CameraNearPlane` at 1: it is where the fog slices start, and the shaders already return "no fog" nearer than that. G-buffer depth is stored as linear view Z / far, so it doesn't depend on the near plane. Check that nothing else derives a near distance of 1 (`grep` for `NearClip`, `_projection.M33`, `M43`).
- PunchTest uses 0.1. Every other scene keeps 1.

**Verify:** a check that the value round-trips through save/load and defaults to 1 for an old scene. Take `LookDevCapture` shots of `LookDev.obsc` before and after: they must match. Take one shot of a test object 0.4 m from a camera with near 0.1, with fog, SSR, AO and TAA on: no holes, no smearing, no z-fighting on far walls. Then remove or reword the `ISSUES.md` entry.

### 1.2 Mouse capture
- Add `GameInput.MouseCaptured { get; set; }`. While it is true, the game window has focus and the game isn't paused: hide the cursor, take the delta from the viewport centre, then put the cursor back at the centre. Skip the first frame after capturing so the view doesn't jump.
- Capture must end by itself on Pause, Play stop, scene change, focus loss, and while the debug console is open. In Anvil the engine window is embedded: use the viewport's own client rectangle and check that Stop always gives the cursor back.
- Do not change the project's default `Look` action, since other scenes rely on it. The player script adds `MouseDelta * 0.15` while captured and the right button is **up**, and still adds `GetVector("Look")` for keys and gamepad. Check the vertical sign against the `Look` binding: +Y must look up.

**Verify:** in the standalone game **and** in Anvil, turn several full circles, pause, resume, alt-tab, stop Play. The cursor is never stuck or lost.

### 1.3 Rays that hit body parts
- Add `int? RagdollPart` and `string BodyPart` (the part's bone name) to `RaycastHit`. Both are null for anything that isn't a ragdoll part. Fill them in `ScenePhysics.Raycast` through `Ragdoll.PartOf(body)`.
- Add `ScenePhysics.RaycastBodyParts(origin, direction, maxDistance, out hit, ignore)` and a `ScriptBehaviour` wrapper. It works like `Raycast`, but skips the **own collider** (`BasicEntity.DynamicBody`) of every gameobject that has a live ragdoll, so the ray reaches the limbs. Walls still block it. Implement it as an extra skip set in `PhysicsSystem.ClosestHitHandler`.

**Verify (RagdollChecks):** on the hand-built humanoid with a Dynamic collider, a normal ray reports the gameobject with a null part. `RaycastBodyParts` aimed at the head returns the head part, and a wall in front blocks it.

### 1.4 NPC fixes for real characters
- Add `NpcComponent.ModelYaw` (degrees, default 0): the angle from the gameobject's +Y to the way the model faces. Apply it to `_yaw` / `_baseYaw` in `OnStart` and to `Facing` when not running. The Y Bot uses 180. Show it in the Inspector.
- `NpcComponent.OnUpdate` returns early while `owner.Ragdoll` is active. Without this, an NPC whose body went limp has no Dynamic body, so it falls back to moving the gameobject directly and fights the ragdoll.

**Verify (NpcChecks):** with ModelYaw 180 the model's -Y points along its movement. With a limp ragdoll the NPC never writes the position. Existing NPC checks still pass.

### 1.5 Spike: a Y Bot as an NPC
In a scratch scene, make one Y Bot with: Dynamic Physics (80 kg, Freeze Rotation, collider size about 0.5 × 0.4 × 1.8 so the T-pose arms don't widen it), Animator (`GameObjects/Player/Walking`, In Place), Ragdoll, and NPC (Eye Height 1.6, since its origin is at the feet; ModelYaw 180). Record in PROGRESS.md:
1. Does the narrowed collider stand on the floor and walk without jitter?
2. Do the kinematic arm parts shove the player's capsule or other NPCs around? If they do, add `RagdollComponent.CollideWhileAnimated` (default true) that filters contacts of animated parts but still lets rays hit them, and turn it off for these enemies.
3. Y Bot's triangle count, its mesh parts, and how many open edges it has after welding positions (needed in 2.2).

---

## Phase 2: Dismemberment (engine)

### 2.1 Ragdoll parts that can be removed
In `Ragdoll`:
- `RemovePart(int part)` removes the part **and all its descendants**. For each: remove its joints first, then the body, then its entry in `ScenePhysics._bodyOwners` and its collision group. Store which part each constraint belongs to so this is possible. Part 0 (the root) can't be removed on its own.
- Every loop over `_bodies` must skip removed parts: `PartOf`, `NearestPart`, `IsAsleep`, `Activate`, `Deactivate`, `BeforeStep`, `UpdatePose`, `ApplyImpulse`, `PartPosition`, `Dispose`. **`PartOf` matters most:** BEPU reuses body handles, so a stale handle would soon match some other object.
- Bones of a removed part follow their parent. If the ragdoll is already limp, capture `_frozenLocal` for them at the moment of removal.
- After a removal, wake the body, clear `_posedAsleep` and re-pose, so popping a part of a sleeping body shows at once.
- `RagdollComponent` keeps the set of removed parts and applies it again if it rebuilds the ragdoll. The set is cleared when Play stops.
- `ScenePhysics.NotifyRagdoll` only has the one `Hit` callback, and `RagdollComponent` owns it. Add a second one, `Contact`, for Dismemberment.

**Verify (RagdollChecks):** remove a forearm while animated and while limp. The hand goes too, the other parts keep simulating, no constraint refers to a removed body, rays pass through the gap, and Stop then Play brings everything back.

### 2.2 Cutting a character into parts
New `Engine/Physics/BodyPartMesh.cs` (pure CPU, so it can be tested without graphics):
1. Read bind-pose vertices plus bone weights. Extend `SkinnedMeshInstance.SkinSource` to expose them rather than decoding twice, and use the `ReadMesh` code in `FractureShatter` as the model for normals, tangents, UVs and part groups.
2. Give each triangle to one ragdoll part: majority vote of `RagdollRig.PartOfBone[dominant bone]` over its three corners, ties to the part nearest the root.
3. Build one `FractureMesh` per part, in the owner's scaled bind-pose space.
4. **Close it.** Find boundary edges after welding by position (UV seams split vertices, so comparing indices isn't enough), trace them into loops, and cap each loop with a fan to its centroid using `MeshFracture.InteriorGroup`. The loops aren't flat, so don't reuse the planar `AddCap`. Match the winding of the surrounding triangles.
5. Fracture each part with `SurfaceSites` + `Fracture`.

Run it on a worker thread, and **cache the result per model + skeleton type + scale + piece count**, so seven identical enemies fracture once. Cache the uploaded GPU buffers with it: otherwise an 18-part burst uploads about 100 buffers in one frame. The cache owns those buffers and frees them when the scene changes or Play stops, never when one piece is removed.

**Verify (new `DismemberChecks.cs`):** on a hand-built skinned humanoid, every triangle goes to exactly one part, each part is closed, and the pieces of a part add up to its volume within 1%. With `--graphics`, run the Y Bot: all 18 parts give at least 2 pieces. Log the total preparation time. An overlapping or open shell may leave some cuts without a cap; that is accepted, a crash or an empty part is not.

### 2.3 Share the piece code
Move spawning, stepping, fading, removing and the `MaxPieces` limit out of `FractureShatter` into an internal `DebrisPieces` class that both features use. Breakable's behaviour must not change. `BreakableChecks` reads the private fields `_pieces`, `_physics` and `Body` by reflection, so keep those reachable or update that helper.

**Verify:** `BreakableChecks` passes, and `BreakableTest.obsc` looks the same as before.

### 2.4 The Dismemberment component
`Engine/Components/DismemberComponent.cs`, type id `dismember`, shown as **Dismemberment**. Follow `Docs/Agent/Adding_Components.md` from end to end (registry, serialization, Inspector). It needs a Ragdoll component on the same gameobject and logs once if there is none.

| Setting | Default | |
|---|---|---|
| PiecesPerPart | 4 | 2..12 |
| BreakForce | 4 m/s | How fast pieces fly apart |
| DebrisLifetime | 8 s | |
| FallBurstSpeed | 11 m/s | Landing speed that explodes the whole body. 0 = off |
| ChainTime | 0.25 s | How long the whole-body explosion takes to spread |
| InteriorColor | dark red | Colour of the cut faces |
| Effect, EffectColor, EffectAmount | Blood | Same as Breakable |

```csharp
public enum BodyRegion { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg, Other }

bool BurstPart(int part, Vector3 point, Vector3 direction, float force = -1);  // the part and everything under it
bool BurstPart(RaycastHit hit, Vector3 direction, float force = -1);
void BurstAll(Vector3 point, float force = -1);
BodyRegion RegionOf(int part);
bool HasPart(int part);
bool IsFullyBurst { get; }
event Action<BodyRegion, Vector3> PartBurst;
event Action<Vector3> FullyBurst;
```

- **RegionOf** comes from `RagdollRig.Part.Joint`: Neck = Head (a part whose bone name contains "neck" is Torso); UpperArm, Elbow, Hand = arm; Thigh, Knee, Foot = leg; the root, Spine and Clavicle = Torso. Left or right comes from the part's bind position along `Rig.Left`.
- **BurstPart, in this order:** read the transform of the part and each live descendant; add the part's bone to `CollapsedBones` and bump the version; call `Ragdoll.RemovePart`; spawn the pieces; burst the blood once for the whole limb; raise `PartBurst`. Pieces take the enemy's own `CollisionGroup` so the body doesn't kick them away, and inherit the part's velocity. The world transform of a part is `SkinTransforms[bone] * world` (from the Animator while animated, from the Ragdoll while limp), reduced to rotation + translation.
- **Whole-body burst:** hide the gameobject only once the last part has gone. Parts burst in order of distance from the impact over `ChainTime`. Limit blood to 5 bursts (head, torso, limbs) at half amount: `BreakBursts` has a fixed number of slots and reuses the oldest.
- **After a whole-body burst the ragdoll is gone, so `ScenePhysics.Reconcile` would give the enemy its standing collider back.** Add "fully burst" to the same condition that already covers `Glass` and `Fracture`.
- **Never remove bodies while contacts are being read.** Queue the burst and run it from the same place as `ApplyPending`.
- `OnStop` restores everything: collapsed bones, visibility, removed parts, pieces.

**Fall rule** (all must hold): the ragdoll is limp; the contact is with something immovable (other mass = 0) that isn't a trigger; its normal points up (Z ≥ 0.5); `ImpactSpeed` ≥ FallBurstSpeed; **and** the root part was falling at 70% of FallBurstSpeed or more **before** the step. Record that speed in `BeforeStep`. The last condition stops a whipping hand, or a body punched into a wall, from setting it off.

**Verify (DismemberChecks):**
- Popping a forearm removes 2 parts (forearm and hand), collapses one bone, and spawns pieces.
- Popping the head leaves the body standing or limp as it was. The component doesn't decide defeat; the game script does.
- A limp body dropped from 12 m bursts completely. From 1.5 m it doesn't. Thrown sideways into a wall at 15 m/s it doesn't.
- After a full burst there is no collider, no visible mesh and no body left once DebrisLifetime has passed.
- Stop then Play restores a whole character.
- Settings survive save/load, and the component appears in Add Component.

---

## Phase 3: The game

New scripts go in `Engine/Content/Scripts/` and are registered in `ScriptRegistry`. Gameplay rules live here, not in the engine.

### 3.1 Fists
Create `Engine/Content/GameObjects/Fist/fist.obj` with a small generator, `Source/generate_fist.cs`, like the Vase and Head (`dotnet run generate_fist.cs`): a rounded glove with a thumb and a short forearm, about 0.32 m long, along +Y, Z up. Add it to `Content.mgcb` with tangent frames, `Assets`, and `ProjectReset.KeptPaths`, as was done for the Vase.

### 3.2 `PunchPlayerScript` (id `punch-player`)
- Copy movement, ground check and jump from `CollisionTestPlayerScript`. Leave out carry, throw and shove. Camera field of view about 65° vertical, near plane 0.1, mouse captured.
- **Fists:** spawn two `Fist` gameobjects without physics or shadows. Place them from the camera every frame, **after** the camera has moved, so they don't lag. Rest at about (±0.22 right, 0.45 forward, -0.22 up) m with a little walking bob. A light punch goes out in 0.09 s and back in 0.18 s. A heavy punch pulls back while held, then goes out in 0.12 s with a small camera dip. The left fist mirrors the right.
- **Hit test, once, when the fist is fully extended:** `RaycastBodyParts` along the view and four more rays 0.12 m around it, reach 2.2 m from the eyes. If the centre ray hits an enemy it wins, otherwise the nearest hit does.
- **Result:** call `PunchEnemyScript.TakePunch(hit, direction, heavy)` on the enemy that was hit. A Dynamic prop gets an impulse.
- **Feel:** a short hit-stop on a pop (hold the fist for 0.05 s; don't stop the whole game), a small camera kick, and a crosshair pulse.
- **Health** 100. An enemy hit takes 12 and shakes the camera. After 4 s without damage it recovers 8 per second. At 0: slow fade, then "R to try again". Falling off the roof costs 40 and puts the player back at the last safe spot.

### 3.3 `PunchEnemyScript` (id `punch-enemy`)
- States: Fighting, Staggered (0.35 s), Defeated. `TakePunch` applies the table in section 1 through `DismemberComponent`. Any live enemy that is hit also calls `Npc.Alert(player)`.
- **Going limp:** disable the NPC component, call `Ragdoll.Activate()`, then `AddImpulse(direction * mass * speed, point)`. Spread a torso launch over the hips and chest so the body flies instead of folding around one part.
- **Losing its footing:** while Fighting or Staggered, if a short ray down finds no ground for 0.35 s, go limp and keep the current velocity.
- **Attack:** the project has only a walking clip and a dance clip, so the attack has to read without an animation. On `OnNpcAttack`, wait 0.35 s as a wind-up (stop, lean back, play a grunt), then lunge 0.6 m. It only hurts if the player is still within 1.9 m and in front. With one arm it deals half damage; with none it switches `Npc.Reaction` to Flee. Set the component's own `AttackForce` to about 0 so the shove doesn't come before the wind-up.
- Never leave an enemy without a playing clip: the bind pose is a T-pose. When it stands still, play Walking at 0.25 speed.
- Raise one `Defeated` event per enemy (with the reason: head, leg, knockout, fall). `Destroy` it 10 s later, or `DebrisLifetime` + 1 s after a full burst.
- Animator speed follows the actual movement speed, so the feet don't slide much.

### 3.4 `PunchGameScript` (id `punch-game`)
- On an empty manager gameobject. Waves of **3, 5 and 7** enemies, spawned with `Instantiate("PunchEnemy", ...)` at the `Enemy Spawn 1..4` markers furthest from the player, 0.8 s apart. **At most 7 alive.** The next wave starts 3 s after the last enemy is defeated.
- Score: limb 50, head 150, knockout 100, **fall burst 300**. Every further defeat within 4 s raises the multiplier (up to ×4).
- Win screen after wave 3 with score, limbs popped and falls. `R` calls `GameFlow.ReloadScene()`.

### 3.5 Prefab, HUD and sound
- `Content/Prefabs/PunchEnemy.prefab`: the setup from spike 1.5 plus Dismemberment and the enemy script. NPC: Walk 2, Run 4, Sight 40, Field of View 360, **Attack Range 1.8** (it measures between origins, and the player's is 1 m up while the enemy's is at its feet), Cooldown 1.4. Vary tint and speed slightly when spawning.
- HUD `Content/UI/PunchGame.xml` + `.css`: crosshair, health bar, wave and enemies left, score with multiplier, and a short centre message ("HEAD POPPED", "LONG WAY DOWN"). Start from the CollisionTest HUD.
- Sounds made by a script, like `Tools/Scripts/generate_audio_test_sounds.py`: whoosh ×2, thud ×2, wet pop ×3, big burst, grunt. Put them in `Content/Audio/Punch/`; `Engine.csproj` already ships `Content/Audio`. Play them with `PlayRandomSoundAt`.

### 3.6 The scene
Write a generator, `Tools/Scripts/generate_punch_scene.py`, so the layout can be tuned and rebuilt. Remember that a Cube's Scale is **half** its size.

- **Roof:** 26 × 26 m, its top at **Z = 12**. A 12 m fall lands at about 15 m/s, well over the limit.
- **Edges:** a 0.5 m parapet around the roof with four gaps 5 m wide, one per side, marked with yellow paint. Enemies can be launched over the parapet, or shoved through a gap.
- **Street:** 70 × 70 m at Z = 0, static, so bodies land where the player can look down and see it. A few cars or crates as boxes.
- **Low drop:** a 1.5 m high plant platform on the roof with a ramp. Falling from it must **not** burst anyone.
- **Cover:** two air-conditioning units and a stairwell hut, placed so that NPC paths stay at least 1 m wide.
- **Warm-up:** three enemies with their NPC component off stand near the start, before wave 1. They are the tutorial ("Aim for the limbs", "Heavy punch the chest") and the fixed set-up for testing.
- **Light:** low evening sun with shadows, light haze, two warm lamps at the hut. Every surface pale enough for the blood to show.
- Pause Menu script on the player. Add the scene to `System/SceneList.json` after BreakableTest.

**Verify:** `PunchGameChecks.cs` loads the scene and prefab and checks: every script id resolves, the enemy has all six components, the roof is at least 8 m above the street, the platform drop is under 3 m, the spawn markers are on the roof, and the scene is in the list. Rule checks without graphics: one test per row of the table in section 1.

---

## Phase 4: Play it and tune it

1. Build, then run all component checks, with and without `--graphics`. `ISSUES.md` lists a `--graphics` failure in `PauseChecks` that was there before this work; report it, don't count it as new.
2. Use the **Player** agent or the `run-obsidian` skill to play all three waves, and capture: a head pop, an arm pop on an enemy that keeps fighting, a leg pop, a torso launch off the roof, and the burst on the street.
3. **Performance:** note the frame time with 7 enemies walking (skinning runs on the CPU), during one full burst, and with three bursts within a second. Target: no single frame over 33 ms on the development PC. If a burst spikes, check that the GPU buffer cache from 2.2 is used, then lower PiecesPerPart for falls. If walking is too slow, lower the number alive at once.
4. **Debris budget:** a full burst is about 18 × 4 = 72 pieces, and the whole scene keeps 200. Three at once drop the oldest pieces early. That is expected; don't raise the limit without measuring.
5. **[HUMAN]** Play it. Is the punch satisfying, is it clear what pops and what launches, is the amount of blood right?

Likely tuning values: BreakForce, the heavy punch's launch speed and lift, FallBurstSpeed, reach, and the number of enemies.

## Phase 5: Documentation

- New `Docs/markdown/Dismemberment.md`: set-up, settings, script API, limits. Link it from `Ragdoll_Physics.md` and `Breakables.md`.
- Update `NPC_Navigation.md` (ModelYaw), the input doc (mouse capture), `Engine_Wiring.md`, `Repo_Map.md`, and `Recipes.md` ("Make a character's limbs explode").
- `CHANGELOG.md` signed "- Claude", a MINOR version bump in `README.md` for the engine (and the editor if the Inspector changed), and `ISSUES.md` for anything left open.

## Order, risk and fallback

| Risk | What to do |
|---|---|
| A 0.1 near plane breaks an effect | It is per camera, so only this scene is affected. Try 0.2, move the fists out to 0.55 m, and log the effect in `ISSUES.md`. |
| Y Bot's mesh cuts badly (overlapping shells) | Keep the pieces that work. For a part that yields fewer than 2, use a capsule along the bone as its fracture mesh, in the interior colour. |
| Removing ragdoll parts upsets the solver | Queue every removal until after the step, and remove joints before bodies. |
| Animated limbs push the player about | `CollideWhileAnimated` from spike 1.5. |
| The attack is hard to read without an animation | Optional **[HUMAN]**: download Mixamo "Punching" and "Idle" clips for the Y Bot and add them as Animator Actions. The game must work without them. |

Phases 1 and 2 are useful on their own. If time runs out, stop after Phase 2 and add a Dismemberment dummy to `BreakableTest.obsc` as its sample.

**Out of scope:** enemies getting up again, wounds that stay on the skin, blood decals on walls, multiplayer, gamepad rumble, more than one level.

## Definition of done

From the scene list, a player can start the game and punch off a head, an arm and a leg, each time seeing that exact part burst into pieces. A one-armed enemy keeps fighting. A heavy chest punch sends a ragdoll over the edge, and **every body part explodes when it hits the street**, while the same enemy knocked off the 1.5 m platform only flops. All three waves can be won. It works in Anvil's Play mode and in the standalone build, Stop restores the scene, all checks pass, and BreakableTest, AnimationTest and NpcTest behave as before.

---
---

# Part B: Demolition (added 2026-12-21)

> Part A (phases 1–5) is the punching game and is mostly built; see `PROGRESS.md`. Part B adds buildings that can be smashed to pieces and that **collapse when what holds them up is gone**. The rules at the top of this document still apply.

## B1. What it should feel like

- **Punch a wall and a hole appears there**, in the shape of the hit, with chunks and dust. Walk through the hole.
- **Cut something off and it falls** as a solid piece that keeps its shape, tumbles, and breaks up when it lands.
- **Knock out a pillar and the building comes down.** The remaining pillars take the extra load, creak and dust for a moment, then give way. Everything above drops.
- **It ties into the fight.** Enemies standing on the building fall with it and explode on landing (Part A's fall rule). Falling chunks crush enemies and hurt the player. An enemy punched hard enough goes through a thin wall.

### Design decisions (do not reopen)

| Decision | Choice | Why |
|---|---|---|
| How things break | **Small voxels**, 0.2 m by default, in one grid per building | A hole can appear anywhere, any number of times. The Voronoi fracture used for vases and limbs is fixed when Play starts, so it can't do that. |
| Relation to the Voxel World | Reuse its mesher, blocks, textures and vertex format. **Don't** reuse `VoxelWorld` / `VoxelSystem` | That system is one axis-aligned, static grid per scene. Buildings need many grids that can rotate and fall. |
| Why buildings collapse | **Connectivity plus a load check** | Teardown itself mainly checks whether a piece is still connected, so a building there can stand on a sliver. "One pillar brings it down" needs weight and strength. |
| Load check | Fast rules per horizontal slice (B4), not a stress simulation | Cheap, predictable, and a level designer can tune it. |
| Falling pieces | One rigid body per piece, its collider made of merged boxes | Hollow rooms stay hollow. A convex hull would fill them. |
| Look | Blocky, like Teardown | It follows from the choice above. Textures repeat per metre, not per voxel, so walls still look like walls. |

### Facts from the code that shape this

- `VoxelMesher.Build` takes a `VoxelWorld`, writes **world-space** vertices, repeats the texture once per block, and never draws the underside (`z < 0` counts as solid). All four must become options.
- `PhysicsSystem` only creates boxes, convex hulls and triangle meshes. There are **no compounds**. `RemoveStatic` / `RemoveDynamic` call `Shapes.RemoveAndDispose`, which would leak a compound's children: compounds need `RecursivelyRemoveAndDispose`.
- `ScenePhysics.UpdateTouches` skips contacts where both bodies have the same owner (`a == b`) or no owner. A fallen piece hitting its **own** building is exactly that case.
- `ScenePhysics.MassOf` returns 0 ("immovable") for bodies it doesn't know. Falling chunks must report their real mass, or the punch game would treat them as ground.
- `NavGrid` finds obstacles through `BasicEntity.StaticBody` and casts **down from above, keeping only the top surface**. So NPCs can walk on a roof or around a house, **but not inside one**.
- `PhysicsSystem._threadDispatcher` is null: physics runs on one thread, and `ContactRecorder` isn't written for several.
- `DebrisPieces` keeps 200 small pieces for the whole scene, shared with limbs and vases.

---

## Phase 6: Destructible structures (engine)

New code goes in `Engine/Destruction/`. Everything that is only maths must work without graphics, so it can be tested.

### 6.0 Close Part A first
Do the open play-through and performance check from phase 4, and write the frame times in `PROGRESS.md`. Demolition is the heaviest feature in the scene, and without a baseline nobody can tell what it costs.

### 6.1 The grid and its materials
- `VoxelGrid`: size X/Y/Z, voxel size (0.1–0.5 m, default 0.2), one byte per cell, 32³ chunks with dirty flags, `Version`. Local space, with its origin at the gameobject. At most 2 million cells.
- `StructureMaterials`: a table keyed by `VoxelBlock`. **Append** Concrete, Plaster, Metal and RoofTile to that enum (its numbers are saved, never renumber) with surfaces and textures. Update `VoxelBlocks.Count`, `SurfaceCount` and the name and colour tables.

| Material | Toughness (power needed to break) | Density kg/m³ | Crush strength | Hang strength | Longest unsupported span |
|---|---|---|---|---|---|
| Plaster | 1 | 900 | 0.3 MPa | 0.1 MPa | 1.0 m |
| Wood / Planks | 2 | 600 | 1.0 MPa | 0.6 MPa | 3.0 m |
| RoofTile | 1.5 | 1400 | 0.4 MPa | 0.1 MPa | 1.5 m |
| Brick | 3 | 1800 | 0.9 MPa | 0.15 MPa | 1.5 m |
| Concrete | 4 | 2400 | 1.6 MPa | 0.5 MPa | 3.5 m |
| Metal | 8 | 7800 | 12 MPa | 8 MPa | 8 m |

These are game values, far weaker than the real materials, so that buildings are close to their limit. Keep them in one table; phase 8 tunes them.

### 6.2 Mesher for any grid
Put a small `IVoxelSource` (size, `GetBlock`, voxel size, origin) under `VoxelMesher`, with options for local-space output, texture repeats per metre, and drawing the underside. Use a generic struct constraint so the inner loop has no interface calls.
**Verify:** `VoxelChecks` passes unchanged, and `VoxelTest.obsc` looks the same and builds within 10% of its old time.

### 6.3 Box colliders
- `BoxMerger`: greedily merges solid voxels into as few boxes as it can. A 6 × 3 × 0.2 m wall with a door should give fewer than 10.
- `PhysicsSystem`: `AddStaticCompound`, `AddDynamicCompound(boxes, mass per box, ...)` with BEPU's `BigCompound`, correct centre of mass and inertia, and correct removal (see the facts above).
- Standing structures get one static compound **per chunk**, so a hole only rebuilds the chunks it touches. Boxes are solid, so nothing falls through as it could with one-sided triangle meshes.
- If a falling piece needs more than 256 boxes, merge at half resolution. If it still does, use its convex hull.

**Verify:** a box dropped on a compound floor rests on it. A ball passes through a window hole and is stopped by the wall beside it. An L-shaped body balances where its centre of mass says. Creating and removing 1000 compounds doesn't grow the buffer pool.

### 6.4 Structure files
`.structure` JSON in `Content/Structures/`, built from operations in metres and applied in order:

```jsonc
{ "version": 1, "voxelSize": 0.2, "size": [10, 10, 10],
  "ops": [
    { "op": "box",    "min": [0,0,3.0], "max": [10,10,3.4], "material": "Concrete" },
    { "op": "walls",  "min": [0,0,3.4], "max": [10,10,6.4], "thickness": 0.2, "material": "Brick" },
    { "op": "clear",  "min": [4,-0.1,3.4], "max": [5.2,0.3,5.6] },
    { "op": "gable",  "min": [0,0,6.4], "max": [10,10,9], "thickness": 0.2, "axis": "x", "material": "RoofTile" },
    { "op": "repeat", "offset": [0,0,3.4], "count": 2, "ops": [ /* ... */ ] } ] }
```

Report every error with its JSON path. Ship the files like `.prefab` files. Also support a second source, **From Model**: fill the gameobject's own closed mesh with voxels of one material (inside/outside by counting ray crossings), so existing crates, huts and walls can be made destructible without writing a file.

### 6.5 The Destructible component
Type id `destructible`, shown as **Destructible**; follow `Docs/Agent/Adding_Components.md`. Settings:

| Setting | Default | |
|---|---|---|
| Source | Structure file | or From Model |
| Structure / Material / VoxelSize | | Which file, or how to fill the model |
| Anchor | Bottom | Bottom layer stands on the ground / None (a loose object) |
| Collapse | on | Off = connectivity only, like Teardown |
| StrengthScale | 1 | Scales crush and hang strength. **The level designer's main dial** |
| ToughnessScale | 1 | Scales the power needed to break it. 0 = can't be damaged |
| DustAmount | 1 | |

A `DestructibleSystem` runs beside `VoxelSystem` in `MainSceneLogic.UpdatePhysics` and owns meshes, colliders and falling pieces. The structure must also be visible and selectable **while editing**: use the gameobject's id in the `TransformMatrix`, and set its bounds. Only Play changes it, and **Stop restores it**. Moving it in the editor moves its colliders. Refuse non-uniform scale and log why.

```csharp
int Damage(Vector3 point, float radius, float power, Vector3 direction);  // voxels removed
int Damage(RaycastHit hit, float radius, float power, Vector3 direction); // also works on a falling piece
event Action<Vector3, float> Damaged;     // point, volume in m3
event Action<Vector3, float> Collapsing;  // where it gives way, mass in kg
float Integrity { get; }                  // the worst load / strength right now, for HUDs and debugging
// ScriptBehaviour:
void Explode(Vector3 point, float radius, float power);  // every structure, body and ragdoll in range
```

- Power falls off towards the edge of the radius. Add a little noise per voxel so holes aren't perfect spheres.
- Removed voxels become at most 10 small `DebrisPieces` per hit, plus dust in the material's colour through `BreakBursts`.
- Give `RaycastHit` a reference to the piece that was hit, so a fallen chunk can be punched apart.

**Verify (`DestructionChecks.cs`):** damage removes only voxels within the radius and only materials the power can break. Only touched chunks rebuild. A capsule walks through a hole big enough for it. Save/load and Stop restore everything.

---

## Phase 7: Falling and collapsing

After any damage, copy the grid's bytes and analyse the copy **on a worker thread**. If the grid's `Version` has changed when the answer arrives, throw it away and run again. Nothing may block the game thread for more than 2 ms.

### 7.1 Connectivity
Flood fill from the anchored voxels (6 neighbours). Whatever isn't reached has come loose. Loose groups of fewer than 8 voxels become debris; larger ones become falling pieces.

### 7.2 Load check
1. **Slices.** In every horizontal layer, each connected patch of voxels is one *section*. A pillar is a stack of small sections; a floor slab is one large one. Two sections in neighbouring layers touch where their cells overlap, and the **contact area** is that overlap.
2. **Direction.** Find every section's distance to the anchors through those contacts. A section passes its load (its own weight plus what it carries) to the touching sections that are **nearer to the anchors**, split by contact area. This has no loops, and it also handles things that hang from above.
3. **Three ways to fail:**
   - **Crush / tear:** load ÷ contact area is more than the crush strength (held from below) or the hang strength (held from above). Use the weakest material in the contact.
   - **Span:** cells of a section that are further from any supported cell, measured along the section, than their material's longest span break off. This drops the corner of a floor whose pillar has gone.
   - **Balance:** the centre of mass of everything a section carries lies outside the convex hull of its contacts. The part above that section comes loose and topples.
4. **Give way over time.** A failing section first creaks and drips dust for 0.3–1.0 s (random per section, shorter the more overloaded it is). Then its contact layers over about 0.4 m turn to debris, and the check runs again. This is what makes the collapse travel through the building instead of happening at once. At most one check per 0.1 s per structure.

**Worked example, and the main test.** A 10 × 10 m building weighs about 350 t (3.4 MN) and stands on four 0.8 × 0.8 m concrete pillars, 2.56 m² in all. That is 1.33 MPa against a strength of 1.6: it stands. With one pillar gone, the other three carry 1.77 MPa: all three give way and the building comes down.

*Known simplification:* load is shared by area, not by leverage. The balance rule covers the obvious cases. Don't build a finite-element solver.

**Verify (no graphics):**
- The example above: the intact building stands for 60 s; removing any one pillar brings it down; with `StrengthScale` 2 it survives losing one.
- Cutting a pillar thinner step by step fails at the expected area.
- A shelf held at one end breaks beyond its span. A table on four legs topples when two legs on the same side go.
- A lamp hanging from a ceiling is fine, and falls when the ceiling around it is removed.
- **Every structure we ship stands untouched for 60 s.** Run this for each `.structure` file in Content, always.
- 1 million cells are analysed in under 50 ms on the worker.

### 7.3 Falling pieces
- A piece gets its own trimmed `VoxelGrid`, mesh, box compound, and a mass from its materials. Build all of that on the worker, then swap on the game thread **in one frame**: remove the voxels from the building and show the piece in the same place. Until then the building stays as it was, so there is never a gap or a double image.
- Pieces inherit velocity when they split off something that is moving.
- **Contacts:** register pieces with `ScenePhysics` so that `MassOf` returns their real mass, and handle them **before** the `a == b` check.
- **Breaking on impact:** above 4 m/s, damage both sides at the contact, with radius and power from the impact energy (radius at most 1.5 m). A piece larger than 1.5 m also splits into 3–8 parts by nearest random point, at most twice in its life. Queue it until after the step, as `ApplyPending` does.
- **Limits:** 64 falling pieces and 4000 collider boxes in the scene. Over that, the smallest and oldest sleeping pieces fade out first, never one within 3 m of the player. Large rubble stays for the whole session, since sleeping bodies cost almost nothing.

**Verify:** a cut-off balcony falls and lands in one piece from 1 m, and in several from 8 m. Total voxels = standing + falling + turned to debris. No piece starts inside another body. Bodies resting on a sleeping piece wake when it is damaged.

### 7.4 People and navigation
- **Crushing:** a piece hitting a ragdoll part with at least 150 kg·m/s at 3 m/s or more makes the enemy limp and pops that part; from 1500 kg·m/s the whole body explodes. For the player: 1 damage per 40 kg·m/s, at most 60 per hit, once every 0.5 s.
- **Landing on rubble:** Part A's fall rule only accepts something immovable (`otherMass > 0` returns early in `DismemberComponent.OnContact`). Let it also accept a falling piece much heavier than the body, so an enemy who lands on rubble still explodes.
- **Bodies through walls:** a limp enemy hitting a structure at 6 m/s or more damages it: radius 0.4 m, power 2. That breaks plaster and wood, not brick.
- **Navigation:** count destructibles as obstacles in `NavGrid.IsObstacle`, and include their `Version` in `Navigation.Signature`. A full rebuild on every punch would stutter, so add `NavGrid.RebuildRegion(bounds)` (recast that area, relabel regions) and call it once a structure has been quiet for 1 s. Its rays must also hit **large sleeping pieces**, so NPCs walk around rubble.
- An enemy whose floor disappears already goes limp through Part A's "loses its footing" rule. Check that it also works on a floor that is falling with it.

**Verify:** NPCs path through a new gap in a wall and around rubble. Enemies on a collapsing roof all go limp and explode on the street.

---

## Phase 8: In the game

### 8.1 Punching structures
In `PunchPlayerScript.HitTest`, when the hit has a Destructible: a **light** punch does radius 0.3 m at power 2 (plaster, wood, tiles), a **heavy** punch radius 0.5 m at power 4 (brick and concrete too). Metal can't be punched. Enemies in reach still win over the wall behind them. Add impact sounds per material and extend `generate_punch_sounds.py` with crumble, wood crack, creak and a long collapse rumble. Shake the camera by mass and distance on `Collapsing`.

One 0.8 m pillar should take about 4–6 heavy punches. Tune radius and power to reach that, not the pillar.

### 8.2 The test scene
`Content/Scenes/DemolitionTest.obsc`, from `Tools/Scripts/generate_demolition_scene.py`, with the Part A player and no enemies: a brick wall, a wooden shed, **a house** (two rooms, windows, pitched roof), a shelf, a table on four legs, a balcony, and **the pillar building** from 7.2. Keys: **E** explodes what you look at, **R** reloads, **F3** shows the load check: sections coloured green to red by load ÷ strength. Build that view early, because tuning without it is guesswork.

### 8.3 The level
Leave the rooftop level's rules alone; it already works. In `PunchTest.obsc` only make the stairwell hut, the parapets and the plant platform destructible, so enemies can be punched through the parapet.

Add a second level, `Content/Scenes/PunchDemolition.obsc`, at street level (about 60 × 60 m):
- **The house** from 8.2, open for the player. NPCs go around it (see the navigation fact in B1).
- **The pillar building:** 3 floors on four pillars, its ground floor open on all sides. Two or three enemies stand on its roof, 10 m up. Bringing it down is the best way to deal with them.
- **A water tower** on four wooden legs beside the spawn area.
- The Part A waves, with 5 enemies alive at most. New scores: building brought down 500, and each enemy lost in a collapse 300 through the existing fall burst.
- `PunchPlayerScript` treats going below the roof as falling off. Make that height and its penalty script fields, and turn it off here.
- If the player is buried or caught in a collapse, damage applies as in 7.4. If they are stuck inside rubble for 2 s, move them to the nearest free ground.

Add both scenes to `System/SceneList.json`, with a scene check for each like `PunchGameChecks`.

### 8.5 Effects: shake, dust, sound and warning (added 2026-12-21)
Make destruction feel big. Everything here is cosmetic: it never changes what collapses, and each part has an option to turn it off (`EffectsScale` on the Destructible component, 0 = none, and a per-script field on the player for the shake).

1. **Ground shake.** The player's camera shake (`PunchPlayerScript._shake`, one value 0..1) gets a public `AddShake(float amount)`. `DestructibleSystem.Collapsing(point, mass)` already reports where and how heavy. Shake = `clamp(mass / 200 t, 0.2, 1) * (1 - distance / 40 m)`, none beyond 40 m, a low rumble in the camera (slow roll, not only random jitter) for 1.5–3 s. A piece landing (impact energy above a threshold, from `DestructibleSystem`'s impact queue) gives a short thump: same formula, 0.4 s, range 15 m. Also shake the **physics**: props and crates within 6 m of a landing piece get a small upward impulse so they hop.
2. **The warning before a collapse.** The plan promised creaking. When the load check finds failures but the pieces have not let go yet (the `PendingFailure` delay in `DestructibleStructure`), play a creak loop at the structure, drop small dust and 2–5 debris cubes from the overloaded sections every 0.2 s, and shake the camera very lightly (0.1) while the player is within 25 m. The player must have 1–3 s to run (check the delay is that long; lengthen it, do not shorten the warning).
3. **Dust.** (a) A collapse sends a large dust cloud rolling outwards at the base of the building, size from its footprint, lasting 6–10 s, plus a smaller cloud wherever a big piece lands. Use the existing `BreakBursts` dust (`DestructibleSystem.Dust`); cap the number of live clouds (e.g. 12) and merge clouds closer than 2 m. (b) Dust hangs in the air after the collapse: raise the fog density near the building for 8 s through the scene's fog/particle settings if one is available, else more long-lived dust particles. (c) A punch that digs concrete sends a puff and a few chips in the punch direction (already partly there: tune amounts by voxels removed).
4. **Sound** (extend `Tools/Scripts/generate_punch_sounds.py`, spatial through `PlayRandomSoundAt`): `crumble1..3.wav` (a hole punched in brick or concrete), `wood_crack1..2.wav`, `creak1..2.wav` (the warning), `collapse_rumble.wav` (3–5 s low rumble, 0.9 volume, heard from 80 m) and `rubble_thud1..3.wav` (a piece lands, pitch down for heavier pieces). Pick by material and mass from the `Damaged` and `Collapsing` events and the landing impacts. Voice limit: at most 6 destruction sounds at once; drop the quietest.
5. **Screen and feel.** A short white-grey flash (`#fade`-style overlay in `PunchGame.css`, opacity 0.25, 0.3 s) is **not** wanted; instead a brief **FOV kick** (+4° for 0.2 s) on a close collapse, and a **slow-motion beat**: 0.3 s at 0.5× time when a building starts to fall and the player is looking at it (within 60° of the view direction). Only if the time scale can be set from a script; if not, skip the slow-motion and write that in `PROGRESS.md`.
6. **Light touches.** A short-lived orange/white flash light is **not** used (no fire). Instead, loose small pieces get `DebrisPieces` fade-out after 10 s and the sleeping rubble stays (see 7.3). Birds or other life are out of scope.

**Verify:** a close collapse shakes and rumbles the camera, a far one (60 m) does not shake but is still heard; the warning gives the player at least 1 s before the first piece falls; dust clouds never exceed the cap; punching a pillar shows chips and puffs; turning `EffectsScale` to 0 removes the dust, shake and sounds without changing what falls. Add a headless check that `AddShake` falls off with distance and that effects never change the voxel counts. **[HUMAN]** Does the collapse feel heavy? Is the warning clear without being annoying?

### 8.4 Performance targets
Measure on the development PC and write the results in `PROGRESS.md`:

| Situation | Target |
|---|---|
| Level at rest, compared to Part A's baseline | at most +2 ms per frame |
| One heavy punch on a wall | no frame over 20 ms |
| The pillar building collapsing with 5 enemies alive | no frame over 50 ms, 30 fps or more on average |
| 30 s after the collapse | back to within 3 ms of "at rest" |

If a target is missed, in this order: fewer and larger pieces, lower box limits, 0.25 m voxels. Only then consider a BEPU thread dispatcher. That means making `ContactRecorder` thread-safe and re-running **every** physics check, so do it as a separate change.

**[HUMAN]** Play both levels. Does the collapse read as "I did that"? Is the warning before it long enough to run?

## Phase 9: Documentation
New `Docs/markdown/Destructible_Structures.md` (setup, file format, materials, how collapse works, script API, limits). Update `Voxel_World.md`, `NPC_Navigation.md`, `Dismemberment.md`, `Repo_Map.md`, `Recipes.md` ("Make a building that can collapse") and `Engine_Wiring.md`. Then `CHANGELOG.md`, `ISSUES.md`, and a MINOR version bump for the engine and the editor.

## Part B: risks

| Risk | What to do |
|---|---|
| Buildings fall down by themselves | The 60 s standing check for every shipped structure. Raise `StrengthScale` on that structure, not the material table. |
| They never fall, or need every pillar gone | Use the F3 view. An intact building should sit at 0.75–0.85 of its strength in its pillars. |
| A huge piece lands and jitters, or launches the player | Split it before it lands when it is heavier than 100 t. Cap the speed the solver may separate bodies at. |
| A stutter when a large piece breaks off | Everything heavy happens on the worker. The swap may upload at most 3 chunks per frame; delay the swap rather than exceed that. |
| Voxel walls look like toys next to the rest of the scene | Texture per metre first (6.2). Then 0.1 m voxels for the house only, if the targets allow it. |

**Safe stopping points:** after phase 6 there are walls you can punch holes in. After 7.1 and 7.3 there is Teardown-style destruction. 7.2 adds the collapse. Each is worth shipping on its own.

**Out of scope for Part B:** fire, water damage, bendable metal, tools and vehicles, breakable glass panes inside structures (place a Breakable Glass gameobject by hand), saving the damage, multiplayer, and NPCs inside buildings.

## Part B: definition of done

In `PunchDemolition.obsc` the player can punch a hole through the house wall and walk through it, and cut off part of the roof so that it falls and breaks. Knocking out **one pillar** makes the pillar building creak, give way and come down, and the enemies on its roof explode when they land. Nothing collapses untouched. The rubble stays, can be smashed further, and NPCs walk around it. Stop restores every building. It works in Anvil and in the standalone build, the targets in 8.4 are met, and every check from Part A, VoxelTest and BreakableTest still passes.
