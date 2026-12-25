using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Engine.Animation;
using Engine.Entities;
using Engine.Components;
using GameComponent = Engine.Components.GameComponent;
using Engine.Logic;
using Engine.Recources;
using Engine.Renderer.Lighting;
using Microsoft.Xna.Framework;

namespace Engine.Editor
{
    /// <summary>
    /// Thread-safe queue + snapshot publisher that bridges the engine (game thread)
    /// and the editor UI (Avalonia UI thread). All public surface is the IEditorBridge
    /// interface; the engine pokes the internal Bind/DrainAndPublish methods.
    /// </summary>
    public sealed partial class EditorBridge : IEditorBridge
    {
        private readonly ConcurrentQueue<Action> _pendingOps = new ConcurrentQueue<Action>();
        private global::Engine.InputDevices.InputDeviceMonitor _inputDevices;
        public global::Engine.InputDevices.InputDeviceSnapshot InputDevices => _inputDevices?.Snapshot ??
            global::Engine.InputDevices.InputDeviceSnapshot.Waiting;
        internal void BindInputDevices(global::Engine.InputDevices.InputDeviceMonitor inputDevices) => _inputDevices = inputDevices;

        private volatile global::Engine.InputDevices.GamePadService _gamePads;
        public System.Collections.Generic.IReadOnlyList<global::Engine.InputDevices.PadSnapshot> GamePads =>
            _gamePads?.Snapshot ?? System.Array.Empty<global::Engine.InputDevices.PadSnapshot>();
        internal void BindGamePads(global::Engine.InputDevices.GamePadService gamePads) => _gamePads = gamePads;
        private Steam.SteamService _steam;
        public Steam.SteamConnectionStatus SteamStatus => _steam?.Status ??
            Steam.SteamConnectionStatus.Disconnected("Waiting for the engine Steam service.");
        internal void BindSteam(Steam.SteamService steam) => _steam = steam;
        public void EnqueueSteamConnect() => _pendingOps.Enqueue(() => _steam?.Connect());
        public void EnqueueSteamDisconnect() => _pendingOps.Enqueue(() => _steam?.Disconnect());
        public void EnqueueSteamSettings(bool enabled, uint appId, Action onCompleted) => _pendingOps.Enqueue(() =>
        {
            try { _steam?.Configure(enabled, appId); }
            finally { onCompleted?.Invoke(); }
        });
        private IReadOnlyList<EditorObjectSnapshot> _snapshot = Array.Empty<EditorObjectSnapshot>();
        private int? _selectedId;
        private Vector3 _spawnPoint;

        private MainSceneLogic _scene;
        private EditorLogic _editor;
        private Assets _assets;
        private Dictionary<string, ModelDefinition> _modelKeys = new Dictionary<string, ModelDefinition>();
        private List<string> _modelKeyList = new List<string>();
        // key -> content-relative asset path. Rebuilt on the game thread and swapped in
        // whole so UI-thread readers never see a half-built dictionary.
        private volatile Dictionary<string, string> _modelAssetPaths =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Throttle snapshot publication: 60fps engine / 6 = ~10Hz. Lower than
        // 20Hz because each publish re-evaluates every NumericUpDown / ColorPicker
        // value in the inspector — too frequent and the user loses input focus.
        private int _framesSinceLastPublish;
        private const int PublishEveryNFrames = 6;

        /// <summary>
        /// False in the standalone game: no editor reads the snapshots there, and building one for a large scene
        /// costs milliseconds. On by default, so a headless bridge (the component checks) still publishes.
        /// </summary>
        internal bool PublishSnapshots = true;

        public IReadOnlyList<EditorObjectSnapshot> Snapshot => _snapshot;
        public int? SelectedId => _selectedId;
        public Vector3 SpawnPoint => _spawnPoint;
        public IReadOnlyList<string> AvailableModelKeys => _modelKeyList;

        // Set by the host (Anvil's MonoGameHost) once before the first frame ticks.
        // Volatile because it is written on the UI thread and read on the game thread.
        private volatile bool _isHostedByEditor;
        public bool IsHostedByEditor => _isHostedByEditor;

        /// <summary>
        /// Called by the embedder (e.g. <c>MonoGameHost</c>) before the engine begins
        /// ticking. Idempotent. Standalone <c>Engine.exe</c> never invokes this and
        /// the bridge reports <see cref="IsHostedByEditor"/> false.
        /// </summary>
        public void SetHostedByEditor(bool value)
        {
            _isHostedByEditor = value;
            Log($"EditorBridge.IsHostedByEditor = {value}");
        }

        // Forwarded keyboard. Bridge writers are the host's UI thread (Avalonia
        // key events); readers are the engine's game thread (Input.Update). The
        // working set is tiny (a handful of keys at most), so a short-held lock
        // is cheaper than a ConcurrentDictionary and avoids per-frame allocation.
        private readonly HashSet<int> _hostKeysDown = new HashSet<int>();
        private readonly object _hostKeysLock = new object();

        public bool IsHostKeyDown(int xnaKeyCode)
        {
            lock (_hostKeysLock) return _hostKeysDown.Contains(xnaKeyCode);
        }

        public void SetHostKeyState(int xnaKeyCode, bool down)
        {
            lock (_hostKeysLock)
            {
                if (down) _hostKeysDown.Add(xnaKeyCode);
                else _hostKeysDown.Remove(xnaKeyCode);
            }
        }

        /// <summary>
        /// Release all forwarded keys. The host calls this across a window-state transition
        /// (maximize/fullscreen/restore), which can swallow a key's KeyUp and otherwise leave it
        /// latched "down" here — drifting the editor camera until the key is pressed again.
        /// </summary>
        public void ClearHostKeys()
        {
            lock (_hostKeysLock) _hostKeysDown.Clear();
        }

        // Pointer-over-viewport gate. Defaults to true so standalone Engine.exe
        // (where no host pushes pointer-enter/leave events) is unaffected. The
        // host can disable this while the Engine tab is hidden so the engine
        // ignores Win32's globally-visible mouse state over another workspace.
        private volatile bool _hostPointerOverViewport = true;
        private volatile bool _hostDragDropActive;
        public bool IsHostDragDropActive => _hostDragDropActive;
        public void SetHostDragDropActive(bool active) => _hostDragDropActive = active;
        public bool IsHostPointerOverViewport => _hostPointerOverViewport;
        public void SetHostPointerOverViewport(bool inside)
        {
            _hostPointerOverViewport = inside;
        }

        // Keep diagnostics in dedicated log folders, with a temp fallback for
        // profiles where the application data directory cannot be written.
        public static readonly string LogPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Anvil", "Logs",
            "anvil-bridge.log");

        public static readonly string FallbackLogPath = Path.Combine(
            Path.GetTempPath(), "Anvil", "Logs",
            "anvil-bridge.log");

        // Static ctor: emit a bootstrap line before any other engine code runs.
        // If logging itself is broken (both paths fail), nothing else this class
        // does can be diagnosed — so this is the canary.
        static EditorBridge()
        {
            Log($"--- EditorBridge static init pid={Environment.ProcessId} ---");
        }

        public readonly record struct LogEntry(long Sequence, DateTime Timestamp, string Message);
        public const int LogCapacity = 1000;
        private static readonly object LogGate = new();
        private static readonly Queue<LogEntry> RecentLogs = new();
        private static long _logSequence;

        /// <summary>A copied, bounded log history. Safe to read from the editor UI thread.</summary>
        public static LogEntry[] GetLogEntries(long afterSequence = 0)
        {
            lock (LogGate) return RecentLogs.Where(entry => entry.Sequence > afterSequence).ToArray();
        }

