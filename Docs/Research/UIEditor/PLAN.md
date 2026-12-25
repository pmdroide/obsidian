# UI Editor for Anvil: plan for Sonnet

A new Anvil tab, **UI Editor**, that opens a Vista document (`Content/UI/X.xml` + `X.css`), shows it drawn by the real engine, and lets a person change it by clicking and dragging. The files stay ordinary hand-written XML and CSS: the editor only changes the characters it has to.

Written 2026-12-25 against `d8d4b9c`, by reading only. Nothing was built or run, so check line numbers and signatures before relying on them.

## 0. Before starting

1. **Wait for the other session.** The ToolFixes work is changing `EditorBridge.cs`, `Engine.cs`, `Program.cs`, `Tests/Components/Program.cs` and more. Start when `git status` is clean, or the user says so.
2. Copy this file to `Docs/Research/UIEditor/PLAN.md` and create `PROGRESS.md` beside it, with one checkbox per task below and a Notes section. Tick a task only when its **Verify** passes; write down what was not tested.
3. Read `Docs/markdown/VistaUI_Architecture.md`, `Docs/markdown/UI_Components.md`, `Docs/Agent/Recipes.md`.
4. Never run two engine or Anvil instances at once.
5. Stop and report to the user after phases 2, 4 and 6. Phase 2 is the first usable version.
6. Commit only when the user asks.

## 1. Can it handle something like UIShowcase?

Yes for how it looks, no for what its script does.

| UIShowcase has | In the editor |
|---|---|
| 150 lines of XML, 101 of CSS, elements nested about five deep | Tree, canvas selection, inspector |
| A page 5,910 units tall inside a `scroll-view` | Wheel scrolls it; choosing something in the tree scrolls to it |
| `#intro` covering everything until the script adds class `gone` | Editor-only hide, or switch on the `gone` state |
| Full-screen `noise-overlay`, `page-transition`, `focus-ring` on top | Skipped when clicking; still in the tree |
| Three cards sharing `.card`, each with its own inline `left` | Inspector asks: change the class (3 elements) or only this one |
| Hover, focus, `small`, `current`, `selected` looks | State switches |
| Text effects, shader backgrounds, tilt, reveal, glass | Drawn by the real components; their attributes become proper fields |
| Keyframes (`breathe`, `drip`), transitions | Play, pause, restart; a keyframe editor in phase 5 |
| Slider → shader, dock → shader, nav highlighting, intro counter, clicks | **Stays in C#** (`UIShowcaseScript.cs`). The editor marks the ids the script uses and warns before they are renamed or deleted. Test with Play |

The final test (6.3) is making a new UIShowcase section in the editor only.

## 2. Facts this plan rests on

**Vista**
- Every element is placed absolutely in its parent by left/top/right/bottom/width/height and margins. There is no flow, flexbox or grid. Free dragging matches this exactly; no layout modes are needed.
- The width rule (`UIElement.CalculateLayout`): `width` wins; otherwise `left` + `right` stretch; otherwise the parent's full width. Height works the same way. With both `left` and `right` set, `left` wins for position.
- `UIManager` loads only from file paths (`LoadUIAsync`) and takes its size from `GraphicsDevice.Viewport`.
- `UICssRewriter` renames properties (`transform` → `--v-transform`) and states (`:hover` → `.v-hover`) before AngleSharp sees them. **So never write a document back from the parsed DOM.** Edit the original text.
- `UIMotion.Reduced` is a global static, shared with the running game's UI.
- With `Reduced`, an endless animation shows its first frame (`Keyframes.cs:70`). `#hint-line` starts at `opacity: 0`, so freezing this way makes it invisible.
- `UIElement.HitTest` ignores `pointer-events: none` and nearly transparent elements. The editor needs its own picking.
- `reveal` and the text effects start only once they are on screen, and a reload starts them again.
- Restyling costs about 0.15 ms per element: roughly 25 ms for UIShowcase. Fine per edit, too slow for every mouse move.
- `font-size` is ignored. Fonts are fixed: default, monospace, display, heading, body, caption, hero.
- HTML parsing: self-closing tags do not close.

