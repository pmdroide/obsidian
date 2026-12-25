# Destructible Structures

A **Destructible** component turns a gameobject into a building made of small voxels (0.2 m by default). Punches and blasts remove voxels, whatever gets cut off falls as a solid piece that breaks when it lands, and a building with **Collapse** on gives way when the parts holding it up are overloaded. Everything is built and drawn in the editor; only Play changes it, and Stop puts it back.

## Add one

1. Select a gameobject, **Add Component > Destructible**.
2. Pick a **Structure** (a `.structure` file in `Content/Structures`) or set **Source** to *FromModel* to fill the gameobject's own closed mesh with one **Material**.
3. The gameobject's origin is the structure's lowest corner; its scale is ignored (structures are in metres). Its own mesh is hidden while the structure is drawn.

| Setting | What it does |
| --- | --- |
| Anchor | *Bottom*: the bottom layer stands on the ground. *None*: a loose object that falls when Play starts. |
| Collapse | Off: only what is cut off falls. On: weight and strength matter too. |
| Strength Scale | Scales crush and hang strength. The main dial for when a building falls. |
| Toughness Scale | Scales the power needed to break a voxel; 0 = cannot be damaged. |
| Dust Amount | Scales the dust thrown when voxels break. |

## Structure files

JSON with `//` comments allowed. All positions are metres from the lowest corner and should be multiples of the voxel size.

```json
{ "version": 1, "voxelSize": 0.2, "size": [6, 0.4, 3],
  "ops": [
    { "op": "box",   "min": [0,0,0], "max": [6,0.4,3], "material": "Brick" },
    { "op": "clear", "min": [2.4,0,1.2], "max": [3.6,0.4,2.2] }
  ] }
```

Ops: `box`, `walls` (four sides, `thickness`), `clear` (air), `gable` (pitched shell plus end walls, `axis` x or y is the ridge), `repeat` (`offset`, `count`, `ops`). Errors are reported with a JSON path such as `$.ops[0].min`. Materials: Plaster, Wood, Planks, RoofTile, Brick, Concrete, Metal, Stone. Shipped examples: `brick_wall`, `shed`, `house`, `shelf`, `table`, `balcony`, `water_tower`, `pillar_building`.

## How much power breaks it

A voxel breaks when `power * (1 - d²/radius²) * noise` reaches the toughness of its block (times Toughness Scale),
where `d` is the distance from the hit to the voxel's **centre** and `noise` is 0.85 to 1.15. A hit on a face is at
least half a voxel from the nearest centre, so use a radius of at least 1.5 voxels (0.3 m at 0.2 m voxels): below
that even a strong hit can do nothing.

Power that surely breaks a voxel, hit in the middle of its face, 0.2 m voxels:

| Block | Toughness | radius 0.15 | 0.3 | 0.6 | 1 |
|---|---|---|---|---|---|
| Plaster | 1 | 2.2 | 1.4 | 1.3 | 1.2 |
| RoofTile | 1.5 | 3.2 | 2.0 | 1.9 | 1.8 |
| Wood | 2 | 4.3 | 2.7 | 2.5 | 2.4 |
| Brick | 3 | 6.4 | 4.0 | 3.7 | 3.6 |
| Concrete | 4 | 8.5 | 5.3 | 4.9 | 4.8 |
| Metal | 8 | 17.0 | 10.6 | 9.7 | 9.6 |

Stone is as Concrete. `TryDamage` says why nothing went (`TooWeak` with `PowerNeeded`, `Missed`, `Unbreakable`,
`NotReady`), and a command-line run prints it once per structure. `Health` is the share of voxels still standing;
`Integrity` is the worst load on what stands, not health.

A swing that casts a ray passes through the hole it made: damage around the point of contact instead
(`DamageAll` in scripts).

## How it collapses

A worker thread analyses a copy of the grid (every 0.1 s after a change):