        /// <summary>Writes in Debug and Release builds, retaining recent lines for Anvil's Console.</summary>
        public static void Log(string msg)
        {
            lock (LogGate)
            {
                var entry = new LogEntry(++_logSequence, DateTime.Now, msg ?? string.Empty);
                RecentLogs.Enqueue(entry);
                if (RecentLogs.Count > LogCapacity) RecentLogs.Dequeue();
                string line = $"[{entry.Timestamp:HH:mm:ss.fff}] {entry.Message}{Environment.NewLine}";
                Logic.CommandLine.Echo(entry.Message);
                System.Diagnostics.Debug.WriteLine(line);
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LogPath));
                    File.AppendAllText(LogPath, line);
                    return;
                }
                catch { /* fall through to fallback */ }
                try
                {
                    string dir = Path.GetDirectoryName(FallbackLogPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(FallbackLogPath, line);
                }
                catch { /* file logging never throws; the Console history is still available */ }
            }
        }

        public event Action<IReadOnlyList<EditorObjectSnapshot>> SnapshotUpdated;
        public event Action<int?> SelectionChanged;
        public event Action SceneChanged;
        public event Action<Logic.GameMode> ModeChanged;
        public event Action ModelRegistryChanged;
        public event Action<LightingBakeStatus> LightingStatusChanged;

        // Lazy-constructed on first import — needs Assets.Content + Assets.GraphicsDevice
        // populated, which only happens after ScreenManager.Load() runs.
        private AssetImporter _importer;

        public string CurrentScenePath => _scene?.ActiveScene?.FilePath;
        public string CurrentSceneName => _scene?.ActiveScene?.Name;
        public bool IsSceneDirty => _scene?.ActiveScene?.IsDirty ?? false;

        public Logic.GameMode Mode => _scene?.PlayMode?.Mode ?? Logic.GameMode.Edit;

        internal void Bind(MainSceneLogic scene, EditorLogic editor, Assets assets)
        {
            _scene = scene;
            _editor = editor;
            _assets = assets;
            BuildModelKeys(assets);

            // Plumb forwarded input through the static Input class — it cannot
            // pass the bridge along its existing call sites without a wide
            // signature change. Standalone Engine.exe sets this with a bridge
            // whose IsHostedByEditor returns false, so the host-key checks
            // short-circuit harmlessly.
            Logic.Input.HostBridge = this;

            // Forward Scene swap events to UI consumers.
            if (scene != null)
            {
                scene.SceneManager.SceneChanged += OnSceneSwap;
                scene.Lighting.StatusChanged += OnLightingStatusChanged;
                if (scene.PlayMode != null) scene.PlayMode.ModeChanged += OnModeChanged;
            }

            // Refresh the model-key dictionary whenever Assets registers a new dynamic
            // model (i.e. after AssetImporter completes). Forwarded to UI consumers via
            // ModelRegistryChanged so the Anvil assets panel + model picker repaint.
            if (assets != null)
            {
                assets.ModelRegistered += OnAssetModelRegistered;
                assets.MaterialRegistered += OnAssetMaterialRegistered;
            }

            // Confirms logging works AND that the bridge has been wired. If
            // the file does not appear at LogPath after a run, the bridge
            // never got bound (engine likely failed to boot).
            Log($"Bridge bound — scene={(scene != null)}, editor={(editor != null)}, assets={(assets != null)}, models={_modelKeyList.Count}");
            _automationReady = scene != null && editor != null && assets != null;
        }

        private void OnSceneSwap(Logic.Scene oldScene, Logic.Scene newScene)
        {
            _automationSceneGeneration = Guid.NewGuid().ToString("N");
            // Clear selection — the old SelectedObject reference is dead.
            if (_editor != null) _editor.SelectedObject = null;
            try { SceneChanged?.Invoke(); }
            catch (Exception ex) { Log("SceneChanged handler threw: " + ex); }
        }

        private void BuildModelKeys(Assets assets)
        {
            _modelKeys.Clear();
            _modelKeyList.Clear();
            if (assets == null) return;

            FieldInfo[] fields = typeof(Assets).GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                FieldInfo f = fields[i];
                if (f.FieldType != typeof(ModelDefinition)) continue;
                if (f.GetValue(assets) is ModelDefinition md && md != null)
                {
                    _modelKeys[f.Name] = md;
                    _modelKeyList.Add(f.Name);
                }
            }

            // Runtime-imported models live in a sibling dictionary on Assets; union them
            // in so EnqueueAddBasicEntity can resolve them the same way as built-ins.
            foreach (var kvp in assets.DynamicModels)
            {
                if (_modelKeys.ContainsKey(kvp.Key)) continue;
                _modelKeys[kvp.Key] = kvp.Value;
                // Map geometry is not an asset anyone places by hand.
                if (!kvp.Key.StartsWith(Maps.MapScene.ModelPrefix, StringComparison.Ordinal)) _modelKeyList.Add(kvp.Key);
            }

            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in _modelKeys)
                if (!string.IsNullOrEmpty(kvp.Value?.AssetPath)) paths[kvp.Key] = kvp.Value.AssetPath;
            _modelAssetPaths = paths;
        }

        private void OnAssetModelRegistered(string key, ModelDefinition md)
        {
            BuildModelKeys(_assets);
            try { ModelRegistryChanged?.Invoke(); }
            catch (Exception ex) { Log("ModelRegistryChanged handler threw: " + ex); }
        }

        private void OnAssetMaterialRegistered(string key)
        {
            // No key-list change, but the Assets panel's per-model texture listing may now
            // differ — reuse ModelRegistryChanged to trigger a UI refresh.
            try { ModelRegistryChanged?.Invoke(); }
            catch (Exception ex) { Log("ModelRegistryChanged (material) handler threw: " + ex); }
        }

        // ---------- enqueue API ----------

        public void RequestSelect(int? id)
        {
            _pendingOps.Enqueue(() =>
            {
                if (_editor == null || _scene == null) return;
                if (id == null) { _editor.SelectedObject = null; return; }
                TransformableObject found = LookupById(id.Value);
                // Don't clobber the current selection with null when the requested
                // id can't be resolved — the entity may not have been published in
                // the snapshot yet (newly added) or it was just deleted on the
                // engine side. Clearing here causes the Inspector to "open then
                // close immediately" from the UI's perspective.
                if (found == null)
                {
                    Log($"RequestSelect: id={id.Value} not resolved; keeping current selection");
                    return;
                }
                _editor.SelectedObject = found;
            });
        }

        public void EnqueueGameThreadAction(Action action)
        {
            if (action == null) return;
            _pendingOps.Enqueue(() =>
            {
                try { action(); }
                catch (Exception ex) { Log("EnqueueGameThreadAction threw: " + ex); }
            });
        }

        public void EnqueueMutate(int id, Action<TransformableObject> mutate)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() =>
            {
                TransformableObject obj = LookupById(id);
                if (obj == null) return;
                try { mutate(obj); } catch { /* swallow per-op errors */ }
            });
        }

        public void EnqueueAddComponent(int entityId, string componentType)
        {
            _pendingOps.Enqueue(() =>
            {
                var definition = ComponentRegistry.Find(componentType);
                if (definition == null) return;
                if (entityId == MainCameraId)
                {
                    var camera = _scene.ActiveScene?.MainCamera;
                    if (camera == null || !Camera.SupportsComponent(componentType)) return;
                    var component = definition.Create();
                    // The usual default (Spin Example) would spin the view; a camera wants Freecam.
                    if (component is ScriptBehaviourComponent script) script.ScriptId = Scripting.FreecamScript.ScriptId;
                    if (camera.AddComponent(component)) _scene.ActiveScene.IsDirty = true;
                    return;
                }
                var entity = LookupEntityById(entityId);
                if (entity == null) return;
                if (entity.AddComponent(definition.Create(entity))) _scene.ActiveScene.IsDirty = true;
            });
        }

        // Entity ids are positive; the Main Camera's hierarchy entry uses this id.
        public const int MainCameraId = -1;

        private List<GameComponent> ComponentsOf(int entityId) =>
            entityId == MainCameraId ? _scene.ActiveScene?.MainCamera?.Components : LookupEntityById(entityId)?.Components;

        private GameComponent FindComponent(int entityId, string componentType, Guid? instanceId = null)
        {
            var type = ComponentRegistry.Find(componentType)?.ComponentType;
            return ComponentsOf(entityId)?.FirstOrDefault(c => c.GetType() == type &&
                (!instanceId.HasValue || c.InstanceId == instanceId.Value));
        }

        public void EnqueueRemoveComponent(int entityId, string componentType, Guid? instanceId = null)
        {
            _pendingOps.Enqueue(() =>
            {
                var component = FindComponent(entityId, componentType, instanceId);
                if (component == null) return;
                bool removed = entityId == MainCameraId
                    ? _scene.ActiveScene.MainCamera.RemoveComponent(component)
                    : LookupEntityById(entityId).RemoveComponent(component);
                if (removed) _scene.ActiveScene.IsDirty = true;
            });
        }

        public void EnqueueSetRole(int entityId, GameObjectRole role)
        {
            if (!Enum.IsDefined(role)) return;
            _pendingOps.Enqueue(() =>
            {
                var entity = LookupEntityById(entityId);
                if (entity == null || entity.RoleId == role.ToString()) return;
                entity.Role = role;
                _scene.ActiveScene.IsDirty = true;
            });
        }

        public IReadOnlyList<ClassificationDefinition> Classifications => ClassificationCatalog.Project.Entries;

        public void EnqueueSetClassification(int entityId, ClassificationKind kind, string definitionId) => _pendingOps.Enqueue(() =>
        {
            if (ClassificationCatalog.Project.Find(kind, definitionId) == null) return;
            var entity = LookupEntityById(entityId);
            if (entity == null) return;
            switch (kind)
            {
                case ClassificationKind.Layer: entity.LayerId = definitionId; break;
                case ClassificationKind.Tag: entity.TagId = definitionId; break;
                case ClassificationKind.Role: entity.RoleId = definitionId; break;
                default: return;
            }
            _scene.ActiveScene.IsDirty = true;
        });

        public void EnqueueEditClassification(ClassificationEdit edit, ClassificationKind kind, string definitionId, string name, Action<string> completed) => _pendingOps.Enqueue(() =>
        {
            var catalog = ClassificationCatalog.Project;
            string error;
            bool success;
            switch (edit)
            {
                case ClassificationEdit.Add: success = catalog.Add(kind, name, out error); break;
                case ClassificationEdit.Rename: success = catalog.Rename(kind, definitionId, name, out error); break;
                case ClassificationEdit.Remove: success = catalog.Remove(kind, definitionId, out error); break;
                default: success = false; error = "Choose a valid operation."; break;
            }
            // Deleted IDs resolve to the category default, including in unloaded scenes and prefabs.
            if (success && edit == ClassificationEdit.Remove && _scene?.ActiveScene != null) _scene.ActiveScene.IsDirty = true;
            completed?.Invoke(success ? null : error);
        });

        public void EnqueueSetLightmap(int entityId, bool lightmapStatic, float lightmapScale)
        {
            _pendingOps.Enqueue(() =>
            {
                var entity = LookupEntityById(entityId);
                if (entity == null) return;
                float scale = entity.LightmapScale;
                entity.LightmapScale = lightmapScale;
                if (entity.LightmapStatic == lightmapStatic && entity.LightmapScale == scale) return;
                entity.LightmapStatic = lightmapStatic;
                _scene.ActiveScene.IsDirty = true;
            });
        }

        public void EnqueueSetPersistent(int entityId, bool persistent)
        {
            _pendingOps.Enqueue(() =>
            {
                var entity = LookupEntityById(entityId);
                if (entity == null || entity.Persistent == persistent) return;
                entity.Persistent = persistent;
                _scene.ActiveScene.IsDirty = true;
            });
        }

        public void EnqueueMutateComponent(int entityId, string componentType, Action<GameComponent> mutate, Guid? instanceId = null)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() =>
            {
                var component = FindComponent(entityId, componentType, instanceId);
                if (component == null) return;
                mutate(component);
                // Camera-hosted components get a null owner (see ScriptBehaviourComponent.HostCamera).
                component.OnChanged(LookupEntityById(entityId));
                _scene.ActiveScene.IsDirty = true;
            });
        }

        public void EnqueueSetAudioEnabled(bool enabled) =>
            _pendingOps.Enqueue(() => Audio.IsMuted = !enabled);

        public void EnqueuePlayAudio(int entityId, bool play)
        {
            _pendingOps.Enqueue(() =>
            {
                if (FindComponent(entityId, AudioComponent.TypeId) is not AudioComponent audio) return;
                if (play) audio.Play(LookupEntityById(entityId));
                else audio.OnStop();
            });
        }

        public void EnqueueMutateMaterial(int entityId, Action<MaterialEffect> mutate)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() =>
            {
                BasicEntity be = LookupEntityById(entityId);
                if (be == null || be.Material == null) return;
                try { mutate(be.Material); } catch { /* swallow */ }
            });
        }

        public void EnqueueAddPointLight(Vector3 position, float radius, Color color, float intensity)
        {
            Log($"EnqueueAddPointLight pos={position} radius={radius} intensity={intensity}");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) { Log("AddPointLight: scene is null"); return; }
                try
                {
                    PointLight light = _scene.EditorAddPointLight(position, radius, color, intensity);
                    Log($"AddPointLight ok: id={light?.Id}");
                }
                catch (Exception ex) { Log("AddPointLight threw: " + ex); }
            });
        }

        public void EnqueueAddSpotLight(Vector3 position, Vector3 direction, float radius, Color color, float intensity, float spotAngle)
        {
            Log($"EnqueueAddSpotLight pos={position} dir={direction} radius={radius} angle={spotAngle}");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) { Log("AddSpotLight: scene is null"); return; }
                try
                {
                    SpotLight light = _scene.EditorAddSpotLight(position, direction, radius, color, intensity, spotAngle);
                    Log($"AddSpotLight ok: id={light?.Id}");
                }
                catch (Exception ex) { Log("AddSpotLight threw: " + ex); }
            });
        }

        public void EnqueueAddDirectionalLight(Vector3 direction, Color color, float intensity)
        {
            Log($"EnqueueAddDirectionalLight dir={direction} intensity={intensity}");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) { Log("AddDirectionalLight: scene is null"); return; }
                try
                {
                    DirectionalLight light = _scene.EditorAddDirectionalLight(direction, color, intensity);
                    Log($"AddDirectionalLight ok: id={light?.Id}");
                }
                catch (Exception ex) { Log("AddDirectionalLight threw: " + ex); }
            });
        }

        public void EnqueueAddDecal(Vector3 position, Vector3 scale)
        {
            Log($"EnqueueAddDecal pos={position} scale={scale}");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) { Log("AddDecal: scene is null"); return; }
                // Saving skips a decal whose texture isn't an Assets field, so fall back to another one.
                Microsoft.Xna.Framework.Graphics.Texture2D texture = _assets?.DefaultDecal ?? _assets?.ErrorTexture;
                if (texture == null) { Log("AddDecal: no decal texture loaded"); return; }
                try
                {
                    Decal decal = _scene.EditorAddDecal(texture, position, scale);
                    Log($"AddDecal ok: id={decal.Id}");
                }
                catch (Exception ex) { Log("AddDecal threw: " + ex); }
            });
        }

        public void EnqueueSetDecalTexture(int decalId, string texturePath)
        {
            _pendingOps.Enqueue(() =>
            {
                if (LookupById(decalId) is not Decal decal) return;
                string path = string.IsNullOrWhiteSpace(texturePath) ? null : texturePath.Replace('\\', '/');
                if (path == decal.TexturePath) return;
                var texture = path == null ? _assets?.DefaultDecal : Decal.LoadTexture(path);
                // Not built yet, or not a texture: keep the current one (the loader logged why).
                if (texture == null) return;
                decal.Texture = texture;
                decal.TexturePath = path;
                _scene.ActiveScene.IsDirty = true;
            });
        }

        public void EnqueueAddBasicEntity(string modelKey, Vector3 position, string name = null, Vector3? scale = null,
            IReadOnlyList<string> componentTypes = null, bool select = false)
        {
            Log($"EnqueueAddBasicEntity modelKey={modelKey} pos={position}");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null || _assets == null) { Log("AddBasicEntity: scene/assets null"); return; }
                if (string.IsNullOrEmpty(modelKey)) { Log("AddBasicEntity: empty modelKey"); return; }
                if (!_modelKeys.TryGetValue(modelKey, out ModelDefinition md) || md == null)
                {
                    Log($"AddBasicEntity: model '{modelKey}' not in registry");
                    return;
                }
                try
                {
                    BasicEntity entity = AddBasicEntityNow(modelKey, md, position, name, scale, componentTypes);
                    Log($"AddBasicEntity ok: id={entity?.Id}");
                    if (select && entity != null) RequestSelect(entity.Id);
                }
                catch (Exception ex) { Log("AddBasicEntity threw: " + ex); }
            });
        }

        // Shared by UI and typed automation commands, on the game thread. Exceptions reach the automation caller.
        private BasicEntity AddBasicEntityNow(string modelKey, ModelDefinition md, Vector3 position, string name,
            Vector3? scale, IReadOnlyList<string> componentTypes)
        {
            if (md.Model == null && _assets.ErrorModel != null) md = _assets.ErrorModel;
            MaterialEffect material;
            if (md == _assets.ErrorModel)
                material = (_assets.ErrorModelMaterial ?? _assets.ErrorMaterial)?.Clone();
            else if (_assets.TryGetDynamicMaterial(modelKey, out MaterialEffect bound)) material = bound.Clone();
            else if (_assets.HasOwnMaterials(modelKey)) material = null; // Generated models: per-part materials.
            else if (_assets.DynamicModels.ContainsKey(modelKey)) material = (_assets.ErrorMaterial ?? _assets.BaseMaterial)?.Clone();
            else material = null; // Built-ins retain their embedded per-mesh-part materials.
            BasicEntity entity = _scene.EditorAddBasicEntity(md, material, position);
            if (entity != null)
            {
                if (!string.IsNullOrWhiteSpace(name)) entity.Name = name;
                if (scale is { } size) entity.Scale = size;
                foreach (string type in componentTypes ?? Array.Empty<string>())
                    if (ComponentRegistry.Find(type) is { } definition) entity.AddComponent(definition.Create(entity));
            }
            return entity;
        }

        public void EnqueueDelete(int id)
        {
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) return;
                _scene.EditorDelete(id);
            });
        }

        // ---------- prefabs ----------

        public void EnqueueCreatePrefab(int entityId, string folder, Action<string, string> onCompleted = null)
        {
            _pendingOps.Enqueue(() =>
            {
                var entity = _scene == null ? null : LookupEntityById(entityId);
                if (entity == null) { onCompleted?.Invoke(null, "The gameobject is gone."); return; }
                Prefab prefab = PrefabUtility.CreatePrefab(_scene, entity, folder, out string error);
                Log(prefab != null ? $"CreatePrefab: '{entity.Name}' saved as '{prefab.Path}'" : $"CreatePrefab '{entity.Name}' failed: {error}");
                onCompleted?.Invoke(prefab?.Path, error);
            });
        }

        public void EnqueueApplyPrefab(int entityId, Action<int, string> onCompleted = null)
        {
            _pendingOps.Enqueue(() =>
            {
                if (!CanEditPrefabs(out var entity, entityId, out string error)) { onCompleted?.Invoke(-1, error); return; }
                int changed = PrefabUtility.ApplyToPrefab(_scene, entity, out error);
                KeepSelectionOnReplaced();
                Log(changed >= 0 ? $"ApplyPrefab: '{entity.PrefabPath}' saved, {changed} other instance(s) updated" : $"ApplyPrefab failed: {error}");
                onCompleted?.Invoke(changed, error);
            });
        }

        public void EnqueueRevertPrefab(int entityId, Action<string> onCompleted = null)
        {
            _pendingOps.Enqueue(() =>
            {
                if (!CanEditPrefabs(out var entity, entityId, out string error)) { onCompleted?.Invoke(error); return; }
                PrefabUtility.RevertToPrefab(_scene, entity, out error);
                KeepSelectionOnReplaced();
                if (error != null) Log("RevertPrefab failed: " + error);
                onCompleted?.Invoke(error);
            });
        }

        public void EnqueueUnpackPrefab(int entityId)
        {
            _pendingOps.Enqueue(() =>
            {
                if (CanEditPrefabs(out var entity, entityId, out string error)) PrefabUtility.Unpack(_scene, entity);
                else Log("UnpackPrefab: " + error);
            });
        }

        public void EnqueueInstantiatePrefab(string prefab, Vector3 position, Action<int?> onCompleted = null)
        {
            _pendingOps.Enqueue(() =>
            {
                Prefab loaded = _scene == null ? null : Prefab.Load(prefab);
                BasicEntity entity = loaded == null ? null : _scene.InstantiatePrefab(loaded, position);
                if (entity == null) Log($"InstantiatePrefab: can't place '{prefab}'");
                else if (_editor != null) _editor.SelectedObject = entity;
                onCompleted?.Invoke(entity?.Id);
            });
        }

        // Applying or reverting rewrites instances in place (a new model needs a new BasicEntity) under the same IDs.
        private bool CanEditPrefabs(out BasicEntity entity, int entityId, out string error)
        {
            entity = _scene == null ? null : LookupEntityById(entityId);
            error = entity == null ? "The gameobject is gone."
                : Mode != Logic.GameMode.Edit ? "Stop Play before changing prefabs."
                : !entity.IsPrefabInstance ? $"'{entity.Name}' is not a prefab instance."
                : null;
            return error == null;
        }

        // A selected gameobject that was rebuilt in place is selected again as its new self.
        private void KeepSelectionOnReplaced()
        {
            if (_editor?.SelectedObject is BasicEntity selected && !_scene.BasicEntities.Contains(selected))
                _editor.SelectedObject = LookupEntityById(selected.Id);
        }

        public void EnqueueImportModel(string sourceFilePath, Action<string> onCompleted)
        {
            Log($"EnqueueImportModel path='{sourceFilePath}'");
            _pendingOps.Enqueue(() =>
            {
                if (_assets == null) { Log("ImportModel: assets null"); onCompleted?.Invoke(null); return; }
                if (_assets.Content == null || _assets.GraphicsDevice == null)
                {
                    Log("ImportModel: Assets.Content / GraphicsDevice not initialised yet.");
                    onCompleted?.Invoke(null);
                    return;
                }
                try
                {
                    if (_importer == null)
                        _importer = new AssetImporter(_assets.Content, _assets.GraphicsDevice, _assets);
                    string requestedKey = System.IO.Path.GetFileNameWithoutExtension(sourceFilePath);
                    string key = ImportModelNow(sourceFilePath, requestedKey);
                    onCompleted?.Invoke(key);
                }
                catch (Exception ex)
                {
                    Log("ImportModel threw: " + ex);
                    onCompleted?.Invoke(null);
                }
            });
        }

        public void EnqueueImportTextures(string modelKey, string[] sourcePaths, Action onCompleted)
        {
            Log($"EnqueueImportTextures modelKey={modelKey} count={(sourcePaths?.Length ?? 0)}");
            _pendingOps.Enqueue(() =>
            {
                if (_assets == null || _assets.Content == null || _assets.GraphicsDevice == null)
                {
                    Log("ImportTextures: assets/content not ready");
                    onCompleted?.Invoke();
                    return;
                }
                try
                {
                    if (_importer == null)
                        _importer = new AssetImporter(_assets.Content, _assets.GraphicsDevice, _assets);

                    if (_importer.BindTextures(modelKey, sourcePaths, out MaterialEffect material) && material != null)
                        ApplyMaterialToExistingInstances(modelKey, material);
                    // Assets.RegisterMaterial fired MaterialRegistered → ModelRegistryChanged,
                    // which refreshes the Assets panel's texture listing.
                }
                catch (Exception ex) { Log("ImportTextures threw: " + ex); }
                finally { onCompleted?.Invoke(); }
            });
        }

        public void EnqueueDeleteModelAsset(string modelKey, Action onCompleted)
        {
            Log($"EnqueueDeleteModelAsset modelKey={modelKey}");
            _pendingOps.Enqueue(() =>
            {
                if (_assets == null) { onCompleted?.Invoke(); return; }
                try
                {
                    if (!_assets.DynamicModels.ContainsKey(modelKey))
                    {
                        Log($"DeleteModelAsset: '{modelKey}' is not a deletable (imported) model");
                        onCompleted?.Invoke();
                        return;
                    }
                    _assets.UnregisterModel(modelKey); // fires ModelRegistered → rebuilds keys + ModelRegistryChanged

                    if (_importer == null && _assets.Content != null && _assets.GraphicsDevice != null)
                        _importer = new AssetImporter(_assets.Content, _assets.GraphicsDevice, _assets);
                    _importer?.DeleteModelContent(modelKey);
                }
                catch (Exception ex) { Log("DeleteModelAsset threw: " + ex); }
                finally { onCompleted?.Invoke(); }
            });
        }

        public IReadOnlyList<string> GetModelTextureFiles(string modelKey) =>
            AssetImporter.ListModelTextures(modelKey);

        public bool IsDeletableModel(string modelKey) =>
            _assets != null && _assets.DynamicModels.ContainsKey(modelKey);

        public string ContentSourceRoot => AssetImporter.LocateEngineContentRoot();

        public string GetModelAssetPath(string modelKey) =>
            modelKey != null && _modelAssetPaths.TryGetValue(modelKey, out string path) ? path : null;

        // Copies texture slots + scalar material fields from a freshly bound material onto
        // every already-placed entity using the same model, so dropping textures updates
        // instances already in the scene. The draw path reads these fields live each frame,
        // so no re-registration is needed.
        private void ApplyMaterialToExistingInstances(string modelKey, MaterialEffect source)
        {
            if (_scene == null || source == null) return;
            if (!_modelKeys.TryGetValue(modelKey, out ModelDefinition md) || md == null) return;

            int count = 0;
            foreach (BasicEntity be in _scene.BasicEntities)
            {
                if (be == null || be.ModelDefinition != md || be.Material == null) continue;
                CopyMaterialSlots(source, be.Material);
                count++;
            }
            Log($"ApplyMaterialToExistingInstances: '{modelKey}' updated {count} instance(s)");
        }

        private static void CopyMaterialSlots(MaterialEffect from, MaterialEffect to)
        {
            if (from == null || to == null) return;
            to.DiffuseColor = from.DiffuseColor;
            to.Roughness = from.Roughness;
            to.Metallic = from.Metallic;
            to.Type = from.Type;
            // Set the flags explicitly first; the texture setters below only ever set a flag
            // true (they ignore null), so a slot 'from' lacks must be cleared here.
            to.HasDiffuse = from.HasDiffuse;
            to.HasNormalMap = from.HasNormalMap;
            to.HasRoughnessMap = from.HasRoughnessMap;
            to.HasMetallic = from.HasMetallic;
            to.HasMask = from.HasMask;
            to.HasDisplacement = from.HasDisplacement;
            to.AlbedoMap = from.AlbedoMap;
            to.NormalMap = from.NormalMap;
            to.RoughnessMap = from.RoughnessMap;
            to.MetallicMap = from.MetallicMap;
            to.Mask = from.Mask;
            to.DisplacementMap = from.DisplacementMap;
        }

        // -------- Baked lighting --------

        public LightingBakeStatus LightingStatus => _scene?.Lighting.Status ?? LightingBakeStatus.Idle;

        private void OnLightingStatusChanged(LightingBakeStatus status)
        {
            try { LightingStatusChanged?.Invoke(status); }
            catch (Exception ex) { Log("LightingStatusChanged handler threw: " + ex); }
        }

        public LightingSettings GetLightingSettings() =>
            _scene?.ActiveScene?.Lighting?.Clone() ?? new LightingSettings();

        public IReadOnlyList<Renderer.Features.RenderPipelineLayer> GetRenderPipeline() =>
            Renderer.Features.RenderFeatures.Describe();

        public event Action RenderPipelineChanged
        {
            add => Renderer.Features.RenderFeatures.Changed += value;
            remove => Renderer.Features.RenderFeatures.Changed -= value;
        }

        public void EnqueueRefreshRenderPipeline() =>
            _pendingOps.Enqueue(Renderer.Features.RenderFeatures.Refresh);

        public void EnqueueCreateRenderFeature(string name, Renderer.Features.RenderFeatureEvent at, Action<Guid> onCompleted)
        {
            Log($"EnqueueCreateRenderFeature name='{name}' at={at}");
            _pendingOps.Enqueue(() =>
            {
                Guid id = Guid.Empty;
                try { id = Renderer.Features.RenderFeatures.Create(name, at).Id; }
                catch (Exception ex) { Log("CreateRenderFeature threw: " + ex); }
                onCompleted?.Invoke(id);
            });
        }

        public void EnqueueMutateRenderFeature(Guid id, Action<Renderer.Features.RenderFeature> mutate)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() => Renderer.Features.RenderFeatures.Mutate(id, mutate));
        }

        public void EnqueueMoveRenderFeature(Guid id, int direction) =>
            _pendingOps.Enqueue(() => Renderer.Features.RenderFeatures.Move(id, direction));

        public void EnqueueRecompileRenderFeature(Guid id) =>
            _pendingOps.Enqueue(() => Renderer.Features.RenderFeatures.Recompile(id));

        public void EnqueueDeleteRenderFeature(Guid id, bool deleteShader, Action<string> deleteFile)
        {
            Log($"EnqueueDeleteRenderFeature id={id} deleteShader={deleteShader}");
            _pendingOps.Enqueue(() => Renderer.Features.RenderFeatures.Remove(id, deleteShader, deleteFile));
        }

        public EnvironmentSettings GetEnvironmentSettings() =>
            _scene?.ActiveScene?.Environment?.Clone() ?? new EnvironmentSettings();

        public void EnqueueMutateEnvironment(Action<EnvironmentSettings> mutate)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() =>
            {
                var active = _scene?.ActiveScene;
                if (active == null) return;
                var settings = active.Environment.Clone();
                mutate(settings);
                settings.Normalize();
                active.Environment = settings;
                active.IsDirty = true;
                if (active.EnvironmentSample != null) active.EnvironmentSample.NeedsUpdate = true;
            });
        }

        public void EnqueueMutatePost(Action<PostProcessSettings> mutate)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() =>
            {
                var active = _scene?.ActiveScene;
                if (active == null) return;
                var settings = active.Environment.Clone();
                settings.Post ??= new PostProcessSettings();
                mutate(settings.Post);
                settings.Normalize();
                active.Environment = settings;
                active.IsDirty = true;
            });
        }

        /// <summary>Tests swap this for an importer working in a temporary Content folder.</summary>
        internal Func<GeneratedMaterialImporter> GeneratedMaterialImporterFactory = () => new GeneratedMaterialImporter();

        public void EnqueueImportGeneratedMaterial(string cacheDir, Action<string, string> onCompleted, int? assignToId = null)
        {
            Log($"EnqueueImportGeneratedMaterial '{cacheDir}'");
            _pendingOps.Enqueue(() =>
            {
                try
                {
                    string material = GeneratedMaterialImporterFactory().Import(cacheDir);
                    if (assignToId.HasValue)
                    {
                        BasicEntity entity = _scene == null ? null : LookupEntityById(assignToId.Value);
                        if (entity != null) MaterialAsset.Assign(entity, material);
                        else Log($"ImportGeneratedMaterial: gameobject {assignToId} is gone, the material was only imported");
                    }
                    onCompleted?.Invoke(material, null);
                }
                catch (Exception ex)
                {
                    Log("ImportGeneratedMaterial threw: " + ex);
                    onCompleted?.Invoke(null, ex.Message);
                }
            });
        }

        public void EnqueueImportSkybox(string sourcePath, Action<string> onCompleted)
        {
            var requestedScene = _scene?.ActiveScene;
            _pendingOps.Enqueue(() =>
            {
                string error = null;
                try
                {
                    if (requestedScene == null || requestedScene != _scene?.ActiveScene)
                        throw new InvalidOperationException("The scene changed. Select the skybox again.");
                    string extension = Path.GetExtension(sourcePath).ToLowerInvariant();
                    if (extension != ".png" && extension != ".jpg" && extension != ".jpeg")
                        throw new InvalidDataException("Select a PNG or JPEG panorama.");
                    var service = (Microsoft.Xna.Framework.Graphics.IGraphicsDeviceService)
                        Globals.content.ServiceProvider.GetService(typeof(Microsoft.Xna.Framework.Graphics.IGraphicsDeviceService));
                    using (var stream = File.OpenRead(sourcePath))
                    using (var image = Microsoft.Xna.Framework.Graphics.Texture2D.FromStream(service.GraphicsDevice, stream))
                    {
                        if (image.Width < 2 || image.Height < 2)
                            throw new InvalidDataException("The skybox image is too small.");
                    }
                    string relative = "Environment/Skyboxes/" + Guid.NewGuid().ToString("N") + "/" + Path.GetFileName(sourcePath);
                    string destination = Path.Combine(ContentSourceRoot, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(destination));
                    File.Copy(sourcePath, destination);
                    string runtimePath = Path.GetFullPath(Path.Combine(Globals.content.RootDirectory, relative));
                    if (!string.Equals(runtimePath, Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(runtimePath));
                        File.Copy(destination, runtimePath);
                    }
                    var settings = requestedScene.Environment.Clone();
                    settings.SkyboxPath = relative;
                    settings.DayNightCycle = false;
                    requestedScene.Environment = settings;
                    requestedScene.IsDirty = true;
                    if (requestedScene.EnvironmentSample != null) requestedScene.EnvironmentSample.NeedsUpdate = true;
                }
                catch (Exception ex) { error = ex.Message; Log("Import skybox: " + ex); }
                onCompleted?.Invoke(error);
            });
        }

        public void EnqueueMutateLighting(Action<LightingSettings> mutate)
        {
            if (mutate == null) return;
            _pendingOps.Enqueue(() =>
            {
                Logic.Scene active = _scene?.ActiveScene;
                if (active == null) return;
                try { mutate(active.Lighting); active.IsDirty = true; }
                catch (Exception ex) { Log("EnqueueMutateLighting threw: " + ex); }
            });
        }

        public void EnqueueBakeLighting()
        {
            Log("EnqueueBakeLighting");
            _pendingOps.Enqueue(() =>
            {
                if (_scene?.ActiveScene == null) return;
                _scene.Lighting.StartBake(_scene.ActiveScene);
            });
        }

        public void CancelLightingBake() => _scene?.Lighting.Cancel();

        public void EnqueueClearBakedLighting()
        {
            _pendingOps.Enqueue(() => _scene?.Lighting.ClearBake(_scene.ActiveScene));
        }

        public string GetBakedLightingSummary()
        {
            ProbeVolumeData d = _scene?.ActiveScene?.BakedProbes;
            LightmapData l = _scene?.ActiveScene?.BakedLightmaps;
            if (d == null && l == null) return null;
            string summary = d == null ? "" :
                $"{d.CountX}×{d.CountY}×{d.CountZ} probes ({d.ProbeCount:N0}) · {d.SamplesPerProbe} rays · " +
                $"{d.Bounces} bounce{(d.Bounces == 1 ? "" : "s")} · baked {d.BakedAtUtc.ToLocalTime():g} in {d.BakeSeconds:0.0} s";
            if (l != null)
            {
                int texels = 0;
                foreach (LightmapData.Page page in l.Pages) texels += page.Width * page.Height;
                summary += (summary.Length > 0 ? "\n" : "") +
                           $"Lightmaps: {l.Instances.Count} gameobjects · {l.TexelCount:N0} texels on {l.Pages.Count} page{(l.Pages.Count == 1 ? "" : "s")} " +
                           $"({texels / 1024:N0}k) · {l.Samples} rays · {l.Channels.Count} shadow mask light{(l.Channels.Count == 1 ? "" : "s")} · {l.BakeSeconds:0.0} s";
            }
            return summary;
        }

        public void EnqueueNewScene()
        {
            Log("EnqueueNewScene");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) { Log("NewScene: scene-logic null"); return; }
                try { _scene.SceneManager.NewScene(); }
                catch (Exception ex) { Log("NewScene threw: " + ex); }
            });
        }

        public void EnqueueResetProject(Action<string> deleteSource, Action<ProjectReset.Result> onCompleted)
        {
            Log("EnqueueResetProject");
            _pendingOps.Enqueue(() =>
            {
                var result = new ProjectReset.Result();
                try
                {
                    if (_scene == null || _assets == null) throw new InvalidOperationException("the engine isn't ready");
                    // Stop would swap the scene being edited back in over the new one.
                    if (Mode != GameMode.Edit) throw new InvalidOperationException("stop Play first");

                    // An empty scene first, so no gameobject still uses an imported model.
                    _scene.SceneManager.NewScene(Path.GetFileNameWithoutExtension(ProjectReset.FirstScene));
                    foreach (string key in new List<string>(_assets.DynamicModels.Keys))
                        _assets.UnregisterModel(key);

                    ProjectReset.Options options = ProjectReset.Options.ForThisCheckout();
                    options.DeleteSource = deleteSource;
                    result = ProjectReset.Run(options);
                    SceneList.Load();
                    ClassificationCatalog.LoadProject();
                    // RenderFeatures.json and the RenderFeatures folder are gone: no render features.
                    Renderer.Features.RenderFeatures.Load(null);

                    _scene.AddDefaultSun();
                    string firstScene = Path.Combine(options.ContentRoot,
                        ProjectReset.FirstScene.Replace('/', Path.DirectorySeparatorChar));
                    if (!_scene.SceneManager.SaveScene(firstScene))
                        result.Errors.Add($"couldn't save {ProjectReset.FirstScene}");
                }
                catch (Exception ex)
                {
                    Log("ResetProject threw: " + ex);
                    result.Errors.Add(ex.Message);
                }
                onCompleted?.Invoke(result);
            });
        }

        public void EnqueueLoadScene(string path)
        {
            Log($"EnqueueLoadScene path='{path}'");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null || _assets == null) { Log("LoadScene: scene-logic null"); return; }
                if (!File.Exists(path)) { Log($"LoadScene: scene file '{path}' not found"); return; }
                _sceneLoad = new Logic.SceneLoadOperation(path, carryPersistent: false, blocking: false, loadingScreen: false)
                {
                    // The editor has no frame rate to protect, only the window to keep answering.
                    BudgetMs = EditorLoadBudgetMs,
                };
                ReportSceneLoad(_sceneLoad.SceneName, 0f);
            });
        }

        public event Action<string, float> SceneLoadProgress;

        private const float EditorLoadBudgetMs = 30f;
        private Logic.SceneLoadOperation _sceneLoad;

        private void AdvanceSceneLoad()
        {
            Logic.SceneLoadOperation load = _sceneLoad;
            load.Update(_assets, (_, loaded) =>
            {
                _scene.SceneManager.SetActiveScene(loaded);
                return ReferenceEquals(_scene.ActiveScene, loaded);
            }, covered: true);
            if (load.IsDone) _sceneLoad = null;
            ReportSceneLoad(load.IsDone ? null : load.SceneName, load.IsDone ? 0f : load.Progress);
        }

        private void ReportSceneLoad(string sceneName, float progress)
        {
            try { SceneLoadProgress?.Invoke(sceneName, progress); }
            catch (Exception ex) { Log("SceneLoadProgress handler threw: " + ex); }
        }

        public void EnqueueSaveScene(string path)
        {
            Log($"EnqueueSaveScene path='{path}'");
            _pendingOps.Enqueue(() =>
            {
                if (_scene == null) { Log("SaveScene: scene-logic null"); return; }
                try
                {
                    bool ok = _scene.SceneManager.SaveScene(path);
                    if (!ok) Log("SaveScene returned false");
                }
                catch (Exception ex) { Log("SaveScene threw: " + ex); }
            });
        }

        public void RequestGizmoMode(EditorLogic.GizmoModes? mode)
        {
            _pendingOps.Enqueue(() =>
            {
                if (_editor == null) return;
                if (mode is EditorLogic.GizmoModes m)
                {
                    GameStats.e_gizmoMode = m;
                    _editor.IsGizmoSuppressed = false;
                }
                else
                {
                    // null → Select tool: gizmo hidden, only picking active.
                    _editor.IsGizmoSuppressed = true;
                }
            });
        }

        public void RequestPlay()
        {
            _pendingOps.Enqueue(() =>
            {
                if (_scene?.PlayMode == null) { Log("RequestPlay: PlayMode null"); return; }
                try { _scene.PlayMode.Play(); }
                catch (Exception ex) { Log("Play threw: " + ex); }
            });
        }

        public void RequestStop()
        {
            _pendingOps.Enqueue(() =>
            {
                if (_scene?.PlayMode == null) { Log("RequestStop: PlayMode null"); return; }
                try { _scene.PlayMode.Stop(); }
                catch (Exception ex) { Log("Stop threw: " + ex); }
            });
        }

        private void OnModeChanged(Logic.GameMode mode)
        {
            try { ModeChanged?.Invoke(mode); }
            catch (Exception ex) { Log("ModeChanged handler threw: " + ex); }
        }

        // ---------- engine-side drain ----------

        /// <summary>
        /// Called once per frame on the game thread. Drains queued ops, refreshes the
        /// snapshot, and raises events. Events fire on the game thread — UI consumers
        /// must marshal to the UI thread themselves.
        /// </summary>
        internal void DrainAndPublish()
        {
            if (_scene == null || _editor == null) return;

            // 1. Drain queued operations. A scene load holds everything queued behind it (and automation),
            // so nothing edits the scene that is about to be replaced.
            if (_sceneLoad != null) AdvanceSceneLoad();
            while (_sceneLoad == null && _pendingOps.TryDequeue(out Action op))
            {
                try { op(); }
                catch (Exception ex) { Log("op threw: " + ex); }
            }

            if (_sceneLoad == null) DrainAutomation();

            try { WatchMapEdits(); }
            catch (Exception ex) { Log("WatchMapEdits threw: " + ex); }

            // 2. Cache spawn point for "Add at camera focus".
            if (_scene.Camera != null)
            {
                _spawnPoint = _scene.Camera.Position + _scene.Camera.Forward * 5f;
            }

            // 3. Selection sync. A selected bone follows its gameobject when that is rebuilt, and goes with it.
            if (_editor.SelectedObject is BoneObject bone && !_scene.BasicEntities.Contains(bone.Owner))
                _editor.SelectedObject = LookupById(bone.Id);
            int? sel = _editor.SelectedObject?.Id;
            if (sel != _selectedId)
            {
                _selectedId = sel;
                try { SelectionChanged?.Invoke(sel); }
                catch (Exception ex) { Log("SelectionChanged threw: " + ex); }
            }

            // 4. Throttle snapshot publication.
            if (!PublishSnapshots) return;
            _framesSinceLastPublish++;
            if (_framesSinceLastPublish < PublishEveryNFrames) return;
            _framesSinceLastPublish = 0;

            List<EditorObjectSnapshot> next;
            try { next = BuildSnapshot(); }
            catch (Exception ex) { Log("BuildSnapshot threw: " + ex); return; }

            _snapshot = next;
            try { SnapshotUpdated?.Invoke(next); }
            catch (Exception ex) { Log("SnapshotUpdated handler threw: " + ex); }
        }

        private List<EditorObjectSnapshot> BuildSnapshot()
        {
            int capacity = (_scene.BasicEntities?.Count ?? 0)
                         + (_scene.PointLights?.Count ?? 0)
                         + (_scene.DirectionalLights?.Count ?? 0)
                         + (_scene.Decals?.Count ?? 0)
                         + 1;
            List<EditorObjectSnapshot> list = new List<EditorObjectSnapshot>(capacity);

            // Camera — synthesize a snapshot entry so the hierarchy shows it.
            if (_scene.Camera != null)
            {
                list.Add(new EditorObjectSnapshot(
                    id: MainCameraId,
                    name: "Main Camera",
                    kind: EditorObjectKind.Camera,
                    position: _scene.Camera.Position,
                    rotation: Matrix.Identity,
                    scale: Vector3.One,
                    isEnabled: true,
                    light: null,
                    material: null,
                    components: _scene.ActiveScene?.MainCamera?.Components.Select(ComponentRegistry.Capture).ToArray())
                {
                    CameraForward = _scene.Camera.Forward,
                    CameraFieldOfView = _scene.Camera.FieldOfView,
                });
            }

            for (int i = 0; i < _scene.BasicEntities.Count; i++)
            {
                BasicEntity be = _scene.BasicEntities[i];
                // Overrides are only worked out for the selected instance (the Inspector's prefab bar).
                IReadOnlyList<string> overrides = null;
                bool prefabMissing = false;
                if (be.IsPrefabInstance && ReferenceEquals(be, _editor?.SelectedObject))
                {
                    overrides = PrefabUtility.GetOverrides(be, _scene.Assets ?? _assets);
                    prefabMissing = overrides == null;
                }
                MaterialSnapshot? matSnap = null;
                if (be.Material != null)
                {
                    matSnap = new MaterialSnapshot(
                        diffuseColor: be.Material.DiffuseColor,
                        roughness: be.Material.Roughness,
                        metallic: be.Material.Metallic,
                        emissiveStrength: be.Material.EmissiveStrength,
                        isTransparent: be.Material.IsTransparent,
                        materialType: (int)be.Material.Type);
                }
                list.Add(new EditorObjectSnapshot(
                    id: be.Id,
                    name: be.Name ?? ("BasicEntity " + be.Id),
                    kind: EditorObjectKind.BasicEntity,
                    position: be.Position,
                    rotation: be.RotationMatrix,
                    scale: be.Scale,
                    isEnabled: be.IsEnabled,
                    light: null,
                    material: matSnap,
                    components: be.Components.Select(ComponentRegistry.Capture).ToArray(),
                    role: be.Role,
                    isPersistent: be.Persistent,
                    lightmapStatic: be.LightmapStatic,
                    lightmapScale: be.LightmapScale,
                    prefabPath: be.PrefabPath,
                    prefabOverrides: overrides,
                    prefabMissing: prefabMissing,
                    bones: BuildBones(be), tag: be.Tag, layer: be.Layer, roleName: be.RoleName, mapNode: be.MapNode));
            }

            for (int i = 0; i < _scene.PointLights.Count; i++)
            {
                PointLight p = _scene.PointLights[i];
                SpotLight spot = p as SpotLight;
                LightSnapshot ls = new LightSnapshot(
                    color: p.Color,
                    intensity: p.Intensity,
                    radius: p.Radius,
                    castShadows: p.CastShadows,
                    isDirectional: false,
                    direction: spot?.Direction ?? Vector3.Zero,
                    isSpot: spot != null,
                    spotAngle: spot?.SpotAngle ?? 0f,
                    innerSpotAngle: spot?.InnerSpotAngle ?? 0f,
                    shadowResolution: p.ShadowResolution,
                    staticShadows: p.StaticShadows,
                    sourceRadius: p.SourceRadius,
                    sourceLength: p.SourceLength,
                    cookiePath: spot?.CookiePath,
                    bakedShadows: p.BakedShadows);
                list.Add(new EditorObjectSnapshot(
                    id: p.Id,
                    name: p.Name ?? (p.GetType().Name + " " + p.Id),
                    kind: spot != null ? EditorObjectKind.SpotLight : EditorObjectKind.PointLight,
                    position: p.Position,
                    rotation: p.RotationMatrix == default ? Matrix.Identity : p.RotationMatrix,
                    scale: Vector3.One,
                    isEnabled: p.IsEnabled,
                    light: ls,
                    material: null));
            }

            for (int i = 0; i < _scene.DirectionalLights.Count; i++)
            {
                DirectionalLight d = _scene.DirectionalLights[i];
                LightSnapshot ls = new LightSnapshot(
                    color: d.Color,
                    intensity: d.Intensity,
                    radius: 0f,
                    castShadows: d.CastShadows,
                    isDirectional: true,
                    direction: d.Direction,
                    shadowResolution: d.ShadowResolution,
                    cascadeCount: d.CascadeCount,
                    shadowDistance: d.ShadowDistance,
                    splitLambda: d.SplitLambda,
                    bakedShadows: d.BakedShadows);
                list.Add(new EditorObjectSnapshot(
                    id: d.Id,
                    name: d.Name ?? ("DirectionalLight " + d.Id),
                    kind: EditorObjectKind.DirectionalLight,
                    position: d.Position,
                    rotation: d.RotationMatrix,
                    scale: Vector3.One,
                    isEnabled: d.IsEnabled,
                    light: ls,
                    material: null));
            }

            for (int i = 0; i < _scene.Decals.Count; i++)
            {
                Decal dc = _scene.Decals[i];
                list.Add(new EditorObjectSnapshot(
                    id: dc.Id,
                    name: dc.Name ?? ("Decal " + dc.Id),
                    kind: EditorObjectKind.Decal,
                    position: dc.Position,
                    rotation: dc.RotationMatrix,
                    scale: dc.Scale,
                    isEnabled: dc.IsEnabled,
                    light: null,
                    material: null,
                    decalTexture: dc.TexturePath));
            }

            return list;
        }

        // The Armature and bones of a skinned gameobject (Anvil lists them under it), or null for other models.
        private static BoneSnapshot[] BuildBones(BasicEntity be)
        {
            SkinningData skeleton = SkinningData.From(be.Model);
            if (skeleton == null || skeleton.BoneCount == 0 || BoneObject.IdFor(be.Id, skeleton.BoneCount - 1) == 0) return null;
            Matrix[] bones = be.BonePose.ModelBones(be);
            Matrix world = Matrix.CreateScale(be.Scale) * be.RotationMatrix * Matrix.CreateTranslation(be.Position);
            var list = new BoneSnapshot[skeleton.BoneCount + 1];
            Quaternion armature = be.BonePose.Get(skeleton, BoneObject.ArmatureIndex);
            list[0] = new BoneSnapshot(BoneObject.IdFor(be.Id, BoneObject.ArmatureIndex), "Armature", BoneObject.ArmatureIndex, -2,
                be.Position, Matrix.CreateFromQuaternion(armature), armature != Quaternion.Identity);
            for (int i = 0; i < skeleton.BoneCount; i++)
            {
                Quaternion rotation = be.BonePose.Get(skeleton, i);
                list[i + 1] = new BoneSnapshot(BoneObject.IdFor(be.Id, i), skeleton.BoneNames[i], i, skeleton.ParentIndices[i],
                    Vector3.Transform(bones[i].Translation, world), Matrix.CreateFromQuaternion(rotation), rotation != Quaternion.Identity);
            }
            return list;
        }

        private TransformableObject LookupById(int id)
        {
            // Bones (Anvil Hierarchy > Armature): negative IDs below the Main Camera's.
            if (id < MainCameraId && BoneObject.TryDecode(id, out int ownerId, out int boneIndex))
            {
                BasicEntity owner = LookupEntityById(ownerId);
                return owner?.BonePose.Proxy(owner, boneIndex);
            }
            for (int i = 0; i < _scene.BasicEntities.Count; i++)
                if (_scene.BasicEntities[i].Id == id) return _scene.BasicEntities[i];
            for (int i = 0; i < _scene.PointLights.Count; i++)
                if (_scene.PointLights[i].Id == id) return _scene.PointLights[i];
            for (int i = 0; i < _scene.DirectionalLights.Count; i++)
                if (_scene.DirectionalLights[i].Id == id) return _scene.DirectionalLights[i];
            for (int i = 0; i < _scene.Decals.Count; i++)
                if (_scene.Decals[i].Id == id) return _scene.Decals[i];
            return null;
        }

        private BasicEntity LookupEntityById(int id)
        {
            for (int i = 0; i < _scene.BasicEntities.Count; i++)
                if (_scene.BasicEntities[i].Id == id) return _scene.BasicEntities[i];
            return null;
        }
    }
}
