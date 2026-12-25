# Make a character from reference pictures

How to turn a few pictures into a rigged, painted, animated character and put it in a game, without Blender. Follow the
steps in order; each ends with a check. The worked example is the purple skeleton of `PunchDemolition`: pictures in
`Docs/Research/ModelRecreation/`, script `Tools/Scripts/generate_skeleton_model.py`.

Use this for organic shapes. Crates, furniture and buildings are easier with the ordinary shapes in
[Model_Authoring.md](Model_Authoring.md), which also explains the `.omodel` format, painting, rigging and clips.

## Tools

| Tool | What it is for |
|---|---|
| `Tools/Scripts/omodel_sculpt.py` | Library: smooth shapes to watertight meshes, pixel-art paint, humanoid bones, writes the `.omodel`. Needs `numpy` |
| `Tools/Scripts/generate_skeleton_model.py` | A whole character made with it. Copy its patterns |
| `Tools/Scripts/model_look.py refs` | The references enlarged with a ruler, for measuring. Needs `Pillow` |
| `Tools/Scripts/model_look.py shots` | The imported model in the real renderer: front, side, back, close-up; `--walk` tests the rig |
| `Engine.exe --model` | Builds, previews and imports a spec without the editor |
| Anvil's Model Editor, or its MCP tools `models_*` | Later changes by hand: move parts, repaint, pose, clips |

Work in a scratch folder and only import when the preview looks right. In PowerShell, from the repo root:

```powershell
$t = "C:\path\to\scratch"
python Tools\Scripts\generate_NAME_model.py $t\NAME.omodel
Push-Location Engine\bin\Debug\net10.0-windows
.\Engine.exe --model $t\NAME.omodel --preview $t\sheet.png --import | Out-Host
Pop-Location
python Tools\Scripts\model_look.py shots NAME $t\look.png
```

Leave out `--import` to only look at it. Close Anvil before importing: both write `Content.mgcb`.

## 1. Measure the pictures

1. `model_look.py refs <folder> refs.png`, look at it, then `--crop x0,y0,x1,y1` on the head, torso, hands and feet. The
   ruler shows original picture pixels.
2. Decide the height (a person is 1.75-1.8 m) and get metres per pixel. In a bent pose, add up the lengths instead: head
   and torso + thigh + shin + foot.
3. A limb that points at the camera looks short. Combine two views: length = square root of dx² + dy² + dz².
4. Write down for each part: height of its top and bottom, width (front picture), depth (side picture), and joints.

Do this properly. Wrong proportions are the most visible mistake and the hardest to fix later.

**Check:** the lengths add up to the chosen height; the arms' span is about the height.

## 2. Sculpt in a T-pose

Ignore the pose in the pictures. Metres, Z up, soles on Z = 0, front facing **-Y**, the character's left is **+X**, arms
level along X with palms down, legs straight down. This starter runs as it is; change it into your character:

