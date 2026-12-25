# Bone City: Implementation Plan

> **How to use this document.** Written for an implementing agent (Sonnet). Do the tasks **in order** and move on only when a task's **Verify** passes. Tick them off in `PROGRESS.md`. **[HUMAN]** = a person has to judge it. If a fact below is wrong, write down what you found, make the smallest change that fixes it, and carry on. Line numbers are from 2026-12-25.

> **This plan has two goals.** 1: a playable game level. 2: a test of Obsidian's own tools. For the second goal you write down **what would have made the work easier**, while you work, in `TOOL_FEEDBACK.md`, and tell the user at the end of every phase. The rules are in [section 3](#3-tool-feedback-required). A finished game with an empty feedback file is a half-finished job.

## 1. The game

One scene, `Content/Scenes/PunchDungeon.obsc`: a level in the style of Minecraft Dungeons, 5 to 8 minutes long, set in a **small ruined city at night**: streets, houses to go into, a market, a canal bridge, a plaza with a watchtower, the town hall. Fixed high camera, move with WASD, aim with the mouse. Fight through the streets against skeletons, open chests, find better guns, melee weapons and attachments, beat a boss, leave through the portal.

### What comes from where

| From | Mechanic | In this game |
|---|---|---|
| PunchTest | Limbs, heads and legs pop; the body goes limp | Every weapon. Point at a limb to hit that limb |
| PunchTest | Light and heavy punch, knock-back, ragdoll launch | Fists, and the heavy attack of every melee weapon |
| PunchTest | A long fall bursts the whole body | The bridge over the pit |
| PunchTest | Pick up and throw props, score multiplier | Crates and bones; score and combo on the HUD |
| PunchDemolition | Guns with force per limb | Twelve guns |
| PunchDemolition | Destructible buildings | The secret brick wall; the watchtower with archers on its roof |
| New | Dash, chests, rarity, attachments, ammo, inventory, armoured enemies, archers, boss | |

### Decisions already made (don't reopen)

- **Camera: fixed and high, north is up.** No first person. The old scenes keep theirs.
- **One damage number, called force.** Limb toughness is the enemy's health, as in `PunchEnemyScript`. No separate hit points; tougher enemies get **armour** that has to be used up first.
- **The old scenes must keep working.** New code goes in new `Dungeon*.cs` scripts. `PunchEnemyScript` is shared and only gets fields whose defaults change nothing.
- **Enemies exist only in the room being fought in**, at most 6 alive. Animated characters are the engine's most expensive thing.
- **The level is built in the Map Editor** (task 4.1), because the user wants that tool tested.
- **Houses you can enter have no roof.** The camera needs to see in, and NPC navigation only knows the topmost surface. Houses that are only scenery get a roof.

### Controls

| Input | Action |
|---|---|
| WASD / left stick | Move. W is up the screen |
| Mouse | Aim. The limb under the cursor is the target |
| Left mouse | Fire (hold for automatic guns) |
| Right mouse | Melee; hold 0.35 s and release for a heavy attack |
| Space | Dash: 4 m in 0.22 s, no damage during it, 1.2 s cooldown |
| 1 / 2, wheel | Gun 1 / gun 2 |
| R | Reload |
| E | Open a chest, take an item |
| F | Pick up / throw a prop |
| Q | Potion: heals 60, 20 s cooldown |
| G | Grenade tube, if fitted |
| Tab | Inventory (pauses). Restart is in the pause menu |

## 2. What was checked, and what bites

Checked on 2026-12-25 by building a prototype of the level and running it:

