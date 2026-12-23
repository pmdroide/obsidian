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
- **Brush:** left-drag paints on the model; the first stroke makes a brush layer. **Flat texture** shows the texture laid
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

## Limits

No sculpting, UV editing or animation. For characters, organic forms or baked detail use Blender.
