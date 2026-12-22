# Animated UI: progress

Plan: [PLAN.md](PLAN.md). The owner asked to **skip tests for now**: no `VistaChecks` and no component checks; things
are built and looked at in pictures.

- [x] 0.1 "Before" pictures of MainMenu, PunchTest, SceneLoadingTest (`--play --shot`)
- [x] 0.2 Spike (folded into phase 1: the real code proves the three points)
- [x] 1 Vista motion and drawing
- [x] 2 Component system
- [x] 3 Component library
- [x] 4 Showcase
- [ ] 5 Polish and performance
- [x] 6 Docs

## Notes

- Phase 5 is open. Done: shots of every section at 1920x1080, three at 4:3; GameUI cost about 0.3 ms CPU, 0.7 ms GPU
  (Release, 1080p). Not done: playing it with mouse, keyboard and gamepad, CSS hot reload, 720p/1440p shots, per-frame
  allocations.
- Different from the plan: gradient and shiny text are shaded while drawing the glyphs (no mask texture); `blur-text`
  draws offset copies instead of blurring a texture.
