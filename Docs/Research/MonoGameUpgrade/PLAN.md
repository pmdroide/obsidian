# MonoGame 3.8.6.1, then Vulkan and DirectX 12: Implementation Plan

For the implementing agent. Read `CLAUDE.md` first. Work through the phases in order; each one ends with a working engine and editor on DirectX 11, so you can stop after any of them.

Everything under **Verified** was run on 2026-12-24 in scratch copies on an RTX 3060. The pieces are in `prototype/`.

## Goal
1. The project runs on MonoGame 3.8.6.1 with DirectX 11, and looks and behaves as it does today.
2. The same code can also be built for Vulkan, then for DirectX 12.
3. DirectX 11 stays the default until the new backend passes the gate in phase 6.

**Not in this plan:** Linux or macOS, ray tracing, compute shaders, removing DirectX 11.

## Decisions (already made; do not reopen)
| Decision | Why |
|---|---|
| Update the version first, alone, in its own commit | A difference on screen then has one possible cause. |
| **Vulkan before DirectX 12** | Same C# work, far less shader work: after simple edits 48 of 49 shaders compile for Vulkan, 24 for DX12. |
| Standalone game before Anvil | It needs no window embedding. |
| One backend per build, chosen by an MSBuild property | MonoGame picks the backend by package; there is no switch at run time. |
| One set of shader files with macros | Two copies would drift apart. |

## Verified
**Version 3.8.6.1 on DirectX 11**
- The whole solution, Anvil included, builds with no C# changes. All 49 shaders and 22 models build.
- `AssimpNetter` must go to 6.0.5, or restore fails (NU1605).
- Component checks pass. `--forward-graphics` passes (23 checks).
- 18 of 22 models are byte-identical to today's. `ERRORText` differs by rounding.
- **`Wolf` breaks:** its bones are turned 90 degrees and a ragdoll check fails. Assimp 6 gives bone offsets relative to the mesh; Assimp 5 included the mesh node's transform. This affects any rigged file whose mesh node is rotated, which is common from Blender. With the fix in `prototype/upgrade.diff` the check passes.
- **`arrow` and `arrowRound`** lose their root rotation, because `FbxImporter.IgnoreFbxUpDirection` defaults to true. The gizmos draw raw vertices, so they do not change, but any other Z-up FBX would. A `.mgcb` cannot set importer properties, so it takes a small importer class of our own.

