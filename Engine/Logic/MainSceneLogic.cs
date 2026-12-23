using System;
using System.Collections.Generic;
using Engine.Animation;
using Engine.Components;
using Engine.Diagnostics;
using Engine.Editor;
using Engine.Entities;
using Engine.Physics;
using Engine.Recources;
using Engine.Recources.Helper;
using Engine.Renderer.Helper;
using Engine.Renderer.Helper.HelperGeometry;
using Engine.Renderer.Lighting;
using Engine.Renderer.RenderModules.Signed_Distance_Fields.SDF_Generator;
using Engine.Destruction;
using Engine.Voxels;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using DirectionalLight = Engine.Entities.DirectionalLight;
using Matrix = Microsoft.Xna.Framework.Matrix;
using Quaternion = Microsoft.Xna.Framework.Quaternion;
using Vector3 = Microsoft.Xna.Framework.Vector3;
using Vector4 = Microsoft.Xna.Framework.Vector4;

namespace Engine.Logic
{
    public class MainSceneLogic
    {
        #region FIELDS

        ////////////////////////////////////////////////////////////////////////////////////////////////////////////
        //  VARIABLES
        ////////////////////////////////////////////////////////////////////////////////////////////////////////////

        private Assets _assets;

        // SceneManager owns the active scene; everything content-related is reached
        // through ActiveScene. MainSceneLogic keeps the runtime drivers (physics,
        // mesh library, SDF, editor camera, debug entities).
        public readonly SceneManager SceneManager = new SceneManager(new Scene());
        public Scene ActiveScene => SceneManager.ActiveScene;

        /// <summary>The asset registry scenes and prefabs resolve model/texture keys with (set by <see cref="Initialize"/>).</summary>
        internal Assets Assets => _assets;

        // Baked lighting (probe volume) bakes + GPU data for the active scene.
        public readonly LightingSystem Lighting = new LightingSystem();

        // Editor-only camera. Active in Edit mode; Play mode swaps in the scene's
        // MainCamera (the actual gameplay camera).
        public EditorCamera EditorCamera;

        // Owns Play/Stop transitions. Constructed in Initialize() so its constructor
        // can capture a reference back to this MainSceneLogic.
        public PlayModeController PlayMode;

        // Active rendering camera. The renderer reads this; setters (SetUpEditorScene)
        // write through to the scene's MainCamera so saved files capture the game
        // camera. In Play mode the scene's MainCamera takes over.
        public Camera Camera
        {
            get
            {
                if (PlayMode != null && PlayMode.Mode == GameMode.Play && ActiveScene.MainCamera != null)
                    return ActiveScene.MainCamera;
                return (Camera)EditorCamera ?? ActiveScene.MainCamera;
            }
            set => ActiveScene.MainCamera = value;
        }


        //mesh library, holds all the meshes and their materials
        public MeshMaterialLibrary MeshMaterialLibrary;

        // Forward to the active scene so existing callers (ScreenManager, Renderer,
        // EditorLogic) keep working unchanged. Lists themselves live on Scene.
        public List<BasicEntity> BasicEntities => ActiveScene.BasicEntities;
        public List<Decal> Decals => ActiveScene.Decals;
        public List<PointLight> PointLights => ActiveScene.PointLights;
        public List<DirectionalLight> DirectionalLights => ActiveScene.DirectionalLights;

        public readonly List<DebugEntity> DebugEntities = new List<DebugEntity>();

        public EnvironmentSample EnvironmentSample
        {
            get => ActiveScene.EnvironmentSample;
            set => ActiveScene.EnvironmentSample = value;
        }

        //Which render target are we currently displaying?
        private int _renderModeCycle;

        // Builds/syncs BEPU bodies from each entity's physics component (Inspector > Physics).
        private ScenePhysics _scenePhysics;

        /// <summary>
        /// The scene's voxel world (Inspector > World > Voxel World): generated, drawn and collidable.
        /// Null until <see cref="Initialize"/>; checks may set a GPU-free one.
        /// </summary>
        public VoxelSystem Voxels { get; set; }

        /// <summary>The active scene's voxel world, built now if Play needs it and it isn't ready; null when off.</summary>
        public VoxelWorld VoxelWorld => Voxels?.Ensure(ActiveScene, PlayMode?.Mode == GameMode.Play);

        /// <summary>Destructible structures (Destructible components): built, drawn, damaged and collapsed here. Null until <see cref="Initialize"/>.</summary>
        public DestructibleSystem Destructibles { get; set; }

        /// <summary>
        /// Splashes and rings where dynamic bodies hit Water-role gameobjects (fed by the physics step), drawn by the
        /// water shader and the particle pass. Scripts splash with <see cref="Scripting.ScriptBehaviour.Splash"/>.
        /// </summary>
        public Particles.WaterSplashes WaterSplashes { get; } = new Particles.WaterSplashes();