```python
import sys

import omodel_sculpt as o
from omodel_sculpt import Part, V, box, cone, ellipsoid, smax, smin

PALETTE = ["#0E1F0C", "#1C3A16", "#2C5A20", "#3E7A2C", "#54993B", "#76B955", "#CFE8A8"]      # dark to light
BASE = 4                                                                                    # the ordinary surface


def head(p):
    d = smin(ellipsoid(p - V(0, 0, 1.55), (0.15, 0.16, 0.17)), box(p - V(0, -0.06, 1.44), (0.09, 0.09, 0.06), 0.03), 0.05)
    return smax(d, -ellipsoid(p - V(0, -0.17, 1.56), (0.09, 0.05, 0.035)), 0.01)            # a slot for the eyes


def torso(p):
    d = smin(box(p - V(0, 0, 1.16), (0.17, 0.09, 0.18), 0.06), ellipsoid(p - V(0, 0, 0.90), (0.15, 0.10, 0.10)), 0.06)
    return smin(d, cone(p, V(0, 0, 1.30), V(0, 0, 1.46), 0.06, 0.055), 0.03)                # neck, reaches into the head


def arm(p):
    d = cone(p, V(0.19, 0, 1.28), V(0.44, 0, 1.28), 0.055, 0.045)
    return smin(d, cone(p, V(0.44, 0, 1.28), V(0.68, 0, 1.28), 0.045, 0.035), 0.01)


def hand(p):
    return smin(box(p - V(0.76, 0, 1.28), (0.10, 0.05, 0.026), 0.022), cone(p, V(0.72, -0.03, 1.28), V(0.79, -0.10, 1.27), 0.022, 0.016), 0.01)


def leg(p):
    return smin(cone(p, V(0.10, 0, 0.86), V(0.10, 0, 0.48), 0.065, 0.05), cone(p, V(0.10, 0, 0.48), V(0.10, 0.01, 0.10), 0.05, 0.04), 0.01)


def foot(p):
    d = smin(ellipsoid(p - V(0.10, 0.0, 0.06), (0.05, 0.08, 0.07)), ellipsoid(p - V(0.10, -0.12, 0.035), (0.055, 0.12, 0.04)), 0.03)
    return smax(d, -p[:, 2], 0.005)                                                         # flat sole


def face(side, a, b, column, row):
    """Two light eyes: a is metres to the right on that side, b is the height."""
    if side == "front" and abs(b - 1.56) < 0.018 and 0.02 < abs(a) < 0.06:
        return len(PALETTE) - 1
    return None


def bones(*names):
    return ["mixamorig:" + n for n in names]


PARTS = [
    Part("head", head, bones("Head"), (-0.2, -0.24, 1.3), (0.2, 0.22, 1.8), (0.018, 0.018, 0.018), detail=face),
    Part("torso", torso, bones("Hips", "Spine", "Spine1", "Spine2", "Neck"), (-0.24, -0.17, 0.72), (0.24, 0.17, 1.57), (0.022, 0.022, 0.022)),
    Part("arm", arm, bones("LeftArm", "LeftForeArm"), (0.08, -0.1, 1.18), (0.78, 0.1, 1.38), (0.022, 0.017, 0.017), mirror=True),
    Part("hand", hand, bones("LeftHand"), (0.6, -0.17, 1.2), (0.92, 0.1, 1.36), (0.015, 0.015, 0.012), mirror=True),
    Part("leg", leg, bones("LeftUpLeg", "LeftLeg", "LeftFoot"), (-0.03, -0.12, 0.0), (0.23, 0.12, 0.98), (0.018, 0.018, 0.024), mirror=True),
    Part("foot", foot, bones("LeftFoot"), (0.0, -0.3, -0.05), (0.2, 0.14, 0.18), (0.017, 0.018, 0.014), mirror=True),
]

# name, parent, joint, end (only for the last bone of a limb)
MIDDLE = [("Hips", None, (0, 0, 0.92), None), ("Spine", "Hips", (0, 0, 1.0), None), ("Spine1", "Spine", (0, 0, 1.08), None),
          ("Spine2", "Spine1", (0, 0, 1.18), None), ("Neck", "Spine2", (0, 0, 1.34), None), ("Head", "Neck", (0, 0, 1.40), (0, 0, 1.72))]
LEFT = [("LeftShoulder", "Spine2", (0.06, 0, 1.28), None), ("LeftArm", "LeftShoulder", (0.19, 0, 1.28), None),
        ("LeftForeArm", "LeftArm", (0.44, 0, 1.28), None), ("LeftHand", "LeftForeArm", (0.68, 0, 1.28), (0.86, 0, 1.28)),
        ("LeftUpLeg", "Hips", (0.10, 0, 0.86), None), ("LeftLeg", "LeftUpLeg", (0.10, 0, 0.48), None),
        ("LeftFoot", "LeftLeg", (0.10, 0.01, 0.10), (0.10, -0.22, 0.03))]

if __name__ == "__main__":
    o.write(sys.argv[1], "goblin", PARTS, o.humanoid(MIDDLE, LEFT), PALETTE, BASE)
```

Save it as `Tools/Scripts/generate_NAME_model.py`, so it finds the library.

The shapes, each a distance in metres that is negative inside:

| Call | Gives |
|---|---|
| `box(p - V(centre), (half x, y, z), r)` | box with edges rounded by `r` (smaller than every half size) |
| `ellipsoid(p - V(centre), (rx, ry, rz))` | egg |
| `cone(p, V(a), V(b), ra, rb)` | round-ended limb from a to b, thickness ra to rb |
| `polygon(x, y, points)` | flat outline; `smax(outline, abs(z) - half thickness, r)` makes it a slab (hands, feet) |
| `smin(a, b, k)` / `smax(a, -b, k)` | melt together / cut b out of a, over about `k` metres |
| `turn(p, V(centre), axis, degrees)` | use as `p` for a turned shape, already centred; axis 0, 1, 2 = X, Y, Z |

- **Symmetric parts** (skull, ribs): start with `q = p.copy(); q[:, 0] = np.abs(q[:, 0])` and model the left half.
- **One part per stiff piece or limb**, overlapping by a few centimetres. One part can cover a joint if its cells are small
  enough there: at least three rows of cells across the elbow or knee.
