# Tool fixes progress

Tick items when their **Verify** passes. See [PLAN.md](PLAN.md). Note what was not tested.

- [x] 0.1 Documents
- [x] 0.2 Test app flags
- [x] 0.3 Blank lines in Content.mgcb
- [x] 1.1 `--help` and unknown flags
- [x] 1.2 Printed log, errors, exit codes
- [x] 1.3 Fixed step, `--seconds`, `--seed`
- [x] 1.4 `GameFlow.EndRun`, `--until-done`
- [x] 1.5 Command_Line.md
- [x] 1.6 Editor driver
- [x] Phase 1 report to the user
- [x] 2.1 Steady video
- [x] 2.2 mp4 and sound
- [x] 3.1 `--map`
- [x] 3.2 Wall message
- [x] 3.3 Structure anchor, spawn camera
- [x] 3.4 Scenery rooms
- [x] 3.5 Glowing map materials
- [x] 3.6 Map Editor fields and camera frame
- [x] 3.7 Pitched roofs
- [ ] Phase 3 [HUMAN]: Map Editor used through MCP
- [x] Phase 3 report to the user
- [x] 4.1 Character controller: cause reproduced (numbers below)
- [x] 4.1 Character controller: built
- [x] 4.2 Destruction results
- [x] Phase 4 report to the user
- [x] 5.1 Model errors
- [x] 5.2 Clip pictures, Animator start time
- [x] 5.3 Aim a bone
- [x] 5.4 Rays
- [x] 5.5 Images
- [x] 6.1 The small scene
- [ ] 6.2 Regression checks
- [ ] 6.2 [HUMAN]: dungeon played by hand
- [x] 6.3 Documents

## Notes
- 0.2: the dungeon work was already committed ("Add demo game"). That commit deleted `AutoExposureTest.obsc`/`.probes` although `SceneList.json` still lists it; its check now skips.
- 0.3: the cause was `RemoveMgcbEntriesUnder` doubling the final newline, and a re-import moving the entries to the end. Both fixed; two imports of `pistol` left the file byte for byte the same.
- Phase 1: checked a missing script (stands in for one that throws; same path), a broken map, a timeout (exit 2), a mistyped option, the dungeon bot twice with one seed (same room order, 114 s and 124 s of game time), and `--bench` on LookDev (p95 8.0 ms, earlier 8.3). `driver.ps1 shot` was taken once of Anvil through `PrintWindow`, engine view included; the refusal of clicks when not in front was **not** tried.
- The bot now takes its loot seed from `ScriptRandom`, so `--seed` changes it.
- 2.2: 20 s of the market fight gave a 20.00 s video with sound. Shots are heard within 10 ms of the ammo counter changing (checked at 2.2, 7.5 and 8.2 s; FMOD mixes exactly 800 samples a frame, so it cannot drift). Tested with the ffmpeg an earlier session unpacked into its temporary folder; none is installed. **[HUMAN]**: nobody has listened.
- Phase 3: all seven maps build the same keys, positions and bounds as before. A map material's `emissive` also needs the material type `Emissive` (the strength alone drew nothing); checked with a picture of two blocks. A gable roof replaces the flat ceiling instead of sitting over it, which left a recessed strip.
- 3.6: the camera frame was seen in the `--plan` picture; the toggle in Anvil itself was **not** seen on screen. **[HUMAN]** the MCP house was not built.
- 4.1 numbers (capsule radius 0.4, 1/60 and 1/20 s): 18 m/s into a 5 cm wall, both windings: stopped, never through. Squeezed by a 200 kg body or capsule at 8 m/s, also in a corner: rise 0.00 m. A static mesh moved onto it: pushed aside or left overlapping, rise 0. **Failed:** 18 m/s over a 10 cm edge: rose 0.70 m at 4.4 m/s (1/60), 0.27 m (1/20).
- So only the launch was fixed. `SweepFast` was **not** built (nothing passed through), and the gate slabs stay. The boss does not get the component: full city bot runs passed 13/13 without it, 10/14 with it on player and boss, 10/10 with it on the player only.
- 4.2: the power table in `Destructible_Structures.md` is checked against the material table.
- 5.3: IK Reach covers a hand reaching a point; `BonePose.Aim` was added for pointing any bone along a direction.
- 6.2 open: dungeon bot seed 1 failed 4 of 13 runs (2 timeouts at the Plaza waypoint, 2 deaths in Town Hall). Seeds 2 and 3 passed once. Not compared with the code before this plan, so it is not known whether the changes cause it.
