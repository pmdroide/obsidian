# PunchGame progress

Tick items as they are done. See PLAN.md.

- [x] 1.1 Camera.NearPlane (renderer, ScreenPointToRay, scene save/load)
- [x] 1.2 GameInput.MouseCaptured (+ script wrappers `MouseCaptured`, `MouseLookDelta`)
- [x] 1.3 RaycastHit.RagdollPart/BodyPart, ScenePhysics.RaycastBodyParts, ScriptBehaviour.RaycastBodyParts
- [x] 1.4 NpcComponent.ModelYaw (+ Inspector), NPC stops while its ragdoll is limp
- [ ] 1.5 Spike: Y Bot as an NPC (needs a graphics run)
- [x] 2.1 Ragdoll.RemovePart (+ RagdollComponent.RemovePart, Contact hook, Pending hook)
- [x] 2.2 BodyPartMesh (split, close, fracture) + DismemberCache
- [x] 2.3 DebrisPieces shared by FractureShatter and Dismemberment
- [x] 2.4 DismemberComponent (+ Anvil view model and Inspector template)
- [ ] 3.x Game scripts, prefab, HUD, sounds, scene
- [ ] 4 Play and tune
- [ ] 5 Docs

Notes
- [x] 2.4 DismemberComponent (+ Inspector, registry)
- [x] 3.x PunchEnemy/Player/Game scripts, HUD, sounds, scene + prefab generators (fists are primitives, no fist.obj; no haze light; second tutorial message not added)
- [x] Component checks pass (DismemberChecks added); headless render of PunchTest looks right
- [x] 5 Docs, CHANGELOG, README 1.13.0 / 1.12.0, ISSUES
- [ ] 1.5 spike, 4 play-through/tuning/perf: NOT done (needs a graphics session or the Player agent and a human feel check)

## Part B: Demolition (PLAN.md, phases 6-9)

- [~] 6.0 Part A play-through: gameplay confirmed good by the user (2026-12-21). Slight perf issues and some graphics issues noted for the END (not fixed yet; 1.5 spike and baseline frame times still to be measured with the Player agent)
- [x] 6.1 VoxelGrid + StructureMaterials (Engine/Destruction/, blocks Concrete/Plaster/Metal/RoofTile appended)
- [x] 6.2 VoxelMesher works on any grid (IVoxelSource + VoxelMeshOptions; VoxelMaterialSet shared)
- [x] 6.3 BoxMerger + compound colliders in PhysicsSystem (BigCompound, RecursivelyRemoveAndDispose)
- [x] 6.4 .structure files (box/walls/clear/gable/repeat, 8 shipped, each stands untouched) + ModelVoxelizer (From Model; the grid offset is not applied yet)
- [x] 6.5 Destructible component + DestructibleSystem + Anvil inspector; headless runtime check passes (build, damage, collapse, Stop restore); `Explode` in ScriptBehaviour
- [x] 7.1 Connectivity (worker thread, loose groups become pieces or debris)
- [~] 7.2 Load check written + tested on the pillar building (0.82 intact, 1.08 with a pillar gone); more shapes (shelf, table, lamp) to test
- [~] 7.3 Falling pieces and breaking on impact written (impact damage, repair, split, trim); only the collapse path is checked headless, landing/split need a play-through
- [~] 7.4 Navigation: grid rebuilds after a building is quiet for 1 s and avoids resting rubble (full rebuild, no RebuildRegion). Crushing, landing on rubble, bodies through walls: NOT done
- [~] 8.1 Punching structures done in PunchPlayerScript (light 0.3/2, heavy 0.5/4); sounds not done
- [~] 8.2 DemolitionTest scene + E blast done (in the scene list); F3 only requests the stress numbers, no colouring yet
- [~] 8.3 PunchDemolition level generated and in the scene list (house, pillar building with roof enemies, water tower, 500 pts, FREED rescue); PunchTest props NOT done; not played
- [~] 8.5 Effects built (DestructionEffects: shake + FOV kick on the punch player, creak warning 0.8-1.6 s with chips, big base dust cloud, landing thump/hop, 11 new sounds in Audio/Destruction, EffectsScale + QuakeScale). NOT done: slow-motion (the engine has no time scale), fog haze. Needs a play-through
- [ ] 8.4 Performance targets measured
- [ ] 9 Docs, CHANGELOG, versions, ISSUES