**Files**
- 18 documents. Line endings vary (LF and CRLF; `PunchGame.css` has both in one file). `UIShowcase.css` writes one rule per line, `MainMenu.css` one declaration per line. Edits must keep each style.
- No `@media`, `calc()` or `!important` anywhere today. `>` and `+` appear in a few files.
- `Engine.csproj:64` copies `Content\UI\**` as loose files, so a new document needs no `Content.mgcb` entry.
- Saved source files hot-reload in a running game (`GameUI`, every 0.5 s) in a development checkout.
- Three scripts create elements from code (`MainMenuScript`, `PauseMenuScript`, `SceneLoadingTestScript`). Those elements are not in the XML, so they cannot be edited here. Say so in the docs.

**Anvil**
- `ModelViewport.cs` + `ModelPreviewRenderer` + `EditorBridge.ModelGen.cs` is the pattern to copy: the engine draws into a render target, Avalonia shows the pixels and draws handles on top. `ScreenManager.Draw` calls `_bridge.RenderModelPreview()` before the main frame; the UI preview goes beside it.
- Tabs: `AvailableWorkspacePanels`, `IsWorkspace…View` and `OnSelectedWorkspaceTabChanged` in `MainWindowViewModel.cs`, plus the Window menu and host in `MainWindow.axaml`.
- Double-clicking `.xml`/`.css` in Assets goes to `OpenInTextEditor` (`MainWindow.axaml.cs:746`).
- `SpecDocument` has the right behaviour (revisions, authors, undo, recovery) but is JSON-only. Do not bend it to fit; copy its API shape.

## 3. Decisions

1. **The text is the truth.** An edit is a list of (file, start, length, new text). Undo keeps the previous texts of both files.
2. **Vista draws the preview.** No second renderer in Avalonia.
3. **Element identity:** the source scanner numbers elements. The *preview copy only* gets `data-v-src="12"` on each start tag. Never write that attribute to disk.
4. **No scripts in the preview.** Script-made looks are shown through states. "Play" runs the real thing.
5. **Where an edit goes:** by default, to the rule that already sets the value. If that rule matches more than one element, show "Changes 3 elements" with a one-click switch to "Only this one" (inline style).
6. **Dragging** moves the element through a temporary preview offset and writes the text once, on release: one drag, one undo step.
7. **Editor-only state** (hidden, locked, canvas size, chosen states) lives in `%LOCALAPPDATA%\Anvil\UiEditor\`, never in the document.
8. **Buttons are icons with a hover name** (`Iconed(...)`, `ToolTip.Tip`, `AutomationProperties.Name`). Trees are clearly indented. This is the user's standing preference.
9. **No new packages.** The code view is a plain text box, like the Map Editor's JSON tab.
10. **No new layout system.** Flexbox, `font-size` and responsive rules are out of scope.

## Phase 1: Document and preview engine (no UI yet)

### 1.1 Source scanner: `Vista/Editing/UISource.cs`
- XML: elements with ranges for the start tag, each attribute name/value, content and end tag. Handles comments, both quote types, void elements and unclosed tags.
- CSS: rules (selector list, body), declarations (name, value), comments, `@keyframes` with its frames, `:root` variables. Semicolons and braces inside quotes, `url()` and brackets do not end a declaration.
- Broken input gives a list of problems with line and column. It must never throw.
- `Preview(xml)` returns the text with `data-v-src` added.

**Verify** (add `UiEditorChecks` to `Tests/Components`; a scanner that damages files qualifies as breaking the editor): for all 18 documents, joining the scanned ranges gives the original bytes, and the element count equals AngleSharp's count for the body. List any mismatch instead of loosening the check.

### 1.2 Edits: `Vista/Editing/UIDocument.cs`
- Holds both texts, `Revision`, `IsDirty`, `Apply(baseRevision, edits, author, label)`, `Undo`, `Redo`, `History`, `Save`, `Changed`. Thread-safe like `SpecDocument`; same names for the same things.
- Operations: `SetAttribute`, `RemoveAttribute`, `SetText`, `SetDeclaration(rule, name, value)`, `RemoveDeclaration`, `SetInlineStyle`, `AddRule`, `RemoveRule`, `InsertElement`, `RemoveElement`, `MoveElement`, `Duplicate`, `Wrap`, `RenameClass`, `RenameId` (XML and CSS together), `ReplaceText`.
- New text copies its surroundings: same line ending, indentation, and one-line or multi-line rule style. Keep the BOM if there is one.
- Escape text and attribute values.
- Files changed outside the editor: if not dirty, reload; if dirty, ask "Keep mine / Load theirs". Never overwrite silently.
- Save through a temporary file then replace. If the second file fails, restore the first.
- Recovery copy in `%LOCALAPPDATA%\Anvil\Recovery`, as models have.

**Verify:** changing one declaration in every document alters only that value (compare before and after); undo returns identical bytes; editing `PunchGame.css` keeps its mixed line endings.

### 1.3 Loading from text, size, isolated motion (`UIManager.cs`)
- Split `LoadUIAsync` into reading files and `LoadTextAsync(xml, css, folder)`. File loading behaves exactly as before.
- Add `Point? ViewSize`, used instead of the viewport when set.
- Motion for the preview: set `UIMotion.Reduced` around the preview's `Update` and drawing on the game thread, and restore it in `finally`. The game's UI must not notice.
- Modes: **Settled** (default: entrances finished; endless animations advanced to a chosen time, so `#hint-line` is visible), **Playing**, **Restart**. Settled needs a small addition: a per-manager `PreviewTime` used by `Animate` when set.
- `Pick(point)`: all elements under the point, front to back, including `pointer-events: none` and transparent ones, following transforms, scrolling and clipping.