        /// <summary>Dust and blood thrown by Breakable gameobjects as they break, drawn by the particle pass.</summary>
        public Particles.BreakBursts BreakBursts { get; } = new Particles.BreakBursts();

        //SDF
        public SdfGenerator _sdfGenerator;

        #endregion

        ////////////////////////////////////////////////////////////////////////////////////////////////////////////
        //  FUNCTIONS
        ////////////////////////////////////////////////////////////////////////////////////////////////////////////

            ////////////////////////////////////////////////////////////////////////////////////////////////////////////
            //  MAIN FUNCTIONS
            ////////////////////////////////////////////////////////////////////////////////////////////////////////////

        //Done after Load
        public void Initialize(Assets assets, PhysicsSystem physics, GraphicsDevice graphicsDevice)
        {
            _assets = assets;
            _scenePhysics = new ScenePhysics(physics);
            _scenePhysics.WaterEntered += WaterSplashes.OnWaterEntered;
            _scenePhysics.WaterExited += WaterSplashes.OnWaterExited;

            MeshMaterialLibrary = new MeshMaterialLibrary(graphicsDevice);
            Voxels = new VoxelSystem(graphicsDevice, MeshMaterialLibrary, physics);
            Destructibles = new DestructibleSystem(graphicsDevice, MeshMaterialLibrary, _scenePhysics, () => BreakBursts);

            SceneManager.Assets = assets;
            LodComponent.FindModel = assets.FindModel;
            SceneManager.SceneChanged += OnSceneChanged;

            PlayMode = new PlayModeController(this);
            PlayMode.ModeChanged += OnPlayModeChanged;
            GameFlow.SceneLogic = this;

            SetUpEmptyEditorScene(graphicsDevice);
        }

        // Set while ApplyPendingSceneLoad swaps scenes inside one Play session.
        private bool _switchingScene;
        // Anvil only: the scene being edited when a script first switched scenes during Play.
        // Stop returns to it, so playing through a menu never replaces the user's scene.
        private Scene _editScene;
        // Persistent gameobjects carried from scene to scene during Play.
        private readonly PersistentGameObjects _persistent = new PersistentGameObjects();

        /// <summary>
        /// Standalone start: loads entry 0 of the scene list (Anvil > Game Settings > Scenes) and
        /// starts Play. Returns false (keeping the empty scene) when the list is empty or the file
        /// can't be loaded.
        /// </summary>
        public bool StartFirstScene()
        {
            if (SceneList.Scenes.Count == 0)
            {
                EditorBridge.Log("StartFirstScene: the scene list is empty (Anvil > Game Settings > Scenes)");
                return false;
            }
            string path = SceneList.ResolvePath(SceneList.Scenes[0]);
            if (SceneManager.LoadScene(path) == null) return false;
            PlayMode.Play();
            return true;
        }

        /// <summary>
        /// Swaps in a scene built by a <see cref="SceneLoadOperation"/> (<see cref="GameFlow.LoadScene(int, bool)"/> or
        /// <see cref="GameFlow.LoadSceneAsync(int, bool, bool)"/>), keeping Play running.
        /// </summary>
        private bool ActivateLoadedScene(SceneLoadOperation load, Scene loaded)
        {
            bool carry = load.CarryPersistent;
            // A paused game resumes in the new scene.
            GameFlow.Paused = false;
            GameInput.ReleaseMouse();

            bool playing = PlayMode.Mode == GameMode.Play;
            _switchingScene = true;
            try
            {
                if (playing)
                {
                    if (GameFlow.IsEditor && _editScene == null) _editScene = ActiveScene;
                    if (carry)
                    {
                        // Persistent gameobjects leave first, so the departing scene's Stop leaves them running.
                        _persistent.TakeFrom(ActiveScene, ReferenceEquals(ActiveScene, _editScene), PlayMode);
                        if (MeshMaterialLibrary != null)
                            foreach (var entity in _persistent.Entities) entity.Dispose(MeshMaterialLibrary);
                    }
                    // Stops the departing scene's scripts and rewinds its transforms.
                    PlayMode.Stop();
                    if (!carry) LeavePersistentBehind();
                    _persistent.PrepareArrival(loaded);
                }
                SceneManager.SetActiveScene(loaded);
                if (playing)
                {
                    _persistent.Arrive(loaded);
                    if (MeshMaterialLibrary != null)
                        foreach (var entity in _persistent.Entities) entity.RegisterInLibrary(MeshMaterialLibrary);
                    PlayMode.Play(_persistent.Entities);
                    _persistent.NotifySceneLoaded();
                }
            }
            finally { _switchingScene = false; }
            return ReferenceEquals(ActiveScene, loaded);
        }

