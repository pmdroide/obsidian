# Model Editor

Anvil's **Model Editor** tab (Window > Model Editor) builds 3D models from simple shapes, without Blender. A model is
an `.omodel` file ([format](../Agent/Model_Authoring.md)); **Import as Asset** turns it into an ordinary model you can
place like any other. An assistant connected over [MCP](Editor_MCP.md) edits the same open document.

## Your first model in five minutes

1. Window > **Model Editor**. Start from a sample or template, or in the Assets panel right-click > **New Model...**.
2. Add a box from the shape palette. Drag its size handles (**R**) until it is a table top, about 1.2 x 0.7 x 0.05 m.
3. Add a cylinder, make it a 4 cm thick leg, and move it (**W**) under a corner. The 1.75 m figure and the grid help
   with scale.
4. With the leg selected, **Mirror X**, then **Mirror Y**: four legs that stay symmetrical.
5. Pick a material colour in the properties (or **Paint** it, below), then **Import as Asset** and **Place in Scene**.

To reopen a generated model later: Assets right-click > **Open in Model Editor**. Importing again updates it in place.

## Saving and loading

**New** in the picker starts a model with one cube. **Save** (Ctrl+S) writes the model to a `.omodel` file (it asks
where the first time) and **Load** opens one. A `*` after the name and on the tab means there is unsaved work. Importing
also keeps the work of a model that has no file yet. For an imported model, Save is **Save rig**.

## FBX and OBJ

**Export FBX** (beside Load) writes the open model for another program: meshes, UVs, materials, painted textures as
PNGs beside the file, the skeleton, weights and clips. Z up, metres.

**Load** also opens `.fbx` and `.obj`. The file becomes a new, unsaved model that is edited like any other: each mesh
and material is an `imported` part, the skeleton is its rig with the file's weights, the file's textures are an
**original** picture layer, and each clip plays from a file. The project is not changed until you import.

- **Size and direction** (model properties): type a **Height**, or **Turn** a model that came lying down.
- A part keeps the file's weights until you choose bones under **Follows**. **Use the file's weights** brings them back.
- A clip from a file shows a grey bar in the timeline. It plays, loops, renames and deletes as usual. **Edit keys**
  turns it into keys that follow the file within half a degree (up to 300 keys; the status says how far off).
- An OBJ says nothing about size: it is read as metres with Y up.
- An imported asset opened in the Model Editor has **Make editable**: a copy of it, with its `.rig`, as a new model.
  The asset and placed gameobjects stay as they are.

Not kept: normal maps, blend shapes, cameras, lights, and changes of a bone's length during a clip. Clips are read at
30 frames a second without easing curves. A Blender armature becomes an extra root bone, so clips shared with another
skeleton lose the hips' up and down. A file that names no textures takes pictures named `_BaseColor`, `_Roughness` or
`_Metallic` from its folder; the base colour only for materials that are white or grey. Export from an imported asset
(Rig mode) has no textures, a part using a `.mat` file exports its own colour, and an FBX dragged into Assets gets one
material. The exported files have been checked in Blender, not in Unity, Unreal or Autodesk programs.

## Points on the model

Press the dots button in the toolbar, or **V**, and the selected part shows its points on the model:

- **Lathe**: the profile. **Extrude**: the outline and holes, on the top face. **Sweep**: the path (orange) and the cross section at its start (blue). **Mesh**: every vertex.
- Drag a dot to move it (it snaps to the step; **Alt** turns snapping off), click a line to add one, **Delete** removes the chosen one. Removing a mesh vertex closes the gap it leaves.
- Profile, outline and cross-section dots move in their own flat plane, so turn the view to face it. Path and vertex dots move in the plane facing the camera: use the front, side and top views to place them exactly.
- Box, cylinder and the other fixed shapes have no points until converted: **Convert to mesh** in the part's properties gives it a dot on every corner. That bakes its sizes and formulas in and removes its paint layers; **Undo** brings the shape back. Round shapes have many corners, so lower **Segments** first.
- With a base or centre pivot the model can shift as its bounds change.

## Reference pictures

