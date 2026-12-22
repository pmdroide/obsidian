using System;
using System.Collections.Generic;
using Engine.Components;
using Engine.Diagnostics;
using Engine.Editor;
using Engine.Entities;
using Engine.Recources;
using Engine.Scripting;
using Microsoft.Xna.Framework;
using DirectionalLight = Engine.Entities.DirectionalLight;

namespace Engine.Logic
{
    public enum GameMode { Edit, Play }

    /// <summary>
    /// Owns Edit/Play transitions. On <see cref="Play"/> snapshots the active scene's
    /// transforms and environment (sky, weather) so <see cref="Stop"/> can restore them. Camera selection, physics
    /// gating, and script ticks all read <see cref="Mode"/>.
    /// </summary>
    public class PlayModeController
    {
        public GameMode Mode { get; private set; } = GameMode.Edit;
        public event Action<GameMode> ModeChanged;

        private readonly MainSceneLogic _sceneLogic;

        // Snapshot of the editor-side transforms, captured when Play() starts so
        // Stop() can rewind. Lights store position only (their other settings can't
        // be mutated at runtime from scripts in this build).
        private readonly List<TransformSnap> _entitySnap = new();
        private readonly List<TransformSnap> _decalSnap = new();
        private readonly List<TransformSnap> _pointLightSnap = new();
        private readonly List<TransformSnap> _dirLightSnap = new();
        // Posed bones (BasicEntity.BonePose) by gameobject ID; a script or the Inspector may re-pose them in Play.
        private readonly Dictionary<int, Dictionary<string, Quaternion>> _bonePoseSnap = new();
        // The main camera's pose, so a camera script (e.g. Freecam) can't move the saved camera.
        private Vector3 _cameraPosition, _cameraForward, _cameraUp;
        private Camera _snappedCamera;
        // Scripts may change the weather or sky while playing; Stop puts the edited scene's back.
        private EnvironmentSettings _environmentSnap;
        private Scene _environmentScene;

        // Cached editor-mode value so Stop() can restore whatever the user had set.
        private bool _editorFlagBeforePlay;

        public PlayModeController(MainSceneLogic sceneLogic)
        {
            _sceneLogic = sceneLogic ?? throw new ArgumentNullException(nameof(sceneLogic));
        }

        public void Play() => Play(null);

        /// <summary>
        /// Starts Play. <paramref name="continuing"/> are gameobjects whose components keep running
        /// (persistent gameobjects carried over by a scene load), so they don't restart.
        /// </summary>
        internal void Play(IReadOnlyCollection<BasicEntity> continuing)
        {
            if (Mode == GameMode.Play) return;
            EditorBridge.Log("PlayModeController.Play");

            CaptureSnapshot();

            // Drop editor-mode so physics & game systems run.
            _editorFlagBeforePlay = GameSettings.e_enableeditor;
            GameSettings.e_enableeditor = false;

            Mode = GameMode.Play;

            // OnStart for every attached script. Ordering: scene insertion order.
            Scene s = _sceneLogic.ActiveScene;
            if (s != null)
            {
                var ctx = new ScriptContext { Scene = s };
                foreach (var e in s.BasicEntities.ToArray())
                {
                    if (!s.BasicEntities.Contains(e) || continuing?.Contains(e) == true) continue;
                    foreach (var component in e.Components.ToArray())
                    {
                        if (!e.Components.Contains(component)) continue;
                        component.OnStop();
                        if (!e.IsEnabled || !component.Enabled) continue;
                        try { component.OnStart(e); }
                        catch (Exception ex) { EditorBridge.Log("Component.OnStart threw: " + ex); }
                    }
                    if (e.Scripts.Count == 0) continue;
                    ctx.Owner = e;
                    for (int i = 0; i < e.Scripts.Count; i++)
                    {
                        try { e.Scripts[i].OnStart(ctx); }
                        catch (Exception ex) { EditorBridge.Log("Script.OnStart threw: " + ex); }
                    }
                }
                // Scripts on the main camera start after the gameobjects' (their hooks get a null owner).
                if (s.MainCamera is { } camera)
                    foreach (var component in camera.Components.ToArray())
                    {
                        component.OnStop();
                        if (!component.Enabled) continue;
                        try { component.OnStart(null); }
                        catch (Exception ex) { EditorBridge.Log("Camera component OnStart threw: " + ex); }
                    }
            }

            try { ModeChanged?.Invoke(Mode); }
            catch (Exception ex) { EditorBridge.Log("ModeChanged threw: " + ex); }
        }