        /// <summary>
        /// A load with <c>carryPersistent: false</c>: the persistent gameobjects stopped with the departing scene
        /// and unload with it. Inside Anvil, carried ones from the edited scene go back there now, as Stop would.
        /// </summary>
        private void LeavePersistentBehind()
        {
            if (_editScene != null && !ReferenceEquals(ActiveScene, _editScene))
            {
                foreach (var entity in _persistent.ReturnHome(ActiveScene, _editScene))
                    if (MeshMaterialLibrary != null) entity.Dispose(MeshMaterialLibrary);
            }
            else _persistent.Clear();
        }

        private void OnPlayModeChanged(GameMode mode)
        {
            if (mode != GameMode.Edit || _switchingScene) return;

            // Blocks dug or placed during Play go back to the generated world.
            Voxels?.OnPlayStopped();
            WaterSplashes.Clear();
            BreakBursts.Clear();
            GameUI.CloseAll();
            GameFlow.EscapeQuits = true;
            GameFlow.Paused = false;
            GameFlow.AbortLoad();
            GameFlow.RaisePlayStopped();

            Scene editScene = _editScene;
            _editScene = null;
            if (editScene != null && !ReferenceEquals(editScene, ActiveScene))
            {
                EditorBridge.Log($"GameFlow: Play stopped, returning to '{editScene.Name}'");
                // Their components already stopped with the scene; the edited scene's go back in place.
                foreach (var entity in _persistent.ReturnHome(ActiveScene, editScene))
                    if (MeshMaterialLibrary != null) entity.Dispose(MeshMaterialLibrary);
                SceneManager.SetActiveScene(editScene);
            }
            // Standalone (or never switched): carried gameobjects simply stay in the scene they're in.
            _persistent.Clear();
        }

        /// <summary>
        /// Runtime swap when SceneManager flips ActiveScene. Detaches the old scene's
        /// physics bodies, clears the mesh/material library, and re-registers the new
        /// scene's content. Selection in EditorLogic must be cleared by callers
        /// (the bridge handles this through its own selection sync).
        /// </summary>
        private void OnSceneChanged(Scene oldScene, Scene newScene)
        {
            // A load from outside the game (Anvil's Open Scene) replaces the scene for good,
            // carried gameobjects included (they are in the departing scene and dispose with it).
            if (!_switchingScene)
            {
                _editScene = null;
                _persistent.Clear();
                GameFlow.AbortLoad();
            }
            IReadOnlyCollection<BasicEntity> carried = _switchingScene ? _persistent.Entities : null;

            if (oldScene != null)
                foreach (var entity in oldScene.BasicEntities)
                {
                    foreach (var component in entity.Components) component.OnStop();
                    if (MeshMaterialLibrary != null) entity.Dispose(MeshMaterialLibrary);
                }
            EditorBridge.Log($"MainSceneLogic.OnSceneChanged: '{oldScene?.Name}' -> '{newScene?.Name}'");

            // Detach the old scene's physics bodies; the new scene's entities get
            // theirs from their physics component on the next physics update.
            // Carried persistent gameobjects keep theirs (and their velocity).
            _scenePhysics?.DetachAll(carried);

            // The old scene's voxel world goes with it (the new one is built on the next update).
            Voxels?.Reset();
            Destructibles?.Reset();
            WaterSplashes.Clear();
            BreakBursts.Clear();

            // Reset the mesh/material library — new scene re-registers its entities below.
            MeshMaterialLibrary?.Clear();

            // A New Scene comes through as an empty Scene{} with MainCamera and
            // EnvironmentSample = null. The renderer's environment probe + game
            // camera fall-back both NRE on null, which silently breaks the
            // render loop ("game stops moving" — every Draw throws and the
            // back-buffer is never updated). Loaded scenes don't hit this
            // because save/load restores MainCamera and EnvironmentSample.
            // Populate runtime defaults here so a fresh scene is renderable.
            if (newScene != null)
            {
                if (newScene.MainCamera == null)
                    newScene.MainCamera = new Camera(position: new Vector3(-88, -11f, 4), lookat: new Vector3(38, 8, 32));
                if (newScene.EnvironmentSample == null)
                    newScene.EnvironmentSample = new EnvironmentSample(new Vector3(-45, -5, 5));
            }

            // Re-register the new scene's BasicEntities into the mesh library so the
            // renderer can draw them. Their TransformMatrix carries the IDs already.
            if (newScene != null && MeshMaterialLibrary != null)
            {
                for (int i = 0; i < newScene.BasicEntities.Count; i++)
                {
                    BasicEntity e = newScene.BasicEntities[i];
                    e.RegisterInLibrary(MeshMaterialLibrary);
                }
            }

            // The map file changed since this scene was saved: bring the gameobjects up to date.
            if (newScene?.MapStale == true && newScene.Map != null && _assets != null && MeshMaterialLibrary != null)
            {
                newScene.MapStale = false;
                bool dirty = newScene.IsDirty;
                int changed = Maps.MapScene.Sync(this, _assets, newScene.Map);
                if (changed == 0) newScene.IsDirty = dirty;
                else EditorBridge.Log($"Map: '{newScene.MapPath}' changed since the scene was saved; {changed} gameobject(s) updated");
            }

            // Anything left in Play state from the previous scene must be reverted —
            // a fresh scene has no scripts, no MainCamera that's safe to drive
            // gameplay, and physics gravity should not still be acting on the
            // departed entities. Reset to Edit mode unconditionally.
            try { PlayMode?.Stop(); }
            catch (Exception ex) { EditorBridge.Log("PlayMode.Stop on scene change threw: " + ex); }

            // Layers belong to the departed scene's scripts (which closed theirs in Stop),
            // except those opened by carried gameobjects' scripts, which are still running.
            GameUI.CloseAll(carried);
        }

