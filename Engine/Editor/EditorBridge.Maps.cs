using Engine.Entities;
using Engine.Logic;
using Engine.Maps;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Engine.Editor
{
    public sealed partial class EditorBridge
    {
        private int _latestMapRevision;
        private int _mapEditFrame;
        private ViewCapture _capture;

        public string CurrentMapPath => _scene?.ActiveScene?.MapPath;
        public string CurrentMapText => _scene?.ActiveScene?.MapText;

        public event Action<IReadOnlyList<MapGizmoEdit>> MapObjectsMoved;

        public void EnqueueCreateMap(string name, string mapJson, bool discardUnsaved, Action<MapReport> onCompleted)
        {
            _pendingOps.Enqueue(() => RunMap(onCompleted, () =>
            {
                if (Mode != GameMode.Edit) return MapReport.Failed("stop Play first");
                if (_scene.ActiveScene.IsDirty && !discardUnsaved)
                    return MapReport.Failed("UNSAVED_CHANGES: the open scene has unsaved changes; save it or pass discardUnsaved");
                string path = MapScene.PathFor(name);
                if (path == null) return MapReport.Failed("a map name uses letters, digits, spaces, '_' and '-'");
                if (File.Exists(MapScene.FullPath(path))) return MapReport.Failed("'" + path + "' already exists");
                MapBuildResult map = MapCompiler.Compile(mapJson, MapScene.Sources(_assets));
                if (!map.Ok) return MapReport.Of(map, path, mapJson, 0);

                _scene.SceneManager.NewScene(name);
                return ApplyMap(map, path, mapJson);
            }));
        }

        public void EnqueueAttachMap(string mapPath, Action<MapReport> onCompleted)
        {
            _pendingOps.Enqueue(() => RunMap(onCompleted, () =>
            {
                if (Mode != GameMode.Edit) return MapReport.Failed("stop Play first");
                if (_scene.ActiveScene.MapPath != null) return MapReport.Failed("the scene already has the map '" + _scene.ActiveScene.MapPath + "'");
                string full = MapScene.FullPath(mapPath);
                if (!File.Exists(full)) return MapReport.Failed("no map file '" + mapPath + "'");
                string json = File.ReadAllText(full);
                MapBuildResult map = MapCompiler.Compile(json, MapScene.Sources(_assets));
                return map.Ok ? ApplyMap(map, mapPath.Replace('\\', '/'), json) : MapReport.Of(map, mapPath, json, 0);
            }));
        }

        public void EnqueueApplyMap(string mapJson, int revision, Action<MapReport> onCompleted)
        {
            int latest;
            while (revision > (latest = _latestMapRevision) &&
                   Interlocked.CompareExchange(ref _latestMapRevision, revision, latest) != latest) { }
            _pendingOps.Enqueue(() => RunMap(onCompleted, () =>
            {
                // While someone drags, only the newest version is worth building.
                if (revision < _latestMapRevision) return MapReport.Failed("superseded");
                if (Mode != GameMode.Edit) return MapReport.Failed("stop Play first");
                string path = _scene.ActiveScene.MapPath;
                if (path == null) return MapReport.Failed("the open scene has no map");
                MapBuildResult map = MapCompiler.Compile(mapJson, MapScene.Sources(_assets));
                return map.Ok ? ApplyMap(map, path, mapJson) : MapReport.Of(map, path, mapJson, 0);
            }));
        }

        /// <summary>A new map's revisions start again at 1.</summary>
        public void ResetMapRevision() => Interlocked.Exchange(ref _latestMapRevision, 0);

        public void EnqueueDetachMapObject(int id)
        {
            _pendingOps.Enqueue(() =>
            {
                Logic.Scene scene = _scene?.ActiveScene;
                if (scene == null || Mode != GameMode.Edit) return;
                BasicEntity entity = LookupEntityById(id);
                if (entity?.MapNode == null || scene.MapObjects == null) return;
                if (!scene.MapObjects.TryGetValue(entity.MapNode, out MapEntry entry) || !entry.Follows)
                {
                    Log("Detach from Map: only a single generated prop can be detached");
                    return;
                }
                scene.MapObjects.Remove(entity.MapNode);
                entity.MapNode = null;
                scene.IsDirty = true;
                MapObjectsMoved?.Invoke(new[] { new MapGizmoEdit(entry.NodeId, Vector3.Zero, true) });
            });
        }

        private MapReport ApplyMap(MapBuildResult map, string path, string json)
        {
            Logic.Scene scene = _scene.ActiveScene;
            bool textChanged = scene.MapText != json;
            scene.MapPath = path;
            scene.MapText = json;
            scene.MapMissing = false;
            scene.MapStale = false;
            int changed = MapScene.Sync(_scene, _assets, map);
            if (textChanged) scene.IsDirty = true;
            KeepSelectionOnReplaced();
            return MapReport.Of(map, path, json, changed);
        }

        private void RunMap(Action<MapReport> onCompleted, Func<MapReport> run)
        {
            MapReport report;
            try
            {
                if (_scene == null || _assets == null) report = MapReport.Failed("the engine isn't ready");
                else report = run();
            }
            catch (Exception ex)
            {
                Log("Map operation threw: " + ex);
                report = MapReport.Failed(ex.Message);
            }
            onCompleted?.Invoke(report);
        }

        // Generated objects a person moved or deleted in the viewport, once the drag has ended.
        private void WatchMapEdits()
        {
            Logic.Scene scene = _scene?.ActiveScene;
            if (scene?.Map == null || Mode != GameMode.Edit || _editor?.IsDraggingGizmo == true || ++_mapEditFrame % 6 != 0) return;
            List<MapGizmoEdit> edits = MapScene.ViewportEdits(scene, out bool restore);
            if (restore)
            {
                Log("Map: level geometry and repeated props are changed in the Map Editor; putting them back");
                MapScene.Sync(_scene, _assets, scene.Map);
                KeepSelectionOnReplaced();
            }
            if (edits.Count > 0) MapObjectsMoved?.Invoke(edits);
        }

        public void EnqueueDescribeAssets(string[] assets, Action<AssetDescription[]> onCompleted)
        {
            _pendingOps.Enqueue(() =>
            {
                var described = new AssetDescription[assets.Length];
                for (int i = 0; i < assets.Length; i++)
                {
                    try { described[i] = Describe(assets[i]); }
                    catch (Exception ex)
                    {
                        Log("DescribeAssets threw: " + ex);
                        described[i] = new AssetDescription(assets[i], null, false, null, null, null, null, null);
                    }
                }
                onCompleted?.Invoke(described);
            });
        }

        private AssetDescription Describe(string asset)
        {
            string full = asset == "cube" ? "model:Cube" : asset.Contains(':') ? asset : "model:" + asset;
            string type = full.Substring(0, full.IndexOf(':'));
            if (MapScene.Bounds(_assets, full) is not { } box)
                return new AssetDescription(asset, type, false, null, null, null, null, null);
            Vector3 size = box.Max - box.Min, centre = (box.Min + box.Max) / 2;
            bool middle = Math.Abs(centre.X) < size.X * 0.05f + 0.01f && Math.Abs(centre.Y) < size.Y * 0.05f + 0.01f;
            string pivot = !middle ? (box.Min.Length() < 0.05f ? "corner" : "off centre")
                : Math.Abs(box.Min.Z) < 0.05f ? "base centre" : Math.Abs(centre.Z) < 0.05f ? "centre" : "off centre";
            int? triangles = null;
            string model = type == "prefab" ? Logic.Prefab.Load(full.Substring(type.Length + 1))?.ModelKey
                : type == "model" ? full.Substring(type.Length + 1) : null;
            if (model != null && _assets.FindModel(model)?.Model is { } drawn)
                triangles = drawn.Meshes.Sum(m => m.MeshParts.Sum(p => p.PrimitiveCount));
            static float[] Round(Vector3 v) => new[] { MathF.Round(v.X, 3), MathF.Round(v.Y, 3), MathF.Round(v.Z, 3) };
            return new AssetDescription(asset, type, true, Round(size), Round(box.Min), Round(box.Max), pivot, triangles);
        }

        public void EnqueueCaptureView(ViewCaptureRequest request, Action<byte[], string> onCompleted)
        {
            _pendingOps.Enqueue(() =>
            {
                if (_scene?.Camera == null || _editor == null) { onCompleted?.Invoke(null, "the engine isn't ready"); return; }
                if (_capture != null) { onCompleted?.Invoke(null, "another picture is being taken"); return; }
                _capture = new ViewCapture(_scene.Camera, _editor, request, onCompleted);
            });
        }

        /// <summary>Called after each drawn frame, before Present.</summary>
        internal void CaptureAfterDraw(GraphicsDevice graphics)
        {
            if (_capture == null) return;
            try
            {
                if (!_capture.AfterDraw(graphics)) return;
            }
            catch (Exception ex)
            {
                Log("Capture threw: " + ex);
                _capture.Fail(ex.Message);
            }
            _capture = null;
        }

        /// <summary>Borrows the editor camera for some frames, takes the back buffer, and puts everything back.</summary>
        private sealed class ViewCapture
        {
            // Enough for temporal effects and auto exposure to settle from a nearby view.
            private const int SettleFrames = 45;
            private readonly Camera _camera;
            private readonly EditorLogic _editor;
            private readonly Action<byte[], string> _done;
            private readonly Vector3 _position, _forward;
            private readonly bool _grid, _selection, _suppressed;
            private readonly int _stats;
            private readonly TransformableObject _selected;
            private int _frames;

            public ViewCapture(Camera camera, EditorLogic editor, ViewCaptureRequest request, Action<byte[], string> done)
            {
                _camera = camera;
                _editor = editor;
                _done = done;
                _position = camera.Position;
                _forward = camera.Forward;
                _grid = GameSettings.e_showgrid;
                _stats = GameSettings.u_showdisplayinfo;
                _selection = GameStats.e_EnableSelection;
                _suppressed = editor.IsGizmoSuppressed;
                _selected = editor.SelectedObject;

                camera.Position = request.Position;
                camera.Lookat = request.Target;
                camera.HasChanged = true;
                GameSettings.e_showgrid = false;
                GameSettings.u_showdisplayinfo = 0;
                GameStats.e_EnableSelection = false;
                editor.IsGizmoSuppressed = true;
                editor.SelectedObject = null;
            }

            public bool AfterDraw(GraphicsDevice graphics)
            {
                if (++_frames < SettleFrames) return false;
                int width = graphics.PresentationParameters.BackBufferWidth;
                int height = graphics.PresentationParameters.BackBufferHeight;
                if (width < 16 || height < 16) { Fail("the viewport is too small to take a picture"); return true; }
                var pixels = new Color[width * height];
                graphics.GetBackBufferData(pixels);
                for (int i = 0; i < pixels.Length; i++) pixels[i].A = 255;
                using var texture = new Texture2D(graphics, width, height);
                texture.SetData(pixels);
                using var stream = new MemoryStream();
                texture.SaveAsPng(stream, width, height);
                Restore();
                _done?.Invoke(stream.ToArray(), null);
                return true;
            }

            public void Fail(string error)
            {
                Restore();
                _done?.Invoke(null, error);
            }

            private void Restore()
            {
                _camera.Position = _position;
                _camera.Forward = _forward;
                _camera.HasChanged = true;
                GameSettings.e_showgrid = _grid;
                GameSettings.u_showdisplayinfo = _stats;
                GameStats.e_EnableSelection = _selection;
                _editor.IsGizmoSuppressed = _suppressed;
                _editor.SelectedObject = _selected;
            }
        }
    }
}