1. **A scene can be made from a hand-written `.omap` without the editor.** Add `"Map": {"Path": "Maps/BoneCity.omap", "Hash": ""}` to the `.obsc`. The engine compiles it on load. The blockout [`BoneCity.omap`](BoneCity.omap) next to this file loads with no errors ([picture](BoneCity.jpg)). In that picture the three `structure` buildings were placed as ordinary gameobjects, because of point 4.
2. **`Engine.exe --scene X --shot Y --play --frames N` runs the scripts**, so a scene can test itself. `--scene` takes absolute paths. Run it from `Engine/bin/Debug/net10.0-windows`, **one instance at a time** (two can crash writing the same file).
3. **The engine prints nothing when a scene or map fails.** The reason is only in `%LOCALAPPDATA%\Anvil\Logs\anvil-bridge.log`. Read its tail after every run.
4. **Bug: `structure` nodes in maps don't work.** `MapScene.Bounds` (`Engine/Maps/MapScene.cs:93`) wants `Structures/brick_wall.structure`, while the component made at line 225 wants `brick_wall`. Task 0.2 fixes it.
5. **A map `spawn` of kind `player` moves the scene's main camera to eye height there.** Don't put one in this map.
6. **"do not share a wall"** also appears when the rects do meet but `walls` leaves that side out. Cut doorways with `in` + `wall` instead of `between` where houses don't touch.
7. **The skeleton is not metallic.** Its metallic map is 0 everywhere. What looks like metal is roughness 0.55. The roughness is baked into `skeleton_Roughness.png`, so editing the `.omodel` in the build output does nothing: it has to be imported again. **Not proven yet: that 0.95 removes the whole sheen** (task 1.1 checks).
8. **Purple skeletons on a purple floor disappear.** Floors and walls are dark blue-grey; purple belongs to enemies.
9. Four fighting skeletons, one point light, 1080p, Debug: p95 8.0 ms on the RTX 3060 machine. The target is 16.7 ms.
10. `Explode` breaks structures and throws bodies, but **does not hurt enemies**. Loop over the enemies yourself (task 3.3).
11. `PunchEnemyScript` hurts the player with `FindScript<PunchPlayerScript>` (line 424). Another player script gets no damage until task 2.3.
12. New scripts must be registered in `Engine/Scripting/ScriptRegistry.cs`, one class per file with the file named after it.
13. Falling building pieces do not hurt characters. Enemies standing **on** a building do die when it falls.
14. `--import` writes to `Content.mgcb`. Close Anvil first.
15. **The game camera shows only about 20 m of street from left to right.** The first blockout had 30 m squares and looked like an empty field. Keep streets 8 m wide, squares at most 18 m, and at least two buildings in view everywhere.
16. **A building hides the ground behind it (north) for about 0.83 x its height.** 3 m houses hide 2.5 m, the 8.4 m watchtower 7 m. Leave that much free, or put nothing important there.
17. **Not tested: enemies going through doors.** Navigation takes the topmost surface, so the wall above an ordinary door should count as a wall. The blockout uses openings as high as the wall (3 m). Keep that wherever enemies have to pass.

## 3. Tool feedback (required)

The user is testing the engine through you. `TOOL_FEEDBACK.md` is a deliverable, equal to the game.

**While working.** Add an entry the moment something costs you time, not at the end from memory. Triggers: a second attempt at anything; a workaround; reading engine source because the docs didn't say; a silent failure; a number found by trial and error; the same boilerplate for the third time; a script written because a tool couldn't do it. Good experiences count too: note what worked first time.

**At the end of every phase**, tell the user in chat, in at most six lines:

> **What would have made phase N easier:** the one or two biggest, each with the concrete change (tool, option, doc line) and what it would have saved.

**Don't fix tools on the way**, or the test measures nothing. Exceptions: this plan's task 0.2, and a problem that blocks a task and takes 30 lines or fewer. Log those as well. Bugs also go in `ISSUES.md`.

**Use the real tools.** Each has to be used for real at least once. If one can't be used, say why; that is feedback too.

| Tool | Where |
|---|---|
| Model Editor or `models_*` MCP tools | 1.2: make one weapon with them, not with the script |
| `.omodel` + `Engine.exe --model` | 1.1 to 1.4 |
| `omodel_sculpt.py` | 1.1 |
| Pixel painting, rig preset, clips | 1.3, 1.4 |
| **Map Editor**, by hand or through its `maps_*` MCP tools | 4.1: **the whole city is built with it** |
| `Engine.exe --shot --play` | Everywhere |
| Prefabs | 2.3 |
| NPC, Ragdoll, Dismemberment, Destructible, Particle System, Interactable | Phases 2 to 5 |
| Vista UI | 5.1, 5.2 |
| Component checks, `Tools/Bench/bench.py` | 3.1, 6.2 |
| `Player` agent | 6.1, only if the user allows subagents |

**[HUMAN] before you start:** the MCP tools need Anvil open with Window > MCP > Enable, Read-only off, Apply, then `Tools\Scripts\install-mcp.ps1` and a new Claude session (`Docs/markdown/Editor_MCP.md`). This matters most for 4.1. Ask once. If the answer is no: drive the Map Editor tab with the `run-obsidian` skill (its **JSON** panel takes text), and as a last resort write the `.omap` by hand. Log which way you used and why.

---

## Phase 0: Ground

