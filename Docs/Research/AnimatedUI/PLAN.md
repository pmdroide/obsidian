# Animated UI: motion, shaders and components for Vista, plus a showcase

> **How to use this document.** It is written for an implementing agent (Sonnet). Do the tasks in order, one at a time, and tick them in `PROGRESS.md` next to this file (create it in task 0.1). Each phase says when it is done. If a task turns out to be wrong or much bigger than described, stop and report instead of designing something else.
>
> **Status:** planned, nothing built.

## Goal

An example game UI that feels like a modern React landing page (the kind built with Framer Motion or React Bits), running inside the engine: shader backgrounds, text that animates letter by letter, cards that tilt towards the mouse, magnetic buttons, sections that reveal while scrolling.

It is built from **reusable components**, so a game menu can use them with one line of markup:

```html
<aurora-bg colors="#5b2bff #00d1ff #ff4fd8" speed="0.4"></aurora-bg>
<split-text class="title" effect="rise" stagger="28">Build worlds that move</split-text>
<div class="card" data-use="tilt spotlight reveal" data-tilt="10">...</div>
```

Three deliverables: (1) motion and shader support in Vista, (2) a component library, (3) the showcase scene.

**Out of scope:** flexbox/grid (Vista layout stays absolute), JavaScript or JSX, images in CSS (`url()`), glass that blurs the 3D scene, an Anvil UI editor.

## What exists today (checked 2026-12-22)

- Vista (`Vista/UI/*`, about 1 360 lines) draws XML/CSS with `SpriteBatch`: absolute layout, colours, gradients snapped to 4 directions with evenly spaced stops, square borders, text, one transition easing. No transforms, keyframes, rounded corners, shadows on boxes, clipping, blur or shaders. `font-size` is ignored.
- `GameUI` (`Engine/Logic/GameUI.cs`) opens documents for scripts, scales a 1080-high canvas to the window and reloads the XML/CSS on save.
- `UIElement.RuntimeOpacity` and `RuntimeOffset` animate without restyling.
- 15 UI documents exist. None uses `transform`, `animation`, `filter`, `border-radius`, `box-shadow`, `overflow`, `z-index` or `:hover`, so adding support for these can't change how they look.

### AngleSharp.Css, tested with the versions Vista uses

| Finding | Consequence |
|---|---|
| Computing any `transform` with `translate` throws a `NullReferenceException`, which today hides the element | Never let AngleSharp see it: rename on load (decision 1) |
| `filter`, `backdrop-filter`, `mix-blend-mode`, `clip-path`, `background-clip` and unknown properties are dropped | Rename them too |
| `border-radius`, `animation` and `transition` are empty in the **computed** style but present in the **cascaded** one | Read all new properties from the cascaded style |
| Custom properties (`--x`) appear only in the cascaded style, raw, are **not inherited**, and `var()` inside them is not resolved | Vista does its own inheritance and `var()` lookup |
| `@keyframes` parses, and custom properties inside the frames survive | Read keyframes from `ICssKeyframesRule` |
| Gradient stops keep their percentages and angle in the cascaded style; the computed one turns them into window pixels | Read gradients from the cascaded style |
| Unknown tags (`<my-card>`) and their attributes survive | Custom tags are the component syntax |
| One restyle costs about 0.17 ms per element | **Animation must never change classes, attributes or styles per frame, and text must not be split into one element per letter** |

## Design decisions (already made; do not reopen)

1. **Rewrite on load, like `RewriteRadialGradients`.** `transform`, `transform-origin`, `animation`, `filter`, `backdrop-filter`, `mix-blend-mode` and `background-clip` become `--v-<name>`, in stylesheets, keyframes and `style="..."` attributes of the XML. `transition` keeps working as is, and transitions `transform` and `filter` too. `:hover`, `:active` and `:focus` become the classes `.v-hover`, `.v-active` and `.v-focus`.
2. **Hover classes only go on interactive elements**: `button`, `a`, `[data-hover]`, `[data-use]`. Setting them restyles that subtree once, not every frame.
3. **Motion values live on `UIElement`, not in the DOM.** Final value = CSS value (transitions, keyframes) combined with the runtime value that components and scripts write.
4. **Transform is a fixed set**: translate (px or % of own size), scale, rotate, rotateX, rotateY, perspective. Always applied as scale, then rotate, then translate about `transform-origin`, whatever order the CSS lists. Interpolate each part on its own.
5. **Shaders are pixel shaders on a `SpriteBatch` quad**, compiled through `Content.mgcb` from `Engine/Content/Shaders/UI/`. Vista stays independent of the engine: the host registers them in a `UIEffectRegistry`, like `UIFontRegistry`.
6. **`UIRenderer` wraps `SpriteBatch`** and restarts the batch only when transform, effect, blend state or scissor change. An element with none of the new features takes today's path.
7. **Blur, glass and clipped text need a texture first.** Those are drawn in a **prepare pass at the start of the frame**, before the 3D renderer, because switching render targets clears the back buffer (`ScreenManager.Draw` already does this for the Model Editor picture).
8. **Glass blurs the UI's own background**, not the 3D scene: the element marked `data-backdrop` is drawn at quarter size, blurred once per frame, and shared by all glass panels of the document.
9. **Two kinds of component.** A **tag** draws something or owns children (`<aurora-bg>`). A **behaviour** is added to any element with `data-use="tilt reveal"` (like `motion.div`).
10. **Everything uses delta time** and gives the same result at 30 and 144 FPS. One `UIMotion.Reduced` switch jumps animations to their end and stops shader time.
11. **Write our own shaders and components.** React Bits is an inspiration for the kind of effect; don't copy its source.