        // Boots an empty scene: just a camera, environment sample, and one sun-like
        // directional light. Everything else is added by the user via the editor's
        // Assets panel + Hierarchy. (Previously this method instantiated the Sponza
        // demo, a plane grid, the Stanford dragon, physics spheres, decals, and three
        // point lights — now removed; the demo content lives only as a sample scene
        // file in the future.)
        private void SetUpEmptyEditorScene(GraphicsDevice graphics)
        {
            // Scene's game camera (saved with the scene).
            ActiveScene.MainCamera = new Camera(position: new Vector3(-88, -11f, 4), lookat: new Vector3(38, 8, 32));

            // Editor camera — separate, never serialised. Phase 6 picks between the
            // editor camera and the scene's main camera based on Play/Edit mode.
            EditorCamera = new EditorCamera(position: new Vector3(-88, -11f, 4), lookat: new Vector3(38, 8, 32));

            EnvironmentSample = new EnvironmentSample(new Vector3(-45, -5, 5));

            _sdfGenerator = new SdfGenerator();

            AddDefaultSun();
        }

        /// <summary>
        /// One sun so an imported model is visible in an empty viewport (the boot scene and the
        /// first scene of a new project, see EditorBridge.EnqueueResetProject).
        /// </summary>
        public void AddDefaultSun()
        {
            AddDirectionalLight(direction: new Vector3(0.2f, 0.2f, -1),
                intensity: 100,
                color: Color.White,
                position: Vector3.UnitZ * 2,
                drawShadows: true,
                shadowWorldSize: 450,
                shadowDepth: 180,
                shadowResolution: 1024,
                shadowFilteringFiltering: DirectionalLight.ShadowFilteringTypes.SoftPCF3x,
                screenspaceShadowBlur: false);
        }