### 0.1 Baseline
- Build `Engine.slnx`. Take a `--play --frames 240` shot of `PunchTest` and of `PunchDemolition` and keep them: they are the "old scenes still work" reference.
- Read `Engine/Content/Scripts/Punch*.cs`, `Docs/Agent/Model_Authoring.md` and `Docs/Agent/Map_Authoring.md` in full. You will use all of them.

### 0.2 Fix structures in maps
- `Engine/Maps/MapScene.cs:225`: give the component the bare name (`Path.GetFileNameWithoutExtension(name)`). Keep the content path in the `.omap`, as `Map_Authoring.md` says.
- Add a check to `Tests/Components/MapChecks.cs`: a map with a structure node makes a Destructible whose `Structure` is the bare name.

**Verify:** the check passes. Copy `BoneCity.omap` to `Engine/Content/Maps/`, link it from a scratch scene, and shoot the watchtower, the bank front and the shed: three buildings, not cubes. Nothing about structures in the log.

---

## Phase 1: Look

**The style.** Same as the skeleton: smooth simple shapes, big square pixels (`"style": "pixel"`, density 64), few colours per material, dark outlines through `edges` layers. **No metal at all:** `metallic` is never written, roughness is 0.9 or more everywhere. A gun reads as painted bone and stone, not steel. Things that must stand out glow (Emissive) instead of shining.

| Use | Palette, dark to light |
|---|---|
| Enemies | the skeleton's nine purples |
| Player | `#1B120C #5A2E12 #A8541C #E08A2E #F6C66A #FFF1CF` (warm: the only orange character) |
| Stone | `#0B0D18 #161B2E #232A45 #3D4668 #5A6690 #7E8BB5` |
| Guns | `#14161F #2B3042 #4A5270 #8C94AE #D9D2C5` + one accent per class |
| Melee | `#1B120C #4A3524 #8A6A48 #CDBE9E #F4ECD8` |

Rarity: Common `#C9C2B4`, Uncommon `#5BD66A`, Rare `#3FA2FF`, Epic `#FF5BC8`, Legendary `#FFB52E`.

### 1.1 Skeleton without the shine
- `omodel_sculpt.write` already takes `roughness`. Pass 0.95 from `generate_skeleton_model.py`, generate, import.
- This also changes the skeletons in `PunchDemolition`. That is intended.

**Verify:** `python Tools\Scripts\model_look.py shots skeleton <out>` before and after. No white highlights on ribs and skull. If some remain, find what makes them (specular from the environment, the sun) before touching anything global, and write it down.

### 1.2 Weapon models
- New `Tools/Scripts/generate_dungeon_items.py`: a small helper for boxes, barrels and grips, then one function per model. It writes the `.omodel` files to a folder given as argument. Keys start with `dg_`. `"pivot": "origin"`, grip at 0,0,0, front towards **+Y** (as `pistol.omodel`).
- 12 guns, 6 melee weapons, 15 attachments (tables in phase 3). 100 to 1500 triangles each. Seen from 12 m, so **silhouette over detail**: exaggerate, make them about 1.3 times real size, and give each gun class its own outline.
- Each gun has five sockets: `muzzle`, `optic`, `magazine`, `under`, `stock`, in metres from the grip. The script writes them to `Engine/Content/Scripts/DungeonSockets.cs` (generated, says so on top), so the numbers exist once.
- Make **one** of the guns in the Model Editor or with `models_*` instead, and compare the two ways in the feedback file.

**Verify:** `--model <all> --preview` has no errors, then import. One contact sheet of all the previews. **[HUMAN]** glance at it before continuing.

### 1.3 Player model
- `dg_hero`: a stocky fighter from boxes and capsules, 1.75 m, T-pose, facing -Y, `humanoid` rig preset, big gloves (this is still the punch game). `"loops"` at elbows and knees.
- Clips: `Idle`, `Dash` (0.25 s), `Swing` and `Smash` (right arm). Walking comes from the clip source `GameObjects/Player/Walking`, which works on Mixamo bone names.

### 1.4 Props
- `dg_chest_wood`, `dg_chest_iron`, `dg_chest_gold`: body and lid as **two models** (`..._lid`, pivot on the hinge), since a lid has to turn on its own. Start from `Content/ModelSpecs/chest_pixel.omodel`, and drop its `metallic`.
- `dg_gate` (portcullis), `dg_barrel` (explosive, red), `dg_crate`, `dg_brazier`, `dg_skullpile`, and for the city `dg_streetlamp`, `dg_stall`, `dg_fountain`, `dg_cart`, `dg_signpost`, `dg_rubble`, `dg_bench`. Pitched roofs too (`dg_roof_10x10`, `dg_roof_24x8`): the Map Editor only makes flat ones.
- **Floor and wall pixels:** maps take `{ "mat": "Materials/X.mat" }`. Write two tileable PNGs with a script (32 x 32 cobblestones and house plaster, each pixel enlarged 16 times so filtering keeps it sharp), add them to `Content.mgcb`, and make `CityStreet.mat` and `CityWall.mat` with roughness 1 and no metallic texture. Copy the format of `Content/Materials/Reference/Poly_Bricks.mat`.