1. **Connectivity**: voxels not connected to an anchored voxel are loose and become falling pieces (small groups become debris).
2. **Load check** (Collapse on), layer by layer: each connected patch of a layer ("section") carries the weight above it, routed to sections nearer the anchor. A section fails by **crush** (weight over footprint), **hang** (held only from above), **span** (unsupported length over the material's max span) or **balance** (centre of mass outside the support).
3. A failing section creaks and drops dust for 0.3-1.0 s, then gives way (its cells turn to debris; a span failure drops the whole piece). The check re-runs, so the collapse travels through the building.

Each material has toughness, density, crush, hang and max span values in `StructureMaterials.cs`.

## Falling pieces

A piece is a trimmed voxel grid with one dynamic compound body (up to 256 boxes). A hard landing (4 m/s or more) damages both the piece and what it hits; damaged pieces split into their connected parts, large ones break into 3-8 parts at most twice. Limits: 64 pieces and 4000 collider boxes in total (the oldest sleeping ones are removed first).

## Scripting

```csharp
var wall = GameObject.GetComponent<DestructibleComponent>();
wall.Damage(point, radius: 0.5f, power: 4f, direction);   // returns voxels removed
var result = wall.TryDamage(point, 0.3f, 5f, direction);  // Removed, Result, Block, PowerNeeded
Explode(point, 3f, 8f);                                    // ScriptBehaviour: structures + dynamic bodies
wall.Damaged += (point, volume) => { };
wall.Collapsing += (point, mass) => { };
```

Power: a light punch is 2, a heavy punch 4, a bomb 10. Metal needs more than 8. `Integrity` is the worst load/strength ratio (above 1 something is about to fail). `VoxelCount`, `PieceCount` and `Error` are read-only.

## Sample scene

`Scenes/DemolitionTest.obsc` (generated by `Tools/Scripts/generate_demolition_scene.py`): one of each structure. Left mouse punches (hold for heavy), **E** blows up what you look at, **V** switches first/third person, **R** reloads, hold **Space** to bunny hop (strafe in the air to gain speed), **F3** keeps the load numbers.

## Effects

`DestructibleSystem.Effects` (`DestructionEffects`) adds shake, sounds and dust, all cosmetic. A collapse shakes the world and rumbles, an overloaded place creaks and drops chips for 0.8-1.6 s before it gives way, a big piece landing thumps and makes props hop, and breaking voxels crumbles or cracks. The punch player shakes and kicks its field of view (`QuakeScale` on `punch-player`). Set `EffectsScale` on the Destructible to 0 to silence one structure; subscribe to `Effects.Shaken` for your own camera. Sounds: `Content/Audio/Destruction/` (generated by `generate_punch_sounds.py`).

## Limits

- Navigation sees structures through their colliders. The nav grid is rebuilt once a structure has been quiet for 1 s (a full rebuild), and resting pieces at least 0.5 m big block their footprint. NPCs still cannot walk inside buildings (the grid keeps only top surfaces).

The `PunchDemolition` scene (`generate_punch_demolition_scene.py`) puts the punch game on a street with a house, the pillar building (enemies on the roof) and a water tower. Waves alternate between the `PunchEnemy` and `PunchSkeleton` prefabs (`punch-game` > Enemy Prefab, names with commas between them).

It also has guns (`PunchGunScript`, on the player): **1** fists, **2** pistol, **3** shotgun, click to fire. Every shot has a
force (pistol 5, each of 9 shotgun pellets 2, fading past 6 m). It adds up per head, arm and leg until it reaches that
part's toughness (`PunchEnemyScript`: head 4, arm 8, leg 10, torso knockout 14) and the limb comes off. So the pistol takes
an arm with the second shot, a close shotgun blast at once, and a distant blast only wounds. Twice the toughness in one go
takes the whole limb from the shoulder or hip. The force values are script fields in the Inspector.
- Crushing people with falling pieces and limp bodies damaging structures are not done.
- *FromModel* ignores the entity's scale and fills a closed mesh only.
- Up to 2 million voxels per structure (`VoxelGrid.MaxCells`).