**Verify:** existing `VistaChecks` still pass. With the preview Settled, a game UI in the same process keeps animating.

### 1.4 Which rule wins: `Vista/Editing/UICascade.cs`
- For an element and property, list every declaration that sets it (inline, rules, inherited), winner first, with its source range. Match with the rewritten selector (`element.Matches`); use AngleSharp's own specificity, then order.
- Shorthands (`border`, `margin`, `background`, `border-radius`, `transition`) report as the source of their parts.
- Report how many elements the rule matches.

**Verify:** for every element of every document, the winner's value for left, top, width, height, color, background-color and opacity equals what AngleSharp cascades. Fix differences or list them in PROGRESS.md.

### 1.5 Preview renderer and bridge
- `Engine/Renderer/Helper/Editor/UiPreviewRenderer.cs`: its own `UIManager` and its own `UIRenderer`, sharing `GameUI.Effects` and `Fonts`. Order: update, prepare (glass and blur use their own targets), set target, clear to the backdrop, draw, restore targets, read back.
- Draw only when visible and changed, or playing (at most 30 per second). Reuse the target and buffers.
- Default canvas 1920×1080 at reference height 1080. Clamp any size to 3840×2160.
- After an edit keep the scroll offsets and the finished entrances. A failed load keeps the last good picture and reports the error.
- `EditorBridge.UiPreview.cs` + `IEditorBridge`: `SetUiPreviewVisible`, `EnqueueUiPreviewDocument(xml, css, folder, revision)`, `SetUiPreviewOptions(size, backdrop, motion, hidden, states)`, `ScrollUiPreview`, `SetUiPreviewDrag(elementId, offset, size)`, `TryGetUiPreviewFrame`, `GetUiPreviewLayout()` (id, corner points on the canvas, scroll and visibility, revision), `EnqueueCaptureUiPreview`. Every call that touches the engine is queued to the game thread. Update every other implementation of `IEditorBridge`, including test fakes.
- The layout carries a revision, so handles never use boxes from an older document.

**Verify:** a graphics check draws UIShowcase, DungeonHud and MainMenu to PNG; look at the pictures. DungeonHud and MainMenu match the same layer drawn by `GameUI` at the same size, apart from what their scripts change. Measure edit-to-picture time for UIShowcase: aim for under 100 ms.

