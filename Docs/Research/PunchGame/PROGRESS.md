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

- [ ] 6.0 Finish Part A's play-through (1.5 spike, phase 4) and write down baseline frame times
- [ ] 6.1 VoxelGrid + StructureMaterials
- [ ] 6.2 VoxelMesher works on any grid (VoxelChecks unchanged)
- [ ] 6.3 BoxMerger + compound colliders in PhysicsSystem
- [ ] 6.4 .structure files + From Model
- [ ] 6.5 Destructible component + DestructibleSystem (+ Inspector)
- [ ] 7.1 Connectivity
- [ ] 7.2 Load check (crush, span, balance)
- [ ] 7.3 Falling pieces and breaking on impact
- [ ] 7.4 Crushing, landing on rubble, bodies through walls, navigation
- [ ] 8.1 Punching structures + sounds
- [ ] 8.2 DemolitionTest scene + F3 load view
- [ ] 8.3 PunchTest props + PunchDemolition level
- [ ] 8.4 Performance targets measured
- [ ] 9 Docs, CHANGELOG, versions, ISSUES
