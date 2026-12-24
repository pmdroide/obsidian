# Gameobject components in Anvil

Select a mesh gameobject and choose **Add Component > Audio** in the Inspector.
Drag a WAV, MP3, OGG or FLAC asset onto **Audio Clip**. Set volume, looping,
Play on Start, and 3D Spatial Audio. The component's Play and Stop buttons preview
the clip. Play on Start runs when entering Play mode; spatial emitters follow
their gameobject. Stopping Play, removing the component, disabling it, deleting
the gameobject, or changing scenes stops its audio.

Engine sound is enabled in Anvil by default. The speaker button in the viewport
toolbar mutes or enables both game playback and Inspector previews without
changing component volumes. The hosted engine keeps updating when focus moves
to editor controls, so sound and Play-mode behaviour continue while editing.

Components and their settings are saved in `.obsc` scenes. Existing scenes without
components remain compatible. Audio assets anywhere under `Engine/Content` are
copied into builds. Anvil also copies newly imported audio into its runtime
content directory on first playback, so assigning a new asset needs no rebuild.

**Animator** plays a skeletal clip on a skinned model in Play mode (Source, Clip, Speed, Loop,
In Place). See `Skeletal_Animation.md` and the `AnimationTest` sample scene.

**Inverse Kinematics** adjusts an animated skinned model in Play: feet on the ground, a hand reaching
for a gameobject, a head looking at it. It needs a playing Animator. See
[Inverse_Kinematics.md](Inverse_Kinematics.md).

**Ragdoll** gives a skinned model a rigid body per main bone. In Play they follow the animation until
the ragdoll goes limp: on start, when a body hits it faster than **Impact** m/s, or when a script calls
`Activate()`. It has **Mass** (the whole body, kg), **Friction** (joint stiffness) and **Active on Start**.
See [Ragdoll_Physics.md](Ragdoll_Physics.md).

**Cloth** simulates the gameobject's mesh as cloth in Play. Use it on the **Cloth** model, a subdivided
double-sided plane. **Pin** holds the top edge, its corners or the outline in place, following the
gameobject. With **Collisions** the cloth stays out of every Physics collider around it, and bodies push
it aside. It also has Mass, Stiffness, Bend, Damping, Friction, Thickness and Wind (a multiplier of the
scene's wind). See [Cloth.md](Cloth.md).

**Physics** has two contact options besides Body and Mass. **Is Trigger** makes the
collider overlap instead of collide: scripts get `OnTriggerEnter/Stay/Exit`, nothing is
pushed and raycasts pass through. A Static trigger uses the model's convex hull, so a body
fully inside still counts. **Freeze Rotation** (Dynamic only) stops contacts and impulses from
tipping or spinning the body, for characters and upright props.

**Interactable** marks a gameobject the player can use. It has a **Prompt** (the text a HUD
shows while aiming at it) and a **Range** in metres from the camera. A script finds it with
`FindInteractable(CameraRay, ...)` and uses it with `Interact(hit)`, which runs `OnInteract`
on the gameobject's own scripts. Rays only hit colliders, so add a Physics component too.
See [Collisions_and_Interaction.md](Collisions_and_Interaction.md) and the `CollisionTest`
sample scene.

**NPC** makes the gameobject a computer-controlled character in Play. It works best on a Dynamic capsule
with Freeze Rotation, and its +Y is its forward. It walks a navigation grid built from the scene's Static
colliders, going around walls, up ramps and never off ledges. While idle it stands, wanders or patrols
named gameobjects. It watches for its **Target** (the gameobject named `Player`) with a view cone,
hearing and line-of-sight rays. When it sees the target, it reacts: **Chase** (and shove it within
range), **Follow**, **Flee** or **Watch**. When it loses the target, it searches where it last saw it.
Its scripts get `OnTargetSpotted`, `OnTargetLost`, `OnNpcStateChanged` and `OnNpcAttack`. See
[NPC_Navigation.md](NPC_Navigation.md) and the `NpcTest` sample scene.

**LOD** (level of detail) draws simpler models as the camera moves away. Each level has a **Model** and
the camera distance it starts at; **Cull Distance** stops drawing the gameobject entirely (0 never culls).
It works in the editor and in Play, shadows included; physics and bounds keep the gameobject's own model.
See [Level_of_Detail.md](Level_of_Detail.md) and the `LodTest` sample scene.

## Roles and buoyancy

Every mesh gameobject has a **Role** under its name in the Inspector. **Default**
is an ordinary object. **Water** makes the object a water volume: the water fills
its XY footprint, from the top of its bounds downward without a floor. A Water
object builds no physics collider, so bodies can sink into it. With a Water
material, the surface follows the visible waves. Roles save by name in scenes;
older scenes load as Default. To add a role, add a value at the end of
`Engine/Entities/GameObjectRole.cs` and handle it where it matters. The Inspector
lists every value.

On a **Dynamic** Physics component, tick **Buoyancy** to float in Water objects
during Play. **Float** is the upward push when fully under water, relative to the
body's weight: 2 floats half-submerged and below 1 sinks. **Drag** slows motion
and spin in water. The body's bounds are sampled as a 3x3x3 grid, so a tilted body
rights itself and rides the swell.

## Adding another component type

**Script Behaviour** attaches a compiled C# behaviour with `Start()` and
`Update()` hooks. Select **Add Component > Script Behaviour**, keep **Spin
Example** selected, and press Play. See [Script behaviours](Script_Behaviours.md)
for the example and instructions for writing and registering your own scripts.

The **Material** component includes Standard and Water shaders. Select
**Add Component > Material**, then select **Water** in **Shader** for animated
water. Assign the **Water** role for water physics. See [Material component](Material_Component.md)
for surface controls and rendering details.

1. Derive from `Engine.Components.GameComponent`. Use public properties for saved
   settings and private fields or `[JsonIgnore]` for runtime state. Override
   `OnStart`, `OnUpdate`, `OnChanged`, and `OnStop` as needed.
2. Register the type with a stable ID and display name in `ComponentRegistry`.
   The registry handles creation, snapshots, cloning, and JSON persistence.
   Each gameobject supports one component of each registered type by default.
   Register with `allowMultiple: true` to support repeated attachments, as Script
   Behaviour does. Each attachment has a saved identity so its editor can change
   or remove it independently.
3. Derive its editor from `Anvil.Models.ComponentViewModel`, implement `Apply`,
   and use `Push` for edits. Register its factory in `ComponentEditorRegistry`.
4. Add a typed `DataTemplate` to the Inspector's component `ItemsControl` in
   `MainWindow.axaml`. The Add Component menu uses the registries automatically.

Bridge operations queue component edits onto the game thread and mark the scene
dirty. Snapshot reconciliation preserves editor instances and suppresses feedback
while copying settings. Component collection changes reconcile even while an
Inspector control has focus.

## Verification

Run `dotnet run --project Tests/Components/Components.csproj` for integration
checks covering the registry, editor synchronization, scene compatibility,
cloning, and lifecycle. Add `-- --audio` for muted native FMOD playback checks,
including live volume changes, 3D movement, stopping, and newly imported assets.
These audio checks use the project's existing FMOD native libraries and require
an audio device; they do not open the editor window.
