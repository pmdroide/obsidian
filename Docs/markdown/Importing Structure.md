This project does **not** have a broad automatic asset discovery system. It mainly uses the **MonoGame content pipeline**: assets are listed in `Content.mgcb`, compiled to `.xnb`, then loaded manually by path in C#.

**Main Flow**
1. Build-time import is declared in [Content.mgcb](C:/Dev/GitHub/obsidian/Engine/Content/Content.mgcb:16).
2. The project includes that content file through [Engine.csproj](C:/Dev/GitHub/obsidian/Engine/Engine.csproj:20).
3. Runtime content root is set to `Content` in [Engine.cs](C:/Dev/GitHub/obsidian/Engine/Engine.cs:37).
4. `ScreenManager` wires everything up and calls `Assets.Load(...)` in [ScreenManager.cs](C:/Dev/GitHub/obsidian/Engine/Logic/ScreenManager.cs:83).
5. Most game assets are loaded explicitly in [Assets.cs](C:/Dev/GitHub/obsidian/Engine/Recources/Assets.cs:94).

**Important Files**
- [Engine/Content/Content.mgcb](C:/Dev/GitHub/obsidian/Engine/Content/Content.mgcb:16)  
  The main import manifest. This says which importer/processor to use:
  - `.fbx`, `.obj`: `FbxImporter` + `ModelProcessor`
  - skinned `.fbx` (e.g. `GameObjects/Player`): `FbxImporter` + `SkinnedModelProcessor` from `ContentPipeline/` (keeps skeleton and clips in `Model.Tag`; see `Skeletal_Animation.md`)
  - `.x`: `XImporter` + `ModelProcessor`
  - `.png`, `.jpg`, `.dds`, `.tif`: `TextureImporter` + `TextureProcessor`
  - `.spritefont`: `FontDescriptionImporter`
  - `.fx`: `EffectImporter` + `EffectProcessor`

- [Engine/Engine.csproj](C:/Dev/GitHub/obsidian/Engine/Engine.csproj:20)  
  Registers `Content/Content.mgcb` with `MonoGame.Content.Builder.Task`, so assets are built during project build.

- [Engine/Recources/Assets.cs](C:/Dev/GitHub/obsidian/Engine/Recources/Assets.cs:94)  
  Central hard-coded asset registry. Loads models, textures, fonts, sky maps, materials, Sponza textures, icons, etc. Example paths are extensionless:
  ```csharp
  content.Load<Model>("GameObjects/Editor/Arrow");
  content.Load<Texture2D>("GameObjects/Editor/icon_light");
  content.Load<SpriteFont>("Fonts/defaultFont");
  ```

- [Engine/Recources/ModelDefinition.cs](C:/Dev/GitHub/obsidian/Engine/Recources/ModelDefinition.cs:22)  
  Wraps a loaded `Model`. It also loads or creates:
  - `.bbox` bounding box sidecar files
  - `.sdft` signed distance field sidecar files

- [Engine/Recources/MaterialEffect.cs](C:/Dev/GitHub/obsidian/Engine/Recources/MaterialEffect.cs:11)  
  Defines material texture slots:
  - `AlbedoMap`
  - `NormalMap`
  - `RoughnessMap`
  - `MetallicMap`
  - `DisplacementMap`
  - `Mask`

- [Engine/Renderer/RenderModules/GBufferRenderModule.cs](C:/Dev/GitHub/obsidian/Engine/Renderer/RenderModules/GBufferRenderModule.cs:143)  
  Uses `MaterialEffect` flags to choose shader techniques depending on which maps a material has.

- [HelperSuite/GUIHelper/GUIContentLoader.cs](C:/Dev/GitHub/obsidian/HelperSuite/GUIHelper/GUIContentLoader.cs:15)  
  A separate runtime loader for GUI-selected files. Currently it really supports runtime `Texture2D` import. It copies an image, runs `mgcb.exe`, loads the generated `.xnb`, then deletes temporary files.

- [HelperSuite/ContentLoader/ThreadSafeContentManager.cs](C:/Dev/GitHub/obsidian/HelperSuite/ContentLoader/ThreadSafeContentManager.cs:6)  
  Small locked wrapper around `ContentManager.Load<T>()`.

- [Engine/Recources/ShaderManager.cs](C:/Dev/GitHub/obsidian/Engine/Recources/ShaderManager.cs:18)  
  Debug shader hot-reload path. Rebuilds changed `.fx` files using `mgcb.exe`.

- [Engine/Logic/VideoIntroLogic.cs](C:/Dev/GitHub/obsidian/Engine/Logic/VideoIntroLogic.cs:20)  
  Video is not loaded through `ContentManager`. It uses LibVLC directly on the loose files listed in `Content/System/IntroVideos.json` (Anvil > Game Settings > Intro Videos), played in order; Enter skips one.

**Content Structure**
```text
Engine/
  Content/
    Content.mgcb              main MonoGame import manifest
    GameObjects/              models, editor icons, sky, test materials
      Default/
      Editor/
      Human/
      Tiger/
      Test/
      Truck/
    Sponza/
      Sponza.obj
      textures/
      *.bbox / *.sdff
    Shaders/
      *.fx
      noise textures, LUTs
    Fonts/
      *.spritefont
    Graphical User Interface/
      GUI images
    Video/
      intro.mp4
```

**Models imported in the editor** (Assets > import) go to `GameObjects/Models/{key}`. `.fbx` is built with
`SkinnedModelProcessor`, so a skeleton and its clips are kept; `.obj` with `ModelProcessor`. A `{key}.rig` beside the
model (made in the Model Editor, see `Model_Editor.md`) adds a skeleton, clips, size and direction each time it loads.
A new `.fbx` entry has `EngineSpace=True`: file units and node transforms are applied, so it arrives upright in metres.
The Model Editor can also **Load** an `.fbx` or `.obj` as an editable model without adding it to the content project.

**In short:** put assets under `Engine/Content`, add them to `Content.mgcb`, build so MonoGame produces `.xnb`, then load them with `content.Load<T>("path/without/extension")`. Models often go through `ModelDefinition`, textures become material maps through `MaterialEffect`, and rendering chooses shader paths based on which maps are present.