        /// <summary>
        /// Main logic update function. Is called once per frame. Use this for all program logic and user inputs
        /// </summary>
        /// <param name="gameTime">Can use this to compute the delta between frames</param>
        /// <param name="isActive">The window status. If this is not the active window we shouldn't do anything</param>
        public void Update(GameTime gameTime, bool isActive)
        {
            if (!isActive) return;

            // Scene loads requested by scripts (GameFlow.LoadScene / LoadSceneAsync): a blocking one runs
            // whole here, an async one advances a step (worker read, a time slice of building, the swap).
            using (FrameProfiler.Cpu("SceneLoad"))
            {
                GameFlow.UpdateLoad(_assets, ActivateLoadedScene);
            }

            //Upd
            Input.Update(gameTime, Camera);
            GameInput.Update((float)gameTime.ElapsedGameTime.TotalSeconds);

            // Scripts tick only in Play mode.
            using (FrameProfiler.Cpu("Scripts"))
            {
                PlayMode?.UpdateScripts(gameTime);
            }
            // A playing cutscene (Cutscenes.Play) moves the game camera after the scripts, so it wins over camera scripts.
            using (FrameProfiler.Cpu("Cutscenes"))
            {
                if (PlayMode?.Mode == GameMode.Play) Cutscenes.Update((float)gameTime.ElapsedGameTime.TotalSeconds);
            }
            // Particle systems also play while editing, so effects show in Anvil's viewport (Play runs them as components).
            using (FrameProfiler.Cpu("ParticlePreview"))
            {
                if (PlayMode?.Mode != GameMode.Play) ParticleSystemComponent.UpdatePreviews(ActiveScene?.BasicEntities, gameTime);
            }
            // Trees with a Foliage Wind component sway in the scene wind while editing too; the pause menu holds them.
            using (FrameProfiler.Cpu("FoliageWind"))
            {
                FoliageWindComponent.UpdateAll(ActiveScene?.BasicEntities,
                    GameFlow.Paused ? 0 : (float)gameTime.ElapsedGameTime.TotalSeconds, WeatherProfile.Wind(ActiveScene?.Environment));
            }
            // Bottles with a Liquid component slosh when moved (editor gizmo included); the pause menu holds them.
            using (FrameProfiler.Cpu("Liquid"))
            {
                LiquidComponent.UpdateAll(ActiveScene?.BasicEntities, GameFlow.Paused ? 0 : (float)gameTime.ElapsedGameTime.TotalSeconds,
                    _scenePhysics?.Gravity ?? new Vector3(0, 0, -9.81f));
            }
            // Posed bones (Anvil Hierarchy > Armature) skin their mesh unless an Animator or Ragdoll already does.
            using (FrameProfiler.Cpu("BonePose"))
            {
                BonePose.UpdateAll(ActiveScene?.BasicEntities);
            }
            // Material components linked to a material asset (.mat) follow edits of the file, in Edit and Play.
            using (FrameProfiler.Cpu("MaterialSync"))
            {
                MaterialAsset.SyncScene(ActiveScene?.BasicEntities);
            }
            // Splash droplets and water rings; paused (pause menu) they hang where they are.
            using (FrameProfiler.Cpu("Splashes"))
            {
                WaterSplashes.Update(GameFlow.Paused ? 0 : (float)gameTime.ElapsedGameTime.TotalSeconds,
                    _scenePhysics?.Gravity ?? new Vector3(0, 0, -9.81f), WeatherProfile.Wind(ActiveScene?.Environment));
            }
            // Dust and blood of broken Breakables.
            using (FrameProfiler.Cpu("BreakBursts"))
            {
                BreakBursts.Update(GameFlow.Paused ? 0 : (float)gameTime.ElapsedGameTime.TotalSeconds,
                    _scenePhysics?.Gravity ?? new Vector3(0, 0, -9.81f), WeatherProfile.Wind(ActiveScene?.Environment), _scenePhysics);
            }

            //VolumeTexture.RotationMatrix = testEntity.WorldTransform.InverseWorld;
            //VolumeTexture.Scale = testEntity.WorldTransform.Scale;
            
            //Make the lights move up and down
            //for (var i = 2; i < PointLights.Count; i++)
            //{
            //    PointLight point = PointLights[i];
            //    point.Position = new Vector3(point.Position.X, point.Position.Y, (float)(Math.Sin(gameTime.TotalGameTime.TotalSeconds * 0.8f + i) * 10 - 13));
            //}

            //KeyInputs for specific tasks


            //If we are currently typing stuff into the console we should ignore the following keyboard inputs
            if (DebugScreen.ConsoleOpen) return;

            //Switch which rendertargets we show
            if (Input.WasKeyPressed(Keys.F1))
            {
                _renderModeCycle++;
                if (_renderModeCycle > Enum.GetNames(typeof(Renderer.Renderer.RenderModes)).Length - 1) _renderModeCycle = 0;

                GameSettings.g_rendermode = (Renderer.Renderer.RenderModes) _renderModeCycle;
            }

            // The remaining dev hotkeys would fight the game's own controls (Space confirms in
            // menus), so they only work outside Play.
            if (PlayMode?.Mode == GameMode.Play) return;

            //Starts the "editor mode" where we can manipulate objects
            if (Input.WasKeyPressed(Keys.Space))
            {
                GameSettings.e_enableeditor = !GameSettings.e_enableeditor;
            }



            //Spawns a new light on the ground
            if (Input.keyboardState.IsKeyDown(Keys.L))
            {
                AddPointLight(position: new Vector3(FastRand.NextSingle() * 250 - 125, FastRand.NextSingle() * 50 - 25, FastRand.NextSingle() * 30 - 19), 
                    radius: 20, 
                    color: FastRand.NextColor(), 
                    intensity: 40, 
                    castShadows: false,
                    isVolumetric: true);
            }

            //Plays a one-shot 2D test sound (temporary audio test hook — remove/gate after verification)
            if (Input.WasKeyPressed(Keys.X))
            {
                Audio.PlaySound("blip");
            }
            //Toggles streamed test music on/off (temporary audio test hook)
            if (Input.WasKeyPressed(Keys.M))
            {
                if (_musicPlaying) Audio.StopMusic(); else Audio.PlayMusic("music");
                _musicPlaying = !_musicPlaying;
            }
        }

        private bool _musicPlaying;

        /// <summary>
        /// Syncs physics bodies with the scene's entities and, outside editor mode
        /// (i.e. in Play), steps gravity/collisions. Called once per Update.
        /// </summary>
        /// <param name="time">Total game time in seconds, so buoyancy follows the waves the water shader draws.</param>
        public void UpdatePhysics(float dt, float time = 0)
        {
            // Voxel world first: settings changes, a new scene's world and script edits become meshes and
            // colliders before the step (also while paused, so the Environment panel still applies).
            using (FrameProfiler.Cpu("Voxels"))
            {
                Voxels?.Update(ActiveScene, PlayMode?.Mode == GameMode.Play);
            }
            // Destructible structures: built while editing too, simulated only in Play (and not while paused).
            using (FrameProfiler.Cpu("Destructibles"))
            {
                Destructibles?.Update(ActiveScene, PlayMode?.Mode == GameMode.Play, GameFlow.Paused ? 0f : dt);
            }

            // Paused: bodies hold their pose and velocity until the game resumes.
            if (GameFlow.Paused && PlayMode?.Mode == GameMode.Play) return;
            bool simulate = !GameSettings.e_enableeditor && GameSettings.p_physics;
            using (FrameProfiler.Cpu("ScenePhysics"))
            {
                _scenePhysics?.Update(BasicEntities, dt, simulate, time);
            }
        }