## Phase 2: The UI Editor tab (first usable version)

### 2.1 Tab and files
- `UiEditorViewModel.cs`, `UiEditorView.axaml(.cs)`, `Controls/UiCanvas.cs`, `Services/UiDocumentStore.cs`. Register the tab and Window > UI Editor.
- Start page: list of documents, "New UI" (name, template: empty, HUD, menu), recent files.
- Double-clicking an `.xml` or `.css` under `UI/` opens this tab. Right-click keeps "Open in text editor". If only one of the pair exists, offer to create the other.
- Ctrl+S, Ctrl+Z, Ctrl+Y; the tab shows `*` when unsaved. Closing the tab or Anvil with unsaved changes asks first.
- `[HUMAN]` optional: a "UI" button on a script component that names a `GameUI.Open` path. Ask before building it.

**Layout**

```
+-----------------------------------------------------------------------+
| save undo redo | size 1920x1080 | zoom | backdrop | states | motion    |
+---------------+--------------------------------------+----------------+
| Tree          |                                      | Inspector      |
|  page         |                                      |  Layout        |
|    scroll     |               canvas                 |  Text          |
|      hero     |                                      |  Fill, Border  |
|        badge  |                                      |  Effects       |
|---------------|                                      |  Motion        |
| Add           +--------------------------------------+  Component     |
|  palette      | Code (XML | CSS)  Issues  History    |                |
+---------------+--------------------------------------+----------------+
```

Panels resize with splitters. Must work at 1366×768 with the side panels collapsed.

### 2.2 Canvas view
- Wheel scrolls the `scroll-view` under the mouse; if there is none, it moves the canvas. Ctrl+wheel zooms at the mouse. Middle-drag moves the canvas. Keys: fit, 100%.
- Sizes: 1920×1080, 2560×1080, 1280×720, 1024×768, custom. This is how anchors are tested.
- Backdrop: dark, light, checker, or a still of the scene viewport (needed for HUDs).

### 2.3 Tree
- Indented; shows id, else tag plus classes, plus the first words of its text. Search.
- Eye (hide) and lock per row, editor-only. A hidden element must be visibly marked as hidden "in the editor only".
- Drag to reorder and reparent; keep the element where it is on screen when its parent changes.
- Choosing an element scrolls the page to it.

### 2.4 Selecting and moving
- Click selects the front element. Clicking again at the same place goes to the next one below. Alt+click lists all of them. Skip locked and hidden ones, and skip empty elements covering the whole canvas that let clicks through (`noise-overlay`, `page-transition`).
- Shift adds. Drag on empty space selects by rectangle. Esc selects the parent.
- Move and eight resize handles; arrows move 1 unit, Shift+arrow 10. Shift while dragging holds one axis.
- **Keep the author's units and anchors.** An element placed with `right` gets a new `right`. A `%` value stays `%`. With `left: 50%; margin-left: -640px`, change the margin. Never add `left` to an element that uses `right`.
- Snap to parent edges and centre, siblings' edges and centres, equal gaps, and a grid; Ctrl turns it off. Show guide lines and the numbers.
- Align and distribute buttons for several elements.
- Rotated or scaled elements: moving works; resize handles only for unrotated elements. Tell the user why when unavailable.
- Several selected elements that share one rule cannot move to different places through that rule. Use inline `left`/`top` for them and say so in the status line.

### 2.5 First inspector
Position and size with unit pickers, a nine-point anchor picker, text, id, classes, and delete/duplicate/copy/paste (paste brings the CSS rules when the target document lacks them).

**Verify phase 2, in Anvil:** open UIShowcase, hide `#intro`, scroll to `#worlds`, move the second card, resize `.art`, change a title, undo everything: file unchanged. Save one move: `git diff` shows one changed value. A right-anchored element stays right-anchored at 2560×1080. Restore the test edits afterwards.

**Stop and report.** Give the user pictures and ask them to try it.

## Phase 3: Full inspector and states