- **Cell size** sets detail and cost. A detail needs four cells. Use long cells along limbs and ribs, small ones across.
  Aim for 10 000-26 000 triangles; the skeleton has 26 216. Limits: 10 000 vertices per part, 1 MB per file.
- All parts share one material, so the import merges them into **one mesh**. Keep it that way.

**Check:** the build report says **0 open edges**, no floating parts and the expected size, and `sheet.png` matches the references. "The
mirrored copy shows its pixel art mirrored" is expected. Compare silhouettes first, details last.

## 3. Pixel-art texture

`write` paints it: grooves get dark pixels, the rest stays near `BASE` with a few odd pixels (`noise`, 0.2 calm to 0.4
busy; above that it looks like camouflage). For eyes, teeth, lines and patterns give the part a `detail` function that
returns a palette index for a pixel, or `None` to leave it.

- `a` runs to the right and `b` up **as seen from outside**: on `right` `a` is +Y, on `left` -Y, on `back` -X; on `top`
  `b` is +Y. Texture pixels are 1.56 cm at the default density of 64 per metre, so make details at least one pixel.
- A side of a part can be at most 64 x 64 pixels, so 1 m at density 64. Lower `density` for bigger parts.
- Colours look paler in the scene than in the palette. Choose them more saturated, and judge them in `shots`.

**Check:** `model_look.py shots NAME look.png` next to the references.

## 4. Rig

`humanoid` makes Mixamo-named bones, so every shared clip (`GameObjects/Player/Walking`) fits. Keep those names: ragdolls,
dismemberment and IK also recognise head, arms and legs by them.

- Put joints in the middle of the limb. The hips bone belongs at hip height: root motion is scaled by it.
- A part with one bone is stiff: use that for heads, hands, feet and armour. Hard feet on a toe bone curl like bananas, so
  bind them to the foot only and leave the toe bone out.
- A ragdoll part needs 16 vertices and 7 % of the model's size. Smaller ones join their parent, which is fine for necks.
- Place shoulder joints far enough out for the arm to hang down beside the ribs.

**Check:** `model_look.py shots NAME walk.png --walk`. Look at knees, elbows, shoulders and feet, and for parts that stay
behind.

## 5. Put it in a game

- **Enemy for the punch game:** a prefab with the model key and the components of `PunchEnemy`. See `skeleton_components`
  in `Tools/Scripts/generate_punch_scene.py`: leave out the `material` component (it would paint over the texture) and give
  `dismember` matching colours. Then add the prefab's name to **Enemy Prefab** of the Game Manager's `punch-game` script;
  several names with commas between them take turns.
- **Generated scenes:** `PunchTest` and `PunchDemolition` come from scripts. Before running one, compare its result with the
  scene file, so changes made in the editor are not lost. Change the script, not the `.obsc`.
- **Any scene:** a gameobject with the model key and an `animator` with `ClipSource` `GameObjects/Player/Walking`.
- **Choppy retro animation:** the Animator's **Frame Rate** (`"FrameRate": 8`). 0 is smooth.

**Check:** play the scene. To test without a player, copy the scene into the build output, shorten the wait or move the
spawn points there, capture with `--play --seconds N` (game time; `Docs/markdown/Command_Line.md`), and delete the copy. `--camera` does not work while a player script
moves the camera. When something looks wrong, run the original scene the same way first: it may always have done that.

## Traps

| Symptom | Cause |
|---|---|
| Holes or spikes near the camera in a capture | The capture camera cuts off everything nearer than 1 m. Not the model |
| "the shape reaches the edge of its box" | Widen `low` / `high`: two cells of space on every side |
| "no watertight grid found" | Two surfaces almost touch. Use smaller cells, or melt or separate them clearly |
| A thin piece is missing or has gaps | It is thinner than about two cells. Use smaller cells or a thicker shape |
| Ragged edge on an engraved panel | The cut is shallower than a cell, or its edge too sharp. Raise `k`, or paint the line instead |
| Changes made in the Model Editor are gone | The generator was run and imported again. After the first edit by hand, change only the `.omodel` |
| New checks do not run | `Engine.slnx` does not build the tests. Build `Tests/Components/Components.csproj` first |
| `--graphics` checks stop at `PauseChecks` | Known and unrelated; the checks after it do not run |
| Crash with two engines at once | Both were writing a new model's `.sdft`. Run one alone first |

## Finish

- Open the model once in Anvil's Model Editor: all parts are listed and it says watertight.
- No engine code changed: pictures are enough, no checks needed. Code changed: run the component checks.
- `CHANGELOG.md` (signed), the versions in `README.md`, and the docs of what you changed. Delete temporary scenes.
- Tell the user what you saw working and what you did not try.
