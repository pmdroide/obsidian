# Progress on PLAN.md

Branch: `monogame-3.8.6`. Machine: RTX 3060 (driver 621.47), .NET SDK 10.0.203.

## Phase 0: Baseline (done 2026-12-24)

Checks on 3.8.4.1: `--graphics` 2148 passes, `--destruction --graphics` 58, `--forward-graphics` 23, `--modelgen --graphics` clean.

Why checks were failing before (all three were problems with the checks, not the engine):

- Pause menu: expected 9 settings rows; 3 volume rows were added later (11), which also moved the row the check changes.
- "Three heavy punches": asked for more than 60 voxels. At 0.2 m voxels a heavy punch breaks a hole about 0.3 m across; 8 voxels in three punches is the intended behaviour. The check had never been run.
- Behind it, "a hit removes voxels" forgot the voxels the punches had already removed.
- `--modelgen --graphics` passes in the real checkout.

Reference material (git-ignored, in `reference/`): `base/` pictures and `*.bench.json`, `models_384/` built models.
Take and compare: `python tools/capture.py reference/<name> [--bench]`, `python tools/compare.py reference/base reference/<name>`.

Two runs of the same build differ only in `particles` (mean 1.4 of 255, 4 % of pixels over 8) and slightly in `weather` (mean 0.4). That is the noise floor.