**Verify (phase):** one shot with the hero, a skeleton, three guns, a chest and the new floor from the game camera. The hero, the enemies and the items can be told apart at a glance.

**Then: phase report to the user (section 3).** The same after every phase.

---

## Phase 2: Move, aim, get hit

### 2.1 Scene generator
`Tools/Scripts/generate_punch_dungeon_scene.py`, importing helpers from `generate_punch_scene.py` as `generate_punch_demolition_scene.py` does. It writes the scene (player, game manager, chests, gates, barrels, crates, map link) and the enemy prefabs. The map is a separate file that a person can edit. A `--bot <room> <out.obsc>` option writes a test variant (task 2.4).

Environment: `DayNightCycle` false, `TimeOfDay` 22, dark sky, a little ground fog in the canal. Keep one shadow-casting sun, and no shadows on torches.

### 2.2 `DungeonPlayerScript` (`dungeon-player`)
- On the gameobject **`Player`**: a Capsule with Dynamic physics (80 kg, Freeze Rotation), hidden. NPCs look for that name and that collider. The visible hero is spawned by the script and placed at the capsule's feet every frame, as `PunchIntroScript` does with its actor.
- Movement: take `Move`, `UpdateGround`, `CheckBuried`, the quake and the carrying code from `PunchPlayerScript`. Replace the yaw by world axes (W = +Y). Walk 5.2 m/s, no sprint, no jump.
- Camera: `player + (0, -9.5, 11.5)`, looking at the player plus 15 % of the way to the cursor (at most 2 m), field of view 40 degrees, smoothed with `ScriptMath.SmoothDamp`. Set `MouseCaptured = false`.
- **Aim, two steps.** (a) `RaycastBodyParts(MouseRay...)`. An enemy: aim at that point and remember the body part. Anything else: the point where the ray crosses a horizontal plane 1.1 m above the player's feet. (b) Shots start at the player's chest and go towards the aim point, so walls and low cover work.
- The hero turns to the aim point. Arms: rotate the shoulder and elbow bones with `BonePose` on top of the walking clip (copy `Pose` from `PunchIntroScript`), so it walks and aims at once.
- Weapon in the hand: position = `hero.BonePose.ModelBones(hero)[hand] * BoneObject.WorldOf(hero)`, calculated **after** the hero moved this frame, or the gun trails behind. Rotation = straight along the aim, not the bone's.
- Health 100, `Hurt(amount, from)`, potion, dash. Falling below Z = -6 costs 25 and puts the player back on the last safe floor.

