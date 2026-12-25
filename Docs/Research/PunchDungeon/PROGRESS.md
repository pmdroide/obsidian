# Bone City progress

Tick items when their **Verify** passes. See [PLAN.md](PLAN.md). Note what was not tested.

- [x] 0.1 Baseline shots of the old scenes
- [x] 0.2 Structures in maps
- [x] 1.1 Skeleton without shine
- [x] 1.2 Weapon and attachment models
- [x] 1.3 Player model
- [x] 1.4 Props, floor and wall materials
- [x] Phase 1 report to the user
- [x] 2.1 Scene generator
- [x] 2.2 Player, camera, aiming
- [x] 2.3 Enemies
- [x] 2.4 Bot
- [x] Phase 2 report to the user
- [x] 3.1 Items, rarity, checks
- [x] 3.2 Guns and attachments
- [x] 3.3 Melee and blasts
- [x] 3.4 Ammo
- [x] Phase 3 report to the user
- [x] 4.1 City built in the Map Editor
- [x] 4.2 Rooms, chests, pickups
- [x] 4.3 Bank and watchtower
- [x] Phase 4 report to the user
- [x] 5.1 HUD
- [x] 5.2 Inventory
- [x] 5.3 Boss
- [x] 5.4 Start, death, win
- [x] Phase 5 report to the user
- [ ] 6.1 Played by a person
- [x] 6.2 Performance
- [x] 6.3 Documents and feedback summary

## Notes

- 0.1: baselines in `baseline/`. 0.2: graphics check added to `MapChecks.Graphics.cs` (needs a GPU, so not in `MapChecks.cs` as the plan said); `--modelgen --graphics` passes.
- The user chose: build the map by driving the Map Editor UI (no MCP), no Player subagent.
- 1.2: 32 models from `generate_dungeon_items.py`; the revolver was built in the Model Editor (JSON panel). Contact sheet `weapons_sheet.jpg` is **[HUMAN]**: not judged by a person yet.
- 1.3: `dg_hero` from `generate_dungeon_hero.py` + the editor's humanoid rig preset. Clips checked in the renderer.
- 1.4: props and City materials from `generate_dungeon_props.py`. The floor reads brighter than the palette because of auto exposure.
- 2.1: the generator writes the prefabs and the `yard` bot room; the city scene is added with phase 4.
- 2.3: the three tinted kinds wear a glowing piece (a Material component would replace the painted skeleton).
- 2.4: bot cleared the yard (6 kills, t=12 s, hp 100). `PunchTest` / `PunchDemolition` shots match 0.1.
- 3.1: `dotnet run --project Tests/Components/Components.csproj -- --dungeon` passes.
- 3.2-3.4: bot trial killed a skeleton at 6 m with all 12 guns and 7 melee weapons. Torso shots needed match ceil(14 / force) for pistol (3), revolver (2), rifle (4), burst (3), sniper, launchers (1); spread weapons need more (smg 34, minigun 10, shotguns 4 and 7), so the bloom was lowered afterwards. `held_sheet.jpg`/`.png` shows every gun with all slots filled.
- 4.1: **not built in the Map Editor UI.** The user was using the PC, so they chose a hand-written `.omap` (Engine/Content/Maps/BoneCity.omap, 180 nodes, `--map` check clean). The editor tool is untested.
- 4.3: watchtower falls after ~12 s of rifle fire; heavy fists open the bank wall enough to walk through. Enemies coming out of the inn is covered by the market fight; walking back in is not tested on its own.
- 5: icons are generated from the weapon models (`generate_dungeon_icons.py`); the inventory and HUD show them. Three seeds in a row passed start to summary. Mouse and keyboard use of the inventory has **not** been tried by hand.
- 6.1 is **[HUMAN]**: real input would take over the desktop, so nobody has played it.
- 6.2: Release, 1920x1080, the bot's run: frame time p95 11.3 ms, max 82 ms (RTX 3060, Ryzen 7 5700G).
- Videos (no sound) in `videos/`.