### 3.1 Property rows
Every row shows its value, where it comes from (this element, `.card`, `:root`, inherited, default), and a reset. Hovering the source highlights all elements it affects. "Write to" offers the winning rule, only this element, another class on it, or a new class.

### 3.2 Controls for what Vista supports
- Layout: position, margins, z-index, overflow, display, visibility, clicks pass through.
- Text: font picker (from the font registry), alignment both ways, letter spacing, line height, case, wrapping, shadow, gradient text.
- Fill: colour with alpha, linear and radial gradient editor with stops.
- Border: width, colour, corners (together or one by one). Rounded borders use the top width and colour for all sides, so show one field then.
- Effects: opacity, shadows (list), blur, glass blur, blend, transform with origin.
- Transitions: property, time, easing, delay.
- Other declarations: a plain list, with "Vista ignores this" on unsupported properties such as `font-size`. Get the supported list from one table in Vista, next to `UIComputedStyle`, not from a copy in Anvil.

Dragging a colour or slider updates the preview live and makes one undo step.

### 3.3 Variables
A panel for `:root` variables: colours as swatches, number of uses, "make variable from this value". Colour pickers offer them first.

### 3.4 States
- Buttons: normal, hover, pressed, focus. While on, edits go to the `:hover` rule (created if missing).
- Find classes the CSS uses but the XML does not contain on that element (`#intro.gone`, `#nav.small`, `.link.current`, `.screen.active`, `#root.in-menu`) and offer them as switches. Preview only: never written to the XML.
- Save named sets ("Settings page open") in the local editor file. MainMenu needs this: every `.screen` is invisible until a class is added.

**Verify:** change `.card` and see 3 elements change; change only one; edit a hover colour; edit MainMenu's settings page with its state on; check the XML has no `active` or `v-hover` afterwards.

## Phase 4: Adding things

### 4.1 Component descriptions
- Extend registration in `ComponentLibrary.cs` with a description: name, group, icon, one line of help, starting XML, default size, attributes (name, type, default, range, choices) and whether the `data-` form is used. The old `Register(tag, create)` must still work for game code.
- Cover all 7 text effects, 6 shader surfaces, 7 behaviours, and scroll-view, marquee, dock, ui-slider, page-transition, focus-ring, pixel-image, `data-glass`/`data-backdrop`. Read the defaults from the component code, not from the docs.

**Verify:** a check that every registered tag and behaviour has a description, and that each starting XML loads without a log message.

### 4.2 Palette
- Basic: box, text, button, image, panel, progress bar. Then the components by group, each with a small still picture.
- Drag to the canvas or double-click. It goes into the container under the mouse and gets a readable unique class with its own rule.
- Image picker lists `Content/UI/**/*.png`.
- Behaviours (tilt, reveal...) are switches in the inspector with their fields below.

### 4.3 Repeats and templates
- "Repeat" makes N copies with a step in x and y (the three cards, four stats).
- "Save as template" stores XML and its rules under `Content/UI/Templates/`. Include menu, HUD bar, inventory grid, dialog and card row, using the look of existing scenes.

### 4.4 Code view
- XML and CSS tabs. Selecting an element moves to its tag and rule; moving the cursor selects the element. Changes apply after a 400 ms pause as one undo step. Text that does not parse stays in the box, marked, with the preview unchanged.

### 4.5 Issues
Self-closed tags; duplicate ids; unknown behaviours, fonts and properties; missing images; classes without rules; unused rules (as a note, since scripts may use them); text that does not fit; clickable elements outside the canvas; ids used by scripts but missing. Each issue selects its element.

**Script use:** search `Content/Scripts/*.cs` and `Engine/Logic/*.cs` for the document's `GameUI.Open("UI/X"` and, in those files, quoted ids and classes. Show a small mark in the tree. Before a rename or delete, warn with file and line; do not edit the script. Names built in code (`"#nav" + i`) also need a prefix match, marked "possibly used".