### 2.3 Enemies
Changes in `PunchEnemyScript` (all defaults keep today's behaviour):

| Field | Default | Does |
|---|---|---|
| `static Func<BasicEntity, float, Vector3, bool> PlayerHurt` | null | When set, `UpdateAttack` calls it before looking for `PunchPlayerScript`. The dungeon player sets it in `Start` and clears it in `Stop` |
| `Armor` | 0 | Force taken off before any limb rule in `TakeShot` and `TakePunch`. While it lasts: no stagger, no popping, a spark and a dull sound. What is left over after it breaks counts |
| `ProjectileSpeed` | 0 | Above 0, `OnNpcAttack` throws a bone (raycast each frame, `Damage` on contact) instead of lunging |
| `ShotScale` | 1 | Multiplies the force taken |

Prefabs, all with the `skeleton` model and `skeleton_components`:

| Prefab | Scale | Armour | Toughness | Speed | Damage | Notes |
|---|---|---|---|---|---|---|
| `DungeonSkeleton` | 1 | 0 | x1 | 4.0 | 10 | |
| `DungeonRunner` | 0.85 | 0 | x0.6 | 5.6 | 6 | |
| `DungeonArcher` | 1 | 0 | x0.8 | 3.0 | 9 | Attack Range 11, cooldown 2.2 s, projectile 13 m/s |
| `DungeonBrute` | 1.35 | 25 | x2 | 2.6 | 22 | |
| `DungeonBoss` | 1.8 | 260 | x5 | 3.0 | 28 | See 5.3 |

Give each a tint or a prop so they read from above: a Material component would replace the painted material, so check first, and if tinting is impossible use a glowing part, a helmet or a second palette through the generator. Every scale is fractured once per piece count when it first appears: spawn one of each out of sight at the start so the first fight doesn't hitch.

### 2.4 The bot
`DungeonBotScript` (`dungeon-bot`), never in the shipped scene. It drives the player through a small internal interface (move, aim, fire, use), goes to the room's waypoint, fights the nearest enemy, opens chests, equips the better item, and logs one line per event: `BOT room=market cleared t=41.2 hp=63 pops=14`, and at the end `BOT PASS` or `BOT FAIL <reason>`. A field picks the first room, so one room can be tested in under a minute.

**Verify (phase):** the bot clears a scratch room with six skeletons. Shots at four moments. `PunchTest` and `PunchDemolition` look as they did in 0.1.

---

## Phase 3: Weapons

### 3.1 `DungeonItems.cs`: data and rules, no engine objects
Records `GunDef`, `MeleeDef`, `AttachmentDef`, `Item` (definition, rarity, level, fitted attachments, perk) and `GunStats Compute(Item)`. Being plain code, it can be checked without graphics.

**Guns.** Force is per bullet. For scale: head 4, arm 8, leg 10, torso 14.

| Key | Class | Force | Shots/s | Magazine | Reload s | Spread ° | Range m | Ammo | Character |
|---|---|---|---|---|---|---|---|---|---|
| `pistol` | Sidearm | 5 | 4 | 12 | 1.1 | 1.5 | 25 | endless | Semi-automatic |
| `revolver` | Sidearm | 11 | 2 | 6 | 1.8 | 1 | 28 | endless | Heavy kick |
| `smg` | SMG | 2.6 | 14 | 32 | 1.5 | 5 | 18 | Light | Automatic |
| `rifle` | Rifle | 4.2 | 9 | 30 | 1.8 | 2.5 | 32 | Light | Automatic |
| `burst` | Rifle | 5 | 7.5 | 24 | 1.8 | 1.5 | 34 | Light | Three per click |
| `shotgun` | Shotgun | 9 x 2 | 1.1 | 6 | 2.4 | 7 | 14 | Shells | Pellets add up per limb |
| `autoshotgun` | Shotgun | 7 x 1.6 | 3 | 10 | 2.6 | 9 | 12 | Shells | Automatic |
| `sniper` | Precision | 26 | 0.8 | 5 | 2.4 | 0.2 | 60 | Heavy | Goes through three enemies |
| `lmg` | Heavy | 4.6 | 10 | 80 | 3.6 | 4 | 34 | Heavy | 75 % walking speed while firing |
| `minigun` | Heavy | 2.8 | 22 | 150 | 4.2 | 6 | 26 | Heavy | 0.7 s spin-up, 55 % speed |
| `grenadelauncher` | Explosive | 18, 2.5 m | 1.2 | 4 | 2.8 | 1 | 24 | Bombs | Arcs, bounces once |
| `rocketlauncher` | Explosive | 34, 3.5 m | 0.6 | 1 | 2.2 | 0.5 | 40 | Bombs | Breaks buildings |

**Melee.** Heavy attack: force x2.2, half the speed, launches bodies.

| Key | Force | Swings/s | Reach m | Arc ° | Character |
|---|---|---|---|---|---|
| `fists` | 4 | 3 | 1.9 | 40 | Always there. Heavy = the old knock-out punch |
| `knife` | 5 | 4 | 1.7 | 50 | |
| `sword` | 8 | 2 | 2.2 | 110 | |
| `axe` | 13 | 1.3 | 2.1 | 80 | Arms and legs +30 % |
| `spear` | 9 | 2 | 3.1 | 20 | Hits everyone in line |
| `hammer` | 18 | 0.9 | 2.2 | 60 | Breaks walls (structure power 6) |
| `scythe` | 10 | 1.4 | 2.5 | 180 | |

**Attachments.** One per slot. Numbers are for Common.

| Slot | Items |
|---|---|
| Muzzle | `compensator` spread growth -35 %; `choke` pellet cone -40 % (shotguns only); `longbarrel` range +40 %, force +10 % |
| Optic | `reddot` spread -25 %; `scope` range +50 %, camera reaches 4 m further; `skullsight` force to heads +30 % |
| Magazine | `extended` +50 % rounds; `quickmag` reload -35 %; `drum` +120 % rounds, reload +30 % |
| Under | `foregrip` spread growth -40 %; `bayonet` +5 melee force; `grenadetube` G fires a grenade every 10 s |
| Stock | `lightstock` +10 % walking speed; `heavystock` kick and spread growth -30 %; `springstock` +12 % shots per second |

**Rarity.**

| | Common | Uncommon | Rare | Epic | Legendary |
|---|---|---|---|---|---|
| Weapon force | x1 | x1.15 | x1.35 | x1.6 | x2 |
| Attachment effect | x1 | x1.15 | x1.3 | x1.5 | x1.8 |
| Attachment slots | 1 | 2 | 3 | 4 | 5 |
| Already fitted | 0 | 0 to 1 | 1 | 2 | 3 |

Each room deeper adds 6 % force to what drops there. Legendary guns get one perk: `Splinter` (a popped limb hits the nearest enemy for 6), `Marrow` (a pop heals 3), `Rattle` (a kill refills 25 % of the magazine), `Last Word` (the last round in the magazine does x3).

**Chest chances (%).**

| Chest | Common | Uncommon | Rare | Epic | Legendary | Contents |
|---|---|---|---|---|---|---|
| Wood | 60 | 28 | 10 | 2 | 0 | 1 weapon, 50 % an attachment |
| Iron | 35 | 35 | 20 | 8 | 2 | 1 weapon, 1 attachment |
| Gold | 0 | 30 | 40 | 22 | 8 | 1 weapon, 2 attachments |
| Boss | 0 | 0 | 45 | 38 | 17 | 2 weapons, 2 attachments |

Fairness: weapons come out of a shuffled bag, so none repeats until every class has been seen; the first chest always holds a gun that isn't a sidearm; two chests in a row without Rare or better make the next at least Rare. Use one seeded `Random` for the run, and log the seed.

**Verify:** new `Tests/Components/DungeonItemChecks.cs`, own flag `--dungeon`: every table row adds up to 100; 20 000 rolls land within 1.5 points of the table (fairness off); the bag never repeats early; `Compute` for a bare gun returns the table, and with each attachment the expected change; every gun has a model key, five sockets and a sound.

### 3.2 `DungeonWeaponScript` (`dungeon-weapon`)
- Based on `PunchGunScript`: pellets sum per enemy and body region, `TakeShot`, `Destructible.Damage`, pushing props. Uses `GunStats` instead of constants.
- New: automatic fire, burst, spin-up, magazines, reload, ammo, spread that grows while firing and settles, piercing, projectiles.
- Tracers: thin emissive cubes from a pool of 24, each visible for 0.05 s. Muzzle flash and impact puffs: two Particle Systems moved around with `EmitAt`, not one per shot. Kick moves the camera a little and never the aim.
- Fitted attachments are separate gameobjects placed at the sockets each frame, only for the gun in hand.
- Sounds: extend `generate_punch_sounds.py` with one shot per class, reload, empty click, chest, rarity chime (rising with rarity), pickup.

### 3.3 Melee and blasts
- **Melee:** at the moment of contact, for each enemy within reach and arc: the body part under the cursor if it belongs to this enemy, otherwise a random one (arm 40, torso 35, head 15, leg 10). Check with `RaycastBodyParts` from the chest to that part, so walls protect. Then `TakeShot`. A swing trail is three fading emissive quads.
- **Blasts:** `Explode` for structures and props, then every enemy in the radius gets `TakeShot` with a `RaycastHit` you fill in yourself (a plain struct; `RagdollPart` null means "nearest part"), force falling to 30 % at the edge. The player takes 25 % of it.

### 3.4 Ammo
Sidearms never run out, so nobody gets stuck. Maximum: Light 240, Shells 36, Heavy 160, Bombs 12. Kills drop ammo for a carried gun 35 % of the time, **melee kills always**. That is what keeps the fists in the game. Ammo flies to the player within 3 m.

**Verify (phase):** the bot kills a skeleton with every gun and every melee weapon and logs shots needed and seconds. Compare with force / toughness from the tables. A contact sheet: the hero holding each of the 12 guns with every slot filled, nothing floating or upside down.

---

## Phase 4: The level

### 4.1 Build the city in the Map Editor

**What the Map Editor covers** (checked in its code on 2026-12-25):

| To shape | Tool |
|---|---|
| Houses, with inner rooms | Room (R). Rooms that share an edge share a wall |
| Doors, windows, plain gaps | Door (D), Window (N), Opening |
| Free walls, fences, barricades | Wall (W) |
| Streets, squares, bridges, balconies, upper floors | Floor, Path (P), and the level box |
| Stairs | Stairs (S) |
| Props, one by one or many | Place (A), Scatter (C) |
| Destructible buildings | Place (A), listed as `structure:` (works after task 0.2) |
| Lights, trigger zones, markers | Light (L), Zone (Z), Spawn (O) |
| **No button, JSON only** | `block`, `ramp`, `terrain`, `water`, `group` (repeat a house with `use`) |
| **Not there at all** | Pitched roofs, curved walls, terrain brushes |

**How.** Make a new scene with a new map called `BoneCity` and build it step by step with the tools: streets, houses, openings and windows, barricades, structures, props, lights, zones. [`BoneCity.omap`](BoneCity.omap) is the **reference for sizes and positions, not something to import**: copying the file in would test nothing. Copy it only if the editor blocks you, and log that. Run `maps_check` (or read **Issues**) after houses and again after props.

For the feedback file, note at least: building the first house from nothing (number of steps), changing its size afterwards, repeating it, how you found out about mistakes, and what you had to do in JSON.

```
   north        ┌────────────────────┐
                │ chapel  TOWN HALL  archive │   boss, boss chest, portal
                ├──────  gate  ──────┤
                │ house        [watch-       │
                │ [shed]        tower]       │   plaza: archers on the tower's roof
                │ house (tall)   house (tall)│   iron chest in the open house
                └──────┐      ┌──────┘
                       │bridge│                  no railing, 14 m down
                ┌──────┘      └──────┐
                │ inn    market   ▒ bank     │   secret: the bank's brick front, gold chest
                │       fountain  ▒          │   wood chest in the inn
                ├──────  gate  ──────┤
                │ bakery  street  tailor     │   start, first chest in the bakery
                └────────────────────┘
```

| Part | Fighting area (x0,y0 to x1,y1) | Fights | Reward | Teaches |
|---|---|---|---|---|
| Gate Street | -4,0 to 4,20 | One skeleton with its back turned | Wood chest, in the bakery | Moving, aiming at limbs, going into houses |
| Market | -8.5,21 to 8.5,43 | 4 skeletons; then 3 runners + 2 skeletons out of the inn | Wood chest, in the inn | Dash, crowds, stalls as cover, crates |
| Bank | 9,25 to 20,39 | none | Gold chest | Breaking walls |
| Bridge | -4,44 to 4,60 | 3 skeletons, 1 archer at the far end | none | Knocking enemies off |
| Tower plaza | -9.5,61 to 9.5,91 | 3 archers on the tower + 4 skeletons; then 1 brute + 2 runners | Iron chest, in the open house | Shooting out pillars, barrels, armour |
| Town hall square | -9.5,93 to 9.5,109 | Boss | Boss chest | Everything |

**Make it a city, not boxes:** give each house its own height, colour and sign; window light (a small emissive pane) in the closed ones; stalls, carts, lamps, benches and rubble in the streets; lamps at every corner. Interiors get a few pieces of furniture. Barricades of rubble and carts explain why side streets are closed. Low walls (0.9 m) wherever a wall would stand between the camera and the player.

**Verify:** `maps_check` has no errors. A shot from the game camera every 12 m along the route: at least two buildings in each, nothing hides the player, the way on is clear. An enemy walks from the market into the inn and out again.

### 4.2 Rooms and chests
- `DungeonRoomScript` (`dungeon-room`) on one gameobject per fight: trigger zone, waves as text (`"DungeonSkeleton*4; DungeonRunner*3, DungeonSkeleton*2"`), names of spawn markers, gates and the reward chest. Enter: gates close (a short `MoveTo`), waves come (next one when at most one enemy is left). Cleared: gates open, the chest unlocks, a message shows.
- Gates are Static bodies, and moving one rebuilds the navigation grid. Move them only at the start and end of a fight.
- `DungeonChestScript` (`dungeon-chest`): tier, locked or not. E within 2 m: the lid turns, light and particles in the best rarity's colour, items hop out on an arc and land. Use the Interactable component for the prompt, but choose the nearest chest by **distance to the player**: its built-in ray starts at the camera, 15 m away.
- `DungeonPickupScript` (`dungeon-pickup`): the item turns slowly over the floor, with a glowing column in its rarity's colour. Walk up and a card compares it with what you hold; E takes it and drops the old one. Attachments go to the bag (12 places).
- Explosive barrels: 8 force or more sets one off after 0.15 s, blast 24 within 3 m, and they set each other off.

### 4.3 The two destruction moments
- **Bank:** its brick front has a window, so the gold chest can be seen from the market. Fists (heavy), hammer and explosives break it.
- **Watchtower:** archers stand on the roof at 8.4 m, out of reach of melee. They have to count as defeated when the tower falls. Shoot, blast or hammer the pillars. If the bot can't bring it down with common weapons in 20 s, lower its `StrengthScale`.

**Verify (phase):** the bot goes from the first street to the town hall without cheating; each room also on its own. One shot per room in mid-fight. Nobody is ever stuck behind a gate: log a warning when a wave lasts longer than 60 s, and kill enemies that fell out of the world.

---

## Phase 5: Game

### 5.1 HUD (`Content/UI/DungeonHud.xml` + `.css`, `DungeonHudScript`)
Health and potion bottom left; both guns with rarity colour, rounds and reload bottom right; score, multiplier and room name top; boss bar; prompt and item card near the item; damage flash at the edges. Square corners and hard edges like the pixels. Change elements only when a value changed, as `PunchPlayerScript.UpdateHud` does. Every element needs a closing tag.

### 5.2 Inventory (Tab)
Pauses with `GameFlow.Paused`; the script needs `UpdateWhilePaused`. Left: two guns, melee. Middle: the chosen gun, large, with its five slots and stats, changes in green and red. Right: the bag. Mouse and keyboard both work. Fit, remove, drop. See `PauseMenuScript` for menu input.

### 5.3 Boss
The skeleton at scale 1.8. Its armour is its health bar. Three phases, at 100, 65 and 30 % armour: slam (a ring on the floor warns for 0.8 s, 3 m, 28 damage); then a charge that hits walls and stuns it for 2 s (double damage); then two runners every 12 s as well. When the armour is gone the ordinary limb rules apply to a giant, so it ends by losing its head. Popping it while armoured is impossible.

### 5.4 Frame
`DungeonGameScript` (`dungeon-game`): score, multiplier, seed, time, death (restart the level), win (boss chest, portal, summary with time, pops, best item). Portal: reuse the ring from `PunchIntroScript`. Pause menu on the player as in the other scenes. Add the scene to `SceneList.json` right after `PunchDemolition`.

**Verify (phase):** the bot runs from the start to the summary, three times with three seeds. Shots of the HUD, an item card, the inventory, the boss and the summary.

---

## Phase 6: Finish

### 6.1 Play it
Play in the standalone game with real input (`run-obsidian` skill). Try the rude things: dash into walls and off the bridge, open the inventory while being hit, swap guns while reloading, fire with an empty bag, die to the boss, restart twice, resize the window. **[HUMAN]** the user plays once and judges feel, difficulty and loot. Tune the tables, not the code.

### 6.2 Performance
`python Tools/Bench/bench.py` for this scene, Release, 1080p. Target: p95 at or under 16.7 ms in the market and the boss fight. If it misses, in this order: fewer alive at once; a second, coarser skeleton from the generator (larger `step` per part; today it is 26 000 triangles, far more than this camera shows); fewer pieces per part; no shadows from pickups and props.

### 6.3 Documents
- `Docs/markdown/Punch_Dungeon.md`: how it plays, how to add a gun, an attachment, a room.
- `Engine_Wiring.md`, `Repo_Map.md`, `CHANGELOG.md`, `README.md` version, `ISSUES.md`.
- **`TOOL_FEEDBACK.md`: fill in the summary.** The ten changes that would help most, ranked by time saved times how often it comes up. For each: what to change, roughly how big it is, and which entries support it. Then your answer to: *"If I made a second game with this engine tomorrow, what one thing should exist first?"*

---

## Done when

- [ ] A person can play from the first street to the summary and wants to open the next chest
- [ ] 12 guns, 6 melee weapons plus fists, 15 attachments, 5 rarities, all obtainable
- [ ] Limbs, throwing, falls and falling buildings all matter somewhere in the level
- [ ] The level reads as a small city from the game camera, and was built in the Map Editor
- [ ] Nothing in the scene is metallic or shiny
- [ ] `PunchTest` and `PunchDemolition` still work
- [ ] The component checks pass, including `--dungeon`
- [ ] `TOOL_FEEDBACK.md` has entries from every phase and a ranked summary

## If time runs short, cut in this order

Boss phases 2 and 3; legendary perks; the bag's drop button; `burst`, `autoshotgun`, `minigun`; furniture inside the houses. **Never cut** the feedback file, the limb aiming or the chest moment.
