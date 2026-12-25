# Map Editor

Anvil's **Map Editor** tab (Window > Map Editor) builds levels from a top-down plan beside the live 3D view: rooms,
doors, windows, stairs, terrain, paths, props, scatter, lights and zones. A map is an `.omap` file
([format](../Agent/Map_Authoring.md)) that belongs to one scene. The walls and floors are generated from it, so you
change the plan, not the meshes. An assistant connected over [MCP](Editor_MCP.md) edits the same map.

## Your first map in five minutes

1. Window > **Map Editor**, give a name and click a template (or **Add a map to this scene**).
2. **R** and drag a room. It sticks to its neighbours' walls.
3. **D** and click the shared wall for a door; click an outer wall for the way in. **N** for windows.
4. **A**, pick an asset, click to place. **L** for a light in each room.
5. Look at **Issues**, then save the scene (**Ctrl+S**). That writes the scene and `Content/Maps/<name>.omap`.

Props on a map are ordinary assets, including the ones you build and paint in the [Model Editor](Model_Editor.md).

## Tools

| Key | Tool | How |
|---|---|---|
| V | Select | Click, Ctrl+click or drag a box; drag to move; handles resize a room. Dragging a shared wall resizes both rooms. |
| R | Room | Drag a rectangle |
| W, F, P | Wall, floor, path | Click points, Enter or double-click to finish |
| D, N | Door, window (and Opening) | Click a wall |
| S | Stairs | Drag from the lower end to the upper end |
| A, C | Place, scatter | Pick assets; click, or drag an area |
| L, Z, O | Light, zone, spawn | Click or drag |

Wheel zooms, middle drag or Space+drag pans, **F** frames, Alt turns snapping off, arrows nudge, R with a selection
turns it, Ctrl+Z / Y / D / C / V, Delete, Esc.

The panels: **Properties** of the selection (or of the map), **Outline** (with lock: an assistant cannot change a
locked node), **Assets**, **Issues** (with one-click fixes for narrow doors and floating props), **History** and
**JSON**. The level box picks the floor you are working on; the one below shows in grey.

The camera button above the plan draws, under the mouse, the ground the game's camera would see if it looked there.
The inspector also has `anchor` (structures), `camera` (player spawns) and `scenery`, `roof`, `roofHeight` (rooms).
A structure placed here is anchored at its centre, so it lands where you clicked. Without the editor:
`Engine.exe --map <file>` (`Command_Line.md`).

## Working with the 3D view

Selection is shared. Moving or deleting a generated prop or light with the gizmo changes the map. Walls, floors and
terrain are changed on the plan: a viewport edit to them is put back. To make a prop an ordinary gameobject that the
map no longer touches, right-click it in the Hierarchy > **Detach from Map**. Components, tags, layers and names you
add to generated objects stay through later edits.

If the `.omap` of a scene is missing or broken, the scene loads without it and is not saved, so nothing is lost.

## Not there yet

Terrain brushes, typed dimensions, dragging the camera on the plan, "Play from here" and dragging from the Assets
panel onto the plan. Terrain is edited as features (hill, valley, ridge, flatten, noise) in Properties or JSON.