---

## Phase 0: prepare

**0.1** Create `PROGRESS.md`. Run `git status`: the performance work (`Docs/Research/Performance`) touches `ScreenManager.cs` and may still be uncommitted. Don't start on top of someone else's unfinished edits in that file; ask. Take a `--shot` with `--play` of MainMenu, PunchTest and SceneLoadingTest as "before" pictures.

**0.2 Spike, throwaway (one sitting).** Prove these in the engine before building on them:
- a `ps_5_0` pixel-only effect passed to `SpriteBatch.Begin(effect: ...)` works with SpriteBatch's own vertex shader (inputs `SV_Position`, `COLOR0`, `TEXCOORD0`);
- a perspective matrix as `transformMatrix` draws a tilted quad. Zero the matrix's Z output so the quad isn't clipped;
- a render target filled at the start of `ScreenManager.Draw` can be drawn in `GameUI.Draw`.

If one fails, stop and report with what you saw.

## Phase 1: Vista motion and drawing

### 1.1 Rewriter and style values
`Vista/UI/UICssRewriter.cs` (decision 1; move `RewriteRadialGradients` in and keep its public name working). Skip comments and strings, match whole property names only (`transform` but not `text-transform`), and rewrite `:hover` in selectors only.

`UIComputedStyle` gains: border radius (4 corners, px or %), box shadows (up to 2, with spread and `inset`), transform and origin, animation list, transition easing and delay, blur filter, backdrop blur, blend mode (`normal`, `screen`, `plus-lighter`), text gradient (`background-clip: text`), `overflow: hidden`, `z-index` (among siblings), and custom properties. Gradients get any angle and real stop positions. **Existing documents must keep their look:** the changed gradient code must produce the same pixels for 4-direction gradients with evenly spaced stops.

`var()` lookup walks up the parents. `RootView` is `<body>`, so also read the `<html>` element for `:root` variables.

### 1.2 Motion
- `Vista/Motion/Easing.cs`: `linear`, `ease`, `ease-in`, `ease-out`, `ease-in-out`, `cubic-bezier()`, `steps()`, and `spring(stiffness, damping)`.
- `Spring.cs`: float and `Vector2` springs that stay stable when `dt` is large (cap the step).
- `Keyframes.cs`: plays `@keyframes` on opacity, transform, blur, colour and background colour, with delay, iterations, direction and fill mode. Restarts when the animation name changes or the element reappears after `display: none`.
- Transitions with a timing function or delay use it. Without one they keep today's exponential ease, so existing menus feel the same.
- `UIElement` gains `RuntimeTransform`, `RuntimeBlur` and `RuntimeColor`.
- `UIMotion.Reduced`.

### 1.3 `UIRenderer` and `UIBox.fx`
- `Vista/Render/UIRenderer.cs` (decision 6) and `UIEffectRegistry.cs`. `GameUI.Draw` calls it instead of beginning the batch itself. Load the effects in `ScreenManager` next to `LoadUIFonts`.
- `Shaders/UI/UIBox.fx`: signed distance rounded box with fill, gradient, border, outer and inner shadow, antialiased with `fwidth`. Used when an element has a radius, a box shadow or a rotated/tilted transform.
- `overflow: hidden` clips with the scissor rectangle. A rotated parent or rounded corners don't clip; document that.
- Elements fully outside the canvas are not drawn (the page scrolls through several screens).
- Text is rounded to whole pixels only while nothing moves it; otherwise slow motion jitters.

### 1.4 Hit testing and pointer
- `UIPointer` per document: position, delta, pressed, and the hovered chain. It raises enter, leave, press, release and click. `GameUI` feeds it from `GameInput`. Only the topmost layer under the mouse gets events, none while the console is open.
- Hit testing applies CSS and scroll transforms, but **ignores `RuntimeTransform`**. A card that tilts under the mouse must not lose its own hover.