**Vulkan and DirectX 12**
- Shaders must use `vs_6_0`/`ps_6_0`; anything else is an error.
- **Default values in shaders arrive as 0** (MonoGame #9471). Confirmed on both. 234 values in our shaders have one, and 11 of them are never set from C#.
- **`Window.Handle` is an SDL pointer, not an HWND.** Code that passes it to Win32 fails silently.
- **`RunOneFrame` draws but reads no window events:** no keyboard, no resize. `Game.Run()` on its own thread does both.
- With the real HWND and `Run()`, a window embedded in another program's window survived 150 quick resizes on both backends, ended at the right size and received keys. That was one triangle, not our renderer.
- `ContentManager` refuses absolute root folders.
- **DX12 only:** every texture needs its own sampler (by `Texture = <X>`, or the same register number). A shared sampler, or a texture only read with `Load`, fails with "Sample name is empty". Still so in 3.8.7-preview.1 and on the development branch.

**Already failing today, on an unchanged copy**
- `--graphics` stops at "the document is filled in: settings rows..." (`PauseChecks.cs:242`), so checks after it do not run.
- `--destruction --graphics` stops at "three heavy punches in a row...".
- `--modelgen --graphics` stopped at "the figure imports" in both scratch copies. It may only be the copy's location; check it in the real checkout.

**Not tested:** our renderer on Vulkan or DX12, frame times, gamepads, video intros, publishing, other graphics cards.

---

## Phase 0: Baseline
1. Create the branch `monogame-3.8.6`. Start `PROGRESS.md` in this folder: what is done, numbers, surprises.
2. Fix or explain the three failing checks above, so that `--graphics` runs to the end. Without that, later phases are partly blind.
3. Save reference pictures from the current version with `LookDevCapture`: at least a lit interior, an outdoor scene with water and fog, particles, a skinned character, glass, and a Vista menu. Same camera, fixed time.
4. Save `--bench` results for the same scenes.
5. Copy the built `.xnb` models somewhere outside `bin`, to compare in phase 1.

## Phase 1: MonoGame 3.8.6.1 on DirectX 11
1. **Versions:** 3.8.6.1 in `Engine.csproj` (two packages), `Vista.csproj`, `ContentPipeline.csproj` (two packages) and `Engine/dotnet-tools.json`. `AssimpNetter` 6.0.5.
2. **Which `mgcb`:** `AssetImporter.FindMgcbDll` takes the highest version in the user's NuGet cache, compared as text. After this update, an older checkout on the same computer would use the new `mgcb`, and "3.8.10" sorts below "3.8.4". Make it use exactly the version in `dotnet-tools.json`, and fall back to the highest one by `System.Version`.
3. **Importer:** add `ObsidianFbxImporter` (from the diff) and use it for every `.fbx`: in `Content.mgcb`, in `AssetImporter`'s entries, and in the Model Editor's load. Users' old manifests that say `FbxImporter` must keep building.
4. **Bone offsets:** add `BindToScene` in `SkinnedModelProcessor`. The prototype uses the first skinned mesh; handle files whose skinned meshes have different node transforms, and check it together with **Engine Space**.
5. Delete `Engine/Content/bin` and `obj` once, so nothing old is reused.
6. Update the comment about MonoGame 3.8.4 in `FbxAnimationReader`, and check that its workaround is still needed.

**Verify**
- All check groups, with the same results as in phase 0.
- Every model against the saved ones: vertices, bind pose, and each clip at three times, within 0.1 mm. Do not rely on bytes: the fixed `Wolf` passes its check but is not byte-identical, and 141 bytes were not explained. Find out why.
- A rigged Blender file with a rotated mesh, a Mixamo character, and a static Z-up file, through **Import** and **Load**.
- The reference pictures match. Frame times within 5 %.
- By hand in Anvil: resize, maximise, gizmos, Play, import, a render feature shader, publish the game.

Commit. This phase is worth releasing by itself.

## Phase 2: Get ready, still on DirectX 11
Nothing here changes the picture. Compare with the reference pictures after each step.

### 2.1 One place for the backend
- `Directory.Build.props` with `ObsidianBackend`: `DX11` (default), `Vulkan` or `DX12`. It selects the packages (`MonoGame.Framework.WindowsDX`, or `MonoGame.Framework.Native` with `MonoGame.Runtime.Windows.Vulkan` or `.DX12`), the `MonoGamePlatform` and a `VULKAN`/`DX12` constant, and separate `bin` and `obj` folders.
- `GraphicsBackendInfo` in the engine: the name for the title bar and log, and the content platform (`Windows`, `DesktopVK`, `WindowsDX12`).
- Use it where `/platform:Windows` is written: `Content.mgcb` (overridden on the command line), `AssetImporter`, `RenderFeatureCompiler`.
- Render feature `.xnb` files sit beside their `.fx` and only work on one backend. Add the platform to the name for the others, and in `Engine.csproj` ship only the right one.

### 2.2 Shaders
`prototype/shaders_sm6.diff` has the mechanical part.
- New `Common/Platform.fxh` with macros for the shader models (keep the current 4.0/5.0 choice on DX11, 6.0 when `SM6` is defined) and `SELECT(condition, a, b)`.
- Pixel outputs: `COLOR` to `SV_Target`, `DEPTH` to `SV_Depth`. Not in vertex inputs or in what goes from vertex to pixel shader.
- `condition ? a : b` on vectors: use `SELECT`. Found in `ProbeVolume.fx`, `Reflections.fx`, `Froxel.fx`, `PostProcessing.fx`, `ScreenSpaceReflections.fx`.
- `sampler2D`/`tex2D` in `UIBox`, `UIBlur`, `UITextGradient`: `Texture2D` with a sampler. `SpriteBatch` uses slot 0.
- New shaders made by the editor's render feature template must use the macros too.

### 2.3 Default values
- When a shader is built, write its default values to a small file beside the `.xnb` (`ShaderDefaults`: a parser for the plain numbers our shaders use; an unreadable one is a build error that names the line). Apply them when the effect is loaded, on Vulkan and DX12 only.
- Include render features, and the shaders loaded outside `Shaders.cs`.
- **Check on DX11:** for every shader, the parsed values equal the values MonoGame reports after loading. This proves the parser without needing the new backends.

### 2.4 Things tied to DirectX 11 or Windows Forms
- `NativeWindow.Hwnd(GameWindow)`: the handle itself on DX11; on the others, the window of class `SDL_app` on the game thread (`EnumThreadWindows`, as in the prototype). It can change when the device is made, so do not keep the value from the constructor. Use it in `Engine.GetRealClientSize`, `GameInfo.ApplyToWindow` and `MonoGameHost`.
- `FrameProfiler`: put the SharpDX queries behind a small interface, compiled only for DX11. Elsewhere GPU times are "not available", and the profiler shows that instead of 0.
- `CrashHandler` and `GameInfo` use Windows Forms, and `GameInfo` finds the window as a `Form`: set the icon with `WM_SETICON` on the other backends.
- `EditorBridge.ModelGen` opens a `ContentManager` on an absolute folder: use one that opens its files itself.

**Verify:** DX11 pictures unchanged, all checks as before, and all 49 shaders compile for `DesktopVK`. Commit.

## Phase 3: The game on Vulkan
1. Build the engine with `ObsidianBackend=Vulkan`. Fix what does not compile.
2. Start with an empty scene and only the final pass, then turn on one part at a time and compare with the DX11 pictures: G-buffer, sun and shadows, point lights, decals, reflections and probes, forward and glass, water, particles, fog, post processing, TAA, Vista.
3. Look for these first: upside-down render targets, depth precision and range, half-pixel offsets, `Texture3D` probes, cube map faces, occlusion queries (their result may come later), more than one render target, instanced particles, reading back a target.
4. Turn on Vulkan's validation layers while working, and log each new message once.
5. Input: gamepads, mouse capture, text input. The mouse state now comes from window events.
6. Make the graphics checks run on this backend, and say in their output which one it was.
7. A MonoGame bug: make the smallest example, look for an existing issue, write it in `PROGRESS.md`. **[HUMAN]** decides about reporting it or keeping a patched MonoGame.

**Verify:** every reference picture within a small per-pixel difference (write down the limit and each accepted exception), the graphics checks, 30 minutes of play without errors or growing memory, Alt+Enter, minimise, and **Win+D**, which has an open crash report (#9529).

## Phase 4: Anvil on Vulkan
1. In `MonoGameHost`, for this backend: call `_game.Run()` on the game thread instead of pumping messages and `RunOneFrame`. Stop it with `Exit()` and wait. Keep today's loop for DX11.
2. The window exists before the engine's first frame but is replaced when the device is made: embed it after the first frame, and again if the handle changes.
3. The loop no longer catches errors per frame: do it in `Engine.Update` and `Draw` when hosted, so one bad script does not close the editor.
4. Check focus, shortcuts, keys sent through `IEditorBridge`, mouse position at 125 % and 150 % scaling, drag and drop, and the other viewports (Model Editor, previews).

**Verify:** a day of normal editing by hand, 200 resizes in the real renderer, maximise and restore, closing without a leftover process.

## Phase 5: DirectX 12
1. **Samplers.** 25 of 49 shaders fail today's rule. Give each texture its own sampler, in the same register, through macros in `Platform.fxh`, so DX11 and Vulkan keep sharing them. A texture that is only read with `Load` can be read with `SampleLevel` and a point sampler.
2. A pixel shader has 16 sampler slots. **Count first**, `Froxel`, `Forward` and `DeferredCompose` above all. Where they do not fit: split the pass or put textures together in an atlas. If more than two shaders need that, stop and ask: fixing MonoGame's shader compiler is probably less work.
3. Remove unused vertex inputs (#9523, #9592: nothing drawn, or a crash) and check that no parameter goes missing after long arrays or with long names (#9525). A check: every parameter DX11 has must exist on DX12.
4. Repeat phases 3 and 4 for this backend. Resizing while drawing has an open crash report (#9602); Anvil does that all the time.

## Phase 6: Choosing the default
Change the default only when **all** of these hold for one backend:
- Pictures and checks pass, in the game and in Anvil.
- Frame time is not worse than DX11 in any reference scene.
- Two weeks of daily use without a crash caused by the backend.
- It was tried on an AMD and an Intel graphics card. **[HUMAN]**
- The MonoGame bugs above are fixed, or we have a workaround with a check.

Until then it is an option in **Game Settings** when publishing, marked experimental. Keep DX11 as a choice after the switch.

---

## End of every session
`CHANGELOG.md`, `ISSUES.md`, `README.md` (a minor version for phase 1, 3, 4 and 5; the MonoGame line too). Phase 1 also changes `CLAUDE.md`, `Engine_Wiring.md` and the `run-obsidian` skill, which name 3.8.4.1. Phase 2 adds the backend property to `Engine_Wiring.md` and `Repo_Map.md`.

## Risks
| Sign | Likely cause |
|---|---|
| A model lies on its side or its skin is torn after phase 1 | Bone offsets or the up axis (1.3, 1.4), or old files in `Content/obj` |
| Black or missing effect on Vulkan/DX12, no error | A default value arrived as 0 (2.3) |
| The viewport stays 640x480 or ignores keys | SDL pointer used as HWND, or `RunOneFrame` (2.4, 4.1) |
| "Sample name is empty" | A texture without its own sampler (5.1) |
| Another checkout on this computer suddenly fails to build content | It picked the new `mgcb` (1.2) |

## Commands
```powershell
dotnet build Engine.slnx
dotnet build Engine\Engine.csproj -p:ObsidianBackend=Vulkan      # from phase 2
Tests\Components\bin\Debug\net10.0-windows\Components.exe --graphics
```
Run check groups one after another: two at once collide on `BuildSettings.json`.

To try an update without touching your real setup, set `NUGET_PACKAGES` to an empty folder first.

## Sources
[Releases](https://github.com/MonoGame/MonoGame/releases), [3.8.5 announcement](https://monogame.net/blog/2026-07-15-3.8.5-release-2026/), issues [9471](https://github.com/MonoGame/MonoGame/issues/9471), [9523](https://github.com/MonoGame/MonoGame/issues/9523), [9525](https://github.com/MonoGame/MonoGame/issues/9525), [9529](https://github.com/MonoGame/MonoGame/issues/9529), [9592](https://github.com/MonoGame/MonoGame/issues/9592), [9602](https://github.com/MonoGame/MonoGame/issues/9602)