        //Load content
        public void Load(ContentManager content)
        {
            //...
        }
        
        ////////////////////////////////////////////////////////////////////////////////////////////////////////////
        //  HELPER FUNCTIONS
        ////////////////////////////////////////////////////////////////////////////////////////////////////////////

        /// <summary>
        /// Spawn a directional light (omni light). This light covers everything and comes from a single point from infinte distance. 
        /// Good for something like a sun
        /// </summary>
        /// <param name="direction">The direction the light is facing in world space coordinates</param>
        /// <param name="intensity"></param>
        /// <param name="color"></param>
        /// <param name="position">The position is only relevant if drawing shadows</param>
        /// <param name="drawShadows"></param>
        /// <param name="shadowWorldSize">WorldSize is the width/height of the view projection for shadow mapping</param>
        /// <param name="shadowDepth">FarClip for shadow mapping</param>
        /// <param name="shadowResolution"></param>
        /// <param name="shadowFilteringFiltering"></param>
        /// <param name="screenspaceShadowBlur"></param>
        /// <param name="staticshadows">These shadows will not be updated once they are created, moving objects will be shadowed incorrectly</param>
        /// <returns></returns>
        private DirectionalLight AddDirectionalLight(Vector3 direction, int intensity, Color color, Vector3 position = default(Vector3), bool drawShadows = false, float shadowWorldSize = 100, float shadowDepth = 100, int shadowResolution = 512, DirectionalLight.ShadowFilteringTypes shadowFilteringFiltering = DirectionalLight.ShadowFilteringTypes.Poisson, bool screenspaceShadowBlur = false, bool staticshadows = false )
        {
            DirectionalLight light = new DirectionalLight(color: color, 
                intensity: intensity, 
                direction: direction, 
                position: position, 
                castShadows: drawShadows, 
                shadowSize: shadowWorldSize, 
                shadowDepth: shadowDepth, 
                shadowResolution: shadowResolution, 
                shadowFiltering: shadowFilteringFiltering, 
                screenspaceshadowblur: screenspaceShadowBlur, 
                staticshadows: staticshadows);
            DirectionalLights.Add(light);
            return light;
        }

        //The function to use for new pointlights
        /// <summary>
        /// Add a point light to the list of drawn point lights
        /// </summary>
        /// <param name="position"></param>
        /// <param name="radius"></param>
        /// <param name="color"></param>
        /// <param name="intensity"></param>
        /// <param name="castShadows">will render shadow maps</param>
        /// <param name="isVolumetric">does it have a fog volume?</param>
        /// <param name="volumetricDensity">How dense is the volume?</param>
        /// <param name="shadowResolution">shadow map resolution per face. Optional</param>
        /// <param name="staticShadow">if set to true the shadows will not update at all. Dynamic shadows in contrast update only when needed.</param>
        /// <returns></returns>
        private PointLight AddPointLight(Vector3 position, float radius, Color color, float intensity, bool castShadows, bool isVolumetric = false, float volumetricDensity = 1, int shadowResolution = 256, int softShadowBlurAmount = 0, bool staticShadow = false)
        {
            PointLight light = new PointLight(position, radius, color, intensity, castShadows, isVolumetric, shadowResolution, softShadowBlurAmount, staticShadow, volumetricDensity);
            PointLights.Add(light);
            return light;
        }


        /// <summary>
        /// Create a basic rendered model without custom material, use materialEffect: for materials instead
        /// The material used is the one found in the imported model file, usually that means diffuse texture only
        /// </summary>
        /// <param name="model"></param>
        /// <param name="position"></param>
        /// <param name="angleX"></param>
        /// <param name="angleY"></param>
        /// <param name="angleZ"></param>
        /// <param name="scale"></param>
        /// <param name="PhysicsEntity">attached physical object</param>
        /// <param name="hasStaticPhysics">if "true" a static mesh will be computed based on the model mesh. Other physical objects can collide with the entity</param>
        /// <returns>returns the basicEntity we created</returns>
        private BasicEntity AddEntity(ModelDefinition model, Vector3 position, double angleX, double angleY, double angleZ, float scale, bool hasStaticPhysics = false)
        {
            BasicEntity entity = new BasicEntity(model,
                null,
                position: position,
                angleZ: angleZ,
                angleX: angleX,
                angleY: angleY,
                scale: Vector3.One * scale,
                library: MeshMaterialLibrary);
            BasicEntities.Add(entity);

            if (hasStaticPhysics) AddStaticPhysics(entity);

            return entity;
        }