### 1.5 Prepare pass
`GameUI.Prepare()` at the start of `ScreenManager.Draw`: element blur, text gradient masks and the shared backdrop (decisions 7 and 8). Render targets come from a small pool, are rebuilt on resize and freed with the document. Nothing to prepare means no render target switch at all.

**Phase 1 is done when** `VistaChecks` covers the rewriter, transform and shadow parsing, `var()` from `:root`, easing end points, a spring at 30 and 144 FPS, keyframe sampling, and hit testing under scale and scroll; all component checks pass; and the three "before" pictures are unchanged.

## Phase 2: component system

`Vista/Components/UIComponent.cs`:

```csharp
public abstract class UIComponent
{
    public UIElement Element { get; }
    public UIManager UI { get; }
    protected float Number(string attribute, float fallback);     // also Text, Flag, Colors
    protected virtual void OnMount() { }                          // may add child elements once
    protected virtual void OnUpdate(float dt, UIPointer pointer) { }
    protected virtual void OnDraw(UIRenderer r) { }               // between background and children
    protected virtual void OnPointerEnter() { }                   // also Leave, Press, Release, Click
    protected virtual void OnUnmount() { }
}
UIComponents.Register("aurora-bg", () => new ShaderBackground("Aurora"));   // tag
UIComponents.RegisterBehaviour("tilt", () => new Tilt());                   // data-use
```

- Documents load on a worker thread, so mount on the game thread in the first `Update`. `Refresh()` keeps the components of elements that stay and unmounts the rest. A hot reload unmounts everything and mounts the new document.
- A component that throws is switched off and logged. It must not stop the frame.
- Scripts reach one with `ui.Get("#title").Component<SplitText>()` and can register their own.
- `UIManager` gains `event Action<IElement> Clicked`, so scripts don't have to hit test.

**Done when** checks cover mount, attribute reading, unmount on `Refresh`, behaviours, and a throwing component.

## Phase 3: component library

Each has defaults that look good without any attribute. Put them in `Vista/Components/`.

**Text** (per-glyph drawing in one `GlyphText` helper: position, opacity, scale, rotation and colour per letter; the DOM keeps one element)

| Tag | Effect | Attributes |
|---|---|---|
| `split-text` | letters or words enter one after another: `rise`, `fall`, `scale`, `wave` | `effect by stagger duration delay` |
| `blur-text` | words sharpen into place | `stagger blur` |
| `shiny-text` | a light band sweeps across | `speed angle` |
| `gradient-text` | moving colour gradient | `colors speed` |
| `decrypt-text` | random characters settle into the text | `speed`, `on="view/hover"` |
| `count-up` | number counts to its value | `to from decimals suffix duration` |
| `rotating-text` | words swap in place | `words interval` |

**Shader surfaces** (`Shaders/UI/<Name>.fx`, shared `UICommon.fxh`; common parameters `Time, Resolution, Mouse, ColorA, ColorB, ColorC, Intensity`; output premultiplied colour)

| Tag | Look |
|---|---|
| `aurora-bg` | soft vertical light curtains |
| `mesh-gradient` | slowly folding silk-like colour blobs |
| `dot-grid` | dots that grow and light up around the mouse |
| `light-rays` | rays from above that lean towards the mouse |
| `liquid-metal` | flowing chrome bands, for small areas such as a badge |
| `noise-overlay` | faint film grain that hides gradient banding |

**Behaviours** (`data-use`)

| Name | Effect |
|---|---|
| `reveal` | fade, rise and unblur when scrolled into view (`data-delay`, `data-from`) |
| `tilt` | 3D tilt towards the mouse with a moving highlight, on a spring |
| `spotlight` | radial light follows the mouse inside the card |
| `magnetic` | the element is pulled towards a nearby mouse |
| `glow-border` | a light travels along the border |
| `ripple` | ring from the click point |
| `parallax` | moves slower or faster than the page (`data-depth`) |

**Structure:** `scroll-view` (wheel, keys, stick and drag; eased; fires `reveal`; shows a thin progress bar), `marquee` (endless row, slows on hover), `dock` (icons grow near the mouse), `page-transition` (a dissolve shader covers the screen, runs an action, uncovers), `focus-ring` (one ring that slides to the focused element).

**Keyboard and gamepad:** `UIFocus` moves between `[data-focus]` elements with arrows, D-pad and Tab, adds `.v-focus`, scrolls it into view, and Enter/A clicks. Behaviours treat focus like hover, so tilt and glow also work without a mouse.

Order: `split-text`, `aurora-bg`, `reveal` and `scroll-view` first, then put them on a page and look at it before writing the rest.

