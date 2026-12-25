# UI components

Ready-made Vista components: animated text, shader backgrounds, behaviours and layout pieces. Use them with one line
of markup. `Content/UI/ComponentGallery.xml` shows them side by side and `Scenes/UIShowcase.obsc` uses them in a full
page (`Content/UI/UIShowcase.xml`, `Scripts/UIShowcaseScript.cs`; the script's `StartSection` 1-7 skips the intro and
`Document` opens another document).

Never write a custom tag self-closing (`<aurora-bg></aurora-bg>`, not `<aurora-bg />`): the document is HTML.
Elements are still positioned by CSS (`left`, `top`, `width`, `height`). Attributes may also be written `data-name`.

## Editing visually

Window > **UI Editor** in Anvil (or double-click a `.xml`/`.css` under `Content/UI`).

| To | Do |
|---|---|
| Select | Click. Click again for the element below, Alt+click for a list, Shift to add, drag on empty space for a box, Esc for the parent |
| Move or resize | Drag, or the handles. Arrows move 1 (Shift 10). Shift keeps one axis, Ctrl turns snapping off |
| Pan and zoom | Wheel (over a scrolling page it scrolls it), middle-drag, Ctrl+wheel, Fit, 100% |
| Rearrange | Drag a row in the tree onto another (middle: inside; top or bottom edge: before or after) |
| Hide or lock while editing | The eye and lock in the tree. Neither is saved to the files |

A change goes to the rule that already sets the value, so it can change several elements; the inspector says how many, and **Only this one** writes to the element's `style` instead. No scripts run in the editor.

## Text

One element stays one element; the letters are animated while drawing. Entrances start when the element scrolls
into view. With `background-image` + `background-clip: text` the letters take the gradient.

| Tag | Attributes | Example |
| --- | --- | --- |
| `split-text` | `effect` rise/fall/scale/wave, `by` letter/word, `stagger`, `duration`, `delay` (ms) | `<split-text effect="rise" stagger="28">Title</split-text>` |
| `blur-text` | `stagger`, `delay` (ms), `blur` | `<blur-text delay="300">Subtitle</blur-text>` |
| `shiny-text` | `speed` (sweeps a second) | `<shiny-text>New season</shiny-text>` |
| `gradient-text` | `colors`, `speed` | `<gradient-text colors="#6d4bff #27d3ff">Go</gradient-text>` |
| `decrypt-text` | `speed` (letters a second), `on` view/hover | `<decrypt-text on="hover">SECRET</decrypt-text>` |
| `count-up` | `to`, `from`, `decimals`, `prefix`, `suffix`, `duration` (s) | `<count-up to="128" suffix="%"></count-up>` |
| `rotating-text` | `words` (`a\|b\|c`), `interval` (s) | `<rotating-text words="fast\|bright"></rotating-text>` |

## Shader surfaces

Attributes: `colors` (up to three; or the CSS variable `--colors`), `speed`, `intensity`. They follow the mouse and
take the element's `border-radius`.

`aurora-bg`, `mesh-gradient`, `dot-grid`, `light-rays`, `liquid-metal`, `noise-overlay`

```html
<aurora-bg colors="#5b2bff #00d1ff #ff4fd8" speed="0.4"></aurora-bg>
```

## Behaviours (`data-use`, several allowed)

| Name | Does | Attributes |
| --- | --- | --- |
| `reveal` | Fades and rises in when scrolled into view | `data-delay` (ms), `data-from` up/down/left/right/scale, `data-blur` |
| `tilt` | 3D tilt towards the mouse with a highlight | `data-tilt` (degrees) |
| `spotlight` | A light follows the mouse inside | `data-color`, `data-range` |
| `magnetic` | Pulled towards a nearby mouse | `data-range`, `data-strength` |
| `glow-border` | A light runs round the border | `data-color`, `data-speed`, `data-width` |
| `ripple` | A ring spreads from a click | |
| `parallax` | Scrolls slower or faster than the page | `data-depth` |

```html
<div class="card" data-use="tilt spotlight reveal" data-tilt="10">...</div>
```

## Structure

| Tag | Does |
| --- | --- |
| `scroll-view` | Wheel and drag scrolling (`step`, `nodrag`), progress line, keeps the focused element visible. `ScrollTo`/`ScrollBy` from scripts |
| `marquee` | Endless row of its children (`left: 0`): `speed`, `gap` |
| `dock` | Items grow near the mouse; a click selects (`.selected`), `Changed` event |
| `ui-slider` | 0..1 slider (`value`, `color`), `Changed` event; left/right while focused |
| `page-transition` | `Run(action)` covers with a dissolve, runs the action, uncovers |
| `focus-ring` | A ring that slides to the focused element |

## Pictures

| Tag | Does |
| --- | --- |
| `pixel-image` | Pixel art, as large as fits in whole multiples of its pixels, hard edges: `<pixel-image src="Icons/axe.png">` |
| `image` | An ordinary picture, smoothly filtered: `<image src="Art/title.png" fit="cover">`. `fit`: `contain` (default), `cover`, `fill`. No closing tag (the parser reads it as `img`) |

`src` is relative to the document's folder and scripts may change it. Give the element a size in CSS.

## Focus, glass and reduced motion

- Elements with `data-focus` are reached with the arrows, D-pad and Tab; Enter, Space or gamepad A clicks them.
  Behaviours treat focus like hover, and the element gets `.v-focus` (write `:focus`).
- Glass: give the panel `data-glass` and `backdrop-filter: blur(24px)`. It blurs only the **one** element marked
  `data-backdrop` (not the 3D scene, not other UI), and must not be inside it.
- `UIMotion.Reduced = true` jumps entrances to their end and stops shader and loop motion.

## Scripts

```csharp
ui.Clicked += element => { if (element.Id == "play") Play(); };
var title = ui.Component<SplitText>("#title");   // null until the first UI update after a load
title?.Restart();
```

Components are mounted on the game thread at the first update after a load and re-created on hot reload, so wire
events again after `ui.Loaded`.

## Writing a component

```csharp
public sealed class Pulse : UIComponent
{
    protected override void OnUpdate(float dt)
    {
        UITransform t = Element.MotionTransform;   // reset every frame, so behaviours add up
        t.ScaleX *= 1 + MathF.Sin(UI.Time * 4) * Number("amount", 0.05f);
        t.ScaleY = t.ScaleX;
        Element.MotionTransform = t;
    }
}
UIComponents.RegisterBehaviour("pulse", () => new Pulse());   // or UIComponents.Register("my-tag", ...)
```

Hooks: `OnMount`, `OnUpdate`, `OnDraw` (above the background), `OnDrawOver` (above the children), pointer enter,
leave, press, release, click, `OnUnmount`. A component that throws is switched off and logged. Never change classes,
attributes or styles every frame: a restyle costs about 0.17 ms per element.

## Adding a UI shader

1. Write `Content/Shaders/UI/Name.fx`, a pixel shader only; include `UISurface.fxh` for the surface parameters
   (`Time`, `Size`, `Mouse`, `ColorA/B/C`, `Intensity`, `Radii`). Output premultiplied colour.
2. Add it to `Content.mgcb` and to the list in `ScreenManager.LoadUIFonts`.
3. `UIComponents.Register("my-bg", () => new ShaderSurface("Name", "#fff #000 #f00"));`

## Limits

- Clipping (`overflow: hidden`) is a rectangle: rounded or rotated elements don't clip to their shape.
- A rounded border uses the top border's width and colour all round.
- One backdrop per document. Hit testing follows CSS and scroll transforms, not component motion, and ignores
  perspective.
- No flexbox or grid, no `url()` images.
