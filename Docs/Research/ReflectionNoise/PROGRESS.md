# Reflection noise: progress

- [x] Phase 1: ray march ported, settings wired, frame counter, Anvil thickness field
- [x] Phase 2: normal/roughness weights, sharp mirrors, step 2 with TAA off (all three kept after comparing pictures)
- [ ] Phase 3: reprojection is in; **still to do:** play LookDev or PunchTest, move past the spheres and look for trails
      or crawling speckle

## Measured (RTX 3060)

| | before | after |
|---|---|---|
| Flicker pixels, LookDev frames 90/91 (target < 600) | 3888 | 416 |
| SSR GPU time at 1920x1080 (target <= 1 ms) | 0.12 ms | 0.58 ms |
| EnvironmentMap pass (includes the resolve) | 1.01 ms | 1.18 ms |

Faint red ball in the right WaterTest pool: only movement (two shots with the old shader differ the same way).

Turning SSR off was checked with `--set g_SSReflection=false`, not by clicking the pause menu or Anvil.