        /// <summary>
        /// Create a basic rendered model with custom material
        /// </summary>
        /// <param name="model"></param>
        /// <param name="materialEffect">custom material</param>
        /// <param name="position"></param>
        /// <param name="angleX"></param>
        /// <param name="angleY"></param>
        /// <param name="angleZ"></param>
        /// <param name="scale"></param>
        /// <param name="PhysicsEntity">attached physical object</param>
        /// <param name="hasStaticPhysics">if "true" a static mesh will be computed based on the model mesh. Other physical objects can collide with the entity</param>
        /// <returns>returns the basicEntity we created</returns>
        private BasicEntity AddEntity(ModelDefinition model, MaterialEffect materialEffect, Vector3 position, double angleX, double angleY, double angleZ, float scale, bool hasStaticPhysics = false )
        {
            BasicEntity entity = new BasicEntity(model,
                materialEffect,
                position: position,
                angleZ: angleZ,
                angleX: angleX,
                angleY: angleY,
                scale: Vector3.One * scale,
                library: MeshMaterialLibrary);
            BasicEntities.Add(entity);

            if(hasStaticPhysics) AddStaticPhysics(entity);

            return entity;
        }

        /// <summary>
        /// Give the entity a static physics mesh (built from the model and scale by
        /// ScenePhysics on the next physics update).
        /// </summary>
        /// <param name="entity"></param>
        private void AddStaticPhysics(BasicEntity entity)
        {
            entity.AddComponent(new PhysicsComponent { BodyType = PhysicsBodyType.Static });
        }

        ////////////////////////////////////////////////////////////////////////////////////////////////////////////
        //  EDITOR BRIDGE HELPERS — invoked from EditorBridge on the game thread
        ////////////////////////////////////////////////////////////////////////////////////////////////////////////

        internal PointLight EditorAddPointLight(Vector3 position, float radius, Color color, float intensity)
        {
            return AddPointLight(position, radius, color, intensity, castShadows: false);
        }

        internal SpotLight EditorAddSpotLight(Vector3 position, Vector3 direction, float radius, Color color, float intensity, float spotAngle)
        {
            SpotLight light = new SpotLight(position, radius, color, intensity, direction, spotAngle, innerSpotAngle: spotAngle * 0.75f);
            PointLights.Add(light);
            return light;
        }

        internal DirectionalLight EditorAddDirectionalLight(Vector3 direction, Color color, float intensity)
        {
            return AddDirectionalLight(direction: direction, intensity: (int)intensity, color: color);
        }

        /// <summary>
        /// A decal box (2 x <paramref name="scale"/> m, centred on <paramref name="position"/>) projecting
        /// <paramref name="texture"/> down its local -Z onto whatever lies inside it.
        /// </summary>
        internal Decal EditorAddDecal(Texture2D texture, Vector3 position, Vector3 scale)
        {
            Decal decal = new Decal(texture, position, Matrix.Identity, scale) { IsEnabled = true };
            Decals.Add(decal);
            return decal;
        }

        internal BasicEntity EditorAddBasicEntity(ModelDefinition model, MaterialEffect material, Vector3 position)
        {
            if (model == null) return null;
            if (material != null)
                return AddEntity(model, material, position, 0, 0, 0, 1f);
            return AddEntity(model, position, 0, 0, 0, 1f);
        }

        /// <summary>
        /// Adds a gameobject from a model key ("Capsule") for the current Play session. It is
        /// flagged <see cref="BasicEntity.IsRuntimeSpawned"/> so saving skips it. Null for an unknown key.
        /// </summary>
        internal BasicEntity SpawnRuntimeEntity(string modelKey, Vector3 position, string name)
        {
            ModelDefinition model = _assets?.FindModel(modelKey);
            if (model == null)
            {
                EditorBridge.Log($"Spawn: unknown model key '{modelKey}'");
                return null;
            }
            // Like the editor's Add, a model whose geometry never loaded shows the error mesh.
            if (model.Model == null && _assets.ErrorModel != null) model = _assets.ErrorModel;
            BasicEntity entity = AddEntity(model, position, 0, 0, 0, 1f);
            entity.IsRuntimeSpawned = true;
            if (!string.IsNullOrEmpty(name)) entity.Name = name;
            return entity;
        }

