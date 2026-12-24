# Inverse Kinematics

The **Inverse Kinematics** component (`ik`) adjusts a skinned gameobject's pose during Play, on top of its Animator:
feet stand on the ground, a hand reaches for something, a head looks at it. It needs a playing
[Animator](Skeletal_Animation.md); without one it does nothing and says so once in the Console. It works with rigged
[Model Editor](Model_Editor.md) models and imported Mixamo characters.

Add it in the Inspector, then add goals with the three icon buttons.

| Goal | What it does |
|---|---|
| Feet | Each foot follows the ground under it (probed at the ankle, the toe and a little ahead of a swinging foot); the hips come down to the lower foot and the soles turn to the slope. A clip that puts the soles below their rest height, as a walk made for another character can, is lifted back up. |
| Reach | A hand, foot or chain tip (**Bone**, for example `RightHand`; the `mixamorig:` prefix may be left out) goes to the target. |
| Look At | The head (or **Bone**) turns to the target, the spine and neck taking part of the turn. |

| Setting | Meaning |
|---|---|
| Blend (s) | Time a change of weight takes. |
| Target | A gameobject's name, or `Camera`. |
| Weight | 0 = the clip's pose, 1 = fully on the goal. |
| Step (m) | Feet: how far above and below the gameobject's own floor the ground is looked for. |
| Sole (m) | Feet: lifts the feet, for a clip whose soles sink in. |
| Turn feet / Lower the hips | Feet: switch these parts off. |
| Max angle | Look At: furthest the head turns from the clip, in degrees. |
| Spine share | Look At: how much of the turn the spine and neck take. |

## The ground

Only colliders count: give floors, stairs and slopes a **Physics** component. Heights are measured from the
gameobject's own position, so the gameobject must itself move up the stairs (an NPC or a character controller does
that; the sample's walker casts a ray down). Where nothing is within **Step**, the clip's foot is left alone.

## Scripts

```csharp
var ik = GameObject.GetComponent<IkComponent>();
ik.SetTarget(0, doorHandle);   // a world position instead of the goal's Target
ik.SetWeight(0, 1);            // blended over Blend Time
ik.ClearTarget(0);
```

The number is the goal's place in the list. These changes are for Play only and are not saved.

## With other components

- A limp **Ragdoll** owns the pose; IK does not run.
- A goal on a collapsed or dismembered limb is skipped.
- Goals run as Feet, then Look At, then Reach, so turning the spine does not pull a hand off its target.

## Cost

Feet casts one ray per foot each frame. The bone work for 20 characters with Feet measured 0.15 ms in Release
(rays not counted).

## Sample

`Content/Scenes/RigTest.obsc`: a generated figure and the Y Bot walking over stairs and a slope, reaching a moving
ball, and looking at the camera.