**Done when** every component is on a plain test page `Content/UI/ComponentGallery.xml` and was looked at in a picture.

## Phase 4: the showcase

`Content/UI/UIShowcase.xml` + `.css`, `Content/Scripts/UIShowcaseScript.cs` (id `ui-showcase`), `Content/Scenes/UIShowcase.obsc` (camera and one light; the UI covers the screen). Add the scene at the end of `SceneList.json`, so MainMenu > Scenes lists it.

It is a landing page for a **fictional game**, "Lumen Drift". Don't use real brands.

**Art direction**
- Near-black blue `#07080d`, text `#eef0ff`, muted `#8b90a8`. One accent gradient, violet `#6d4bff` to cyan `#27d3ff`, with warm `#ff7a59` only for the main button.
- A 1280-wide centred column on the 1080-high canvas. Generous empty space, 20 px card radius, thin 1 px borders at 10 % white.
- New font `hero`: Bahnschrift, about 150 px, printable ASCII only. Existing families for the rest. SpriteFonts blur when enlarged, so animate scale up **to** 1, never above about 1.05.
- **One main effect per section.** Supporting motion is small and lasts 200 to 700 ms. If everything moves, nothing stands out.

**Page, top to bottom**

| # | Section | Shows |
|---|---|---|
| 0 | Intro: `count-up` to 100, then `page-transition` opens the page (under 1.5 s, any key skips) | page-transition |
| 1 | Hero: aurora, badge, two-line `split-text`, `blur-text` subtitle, two magnetic buttons, scroll hint | first impression |
| 2 | `marquee` of made-up genre words | marquee |
| 3 | Features: 3 cards with tilt, spotlight and staggered reveal, each with its own small shader art | behaviours |
| 4 | Shader lab: large rounded preview, `dock` to switch the shader, 3 sliders for speed, intensity and colour | live shader parameters |
| 5 | Numbers: 4 `count-up` values over `dot-grid` | count-up |
| 6 | Glass: glass panels over a moving `mesh-gradient`, with `decrypt-text` | backdrop blur |
| 7 | Closing: large `gradient-text`, glowing button that replays the page, back to menu | glow-border |

A fixed glass navigation bar shrinks after the hero and its underline slides to the current section. A small switch in it turns **Reduced motion** on. Esc goes back to the MainMenu scene (in Anvil it does nothing).

Public script field `StartSection` (0 to 7) opens the page there with the intro skipped. It is for working on one section and for taking pictures.

**Done when** it works at 1280x720, 1920x1080, 2560x1440 and 4:3 without overlaps, by mouse only, keyboard only and gamepad only; and editing the CSS while it runs reloads without errors or doubled components.

## Phase 5: polish and performance

1. **Look at it.** One `--shot --play` per section (temporary scene copies with `StartSection` set), plus 4 frames of the hero entrance (`--frames 10, 25, 45, 90`). Check alignment, contrast of text over shaders, cut-off glows, banding. Fix and repeat until nothing obvious is left. Then use the `Player` agent or the `run-obsidian` driver for scrolling, hovering and clicking, which a still picture can't show.
2. **Budget** at 1920x1080, Release, for the whole UI in every section: **at most 1.5 ms CPU and 2 ms GPU**. Measure with `--bench` and the existing `GameUI` and `GameUIDraw` scopes; add `GameUIPrepare`. If a shader is too expensive, draw it at half size through the prepare pass. No allocations per frame from Vista once the page is settled.
3. **Old UIs:** the three "before" pictures still match, and opening one of those documents costs no more than before.

## Phase 6: docs

- `Docs/markdown/UI_Components.md`: every component with its attributes and a copy-paste line, how to write your own, how to add a UI shader. Update `VistaUI_Architecture.md` (new CSS, limits, renderer, prepare pass).
- `Repo_Map.md`, `Recipes.md` ("animate a menu", "add a UI component"), `Engine_Wiring.md`, `CHANGELOG.md`, `README.md` version (minor bump), `ISSUES.md` for what is left.

## Traps

1. HTML has no self-closing custom tags: `<aurora-bg></aurora-bg>`, never `<aurora-bg/>`.
2. Unused effect parameters are removed by the compiler: always `Parameters["X"]?.SetValue(...)`.
3. SpriteBatch blends premultiplied colour. A shader that returns straight colour gets bright fringes.
4. SpriteBatch applies effect parameters when the batch **ends**. Set, draw and end for each shader quad.
5. An element's first layout snaps instead of animating. Entrances use keyframes or a component, not a class added in the same frame.
6. The pause menu stops scripts, not UI. Decide with `DeltaTime` from `GameUI.Update`, not from the script.
7. Pass shaders a wrapped time (for example modulo 3 600 s), or they get jerky after hours of play.