To model against a drawing or photo, press the picture button in the toolbar and choose a PNG (or JPG). It goes behind the model for the view the camera is on: front, side or top, one picture each, and the camera turns to that view. It starts as tall as the model (1.75 m for an empty one); set **Height**, **Across**, **Up** and **Opacity** in the same panel. The settings are kept in `%LOCALAPPDATA%\Anvil\ModelEditor\references.json`; the picture stays where it is on disk, so moving it loses it. From a free angle you see the picture of the nearest view.

## Mouse and keys

| Input | Does |
|---|---|
| Left click | Select a part (Ctrl adds) |
| Drag a handle | Move, rotate or size (Alt turns snapping off) |
| Right drag / middle drag / wheel | Orbit / pan / zoom |
| Double-click the background, **F** | Frame all / the selection |
| **W** / **E** / **R** | Move / rotate / size |
| Arrows, Shift+Up/Down | Nudge by the grid step; up and down in Z |
| Ctrl+Z / Ctrl+Y | Undo / redo |
| Ctrl+D, Ctrl+C / Ctrl+V | Duplicate, copy / paste |
| Delete, Esc | Delete, deselect |

The toolbar has Front, Side, Top and Iso views; grid, pivot, bounds, wireframe and normals overlays; and the move and
rotate snap steps.

## Panels

The part tree, property fields, parameter sliders (named numbers that parts refer to as `"=height"`), the profile
drawing for lathe and extrude shapes, issues from the builder, history with who changed what, and the JSON itself.
Unsaved documents are kept and offered again by **Recover unsaved**.

## Textures

A model can get its textures three ways: paint them here (below), generate a material from a photo or a description with
[Generated Materials](Generated_Materials.md) and assign it to the placed model, or
[import](Importing%20Structure.md) pictures made elsewhere.

## Painting

The **Paint** button switches to paint mode: the part tree gives way to the **layer list**, and the right side shows the
brush, the chosen layer and the texture settings. Try the **Painted chest** and **Pixel chest** templates.

- **Layers:** pick a part, then add a ready-made layer (Planks, Wood grain, Rust, Dirt, Worn edges, Outline...). The top
  of the list lies on top. Each row has a shown box, up, down and delete. **Whole material** edits the layers that every
  part of that material shares. A layer's numbers and colours are fields on the right.
- **Brush:** left-drag paints on the model; the first stroke makes a brush layer. With **Grid** on, **Flat texture** draws the mesh over the picture: orange lines are where the model is cut open, faint white lines are faces that stay joined. **Flat texture** shows the texture laid
  out instead, and you can paint there too. One stroke is one undo step.

| Input | In paint mode |
|---|---|
| **B** / **E** / **G** / **L** / **I** | Brush / eraser / fill a face / line / pick a colour |
| Alt + click | Pick a colour with any tool |
| **[** / **]** | Smaller / larger brush |
| **X** | Mirror strokes left/right |
| Right drag / middle drag / wheel | Orbit / pan / zoom |

- **Styles:** `default` is smooth and detailed. `pixel` gives big sharp pixels in a palette; the brush is whole pixels and
  the palette is the swatches. The style, density, dither and palette are under **Texture**.
- Ready-made layers and palettes are `Content/ModelSpecs/paint/layers.json` and `palettes.json`; add your own there.
- Painted pictures are kept as PNG files beside the unsaved document and are copied into the model on import.

The preview shows colour only: how rough or metallic a layer is shows once the model is in the scene.

## Rigging

**Rig** adds a skeleton, so the model can be animated, posed and used as a ragdoll. Start from the **Rigged figure**
template, or open your own model, press **Rig** and pick **Humanoid** (stand the figure in a T-pose, facing the front
view), **Four legs**, **Single chain** or **Single bone**.

- **Edit bones:** click a joint and drag it (or one of its arrows); what hangs below moves with it, **Shift** moves only
  the joint. With **Symmetry** on, the other side does the same. Add child, mirror, delete and rename are on the right.
- **Test pose:** drag a ring to turn a bone and see how the model bends. The pose is never saved. **Play walk** plays
  the engine's walk on a humanoid.