        /// <summary>
        /// Drives <see cref="IScript.OnUpdate"/> for every script on every entity in the
        /// active scene. Called from <see cref="MainSceneLogic.Update"/> only when
        /// <see cref="Mode"/> is <see cref="GameMode.Play"/>. While <see cref="GameFlow.Paused"/>,
        /// only script behaviours that update while paused run (<see cref="UpdatePaused"/>).
        /// </summary>
        public void UpdateScripts(GameTime gameTime)
        {
            if (Mode != GameMode.Play) return;
            Scene s = _sceneLogic.ActiveScene;
            if (s == null) return;
            if (GameFlow.Paused)
            {
                UpdatePaused(s, gameTime);
                return;
            }
            var ctx = new ScriptContext { Scene = s };
            int cursor = 0;
            foreach (var e in s.BasicEntities.ToArray())
            {
                if (!StillListed(s.BasicEntities, e, ref cursor)) continue;
                foreach (var component in e.Components.ToArray())
                {
                    if (!e.Components.Contains(component)) continue;
                    try
                    {
                        using var scope = FrameProfiler.Cpu(component.GetType().Name);
                        if (e.IsEnabled && component.Enabled) component.OnUpdate(e, gameTime);
                        else component.OnStop();
                    }
                    catch (Exception ex) { EditorBridge.Log("Component.OnUpdate threw: " + ex); }
                }
                if (e.Scripts.Count == 0) continue;
                ctx.Owner = e;
                for (int i = 0; i < e.Scripts.Count; i++)
                {
                    try
                    {
                        using var scope = FrameProfiler.Cpu(e.Scripts[i].GetType().Name);
                        e.Scripts[i].OnUpdate(ctx, gameTime);
                    }
                    catch (Exception ex) { EditorBridge.Log("Script.OnUpdate threw: " + ex); }
                }
            }
            if (s.MainCamera is { } camera)
                foreach (var component in camera.Components.ToArray())
                {
                    if (!camera.Components.Contains(component)) continue;
                    try
                    {
                        if (component.Enabled) component.OnUpdate(null, gameTime);
                        else component.OnStop();
                    }
                    catch (Exception ex) { EditorBridge.Log("Camera component OnUpdate threw: " + ex); }
                }
        }

        /// <summary>
        /// Whether <paramref name="item"/>, the next one of a copy of <paramref name="list"/>, is still in the list
        /// (scripts add and remove objects while the copy is walked). <paramref name="cursor"/> is where it should
        /// be, so an unchanged list costs one comparison per item; only after a removal is the list searched.
        /// </summary>
        internal static bool StillListed<T>(List<T> list, T item, ref int cursor) where T : class
        {
            if (cursor < list.Count && ReferenceEquals(list[cursor], item))
            {
                cursor++;
                return true;
            }
            int at = list.IndexOf(item);
            if (at < 0) return false;
            cursor = at + 1;
            return true;
        }

        /// <summary>
        /// A paused frame: only enabled script behaviours whose script runs while paused (a pause menu) update.
        /// Everything else keeps its state, with no Update and no OnStop.
        /// </summary>
        private static void UpdatePaused(Scene s, GameTime gameTime)
        {
            foreach (var e in s.BasicEntities.ToArray())
            {
                if (!s.BasicEntities.Contains(e) || !e.IsEnabled) continue;
                foreach (var script in e.GetComponents<ScriptBehaviourComponent>().ToArray())
                {
                    // A script can resume the game (or switch scenes) mid-frame; the rest waits for the next one.
                    if (!GameFlow.Paused) return;
                    if (!script.Enabled || !script.UpdatesWhilePaused || !e.Components.Contains(script)) continue;
                    try { script.OnUpdate(e, gameTime); }
                    catch (Exception ex) { EditorBridge.Log("Component.OnUpdate threw: " + ex); }
                }
            }
            if (s.MainCamera is { } camera)
                foreach (var script in camera.Components.OfType<ScriptBehaviourComponent>().ToArray())
                {
                    if (!GameFlow.Paused) return;
                    if (!script.Enabled || !script.UpdatesWhilePaused || !camera.Components.Contains(script)) continue;
                    try { script.OnUpdate(null, gameTime); }
                    catch (Exception ex) { EditorBridge.Log("Camera component OnUpdate threw: " + ex); }
                }
        }

