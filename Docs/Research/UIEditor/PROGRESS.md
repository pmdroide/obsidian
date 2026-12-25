# UI Editor progress

Plan: [PLAN.md](PLAN.md). A box is ticked only when the task's Verify passed. Checks: `dotnet run --project Tests/Components/Components.csproj -- --ui --graphics`
(`UI_SHOTS=<folder>` keeps a picture of every document).

## Phase 1 — the document and the preview
- [x] 1.1 Source scanner (`Vista/Editing/UISource.cs`)
- [x] 1.2 Document and edits (`UIDocument.cs`, `UIEdits.cs`)
- [x] 1.3 `UIManager` from text, preview size and time, picking
- [x] 1.4 Cascade reader (`UICascade.cs`)
- [x] 1.5 Engine preview renderer and bridge

## Phase 2 — the tab
- [x] 2.1 UI Editor tab, documents, New UI, unsaved work
- [x] 2.2 Canvas
- [x] 2.3 Tree
- [x] 2.4 Select, move, resize, snap, align
- [x] 2.5 First inspector
- [x] Phase 2 [HUMAN]: try it, then decide about phase 3 (2026-12-25: "looks good"; phase 3 not asked for yet)

## Notes
- 1.2: the edit operations are in their own file, `UIEdits.cs`; `UIDocument.cs` holds revisions, undo, saving and recovery.
- 1.4: compared with AngleSharp for left, top, width, height, color, background-color and opacity on all 18 documents,
  when the winner is a longhand without `var()`. Shorthand and variable winners are not compared.
- 1.5: load and draw takes 46–132 ms at 1280×720 (MainMenu, 101 elements, is over the 100 ms aim).
- 1.5: screens a script opens (PauseMenu) and covers a script removes (`#fade` in MainMenu) look as they do before the
  script runs: empty or black. Hide the cover with the tree's eye.
- 1.5: the "scene still" backdrop (the scene as it was when chosen) is not checked by a test.
- Phase 2 Verify was run in the real `UiEditorView`, off screen, with mouse events fed to the canvas and on a copy of
  `UIShowcase` (`UiEditorChecks.View.cs`), not in a running Anvil with a real mouse.
- Not tested: opening from Assets, the question on closing, keyboard shortcuts, wheel/zoom/pan, box selection, the
  Alt+click list, dragging in the tree with the mouse (the move itself is checked), copy and paste, the state buttons,
  custom sizes, "scene still".
- Not built from the plan's phase 2: equal-gap snapping; unit pickers (the boxes take `px`, `%` or a bare number).
- 2.1 [HUMAN] done: the user asked for the "UI" button on the script component; built.