**Verify:** build a small pause menu from nothing without typing code, save, and open it from a scene. Renaming `#dock` in UIShowcase names `UIShowcaseScript.cs`.

**Stop and report.**

## Phase 5: Motion

- 5.1 Play, pause, restart, speed and time slider for the preview; "Replay entrance" on one element.
- 5.2 Keyframe editor: choose or create an animation, a timeline with stops, values per stop (Vista animates opacity, blur, transform, background and colour), easing, length, repeat. Look at `ClipTimeline.cs` first and share what fits.
- 5.3 Interact mode: the mouse goes to the preview, so hover, tilt, scrolling, sliders and the dock really work. Esc leaves it.
- 5.4 Play in scene: when unsaved, offer to save, then start Play. While playing, a save hot-reloads.

**Verify:** in UIShowcase change `drip`, see it live, undo. Interact mode tilts a card and drags a slider without changing the file.

## Phase 6: Assistants, final test, documents

### 6.1 MCP tools: `UiTools.cs`
`ui_get_schema`, `ui_list`, `ui_open`, `ui_get` (outline or elements with their boxes), `ui_edit` (operations from 1.2, `baseRevision`, dry run), `ui_preview` (PNG; size, scroll, states, element), `ui_check`, `ui_save`. Undo and redo as `ui_undo`, unless `documents_undo` can take both kinds cleanly. Follow the conventions of `MapTools.cs`; edits by an assistant show the dot on the tab. Register in `EditorMcpHost.cs`. `[HUMAN]` enabling MCP writes in Window > MCP.

### 6.2 Regression run
Build the solution, run all component checks including `--graphics`, open each of the 18 documents in the editor, and play UIShowcase, MainMenu, DungeonHud and ComponentGallery. Run independent steps at the same time where they do not both need the engine.

### 6.3 Final test
On a copy named `UIShowcaseEditorTest`, using only the editor:
1. Add a "Reviews" section between `#numbers` and `#signals`, 700 tall, moving the later sections down ("Insert space here" may need building; log it if so).
2. Give it a kicker, a split-text heading, three glass cards made with Repeat, a hover state and staggered reveals.
3. Change `--accent` and check everything follows.
4. Check at 1280×720 and 2560×1080.

Then compare the files with the originals: only intended lines differ. Record what was awkward in `Docs/Research/UIEditor/TOOL_FEEDBACK.md`: what you tried, what happened, what would have been easier. Fix small things right away. Ask the user before deleting the copy.

### 6.4 Documents
`Docs/markdown/UI_Editor.md` (new), `VistaUI_Architecture.md`, `UI_Components.md` (attributes from 4.1), `Engine_Wiring.md`, `Docs/Agent/Repo_Map.md`, `Recipes.md`, `Architecture.md`, `ISSUES.md`, `CHANGELOG.md` (signed "- Claude"), and the engine and editor versions in `README.md` (MAJOR.MINOR.PATCH).

## Risks

| Risk | What to do |
|---|---|
| Editing damages hand-written files | 1.1 and 1.2 checks come first; do not start phase 2 with them failing |
| Preview changes the game's UI | Own manager and renderer; global motion flag restored; test with a game UI open |
| Readback slows the editor | Draw only on change; if over budget, draw at the visible size instead of the canvas size |
| Rewritten CSS and source disagree about the winner | The 1.4 comparison over all documents |
| User changes a shared class without noticing | Count of affected elements always visible beside the field |
| Scripts add elements or classes the editor cannot see | States, script marks, and a clear line in the docs |

## If it gets too big, cut in this order

5.2 keyframe editor, 4.3 templates (keep Repeat), 6.1 MCP tools, gradient stop editor (keep a text field), equal-gap snapping. Do not cut: 1.1 and 1.2 checks, "changes N elements", states, script warnings, asking before losing unsaved work.

## Done when

- UIShowcase opens, and everything in the first table works as stated.
- One small change gives a one-value diff in all 18 documents.
- A new menu can be made without typing XML or CSS.
- The 6.3 section was made in the editor, and the feedback file is written.
- Checks pass and the documents are updated.