        public void Stop()
        {
            // Also stop inspector previews when leaving a scene in edit mode.
            if (_sceneLogic.ActiveScene is { } scene)
                foreach (var entity in scene.BasicEntities.ToArray())
                    foreach (var component in entity.Components.ToArray()) component.OnStop();
            if (_sceneLogic.ActiveScene?.MainCamera is { } mainCamera)
                foreach (var component in mainCamera.Components.ToArray()) component.OnStop();
            if (Mode == GameMode.Edit) return;
            EditorBridge.Log("PlayModeController.Stop");

            // A cutscene still playing ends silently; RestoreSnapshot puts the game camera back.
            Cutscenes.Reset();
            RestoreSnapshot();
            // Render feature values scripts changed (RenderFeatures.Find) go back to the saved ones.
            Renderer.Features.RenderFeatures.RestoreSaved();
            // Bindings scripts rebound and actions they disabled go back to the project's.
            InputActions.Load();
            // Bus pause / slow motion / low-pass / fades scripts set go back to normal.
            Audio.Instance?.ResetMixing();
            // DontDestroyOnLoad lasts one Play session (carried gameobjects already left a departing scene).
            if (_sceneLogic.ActiveScene is { } stopped)
                foreach (var entity in stopped.BasicEntities) entity.RuntimePersistent = false;
            GameSettings.e_enableeditor = _editorFlagBeforePlay;

            Mode = GameMode.Edit;
            try { ModeChanged?.Invoke(Mode); }
            catch (Exception ex) { EditorBridge.Log("ModeChanged threw: " + ex); }
        }

        private void CaptureSnapshot()
        {
            _entitySnap.Clear(); _decalSnap.Clear();
            _pointLightSnap.Clear(); _dirLightSnap.Clear();
            _bonePoseSnap.Clear();

            Scene s = _sceneLogic.ActiveScene;
            if (s == null) return;
            foreach (var e in s.BasicEntities)
            {
                _entitySnap.Add(new TransformSnap(e.Id, e.Position, e.RotationMatrix, e.Scale));
                _bonePoseSnap[e.Id] = e.BonePose.ToRecord();
            }
            foreach (var d in s.Decals)
                _decalSnap.Add(new TransformSnap(d.Id, d.Position, d.RotationMatrix, d.Scale));
            foreach (var pl in s.PointLights)
                _pointLightSnap.Add(new TransformSnap(pl.Id, pl.Position, pl is SpotLight ? pl.RotationMatrix : Matrix.Identity, Vector3.One));
            foreach (var dl in s.DirectionalLights)
                _dirLightSnap.Add(new TransformSnap(dl.Id, dl.Position, dl.RotationMatrix, Vector3.One));
            _environmentSnap = s.Environment?.Clone();
            _environmentScene = s;
            _snappedCamera = s.MainCamera;
            if (_snappedCamera != null)
            {
                _cameraPosition = _snappedCamera.Position;
                _cameraForward = _snappedCamera.Forward;
                _cameraUp = _snappedCamera.Up;
            }
        }

        private void RestoreSnapshot()
        {
            Scene s = _sceneLogic.ActiveScene;
            if (s == null) return;
            ApplyById(_entitySnap, s.BasicEntities);
            foreach (var e in s.BasicEntities)
                if (_bonePoseSnap.TryGetValue(e.Id, out var pose)) e.BonePose.Load(pose);
            _bonePoseSnap.Clear();
            ApplyById(_decalSnap, s.Decals);
            ApplyById(_pointLightSnap, s.PointLights);
            ApplyById(_dirLightSnap, s.DirectionalLights);
            if (_snappedCamera != null && ReferenceEquals(_snappedCamera, s.MainCamera))
            {
                _snappedCamera.Position = _cameraPosition;
                _snappedCamera.Forward = _cameraForward;
                _snappedCamera.Up = _cameraUp;
            }
            _snappedCamera = null;
            if (_environmentSnap != null && ReferenceEquals(_environmentScene, s)) s.Environment = _environmentSnap;
            _environmentSnap = null;
            _environmentScene = null;
        }

        /// <summary>The gameobject's transform when Play started in this scene; false when it wasn't there.</summary>
        internal bool TryGetStartTransform(BasicEntity entity, out Vector3 position, out Matrix rotation, out Vector3 scale)
        {
            foreach (var snap in _entitySnap)
            {
                if (snap.Id != entity.Id) continue;
                position = snap.Position;
                rotation = snap.Rotation;
                scale = snap.Scale;
                return true;
            }
            position = scale = Vector3.Zero;
            rotation = Matrix.Identity;
            return false;
        }

        private static void ApplyById<T>(List<TransformSnap> snaps, List<T> live)
            where T : TransformableObject
        {
            // O(N*M) but N, M are scene-size — typically tens, not thousands.
            foreach (var snap in snaps)
            {
                foreach (var obj in live)
                {
                    if (obj.Id != snap.Id) continue;
                    obj.Position = snap.Position;
                    obj.RotationMatrix = snap.Rotation;
                    obj.Scale = snap.Scale;
                    break;
                }
            }
        }

        private readonly struct TransformSnap
        {
            public readonly int Id;
            public readonly Vector3 Position;
            public readonly Matrix Rotation;
            public readonly Vector3 Scale;
            public TransformSnap(int id, Vector3 pos, Matrix rot, Vector3 scale)
            {
                Id = id; Position = pos; Rotation = rot; Scale = scale;
            }
        }
    }
}