- **Show weights:** colours for the selected bone (red follows it fully).
- Click a part to say what it **Follows** (a helmet follows one bone: the head) and to add **Loops**, the extra rings a
  part needs to bend smoothly. With nothing selected: joint softness and Remove rig.
- **Place in Scene** selects the placed model: add an **Animator** (Source `GameObjects/Player/Walking`) or a
  **Ragdoll** in the Inspector. The sample scene is `Scenes/RigTest.obsc`.

## Animating

In Rig mode the clapperboard button (**Animate**, or **T** again) opens a timeline under the preview. Toolbar buttons
are icons: hover one to see its name.

- **+** makes a clip; for the humanoid rig there are also ready-made **Idle**, **Wave** and **Jump** clips, which are
  ordinary clips you can change. Name and length are the two boxes; **Loop** is the arrows button.
- Put the playhead somewhere (click or drag the ruler) and drag a ring on a bone. With **Auto key** on, that writes a
  key there (one drag is one undo step). With it off the change is only shown until **Key**. To move the whole body,
  select the root bone and drag its Move handles.
- Drag diamonds to retime (snaps to 0.05 s, 0.1 s with Shift), drag over empty rows to box select, drag the grey handle
  at the end to change the length. **ease** sets how the selected keys go to the next ones.
- Copy, paste at the playhead, and **paste mirrored** (to the other side). **Onion skin** shows the previous and next
  key as faint bones.
- Import the model and add an Animator: its clips play by name (`Animator.Play("Wave")` with an action of that name).
  An action with an empty source uses the Animator's source, so keep the Animator's source empty (the model itself)
  and give a shared clip such as Walking to the action that needs it, as `Scenes/RigTest.obsc` does.

### Posing with IK

In **Test pose** and **Animate**, a hand, a foot or the last bone of a chain (a tail) has Move handles: drag it and the
bones above follow. The purple knob points the elbow or knee. **E** turns the bone instead, **W** goes back to moving.

**P** (or the pin button) pins a hand or foot where it is: it stays there while you move the hips or turn the spine.
For a squat, pin both feet and drag the hips down. Pins are not saved. IK only sets ordinary bone rotations, so between
two keys a pinned foot can slide a little; put a key in the middle if it shows.

| Key in Animate | Does |
|---|---|
| **Space** / **K** | Play / key |
| **,** **.** | Previous / next key |
| Ctrl+C / Ctrl+V / Ctrl+Shift+V | Copy / paste / paste mirrored |
| **Delete** | Delete the selected keys |

| Key in Rig mode | Does |
|---|---|
| **T** | Edit bones / Test pose / Animate |
| **E** / **Delete** / **F2** | Add child bone / delete / rename |
| Arrows, Shift+Up/Down | Nudge the joint |
| **F**, Esc | Frame the bone, deselect |

## Rig a model from Blender or the web

Load (above) gives a model that can be changed freely. A model imported as an **asset** can also be rigged without
changing it: right-click it in **Assets** and pick **Open in Model
Editor**: it opens in Rig mode, with no parts and no painting.

1. Look at **Size and direction**. Pick which way is **Up** and type the **Height** in metres. **1.75 m figure** in the
   toolbar shows a person to compare with.
2. Pick a skeleton. It is fitted to the model's box, so check the shoulders, elbows, hips and knees and drag the joints
   that are off.
3. Try it in **Test pose** or with **Play walk**. A mesh in the list on the left can be told which bones it follows.
4. Press **Save rig** (where Import as Asset is). Placed gameobjects get the skeleton right away. If the size or
   direction changed and the model is placed, the editor says how many will change; press again to go ahead.

The rig is a `.rig` text file beside the imported model. It stays when a newer file of the same name is imported, and
is deleted with the model. If it no longer fits the meshes, the model loads without it (the Console says why).

An FBX that **brings its own skeleton** keeps it, and its clips. The bones are locked: you can pose them, add clips and
use IK. A model imported before this existed has lost its skeleton: right-click it and pick
**Re-import with Skeleton**.

## Limits

No sculpting or UV editing, no weight painting. For organic forms or baked detail use Blender.