        /// <summary>
        /// Places a copy of <paramref name="prefab"/> at <paramref name="position"/>, linked to it (a prefab instance),
        /// named after it and turned by <paramref name="rotation"/> (the prefab's own rotation when null).
        /// <paramref name="runtime"/> copies (scripts during Play) are flagged <see cref="BasicEntity.IsRuntimeSpawned"/>
        /// and never saved; others mark the scene dirty. Null when the prefab's model is unknown.
        /// </summary>
        public BasicEntity InstantiatePrefab(Prefab prefab, Vector3 position, Matrix? rotation = null, bool runtime = false)
        {
            if (prefab == null || _assets == null || ActiveScene == null) return null;
            SceneSerialization.BasicEntityRecord record = prefab.Record;
            BasicEntity entity = SceneSerialization.RestoreEntity(record, SceneSerialization.CurrentVersion, _assets);
            if (entity == null)
            {
                EditorBridge.Log($"Instantiate: prefab '{prefab.Path}' uses an unknown model '{prefab.ModelKey}'");
                return null;
            }
            // Each copy's attachments get their own IDs, and script fields that pointed at the prefab's gameobject
            // point at the copy, like duplicating one.
            foreach (var component in entity.Components) component.InstanceId = Guid.NewGuid();
            foreach (var script in entity.GetComponents<ScriptBehaviourComponent>())
                script.RemapGameObjectReferences(record.Id, entity.Id);
            entity.Name = prefab.Name;
            entity.PrefabPath = prefab.Path;
            entity.Position = position;
            if (rotation is { } turn) entity.RotationMatrix = turn;
            entity.ApplyTransformation();
            entity.IsRuntimeSpawned = runtime;
            BasicEntities.Add(entity);
            if (MeshMaterialLibrary != null) entity.RegisterInLibrary(MeshMaterialLibrary);
            if (!runtime) ActiveScene.IsDirty = true;
            return entity;
        }

        /// <summary>
        /// Rebuilds a gameobject from <paramref name="record"/> in its place (same ID, list position and runtime flags),
        /// e.g. after its prefab changed: a new model or material needs a new <see cref="BasicEntity"/>. The old one is
        /// stopped and unregistered like a delete. Returns the new gameobject, or null when it isn't in the scene or the
        /// record's model is unknown.
        /// </summary>
        internal BasicEntity ReplaceGameObject(BasicEntity old, SceneSerialization.BasicEntityRecord record)
        {
            int index = BasicEntities.IndexOf(old);
            if (index < 0 || _assets == null) return null;
            BasicEntity fresh = SceneSerialization.RestoreEntity(record, SceneSerialization.CurrentVersion, _assets);
            if (fresh == null) return null;
            fresh.Id = old.Id;
            fresh.IsRuntimeSpawned = old.IsRuntimeSpawned;
            fresh.RuntimePersistent = old.RuntimePersistent;
            foreach (var component in old.Components) component.OnStop();
            if (MeshMaterialLibrary != null) old.Dispose(MeshMaterialLibrary);
            _scenePhysics?.Detach(old);
            BasicEntities[index] = fresh;
            if (MeshMaterialLibrary != null) fresh.RegisterInLibrary(MeshMaterialLibrary);
            return fresh;
        }

        /// <summary>
        /// The gameobject with this ID in the active scene, or null. A scene's reference to its own copy of a
        /// persistent gameobject that was left out on load finds the carried one instead (script GameObject fields).
        /// </summary>
        public BasicEntity FindGameObjectById(int id)
        {
            BasicEntity carried = _persistent.ReplacementFor(id);
            if (carried != null && BasicEntities.Contains(carried)) return carried;
            for (int i = 0; i < BasicEntities.Count; i++)
                if (BasicEntities[i].Id == id) return BasicEntities[i];
            return null;
        }

        /// <summary>Adds a gameobject built elsewhere (maps) to the live scene.</summary>
        internal void EditorInsert(BasicEntity entity)
        {
            entity.RegisterInLibrary(MeshMaterialLibrary);
            BasicEntities.Add(entity);
        }

        internal bool EditorDelete(int id)
        {
            for (int i = 0; i < BasicEntities.Count; i++)
            {
                if (BasicEntities[i].Id != id) continue;
                BasicEntity entity = BasicEntities[i];
                foreach (var component in entity.Components) component.OnStop();
                if (MeshMaterialLibrary != null) entity.Dispose(MeshMaterialLibrary);
                _scenePhysics?.Detach(entity);
                BasicEntities.RemoveAt(i);
                return true;
            }
            for (int i = 0; i < PointLights.Count; i++)
            {
                if (PointLights[i].Id != id) continue;
                PointLights.RemoveAt(i);
                return true;
            }
            for (int i = 0; i < DirectionalLights.Count; i++)
            {
                if (DirectionalLights[i].Id != id) continue;
                DirectionalLights.RemoveAt(i);
                return true;
            }
            for (int i = 0; i < Decals.Count; i++)
            {
                if (Decals[i].Id != id) continue;
                Decals.RemoveAt(i);
                return true;
            }
            return false;
        }

    }
}
